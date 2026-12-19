using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BadBuilding.Interior;
using BalticDrive.Items;
using Godot;

namespace Mist;

/// <summary>--rules: the settings file: made, changed while the game runs, broken on purpose, and whether the settings really do
/// what they say. Its own file.</summary>
public partial class Main
{
    private async Task RulesTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Rules] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        string path = ProjectSettings.GlobalizePath(_tests + "sandbox.json");
        try
        {
            while (_you!.Frozen) await Tick(1);
            Check("no news from a new file", Rules.Open(path) == null && File.Exists(path));
            string fresh = File.ReadAllText(path);
            Check("every setting is in it, explained", Rules.All.All(r => fresh.Contains($"\"{r.Key}\": {r.Write(r.Normal)}") && fresh.Contains(r.About)), $"{Rules.All.Count} settings, {fresh.Split('\n').Length} lines");
            Check("normal values are within their limits, names are unique", Rules.All.All(r => r.Normal >= r.Min && r.Normal <= r.Max) && Rules.All.Select(r => r.Name).Distinct().Count() == Rules.All.Count);
            Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "sandbox.json"), fresh);

            // as the player does it: an editor saves the file, the game notices
            async Task<string> Saved(string text)
            {
                File.WriteAllText(path, text); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2 + wrong + _saves++));
                _news = "";
                for (int i = 0; i < 200 && _news == ""; i++) await Tick(1);
                return _news;
            }
            string With(string text, string key, string value)
            {
                int i = text.IndexOf($"\"{key}\": ", StringComparison.Ordinal), end = text.IndexOfAny([',', '\n'], i);
                return text[..i] + $"\"{key}\": {value}" + text[end..];
            }
            string news = await Saved(With(fresh, "how_many", "3"));
            Check("a change is noticed while playing, and said", Rules.HowMany == 3 && news.Contains("infected.how_many is now 3"), news);
            await Picture(folder, "1_said");
            news = await Saved(With(fresh, "kilos", "99999"));
            Check("too much is brought back within limits", Rules.PackHolds == 1000 && news.Contains("backpack.kilos can be 1 to 1000"), news);
            news = await Saved(With(fresh, "travel", "\"maybe\""));
            Check("nonsense is refused by name", Rules.Teleport.On && news.Contains("map.travel should be true or false"), news);
            await Saved(With(fresh, "walk", "1.5"));
            string broken = With(fresh, "walk", "1.7").Replace("\"moving\": {", "\"moving\": ");
            news = await Saved(broken);
            Check("a broken file changes nothing and says where", MathF.Abs(Rules.Walk - 1.5f) < 0.001f && news.Contains("line") && File.ReadAllText(path) == broken, news);
            news = await Saved(With(fresh, "hear_walking", "6").Replace("\"walk\": 1.8,", "\"wakl\": 2.5,"));
            Check("a misspelt name is pointed out", news.Contains("\"moving.wakl\" isn't a setting") && Rules.Walk == 1.8f, news);
            Rules.Open(path); string again = File.ReadAllText(path);
            Check("starting again: the missing one is added, yours are kept, even the misspelt", again.Contains("\"walk\": 1.8") && again.Contains("\"hear_walking\": 6") && again.Contains("\"wakl\": 2.5") && Rules.HearWalk == 6);
            Rules.Open(path); Check("and nothing more changes after that", File.ReadAllText(path) == again);

            // do they do what they say?
            Rules.Normal();
            async Task Set(params (Rule R, float V)[] to) { Rules.Normal(); foreach (var (r, v) in to) r.Value = v; Changed(); await Tick(2); }
            int Homes() => _horde.Around(_start.X, _start.Z, 300).Count();
            int normally = Homes(); await Set((Rules.HowMany, 0)); int none = Homes(); await Set((Rules.HowMany, 3)); int many = Homes();
            Check("infected.how_many", none == 0 && many > normally * 2 && many < normally * 4, $"{none}, {normally}, {many} within 300 m");

            var pieces = await Task.Run(() => Rooms.Known.Values.ToList().SelectMany(k => InteriorGenerator.Generate(k.Shell, out _) is { } m
                ? Rooms.SearchableIn(m).Select(x => { string? room = m.Rooms.FirstOrDefault(r => r.Id == x.Piece.Room)?.Kind; return new Spot(FormattableString.Invariant($"{k.X:F0},{k.Z:F0}/{x.Piece.Id}"), x.Piece.Kind, Stash.ListFor(x.Piece.Kind, x.Loot, room), room, default); }) : []).ToList());
            int Count(string kind) => pieces.SelectMany(Stash.Found).Where(s => (ItemDb.Get(s.Id)?.Category ?? "") == kind).Sum(s => s.Count);
            int food = Count("food"), tools = Count("tool");
            Check("loot at normal is what the lists say", pieces.Take(300).All(p => Stash.Found(p).SequenceEqual(LootTables.Roll(p.List, p.Room, p.Key))));
            await Set((Rules.LootFood, 0)); Check("loot.food 0: none, tools stay", Count("food") == 0 && Count("tool") == tools);
            await Set((Rules.LootFood, 2)); Check("loot.food 2: twice as much", MathF.Abs(Count("food") / (float)food - 2) < 0.1f && Count("tool") == tools, $"{food} to {Count("food")}");
            await Set((Rules.LootAll, 0.5f)); Check("loot.everything 0.5: about half", MathF.Abs(Count("food") / (float)food - 0.5f) < 0.12f, $"{food} to {Count("food")}");
            await Set((Rules.FoodSpoil, 0)); Check("loot.food_spoils 0: nothing is off", pieces.SelectMany(Stash.Found).All(s => Freshness.Stage(s) < Freshness.Stale));

            int Wet() => pieces.Count(p => Stash.TapHeld(p.Key) > 0);
            await Set(); int wet = Wet(); await Set((Rules.TapsDry, 1)); int dry = Wet(); await Set((Rules.TapsDry, 0)); int all = Wet();
            Check("water.taps_dry", dry == 0 && all == pieces.Count && MathF.Abs(wet / (float)pieces.Count - 0.6f) < 0.04f, $"{dry}, {wet}, {all} of {pieces.Count} give water");

            await Set((Rules.PackCols, 5), (Rules.PackRows, 4), (Rules.PackHolds, 3));
            _stash.Pack.Stacks.Clear(); while (_stash.Pack.Add("beans", 1, squeeze: false) > 0) { }
            Check("backpack: squares and kilos, at once", _stash.Pack.Cols == 5 && _stash.Pack.Weight is > 2.5f and <= 3, $"{_stash.Pack.Weight:0.0} kg");
            _pack.Show(null); await Frames(3); await Picture(folder, "2_small"); _pack.Hide();
            await Set(); Check("and back, nothing lost", _stash.Pack.Cols == 8 && _stash.Pack.Count("beans") == 6, $"{_stash.Pack.Count("beans")} tins");

            await Set((Rules.WaterMinutes, 10)); var b = new Body { Water = 100 }; for (int i = 0; i < 300; i++) b.Tick(1, 1);
            Check("body.water_minutes", MathF.Abs(b.Water - 50) < 1, $"{b.Water:0} after 5 of 10 minutes");
            async Task<float> Top(bool sprint)
            {
                float top = 0; _you.Sprinting = sprint;
                foreach (var way in new[] { _eye.Right, -_eye.Right }) { _march = _aim = way; for (int i = 0; i < 70; i++) { await Tick(1); top = MathF.Max(top, (_you.Moved with { Y = 0 }).Length()); } }
                _march = Vector3.Zero; _you.Sprinting = false; await Tick(20); return top;
            }
            await Set((Rules.Walk, 1), (Rules.Sprint, 5)); float walk = await Top(false), run = await Top(true);
            Check("moving.walk and sprint", MathF.Abs(walk - 1) < 0.1f && MathF.Abs(run - 5) < 0.2f, $"{walk:0.0} and {run:0.0} m/s");

            await Set((Rules.Hands, 2)); _stash.You.Food = 40; int tins = _stash.Pack.Count("beans"), took = 0;
            Use(_stash.Pack, _stash.Pack.Stacks.First(s => s.Id == "beans")); while (_using != null) { await Tick(1); took++; }
            Check("moving.hands 2: eating takes half as long", took is > 80 and < 100 && _stash.Pack.Count("beans") == tins - 1, $"{took / 60f:0.0} s");

            await Set((Rules.Toughness, 10), (Rules.PaceSlowest, 3), (Rules.PaceFastest, 3), (Rules.HitLeast, 50), (Rules.HitMost, 50));
            var one = _horde.Put("test/rules", _you.GlobalPosition + _eye.Right * 4); one.Face(-_eye.Right);
            _stash.You.Health = 100; bool struck = false; for (int i = 0; i < 600 && !struck; i++) { await Tick(1); struck = _stash.You.Health < 100; }
            Check("infected: health, pace, blows", one.Health == 10 && one.Pace == 3 && MathF.Abs(_stash.You.Health - 50) < 0.1f, $"health {one.Health}, pace {one.Pace}, you {_stash.You.Health:0}");
            _horde.Jump(); await Set((Rules.ReturnHours, 1));
            _stash.Kill("somebody"); bool dead = _stash.Killed("somebody"); BalticDrive.Core.WorldClock.Skip(3700);
            Check("infected.return_after_hours", dead && !_stash.Killed("somebody"));
            await Set((Rules.Teleport, 0)); var stood = BalticDrive.World.WorldOrigin.ToWorld(_you.GlobalPosition); _map.Toggle(); for (int i = 0; i < 600 && !_map.Open; i++) await Tick(1); Key_(Key.T); await Tick(20);
            var now = BalticDrive.World.WorldOrigin.ToWorld(_you.GlobalPosition);
            Check("map.travel off: T stays put", _map.Visible && Math.Abs(stood.X - now.X) < 1 && !_you.Frozen); _map.Toggle();
            GD.Print($"[Rules] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[Rules] " + e); }
        File.Delete(path);
        GetTree().Quit();
    }
    private int _saves;
}
