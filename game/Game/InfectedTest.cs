using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--infected: where they live, what they notice, how they follow, and fighting with the real mouse. Its own save file.</summary>
public partial class Main
{
    private async Task InfectedTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Infected] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            while (_you!.Frozen) await Tick(1);
            var you = _stash.You;
            if (_args.TryGetValue("duels", out var with)) { await Duels(with); GetTree().Quit(); return; }
            if (_args.ContainsKey("crowd")) { await Crowd(folder); GetTree().Quit(); return; }

            // where they live
            foreach (var (name, lat, lon) in new[] { ("the start", 52.20917, 21.06282), ("Marszałkowska", 52.2250, 21.0150), ("Kampinos forest", 52.3300, 20.5500), ("the village of Wiązowna", 52.1700, 21.3000) })
            {
                var p = BalticDrive.Core.Projection.ToWorld(lat, lon);
                GD.Print($"[Live] within 78 m of {name}: {_horde.Around(p.X, p.Z, 78).Count()}; within 200 m: {_horde.Around(p.X, p.Z, 200).Count()}");
            }
            var fresh = new Horde(_you, _rooms, _stash, _world);
            Check("they live in the same places every time", fresh.Around(_start.X, _start.Z, 150).SequenceEqual(_horde.Around(_start.X, _start.Z, 150)));
            fresh.Free();

            // a stretch of open ground
            _you.TorchOn = false;
            var here = _you.GlobalPosition;
            var space = _you.GetWorld3D().DirectSpaceState;
            var way = Vector3.Right; float longest = 0;
            for (int i = 0; i < 36; i++)
            {
                var w = new Vector3(MathF.Cos(i * MathF.Tau / 36), 0, MathF.Sin(i * MathF.Tau / 36));
                using var q = PhysicsRayQueryParameters3D.Create(here + Vector3.Up * 0.9f, here + w * 40 + Vector3.Up * 0.9f, Bodies.Buildings | Bodies.Props | Bodies.Ground | Bodies.Roads);
                var hit = space.IntersectRay(q);
                float d = hit.Count > 0 ? hit["position"].AsVector3().DistanceTo(here) : 40;
                if (d > longest) (longest, way) = (d, w);
            }
            GD.Print($"[Infected] open ground: {longest:0} m");
            int named = 0;
            Infected One(float off, bool facing)
            {
                _horde.Jump();
                var (wx, _, wz) = WorldOrigin.ToWorld(here + way * off);
                var one = _horde.Put($"test/{named++}", WorldOrigin.ToLocal(wx, _world.Height(wx, wz) + 0.05, wz));
                one.Face(facing ? -way : way);
                return one;
            }
            void Back(bool torch = false)
            {
                _march = Vector3.Zero; _aim = way; _you.Position = here; _you.Velocity = Vector3.Zero;
                _you.Sneaking = _you.Sprinting = _you.Jogging = false; _you.TorchOn = torch; you.Health = 100; you.Food = you.Water = 80; you.Wounds.Clear(); you.CaughtAt = -1;
            }
            async Task Secs(double s) => await Tick((int)(s * 60));
            float Gap(Infected i) => i.GlobalPosition.DistanceTo(_you.GlobalPosition);
            Vector3 At(Infected i) => ((i.GlobalPosition - _you.GlobalPosition) with { Y = 0 }).Normalized();

            Back(); var a = One(10, false); await Secs(4);
            Check("standing still behind one: it doesn't notice", a.Now == Infected.State.Wander, a.Now.ToString());
            _you.Sneaking = true; _march = way; await Secs(4); _march = Vector3.Zero;
            Check("sneaking up behind it works", a.Now == Infected.State.Wander && Gap(a) < 7, $"{Gap(a):0.0} m away, {a.Now}");
            Back(); a = One(16, false); await Secs(0.5); _you.Sprinting = true; _march = -way; await Secs(1); _march = Vector3.Zero;
            Check("sprinting is heard from behind", a.Now != Infected.State.Wander, a.Now.ToString());
            Back(); a = One(18, true); await Secs(1.5); var dark = a.Now;
            Back(torch: true); a = One(18, true); await Secs(1.5);
            Check("at 18 m the torch gives you away, the dark hides you", dark == Infected.State.Wander && a.Now == Infected.State.Chase, $"dark: {dark}, torch: {a.Now}");

            // coming, and hitting
            Back(); a = One(9, true);
            for (int i = 0; i < 120 && a.Now != Infected.State.Chase; i++) await Tick(1);
            await Secs(0.5); var from = a.GlobalPosition; await Secs(2); float pace = a.GlobalPosition.DistanceTo(from) / 2;
            Check("it comes slower than you walk", pace > 0.9f && pace < Figure.Walk, $"{pace:0.00} m/s");
            await Picture(folder, "1_coming");
            for (int i = 0; i < 900 && you.Health > 99; i++) await Tick(1);
            Check("it hits", you.Health is < 94 and > 86, $"health {you.Health:0}"); await Picture(folder, "2_hit");
            float before = you.Health; await Secs(10);
            Check("and goes on", you.Health < before - 15, $"{(before - you.Health) / 10:0.0} health a second");
            you.Wounds.Clear(); you.Health = 100;
            _march = -way; await Secs(5); _march = Vector3.Zero;
            Check("you can walk away from it", Gap(a) > 1.6f, $"{Gap(a):0.0} m after 5 s");

            // bare hands: the real mouse and Space
            async Task Click()
            {
                var m = new Vector2(400, 300);
                foreach (bool down in new[] { true, false }) GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = m, GlobalPosition = m }, true);
                await Frames(2);
                for (int i = 0; i < 200 && _swing != null; i++) await Tick(1);
            }
            // waits for it, or walks up to it when it lies; then strikes until it's over
            async Task<int> Finish(Infected i, string? picture = null, bool once = false)
            {
                int blows = 0;
                for (int n = 0; n < 3600 && i.Now != Infected.State.Dead && !you.Dead && blows < 60; n++)
                {
                    _aim = At(i);
                    _march = i.Now == Infected.State.Down && Gap(i) > 1 ? _aim : Vector3.Zero;
                    await Tick(1);
                    if (_horde.InFront(1.2f).Count == 0) continue;
                    _march = Vector3.Zero; blows++; await Click();
                    if ((blows == 2 || once) && picture != null) await Picture(folder, picture);
                    if (once) break;
                }
                _march = Vector3.Zero;
                return blows;
            }
            Back(); a = One(5, true);
            for (int n = 0; n < 900 && _horde.InFront(1.2f).Count == 0; n++) { _aim = At(a); await Tick(1); }
            float gap = Gap(a); Key_(Key.Space); await Secs(0.9);
            Check("Space shoves it off", Gap(a) > gap + 0.4f || a.Now == Infected.State.Down, $"{gap:0.0} to {Gap(a):0.0} m, {a.Now}");
            ulong t0 = Engine.GetPhysicsFrames(); int count = await Finish(a, "3_fight");
            Check("bare hands and a boot can finish one", a.Now == Infected.State.Dead && !you.Dead, $"{count} blows, {(Engine.GetPhysicsFrames() - t0) / 60f:0} s, health left {you.Health:0}");
            Check("it's written down", _stash.Killed(a.Key)); await Secs(1); await Picture(folder, "4_dead");
            foreach (var arm in Arms)
            {
                Back(); _stash.Pack.Stacks.Clear(); _stash.Pack.Add(arm.Id, 1); a = One(4, true);
                count = await Finish(a);
                Check($"with {arm.Id}", a.Now == Infected.State.Dead, $"{count} blows, health left {you.Health:0}");
            }
            // four at once
            foreach (string? arm in new[] { "hammer", null })
            {
                Back(); _stash.Pack.Stacks.Clear(); if (arm != null) _stash.Pack.Add(arm, 1);
                One(5, true); var all = new List<Infected> { _horde.All[0] };
                foreach (float turn in new[] { 0.5f, -0.5f, 1f })
                {
                    var (wx, _, wz) = WorldOrigin.ToWorld(here + way.Rotated(Vector3.Up, turn) * 5.5f);
                    var more = _horde.Put($"test/{named++}", WorldOrigin.ToLocal(wx, _world.Height(wx, wz) + 0.05, wz)); more.Face(here - more.GlobalPosition); all.Add(more);
                }
                count = 0; bool shot = false;
                while (all.Any(i => i.Now != Infected.State.Dead) && !_you.Down && you.Health > 0 && count < 80)
                {
                    var next = all.Where(i => i.Now != Infected.State.Dead).OrderBy(i => (i.Now == Infected.State.Down ? 3 : 0) + Gap(i)).First();
                    count += await Finish(next, shot ? null : $"3b_four_{arm ?? "hands"}", once: true); shot = count > 2;
                }
                GD.Print($"[Infected] four at once with {arm ?? "bare hands"}, standing still: {all.Count(i => i.Now == Infected.State.Dead)} dead after {count} blows, health left {you.Health:0}");
                if (_you.Down) { Key_(Key.Enter); await Frames(3); while (_you.Frozen) await Tick(1); you = _stash.You; _you.Position = here; await Tick(5); }
            }
            _stash.Pack.Stacks.Clear();

            // a fence: you on one side, it on the other
            Back(); _horde.Jump();
            (Vector3 At, Vector3 Normal)? fence = null;
            for (int i = 0; i < 72 && fence == null; i++)
            {
                var w = new Vector3(MathF.Cos(i * MathF.Tau / 72), 0, MathF.Sin(i * MathF.Tau / 72));
                (Vector3, Vector3)? Wall(Vector3 from)
                {
                    using var q = PhysicsRayQueryParameters3D.Create(from + Vector3.Up * 0.6f, from + w * 25 + Vector3.Up * 0.6f, Bodies.Props | Bodies.Buildings);
                    var hit = space.IntersectRay(q);
                    if (hit.Count == 0) return null;
                    var at = hit["position"].AsVector3();
                    using var over = PhysicsRayQueryParameters3D.Create(at - w + Vector3.Up * 1.9f, at + w * 5 + Vector3.Up * 1.9f, Bodies.Props | Bodies.Buildings);
                    return space.IntersectRay(over).Count == 0 ? (at, hit["normal"].AsVector3()) : null;       // a fence: you can see over it
                }
                if (Wall(here) is not { } mid || MathF.Abs(mid.Item2.Y) > 0.2f) continue;
                var along = mid.Item2.Cross(Vector3.Up).Normalized();
                // long enough that it can't simply walk round it
                if (new[] { -4f, -2f, 2f, 4f }.All(o => Wall(here + along * o) is { } side && MathF.Abs((side.Item1 - mid.Item1).Dot(mid.Item2)) < 0.4f)) fence = mid;
            }
            if (fence is not { } f) Check("a fence to test", false);
            else
            {
                var n = (f.Normal with { Y = 0 }).Normalized();
                Vector3 Side(float off) { var (wx, _, wz) = WorldOrigin.ToWorld(f.At + n * off); return WorldOrigin.ToLocal(wx, _world.Height(wx, wz) + 0.05, wz); }
                _horde.Harmless = true; _you.Position = Side(1.6f); _aim = -n; await Tick(20);
                a = _horde.Put("test/fence", Side(-3)); a.Face(n);
                bool crossed = false, saw = false; float near = 99;
                for (int i = 0; i < 480; i++) { await Tick(1); saw |= a.Now == Infected.State.Chase; crossed |= (a.GlobalPosition - f.At).Dot(n) > 0.1f; near = MathF.Min(near, Gap(a)); }
                Check("a fence holds it", saw && !crossed, $"saw you: {saw}, came within {near:0.0} m, still behind it: {!crossed}");
                await Picture(folder, "4b_fence"); _horde.Harmless = false;
            }

            // indoors, by your footsteps
            _horde.Jump(); Back();
            var (house, ox, oz) = await EnterFlats();
            var door = house.Model.Entrances[0];
            _horde.Jump(); _horde.Harmless = true;
            var street = WorldOrigin.ToLocal(ox, _world.Height(ox, oz) + 0.1, oz);
            _you.Position = street; _eye.Jump(); await Tick(30);
            var outwards = new Vector3(door.Out.X, 0, door.Out.Z);
            a = _horde.Put("test/stairs", street + outwards * 3); a.Face(-outwards); await Tick(40);
            await WalkTo(house.ToScene(door.Position - door.Out * 1.5f), 8); await WalkTo(house.ToScene(door.Position - door.Out * 3f), 4);
            bool seenIn = false; float nearest = 99;
            for (int i = 0; i < 1500 && nearest > 1; i++) { await Tick(1); seenIn |= a.In == house; nearest = MathF.Min(nearest, Gap(a)); }
            Check("it follows you in through the door", seenIn && nearest < 1.2f, $"{nearest:0.0} m away, {a.Now}");
            await Picture(folder, "5_indoors");
            await WalkTo(house.ToScene(door.Position - door.Out * 1.5f), 4);
            int flights = await ClimbAll(house); nearest = 99; float top = _you.GlobalPosition.Y;
            for (int i = 0; i < 3000 && nearest > 1; i++) { await Tick(1); nearest = MathF.Min(nearest, Gap(a)); }
            Check("and up the stairs to the top", flights > 1 && nearest < 1.2f && MathF.Abs(a.GlobalPosition.Y - top) < 0.5f, $"{flights} flights, {nearest:0.0} m away, {a.Now}, {a.GlobalPosition.Y - house.Model.Floor:0.0} m up of {top - house.Model.Floor:0.0}");
            await Picture(folder, "5b_upstairs");

            // dead stay dead; the others come back
            Travel(_start.X, _start.Z); while (_you.Frozen) await Tick(1);
            _horde.Empty = false; await Secs(4);
            // (this test has died here before, and what rose of it is about too)
            var living = _horde.All.Where(i => !i.WasYou).Select(i => i.Key).ToList();
            Check("the street fills by itself, out of sight", living.Count > 2 && _horde.All.All(i => i.WasYou || Gap(i) > 20), $"{living.Count}");
            if (living.Count > 1)
            {
                _stash.Kill(living[0]); _stash.Save();
                Travel(_start.X, _start.Z); while (_you.Frozen) await Tick(1); await Secs(4);
                Check("a killed one doesn't come back", _horde.All.All(i => i.Key != living[0]) && _horde.All.Any(i => i.Key == living[1]));
                Check("also after loading", new Stash(_tests + "stash.json").Killed(living[0]));
            }
            _look.Zoom = 44; _eye.Jump(); await Tick(30); await Picture(folder, "6_street"); _look.Zoom = 18;

            // the end
            _horde.Jump(); _horde.Empty = true; _horde.Harmless = false; here = _you.GlobalPosition;
            Back(); you.Health = 6; a = One(3, true); for (int i = 0; i < 900 && !_you.Down; i++) await Tick(1);
            await Secs(4); await Picture(folder, "7_end");
            Check("it can be the end of you", _you.Down && _stash.Gone[^1].Cause == Body.ByInfected, _stash.Gone.LastOrDefault()?.Cause ?? "still standing");
            GD.Print($"[Infected] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[Infected] " + e); }
        GetTree().Quit();
    }

    /// <summary>--infected --duels=hammer (or hands): ten fights, standing still, against two and against four at once: how many you
    /// win and what's left of you. One fight says little: luck decides it.</summary>
    private async Task Duels(string with)
    {
        var here = _you!.GlobalPosition; int named = 0;
        foreach (int against in new[] { 2, 4 })
        {
            int won = 0, dead = 0; float left = 0, time = 0, breath = 0;
            for (int round = 0; round < 10; round++)
            {
                _horde.Jump(); _stash.SomebodyElse(); _you.Rise(); _signs.Over = null; _you.Position = here; _march = Vector3.Zero;
                if (with != "hands") _stash.Pack.Add(with, 1);
                var you = _stash.You;
                var all = new List<Infected>();
                for (int i = 0; i < against; i++)
                {
                    float t = (i - (against - 1) / 2f) * 0.5f;
                    var (x, _, z) = WorldOrigin.ToWorld(here + _eye.Right.Rotated(Vector3.Up, t) * (4.5f + i % 2));
                    var one = _horde.Put($"duel/{named++}", WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.05, z)); one.Face(here - one.GlobalPosition); all.Add(one);
                }
                int ticks = 0;
                for (; ticks < 2400 && all.Any(i => i.Now != Infected.State.Dead) && you.Health > 1; ticks++)
                {
                    var next = all.Where(i => i.Now != Infected.State.Dead).OrderBy(i => (i.Now == Infected.State.Down ? 3 : 0) + i.GlobalPosition.DistanceTo(_you.GlobalPosition)).First();
                    _aim = ((next.GlobalPosition - _you.GlobalPosition) with { Y = 0 }).Normalized();
                    if (_you.Down) break;
                    await Tick(1);
                    if (_swing == null && _horde.InFront(1.3f).Count > 0) Strike();
                }
                int killed = all.Count(i => i.Now == Infected.State.Dead); dead += killed;
                breath += you.Breath;
                if (killed == against) { won++; left += you.Health; time += ticks / 60f; }
            }
            GD.Print($"[Duel] {with} against {against}: won {won} of 10, {dead / 10f:0.0} killed on average{(won > 0 ? $"; when won, {left / won:0} health left after {time / won:0} s" : "")}; breath {breath / 10:0} at the end");
        }
    }

    /// <summary>What a crowd costs: the same street with none, a dozen and thirty, all after you. Run it with nothing else running.</summary>
    private async Task Crowd(string folder)
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        _horde.Harmless = true;
        foreach (int style in new[] { 0, 1 })
            foreach (int n in new[] { 0, 12, 30 })
            {
                _look.Style = style; _horde.Jump();
                for (int i = 0; i < n; i++)
                {
                    float t = i * MathF.Tau / n, r = 6 + i % 5 * 2;
                    var p = _you!.GlobalPosition + new Vector3(MathF.Cos(t) * r, 0, MathF.Sin(t) * r);
                    var (x, _, z) = WorldOrigin.ToWorld(p);
                    _horde.Put($"crowd/{i}", WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.05, z)).Face(_you.GlobalPosition - p);
                    await Frames(1);
                }
                await Tick(60);
                int frames = 0; ulong a = Time.GetTicksUsec();
                while (Time.GetTicksUsec() - a < 4_000_000) { await Frames(1); frames++; }
                GD.Print($"[Crowd] {(style == 0 ? "pixels" : "high fidelity")}, {n} infected: {frames / 4} fps");
                if (n == 30) await Picture(folder, $"crowd_{style}");
            }
    }
}
