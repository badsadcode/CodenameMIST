using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Core;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--state: how long your breath, your wakefulness and your warmth last, then the same in the game: running, carrying,
/// being afraid, sleeping in a real bed, and standing in a real lake. Its own save file.</summary>
public partial class Main
{
    private async Task StateTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[State] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        // seconds until something is so, in steps of a tenth
        double Until(Body b, Around a, Func<Body, bool> so, double most = 100000, bool asleep = false) { double t = 0; while (!so(b) && t < most) { b.Food = b.Water = 90; b.Feel(0.1f, a, asleep); t += 0.1; } return t; }
        try
        {
            while (_you!.Frozen) await Tick(1);

            // on paper
            var run = new Around(Rules.Sprint, false, false, false, 0, 0); var still = new Around(0, false, false, false, 0, 0);
            var b = new Body(); double sprint = Until(b, run, x => !x.CanSprint), back = Until(b, still, x => x.Breath > 95);
            var h = new Body(); double heavy = Until(h, run with { Kilos = 11 }, x => !x.CanSprint);
            var t = new Body { Rest = 5 }; t.Breath = 0; double tired = Until(t, still, x => x.Breath > 95);
            GD.Print($"[Lasts] sprinting {sprint:0} s, with 11 kilos {heavy:0} s; breath back in {back:0} s, worn out {tired:0} s");
            Check("a load shortens the sprint, tiredness the recovery", heavy < sprint * 0.8 && tired > back * 1.5);
            var w = new Body(); double awake = Until(w, still, x => x.Drowsy.Level >= 2), feet = Until(w, still, x => x.Rest <= 0), night = Until(w, still, x => x.Rest >= 100, asleep: true);
            GD.Print($"[Lasts] tired after {awake / 60:0} minutes awake, asleep on your feet after {(awake + feet) / 60:0}; a night is {night / 60:0} minutes");
            var told = new List<string>();
            foreach (var (name, air, wet) in new[] { ("7 degrees, dry", 7f, 0f), ("7 degrees, soaked", 7f, 1f), ("-10 degrees, dry", -10f, 0f), ("-10 degrees, soaked", -10f, 1f) })
            {
                Rules.Outdoors.Value = air; var c = new Body { Wet = wet }; double to = Until(c, still, x => x.Chilled.Level >= 3 || x.Dead, 7200), dead = c.Chilled.Level >= 3 ? to + Until(c, still, x => x.Dead, 7200) : 0;
                told.Add($"{name}: {(c.Dead ? $"freezing after {to / 60:0} min, dead of {c.Cause} after {dead / 60:0}" : to < 7200 ? $"freezing after {to / 60:0} min, but alive after {(to + 7200) / 60:0}" : c.Chilled.Word == "" ? "fine" : c.Chilled.Word)}");
            }
            Rules.Normal(); GD.Print($"[Lasts] standing outside: {string.Join("; ", told)}");
            Check("normal weather doesn't kill; deep frost does", told[0].EndsWith("fine") && told[2].Contains("dead of cold"));

            // running till you can't
            var you = _stash.You;
            async Task<float> Speed(int ticks) { float top = 0; _you.Sprinting = true; _march = _aim = _eye.Right * (_side = -_side); for (int i = 0; i < ticks; i++) { await Tick(1); if (i > 20) top = MathF.Max(top, (_you.Moved with { Y = 0 }).Length()); } _march = Vector3.Zero; _you.Sprinting = false; await Tick(15); return top; }
            float fresh = await Speed(60); you.Breath = 8; float winded = await Speed(60); you.Breath = 0; Rules.RecoverSeconds.Value = 100000; float spent = await Speed(60); Rules.Normal();
            Check("sprint, then only a jog, then only a walk", fresh > 6 && winded is > 3.4f and < 4.4f && spent < 2, $"{fresh:0.0}, {winded:0.0}, {spent:0.0} m/s");
            you.Breath = 100; while (_stash.Pack.Weight < 13.4f && _stash.Pack.Add("beans", 1, squeeze: false) > 0) { } await Tick(10);
            float laden = await Speed(60); Check("a full backpack: no sprint, and slower", laden is > 2.5f and < 3.8f && you.Loaded.Level == 3, $"{_stash.Pack.Weight:0.0} kg, {laden:0.0} m/s, \"{you.Loaded.Word}\"");
            _stash.Pack.Stacks.Clear();
            _stash.Pack.Add("hammer", 1); await Tick(10); you.Breath = 100; Strike(); Check("a hammer blow takes breath", you.Breath is < 95 and > 92); for (int i = 0; i < 200 && _swing != null; i++) await Tick(1);

            // fear
            _horde.Harmless = true; var at = _you.GlobalPosition;
            for (int i = 0; i < 3; i++) { var p = at + _eye.Right.Rotated(Vector3.Up, (i - 1) * 0.5f) * 4; var (x, _, z) = WorldOrigin.ToWorld(p); _horde.Put($"test/f{i}", WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.05, z)).Face(at - p); }
            _aim = _eye.Right; for (int i = 0; i < 360; i++) await Tick(1);
            float afraid = you.Fear, hands = you.Deft; you.Breath = 30; you.Rest = 25; you.Wet = 0.9f; you.Warm = 8; await Tick(5); await Picture(folder, "1_everything");
            Check("three of them on you: panic, and clumsy hands", afraid > 0.6f && hands < 0.9f, $"fear {afraid:0.00} \"{you.Afraid.Word}\", hands {hands:0.00}");
            _pack.Show(null); await Frames(4); await Picture(folder, "2_panel"); _pack.Hide();
            _horde.Jump(); for (int i = 0; i < 600; i++) await Tick(1);
            Check("it goes when they're gone", you.Fear < afraid - 0.3f, $"{you.Fear:0.00} after 10 s");
            var brave = new Body { Kills = 50 }; brave.Feel(5, still with { Threat = 1 }); var green = new Body(); green.Feel(5, still with { Threat = 1 });
            Check("one gets used to them", brave.Fear < green.Fear * 0.5f, $"{green.Fear:0.0}, after fifty {brave.Fear:0.0}");

            // a real bed
            var (house, ox, oz) = await EnterFlats();
            var bed = house.Model.Furniture.First(f => f.Kind is "bed_double" or "bed_single");
            you.Rest = 95; you.Wet = 0; you.Warm = 21; you.Breath = 100; you.Food = you.Water = 80; await StandBy(house, bed);
            Check("rested: no bed offered", !_prompt.Text.Contains("sleep") || !_prompt.Visible); Key_(Key.Z); await Frames(3); Check("\"You're not tired\"", !_asleep && _signs.Said.Contains("not tired"), _signs.Said);
            you.Rest = 10; await Tick(10); Check("tired: the bed is offered", _prompt.Visible && _prompt.Text.Contains("Z  sleep in the bed"), _prompt.Text.Replace("\n", " | ")); await Picture(folder, "3_bed");
            double clock = WorldClock.Seconds; ulong t0 = Time.GetTicksMsec(); Key_(Key.Z); await Frames(3); Check("Z puts you to bed", _asleep); await Tick(180); await Picture(folder, "4_asleep");
            for (int i = 0; i < 2400 && _asleep; i++) await Tick(1);
            double minutes = (WorldClock.Seconds - clock) / 60;
            Check("rested, a night later, and hungrier", !_asleep && you.Rest > 99 && minutes is > 16 and < 20 && you.Food < 62 && you.Water < 52 && you.Food > 45, $"{minutes:0} minutes passed in {(Time.GetTicksMsec() - t0) / 1000.0:0} s; food 80 to {you.Food:0}, water 80 to {you.Water:0}; \"{_signs.Said}\"");
            you.Rest = 10; await Tick(10); Key_(Key.Z); await Tick(60); bool was = _asleep; Key_(Key.W); await Frames(3); Check("any key wakes you", was && !_asleep);
            Key_(Key.Z); await Tick(30); was = _asleep; var one = _horde.Put("test/night", _you.GlobalPosition - _aim * 0.75f); one.Face(_aim); for (int i = 0; i < 240 && _asleep; i++) await Tick(1);
            Check("somebody in the room wakes you", was && !_asleep && _signs.Said.Contains("woke"), _signs.Said);
            you.Rest = 10; await Tick(30); Key_(Key.Z); await Frames(3); Check("no sleeping with it there", !_asleep && _signs.Said.Contains("after you"), _signs.Said); _horde.Jump();
            Rules.SleepNeeded.Value = 0; await Tick(10); Check("sleep can be switched off", you.Rest == 100 && Bed() == null); Rules.Normal();

            // a real lake
            (double X, double Z)? wet2 = null;
            for (double r = 350; r < 1500 && wet2 == null; r += 25)
                for (int i = 0; i < 40 && wet2 == null; i++) { double x = _start.X + Math.Cos(i * Math.Tau / 40) * r, z = _start.Z + Math.Sin(i * Math.Tau / 40) * r; float level = _world.Water(x, z); if (level > _world.Height(x, z) + 0.5f && !_world.InBuilding(x, z, 2)) wet2 = (x, z); }
            if (wet2 is not { } lake) Check("a lake to stand in", false);
            else
            {
                Travel(lake.X, lake.Z); while (_you.Frozen) await Tick(1);
                you.Wet = 0; await Tick(60); bool dry = you.Wet == 0;
                _you.Position = WorldOrigin.ToLocal(lake.X, _world.Height(lake.X, lake.Z) + 0.1, lake.Z); _eye.Jump(); await Tick(300);
                Check("water makes you wet, the bank doesn't", dry && you.Soaked.Level == 3, $"\"{you.Soaked.Word}\" after 5 s"); await Picture(folder, "5_wet");
            }
            _stash.Save(); var again = new Stash(_tests + "stash.json").You;
            Check("all of it is remembered", MathF.Abs(again.Wet - you.Wet) < 0.02f && MathF.Abs(again.Rest - you.Rest) < 0.5f && MathF.Abs(again.Warm - you.Warm) < 0.2f && again.Kills == you.Kills);
            GD.Print($"[State] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[State] " + e); }
        GetTree().Quit();
    }
    private int _side = 1;
}
