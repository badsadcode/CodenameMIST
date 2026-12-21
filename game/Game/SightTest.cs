using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--sight=folder: what is black, what is dimmed, what is shown, and who; indoors in the dark and by torch; what is kept.
/// --cost: only how much time it takes; run that alone.</summary>
public partial class Main
{
    private async Task SightTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Sight] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            while (_you!.Frozen) await Tick(1);
            _look.Air = 3; _look.Darkness = 0.2f; _look.Mist = 1; _look.Zoom = 40; _you.TorchOn = false; _horde.Empty = true;
            Vector3 Ground(Vector3 p) { var (x, _, z) = WorldOrigin.ToWorld(p); return WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.05, z); }
            if (_args.ContainsKey("cost")) { await SightCost(); return; }

            // the longest clear way from here, and the nearest wall
            var here = _you.GlobalPosition; var space = _you.GetWorld3D().DirectSpaceState;
            var way = Vector3.Right; var walled = Vector3.Zero; float longest = 0, nearest = 99;
            for (int k = 0; k < 72; k++)
            {
                var w = new Vector3(MathF.Cos(k * MathF.Tau / 72), 0, MathF.Sin(k * MathF.Tau / 72));
                using var q = PhysicsRayQueryParameters3D.Create(here + Vector3.Up * 1.6f, here + w * 40 + Vector3.Up * 1.6f, Bodies.Buildings);
                var hit = space.IntersectRay(q);
                float d = hit.Count > 0 ? hit["position"].AsVector3().DistanceTo(here + Vector3.Up * 1.6f) : 40;
                if (d > longest) (longest, way) = (d, w);
                if (d < nearest && !_horde.SeeThrough(here + w * d)) (nearest, walled) = (d, w);
            }
            async Task Turn(Vector3 to) { _march = Vector3.Zero; _aim = to; await Tick(100); }
            async Task<float> Bright(Vector3 at)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var img = GetViewport().GetTexture().GetImage();
                var s = _eye.OnScreen(at) * new Vector2(img.GetWidth(), img.GetHeight());
                float sum = 0; int n = 0;
                for (int y = (int)s.Y - 6; y <= s.Y + 6; y++)
                    for (int x = (int)s.X - 6; x <= s.X + 6; x++)
                        if (x >= 0 && y >= 0 && x < img.GetWidth() && y < img.GetHeight()) { var c = img.GetPixel(x, y); sum += c.R + c.G + c.B; n++; }
                return n == 0 ? -1 : sum / n / 3;
            }
            Vector3 front = Ground(here + way * MathF.Min(13, longest - 2)), back = Ground(here - way * 9), beyond = Ground(here + walled * (nearest + 4));
            GD.Print($"[Sight] clear for {longest:0} m one way, a wall {nearest:0.0} m off another");

            await Turn(way); _sight.Forget(); await Tick(60);
            Check("in front of you: seen", _sight.Sees(front));
            Check("9 m behind you: not seen, not known", !_sight.Sees(back) && !_sight.Knows(back));
            Check("2 m behind you: noticed", _sight.Sees(here - way * 2));
            Check("behind a wall: not known", !_sight.Knows(beyond));
            float black = await Bright(back), full = await Bright(front); await Picture(folder, "1_first_look");
            Check("never seen is black on the screen", black is >= 0 and < 0.03f && black < full * 0.3f, $"{black:F3}, in front {full:F3}");
            await Turn(-way); float dim = await Bright(front); await Picture(folder, "2_turned_round");
            Check("turned round: what was seen is remembered, not seen", _sight.Knows(front) && !_sight.Sees(front));
            Check("and dimmed, not black", dim > black * 1.5f && dim < full * 0.85f, $"{full:F3} to {dim:F3}");

            // somebody there
            _horde.Harmless = true;
            var one = _horde.Put("test/sight", front); one.Face(way); await Tick(60);
            Check("somebody in a remembered place isn't shown", !one.Visible, $"{one.Shown:F2}");
            await Turn(way);
            Check("look at the place, and there they are", one.Visible && one.Shown > 0.95f, $"{one.Shown:F2}"); await Picture(folder, "3_somebody");
            _aim = -way; for (int k = 0; k < 120 && one.Shown > 0.6f; k++) await Tick(1);
            Check("look away: they fade", one.Shown is > 0.05f and < 0.95f, $"{one.Shown:F2}"); await Tick(60);
            Check("and are gone", !one.Visible); _horde.Jump();

            // kept, and forgotten
            _sight.Reread(); Check("kept in the file", _sight.Knows(front) && !_sight.Knows(beyond));
            Rules.Remember.Value = 0; await Tick(30); float none = await Bright(front);
            Check("without memory a place you don't look at is black", none < 0.03f && none < dim, $"{none:F3}"); Rules.Remember.Value = 1;
            Rules.HideUnseen.Value = 0; await Tick(30); float all = await Bright(front);
            Check("switched off: everything is shown", all > dim * 1.1f, $"{all:F3}"); Rules.HideUnseen.Value = 1;
            _sight.Forget(); await Tick(20); Check("somebody new has seen nothing of it", !_sight.Knows(front));

            // indoors, in the dark
            Rooms.Inside? house = null;
            for (int k = 0; k < 600 && house == null; k++)
            {
                await Tick(1);
                house = _rooms.All.Where(i => i.Model.Entrances.Count > 0).OrderBy(i => i.Distance).FirstOrDefault();
                if (house == null && k % 40 == 39) { float a = k / 40 * 0.9f; _you.Position = Ground(here + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * (10 + k / 12)); }
            }
            Check("a building to go into", house != null);
            if (house == null) return;
            var door = house.Model.Entrances[0];
            Vector3 at = house.ToScene(door.Position), inwards = new(-door.Out.X, 0, -door.Out.Z);
            _look.Zoom = 24; _you.Position = at + Vector3.Up * 0.1f; _you.Velocity = Vector3.Zero; _eye.Jump(); await Tick(20);
            for (int k = 0; k < 120 && (_you.GlobalPosition - at).Dot(inwards) < 1.6f; k++) { _march = _aim = inwards; await Tick(1); }
            await Turn(inwards); _sight.Forget(); await Tick(60);
            Check("inside", _rooms.Here == house, _where.Text.Split('\n')[0]); await Picture(folder, "4_dark_room");
            int Known()
            {
                int n = 0;
                for (float x = -14; x <= 14; x += 0.5f)
                    for (float z = -14; z <= 14; z += 0.5f)
                    {
                        var p = _you.GlobalPosition + new Vector3(x, 0, z);
                        if (_rooms.Over(house, p) && _sight.Knows(p, _rooms.Storey)) n++;
                    }
                return n;
            }
            int without = Known(); _you.TorchOn = true;
            for (int k = 0; k < 8; k++) await Turn(inwards.Rotated(Vector3.Up, k * MathF.Tau / 8));
            int with = Known(); await Picture(folder, "5_torch_all_round");
            Check("in a dark building you see little without the torch", without > 0 && with > without * 1.3f, $"{without} squares, with the torch turned all round {with}");
            var level = house.Model.Rooms.Where(r => r.Id != _rooms.Room?.Id && MathF.Abs(r.Floor - _you.GlobalPosition.Y) < 1).ToList();
            int unknown = level.Count(r => !_sight.Knows(house.ToScene(new System.Numerics.Vector3(r.Centre.X, r.Floor, r.Centre.Z)), _rooms.Storey));
            Check("most rooms behind the walls stay unknown", level.Count == 0 || unknown * 2 > level.Count, $"{unknown} of {level.Count}");
        }
        catch (Exception e) { wrong++; GD.PushError("[Sight] " + e); }
        finally { if (!_args.ContainsKey("cost")) GD.Print(wrong == 0 ? "[Sight] all fine" : $"[Sight] {wrong} WRONG"); GetTree().Quit(); }
    }

    private async Task SightCost()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled); Engine.MaxFps = 0;
        for (int round = 0; round < 3; round++)
            foreach (bool on in new[] { true, false })
            {
                Rules.HideUnseen.Value = on ? 1 : 0; await Tick(60);
                var times = new List<double>(); ulong t0 = Time.GetTicksUsec(), last = t0;
                while (Time.GetTicksUsec() - t0 < 4_000_000)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    ulong t = Time.GetTicksUsec(); times.Add((t - last) / 1000.0); last = t;
                }
                times.Sort();
                GD.Print($"[Cost] {(on ? "with" : "without")} sight: {times.Average():F2} ms a frame, worst 1% {times[times.Count * 99 / 100]:F2} ms");
            }
    }
}
