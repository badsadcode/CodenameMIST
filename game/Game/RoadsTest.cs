using System;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--roads=folder: real places where roads meet, by day and nearly from straight above, to see how they join: the same ones
/// every time, to compare before and after (--old: with the old roads; --bridge: only the bridge; --only=start,torun: only those; --ride: speed on the way, run it alone). Where Roadworks' roads lie, it also feels every half metre for
/// ground that comes through them, and for posts standing in them.</summary>
public partial class Main
{
    private static readonly (string Name, double Lat, double Lon)[] RoadPlaces =
    {
        ("start_crossroads", 52.20917, 21.06282), ("plac_konstytucji", 52.22215, 21.01630), ("rondo_dmowskiego", 52.22980, 21.01170), ("rondo_waszyngtona", 52.23890, 21.05190),
        ("plac_trzech_krzyzy", 52.22790, 21.02240), ("sadyba_streets", 52.18760, 21.06300), ("wiazowna_village", 52.17000, 21.30000), ("bialystok_centre", 53.13240, 23.15900),
        ("zakopane_roundabout", 49.29890, 19.95950), ("most_poniatowskiego", 52.23480, 21.03800), ("ursynow_carpark", 52.14950, 21.04560), ("sandomierz_old_town", 50.67940, 21.74900),
        ("krakow_mogilskie", 50.06600, 19.95970), ("wroclaw_grunwaldzki", 51.11170, 17.06060), ("gdansk_hucisko", 54.35140, 18.64420), ("poznan_kaponiera", 52.40780, 16.91110),
        ("katowice_rondo", 50.26440, 19.02360), ("torun_bridge", 53.00415, 18.60245), ("mikolajki", 53.80200, 21.57100), ("konotopa_motorways", 52.20050, 20.84250), ("lodz_piotrkowska", 51.75920, 19.45800), ("bialystok_piasta", 53.13500, 23.17500), ("tykocin", 53.20660, 22.77240), ("krakow_pit", 50.06665, 19.95832),
    };

    private async Task RoadsTest(string folder)
    {
        try
        {
            while (_you!.Frozen) await Tick(1);
            _look.Style = 1; _look.Darkness = 0; _look.Air = 3; _look.Tilt = 78; _look.Mist = 1; _you.TorchOn = false; _horde.Empty = true;
            foreach (var (name, lat, lon) in _args.ContainsKey("bridge") ? [] : _args.TryGetValue("only", out var some) ? RoadPlaces.Where(p => some.Split(',').Any(p.Name.StartsWith)) : RoadPlaces)
            {
                var p = BalticDrive.Core.Projection.ToWorld(lat, lon);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Travel(p.X, p.Z); while (_you.Frozen) await Tick(1);
                string took = $"there in {clock.Elapsed.TotalSeconds:F1} s";
                if (_args.ContainsKey("ride")) { await Ride(name, took); continue; }
                foreach (float zoom in new[] { 46f, 18f })
                {
                    _look.Zoom = zoom; _eye.Jump(); await Tick(50);
                    await Picture(folder, $"{name}_{zoom:0}");
                }
                GD.Print($"[Roads] {name}: {_where.Text.Split('\n')[0]}; {took}; {Through()}; {Meet()}; {NewRoads.Times()}");
            }
            if (!_args.ContainsKey("only")) await Bridge(folder);
            GD.Print($"[Roads] squares that came too early for our roads: {NewRoads.Late}{(NewRoads.Late > 0 ? "; WRONG" : "")}");
        }
        catch (Exception e) { GD.PushError("[Roads] " + e); }
        GetTree().Quit();
    }

    /// <summary>--ride: 45 s straight ahead at 9 m/s, faster than anybody runs, with everything loading on the way: does it stutter?</summary>
    private async Task Ride(string name, string took)
    {
        _look.Zoom = 18; _look.Tilt = 52; _eye.Jump(); await Tick(120);
        NewRoads.Times(); int late = NewRoads.Late;
        var pause = GC.GetTotalPauseDuration(); long made = GC.GetTotalAllocatedBytes();
        var frames = new System.Collections.Generic.List<double>();
        double ahead = 0; var from = WorldOrigin.ToWorld(_you!.GlobalPosition);
        var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
        while (clock.Elapsed.TotalSeconds < 45)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            double now = clock.Elapsed.TotalSeconds, dt = now - last; last = now; frames.Add(dt * 1000);
            ahead += Math.Min(dt, 0.1) * 9;
            _you.Position = WorldOrigin.ToLocal(from.X + ahead, _world.Height(from.X + ahead, from.Z) + 0.2, from.Z); _you.Velocity = Vector3.Zero;
        }
        frames.Sort();
        GD.Print($"[Ride] {name}: {took}; {ahead:F0} m, {frames.Count / 45.0:F0} fps, worst 1% {frames[(int)(frames.Count * 0.99)]:F1} ms, worst 0.1% {frames[(int)(frames.Count * 0.999)]:F1} ms, longest {frames[^1]:F0} ms, {frames.Count(f => f > 33)} frames over 33 ms; garbage {(GC.GetTotalAllocatedBytes() - made) / 1e9:F1} GB, everything stopped for {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds:F0} ms; {NewRoads.Times()}; too late {NewRoads.Late - late}");
    }

    /// <summary>Most Poniatowskiego: along its deck on foot, and then under it.</summary>
    private async Task Bridge(string folder)
    {
        _look.Tilt = 52; _look.Zoom = 24;
        var at = BalticDrive.Core.Projection.ToWorld(52.2348, 21.0380);
        Travel(at.X, at.Z); while (_you!.Frozen) await Tick(1);
        var ctx = new BalticDrive.Map.MapContext(_world);
        ctx.Reset(at.X, at.Z, -250, -250, 250, 250, withPoints: false);
        // a piece of the bridge with room to walk on, and a street or dry ground under another
        BalticDrive.Map.MapSeg? best = null; float far = float.MaxValue;
        foreach (var s in ctx.Segs)
        {
            if (!s.Road.IsBridge || s.Road.IsTram || s.Road.IsRail || s.Hw < 3) continue;
            float mx = (s.Ax + s.Bx) / 2, mz = (s.Az + s.Bz) / 2, d = mx * mx + mz * mz;
            if ((s.Ya + s.Yb) / 2 - ctx.Height(mx, mz, 0, out _) < 5 || !float.IsNaN(ctx.Water(mx, mz)) || d >= far) continue;
            far = d; best = s;
        }
        GD.Print($"[Bridge] {ctx.Segs.Count} pieces, of bridges {ctx.Segs.Count(s => s.Road.IsBridge && !s.Road.IsRail)}; widest {ctx.Segs.Where(s => s.Road.IsBridge && !s.Road.IsRail).Select(s => s.Hw).DefaultIfEmpty().Max():F1}, highest {ctx.Segs.Where(s => s.Road.IsBridge).Select(s => (s.Ya + s.Yb) / 2 - ctx.Height((s.Ax + s.Bx) / 2, (s.Az + s.Bz) / 2, 0, out _)).DefaultIfEmpty().Max():F1}; here {WorldOrigin.ToWorld(_you.GlobalPosition).X - at.X:F0}, {WorldOrigin.ToWorld(_you.GlobalPosition).Z - at.Z:F0}");
        if (best is not { } b) { GD.Print("[Bridge] WRONG: no bridge found"); return; }
        var along = new Vector3(b.Bx - b.Ax, 0, b.Bz - b.Az).Normalized();
        double wx = at.X + (b.Ax + b.Bx) / 2, wz = at.Z + (b.Az + b.Bz) / 2; float deck = (b.Ya + b.Yb) / 2;
        async Task Put(double x, double y, double z) { _you.Position = WorldOrigin.ToLocal(x, y, z); _you.Velocity = Vector3.Zero; _march = Vector3.Zero; _eye.Jump(); await Tick(60); }
        foreach (int way in new[] { 1, -1 })
        {
            await Put(wx, deck + 0.5, wz);
            double y0 = WorldOrigin.ToWorld(_you.GlobalPosition).Y, low = 99, high = -99, before = y0; var from = _you.GlobalPosition;
            if (way == 1) await Picture(folder, "bridge_on");
            _march = _aim = along * way; _you.Sprinting = true;
            for (int i = 0; i < 480; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                double y = WorldOrigin.ToWorld(_you.GlobalPosition).Y; low = Math.Min(low, y - before); high = Math.Max(high, y - before); before = y;
            }
            _march = Vector3.Zero; _you.Sprinting = false;
            GD.Print($"[Bridge] on the deck {(way == 1 ? "one way" : "the other")}: stood {y0 - deck:F2} m over the map's deck, ran {from.DistanceTo(_you.GlobalPosition):F0} m, at most {Math.Max(high, -low) * 100:F0} cm up or down in a step{(low < -0.5 ? "; WRONG, fell through" : "")}");
            if (way == 1) await Picture(folder, "bridge_end");
        }
        await Put(wx, _world.Height(wx, wz) + 0.2, wz); await Picture(folder, "bridge_under");
        GD.Print($"[Bridge] under it: {deck - WorldOrigin.ToWorld(_you.GlobalPosition).Y:F1} m of air");
        _look.Tilt = 78; _look.Zoom = 46; await Put(wx, deck + 0.5, wz); await Picture(folder, "bridge_above");
        // over the river, and where it comes down at Rondo Waszyngtona
        foreach (var (name, lat, lon) in new[] { ("bridge_river", 52.23620, 21.04290), ("bridge_east", 52.23745, 21.04760) })
        {
            var p = BalticDrive.Core.Projection.ToWorld(lat, lon);
            Travel(p.X, p.Z); while (_you.Frozen) await Tick(1);
            _look.Tilt = 78; _look.Zoom = 60; _eye.Jump(); await Tick(50); await Picture(folder, name);
            _look.Tilt = 45; _look.Zoom = 30; _eye.Jump(); await Tick(50); await Picture(folder, name + "_side");
            GD.Print($"[Bridge] {name}: {Through()}");
        }
    }

    /// <summary>Where the pieces of our roads meet near you: how level that is.</summary>
    private string Meet()
    {
        var space = _you!.GetWorld3D().DirectSpaceState;
        var (x, _, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
        float? Top(double px, double pz)
        {
            var p = WorldOrigin.ToLocal(px, WorldOrigin.ToWorld(_you.GlobalPosition).Y, pz);
            using var q = PhysicsRayQueryParameters3D.Create(p + Vector3.Up * 30, p + Vector3.Down * 30, BalticDrive.World.Bodies.Roads);
            var hit = space.IntersectRay(q);
            return hit.Count == 0 ? null : hit["position"].AsVector3().Y;
        }
        int both = 0, one = 0, steps = 0; float worst = 0; (double, double) where = default;
        foreach (var (ex, ez, alongX) in NewRoads.Edges(x, z, 130))
        {
            double dx = alongX ? 0 : 0.03, dz = alongX ? 0.03 : 0;
            var (a, b) = (Top(ex - dx, ez - dz), Top(ex + dx, ez + dz));
            if (a == null && b == null) continue;
            if (a == null || b == null) { one++; continue; }
            both++;
            float step = Math.Abs(a.Value - b.Value);
            if (step > 0.04f) steps++;
            if (step > worst) { worst = step; where = (ex - x, ez - z); }
        }
        return $"pieces meet at {both} spots, {one} with road on one side only, {steps} with a step over 4 cm (at most {worst * 100:F0} cm, at {where.Item1:F0}, {where.Item2:F0})";
    }

    /// <summary>How many spots near you are on our roads, and at how many the ground lies on top.</summary>
    private string Through()
    {
        var space = _you!.GetWorld3D().DirectSpaceState;
        int on = 0, under = 0, none = 0, said = 0; double off = 0; var offAt = Vector3.Zero; float worst = 0; var at = Vector3.Zero;
        for (float dx = -60; dx <= 60; dx += 0.5f)
            for (float dz = -60; dz <= 60; dz += 0.5f)
            {
                var p = _you.GlobalPosition + new Vector3(dx, 0, dz);
                var (x, _, z) = WorldOrigin.ToWorld(p);
                // (a step in from the edge: what is asked here is only exact to half a metre)
                if (!NewRoads.On || !NewRoads.OnIt(x, z) || !NewRoads.OnIt(x + 0.5, z) || !NewRoads.OnIt(x - 0.5, z) || !NewRoads.OnIt(x, z + 0.5) || !NewRoads.OnIt(x, z - 0.5)) continue;
                on++;
                float? Top(uint layer)
                {
                    using var q = PhysicsRayQueryParameters3D.Create(p + Vector3.Up * 30, p + Vector3.Down * 30, layer);
                    var hit = space.IntersectRay(q);
                    return hit.Count == 0 ? null : hit["position"].AsVector3().Y;
                }
                if (Top(BalticDrive.World.Bodies.Roads) is not { } road) { none++; continue; }
                double wrong = _world.Height(x, z) - (WorldOrigin.ToWorld(p).Y - p.Y + road);
                if (Math.Abs(wrong) > 0.06) { said++; if (Math.Abs(wrong) > Math.Abs(off)) { off = wrong; offAt = p; } }
                if (Top(BalticDrive.World.Bodies.Ground) is { } ground && ground > road + 0.005f) { under++; if (ground - road > worst) { worst = ground - road; at = p; } }
            }
        if (on == 0) return "old roads";
        return $"{(under + none > on / 1000 ? "WRONG, " : "")}{on} spots on the new roads, ground on top at {under} (at most {worst * 100:F0} cm{(worst > 0 ? $", at {at - _you.GlobalPosition:F1} from you" : "")}), nothing there at {none}, height said wrong at {said} (at most {off * 100:F0} cm, at {offAt - _you.GlobalPosition:F1})";
    }
}
