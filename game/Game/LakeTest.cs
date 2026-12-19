using System;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--lake=folder: the nearest lake and the Vistula in both styles, by dusk and by torch, and what the waves cost. Run it with
/// nothing else running. --still: without waves, to compare.</summary>
public partial class Main
{
    private async Task LakeTest(string folder)
    {
        try
        {
            while (_you!.Frozen) await Tick(1);
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            _horde.Empty = true;
            foreach (var (name, lat, lon) in new[] { ("river", 52.1975, 21.0715), ("lake", 52.2080, 21.0900) })
            {
                var p = BalticDrive.Core.Projection.ToWorld(lat, lon);
                // the nearest place to stand with open water within a few metres
                (double X, double Z, Vector3 To)? bank = null;
                await Task.Run(() =>
                {
                    for (double r = 0; r < 2500 && bank == null; r += 12)
                        for (int i = 0; i < 36 && bank == null; i++)
                        {
                            double a = i * Math.Tau / 36, x = p.X + Math.Cos(a) * r, z = p.Z + Math.Sin(a) * r;
                            float level = _world.Water(x, z);
                            if (!(level > _world.Height(x, z) + 0.6f)) continue;
                            for (int k = 0; k < 16 && bank == null; k++)
                            {
                                double b = k * Math.Tau / 16;
                                for (double d = 4; d < 26; d += 1)
                                {
                                    double lx = x + Math.Cos(b) * d, lz = z + Math.Sin(b) * d;
                                    if (_world.Water(lx, lz) > _world.Height(lx, lz)) continue;
                                    if (_world.Height(lx, lz) - level < 1.5f && !_world.InBuilding(lx, lz, 3)) bank = (lx, lz, new Vector3((float)-Math.Cos(b), 0, (float)-Math.Sin(b)));
                                    break;
                                }
                            }
                        }
                });
                if (bank is not { } at) { GD.Print($"[Lake] no bank for the {name}"); continue; }
                Travel(at.X, at.Z); while (_you.Frozen) await Tick(1);
                _you.Position = WorldOrigin.ToLocal(at.X, _world.Height(at.X, at.Z) + 0.1, at.Z); _aim = at.To; _eye.Jump();
                foreach (var (how, style, dark, zoom) in new[] { ("torch", 0, 0.8f, 18), ("dusk", 0, 0.1f, 24), ("dusk_high", 1, 0.1f, 24) })
                {
                    _look.Style = style; _look.Darkness = dark; _look.Zoom = zoom;
                    await Tick(90); await Picture(folder, $"{name}_{how}");
                    if (how == "torch") { await Tick(40); await Picture(folder, $"{name}_{how}_later"); }
                    int frames = 0; ulong t = Time.GetTicksUsec();
                    while (Time.GetTicksUsec() - t < 3_000_000) { await Frames(1); frames++; }
                    GD.Print($"[Lake] {name} ({_world.Waters?.At(at.X + at.To.X * 12, at.Z + at.To.Z * 12, false)}), {how}: {frames / 3} fps; {_where.Text.Split('\n')[0]}");
                }
            }
        }
        catch (Exception e) { GD.PushError("[Lake] " + e); }
        GetTree().Quit();
    }
}
