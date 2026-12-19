using System;
using BalticDrive.Items;

namespace Mist;

/// <summary>
/// How you are: fed, watered, whole. Runs down with time and effort; what you eat and drink fills it; at nothing it costs health.
/// Nothing is eaten by itself: that is the player's to decide. The rules grew out of Baltic Drive's Survival. Kept and saved by the
/// <see cref="Stash"/>, so that a tin is never both eaten and still in the backpack.
/// </summary>
public sealed partial class Body
{
    /// <summary>Minutes from full to empty, standing still.</summary>
    public static float FoodMinutes => Rules.FoodMinutes;
    public static float WaterMinutes => Rules.WaterMinutes;

    /// <summary>All of them 0..100; 100 is good.</summary>
    public float Health = 100, Food = Rules.StartFood, Water = Rules.StartWater;
    /// <summary>Health still to come from a bandage.</summary>
    public float Healing;
    /// <summary>Seconds this somebody has lasted.</summary>
    public double Lived;
    /// <summary>What this somebody has learnt.</summary>
    public readonly Skills Can = new();
    /// <summary>Who this is; null: nobody in particular (tests, and a life that hasn't begun).</summary>
    public readonly Person? Who;
    /// <summary>How they differ from most people.</summary>
    public readonly Mods Mod = new();
    public float ExtraKilos => Can.ExtraKilos + Mod.Kilos;

    public Body(Person? who = null)
    {
        if ((Who = who) == null) return;
        Mod = who!.Mods();
        Can.Talent = Mod.Learns; Can.CantRead = Mod.CantRead;
        foreach (var s in Skills.All) Can.Set(s, Skills.Total(who.Starts(s, Can.Level(s))));
    }

    private string _cause = "";

    public bool Dead => Health <= 0;
    /// <summary>What did it: "You died of ...".</summary>
    public string Cause => _cause != "" ? _cause : Water <= 0 ? "thirst" : "hunger";

    public bool CanSprint => Water > 15 && Food > 8 && Health > 25 && Legs > 0.85f && Fever < 0.6f && Ready;
    /// <summary>How much of your usual pace is left.</summary>
    public float Strength => (Rules.Weakest + (1 - Rules.Weakest) * Math.Clamp(Health / 50, 0, 1)) * (Food <= 0 || Water <= 0 ? 0.9f : 1) * Legs * (1 - 0.2f * Pain) * Going;

    public static float Effort(float speed) => speed < 0.4f ? 1 : speed > (Rules.Jog + Rules.Sprint) / 2 ? Rules.EffortSprint : speed > (Rules.Walk + Rules.Jog) / 2 ? Rules.EffortJog : Rules.EffortWalk;

    public void Tick(float dt, float effort)
    {
        if (Dead) return;
        Lived += dt;
        Food = MathF.Max(0, Food - dt * effort * Mod.Hunger * 100 / (FoodMinutes * 60));
        Water = MathF.Max(0, Water - dt * effort * Mod.Thirst * 100 / (WaterMinutes * 60));
        if (Food <= 0) { Health -= dt * Rules.StarvingHurts / 60; _cause = "hunger"; }
        if (Water <= 0) { Health -= dt * Rules.ThirstHurts / 60; _cause = "thirst"; }
        // a fed and watered body mends by itself, the slower the more wounds it has to see to; not while it bleeds or burns
        if (Food > 50 && Water > 50 && Health < Rules.MendsUpTo && !Bleeding && Fever < 0.4f) Health = MathF.Min(Rules.MendsUpTo, Health + dt * Rules.Mends / 60 / (1 + Wounds.Count));
        if (Healing > 0 && Health > 0) { float h = MathF.Min(Healing, dt * 4); Healing -= h; Health = MathF.Min(100, Health + h); }
        TickWounds(dt);
        if (Health <= 0) { Health = 0; Healing = 0; }
    }

    public const string ByInfected = "infected";
    /// <summary>How it ended, in words, from the cause.</summary>
    public static string Fate(string cause) => cause == ByInfected ? "caught by the infected" : "died of " + cause;

    // ---- what goes in ----------------------------------------------------------------------------------------------------

    /// <summary>What you'd do with a thing: eat, drink or use it; null when it isn't for that.</summary>
    public static string? Verb(ItemDef? d) => d switch
    {
        { Category: "drink" } => "drink", { Category: "food" } => "eat",
        not null when IsMedicine(d) => "use", not null when Skills.Books.ContainsKey(d.Id) => "read", _ => null,
    };

    /// <summary>Why not now, or null.</summary>
    public string? Refuse(ItemDef d, Wound? on = null)
    {
        if (IsMedicine(d)) return RefuseMedicine(d.Id, on);
        if (Skills.Books.ContainsKey(d.Id)) return Can.RefuseBook(d.Id);
        if (d.Id == "rice") return "Dry rice? That needs cooking first.";
        bool hungry = d.Food > 0 && Food < 95, thirsty = d.Drink > 0 && Water < 95;
        if (hungry || thirsty || d.Drink < 0) return null;
        return d.Category == "drink" ? "You're not thirsty." : "You're full.";
    }

    /// <summary>What a thing would give: food, water, health.</summary>
    public (float Food, float Water, float Health) Gives(ItemDef d, int stage)
    {
        float k = Freshness.FoodFactor(stage);
        if (IsMedicine(d)) return (0, 0, d.Id == "medkit" ? 20 * Rules.BandageHeals : 0);
        return (d.Food * k, d.Drink * k, stage == Freshness.Rotten ? -Rules.RottenHurts * Mod.Stomach : d.Matches("tag:dirty_water") ? -Rules.DirtyHurts * Mod.Stomach : 0);
    }

    /// <summary>It's down. Returns what to say.</summary>
    public string Take(ItemDef d, int stage, Wound? on = null)
    {
        if (IsMedicine(d)) return Treat(d, on);
        var (food, water, health) = Gives(d, stage);
        Food = Math.Clamp(Food + food, 0, 100); Water = Math.Clamp(Water + water, 0, 100);
        string name = (stage == Freshness.Stale ? "stale " : stage == Freshness.Rotten ? "rotten " : "") + d.Name;
        string a = "aeiou".Contains(char.ToLowerInvariant(name[0])) ? "an" : "a";
        if (health < 0) Health = MathF.Max(1, Health + health);       // it makes you ill; it doesn't finish you off
        string and = stage == Freshness.Rotten ? " Your stomach turns." : health < 0 ? " It tastes of mud. Your stomach turns." : d.Drink < 0 ? " It warms you, and makes you thirstier." : "";
        return $"You {Verb(d)} {a} {name}.{and}";
    }

    /// <summary>A long drink with your hands: half a bottle. Unboiled (not <paramref name="clean"/>) it makes you ill.</summary>
    public string Gulp(bool clean)
    {
        Water = MathF.Min(100, Water + 22);
        if (clean) return "You drink.";
        Health = MathF.Max(1, Health - Rules.DirtyHurts * Mod.Stomach);
        return "It tastes of mud. Your stomach turns.";
    }

    // ---- how it feels ------------------------------------------------------------------------------------------------------

    /// <summary>How bad it is (0: fine, nothing to show, to 4) and the word for it.</summary>
    public static (int Level, string Word) Hungry(float food) => food switch { <= 0 => (4, "Starving"), < 12 => (3, "Very hungry"), < 28 => (2, "Hungry"), < 48 => (1, "Peckish"), _ => (0, "") };
    public static (int Level, string Word) Thirsty(float water) => water switch { <= 0 => (4, "Dying of thirst"), < 12 => (3, "Parched"), < 28 => (2, "Thirsty"), < 48 => (1, "A bit thirsty"), _ => (0, "") };
    public static (int Level, string Word) Hurt(float health) => health switch { < 15 => (4, "Barely standing"), < 35 => (3, "In a bad way"), < 60 => (2, "Weak"), < 85 => (1, "Unwell"), _ => (0, "") };
}
