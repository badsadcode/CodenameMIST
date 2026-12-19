using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Core;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--wounds: what blows leave, how long you have, bandaging with the real mouse, the fever, and the one before you getting up
/// with the backpack on. Its own save file.</summary>
public partial class Main
{
    private async Task WoundsTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Wounds] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        Body Fresh() => new() { Food = 100, Water = 100 };
        void Pass(Body b, double minutes) { for (double s = 0; s < minutes * 60 && !b.Dead; s++) { b.Food = b.Water = 90; b.Tick(1, 1); } }
        try
        {
            while (_you!.Frozen) await Tick(1);

            // what two thousand blows leave
            foreach (bool behind in new[] { false, true })
            {
                var kinds = new Dictionary<string, int>(); int sick = 0; var dice = new Random(5);
                for (int i = 0; i < 2000; i++) { var b = Fresh(); b.Struck(dice, behind, 1); string k = b.Wounds.Count == 0 ? "bruise" : b.Wounds[0].Kind.ToString(); kinds[k] = kinds.GetValueOrDefault(k) + 1; if (b.Infected) sick++; }
                GD.Print($"[Blows] from {(behind ? "behind" : "in front")}: {string.Join(", ", kinds.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value / 20f:0}%"))}; infected by {sick / 20f:0}%");
                int bites = kinds.GetValueOrDefault("Bite");
                Check(behind ? "from behind they bite more" : "in front, mostly scratches", behind ? bites > 500 : bites < 300 && kinds["Scratch"] > 600);
            }
            // left alone, and looked after
            foreach (Harm k in Enum.GetValues<Harm>())
            {
                var b = Fresh(); b.Wounded(Part.Chest, k); Pass(b, 240);
                var c = Fresh(); var w = c.Wounded(Part.Chest, k); w.Bandage = "bandage"; double healed = 0; while (c.Wounds.Count > 0 && healed < 600 && !c.Dead) { if (w.BandageDirty) w.Worn = 0; Pass(c, 1); healed++; }
                GD.Print($"[Alone] {k}: left alone {(b.Dead ? $"dead of {b.Cause} after {b.Lived / 60:0} minutes" : $"lives, {(b.Wounds.Count == 0 ? "healed" : "still " + b.Wounds[0].Looks())}, health {b.Health:0} after 4 hours")}; with clean bandages healed in {healed:0} minutes, health {c.Health:0}");
                Check($"a {k} with clean bandages heals", !c.Dead && c.Wounds.Count == 0);
            }
            {
                var b = Fresh(); var w = b.Wounded(Part.LeftArm, Harm.Cut); w.Bandage = "rag"; w.Worn = 0.3f; Pass(b, 90);
                Check("a rag left on festers, and brings a fever without any infection", (b.Wounds.Count > 0 && b.Wounds[0].Festers || b.Dead) && !b.Infected, $"{(b.Wounds.Count > 0 ? b.Wounds[0].Looks() : "-")}, fever \"{Body.Feverish(b.Fever).Word}\", health {b.Health:0}");
                var legs = Fresh(); legs.Wounded(Part.LeftLeg, Harm.Bite); var arms = Fresh(); arms.Wounded(Part.RightHand, Harm.Cut);
                Check("a leg slows you and stops the sprint, a hand makes you clumsy", legs.Strength < 0.75f && !legs.CanSprint && arms.Legs == 1 && arms.Arms < 0.8f, $"pace {legs.Strength:0.00}, hands {arms.Arms:0.00}");
            }
            // the illness, start to end
            {
                var b = Fresh(); b.Catch(new Random(3)); var told = new List<string>(); string last = "";
                while (!b.Dead && b.Lived < 5 * 3600) { Pass(b, 1); string now = Body.Feverish(b.Fever).Word; if (now != last) { told.Add($"{b.Lived / 60:0} min {now} (health {b.Health:0})"); last = now; } }
                Check("infected: two to three days, then the end, then up", b.Dead && b.Lived is >= 7200 and <= 10860 && b.Cause == "the infection" && b.WillRise, $"{string.Join("; ", told)}; {b.Lived / 60:0} min dead");
            }

            // with the mouse
            var you = _stash.You; var pack = _stash.Pack;
            foreach (string id in new[] { "bandage", "rag", "disinfectant", "plasters", "beans", "torch" }) pack.Add(id, 1);
            var bite = you.Wounded(Part.LeftArm, Harm.Bite); var scratch = you.Wounded(Part.Head, Harm.Scratch); var cut = you.Wounded(Part.RightLeg, Harm.Cut);
            cut.Dirt = 0.6f; you.Health = 70;
            await Tick(20); await Picture(folder, "1_signs");
            Key_(Key.H); await Frames(4); await Picture(folder, "2_panel");
            async Task Press(Wound w)
            {
                if (_pack.ButtonFor(w) is not { } at) return;
                await Mouse(at); await Mouse(at, MouseButton.Left, true); await Mouse(at, MouseButton.Left);
                for (int i = 0; i < 900 && _using != null; i++) await Tick(1);
                await Frames(3);
            }
            await Press(bite); Check("the bite gets the bandage", bite.Bandage == "bandage" && pack.Count("bandage") == 0);
            await Press(scratch); Check("the scratch gets a plaster", scratch.Bandage == "plasters");
            await Press(cut); Check("the dirty cut is cleaned first", cut.Dirt < 0.05f && cut.Bandage == "" && pack.Count("disinfectant") == 0);
            await Press(cut); Check("then the rag goes round it", cut.Bandage == "rag" && pack.Count("rag") == 0 && !you.Bleeding);
            await Picture(folder, "3_looked_after"); _pack.Hide();
            you.Catch(new Random(1)); _stash.Save(); var again = new Stash(_tests + "stash.json");
            Check("wounds and illness are remembered", again.You.Wounds.Count == 3 && again.You.Wounds[0].At == Part.LeftArm && again.You.Wounds[0].Bandage == "bandage" && again.You.Infected && Math.Abs(again.You.EndsAt - you.EndsAt) < 1);

            // the end, on the third floor, and up again
            var mine = pack.Stacks.ToList();
            var (house, ox, oz) = await EnterFlats();
            var spot = house.Model.Furniture.First(f => f.Kind == "wardrobe" && house.Model.StoreyAt(f.Floor + 0.1f) == 2);
            await StandBy(house, spot); Rules.RiseSeconds.Value = 20;
            you.Lived = you.EndsAt; for (int i = 0; i < 200 && !_you.Down; i++) { you.Tick(0.1f, 1); await Tick(1); }
            await Tick(280); await Picture(folder, "4_end");
            var gone = _stash.Gone[^1];
            Check("dead of it, and due to rise", gone.Cause == "the infection" && gone.Rises >= 0 && _stash.Empty(_bodies.SpotOf(gone)) == false, gone.Cause);
            WorldClock.Skip(30); Check("not while you're still looking", _stash.Gone[^1].Walks && _horde.All.All(i => !i.WasYou));
            Key_(Key.Enter); await Frames(3); while (_you.Frozen) await Tick(1);
            (house, ox, oz) = await EnterFlats(); _horde.Harmless = true;
            for (int i = 0; i < 600 && !_horde.All.Any(i => i.WasYou && i.Now is not Infected.State.Down); i++) await Tick(1);
            var me = _horde.All.FirstOrDefault(i => i.WasYou);
            Check("it's up, two floors above, in its building", me != null && me.In == house && Rooms.StoreyAt(house, me.GlobalPosition.Y) == 2 && !_bodies.Seen(gone), me == null ? "nobody" : $"{me.Now}, {me.GlobalPosition.Y - house.Model.Floor:0.0} m up");
            if (me != null)
            {
                await StandBy(house, spot); _horde.Harmless = true;
                for (int i = 0; i < 900 && me.GlobalPosition.DistanceTo(_you.GlobalPosition) > 1.1f; i++) await Tick(1);
                Check("it comes for you", me.Now == Infected.State.Chase, $"{me.GlobalPosition.DistanceTo(_you.GlobalPosition):0.0} m away"); await Picture(folder, "5_you");
                Check("you can't search it on its feet", Reachable().All(s => s.Furniture != "gone"));
                // away and back: it keeps its place
                _stash.Save(); var kept = new Stash(_tests + "stash.json"); Check("also after loading", kept.Gone[^1].Walks && kept.Gone[^1].Key == me.Key && kept.Open(_bodies.SpotOf(gone)).Stacks.SequenceEqual(mine));
                pack.Add("axe", 1);
                for (int i = 0; i < 2400 && me.Now != Infected.State.Dead; i++)
                {
                    _aim = ((me.GlobalPosition - _you.GlobalPosition) with { Y = 0 }).Normalized(); await Tick(1);
                    if (_swing == null && _horde.InFront(1.3f).Contains(me)) Strike();
                }
                await Tick(90);
                Check("put down for good, and searchable", me.Now == Infected.State.Dead && _stash.Gone[^1] is { Down: true, Walks: false } && Reachable().Any(s => s.Key == gone.Key), string.Join(", ", Reachable().Select(s => s.Furniture)));
                await Picture(folder, "6_down");
                var there = Reachable().FirstOrDefault(s => s.Key == gone.Key);
                if (there != null) { _pack.Show(there); await Frames(3); Key_(Key.Space); await Frames(3); _pack.Hide(); }
                Check("the backpack's things are yours again", mine.All(m => pack.Count(m.Id) >= m.Count), $"{pack.Stacks.Sum(s => s.Count)} things");
                Travel(_start.X, _start.Z); while (_you.Frozen) await Tick(1); await EnterFlats(); await StandBy(house = _rooms.All.First(r => r.Id == house.Id), spot); await Tick(60);
                Check("it stays down when you come back", _horde.All.All(i => !i.WasYou) && _bodies.Seen(_stash.Gone[^1]));
            }
            Rules.Normal();
            Rules.BiteInfects.Value = Rules.CutInfects.Value = Rules.ScratchInfects.Value = 0; var safe = Fresh(); var many = new Random(1); for (int i = 0; i < 200; i++) safe.Struck(many, true, 0);
            bool never = !safe.Infected; Rules.Everybody.Value = 1; bool all = Fresh().WillRise; Rules.Rise.Value = 0; bool none = !Fresh().WillRise;
            Check("infection can be switched off, or given to everybody, or nobody rises", never && all && none); Rules.Normal();
            GD.Print($"[Wounds] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[Wounds] " + e); }
        GetTree().Quit();
    }
}
