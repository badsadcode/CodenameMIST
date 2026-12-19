using System;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Items;
using Godot;

namespace Mist;

/// <summary>--people: whether every job and trait does what it says and the points can't be cheated, then choosing with the real mouse,
/// and the name staying with the body. Its own save file.</summary>
public partial class Main
{
    private async Task PeopleTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[People] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        Person With(params string[] traits) => new(7, "none", traits.ToList());
        Body Of(params string[] traits) => new(With(traits));
        try
        {
            // the screen comes by itself
            for (int i = 0; i < 3600 && !_person.Visible; i++) await Tick(1);
            Check("a new game asks who you are, and waits", _person.Visible && _you!.Frozen && _stash.You.Who == null);

            // on paper
            var plain = new Body(); var nobody = new Body(With());
            bool Same(Body a, Body b) => a.Mod.GetType().GetFields().All(f => Equals(f.GetValue(a.Mod), f.GetValue(b.Mod))) && Skills.All.All(s => a.Can.Level(s) == b.Can.Level(s));
            Check("between jobs, without traits: like before", Same(plain, nobody));
            var idle = Person.AllTraits.Where(t => Same(plain, Of(t.Id))).Select(t => t.Id).Concat(Person.Jobs.Where(j => j.Id != "none" && Same(plain, new Body(new Person(7, j.Id, new())))).Select(j => j.Id)).ToList();
            Check("every trait and job changes something", idle.Count == 0, idle.Count == 0 ? $"{Person.AllTraits.Length} traits, {Person.Jobs.Length} jobs" : string.Join(", ", idle));
            Check("every name is there once", Person.AllTraits.Select(t => t.Id).Distinct().Count() == Person.AllTraits.Length && Person.Jobs.Select(j => j.Id).Distinct().Count() == Person.Jobs.Length);
            Check("strong and weak don't go together", With("strong").Switch("weak").Traits.SequenceEqual(new[] { "weak" }));
            Check("good costs, bad pays", !With("strong").Fits && With("strong", "big_eater").Fits && With("strong", "big_eater").Left == 2);
            var dice = new Random(4); var crowd = Enumerable.Range(0, 400).Select(_ => Person.Anybody(dice)).ToList();
            Check("\"surprise me\" always adds up, and is never the same", crowd.All(p => p.Fits) && crowd.Select(p => p.Job).Distinct().Count() == Person.Jobs.Length && crowd.Select(p => p.FullName).Distinct().Count() > 200, $"{crowd.Select(p => p.FullName).Distinct().Count()} names; e.g. {string.Join(", ", crowd.Take(3).Select(p => $"{p.FullName}, {p.Did.Name.ToLowerInvariant()} ({string.Join(", ", p.Are.Select(t => t.Name.ToLowerInvariant()))})"))}");

            // in the body
            float Left(Body b, Func<Body, float> of, Around a, int seconds) { for (int i = 0; i < seconds; i++) { b.Tick(1, 1); b.Feel(1, a); } return of(b); }
            var still = new Around(0, false, false, false, 0, 0); var run = new Around(Rules.Sprint, false, false, false, 0, 0);
            float ate = 85 - Left(new Body(), b => b.Food, still, 600);
            Check("light and big eaters", MathF.Abs((85 - Left(Of("light_eater"), b => b.Food, still, 600)) / ate - 0.75f) < 0.02f && MathF.Abs((85 - Left(Of("big_eater"), b => b.Food, still, 600)) / ate - 1.4f) < 0.02f);
            float drank = 80 - Left(new Body(), b => b.Water, still, 600);
            Check("seldom and always thirsty", MathF.Abs((80 - Left(Of("camel"), b => b.Water, still, 600)) / drank - 0.67f) < 0.02f && MathF.Abs((80 - Left(Of("thirsty"), b => b.Water, still, 600)) / drank - 1.4f) < 0.02f);
            Check("night owl and sleepyhead", Left(Of("night_owl"), b => b.Rest, still, 600) > Left(new Body(), b => b.Rest, still, 600) + 2 && Left(Of("sleepyhead"), b => b.Rest, still, 600) < Left(new Body(), b => b.Rest, still, 600) - 2);
            Check("asthma, unfit, athletic", Left(Of("asthma"), b => b.Breath, run, 15) < Left(new Body(), b => b.Breath, run, 15) - 8 && Left(Of("unfit"), b => b.Breath, run, 15) < Left(new Body(), b => b.Breath, run, 15) - 4 && Left(Of("athletic"), b => b.Breath, run, 15) > Left(new Body(), b => b.Breath, run, 15) + 4);
            Check("always and never cold", Left(Of("shivers"), b => b.Warm, still, 1500) < Left(new Body(), b => b.Warm, still, 1500) - 4 && Left(Of("warm"), b => b.Warm, still, 1500) > Left(new Body(), b => b.Warm, still, 1500) + 4);
            float Scared(Body b, bool bleeding = false) { if (bleeding) b.Wounded(Part.Chest, Harm.Scratch); for (int i = 0; i < 5; i++) b.Feel(1, still with { Threat = bleeding ? 0 : 0.5f }); return b.Fear; }
            Check("brave, scared, and blood", MathF.Abs(Scared(Of("brave")) - 0.2f) < 0.01f && MathF.Abs(Scared(Of("coward")) - 0.9f) < 0.01f && Scared(Of("blood"), true) > 0.4f && Scared(new Body(), true) == 0);
            int Hurt(string t) { var luck = new Random(9); int n = 0; for (int i = 0; i < 3000; i++) { var b = t == "" ? new Body() : Of(t); b.Struck(luck, false, 1); n += b.Wounds.Count; } return n; }
            int usual = Hurt(""); Check("thick and thin skin", Hurt("thick_skin") < usual * 0.82f && Hurt("thin_skin") > usual * 1.22f, $"{Hurt("thick_skin")}, {usual}, {Hurt("thin_skin")} wounds from 3000 blows");
            float Mend(Body b) { var w = b.Wounded(Part.Chest, Harm.Cut); w.Bandage = "bandage"; for (int i = 0; i < 600; i++) { b.Food = b.Water = 80; b.Tick(1, 1); } return 1 - w.Open; }
            float mend = Mend(new Body()); Check("quick and slow healers", MathF.Abs(Mend(Of("quick_healer")) / mend - 1.4f) < 0.03f && MathF.Abs(Mend(Of("slow_healer")) / mend - 0.67f) < 0.03f);
            float Bad(Body b) { b.Gulp(false); return 100 - b.Health; }
            Check("iron and weak stomach", MathF.Abs(Bad(Of("iron_stomach")) - 4) < 0.01f && MathF.Abs(Bad(Of("weak_stomach")) - 16) < 0.01f);
            float Learnt(Body b) { b.Can.Learns = true; b.Can.Learn(Skill.Axes, 10); return b.Can.Got(Skill.Axes); }
            Check("quick and slow learners", MathF.Abs(Learnt(Of("quick_learner")) - 13) < 0.01f && MathF.Abs(Learnt(Of("slow_learner")) - 7) < 0.01f);
            Check("who can't read", Of("cant_read").Refuse(ItemDb.Def("book_axes_1")) != null && new Body().Refuse(ItemDb.Def("book_axes_1")) == null);

            // with the mouse
            async Task Click(string id) { var at = _person.Middle(id); await Mouse(at); await Mouse(at, MouseButton.Left, true); await Mouse(at, MouseButton.Left); }
            await Click("job:firefighter"); await Click("trait:strong"); await Frames(20); await Picture(folder, "1_too_many");
            Check("too many points: no beginning", _person.Who.Left == -10); await Click("begin"); Check("it stays", _person.Visible && _you!.Frozen);
            string name = _person.Who.FullName; await Click("face"); bool other = _person.Who.Seed != 0 && _person.Who.Traits.Contains("strong") && _person.Who.Job == "firefighter";
            Check("another face, the same person", other, $"{name}, then {_person.Who.FullName}");
            await Click("trait:thirsty"); await Click("trait:packer"); await Click("trait:slow_learner"); await Click("trait:sleepyhead"); await Click("trait:coward"); await Frames(20); await Picture(folder, "2_fits");
            var who = _person.Who; Check("with enough bad ones it fits", who.Fits, $"{who.Left} points left: {string.Join(", ", who.Are.Select(t => t.Name))}");
            await Click("begin"); for (int i = 0; i < 3000 && _you!.Frozen; i++) await Tick(1); await Tick(30);
            var you = _stash.You;
            Check("and you begin as them", !_person.Visible && !_you!.Frozen && you.Who == who && you.Can.Level(Skill.Axes) == 2 && you.Can.Level(Skill.Strength) == 10 && MathF.Abs(_stash.Pack.MaxWeight - 21) < 0.01f, $"axes {you.Can.Level(Skill.Axes)}, strength {you.Can.Level(Skill.Strength)}, {_stash.Pack.MaxWeight:0.#} kg");
            await Picture(folder, "3_you"); Key_(Key.K); await Frames(4); await Picture(folder, "4_skills"); Key_(Key.K); await Frames(2);
            _stash.Save(); var again = new Stash(_tests + "stash.json");
            Check("remembered after loading", again.You.Who is { } w2 && w2.FullName == who.FullName && w2.Traits.SequenceEqual(who.Traits) && again.You.Mod.Thirst == you.Mod.Thirst && again.You.Can.Level(Skill.Strength) == 10 && MathF.Abs(again.Pack.MaxWeight - 21) < 0.01f);

            // the end: the name stays with the body, and the next one is asked
            _stash.Pack.Add("beans", 1); you.Health = 0; for (int i = 0; i < 300 && !_you!.Down; i++) await Tick(1); await Tick(300); await Picture(folder, "5_end");
            Key_(Key.Enter); for (int i = 0; i < 3600 && !_person.Visible; i++) await Tick(1);
            Check("the next one is asked too", _person.Visible && _stash.You.Who == null && _person.Who.FullName != who.FullName);
            await Click("anybody"); Check("surprise me", _person.Who.Fits, $"{_person.Who.FullName}, {_person.Who.Did.Name}: {string.Join(", ", _person.Who.Are.Select(t => t.Name))}"); await Frames(20); await Picture(folder, "6_anybody");
            await Click("begin"); for (int i = 0; i < 3000 && _you!.Frozen; i++) await Tick(1);
            var gone = _stash.Gone[^1]; _you!.Position = BalticDrive.World.WorldOrigin.ToLocal(gone.X, gone.Y + 0.05, gone.Z) - _eye.Ahead * 0.9f + _eye.Right * 0.5f; _eye.Jump(); await Tick(30);
            Check("the body has its name", _prompt.Visible && _prompt.Text.Contains($"search {who.FirstName}"), _prompt.Text); await Picture(folder, "7_found");
            Rules.Choose.Value = 0; _stash.SomebodyElse(); Check("the world can do without choosing", !Asks()); Rules.Normal();
            GD.Print($"[People] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[People] " + e); }
        GetTree().Quit();
    }
}
