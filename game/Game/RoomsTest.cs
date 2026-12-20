using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;
using NVec3 = System.Numerics.Vector3;

namespace Mist;

/// <summary>--rooms: in by the street door of the nearest block of flats (--which=1: the next nearest), up every flight of its stairs, a look at each kind of
/// room, and out again.</summary>
public partial class Main
{
    private async Task<bool> WalkTo(Vector3 to, double seconds)
    {
        for (int i = 0; i < seconds * 60; i++)
        {
            var way = (to - _you!.GlobalPosition) with { Y = 0 };
            if (way.Length() < 0.25f) { _march = Vector3.Zero; return true; }
            _march = _aim = way.Normalized();
            await Tick(1);
        }
        _march = Vector3.Zero;
        return false;
    }

    /// <summary>Up the stairs to the top floor, flight by flight, starting with the one that begins where the figure stands.</summary>
    private async Task<int> ClimbAll(Rooms.Inside b, Func<int, Task>? onFirst = null)
    {
        var m = b.Model;
        var flights = m.Colliders.Where(c => c.AxisY.Y < 0.98f && c.Centre.Y > m.Floor).Select(c =>
        {
            var z = NVec3.Cross(c.AxisX, c.AxisY) * c.Half.Z;
            if (z.Y < 0) z = -z;
            var flat = NVec3.Normalize(new NVec3(z.X, 0, z.Z));
            return (Low: c.Centre - z - flat * 0.3f, High: c.Centre + z + flat * 0.6f);      // well onto the landing at the top
        }).ToList();
        int climbed = 0, storeys = m.Levels - 1;
        while (_you!.GlobalPosition.Y < m.Floor + storeys * m.StoreyHeight - 0.5f && climbed < storeys * 3)
        {
            var here = b.ToBuilding(_you.GlobalPosition);
            var f = flights.Where(f => MathF.Abs(f.Low.Y + 0.15f - here.Y) < 0.6f).OrderBy(f => (f.Low - here).Length()).FirstOrDefault();
            if (f == default) { GD.Print($"[Rooms] {b.Id}: no flight up from {here.Y - m.Floor:F2} m"); break; }
            float was = _you.GlobalPosition.Y;
            bool bottom = await WalkTo(b.ToScene(f.Low), 8);
            if (!bottom)       // rooms in between: start at its foot (finding a way through a flat is not what this tests)
            {
                _you.Position = b.ToScene(f.Low) with { Y = was + 0.05f }; _eye.Jump(); await Tick(10);
            }
            bool top = await WalkTo(b.ToScene(f.High), 8);
            if (_you.GlobalPosition.Y < was + 0.8f)
            {
                GD.Print($"[Rooms] {b.Id}: flight {climbed + 1} failed: bottom {bottom}, top {top}, from {was - m.Floor:F2} to {_you.GlobalPosition.Y - m.Floor:F2} m; the flight goes {f.Low.Y - m.Floor:F2} to {f.High.Y - m.Floor:F2}; {Holding()}");
                break;
            }
            if (++climbed == 1 && onFirst != null) await onFirst(1);
        }
        return climbed;
    }

    /// <summary>Where the figure is seen from a door (metres in, to the side, up) and the solid things of the inside that touch it.</summary>
    private string AtDoor(Rooms.Inside b, BadBuilding.Interior.EntranceDoor e)
    {
        var p = b.ToBuilding(_you!.GlobalPosition);
        (float In, float Side) From(NVec3 q) => (-(q.X - e.Position.X) * e.Out.X - (q.Z - e.Position.Z) * e.Out.Z, (q.X - e.Position.X) * -e.Out.Z + (q.Z - e.Position.Z) * e.Out.X);
        var me = From(p);
        var touching = b.Model.Colliders.Where(c =>
        {
            var d = p - c.Centre;
            var z = NVec3.Cross(c.AxisX, c.AxisY);
            float x = MathF.Max(0, MathF.Abs(NVec3.Dot(d, c.AxisX)) - c.Half.X), w = MathF.Max(0, MathF.Abs(NVec3.Dot(d, z)) - c.Half.Z);
            return c.Centre.Y + c.Half.Y > p.Y + 0.42f && c.Centre.Y - c.Half.Y < p.Y + 1.7f && MathF.Sqrt(x * x + w * w) < 0.36f;
        }).Select(c =>
        {
            var at = From(c.Centre);
            var (u, v) = b.Model.Frame.Local(new System.Numerics.Vector2(c.Centre.X, c.Centre.Z));
            var piece = b.Model.Furniture.FirstOrDefault(f => u > f.Min.X - 0.1f && u < f.Max.X + 0.1f && v > f.Min.Y - 0.1f && v < f.Max.Y + 0.1f && MathF.Abs(f.Floor - p.Y) < 1);
            return $"{piece?.Kind ?? "wall"} (middle {at.In:F2} in, {at.Side:F2} aside, half {c.Half.X:F2} x {c.Half.Z:F2}, {c.Centre.Y - c.Half.Y - p.Y:F2}..{c.Centre.Y + c.Half.Y - p.Y:F2} up)";
        });
        return $"{me.In:F2} m in, {me.Side:F2} aside, {p.Y - e.Position.Y:F2} up; touching {string.Join(", ", touching)}";
    }

    // ---- every kind of building -----------------------------------------------------------------------------------------

    /// <summary>What the map says about the buildings Tecton gives each style, to find one.</summary>
    private static readonly Dictionary<string, string[]> Signs = new()
    {
        ["civic"] = new[] { "amenity=school", "amenity=kindergarten", "fire_station" }, ["shop"] = new[] { "supermarket", "shop=" },
        ["industrial"] = new[] { "industrial", "warehouse" }, ["church"] = new[] { "church" }, ["orthodox_church"] = new[] { "orthodox" },
        ["mosque"] = new[] { "mosque", "muslim" }, ["office"] = new[] { "office" }, ["farm"] = new[] { "barn", "farm" }, ["garages"] = new[] { "garage" },
        ["house"] = new[] { "house", "detached" }, ["brutalism"] = new[] { "brutal" }, ["kamienica"] = new[] { "tenement", "year=19", "year=18" },
    };

    /// <summary>--open=folder --kinds=church,shop: finds buildings of those styles (nearby, else by what the map says they are),
    /// goes in by a door of each, up its stairs and out again.</summary>
    private async Task OpenTest(string folder)
    {
        try
        {
            async Task Ready() { do await Tick(5); while (_you!.Frozen || !_terrain.Settled || _terrain.PendingCollision > 0 || _content.Pending > 0); }
            await Ready();
            foreach (string style in _args.GetValueOrDefault("kinds", "house").Split(','))
            {
                int good = 0, seen = 0, shut = 0, wanted = int.Parse(_args.GetValueOrDefault("many", "4"));
                var done = new HashSet<string>();
                var stops = new Queue<(double X, double Z)>();
                if (Signs.TryGetValue(style, out var signs))
                {
                    var (hx, _, hz) = WorldOrigin.ToWorld(_you!.GlobalPosition);
                    int tx = (int)Math.Floor(hx / 2048), tz = (int)Math.Floor(hz / 2048);
                    var found = new List<(double X, double Z)>();
                    int wide = style == "brutalism" ? 7 : 2;
                    for (int dx = -wide; dx <= wide; dx++)
                        for (int dz = -wide; dz <= wide; dz++)
                        {
                            if (!_world.Data.HasTile(tx + dx, tz + dz)) continue;
                            var t = _world.Data.Tile(tx + dx, tz + dz);
                            found.AddRange(t.Buildings.Where(b => !b.Ghost && signs.Any(s => b.Use.Contains(s))).Select(b => (t.OriginX + b.Cx, t.OriginZ + b.Cz)));
                        }
                    foreach (var f in found.OrderBy(f => Math.Pow(f.X - hx, 2) + Math.Pow(f.Z - hz, 2)).Where((_, i) => i % Math.Max(1, Math.Min(5, found.Count / 8)) == 0).Take(12)) stops.Enqueue(f);
                }
                while (seen < wanted)
                {
                    var (px, _, pz) = WorldOrigin.ToWorld(_you!.GlobalPosition);
                    var next = Rooms.Known.Values.Where(k => k.Shell.Style == style && !done.Contains(k.Shell.Id) && Math.Abs(k.X - px) < 120 && Math.Abs(k.Z - pz) < 120)
                        .OrderBy(k => (k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)).FirstOrDefault();
                    if (next.Shell == null)
                    {
                        if (!stops.TryDequeue(out var go)) break;
                        Travel(go.X, go.Z); await Ready(); continue;
                    }
                    done.Add(next.Shell.Id);
                    var any = next.Shell.Entrances.Concat(next.Shell.ShopDoors).First();
                    async Task Before(BadBuilding.Interior.EntranceDoor e)
                    {
                        // in front of the steps, not under them: some churches have very long ones
                        foreach (double far in new[] { 4.5, 6.5, 9 })
                        {
                            double ox = next.X + e.Position.X + e.Out.X * far, oz = next.Z + e.Position.Z + e.Out.Z * far;
                            _you!.Position = WorldOrigin.ToLocal(ox, _world.Height(ox, oz) + 0.2, oz); _you.Velocity = Vector3.Zero; _eye.Jump();
                            await Ready();
                            var over = _you.GlobalPosition;
                            if (_you.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(over + Vector3.Up * 3, over + Vector3.Up * 0.5f, Bodies.Interior)).Count == 0) break;
                        }
                    }
                    await Before(any);
                    for (int i = 0; i < 900 && !_rooms.All.Any(r => r.Id == next.Shell.Id) && !_rooms.Shut(next.Shell.Id, out _); i++) await Tick(1);
                    if (_rooms.Shut(next.Shell.Id, out var why)) { shut++; GD.Print($"[Open] {style} {next.Shell.Id} stays shut: {why}"); if (shut > 12) break; continue; }
                    var b = _rooms.All.FirstOrDefault(r => r.Id == next.Shell.Id);
                    if (b == null) { GD.Print($"[Open] {style} {next.Shell.Id}: no answer"); continue; }
                    seen++;
                    while (_rooms.Busy) await Tick(1);
                    var m = b.Model;
                    // a door that gives straight into the house next door can't be reached from outside
                    bool Free(BadBuilding.Interior.EntranceDoor e) => !_world.InBuilding(next.X + e.Position.X + e.Out.X * 1.5, next.Z + e.Position.Z + e.Out.Z * 1.5, 0.2f);
                    var door = m.Entrances.FirstOrDefault(Free) ?? m.Entrances[0];
                    await Before(door);
                    _aim = new Vector3(-door.Out.X, 0, -door.Out.Z); await Tick(10);
                    if (seen == 1) await Picture(folder, $"{style}_0_outside");
                    bool walked = await WalkTo(b.ToScene(door.Position - door.Out * 0.9f), 7), inside = _rooms.Here == b;
                    // (only once it has failed: a church's own porch counts as a building in front of its door too)
                    if (!(walked && inside) && !m.Entrances.Any(Free)) { seen--; shut++; GD.Print($"[Open] {style} {b.Id}: every door is built up against a neighbour; {_world.WhereAmI(next.X, next.Z)}"); if (shut > 12) break; continue; }
                    string held = walked && inside ? "" : $"; {AtDoor(b, door)}";
                    await Tick(40);
                    if (seen <= 2) await Picture(folder, $"{style}_{seen}_in");
                    int climbed = 0; bool top = m.Levels == 1;
                    if (inside && m.Levels > 1)
                    {
                        climbed = await ClimbAll(b); top = _you.GlobalPosition.Y > m.Floor + (m.Levels - 1) * m.StoreyHeight - 0.5f;
                        await Tick(30);
                        if (seen == 1) await Picture(folder, $"{style}_{seen}_top");
                    }
                    if (inside) { _you.Position = b.ToScene(door.Position - door.Out * 0.9f) + Vector3.Up * 0.05f; _eye.Jump(); await Tick(10); }
                    bool left = await WalkTo(b.ToScene(door.Position + door.Out * 4.5f), 8) && _rooms.Here == null;
                    if (walked && inside && top && left) good++;
                    var rooms = string.Join(" ", m.Rooms.GroupBy(r => r.Kind).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} {g.Key}"));
                    GD.Print($"[Open] {style} {b.Id}: {(walked && inside && top && left ? "fine" : $"PROBLEM in {walked}/{inside}, top {top} ({climbed} flights), out {left}{held}")}; {m.Levels} storeys of {m.StoreyHeight:F1} m, {m.Entrances.Count} doors, {m.Furniture.Count} pieces, {rooms}; {_world.WhereAmI(next.X, next.Z)}");
                }
                GD.Print($"[Open] == {style}: {good} of {seen} fine, {shut} stay shut");
            }
        }
        catch (Exception e) { GD.PushError("[Open] " + e); }
        GetTree().Quit();
    }

    private async Task RoomsTest(string folder)
    {
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var (px, _, pz) = WorldOrigin.ToWorld(_you.GlobalPosition);
            var near = Rooms.Known.Values.Where(k => k.Shell.Style is "apartments" or "prl_block").OrderBy(k => (k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)).Skip(int.Parse(_args.GetValueOrDefault("which", "0"))).First();
            var door = near.Shell.Entrances[0];
            double ox = near.X + door.Position.X + door.Out.X * 5, oz = near.Z + door.Position.Z + door.Out.Z * 5;
            _you.Position = WorldOrigin.ToLocal(ox, _world.Height(ox, oz) + 0.2, oz); _eye.Jump();
            var t0 = Time.GetTicksMsec();
            while (!_rooms.All.Any(i => i.Id == near.Shell.Id) || _rooms.Busy) { await Tick(1); if (Time.GetTicksMsec() - t0 > 20000) throw new Exception("no rooms came"); }
            var b = _rooms.All.First(i => i.Id == near.Shell.Id);
            var m = b.Model;
            GD.Print($"[Rooms] {b.Id} ({near.Shell.Style}) ready in {Time.GetTicksMsec() - t0} ms: {m.Levels} storeys, {m.Rooms.Count} rooms");
            _aim = new Vector3(-door.Out.X, 0, -door.Out.Z); await Tick(40); await Picture(folder, "01_outside");
            bool ok = await WalkTo(b.ToScene(door.Position - door.Out * 1.2f), 8);
            await Tick(40);
            GD.Print($"[Rooms] in by the door: {ok && _rooms.Here == b}, storey {_rooms.Storey}, {_rooms.Room?.Kind ?? "no room"}" + (ok ? "" : "; " + Holding()));
            await Picture(folder, "02_in");

            int climbed = await ClimbAll(b, f => Picture(folder, "03_landing"));
            await Tick(30);
            GD.Print($"[Rooms] climbed {climbed} flights, now {_you.GlobalPosition.Y - m.Floor:F2} m over the ground floor, storey {_rooms.Storey} of 0..{m.Levels - 1}");
            await Picture(folder, "04_top_of_stairs");

            // a look into each kind of room, one storey up
            foreach (var r in m.Rooms.Where(r => r.Storey == 1).GroupBy(r => r.Kind).Select(g => g.OrderByDescending(r => r.Area).First()))
            {
                // the freest spot in the room
                Vector3? spot = null;
                foreach (var (lo, hi) in r.Rects)
                    for (float u = lo.X + 0.4f; u < hi.X - 0.3f && spot == null; u += 0.25f)
                        for (float v = lo.Y + 0.4f; v < hi.Y - 0.3f; v += 0.25f)
                        {
                            var at = b.ToScene(m.Frame.P(u, r.Floor + 0.02f, v));
                            if (!_you.TestMove(new Transform3D(Basis.Identity, at), Vector3.Up * 0.01f)) { spot = at; break; }
                        }
                if (spot == null) { GD.Print($"[Rooms] no free spot in the {r.Kind}"); continue; }
                _you.Position = spot.Value; _eye.Jump();
                var to = (new Vector3(r.Centre.X + b.Node.Position.X, 0, r.Centre.Z + b.Node.Position.Z) - spot.Value) with { Y = 0 };
                _aim = to.Length() > 0.3f ? to.Normalized() : Vector3.Forward;
                await Tick(45);
                GD.Print($"[Rooms] {r.Kind}: {(_rooms.Room?.Id == r.Id ? "right room" : $"but the game says {_rooms.Room?.Id}")}, floor off by {(_you.GlobalPosition.Y - r.Floor) * 100:F0} cm");
                await Picture(folder, "05_" + r.Kind);
                if (r.Kind is not ("living" or "bathroom")) continue;
                _look.Walls = 1; await Tick(5); await Picture(folder, $"05_{r.Kind}_open");
                _look.Walls = 0; _look.Style = 1; await Tick(10); await Picture(folder, $"05_{r.Kind}_high"); _look.Style = 0;
            }
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            int frames = 0; t0 = Time.GetTicksMsec();
            while (Time.GetTicksMsec() - t0 < 3000) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); frames++; }
            GD.Print($"[Rooms] {frames / 3} fps indoors");

            // and out
            _you.Position = b.ToScene(door.Position - door.Out * 1.2f); _eye.Jump(); await Tick(20);
            ok = await WalkTo(b.ToScene(door.Position + door.Out * 5), 8);
            await Tick(60);
            var (x, y, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
            GD.Print($"[Rooms] out again: {ok && _rooms.Here == null}, {y - _world.Height(x, z):F2} m over the ground");
            await Picture(folder, "06_out");
        }
        catch (Exception e) { GD.PushError("[Rooms] " + e); }
        GetTree().Quit();
    }
}
