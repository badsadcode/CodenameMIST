using System;
using System.Linq;
using System.Threading.Tasks;
using BadBuilding.Interior;
using BalticDrive.Items;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--skills: how much doing a level takes, whether levels change what they say, learning in real fights, reading with the real
/// keys, and where the books are. Its own save file.</summary>
public partial class Main
{
    private async Task SkillsTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Skills] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            while (_you!.Frozen) await Tick(1);
            GD.Print($"[Learn] for each level in all: {string.Join(", ", Enumerable.Range(1, 10).Select(l => $"{Skills.Total(l):0}"))}; a kill with two blows gives 11, so level 1 after {Skills.Total(1) / 11:0} kills, 5 after {Skills.Total(5) / 11:0}, 10 after {Skills.Total(10) / 11:0}; with the book to level 4 {Skills.Total(4) / 33:0} instead of {Skills.Total(4) / 11:0}");
            var n = new Body().Can;
            Check("somebody new is as before: nothing is changed", n.Level(Skill.Fitness) == 5 && n.Level(Skill.Strength) == 5 && n.Cost == 1 && n.Recovery == 1 && n.ExtraKilos == 0 && n.Legs == 1 && n.Stealth == 1 && n.Damage(Skill.Axes) == 1 && n.Tires(Skill.Axes) == 1 && n.Eye == 1 && n.Aid == 1);

            var b = new Body(); var k = b.Can; k.Learns = true;
            var run = new Around(Rules.Sprint, false, false, false, 0, 0);
            double Lasts(Body x) { x.Breath = 100; double t = 0; while (x.CanSprint && t < 1000) { x.Feel(0.1f, run); t += 0.1; } return t; }
            double before = Lasts(b); k.Set(Skill.Running, Skills.Total(10)); k.Set(Skill.Fitness, Skills.Total(10)); double after = Lasts(b);
            Check("runners run longer", after > before * 1.6, $"{before:0} s, at level 10 {after:0} s");
            var learner = new Body(); learner.Can.Learns = true; double sprinted = 0; while (learner.Can.Level(Skill.Running) < 1 && sprinted < 1000) { learner.Breath = 100; learner.Feel(0.1f, run); sprinted += 0.1; }
            GD.Print($"[Learn] running 1 after {sprinted:0} s of sprinting");
            k.Read.Add("book_axes_1"); float was = k.Got(Skill.Axes); k.Learn(Skill.Axes, 1); float with = k.Got(Skill.Axes) - was; k.Set(Skill.Axes, Skills.Total(4)); was = k.Got(Skill.Axes); k.Learn(Skill.Axes, 1);
            Check("a book helps as far as it goes", MathF.Abs(with - 3) < 0.01f && MathF.Abs(k.Got(Skill.Axes) - was - 1) < 0.01f);
            Check("the second volume is too hard at first", new Skills().RefuseBook("book_axes_2") is { } hard && hard.Contains("axes 3"), new Skills().RefuseBook("book_axes_2") ?? "");
            Check("every book exists, with its picture", Skills.Books.Keys.All(id => ItemDb.Get(id) is { Category: "book" } && BalticDrive.UI.ItemIcons.Get(id) != null), $"{Skills.Books.Count} books");

            // where they are
            int books = 0, cases = 0, houses = 0;
            await Task.Run(() =>
            {
                foreach (var h in Rooms.Known.Values.ToList())
                {
                    if (InteriorGenerator.Generate(h.Shell, out _) is not { } m) continue;
                    houses++;
                    foreach (var (f, tecton) in Rooms.SearchableIn(m))
                    {
                        string? room = m.Rooms.FirstOrDefault(r => r.Id == f.Room)?.Kind;
                        int got = Stash.Found(new Spot(FormattableString.Invariant($"{h.X:F0},{h.Z:F0}/{f.Id}"), f.Kind, Stash.ListFor(f.Kind, tecton, room), room, default)).Count(s => Skills.Books.ContainsKey(s.Id));
                        books += got; if (f.Kind == "bookshelf") cases++;
                    }
                }
            });
            Check("there are skill books to find, not many", books > 20 && books < cases / 2, $"{books} in {houses} buildings with {cases} bookcases");

            // a real fight
            var you = _stash.You; var skills = you.Can; var pack = _stash.Pack; _horde.Harmless = true;
            pack.Add("hammer", 1);
            async Task Finish(Infected i)
            {
                for (int t = 0; t < 1800 && i.Now != Infected.State.Dead; t++)
                {
                    var d = (i.GlobalPosition - _you.GlobalPosition) with { Y = 0 }; _aim = d.Normalized(); you.Breath = 100;
                    _march = i.Now == Infected.State.Down && d.Length() > 1 ? _aim : Vector3.Zero; await Tick(1);
                    if (_swing == null && _horde.InFront(1.2f).Count > 0) { _march = Vector3.Zero; Strike(); }
                }
                _march = Vector3.Zero;
            }
            Infected Foe(string name) { var (x, _, z) = WorldOrigin.ToWorld(_you.GlobalPosition + _eye.Right * 3); var i = _horde.Put(name, WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.05, z)); i.Face(-_eye.Right); return i; }
            float strong = skills.Got(Skill.Strength); string said = "";
            for (int i = 0; i < 8 && skills.Level(Skill.Blunt) < 1; i++) { await Finish(Foe($"skill/{i}")); if (_signs.Said.Contains("Blunt")) said = _signs.Said; _horde.Jump(); await Tick(5); if (_signs.Said.Contains("Blunt")) said = _signs.Said; }
            Check("a hammer teaches blunt weapons, and strength a little", skills.Level(Skill.Blunt) == 1 && skills.Got(Skill.Strength) > strong && skills.Got(Skill.Axes) == 0, $"after {you.Kills} kills; \"{said}\"");
            Rules.Fright.Value = 0; you.Fear = 0; skills.Set(Skill.Blunt, Skills.Total(10)); var tough = Foe("skill/one"); int blows = 0;
            for (int t = 0; t < 900 && tough.Health > 59; t++) { _aim = ((tough.GlobalPosition - _you.GlobalPosition) with { Y = 0 }).Normalized(); await Tick(1); if (_swing == null && _horde.InFront(1.2f).Count > 0) { Strike(); blows++; } }
            Check("at level 10 a hammer takes 51 of 60", MathF.Abs(60 - tough.Health - 51) < 2.5f, $"{60 - tough.Health:0} with {blows} blow"); _horde.Jump(); Rules.Normal();

            // strength and the backpack; running; sneaking
            skills.Set(Skill.Strength, Skills.Total(10)); skills.Learn(Skill.Strength, 0.01f); _stash.Refit();
            Check("strength carries more", MathF.Abs(pack.MaxWeight - 18) < 0.01f, $"{pack.MaxWeight:0.0} kg");
            skills.Set(Skill.Running, Skills.Total(10)); you.Breath = 100; _you.Sprinting = true; float top = 0; foreach (var way in new[] { _eye.Right, -_eye.Right }) { _march = _aim = way; for (int i = 0; i < 80; i++) { await Tick(1); top = MathF.Max(top, (_you.Moved with { Y = 0 }).Length()); } }
            _march = Vector3.Zero; _you.Sprinting = false; await Tick(20); Check("a runner is faster", top is > 7.4f and < 7.9f, $"{top:0.0} m/s");
            float loud = 0, quiet = 0; _you.Sneaking = true;
            foreach (int level in new[] { 0, 10 }) { skills.Set(Skill.Sneaking, Skills.Total(level)); _march = _aim = _eye.Right * (level == 0 ? 1 : -1); await Tick(50); if (level == 0) loud = _horde.Loudness; else quiet = _horde.Loudness; }
            _march = Vector3.Zero; _you.Sneaking = false; Check("a sneak is heard half as far", MathF.Abs(quiet - loud / 2) < 0.05f, $"{loud:0.00} and {quiet:0.00} m");

            // first aid and reading, with the keys
            foreach (string id in new[] { "bandage", "book_pierwsza_pomoc", "book_blades_2" }) pack.Add(id, 1);
            var cut = you.Wounded(Part.LeftArm, Harm.Cut); float aid = skills.Got(Skill.FirstAid);
            async Task Hover(string id) { await Mouse(_pack.Middle(pack, pack.Stacks.FindIndex(s => s.Id == id))); Key_(Key.E); await Frames(3); }
            async Task Done(int most = 3000) { for (int i = 0; i < most && _using != null; i++) await Tick(1); await Frames(3); }
            _pack.Show(null); await Frames(3); await Hover("bandage"); await Done(); Check("bandaging teaches first aid", cut.Bandage == "bandage" && skills.Got(Skill.FirstAid) > aid + 10, $"{skills.Got(Skill.FirstAid) - aid:0}");
            await Hover("book_blades_2"); Check("too hard: not read", _using == null && !skills.Read.Contains("book_blades_2"));
            await Hover("book_pierwsza_pomoc"); bool reads = _using?.What == "book_pierwsza_pomoc"; await Tick(60); await Picture(folder, "1_reading");
            _march = _eye.Right; await Tick(30); _march = Vector3.Zero; Check("walking off stops the reading", reads && _using == null && skills.Read.Count == 0);
            await Tick(20); ulong t0 = Engine.GetPhysicsFrames(); await Hover("book_pierwsza_pomoc"); await Done(); float took = (Engine.GetPhysicsFrames() - t0) / 60f;
            Check("reading it: kept, and you learn quicker", skills.Read.Contains("book_pierwsza_pomoc") && pack.Count("book_pierwsza_pomoc") == 1 && skills.Book(Skill.FirstAid) != null && took is > 15 and < 30, $"{took:0} s"); _pack.Hide();
            skills.Set(Skill.Searching, Skills.Total(3)); Key_(Key.K); await Frames(4); Check("K shows them", _skills.Visible); await Picture(folder, "2_skills"); Key_(Key.K); await Frames(3); Check("K again shuts it", !_skills.Visible);
            float looked = skills.Got(Skill.Searching); _stash.Open(new Spot("0,0/skills", "fridge", "fridge", "kitchen", default)); Check("searching something new teaches searching", skills.Got(Skill.Searching) > looked);

            // remembered; somebody else; switched off
            _stash.Save(); var again = new Stash(_tests + "stash.json");
            Check("remembered after loading", Skills.All.All(s => MathF.Abs(again.You.Can.Got(s) - skills.Got(s)) < 0.6f) && again.You.Can.Read.SetEquals(skills.Read) && MathF.Abs(again.Pack.MaxWeight - 18) < 0.01f);
            again.SomebodyElse(); Check("somebody else starts anew", again.You.Can.Level(Skill.Blunt) == 0 && again.You.Can.Read.Count == 0 && MathF.Abs(again.Pack.MaxWeight - 14) < 0.01f);
            Rules.SkillsKept.Value = 0.5f; _stash.SomebodyElse(); Check("or with half of it, if the world says so", _stash.You.Can.Level(Skill.Blunt) is > 4 and < 10, $"blunt {_stash.You.Can.Level(Skill.Blunt)}");
            Rules.Normal(); Rules.Learning.Value = 0; var dull = new Skills { Learns = true }; dull.Learn(Skill.Axes, 1000); Check("learning can be switched off", dull.Got(Skill.Axes) == 0); Rules.Normal();
            GD.Print($"[Skills] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[Skills] " + e); }
        GetTree().Quit();
    }
}
