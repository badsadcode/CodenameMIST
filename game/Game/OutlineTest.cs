using System;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--outline=folder: the green outlines are fair: who gets one, who doesn't, and is it really on the screen? --cost: only how
/// much time they take; run that alone.</summary>
public partial class Main
{
    private async Task OutlineTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Outline] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            while (_you!.Frozen) await Tick(1);
            _look.Houses = 1; _look.Air = 3; _look.Darkness = 0.35f;      // (a house that hides you would open, and there'd be nothing to outline)
            _look.Mist = 1; _look.Zoom = 24; _you.TorchOn = false; await Tick(90);
            var start = _you.GlobalPosition;
            Vector3 Ground(Vector3 p) { var (x, _, z) = WorldOrigin.ToWorld(p); return WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.05, z); }
            bool Free(Vector3 p)
            {
                var (x, _, z) = WorldOrigin.ToWorld(p);
                if (_world.InBuilding(x, z, 0.8f) || _world.Water(x, z) > _world.Height(x, z)) return false;
                using var q = new PhysicsShapeQueryParameters3D { Shape = new CylinderShape3D { Radius = 0.4f, Height = 1.2f }, Transform = new Transform3D(Basis.Identity, p + Vector3.Up * 1.2f), CollisionMask = Bodies.Buildings | Bodies.Props };
                return _you.GetWorld3D().DirectSpaceState.IntersectShape(q, 1).Count == 0;
            }
            using var judge = new Infected("test/judge", _horde); _eye.World.AddChild(judge); judge.SetPhysicsProcess(false); judge.Position = start + Vector3.Down * 50;
            bool Sees(Vector3 a, Vector3 b) => judge.Sees(a + Vector3.Up * 1.6f, b + Vector3.Up * 1.55f, false);
            // you and a spot 7 m off, both behind a house; one 16 m off, there too; one on the other side of the house
            Vector3 you = default, near = default, far = default, other = default; bool found = false;
            for (int r = 8; r < 90 && !found; r += 3)
                for (int k = 0; k < 24 && !found; k++)
                {
                    you = Ground(start + new Vector3(MathF.Cos(k * MathF.Tau / 24), 0, MathF.Sin(k * MathF.Tau / 24)) * r);
                    if (!Free(you) || !_outlines.Hidden(you, true) || _night.Lit(you, 22)) continue;
                    Vector3? Spot(float d, Func<Vector3, bool> good)
                    {
                        for (int a = 0; a < 48; a++) { var p = Ground(you + new Vector3(MathF.Cos(a * MathF.Tau / 48), 0, MathF.Sin(a * MathF.Tau / 48)) * d); if (Free(p) && good(p)) return p; }
                        return null;
                    }
                    if (Spot(7, p => _outlines.Hidden(p, true) && Sees(you, p)) is not { } a1 || Spot(16, p => _outlines.Hidden(p, true) && Sees(you, p) && !_night.Lit(p, 18)) is not { } b1) continue;
                    if ((Spot(9, p => _outlines.Hidden(p, true) && !Sees(you, p)) ?? Spot(14, p => _outlines.Hidden(p, true) && !Sees(you, p))) is not { } c1) continue;
                    (near, far, other, found) = (a1, b1, c1, true);
                }
            Check("a place behind a house to try it at", found); if (!found) return;
            int named = 0;
            async Task<Infected> One(Vector3 at, bool facing = true, bool torch = false)
            {
                _horde.Jump(); _you.TorchOn = torch; _march = Vector3.Zero;
                _you.Position = you; _you.Velocity = Vector3.Zero; _aim = ((at - you) with { Y = 0 }).Normalized() * (facing ? 1 : -1);
                await Tick(45);
                var i = _horde.Put($"test/{named++}", at); i.Face((at - you) with { Y = 0 });       // looking away: it stays where it is
                _eye.Jump(); await Tick(30);
                return i;
            }
            bool Has(Infected i) => _outlines.Shown.Contains(i);
            // green on the screen, near somebody
            async Task<int> Green(Vector3 at)
            {
                await RenderingServer.Singleton.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var img = GetViewport().GetTexture().GetImage(); var s = _eye.OnScreen(at + Vector3.Up * 0.9f) * new Vector2(img.GetWidth(), img.GetHeight());
                int n = 0, reach = (int)(1.4f / _look.Zoom * img.GetHeight());
                for (int y = Math.Max(0, (int)s.Y - reach); y < Math.Min(img.GetHeight(), s.Y + reach); y++)
                    for (int x = Math.Max(0, (int)s.X - reach); x < Math.Min(img.GetWidth(), s.X + reach); x++) { var c = img.GetPixel(x, y); if (c.G > 0.55f && c.G > c.R * 1.7f && c.G > c.B * 1.5f) n++; }
                return n;
            }
            if (_args.ContainsKey("cost"))
            {
                DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled); Engine.MaxFps = 0; _you.Aiming = true;
                foreach (int style in new[] { 0, 1 })
                    for (int round = 0; round < 3; round++)
                        foreach (bool on in new[] { true, false })
                        {
                            _look.Style = style; Rules.Outlined.Value = on ? 1 : 0; await One(near); await Tick(60);
                            int shown = _outlines.Shown.Count() + (_outlines.Self ? 1 : 0);
                            ulong t0 = Time.GetTicksUsec(); int n = 0;
                            while (Time.GetTicksUsec() - t0 < 4_000_000) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); n++; }
                            GD.Print($"[Cost] {(style == 0 ? "pixels" : "high fidelity")}, {(on ? "with" : "without")} outlines ({shown} shown): {4000.0 / n:F2} ms a frame");
                        }
                return;
            }
            var i = await One(near);
            Check("hidden by a house, 7 m off in the dark, and you face it: outlined", Has(i)); int green = await Green(i.GlobalPosition);
            Check("and it's on the screen", green > 20, $"{green} green points"); Check("you're hidden too: outlined", _outlines.Self); await Picture(folder, "1_seen");
            _look.Style = 1; await Tick(30); green = await Green(i.GlobalPosition); Check("in high fidelity as well", green > 60, $"{green} green points"); await Picture(folder, "2_high_fidelity"); _look.Style = 0; await Tick(20);
            i = await One(near, facing: false); Check("your back turned: nothing", !Has(i)); green = await Green(i.GlobalPosition); Check("and nothing green on the screen", green == 0, $"{green}"); await Picture(folder, "3_back_turned");
            i = await One(far); Check("16 m off in the dark: nothing", !Has(i), $"you see {_outlines.Reach(i.GlobalPosition):0} m there");
            i = await One(far, torch: true); Check("16 m off in your torch's light: outlined", Has(i), $"you see {_outlines.Reach(i.GlobalPosition):0} m there");
            _look.Zoom = 40; await Tick(60); var seen = _eye.OnScreen(i.GlobalPosition + Vector3.Up);
            if (seen.X is > 0.05f and < 0.95f && seen.Y is > 0.05f and < 0.95f) { green = await Green(i.GlobalPosition); Check("and it's on the screen", green > 8, $"{green} green points"); }
            else Check("it's on the screen at all, from further back", false, $"at {seen}");
            await Picture(folder, "4_torch"); _look.Zoom = 24;
            i = await One(far, facing: false, torch: true); Check("the torch pointing away: nothing", !Has(i));
            i = await One(other); Check("round the corner, a wall between you: nothing", !Has(i)); await Picture(folder, "5_round_the_corner");
            i = await One(near); Rules.Outlined.Value = 0; await Tick(40); Check("switched off in the settings: nothing, you neither", !Has(i) && !_outlines.Self); Rules.Outlined.Value = 1;
            i = await One(near); _horde.Jump(); await Tick(30); Check("gone from the world, gone from the list", !_outlines.Shown.Any());
            // where nothing hides you
            you = start; bool open = false;
            for (int r = 0; r < 60 && !open; r += 4) for (int k = 0; k < 16 && !open; k++)
            {
                you = Ground(start + new Vector3(MathF.Cos(k * MathF.Tau / 16), 0, MathF.Sin(k * MathF.Tau / 16)) * r);
                if (!Free(you) || _outlines.Hidden(you)) continue;
                for (int a = 0; a < 24 && !open; a++) { near = Ground(you + new Vector3(MathF.Cos(a * MathF.Tau / 24), 0, MathF.Sin(a * MathF.Tau / 24)) * 6); open = Free(near) && !_outlines.Hidden(near) && Sees(you, near); }
            }
            i = await One(near); Check("in the open, where you see it anyway: nothing, you neither", open && _outlines.CanSee(i) && !Has(i) && !_outlines.Self); await Picture(folder, "6_open");
        }
        catch (Exception e) { wrong++; GD.PushError("[Outline] " + e); }
        finally { if (!_args.ContainsKey("cost")) GD.Print(wrong == 0 ? "[Outline] all fine" : $"[Outline] {wrong} WRONG"); GetTree().Quit(); }
    }
}
