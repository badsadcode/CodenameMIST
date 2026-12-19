using System;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--roads=folder: real places where roads meet, by day and nearly from straight above, to see how they join: the same ones
/// every time, to compare before and after.</summary>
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
                GD.Print($"[Roads] {name}: {_where.Text.Split('\n')[0]}");
            }
        }
        catch (Exception e) { GD.PushError("[Roads] " + e); }
        GetTree().Quit();
    }
}
