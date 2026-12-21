using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using BalticDrive.Core;

namespace Mist;

/// <summary>One setting of the world: its number (a yes or no is 1 or 0), its limits, and what it does in plain words.</summary>
public sealed class Rule(string group, string key, float normal, float min, float max, bool yesNo, string about)
{
    public readonly string Group = group, Key = key, About = about;
    public readonly float Normal = normal, Min = min, Max = max;
    public readonly bool YesNo = yesNo;
    public float Value { get; internal set; } = normal;
    public bool On => Value > 0.5f;
    public string Name => $"{Group}.{Key}";
    public static implicit operator float(Rule r) => r.Value;
    public string Write(float v) => YesNo ? v > 0.5f ? "true" : "false" : v.ToString("0.####", CultureInfo.InvariantCulture);
}

/// <summary>
/// The rules of the world, all in one place: every number that decides how hard or how generous it is. The player has them in
/// sandbox.json beside the save (the game writes it, with a line of explanation to each); saving that file while the game runs is
/// enough to change them. To add one, add a line here and use it: the file, its explanation and its limits follow. Nothing goes in
/// that doesn't do anything yet. The server's own settings (ports, passwords) never belong here.
/// </summary>
public static class Rules
{
    private static readonly List<Rule> _all = new();
    private static readonly List<(string Group, string About)> _groups = new();
    public static IReadOnlyList<Rule> All => _all;

    private static string _group = "";
    private static bool Group(string name, string about) { _group = name; _groups.Add((name, about)); return true; }
    private static Rule Number(string key, float normal, float min, float max, string about) { var r = new Rule(_group, key, normal, min, max, false, about); _all.Add(r); return r; }
    private static Rule YesNo(string key, bool normal, string about) { var r = new Rule(_group, key, normal ? 1 : 0, 0, 1, true, about); _all.Add(r); return r; }

    // (the groups are fields too, so that everything is made in the order it stands here)
#pragma warning disable IDE0052
    private static readonly bool _body = Group("body", "Hunger, thirst, health");
    public static readonly Rule FoodMinutes = Number("food_minutes", 45, 1, 10000, "Minutes from full to starving, standing still.");
    public static readonly Rule WaterMinutes = Number("water_minutes", 30, 1, 10000, "Minutes from full to dying of thirst, standing still.");
    public static readonly Rule EffortWalk = Number("effort_walking", 1.2f, 0, 10, "How much faster you get hungry and thirsty walking.");
    public static readonly Rule EffortJog = Number("effort_jogging", 1.7f, 0, 10, "The same, jogging.");
    public static readonly Rule EffortSprint = Number("effort_sprinting", 2.5f, 0, 10, "The same, sprinting.");
    public static readonly Rule StartFood = Number("start_food", 85, 1, 100, "How full somebody new is (of 100).");
    public static readonly Rule StartWater = Number("start_water", 80, 1, 100, "How watered somebody new is (of 100).");
    public static readonly Rule StarvingHurts = Number("starving_hurts", 15, 0, 1000, "Health lost a minute when starving (you have 100).");
    public static readonly Rule ThirstHurts = Number("thirst_hurts", 24, 0, 1000, "Health lost a minute when dying of thirst.");
    public static readonly Rule Mends = Number("mends", 9, 0, 1000, "Health a minute that comes back by itself while you're fed and watered and don't bleed. Wounds slow it.");
    public static readonly Rule MendsUpTo = Number("mends_up_to", 100, 0, 100, "It comes back by itself only up to here.");
    public static readonly Rule BandageHeals = Number("medicine_heals", 1, 0, 10, "How much health a first aid kit gives back at once (times the normal 20).");
    public static readonly Rule RottenHurts = Number("rotten_food_hurts", 10, 0, 100, "Health lost by eating something rotten.");
    public static readonly Rule DirtyHurts = Number("dirty_water_hurts", 8, 0, 100, "Health lost by drinking river water that wasn't boiled.");

    private static readonly bool _moving = Group("moving", "How fast you are: on your feet in metres a second, and with your hands");
    public static readonly Rule Walk = Number("walk", 1.8f, 0.3f, 10, "Walking.");
    public static readonly Rule Jog = Number("jog", 4.2f, 0.3f, 12, "Jogging (Shift).");
    public static readonly Rule Sprint = Number("sprint", 6.4f, 0.3f, 15, "Sprinting (Alt).");
    public static readonly Rule Sneak = Number("sneak", 1.2f, 0.2f, 10, "Sneaking (C).");
    public static readonly Rule Weakest = Number("weakest", 0.65f, 0.1f, 1, "The share of your pace left when you're nearly dead.");

    public static readonly Rule Hands = Number("hands", 1, 0.1f, 25, "How fast you do things: eat, drink, fill, boil, search (times the normal; 2: twice as fast).");

    private static readonly bool _breath = Group("breath", "Getting out of breath, and sleep");
    public static readonly Rule SprintSeconds = Number("sprint_seconds", 45, 1, 100000, "How long you can sprint, fresh and with a light backpack.");
    public static readonly Rule JogSeconds = Number("jog_seconds", 240, 1, 100000, "How long you can jog.");
    public static readonly Rule RecoverSeconds = Number("recover_seconds", 50, 1, 100000, "How long until you have your breath back, standing still and rested.");
    public static readonly Rule BlowsTire = Number("blows_tire", 1, 0, 10, "How much breath blows take (times the normal: 9 of 100 for an axe, 6 for a hammer, 3 for a knife).");
    public static readonly Rule SleepNeeded = YesNo("sleep_needed", true, "Whether you have to sleep. Several people on one server may not want to.");
    public static readonly Rule AwakeMinutes = Number("awake_minutes", 60, 1, 100000, "Minutes from rested to asleep on your feet.");
    public static readonly Rule NightMinutes = Number("night_minutes", 20, 1, 10000, "Minutes of sleep from that to rested. They pass in a few seconds, but not for your stomach.");

    private static readonly bool _feelings = Group("feelings", "Fear and weather");
    public static readonly Rule Fright = Number("fear", 1, 0, 10, "How frightening the infected are (times the normal). It makes you clumsy and weak. 0: not at all.");
    public static readonly Rule Outdoors = Number("degrees_outdoors", 7, -50, 50, "How warm the air is. You have about 12 degrees' worth of clothes on and are comfortable between 15 and 30.");
    public static readonly Rule IndoorsWarmer = Number("degrees_warmer_indoors", 8, 0, 50, "How much warmer it is in a building.");
    public static readonly Rule ColdHurts = Number("cold_hurts", 1, 0, 10, "How fast real cold takes your health (times the normal).");

    private static readonly bool _people = Group("people", "Who you are");
    public static readonly Rule Choose = YesNo("choose_job_and_traits", true, "Whether you choose who you are before each life. Otherwise everybody is like most people.");
    public static readonly Rule FreePoints = Number("free_points", 0, -100, 100, "Points for good traits that everybody has, on top of the job's (whole numbers).");

    private static readonly bool _skills = Group("skills", "Learning. Every level of a skill takes half as much again as the one before");
    public static readonly Rule Learning = Number("learning", 1, 0, 1000, "How fast you learn everything (times the normal). 0: not at all.");
    public static readonly Rule LearnFitness = Number("fitness", 1, 0, 1000, "Fitness: running and fighting. Less breath lost, quicker back.");
    public static readonly Rule LearnStrength = Number("strength", 1, 0, 1000, "Strength: fighting and carrying. More kilos, harder blows.");
    public static readonly Rule LearnRunning = Number("running", 1, 0, 1000, "Running.");
    public static readonly Rule LearnSneaking = Number("sneaking", 1, 0, 1000, "Sneaking, most of all near those who haven't noticed you.");
    public static readonly Rule LearnAxes = Number("axes", 1, 0, 1000, "Axes.");
    public static readonly Rule LearnBlunt = Number("blunt_weapons", 1, 0, 1000, "Hammers and saucepans.");
    public static readonly Rule LearnBlades = Number("blades", 1, 0, 1000, "Knives, scissors, screwdrivers.");
    public static readonly Rule LearnBrawling = Number("brawling", 1, 0, 1000, "Shoving and kicking.");
    public static readonly Rule LearnFirstAid = Number("first_aid", 1, 0, 1000, "First aid: dressing your wounds.");
    public static readonly Rule LearnSearching = Number("searching", 1, 0, 1000, "Searching furniture nobody has searched.");
    public static readonly Rule BooksHelp = Number("books_help", 3, 1, 100, "How much faster you learn what you have read about.");
    public static readonly Rule ReadingSeconds = Number("reading_seconds", 20, 0, 10000, "How long a book takes to read.");
    public static readonly Rule StartFitness = Number("start_fitness", 5, 0, 10, "The fitness somebody new has. At 5 it changes nothing.");
    public static readonly Rule StartStrength = Number("start_strength", 5, 0, 10, "The strength somebody new has. At 5 it changes nothing.");
    public static readonly Rule SkillsKept = Number("kept_by_the_next", 0, 0, 1, "The share of what you have learnt that whoever comes after you knows too.");

    private static readonly bool _backpack = Group("backpack", "What you can carry");
    public static readonly Rule PackCols = Number("squares_across", 8, 3, 20, "Squares across (whole numbers).");
    public static readonly Rule PackRows = Number("squares_down", 6, 3, 14, "Squares down (whole numbers).");
    public static readonly Rule PackHolds = Number("kilos", 14, 1, 1000, "How many kilos it holds.");
    public static readonly Rule LightUpTo = Number("light_up_to", 8, 0, 1000, "Up to how many kilos you don't notice it. Above, it slows you and takes your breath.");
    public static readonly Rule LookTime = Number("search_seconds", 1.1f, 0, 60, "How long the first look into a piece of furniture takes.");

    private static readonly bool _loot = Group("loot", "What there is to find. Furniture that was already opened keeps what's in it");
    public static readonly Rule LootAll = Number("everything", 1, 0, 10, "How much there is of everything (times the normal).");
    public static readonly Rule LootFood = Number("food", 1, 0, 10, "Food, on top of that.");
    public static readonly Rule LootDrink = Number("drink", 1, 0, 10, "Drinks.");
    public static readonly Rule LootMedical = Number("medicine", 1, 0, 10, "Bandages, painkillers, first aid.");
    public static readonly Rule LootTools = Number("tools", 1, 0, 10, "Tools, and so weapons, matches and torches.");
    public static readonly Rule LootBooks = Number("skill_books", 1, 0, 10, "Books to learn from.");
    public static readonly Rule LootOther = Number("other", 1, 0, 10, "Everything else: books, cloth, nails, empty bottles.");
    public static readonly Rule FoodSpoil = Number("food_spoils", 1, 0, 100, "How fast food goes off. 1: a day of freshness is an hour of play. 0: never.");

    private static readonly bool _water = Group("water", "Taps and boiling");
    public static readonly Rule TapsDry = Number("taps_dry", 0.4f, 0, 1, "The share of taps with nothing left in the pipes (1: all of them). Taps already tried don't change.");
    public static readonly Rule TapsHold = Number("taps_hold", 1, 0, 100, "How much the others hold (times the normal half to two and a half bottles).");
    public static readonly Rule BoilSeconds = Number("boil_seconds", 8, 0, 600, "How long a bottle takes to boil.");
    public static readonly Rule BoilNeedsFire = YesNo("boiling_needs_matches", true, "Whether a cooker needs matches or a lighter.");

    private static readonly bool _infected = Group("infected", "The infected");
    public static readonly Rule HowMany = Number("how_many", 1, 0, 10, "How many there are (times the normal). 0: none.");
    public static readonly Rule ReturnHours = Number("return_after_hours", 0, 0, 10000, "Hours of play until somebody else stands where one was killed. 0: never.");
    public static readonly Rule PaceSlowest = Number("pace_slowest", 1.2f, 0.1f, 10, "How fast the slowest come after you (metres a second; your walk is 1.8).");
    public static readonly Rule PaceFastest = Number("pace_fastest", 1.6f, 0.1f, 10, "How fast the fastest do. Each keeps its own pace, somewhere between.");
    public static readonly Rule Toughness = Number("health", 60, 1, 10000, "How much it takes to kill one.");
    public static readonly Rule HitLeast = Number("hits_at_least", 7, 0, 1000, "The least health one of their blows takes.");
    public static readonly Rule HitMost = Number("hits_at_most", 12, 0, 1000, "The most.");
    public static readonly Rule Sight = Number("sight", 15, 0, 60, "From how many metres they see you, in front of them.");
    public static readonly Rule SightSneaking = Number("sight_sneaking", 8, 0, 60, "The same while you sneak.");
    public static readonly Rule TorchShows = Number("torch_shows_you", 1.35f, 1, 5, "How much further they see you with your torch on (times).");
    public static readonly Rule HearSneak = Number("hear_sneaking", 1.5f, 0, 100, "From how many metres they hear you sneak.");
    public static readonly Rule HearWalk = Number("hear_walking", 5, 0, 100, "Walk.");
    public static readonly Rule HearJog = Number("hear_jogging", 13, 0, 100, "Jog.");
    public static readonly Rule HearSprint = Number("hear_sprinting", 22, 0, 100, "Sprint.");
    public static readonly Rule Alerts = Number("warn_each_other", 9, 0, 100, "When one sees you, the others within so many metres look up.");
    public static readonly Rule Remembers = Number("remember_seconds", 14, 0, 3600, "How long they keep following after they lose sight of you.");
    public static readonly Rule HoldOn = Number("hold_you_back", 0.25f, 0, 1, "The share of your pace each one within arm's length takes away.");

    private static readonly bool _hearing = Group("hearing", "What your figure hears (how loud it is altogether is in the look menu)");
    public static readonly Rule HearThem = Number("hear_infected_from", 32, 0, 100, "How many metres off you hear the infected. Walls make them dull.");
    public static readonly Rule FarSounds = Number("far_sounds_minutes", 4, 0, 1000, "Something is heard far off about every so many minutes (0: never).");

    private static readonly bool _seeing = Group("seeing", "What your figure sees and remembers, and the green outlines of those it sees but a building hides from you");
    public static readonly Rule Outlined = YesNo("outlines", true, "Whether there are outlines. Without them a building in the way can hide the infected, and you.");
    public static readonly Rule SeeDark = Number("see_in_the_dark", 10, 0, 100, "How many metres off your figure makes somebody out by moonlight.");
    public static readonly Rule SeeTorch = Number("see_by_torch", 24, 0, 100, "The same for somebody in the light of its torch.");
    public static readonly Rule SeeLamps = Number("see_under_lamps", 45, 0, 100, "The same for somebody under a burning street lamp. Thick mist halves all three.");

    public static readonly Rule HideUnseen = YesNo("hide_what_you_cannot_see", true, "Whether places your figure has never seen are black, and nobody is shown where it isn't looking.");
    public static readonly Rule Remember = YesNo("remember_places", true, "Whether places it has seen stay in the picture, dimmed. Somebody new remembers nothing.");
    public static readonly Rule RememberedDim = Number("remembered_dimmed_by", 0.55f, 0, 1, "How much darker remembered places are (0: not at all, 1: black).");
    public static readonly Rule SeePlaces = Number("see_places_outdoors", 45, 0, 64, "How many metres off your figure sees streets and houses by moonlight. Thick mist halves it.");
    public static readonly Rule SeeDarkRooms = Number("see_in_dark_rooms", 3, 0, 64, "The same in a dark building, without the torch.");
    public static readonly Rule SeeBehind = Number("notice_behind", 3, 0, 64, "How many metres behind it your figure notices what is there.");

    private static readonly bool _wounds = Group("wounds", "What their blows do to you");
    public static readonly Rule Skin = Number("break_the_skin", 0.7f, 0, 1, "How often a blow leaves a wound and not just a bruise (1: always).");
    public static readonly Rule Cuts = Number("deep_cuts", 0.3f, 0, 1, "How many of the wounds are deep cuts. What's neither cut nor bite is a scratch.");
    public static readonly Rule Bites = Number("bites", 0.15f, 0, 1, "How many are bites, from in front.");
    public static readonly Rule BitesBehind = Number("bites_from_behind", 0.45f, 0, 1, "How many are bites, from behind.");
    public static readonly Rule Severity = Number("severity", 1, 0.1f, 10, "How serious they are: how long they bleed and take to heal, how much they hurt and hinder (times the normal).");
    public static readonly Rule Bleeding = Number("bleeding", 1, 0, 10, "How fast you lose blood (times the normal: 1 health a minute from a scratch, 5 from a cut, 8 from a bite).");
    public static readonly Rule Heals = Number("healing", 1, 0, 100, "How fast wounds heal (times the normal: 12, 35 and 70 minutes when bandaged).");
    public static readonly Rule Dirt = Number("dirty_wounds", 1, 0, 10, "How fast wounds get dirty, and how bad that is (times the normal). 0: they never fester.");

    private static readonly bool _infection = Group("infection", "The illness they carry. A day is an hour of play");
    public static readonly Rule BiteInfects = Number("bite_infects", 1, 0, 1, "How often a bite gives it to you (1: always).");
    public static readonly Rule CutInfects = Number("cut_infects", 0.25f, 0, 1, "How often a deep cut does. For spit only, put 0 here and below.");
    public static readonly Rule ScratchInfects = Number("scratch_infects", 0.07f, 0, 1, "How often a scratch does.");
    public static readonly Rule DaysLeast = Number("days_at_least", 2, 0, 1000, "Days from catching it to the end, at least.");
    public static readonly Rule DaysMost = Number("days_at_most", 3, 0, 1000, "At most.");
    public static readonly Rule Rise = YesNo("they_rise", true, "Whether those who die with it get up again.");
    public static readonly Rule Everybody = YesNo("everybody_has_it", false, "Whether everybody gets up again, whatever they died of.");
    public static readonly Rule RiseSeconds = Number("rise_within_seconds", 60, 0, 1000000, "How long they lie before they get up: anything up to this.");

    private static readonly bool _fighting = Group("fighting", "Hitting back. An infected has 60 health, see above");
    public static readonly Rule Axe = Number("axe", 60, 0, 10000, "What a blow with an axe takes.");
    public static readonly Rule Hammer = Number("hammer", 34, 0, 10000, "A hammer.");
    public static readonly Rule Knife = Number("kitchen_knife", 28, 0, 10000, "A kitchen knife.");
    public static readonly Rule Saucepan = Number("saucepan", 22, 0, 10000, "A saucepan.");
    public static readonly Rule Screwdriver = Number("screwdriver", 20, 0, 10000, "A screwdriver.");
    public static readonly Rule Scissors = Number("scissors", 15, 0, 10000, "Scissors.");
    public static readonly Rule BootHurts = Number("boot", 26, 0, 10000, "A kick at one that lies down.");
    public static readonly Rule ShoveHurts = Number("shove", 0, 0, 10000, "A shove with bare hands.");
    public static readonly Rule ShoveFalls = Number("shove_knocks_down", 0.3f, 0, 1, "How often a shove knocks one down (1: always).");
    public static readonly Rule BlowFalls = Number("blow_knocks_down", 0.35f, 0, 1, "How often a blow with a weapon does.");

    public static readonly Rule Several = YesNo("one_swing_several", true, "Whether an axe can hit two at once, a shove push two, and a heavy weapon drive back the next one.");

    private static readonly bool _map = Group("map", "The map of Poland (M)");
    public static readonly Rule Teleport = YesNo("travel", true, "Whether T on the map takes you anywhere at once.");
    public static readonly Rule Crosses = YesNo("crosses", true, "Whether the map shows where the ones before you lie.");
#pragma warning restore IDE0052

    // ---- the file ---------------------------------------------------------------------------------------------------------------

    private static string? _path;
    private static DateTime _read;
    private static double _look;
    /// <summary>Settings in the file that this version doesn't know: kept as they are, and written back.</summary>
    private static readonly Dictionary<string, List<(string Key, string Raw)>> _strangers = new();

    /// <summary>Everything as normal, and no file: for the self-tests.</summary>
    public static void Normal() { _path = null; _strangers.Clear(); foreach (var r in _all) r.Value = r.Normal; }

    /// <summary>Reads the file, or makes it. Returns what the player should know, or null.</summary>
    public static string? Open(string path)
    {
        Normal();
        _path = path;
        if (!File.Exists(path)) { Write(); Log.Info("Rules", $"made {path}"); return null; }
        string? news = Read(out int missing, out bool good);
        if (good && missing > 0) { Write(); Log.Info("Rules", $"{missing} new settings added to {path}"); }
        _read = Stamp();
        return news;
    }

    /// <summary>Looks once a second whether the file was saved. Returns what changed, in words, or null.</summary>
    public static string? Watch(double dt)
    {
        if (_path == null || (_look -= dt) > 0) return null;
        _look = 1;
        var stamp = Stamp();
        if (stamp == _read || stamp == default) return null;
        _read = stamp;
        var before = _all.ToDictionary(r => r, r => r.Value);
        string? trouble = Read(out _, out bool good);
        if (!good) return trouble;
        var changed = _all.Where(r => before[r] != r.Value).ToList();
        string news = changed.Count == 0 ? "" : changed.Count <= 3 ? "Sandbox: " + string.Join(", ", changed.Select(r => $"{r.Name} is now {r.Write(r.Value)}")) + "." : $"Sandbox: {changed.Count} settings changed.";
        news = (news + " " + trouble).Trim();
        return news == "" ? null : news;
    }

    private static DateTime Stamp() { try { return File.GetLastWriteTimeUtc(_path!); } catch (IOException) { return default; } }

    /// <summary>Takes the values from the file. A file that can't be read changes nothing.</summary>
    private static string? Read(out int missing, out bool good)
    {
        missing = 0; good = false;
        var trouble = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(_path!), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("it should start with {");
            var seen = new HashSet<Rule>();
            var known = _all.ToDictionary(r => r.Name);
            _strangers.Clear();
            foreach (var g in doc.RootElement.EnumerateObject())
            {
                if (g.Value.ValueKind != JsonValueKind.Object) { Stranger("", g); continue; }
                foreach (var s in g.Value.EnumerateObject())
                {
                    if (!known.TryGetValue($"{g.Name}.{s.Name}", out var r)) { Stranger(g.Name, s); continue; }
                    seen.Add(r);
                    float? v = s.Value.ValueKind switch { JsonValueKind.Number => (float)s.Value.GetDouble(), JsonValueKind.True => 1, JsonValueKind.False => 0, _ => null };
                    if (v is not { } n || float.IsNaN(n)) { trouble.Add($"{r.Name} should be {(r.YesNo ? "true or false" : "a number")}"); r.Value = r.Normal; continue; }
                    r.Value = Math.Clamp(n, r.Min, r.Max);
                    if (r.Value != n) trouble.Add($"{r.Name} can be {r.Write(r.Min)} to {r.Write(r.Max)}");
                }
            }
            foreach (var r in _all.Where(r => !seen.Contains(r))) { r.Value = r.Normal; missing++; }
            good = true;
        }
        catch (JsonException e) { trouble.Add(e.LineNumber is { } line ? $"can't be read, look at line {line + 1}" : "can't be read: " + e.Message); }
        catch (IOException e) { trouble.Add("can't be opened: " + e.Message); }
        if (trouble.Count == 0) return null;
        string say = "sandbox.json: " + string.Join("; ", trouble.Take(3)) + (trouble.Count > 3 ? $" and {trouble.Count - 3} more" : "") + ".";
        Log.Warn("Rules", say);
        return say;

        void Stranger(string group, JsonProperty p)
        {
            if (!_strangers.TryGetValue(group, out var list)) _strangers[group] = list = new();
            list.Add((p.Name, p.Value.GetRawText()));
            trouble.Add($"\"{(group == "" ? "" : group + ".")}{p.Name}\" isn't a setting");
        }
    }

    /// <summary>Writes the whole file anew: every setting, what it does, its limits, and its value now.</summary>
    private static void Write()
    {
        var b = new StringBuilder();
        b.Append("{\n  // The rules of this world. Change a number and save: the game notices while it runs.\n");
        b.Append("  // If something can't be read, the game says where and keeps the old values. Delete this file to get the normal world back.\n");
        var groups = _groups.Select(g => g.Group).Concat(_strangers.Keys.Where(k => k != "" && _groups.All(g => g.Group != k))).ToList();
        for (int i = 0; i < groups.Count; i++)
        {
            string g = groups[i];
            string about = _groups.FirstOrDefault(x => x.Group == g).About ?? "Not known to this version of the game";
            b.Append($"\n  // ---- {about} ----\n  {JsonSerializer.Serialize(g)}: {{\n");
            var lines = new List<(string? About, string Line)>();
            foreach (var r in _all.Where(r => r.Group == g))
                lines.Add(($"{r.About} ({(r.YesNo ? "true or false" : $"{r.Write(r.Min)} to {r.Write(r.Max)}")}; normally {r.Write(r.Normal)})", $"{JsonSerializer.Serialize(r.Key)}: {r.Write(r.Value)}"));
            if (_strangers.TryGetValue(g, out var odd)) foreach (var (key, raw) in odd) lines.Add(("Not known to this version of the game.", $"{JsonSerializer.Serialize(key)}: {raw}"));
            for (int k = 0; k < lines.Count; k++) b.Append($"    // {lines[k].About}\n    {lines[k].Line}{(k < lines.Count - 1 ? "," : "")}\n");
            b.Append("  }").Append(i < groups.Count - 1 || _strangers.ContainsKey("") ? ",\n" : "\n");
        }
        if (_strangers.TryGetValue("", out var loose)) b.Append("\n  " + string.Join(",\n  ", loose.Select(l => $"{JsonSerializer.Serialize(l.Key)}: {l.Raw}")) + "\n");
        b.Append("}\n");
        try
        {
            File.WriteAllText(_path + ".new", b.ToString());       // whole or not at all
            File.Move(_path + ".new", _path!, true);
            _read = Stamp();
        }
        catch (IOException e) { Log.Error("Rules", e.Message); }
    }
}
