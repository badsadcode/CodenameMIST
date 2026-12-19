using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using BalticDrive.OnFoot;
using Godot;

namespace Mist;

/// <summary>How somebody differs from most people (1, or 0 for what's added: no difference). Filled in by the traits, read by
/// <see cref="Body"/>.</summary>
public sealed class Mods
{
    public float Hunger = 1, Thirst = 1, Stomach = 1, Heals = 1, Skin = 1, Fright = 1, Noise = 1, Sleep = 1, Breath = 1, Learns = 1, Reads = 1;
    public float Degrees, Kilos, BloodFear;
    public bool CantRead;
}

/// <summary>Something about a person. Points above 0 are given for a bad one, below 0 a good one costs them.</summary>
/// <param name="Group">Of one group a person has only one: nobody is both strong and weak.</param>
public sealed record Trait(string Id, string Name, int Points, string Does, string Group, Action<Mods>? Change = null, Skill? Of = null, int Levels = 0)
{
    public bool Good => Points < 0;
}

/// <summary>What somebody did before: what they can do from the start, and the points they have left for traits.</summary>
public sealed record Job(string Id, string Name, int Points, (Skill Of, int Levels)[] Knows, string Does = "", Action<Mods>? Change = null);

/// <summary>Who somebody is: chosen before each life (PersonScreen.cs), saved with it, and left with the body. The seed gives the name
/// and the looks. What's worked out from these three isn't saved. A trait is added here only with something it changes.</summary>
public sealed record Person(int Seed, string Job, List<string> Traits)
{
    // ---- what they did ------------------------------------------------------------------------------------------------------------

    public static readonly Job[] Jobs =
    {
        new("none", "Between jobs", 8, []),
        new("firefighter", "Firefighter", 0, [(Skill.Axes, 2), (Skill.Fitness, 1), (Skill.Strength, 1)]),
        new("nurse", "Nurse", 2, [(Skill.FirstAid, 4)]),
        new("forester", "Forester", 1, [(Skill.Axes, 2), (Skill.Sneaking, 1), (Skill.Fitness, 1)]),
        new("builder", "Builder", 1, [(Skill.Blunt, 3), (Skill.Strength, 1)]),
        new("cook", "Cook", 4, [(Skill.Blades, 2)]),
        new("miner", "Miner", 0, [(Skill.Strength, 2), (Skill.Blunt, 1)]),
        new("teacher", "PE teacher", 1, [(Skill.Fitness, 2), (Skill.Running, 2)]),
        new("postman", "Postman", 4, [(Skill.Running, 3)]),
        new("guard", "Night guard", 2, [(Skill.Brawling, 2)], "needs a quarter less sleep", m => m.Sleep *= 0.75f),
        new("burglar", "Burglar", 0, [(Skill.Searching, 3), (Skill.Sneaking, 2)]),
        new("bouncer", "Bouncer", 0, [(Skill.Brawling, 3), (Skill.Strength, 1)]),
        new("librarian", "Librarian", 4, [(Skill.Searching, 1)], "reads twice as fast", m => m.Reads *= 2),
    };
    /// <summary>The job in the middle of a sentence.</summary>
    [JsonIgnore] public string Work => Did.Name.StartsWith("PE ") ? Did.Name : Did.Name.ToLowerInvariant();
    [JsonIgnore] public Job Did => Jobs.FirstOrDefault(j => j.Id == Job) ?? Jobs[0];

    // ---- what they are like ------------------------------------------------------------------------------------------------------------

    public static readonly Trait[] AllTraits =
    {
        new("strong", "Strong", -10, "strength +4", "strength", Of: Skill.Strength, Levels: 4),
        new("stout", "Sturdy", -6, "strength +2", "strength", Of: Skill.Strength, Levels: 2),
        new("athletic", "Athletic", -10, "fitness +4", "fitness", Of: Skill.Fitness, Levels: 4),
        new("fit", "Fit", -6, "fitness +2", "fitness", Of: Skill.Fitness, Levels: 2),
        new("thick_skin", "Thick skin", -8, "a quarter fewer wounds", "skin", m => m.Skin *= 0.75f),
        new("quick_learner", "Quick learner", -6, "learns 30% faster", "learning", m => m.Learns *= 1.3f),
        new("quick_healer", "Quick healer", -6, "wounds heal 40% faster", "healing", m => m.Heals *= 1.4f),
        new("packer", "Born packer", -5, "3 kilos more", "packing", m => m.Kilos += 3),
        new("brave", "Brave", -4, "less than half the fear", "fear", m => m.Fright *= 0.4f),
        new("light_eater", "Light eater", -4, "a quarter less hunger", "food", m => m.Hunger *= 0.75f),
        new("camel", "Seldom thirsty", -4, "a third less thirst", "water", m => m.Thirst *= 0.67f),
        new("light_feet", "Light feet", -4, "a third quieter", "noise", m => m.Noise *= 0.67f),
        new("iron_stomach", "Iron stomach", -3, "bad food and water do half the harm", "stomach", m => m.Stomach *= 0.5f),
        new("night_owl", "Night owl", -2, "needs a quarter less sleep", "sleep", m => m.Sleep *= 0.75f),
        new("warm", "Never cold", -2, "5 degrees warmer", "warmth", m => m.Degrees += 5),
        new("reader", "Bookworm", -2, "reads twice as fast", "reading", m => m.Reads *= 2),

        new("weak", "Weak", 10, "strength -4", "strength", Of: Skill.Strength, Levels: -4),
        new("feeble", "Feeble", 6, "strength -2", "strength", Of: Skill.Strength, Levels: -2),
        new("unfit", "Unfit", 10, "fitness -4", "fitness", Of: Skill.Fitness, Levels: -4),
        new("out_of_shape", "Out of shape", 6, "fitness -2", "fitness", Of: Skill.Fitness, Levels: -2),
        new("thin_skin", "Thin skin", 8, "a third more wounds", "skin", m => m.Skin *= 1.33f),
        new("slow_learner", "Slow learner", 6, "learns 30% slower", "learning", m => m.Learns *= 0.7f),
        new("cant_read", "Can't read", 6, "no books", "reading", m => m.CantRead = true),
        new("asthma", "Asthma", 5, "a third more breath lost", "lungs", m => m.Breath *= 1.35f),
        new("slow_healer", "Slow healer", 4, "wounds heal a third slower", "healing", m => m.Heals *= 0.67f),
        new("big_eater", "Big eater", 4, "40% more hunger", "food", m => m.Hunger *= 1.4f),
        new("thirsty", "Always thirsty", 4, "40% more thirst", "water", m => m.Thirst *= 1.4f),
        new("messy", "Messy packer", 3, "2 kilos less", "packing", m => m.Kilos -= 2),
        new("coward", "Easily scared", 3, "nearly twice the fear", "fear", m => m.Fright *= 1.8f),
        new("clumsy", "Heavy feet", 3, "a third louder", "noise", m => m.Noise *= 1.33f),
        new("weak_stomach", "Weak stomach", 3, "bad food and water do twice the harm", "stomach", m => m.Stomach *= 2),
        new("blood", "Can't see blood", 3, "bleeding frightens", "blood", m => m.BloodFear = 0.45f),
        new("sleepyhead", "Sleepyhead", 3, "needs a third more sleep", "sleep", m => m.Sleep *= 1.35f),
        new("shivers", "Always cold", 2, "5 degrees colder", "warmth", m => m.Degrees -= 5),
    };
    [JsonIgnore] public IEnumerable<Trait> Are => AllTraits.Where(t => Traits.Contains(t.Id));

    /// <summary>What's left to spend; below 0 it can't be.</summary>
    [JsonIgnore] public int Left => Did.Points + (int)MathF.Round(Rules.FreePoints) + Are.Sum(t => t.Points);
    [JsonIgnore] public bool Fits => Left >= 0 && Are.GroupBy(t => t.Group).All(g => g.Count() == 1);

    /// <summary>With a trait more or less; one of the same group makes way for it.</summary>
    public Person Switch(string id)
    {
        if (Traits.Contains(id)) return this with { Traits = Traits.Where(t => t != id).ToList() };
        string group = AllTraits.First(t => t.Id == id).Group;
        return this with { Traits = Traits.Where(t => AllTraits.FirstOrDefault(x => x.Id == t)?.Group != group).Append(id).ToList() };
    }

    public Mods Mods()
    {
        var m = new Mods();
        Did.Change?.Invoke(m);
        foreach (var t in Are) t.Change?.Invoke(m);
        return m;
    }

    /// <summary>The level somebody like this starts a skill at.</summary>
    public int Starts(Skill s, int usual) => Math.Clamp(usual + Did.Knows.Where(k => k.Of == s).Sum(k => k.Levels) + Are.Where(t => t.Of == s).Sum(t => t.Levels), 0, Skills.Most);

    /// <summary>Anybody: a job, a few traits that add up, a name and a face.</summary>
    public static Person Anybody(Random dice)
    {
        for (int go = 0; go < 500; go++)
        {
            var p = new Person(dice.Next(1, int.MaxValue), Jobs[dice.Next(Jobs.Length)].Id, new());
            for (int i = dice.Next(2, 6); i > 0; i--) { string id = AllTraits[dice.Next(AllTraits.Length)].Id; if (!p.Traits.Contains(id)) p = p.Switch(id); }
            if (p.Fits && p.Left <= 4) return p;
        }
        return new Person(dice.Next(1, int.MaxValue), "none", new());
    }

    // ---- name and looks -------------------------------------------------------------------------------------------------------------------

    private static readonly string[] Women = { "Anna", "Maria", "Katarzyna", "Małgorzata", "Agnieszka", "Barbara", "Ewa", "Krystyna", "Elżbieta", "Zofia", "Joanna", "Teresa", "Danuta", "Halina", "Monika", "Hanna", "Renata", "Beata", "Iwona", "Jadwiga" };
    private static readonly string[] Men = { "Jan", "Andrzej", "Piotr", "Krzysztof", "Stanisław", "Tomasz", "Paweł", "Józef", "Marcin", "Marek", "Michał", "Grzegorz", "Jerzy", "Tadeusz", "Adam", "Łukasz", "Zbigniew", "Ryszard", "Dariusz", "Henryk" };
    /// <summary>Surnames that are the same for everybody.</summary>
    private static readonly string[] Surnames = { "Nowak", "Wójcik", "Kowalczyk", "Woźniak", "Mazur", "Krawczyk", "Kaczmarek", "Zając", "Król", "Wieczorek", "Wróbel", "Stępień", "Pawlak", "Walczak", "Dudek", "Baran", "Szewczyk", "Kubiak", "Sikora", "Gołąb", "Kozioł", "Wilk", "Bąk", "Czapla" };

    private Random Dice() => new(Seed);
    [JsonIgnore] public string FirstName { get { var d = Dice(); return d.Next(2) == 0 ? Women[d.Next(Women.Length)] : Men[d.Next(Men.Length)]; } }
    [JsonIgnore] public string FullName { get { var d = Dice(); d.Next(2); d.Next(20); return $"{FirstName} {Surnames[d.Next(Surnames.Length)]}"; } }

    /// <summary>The face, hair and clothes that go with a seed; 0: the plain figure the tests use. With the backpack on.</summary>
    public static PlayerLook Look(int seed)
    {
        var look = PlayerLook.Default();
        if (seed != 0)
        {
            bool woman = new Random(seed).Next(2) == 0;
            var r = new Random(seed ^ 0x5bd1e995);
            string Of(params string[] of) => of[r.Next(of.Length)];
            // (picked, not mixed: a random hue gave purple trousers)
            string Dyed() => Of("#4a5a3a", "#6b5a3c", "#7a3a2c", "#2f4a5c", "#5c4a5a", "#8a6a34", "#3c5a52", "#6a6a64", "#8c7c62", "#44506a", "#5a2e34", "#a08a5a");
            string Plain() => Of("#2f3a4c", "#3a3630", "#4a4438", "#34404e", "#52483a", "#2c2c30", "#5c5646");
            look = new PlayerLook { Body = woman ? "woman" : "man", Face = r.Next(PlayerLook.Wardrobe.Faces), Skin = Of("#f0c8a8", "#e8b896", "#e0ac88", "#d8a078", "#c08a64"), Hair = Of("#3a2a1c", "#241a14", "#6a4a2a", "#a07840", "#c8a468", "#7a3a20", "#8a8680") };
            void Wear(string slot, string id) => look.Wear[slot] = new PlayerLook.Garment { Id = id, Color = Dyed(), Color2 = Dyed() };
            Wear("hair", woman ? Of("long", "bun", "ponytail", "messy", "short") : Of("short", "short", "messy", "long"));
            Wear("top", Of("longsleeve", "jacket", "fieldjacket", "coat", "sweater", "shirt", "hoodie"));
            foreach (var (slot, id) in new[] { ("bottom", Of("pants", "jeans", "cargo")), ("feet", Of("boots", "sneakers", "hikers")) }) look.Wear[slot] = new PlayerLook.Garment { Id = id, Color = Plain(), Color2 = Plain() };
            if (!woman && r.Next(3) == 0) Wear("beard", Of("stubble", "full", "goatee", "mustache"));
            if (r.Next(3) == 0) Wear("head", Of("beanie", "cap", "flatcap", "ushanka"));
            if (r.Next(4) == 0) Wear("neck", "scarf");
        }
        look.Wear["back"] = new PlayerLook.Garment { Id = "backpack", Color = "#5a5a3c", Color2 = "#3c3a2c" };
        return look;
    }
}
