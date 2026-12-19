using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BalticDrive.Core;
using BalticDrive.Items;
using Godot;

namespace Mist;

/// <summary>A piece of furniture that can be searched: its name in the world, what kind it is, and which list its finds come from.</summary>
public sealed record Spot(string Key, string Furniture, string List, string? Room, Vector3 At, string? Name = null)
{
    /// <summary>What it's called on the screen: a name, or what sort of thing it is.</summary>
    public string Called => Name ?? Stash.NameOf(Furniture);
}

/// <summary>Somebody who didn't make it: where they lie (in the world; the building and storey, "" outdoors), and of what. Their
/// backpack is an opened piece like any other, under the same key.</summary>
/// <param name="Rises">When they get up (the world's clock, seconds); below 0: never.</param>
/// <param name="Down">Up, and put down again: for good.</param>
public sealed record Gone(string Key, double X, double Y, double Z, float Turn, string In, int Storey, string Cause, double Rises = -1, bool Down = false, int Seed = 0, string Name = "")
{
    /// <summary>Walking about, backpack and all.</summary>
    public bool Walks => !Down && Rises >= 0 && WorldClock.Seconds >= Rises;
}

/// <summary>
/// The one place that knows what lies where: what's in your backpack and in every piece of furniture anybody has opened. What a
/// piece holds is rolled from its name the first time, so it's the same whoever opens it first; from then on it is remembered.
/// Nothing else changes these lists: the screen asks (<see cref="Move"/>, <see cref="Send"/>) and is told what happened. With more
/// players this stays on one machine, and two hands can't take the same tin. Items and squares are Baltic Drive's
/// (Items/Items.cs: Inventory, LootTables). Saved in user://stash.json.
/// </summary>
public sealed class Stash
{
    public static int PackCols => (int)MathF.Round(Rules.PackCols);
    public static int PackRows => (int)MathF.Round(Rules.PackRows);
    public static float PackHolds => Rules.PackHolds;
    /// <summary>What you can carry: the backpack's kilos, and your own strength.</summary>
    public float Holds => MathF.Max(1, PackHolds + You.ExtraKilos);

    public readonly Inventory Pack = new Inventory(PackHolds).Grid(PackCols, PackRows);
    /// <summary>How you are; kept here so that it's saved together with what you've eaten.</summary>
    public Body You { get; private set; } = new();
    public readonly List<Gone> Gone = new();
    private readonly Dictionary<string, Inventory> _opened = new();
    private readonly string _path;
    private double _unsaved = -1, _sinceSave;

    public int Opened => _opened.Count;

    public Stash(string file) { _path = ProjectSettings.GlobalizePath(file); Load(); Refit(); }

    // ---- what is found where -------------------------------------------------------------------------------------------

    /// <summary>The list a piece's finds come from: Tecton says what sort of piece it is; the room says whose.</summary>
    public static string ListFor(string furniture, string tecton, string? room) => (furniture, room) switch
    {
        ("shop_shelf", _) or ("shelves", "shop") or ("display_stand", _) => "shop",
        ("shop_cooler", _) => "shop_fridge",
        ("checkout" or "shop_counter", _) => "till",
        ("pallet_rack", _) => "store",
        ("workbench", "garage") or ("shelves" or "bookshelf", "garage") => "garage",
        ("workbench", _) or (_, "workshop") => "workshop",
        ("locker", _) => "locker",
        (_, "sacristy") => "sacristy",
        ("desk", "office" or "meeting") => "office",
        ("bookshelf", "office" or "meeting" or "corridor") => "papers",
        ("desk" or "bookshelf", "classroom" or "playroom") => "school",
        ("basin", "toilet" or "ward") => "washroom",
        ("bookshelf", "living" or "bedroom" or "hall") => "books",
        ("shelves", "storage" or "warehouse" or "backroom") => "store",
        _ => tecton,
    };

    public static string NameOf(string furniture) => furniture switch
    {
        "nightstand" => "the bedside table", "wardrobe" => "the wardrobe", "desk" => "the desk", "bookshelf" => "the bookcase", "tv_unit" => "the low cabinet",
        "fridge" => "the fridge", "counter" => "the kitchen cupboards", "basin" => "the bathroom cabinet", "shoe_cabinet" => "the hall cabinet", "shelves" => "the shelves",
        "shop_shelf" => "the shop shelves", "shop_cooler" => "the cold cabinet", "checkout" => "the checkout", "shop_counter" => "the counter", "pallet_rack" => "the racks",
        "workbench" => "the workbench", "locker" => "the lockers", "display_stand" => "the display", "gone" => "the one before you", _ => "the " + furniture.Replace('_', ' '),
    };

    private static (int Cols, int Rows) SizeOf(string furniture) => furniture switch
    {
        "nightstand" => (4, 3), "wardrobe" => (8, 7), "desk" => (6, 4), "bookshelf" => (8, 5), "tv_unit" => (8, 3), "fridge" => (6, 6), "counter" => (10, 4), "basin" => (6, 3),
        "shoe_cabinet" => (6, 4), "shop_shelf" => (10, 6), "pallet_rack" => (10, 8), "checkout" or "shop_counter" => (5, 3), "locker" => (6, 6), _ => (8, 6),
    };

    public bool Searched(Spot s) => _opened.ContainsKey(s.Key);
    public bool Empty(Spot s) => _opened.TryGetValue(s.Key, out var i) && i.IsEmpty;

    /// <summary>What lies in a piece of furniture; the first look decides it for good.</summary>
    public Inventory Open(Spot s)
    {
        _kinds[s.Key] = s.Furniture;
        if (_opened.TryGetValue(s.Key, out var have)) return have;
        var inv = new Inventory();
        foreach (var f in Found(s)) inv.Add(f);
        Lay(inv, s.Furniture);
        _opened[s.Key] = inv;
        You.Can.Learn(Skill.Searching, 5);
        Touch();
        return inv;
    }

    /// <summary>What a piece holds before anybody opens it: the list's roll, and more or less of each kind as the rules say.</summary>
    public static List<ItemStack> Found(Spot s)
    {
        var all = LootTables.Roll(s.List, s.Room, s.Key);
        var dice = new Random((int)(BadBuilding.Generation.Rng.Fnv1a("kinds " + s.Key) & 0x7fffffff));
        for (int i = all.Count - 1; i >= 0; i--)
        {
            double part = dice.NextDouble();       // always drawn, so that one kind's setting doesn't reshuffle the others
            float times = ItemDb.Get(all[i].Id)?.Category switch { "food" => Rules.LootFood, "drink" => Rules.LootDrink, "medical" => Rules.LootMedical, "tool" => Rules.LootTools, "book" => Rules.LootBooks, _ => Rules.LootOther };
            int n = (int)(all[i].Count * times + part);
            if (times == 1) continue;
            if (n > 0) all[i] = all[i] with { Count = n }; else all.RemoveAt(i);
        }
        return all;
    }

    /// <summary>The rules changed: the backpack gets its new size. What no longer fits stays until you take it out.</summary>
    public void Refit() { Pack.MaxWeight = Holds; Pack.Grid(PackCols, PackRows); }

    private static void Lay(Inventory inv, string furniture)
    {
        var (c, r) = SizeOf(furniture);
        inv.Grid(c, r, big: true, grow: true);
    }

    // ---- moving things ---------------------------------------------------------------------------------------------------

    /// <summary>Puts a pile, or some of it, on a certain square. Returns how many went; else <paramref name="why"/>.</summary>
    public int Move(Inventory from, int index, int count, Inventory to, int x, int y, bool turned, out string why)
    {
        int n = from.Put(index, count, to, x, y, turned, out string reason);
        why = reason switch { "heavy" => "Too heavy: the backpack holds " + Holds.ToString("0.#") + " kg.", "full" => "There's no room there.", "big" => "That doesn't go in a backpack.", _ => "" };
        if (n > 0) Touch();
        return n;
    }

    /// <summary>Sends a pile, or some of it, wherever there is room on the other side.</summary>
    public int Send(Inventory from, int index, int count, Inventory to, out string why)
    {
        why = "";
        if (index < 0 || index >= from.Stacks.Count) return 0;
        var s = from.Stacks[index];
        int n = from.Send(index, count, to);
        if (n > 0) { Touch(); return n; }
        var d = ItemDb.Get(s.Id);
        why = d != null && to.Weight + d.Weight > to.MaxWeight ? $"Too heavy: the backpack holds {Holds:0.#} kg." : "There's no room for that.";
        return 0;
    }

    /// <summary>Everything that fits. Returns how many things went.</summary>
    public int SendAll(Inventory from, Inventory to)
    {
        int n = from.MoveAllTo(to).Sum(s => s.Count);
        if (n > 0) Touch();
        return n;
    }

    // ---- the infected -----------------------------------------------------------------------------------------------------

    /// <summary>Who, and when (the world's clock, seconds).</summary>
    private readonly Dictionary<string, double> _killed = new();
    public bool Killed(string key) => _killed.TryGetValue(key, out double when) && (Rules.ReturnHours <= 0 || WorldClock.Seconds - when < Rules.ReturnHours * 3600);
    public void Kill(string key) { _killed[key] = WorldClock.Seconds; Touch(); }

    // ---- water ---------------------------------------------------------------------------------------------------------------

    /// <summary>What's left in each tap that was tried, in half bottles.</summary>
    private readonly Dictionary<string, int> _taps = new();

    /// <summary>What a tap held before anybody touched it (half bottles): nothing comes down the pipes any more, only what stayed
    /// in them.</summary>
    public static int TapHeld(string key)
    {
        float luck = BadBuilding.Generation.Rng.Fnv1a("tap " + key) % 10000 / 10000f, dry = Rules.TapsDry;
        if (luck < dry) return 0;
        luck = (luck - dry) / (1 - dry);
        return Math.Max(Rules.TapsHold > 0 ? 1 : 0, (int)MathF.Round((luck < 0.25f ? 1 : luck < 0.58f ? 2 : luck < 0.83f ? 4 : 5) * Rules.TapsHold));
    }
    /// <summary>Null: never tried.</summary>
    public int? TapLeft(string key) => _taps.TryGetValue(key, out int n) ? n : null;

    /// <summary>Takes up to so many half bottles out of a tap; returns how many came.</summary>
    private int Run(string tap, int halves)
    {
        int left = _taps.TryGetValue(tap, out int n) ? n : TapHeld(tap), got = Math.Min(left, halves);
        _taps[tap] = left - got;
        Touch();
        return got;
    }

    public int EmptyBottles => Pack.Count("empty_bottle");
    /// <summary>Is there something to light a cooker with?</summary>
    public bool HasFire => !Rules.BoilNeedsFire.On || Pack.CountMatching("tag:fire") > 0;

    /// <summary>One thing in the backpack becomes another where it lies (an empty bottle a full one). Says why not.</summary>
    private string? Turn(string from, string into)
    {
        int i = Pack.Stacks.FindIndex(s => s.Id == from);
        if (i < 0) return "It isn't there any more.";
        var (was, will) = (ItemDb.Def(from), ItemDb.Def(into));
        if (Pack.Weight - was.Weight + will.Weight > Pack.MaxWeight) return $"Too heavy: the backpack holds {Holds:0.#} kg.";
        if (Pack.Stacks[i].Count != 1 || (was.W, was.H) != (will.W, will.H)) return "There's no room for that.";
        Pack.Stacks[i] = Pack.Stacks[i] with { Id = into, Made = -1 };
        Touch();
        return null;
    }

    /// <summary>Fills an empty bottle: from a tap (its name), or else from where water never ends. Returns what to say.</summary>
    public string Fill(string? tap, bool clean)
    {
        // a tap's last half isn't worth a bottle: it's for drinking
        if (tap != null && (TapLeft(tap) ?? TapHeld(tap)) < 2) return Run(tap, 0) == 0 && TapLeft(tap) == 0 ? "The tap coughs. Nothing comes." : "Only a trickle: enough for a drink, not for a bottle.";
        if (Turn("empty_bottle", clean ? "water" : "dirty_water") is { } no) return no;
        if (tap != null) Run(tap, 2);
        return clean ? "You fill a bottle with clean water." : "You fill a bottle. Boil it before you drink it.";
    }

    /// <summary>Drinks straight from it. Returns what to say.</summary>
    public string Drink(string? tap, bool clean)
    {
        if (tap != null && Run(tap, 1) == 0) return "The tap coughs. Nothing comes.";
        string said = You.Gulp(clean);
        Touch();
        return said;
    }

    public string Boil() => !HasFire ? "Nothing to light it with." : Turn("dirty_water", "water") ?? "It boils, then back into the bottle. Safe to drink.";

    /// <summary>Eats, drinks or uses one of a pile: it's gone from there and in you, in one go. What it leaves (a bottle) goes back
    /// to the same place if there's room. Returns what to say; null when the thing isn't there any more.</summary>
    public string? Use(Inventory from, ItemStack what, Wound? on = null)
    {
        if (ItemDb.Get(what.Id) is not { } d || You.Refuse(d, on) != null || on != null && !You.Wounds.Contains(on)) return null;
        int stage = Freshness.Stage(what);
        if (from.TakeOne(what.Id, stage) is not { } one) return null;
        string said = You.Take(d, stage, on);
        if (d.Leaves != null && from.Add(d.Leaves, 1, one.Made, squeeze: false) == 0) said += $" No room for the {ItemDb.Get(d.Leaves)?.Name ?? "rest"}: you leave it.";
        Touch();
        return said;
    }

    /// <summary>You died here: the backpack stays with the body from this moment, written down at once. Leaving the game now
    /// neither loses it nor makes two of it.</summary>
    public void Died(double x, double y, double z, float turn, string building, int storey)
    {
        var g = new Gone($"gone/{Gone.Count + 1}", x, y, z, turn, building, storey, You.Cause, You.WillRise ? WorldClock.Seconds + Random.Shared.NextDouble() * Rules.RiseSeconds : -1, false, You.Who?.Seed ?? 0, You.Who?.FirstName ?? "");
        var left = new Inventory();
        left.Stacks.AddRange(Pack.Stacks);
        Pack.Stacks.Clear();
        Lay(left, "gone");
        _opened[g.Key] = left; _kinds[g.Key] = "gone";
        Gone.Add(g);
        Save();
    }

    /// <summary>Where one who got up is now, or was put down.</summary>
    public void Moved(string key, double x, double y, double z, float turn, string building, int storey, bool down)
    {
        int i = Gone.FindIndex(g => g.Key == key);
        if (i < 0) return;
        var was = Gone[i];
        Gone[i] = was with { X = x, Y = y, Z = z, Turn = turn, In = building, Storey = storey, Down = was.Down || down };
        if (down || Math.Abs(was.X - x) + Math.Abs(was.Z - z) > 2) Touch();
    }

    /// <summary>The life begins, as this person.</summary>
    public void Begin(Person who)
    {
        var was = You;
        You = new Body(who);
        if (Rules.SkillsKept > 0) You.Can.Inherit(was.Can, 1);       // (what was kept of the one before is in there already)
        Refit();
        Save();
    }

    /// <summary>Somebody else, with nothing. What was opened stays as it was left.</summary>
    public void SomebodyElse()
    {
        var was = You;
        You = new Body();
        if (Rules.SkillsKept > 0) You.Can.Inherit(was.Can, Rules.SkillsKept);
        Refit();
        Save();
    }

    // ---- remembering -----------------------------------------------------------------------------------------------------

    private void Touch() { if (_unsaved < 0) _unsaved = 2; }

    /// <summary>Time passes: food ages, and changes are written down a moment after they're made.</summary>
    public void Tick(double dt)
    {
        WorldClock.Tick(dt);
        if ((_sinceSave += dt) > 60) Touch();       // you get hungrier without touching anything
        if (_unsaved >= 0 && (_unsaved -= dt) < 0) Save();
    }

    private sealed class File2 { public int Version { get; set; } = 1; public double[] You { get; set; } = []; public List<object[]> Wounds { get; set; } = new(); public Person? Who { get; set; } public Dictionary<string, float> Skills { get; set; } = new(); public List<string> Read { get; set; } = new(); public Dictionary<string, double> Killed { get; set; } = new(); public Dictionary<string, int> Taps { get; set; } = new(); public List<object[]> Pack { get; set; } = new(); public List<Gone> Gone { get; set; } = new(); public Dictionary<string, Held> Opened { get; set; } = new(); }
    private sealed class Held { public string Furniture { get; set; } = ""; public List<object[]> Things { get; set; } = new(); }
    private readonly Dictionary<string, string> _kinds = new();       // what sort of piece each is, to lay it out the same after loading

    private static List<object[]> Write(Inventory i) => i.Stacks.Select(s => new object[] { s.Id, s.Count, s.Made, s.X, s.Y, s.Turned ? 1 : 0 }).ToList();

    public void Save()
    {
        _unsaved = -1; _sinceSave = 0;
        try
        {
            var f = new File2 { You = [You.Health, You.Food, You.Water, You.Healing, You.Lived, You.CaughtAt, You.EndsAt, You.Painless, You.Breath, You.Rest, You.Fear, You.Wet, You.Warm, You.Kills],
                Wounds = You.Wounds.Select(w => new object[] { w.At.ToString(), w.Kind.ToString(), w.Open, w.Blood, w.Dirt, w.Bandage, w.Worn, w.Care }).ToList(),
                Who = You.Who, Skills = Skills.All.ToDictionary(s => s.ToString(), s => You.Can.Got(s)), Read = You.Can.Read.ToList(), Pack = Write(Pack), Killed = _killed, Taps = _taps, Gone = Gone, Opened = _opened.ToDictionary(o => o.Key, o => new Held { Furniture = _kinds.GetValueOrDefault(o.Key, ""), Things = Write(o.Value) }) };
            string fresh = _path + ".new";       // whole or not at all: a crash while writing must not eat the backpack
            File.WriteAllText(fresh, JsonSerializer.Serialize(f));
            File.Move(fresh, _path, true);
            WorldClock.Save();
        }
        catch (Exception e) { Log.Error("Stash", e.Message); }
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(_path));
            void Read(JsonElement list, Inventory into)
            {
                foreach (var t in list.EnumerateArray())
                    into.Restore(new ItemStack(t[0].GetString()!, t[1].GetInt32(), t[2].GetDouble(), t[3].GetInt32(), t[4].GetInt32(), t[5].GetInt32() != 0));
            }
            var who = doc.RootElement.TryGetProperty("Who", out var person) && person.ValueKind == JsonValueKind.Object ? person.Deserialize<Person>() : null;
            if (doc.RootElement.TryGetProperty("You", out var y) && y.GetArrayLength() >= 5)       // (saves from before hunger have none)
                You = new Body(who) { Health = y[0].GetSingle(), Food = y[1].GetSingle(), Water = y[2].GetSingle(), Healing = y[3].GetSingle(), Lived = y[4].GetDouble() };
            if (y.ValueKind == JsonValueKind.Array && y.GetArrayLength() >= 8) { You.CaughtAt = y[5].GetDouble(); You.EndsAt = y[6].GetDouble(); You.Painless = y[7].GetSingle(); }
            if (y.ValueKind == JsonValueKind.Array && y.GetArrayLength() >= 14) { You.Breath = y[8].GetSingle(); You.Rest = y[9].GetSingle(); You.Fear = y[10].GetSingle(); You.Wet = y[11].GetSingle(); You.Warm = y[12].GetSingle(); You.Kills = y[13].GetInt32(); }
            if (doc.RootElement.TryGetProperty("Wounds", out var wounds))
                foreach (var w in wounds.EnumerateArray())
                    if (Enum.TryParse<Part>(w[0].GetString(), out var part) && Enum.TryParse<Harm>(w[1].GetString(), out var harm))
                        You.Wounds.Add(new Wound { At = part, Kind = harm, Open = w[2].GetSingle(), Blood = w[3].GetSingle(), Dirt = w[4].GetSingle(), Bandage = w[5].GetString() ?? "", Worn = w[6].GetSingle(), Care = w.GetArrayLength() > 7 ? w[7].GetSingle() : 1 });
            if (doc.RootElement.TryGetProperty("Skills", out var skills)) foreach (var s in skills.EnumerateObject()) if (Enum.TryParse<Skill>(s.Name, out var skill)) You.Can.Set(skill, s.Value.GetSingle());
            if (doc.RootElement.TryGetProperty("Read", out var books)) foreach (var t in books.EnumerateArray()) You.Can.Read.Add(t.GetString()!);
            if (You.Dead) { var last = You; You = new Body(); if (Rules.SkillsKept > 0) You.Can.Inherit(last.Can, Rules.SkillsKept); }       // the game was left on the last page: their things lie where they fell
            if (doc.RootElement.TryGetProperty("Killed", out var killed)) 
            {
                // (the first saves with infected had only the names)
                if (killed.ValueKind == JsonValueKind.Array) foreach (var k in killed.EnumerateArray()) _killed[k.GetString()!] = WorldClock.Seconds;
                else foreach (var k in killed.EnumerateObject()) _killed[k.Name] = k.Value.GetDouble();
            }
            if (doc.RootElement.TryGetProperty("Taps", out var taps)) foreach (var t in taps.EnumerateObject()) _taps[t.Name] = t.Value.GetInt32();
            if (doc.RootElement.TryGetProperty("Gone", out var gone)) Gone.AddRange(gone.Deserialize<List<Gone>>()!);
            Read(doc.RootElement.GetProperty("Pack"), Pack);
            foreach (var o in doc.RootElement.GetProperty("Opened").EnumerateObject())
            {
                var inv = new Inventory();
                Read(o.Value.GetProperty("Things"), inv);
                string kind = o.Value.GetProperty("Furniture").GetString() ?? "";
                Lay(inv, kind);
                _opened[o.Name] = inv; _kinds[o.Name] = kind;
            }
        }
        catch (Exception e)
        {
            // keep the broken file for a look; don't write over it
            Log.Error("Stash", $"{_path} can't be read ({e.Message}); kept as .broken");
            try { File.Copy(_path, _path + ".broken", true); } catch (IOException) { }
        }
    }
}
