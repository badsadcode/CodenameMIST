using System;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--roads=folder: real places where roads meet, by day and nearly from straight above, to see how they join: the same ones
/// every time, to compare before and after (--old: with the old roads). Where Roadworks' roads lie, it also feels every half metre for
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
            foreach (var (name, lat, lon) in RoadPlaces)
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
        }
        catch (Exception e) { GD.PushError("[Roads] " + e); }
        GetTree().Quit();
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
