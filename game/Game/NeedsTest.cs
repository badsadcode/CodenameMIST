using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BadBuilding.Interior;
using BalticDrive.Core;
using BalticDrive.Items;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--needs: how long you last, whether a block of flats can feed you, then eating with the real keys, going weak, dying
/// and starting again. Uses its own save file.</summary>
public partial class Main
{
    private async Task NeedsTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Needs] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            while (_you!.Frozen) await Tick(1);

            // how long a new somebody lasts without anything
            foreach (float speed in new[] { 0f, Figure.Walk, Figure.Sprint })
            {
                var b = new Body(); var told = new List<string>(); string last = "";
                while (!b.Dead)
                {
                    b.Tick(1, Body.Effort(speed));
                    string now = string.Join(" + ", new[] { Body.Thirsty(b.Water).Word, Body.Hungry(b.Food).Word }.Where(w => w != ""));
                    if (now != last) { told.Add($"{b.Lived / 60:0} min {now}"); last = now; }
                }
                GD.Print($"[Lasts] at {speed:0.0} m/s: {string.Join("; ", told)}; {b.Lived / 60:0} min dead of {b.Cause}");
            }
            // what the blocks of flats nearby hold, in minutes of walking about
            await Task.Run(() =>
            {
                var per = new List<(double Food, double Water)>(); var pipes = new List<double>();
                foreach (var k in Rooms.Known.Values.Where(k => k.Shell.Style == "apartments").ToList())
                {
                    if (InteriorGenerator.Generate(k.Shell, out _) is not { } m) continue;
                    double food = 0, water = 0, taps = 0; int kitchens = m.Rooms.Count(r => r.Kind == "kitchen");
                    foreach (var (f, tecton) in Rooms.SearchableIn(m))
                    {
                        string? room = m.Rooms.FirstOrDefault(r => r.Id == f.Room)?.Kind;
                        foreach (var s in LootTables.Roll(Stash.ListFor(f.Kind, tecton, room), room, FormattableString.Invariant($"{k.X:F0},{k.Z:F0}/{f.Id}")))
                            if (ItemDb.Get(s.Id) is { } d && Body.Verb(d) is "eat" or "drink" && new Body { Food = 0, Water = 0 }.Refuse(ItemDb.Def(s.Id)) == null && !Freshness.IsRotten(s))
                            { var g = new Body().Gives(ItemDb.Def(s.Id), Freshness.Stage(s)); food += g.Food * s.Count; water += g.Water * s.Count; }
                    }
                    foreach (var f in m.Furniture.Where(Rooms.HasTap)) taps += Stash.TapHeld(FormattableString.Invariant($"{k.X:F0},{k.Z:F0}/{f.Id}")) * 22;
                    if (kitchens > 0) pipes.Add(taps / kitchens * Body.WaterMinutes / 120);
                    if (kitchens > 0) per.Add((food / kitchens * Body.FoodMinutes / 120, water / kitchens * Body.WaterMinutes / 120));
                }
                GD.Print($"[Lasts] a flat holds food for {per.Average(p => p.Food):0} minutes of walking and drink for {per.Average(p => p.Water):0} (over {per.Count} blocks; the poorest {per.Min(p => p.Food):0} and {per.Min(p => p.Water):0}); its taps add {pipes.Average():0} (the poorest {pipes.Min():0})");
            });

            // eating with the keys
            var you = _stash.You;
            you.Food = 40; you.Water = 22; you.Health = 80;
            foreach (string id in new[] { "beans", "beans", "water", "bandage", "rice", "juice" }) _stash.Pack.Add(id, 1);
            _stash.Pack.Add("kielbasa", 1, WorldClock.Seconds - 20 * WorldClock.Day);
            int Find(string id) => _stash.Pack.Stacks.FindIndex(s => s.Id == id);
            async Task Until(Func<bool> done, int most = 400) { for (int i = 0; i < most && !done(); i++) await Tick(1); await Frames(2); }
            async Task Eat(string id) { await Mouse(_pack.Middle(_stash.Pack, Find(id))); Key_(Key.E); await Frames(3); }
            await Tick(30); await Picture(folder, "1_signs");
            Key_(Key.I); await Frames(4);
            var ahead = _eye.Ahead;
            await Mouse(_pack.Middle(_stash.Pack, Find("beans"))); await Picture(folder, "2_over_beans");
            await Eat("beans");
            Check("E starts eating; nothing gone yet", _using != null && _stash.Pack.Count("beans") == 2);
            Check("E doesn't turn the view then", _eye.Ahead.Dot(ahead) > 0.99f);
            await Eat("water"); Check("one thing at a time", _using?.What == "beans");
            Key_(Key.I); await Frames(3);
            _look.Zoom = 14; _eye.Jump();
            _march = _aim = _eye.Right; _you.Sprinting = true; float top = 0;
            var hand = new List<float>();
            var skeleton = _you.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().First();
            int fist = skeleton.FindBone("RightHand"), head = skeleton.FindBone("Head");
            int shot = 0;
            while (_using != null) { await Tick(1); top = MathF.Max(top, (_you.Moved with { Y = 0 }).Length()); hand.Add(skeleton.GetBoneGlobalPose(fist).Origin.DistanceTo(skeleton.GetBoneGlobalPose(head).Origin)); if (++shot == 75) await Picture(folder, "3_eating_walking"); }
            _march = Vector3.Zero; _you.Sprinting = false;
            Check("you walk while you eat, not faster", top is > 1.5f and < 2, $"{top:0.0} m/s");
            Check("the hand goes to the mouth", fist >= 0 && hand.Min() < 0.35f, $"{hand.Min():0.00} m from the head at the nearest, {hand.Max():0.00} at most");
            Check("a tin fills 35", _stash.Pack.Count("beans") == 1 && you.Food is > 73 and < 75.1f, $"food {you.Food:0.0}; \"{_signs.Said}\"");
            Key_(Key.I); await Frames(3); await Eat("water"); await Until(() => _using == null);
            Check("a bottle fills 45 and leaves a bottle", you.Water is > 65 and < 67.1f && _stash.Pack.Count("water") == 0 && _stash.Pack.Count("empty_bottle") == 1, $"water {you.Water:0.0}");
            await Eat("rice"); Check("dry rice: no", _using == null && _stash.Pack.Count("rice") == 1);
            you.Health = 76; await Eat("bandage"); Check("no wound, no bandage", _using == null && _stash.Pack.Count("bandage") == 1);
            you.Wounded(Part.LeftArm, Harm.Cut); await Eat("bandage"); await Until(() => _using == null);
            Check("a bandage stops the blood", !you.Bleeding && _stash.Pack.Count("bandage") == 0); you.Wounds.Clear(); you.Health = 76;
            await Mouse(_pack.Middle(_stash.Pack, Find("kielbasa"))); await Picture(folder, "4_over_rotten");
            float was = you.Health, foodWas = you.Food; await Eat("kielbasa"); await Until(() => _using == null);
            Check("rotten kielbasa hurts and hardly fills", you.Health < was - 9 && you.Food - foodWas < 8, $"health {was:0} to {you.Health:0}, food {foodWas:0} to {you.Food:0}");
            await Picture(folder, "5_after_rotten");
            you.Food = 99; await Eat("beans"); Check("full: no", _using == null && _stash.Pack.Count("beans") == 1);
            you.Food = 50; await Eat("beans"); await Tick(20); Travel(_start.X, _start.Z);
            Check("leaving stops it and keeps the tin", _using == null && _stash.Pack.Count("beans") == 1);
            while (_you.Frozen) await Tick(1);
            _pack.Hide();

            // the same body after loading
            _stash.Save(); var again = new Stash(_tests + "stash.json");
            Check("remembered after loading", MathF.Abs(again.You.Food - you.Food) < 0.1f && MathF.Abs(again.You.Health - you.Health) < 0.1f && again.Pack.Stacks.SequenceEqual(_stash.Pack.Stacks));
            System.IO.File.WriteAllText(ProjectSettings.GlobalizePath(_tests + "old.json"), "{\"Version\":1,\"Pack\":[[\"beans\",1,-1,0,0,0]],\"Opened\":{}}");
            var old = new Stash(_tests + "old.json"); System.IO.File.Delete(ProjectSettings.GlobalizePath(_tests + "old.json"));
            Check("a backpack from before hunger still opens", old.Pack.Count("beans") == 1 && old.You.Health == 100);

            // going weak
            async Task<float> Run()
            {
                float fast = 0; _you.Sprinting = true;
                foreach (var way in new[] { _eye.Right, -_eye.Right }) { _march = _aim = way; for (int i = 0; i < 80; i++) { await Tick(1); fast = MathF.Max(fast, (_you.Moved with { Y = 0 }).Length()); } }
                _march = Vector3.Zero; _you.Sprinting = false; await Tick(20); return fast;
            }
            you.Health = 100; you.Food = you.Water = 80; float fit = await Run();
            you.Water = 10; float dry = await Run();
            you.Health = 10; you.Food = 5; float ill = await Run();
            Check("thirst stops the sprint, weakness slows you", fit > 5.8f && dry is > 3.8f and < 4.4f && ill is > 2.4f and < 3.4f, $"{fit:0.0}, {dry:0.0}, {ill:0.0} m/s");
            await Picture(folder, "6_bad");

            // the end, and somebody else
            _stash.Pack.Stacks.Clear();
            foreach (string id in new[] { "beans", "water", "torch" }) _stash.Pack.Add(id, 1);
            _stash.Pack.Add("kielbasa", 1, WorldClock.Seconds - 5 * WorldClock.Day);
            var mine = _stash.Pack.Stacks.ToList();
            you.Water = 0; you.Health = 0.3f;
            await Until(() => _you.Down); await Tick(110); await Picture(folder, "7_fallen"); await Tick(170); await Picture(folder, "8_over");
            Check("you fall, and say of what", _you.Down && _signs.Over != null && you.Cause == "thirst", $"{_signs.Over}, of {you.Cause}");
            var first = _stash.Gone[0];
            var left = new Stash(_tests + "stash.json");
            Check("leaving the game now: somebody new, the things with the body", !left.You.Dead && left.Pack.IsEmpty && left.Open(_bodies.SpotOf(left.Gone[0])).Stacks.SequenceEqual(mine) && left.Gone[0] == first);
            Key_(Key.I); await Frames(3); Check("the dead don't rummage", !_pack.Visible);
            string key = "0,0/test"; _stash.Open(new Spot(key, "fridge", "fridge", "kitchen", default));
            int opened = _stash.Opened;
            Key_(Key.Enter); await Frames(3); while (_you.Frozen) await Tick(1); await Tick(30);
            Check("somebody else, with nothing, in the same world", !_you.Down && _stash.You.Health == 100 && _stash.Pack.IsEmpty && _stash.Opened == opened && _bodies.Seen(first) && _signs.Over == null);
            float up = await Run(); Check("and can run", up > 5.8f, $"{up:0.0} m/s");
            await Picture(folder, "9_again");

            // finding them
            async Task Beside(Gone g, float off) { _you.Position = WorldOrigin.ToLocal(g.X, g.Y + 0.05, g.Z) + _eye.Ahead * -off; _aim = _eye.Ahead; _eye.Jump(); await Tick(25); }
            await Beside(first, 0.9f);
            Check("the body lies there", _bodies.Lying(first) is { } low && low < 0.6f, $"head {_bodies.Lying(first):0.00} m above the ground");
            Check("the prompt is over it", _prompt.Visible && _prompt.Text == "R  search the one before you", _prompt.Text);
            _you.Position += _eye.Right * 0.8f; await Tick(20);
            await Picture(folder, "10_found");
            Key_(Key.R); await Frames(5); await Picture(folder, "11_searched");
            Check("everything is still on them", _pack.Showing == first.Key && _stash.Open(_bodies.SpotOf(first)).Stacks.SequenceEqual(mine));
            Key_(Key.Space); await Frames(4); Key_(Key.Escape); await Frames(4);
            Check("and now on you, once", _stash.Pack.Stacks.Sum(s => s.Count) == mine.Sum(s => s.Count) && _stash.Empty(_bodies.SpotOf(first)) && _stash.Pack.Stacks.First(s => s.Id == "kielbasa").Made == mine[^1].Made);
            await Beside(first, 3); Check("out of reach from 3 m", !_prompt.Visible);

            // upstairs
            var (house, ox, oz) = await EnterFlats();
            var bed = house.Model.Furniture.Where(f => f.Kind == "wardrobe" && house.Model.StoreyAt(f.Floor + 0.1f) == 2).First();
            await StandBy(house, bed); await Tick(30);
            _stash.You.Health = 0; await Until(() => _you.Down); await Tick(10);
            var second = _stash.Gone[^1];
            Check("it knows the building and the floor", second.In == house.Id && second.Storey == 2, $"{second.In}, storey {second.Storey}");
            Key_(Key.Enter); await Frames(3); while (_you.Frozen) await Tick(1);
            (house, ox, oz) = await EnterFlats();
            Check("not seen from the ground floor", !_bodies.Seen(second));
            var below = house.Model.Furniture.First(f => f.Kind == bed.Kind && house.Model.StoreyAt(f.Floor + 0.1f) == 1);
            await StandBy(house, below); Check("nor from the floor below", _rooms.Storey == 1 && !_bodies.Seen(second));
            await StandBy(house, bed); await Tick(30);
            Check("seen and in reach on its own floor", _bodies.Seen(second) && Reachable().Any(s => s.Key == second.Key) && Reachable().Any(s => s.Furniture == "wardrobe"), string.Join(", ", Reachable().Select(s => s.Furniture)));
            Check("lying there too", _bodies.Lying(second) is < 0.6f, $"head {_bodies.Lying(second):0.00} m above the floor");
            _you.Position += _eye.Right * 0.9f - _eye.Ahead * 0.4f; _eye.Jump(); await Tick(20);
            await Picture(folder, "12_upstairs");
            _you.Position = WorldOrigin.ToLocal(ox, _world.Height(ox, oz) + 0.2, oz); await Tick(60);
            Check("not seen from the street", !_bodies.Seen(second));
            _map.Toggle(); _map.Look(first.X, first.Z, 1.2); await Until(() => _map.Settled, 1500); await Picture(folder, "13_map"); _map.Toggle();
            _stash.Save(); var reread = new Stash(_tests + "stash.json");
            Check("both remembered after loading", reread.Gone.SequenceEqual(_stash.Gone) && reread.Gone.Count == 2);
            GD.Print($"[Needs] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[Needs] " + e); }
        GetTree().Quit();
    }
}
