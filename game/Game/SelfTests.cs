using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--kerbs: walks from the road onto the pavement and back at real kerbs round the start, and counts where the
/// figure gets stuck. Places with a wall, a post or a tree in the way are left out.</summary>
public partial class Main
{
    /// <summary>What the figure is touching, and the heights just ahead of it.</summary>
    private string Holding()
    {
        var said = new List<string>();
        said.Add($"against layer {_you!.Against}");
        var space = _you.GetWorld3D().DirectSpaceState;
        foreach (float d in new[] { 0f, 0.2f, 0.3f, 0.4f, 0.6f })
        {
            var at = _you.GlobalPosition + _march * d;
            var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 1.6f, at + Vector3.Down * 2, _you.CollisionMask);
            var hit = space.IntersectRay(q);
            said.Add(hit.Count == 0 ? $"{d} m ahead: nothing" : $"{d} m ahead: {(hit["position"].AsVector3().Y - _you.GlobalPosition.Y) * 100:F0} cm");
        }
        var (x, _, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
        var (lat, lon) = BalticDrive.Core.Projection.ToGeo(x, z);
        return string.Join("; ", said) + FormattableString.Invariant($"; speed {_you.Moved.Length():F2}, place {lat:F6},{lon:F6}");
    }

    /// <summary>Pushes the figure into house walls at a slant: it may slide along, but never faster than it walks.</summary>
    private async Task Walls()
    {
        var (hx, _, hz) = WorldOrigin.ToWorld(_you!.GlobalPosition);
        var space = _you.GetWorld3D().DirectSpaceState;
        int n = 0;
        foreach (var b in _world.Data.TileAt(hx, hz).Buildings.Where(b => b.Height > 5 && b.MaxX - b.MinX > 14))
        {
            if (n >= 6) break;
            var tile = _world.Data.TileAt(hx, hz);
            var mid = WorldOrigin.ToLocal(tile.OriginX + b.Cx, 0, tile.OriginZ + b.Cz);
            if (new Vector2(mid.X - _you.GlobalPosition.X, mid.Z - _you.GlobalPosition.Z).Length() > 110) continue;
            var from = mid + new Vector3(0, _world.Height(tile.OriginX + b.Cx, tile.OriginZ + b.Cz) + 1.2f, 45);
            var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, from + Vector3.Forward * 45, Bodies.Buildings));
            if (hit.Count == 0) continue;
            Vector3 at = hit["position"].AsVector3(), wall = hit["normal"].AsVector3() with { Y = 0 };
            if (wall.Length() < 0.9f) continue;
            wall = wall.Normalized();
            var (px, _, pz) = WorldOrigin.ToWorld(at + wall * 0.5f);
            // only where the wall is whole for as far as the figure slides: beside a pillar or a passage it just walks in
            var along = wall.Rotated(Vector3.Up, Mathf.Pi / 2);
            var gaps = new List<string>(); int open = 0;
            for (float s = -2.5f; s <= 2.5f; s += 0.25f)
            {
                var chest = WorldOrigin.ToLocal(px, _world.Height(px, pz) + 1, pz) + along * s;
                var ahead = space.IntersectRay(PhysicsRayQueryParameters3D.Create(chest, chest - wall * 3, Bodies.Buildings));
                float far = ahead.Count == 0 ? 99 : chest.DistanceTo(ahead["position"].AsVector3());
                if (far > 0.6f) open++;
                gaps.Add(far > 90 ? "-" : FormattableString.Invariant($"{far:F1}"));
            }
            if (open > 0) { GD.Print($"[Wall] not whole: left out ({px:F0}, {pz:F0}; metres to it every 25 cm: {string.Join(" ", gaps)})"); continue; }
            foreach (float turn in new[] { 30f, 60f })
            {
                _march = Vector3.Zero;
                _you.Position = WorldOrigin.ToLocal(px, _world.Height(px, pz) + 0.1, pz); _you.Velocity = Vector3.Zero;
                if (_you.TestMove(_you.GlobalTransform, Vector3.Up * 0.01f)) { GD.Print("[Wall] no room to stand there (entrance steps): left out"); continue; }
                _march = _aim = (-wall).Rotated(Vector3.Up, Mathf.DegToRad(turn));
                for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                var was = _you.GlobalPosition;
                for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                float speed = ((_you.GlobalPosition - was) with { Y = 0 }).Length() / 0.5f;
                GD.Print($"[Wall] pushing {turn:F0} degrees off straight: slides at {speed:F2} m/s; should be at most {Figure.Walk * MathF.Sin(Mathf.DegToRad(turn)):F2}{(speed > Figure.Walk * MathF.Sin(Mathf.DegToRad(turn)) * 1.05f ? $"; building {tile.OriginX + b.Cx:F0}, {tile.OriginZ + b.Cz:F0}, stood at {px:F1}, {pz:F1}, {was.DistanceTo(WorldOrigin.ToLocal(px, _world.Height(px, pz), pz)):F1} m from there when measured, wall hit {at.Y - WorldOrigin.ToLocal(px, _world.Height(px, pz), pz).Y:F1} m up; {Holding()}" : "")}");
            }
            n++;
        }
        _march = Vector3.Zero;
    }

    private async Task Tick(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Picture(string folder, string name)
    {
        System.IO.Directory.CreateDirectory(folder);
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(folder, name + ".png"));
    }

    /// <summary>--fences: over the real fences and walls round the start, with the key and on the run.</summary>
    private async Task Fences(string folder)
    {
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            _look.Zoom = 14;
            await FencesHere(folder);
            // then where the low ones are
            var (hx, _, hz) = WorldOrigin.ToWorld(_you.GlobalPosition);
            var tile = _world.Data.TileAt(hx, hz);
            var low = tile.Barriers.Where(f => f.Height is > 0.6f and < 1.25f && !f.Raised && f.Kind is not (BarrierKind.Hedge or BarrierKind.Guard or BarrierKind.Retaining)).ToArray();
            GD.Print($"[Fence] low ones in this square: {string.Join(", ", low.GroupBy(f => (f.Kind, f.Height)).Select(g => $"{g.Count()} of kind {g.Key.Kind}, {g.Key.Height:F1} m"))}");
            if (low.Length > 0)
            {
                var best = low.OrderByDescending(f => low.Count(o => MathF.Abs(o.X[0] - f.X[0]) < 100 && MathF.Abs(o.Z[0] - f.Z[0]) < 100)).First();
                Travel(tile.OriginX + best.X[0], tile.OriginZ + best.Z[0]);
                while (_you.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await FencesHere(folder);
            }
        }
        catch (Exception e) { GD.PushError("[Fence] " + e); }
        GetTree().Quit();
    }

    private async Task FencesHere(string folder)
    {
            var (hx, _, hz) = WorldOrigin.ToWorld(_you!.GlobalPosition);
            var tile = _world.Data.TileAt(hx, hz);
            var tally = new SortedDictionary<string, (int Tried, int Over)>();
            var shown = new HashSet<string>();
            foreach (var f in tile.Barriers.Where(f => !f.Raised && f.Kind is not (BarrierKind.Hedge or BarrierKind.CityWall or BarrierKind.Retaining)).OrderBy(f => f.Index % 17))
                for (int k = 0; k + 1 < f.X.Length; k += 3)
                {
                    double x = tile.OriginX + (f.X[k] + f.X[k + 1]) / 2, z = tile.OriginZ + (f.Z[k] + f.Z[k + 1]) / 2;
                    if (Math.Abs(x - hx) > 130 || Math.Abs(z - hz) > 130) continue;
                    var line = new Vector3(f.X[k + 1] - f.X[k], 0, f.Z[k + 1] - f.Z[k]);
                    if (line.Length() < 2) continue;
                    var across = new Vector3(-line.Z, 0, line.X).Normalized();
                    foreach (bool run in new[] { false, true })
                    {
                        string what = $"{f.Height:F1} m {(run ? "at a run" : "with Space")}";
                        if (tally.GetValueOrDefault(what).Tried >= 6) continue;
                        float back = run ? 3.5f : 0.8f;
                        double sx = x - across.X * back, sz = z - across.Z * back, ex = x + across.X * 1.2, ez = z + across.Z * 1.2;
                        if (_world.InBuilding(sx, sz, 0.8f) || _world.InBuilding(ex, ez, 0.8f)) continue;
                        _march = Vector3.Zero; _you.Sprinting = false;
                        _you.Position = WorldOrigin.ToLocal(sx, _world.Height(sx, sz) + 0.1, sz); _you.Velocity = Vector3.Zero; _aim = across;
                        await Tick(25);
                        if (_you.TestMove(_you.GlobalTransform, Vector3.Up * 0.01f)) continue;
                        bool went = false; float highest = 0, start = _you.GlobalPosition.Y;
                        if (run) { _march = across; _you.Sprinting = true; } else if (!(went = _you.TryClimb(across))) GD.Print($"[Fence] {what}: refused, {_you.WhyNot}");
                        for (int i = 0; i < (run ? 75 : 170); i++)
                        {
                            await Tick(1);
                            went |= _you.Climbing; highest = Math.Max(highest, _you.GlobalPosition.Y - start);
                            if (_you.Climbing && i % (run ? 5 : 12) == 0 && !shown.Contains(what)) { await Picture(folder, $"{what.Replace(' ', '_')}_{i:000}"); }
                        }
                        if (went) shown.Add(what);
                        else if (!run && shown.Add("refused " + what)) await Picture(folder, "refused_" + what.Replace(' ', '_'));
                        _march = Vector3.Zero; _you.Sprinting = false;
                        var (nx, ny, nz) = WorldOrigin.ToWorld(_you.GlobalPosition);
                        bool over = (nx - x) * across.X + (nz - z) * across.Z > 0.2, onGround = Math.Abs(ny - _world.Height(nx, nz)) < 0.6;
                        var t = tally.GetValueOrDefault(what);
                        tally[what] = (t.Tried + 1, t.Over + (went && over && onGround ? 1 : 0));
                        if (over && !onGround) GD.Print($"[Fence] {what}: ended {ny - _world.Height(nx, nz):F2} m off the ground");
                    }
                }
            foreach (var (what, t) in tally) GD.Print($"[Fence] {what}: {t.Over} of {t.Tried} got over");
    }

    /// <summary>--atlas: opens the map, looks at it from every height, then travels to Zakopane and back down the map.</summary>
    private async Task MapTest(string folder)
    {
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            _scripted = false;
            void Press(Key k) { foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = down }); }
            async Task Until(Func<bool> done, double most) { ulong end = Time.GetTicksMsec() + (ulong)(most * 1000); while (!done() && Time.GetTicksMsec() < end) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            var homeTile = _world.Data.TileAt(WorldOrigin.ToWorld(_you.GlobalPosition).X, WorldOrigin.ToWorld(_you.GlobalPosition).Z);
            GD.Print($"[Map] streets with names in this square: {homeTile.Roads.Count(r => r.Name.Length > 0)} of {homeTile.Roads.Length}, buildings with a street: {homeTile.Buildings.Count(b => b.Street.Length > 0)} of {homeTile.Buildings.Length}");
            ulong t0 = Time.GetTicksMsec();
            Press(Key.M);
            await Until(() => _map.Visible, 2);
            await Until(() => _map.AtlasReady, 560);
            GD.Print($"[Map] open {_map.Visible}, atlas ready {_map.AtlasReady} after {(Time.GetTicksMsec() - t0) / 1000.0:F1} s");
            var (hx, _, hz) = WorldOrigin.ToWorld(_you.GlobalPosition);
            foreach (var (scale, name) in new[] { (1.0, "streets"), (4.0, "district"), (12.0, "city"), (60.0, "county") })
            {
                _map.Look(hx, hz, scale);
                for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                ulong s0 = Time.GetTicksMsec(); await Until(() => _map.Settled, 30);
                for (int i = 0; i < 60; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                GD.Print($"[Map] {name}: drawn in {(Time.GetTicksMsec() - s0) / 1000.0:F1} s"); await Picture(folder, "map_" + name);
            }
            Press(Key.Home); await Until(() => _map.Settled && _map.ScaleNow > 300, 10);
            await Picture(folder, "map_poland");
            // T, with the mouse in the middle of the map, over Zakopane
            var (zx, zz) = BalticDrive.Core.Projection.ToWorld(49.2945, 19.9540);
            _map.Look(zx, zz, 3);
            var mid = _map.Size / 2;
            Input.ParseInputEvent(new InputEventMouseMotion { Position = mid, GlobalPosition = mid });
            for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Press(Key.T); t0 = Time.GetTicksMsec();
            await Until(() => _you.Frozen, 2); await Until(() => !_you.Frozen, 60);
            for (int i = 0; i < 90; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var (x, y, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
            GD.Print($"[Map] {(Time.GetTicksMsec() - t0 > 20000 ? "WRONG, far too slow: " : "")}travelled: {Math.Sqrt((x - zx) * (x - zx) + (z - zz) * (z - zz)):F0} m from the spot asked for, in {(Time.GetTicksMsec() - t0) / 1000.0:F1} s; {_world.WhereAmI(x, z)}, {y:F0} m up, above ground by {y - _world.Height(x, z):F2} m, map shut {!_map.Visible}");
            await Picture(folder, "travelled");
        }
        catch (Exception e) { GD.PushError("[Map] " + e); }
        GetTree().Quit();
    }

    private async Task Kerbs()
    {
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var (hx, _, hz) = WorldOrigin.ToWorld(_you.GlobalPosition);
            var tile = _world.Data.TileAt(hx, hz);
            var spots = new List<(double X, double Z, Vector3 Out, float Far)>();
            foreach (var r in tile.Roads.Where(r => r.Drivable && (r.WalkLeft || r.WalkRight)))
                for (int k = 2; k + 2 < r.X.Length; k += 2)
                {
                    double x = tile.OriginX + r.X[k], z = tile.OriginZ + r.Z[k];
                    if (Math.Abs(x - hx) > 90 || Math.Abs(z - hz) > 90) continue;
                    var along = new Vector3(r.X[k + 1] - r.X[k - 1], 0, r.Z[k + 1] - r.Z[k - 1]).Normalized();
                    var right = new Vector3(-along.Z, 0, along.X);
                    foreach (int side in new[] { -1, 1 })
                        if (side > 0 ? r.WalkRight : r.WalkLeft)      // straight across, and at a slant
                            spots.Add((x, z, (right * side + along * (k % 4 == 0 ? 0 : 1)).Normalized(), (r.HalfWidth + 1.4f) * (k % 4 == 0 ? 1 : 1.42f)));
                }
            int tried = 0, stuck = 0, walls = 0;
            float highest = 0;
            foreach (var s in spots.OrderBy(s => Math.Abs(Math.Sin(s.X * 12.9 + s.Z * 7.7))).ToList())
            {
                if (tried >= 40) break;
                Vector3 At(float d, float up) { double x = s.X + s.Out.X * d, z = s.Z + s.Out.Z * d; return WorldOrigin.ToLocal(x, _world.Height(x, z) + up, z); }
                Vector3 a = At(0.5f, 0.15f), b = At(s.Far, 0.15f);
                var high = new Transform3D(Basis.Identity, a + Vector3.Up * 0.6f);
                if (_you.TestMove(high, b - a) || _you.TestMove(new Transform3D(Basis.Identity, b + Vector3.Up * 0.6f), a - b)) continue;
                foreach (var (from, to, what) in new[] { (a, b, "up"), (b, a, "down") })
                {
                    _you.Position = from; _you.Velocity = Vector3.Zero; _march = Vector3.Zero;
                    for (int i = 0; i < 15; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                    var way = new Vector3(to.X - from.X, 0, to.Z - from.Z);
                    _march = _aim = way.Normalized();
                    bool there = false;
                    for (int i = 0; i < 60 * (way.Length() / 1.5f + 1) && !there; i++)
                    {
                        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                        highest = Math.Max(highest, _you.GlobalPosition.Y - Math.Max(from.Y, to.Y));
                        there = (_you.GlobalPosition - from).Dot(_march) > way.Length() - 0.4f;
                    }
                    tried++;
                    if (there) continue;
                    bool wall = _you.Against is Bodies.Buildings or Bodies.Props;
                    if (wall) { walls++; continue; }
                    stuck++;
                    GD.Print($"[Kerb] stuck going {what} after {(_you.GlobalPosition - from).Dot(_march):F1} of {way.Length():F1} m: {Holding()}");
                }
            }
            await Walls();
            GD.Print($"[Kerb] {tried} crossings, stuck {stuck} times, met a wall or a post {walls} times; never more than {highest * 100:F0} cm above the higher side");
        }
        catch (Exception e) { GD.PushError("[Kerb] " + e); }
        GetTree().Quit();
    }
}
