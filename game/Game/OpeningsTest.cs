using System;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--opens=folder: a building that hides you opens, one that doesn't stays whole; pictures of both, at a few spots.</summary>
public partial class Main
{
    private async Task OpeningsTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Opens] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            while (_you!.Frozen) await Tick(1);
            _look.Air = 3; _look.Darkness = 0.2f; _look.Mist = 1; _look.Zoom = 34; _you.TorchOn = false; _horde.Empty = true;
            var start = _you.GlobalPosition;
            Vector3 Ground(Vector3 p) { var (x, _, z) = WorldOrigin.ToWorld(p); return WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.05, z); }
            bool Free(Vector3 p) { var (x, _, z) = WorldOrigin.ToWorld(p); return !_world.InBuilding(x, z, 1) && !(_world.Water(x, z) > _world.Height(x, z)); }
            async Task Go(Vector3 p) { _march = Vector3.Zero; _aim = _eye.Ahead; _you.Position = p; _you.Velocity = Vector3.Zero; _eye.Jump(); await Tick(110); }

            await Go(start); _look.Houses = 1; await Tick(90);
            // hidden behind a house, by turns further off
            int tried = 0;
            for (int r = 8; r < 100 && tried < 3; r += 4)
                for (int k = 0; k < 20 && tried < 3; k++)
                {
                    var p = Ground(start + new Vector3(MathF.Cos(k * MathF.Tau / 20), 0, MathF.Sin(k * MathF.Tau / 20)) * r);
                    if (!Free(p) || !_outlines.Hidden(p, true)) continue;
                    tried++;
                    await Go(p); bool hidden = _outlines.Hidden(_you.GlobalPosition, true); int none = _openings.Count;
                    if (tried == 1) await Picture(folder, "1_whole");
                    _look.Houses = 0; await Tick(90);
                    Check($"spot {tried}, {r} m off: the house that hid you is open", hidden && none == 0 && _openings.Count > 0 && !_outlines.Hidden(_you.GlobalPosition, true), $"{_openings.Count} open");
                    await Picture(folder, $"{tried + 1}_open");
                    if (tried == 1)
                    {
                        var (x, _, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
                        int about = _world.Data.TileAt(x, z).Buildings.Count(b => !b.Ghost);
                        Check("and the others stay whole", _openings.Whole <= 3, $"{_openings.Whole} (in {_openings.Count} parts) of {about} on this piece of the map");
                        Check("you aren't outlined any more", !_outlines.Self);
                    }
                    _look.Houses = 1; await Tick(110); Check("set to open only from indoors: shut again", _openings.Count == 0, $"{_openings.Count}");
                    r += 12;
                }
            Check("places behind houses to try it at", tried > 0, $"{tried}");
            _look.Houses = 0;
            for (int r = 0; r < 80; r += 4)
            {
                var p = Ground(start + _eye.Right * r);
                if (!Free(p) || _outlines.Hidden(p) || _outlines.Hidden(p + _eye.Right * 1.4f) || _outlines.Hidden(p - _eye.Right * 1.4f) || _outlines.Hidden(p - _eye.Ahead * 1.4f)) continue;
                await Go(p); await Tick(60); Check("where nothing hides you every house is whole", _openings.Count == 0, $"{_openings.Count} open"); await Picture(folder, "5_in_the_open");
                break;
            }
        }
        catch (Exception e) { wrong++; GD.PushError("[Opens] " + e); }
        finally { GD.Print(wrong == 0 ? "[Opens] all fine" : $"[Opens] {wrong} WRONG"); GetTree().Quit(); }
    }
}
