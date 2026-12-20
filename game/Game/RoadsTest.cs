using System;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--roads=folder: real places where roads meet, by day and nearly from straight above, to see how they join: the same ones
/// every time, to compare before and after (--old: with the old roads; --bridge: only the bridge). Where Roadworks' roads lie, it also feels every half metre for
/// ground that comes through them, and for posts standing in them.</summary>
public partial class Main
{
    private static readonly (string Name, double Lat, double Lon)[] RoadPlaces =
    {
        ("start_crossroads", 52.20917, 21.06282), ("plac_konstytucji", 52.22215, 21.01630), ("rondo_dmowskiego", 52.22980, 21.01170), ("rondo_waszyngtona", 52.23890, 21.05190),
        ("plac_trzech_krzyzy", 52.22790, 21.02240), ("sadyba_streets", 52.18760, 21.06300), ("wiazowna_village", 52.17000, 21.30000), ("bialystok_centre", 53.13240, 23.15900),
        ("zakopane_roundabout", 49.29890, 19.95950), ("most_poniatowskiego", 52.23480, 21.03800), ("ursynow_carpark", 52.14950, 21.04560), ("sandomierz_old_town", 50.67940, 21.74900),
    };

    private async Task RoadsTest(string folder)
    {
        try
        {
            while (_you!.Frozen) await Tick(1);
            _look.Style = 1; _look.Darkness = 0; _look.Air = 3; _look.Tilt = 78; _look.Mist = 1; _you.TorchOn = false; _horde.Empty = true;
            foreach (var (name, lat, lon) in _args.ContainsKey("bridge") ? [] : RoadPlaces)
            {
                var p = BalticDrive.Core.Projection.ToWorld(lat, lon);
                Travel(p.X, p.Z); while (_you.Frozen) await Tick(1);
                foreach (float zoom in new[] { 46f, 18f })
                {
                    _look.Zoom = zoom; _eye.Jump(); await Tick(50);
                    await Picture(folder, $"{name}_{zoom:0}");
                }
                GD.Print($"[Roads] {name}: {_where.Text.Split('\n')[0]}; {Through()}");
            }
            await Bridge(folder);
        }
        catch (Exception e) { GD.PushError("[Roads] " + e); }
        GetTree().Quit();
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

    /// <summary>How many spots near you are on our roads, and at how many the ground lies on top.</summary>
    private string Through()
    {
        var space = _you!.GetWorld3D().DirectSpaceState;
        int on = 0, under = 0, none = 0; float worst = 0; var at = Vector3.Zero;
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
                if (Top(BalticDrive.World.Bodies.Ground) is { } ground && ground > road + 0.005f) { under++; if (ground - road > worst) { worst = ground - road; at = p; } }
            }
        if (on == 0) return "old roads";
        return $"{(under + none > on / 1000 ? "WRONG, " : "")}{on} spots on the new roads, ground on top at {under} (at most {worst * 100:F0} cm{(worst > 0 ? $", at {at - _you.GlobalPosition:F1} from you" : "")}), nothing there at {none}";
    }
}
