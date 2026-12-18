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

    private async Task RoomsTest(string folder)
    {
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var (px, _, pz) = WorldOrigin.ToWorld(_you.GlobalPosition);
            var near = Rooms.Known.Values.Where(k => Rooms.Open.Contains(k.Shell.Style)).OrderBy(k => (k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)).Skip(int.Parse(_args.GetValueOrDefault("which", "0"))).First();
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

            // up the stairs: every flight from its bottom to its top
            var flights = m.Colliders.Where(c => c.AxisY.Y < 0.98f && c.Centre.Y > m.Floor && c.Half.X < 1.5f).Select(c =>
            {
                var z = NVec3.Cross(c.AxisX, c.AxisY) * c.Half.Z;
                if (z.Y < 0) z = -z;
                var flat = NVec3.Normalize(new NVec3(z.X, 0, z.Z));
                return (Low: c.Centre - z - flat * 0.3f, High: c.Centre + z + flat * 0.6f);      // well onto the landing at the top
            }).OrderBy(f => f.Low.Y).ToList();
            int climbed = 0, storeys = m.Levels - 1;
            while (_you.GlobalPosition.Y < m.Floor + storeys * m.StoreyHeight - 0.5f && climbed < storeys * 3)
            {
                // the next flight starts where you stand
                var here = b.ToBuilding(_you.GlobalPosition);
                var f = flights.Where(f => MathF.Abs(f.Low.Y + 0.15f - here.Y) < 0.6f).OrderBy(f => (f.Low - here).Length()).FirstOrDefault();
                if (f == default) { GD.Print($"[Rooms] no flight up from {here.Y - m.Floor:F2} m"); break; }
                float was = _you.GlobalPosition.Y;
                bool bottom = await WalkTo(b.ToScene(f.Low), 8), top = await WalkTo(b.ToScene(f.High), 8);
                if (_you.GlobalPosition.Y < was + 0.8f)
                {
                    GD.Print($"[Rooms] flight {climbed + 1} failed: bottom {bottom}, top {top}, from {was - m.Floor:F2} to {_you.GlobalPosition.Y - m.Floor:F2} m; the flight goes {f.Low.Y - m.Floor:F2} to {f.High.Y - m.Floor:F2}; against layer {_you.Against}; {Holding()}");
                    break;
                }
                climbed++;
                if (climbed == 1) await Picture(folder, "03_landing");
            }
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
                _look.Walls = 1; await Tick(5); await Picture(folder, $"05_{r.Kind}_low");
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
