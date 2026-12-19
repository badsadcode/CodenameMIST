using System;
using System.Collections.Generic;
using System.Linq;

namespace Mist;

public enum Skill { Fitness, Strength, Running, Sneaking, Axes, Blunt, Blades, Brawling, FirstAid, Searching }

/// <summary>
/// What a <see cref="Body"/> can do: ten skills from 0 to 10, learnt by doing. A book doesn't teach by itself; who has read it learns
/// faster, as far as it goes. A skill is added here together with what it changes. Everybody starts with fitness and strength at 5,
/// where they change nothing.
/// </summary>
public sealed class Skills
{
    public const int Most = 10;
    public static readonly Skill[] All = Enum.GetValues<Skill>();

    private readonly float[] _got = new float[All.Length];
    /// <summary>The books read (items).</summary>
    public readonly HashSet<string> Read = new();
    /// <summary>Tests of other things don't learn.</summary>
    public bool Learns;
    /// <summary>How fast this one learns (1: like most), and whether books are any use.</summary>
    public float Talent = 1;
    public bool CantRead;
    /// <summary>Levels just reached, for the screen to tell.</summary>
    public readonly Queue<(Skill Of, int Level)> Rose = new();

    public Skills()
    {
        _got[(int)Skill.Fitness] = Total((int)MathF.Round(Rules.StartFitness));
        _got[(int)Skill.Strength] = Total((int)MathF.Round(Rules.StartStrength));
    }

    /// <summary>What has to be learnt in all for a level: 40 for the first, half as much again and a bit for each one after.</summary>
    public static float Total(int level) { float sum = 0, next = 40; for (int i = 0; i < level; i++) { sum += next; next *= 1.55f; } return sum; }

    public int Level(Skill s) { int l = 0; while (l < Most && _got[(int)s] >= Total(l + 1) - 0.01f) l++; return l; }
    /// <summary>How far towards the next level: 0 to 1.</summary>
    public float Part(Skill s) { int l = Level(s); return l >= Most ? 1 : Math.Clamp((_got[(int)s] - Total(l)) / (Total(l + 1) - Total(l)), 0, 1); }
    public float Got(Skill s) => _got[(int)s];
    public void Set(Skill s, float got) => _got[(int)s] = MathF.Max(0, got);

    public void Learn(Skill s, float amount)
    {
        if (!Learns || amount <= 0) return;
        int before = Level(s);
        _got[(int)s] = MathF.Min(Total(Most), _got[(int)s] + amount * Talent * Rules.Learning * Speed(s) * (Book(s) != null ? Rules.BooksHelp : 1));
        for (int l = before + 1; l <= Level(s); l++) Rose.Enqueue((s, l));
    }

    private static Rule Speed(Skill s) => s switch
    {
        Skill.Fitness => Rules.LearnFitness, Skill.Strength => Rules.LearnStrength, Skill.Running => Rules.LearnRunning, Skill.Sneaking => Rules.LearnSneaking, Skill.Axes => Rules.LearnAxes,
        Skill.Blunt => Rules.LearnBlunt, Skill.Blades => Rules.LearnBlades, Skill.Brawling => Rules.LearnBrawling, Skill.FirstAid => Rules.LearnFirstAid, _ => Rules.LearnSearching,
    };

    /// <summary>What somebody new knows of what another knew.</summary>
    public void Inherit(Skills from, float share)
    {
        foreach (var s in All) _got[(int)s] = MathF.Max(_got[(int)s], _got[(int)s] + (from._got[(int)s] - _got[(int)s]) * share);
    }

    // ---- books ---------------------------------------------------------------------------------------------------------------------

    /// <summary>Which books help with what: the first volume up to level 4, the second from 3 to 8.</summary>
    public static readonly Dictionary<string, (Skill Of, int From, int To)> Books = new()
    {
        ["book_fitness_1"] = (Skill.Fitness, 0, 7), ["book_fitness_2"] = (Skill.Fitness, 6, 10), ["book_strength_1"] = (Skill.Strength, 0, 7), ["book_strength_2"] = (Skill.Strength, 6, 10),
        ["book_running_1"] = (Skill.Running, 0, 4), ["book_running_2"] = (Skill.Running, 3, 8), ["book_sneaking_1"] = (Skill.Sneaking, 0, 4), ["book_sneaking_2"] = (Skill.Sneaking, 3, 8),
        ["book_axes_1"] = (Skill.Axes, 0, 4), ["book_axes_2"] = (Skill.Axes, 3, 8), ["book_blunt_1"] = (Skill.Blunt, 0, 4), ["book_blunt_2"] = (Skill.Blunt, 3, 8),
        ["book_blades_1"] = (Skill.Blades, 0, 4), ["book_blades_2"] = (Skill.Blades, 3, 8), ["book_brawling_1"] = (Skill.Brawling, 0, 4), ["book_brawling_2"] = (Skill.Brawling, 3, 8),
        ["book_pierwsza_pomoc"] = (Skill.FirstAid, 0, 4), ["book_first_aid_2"] = (Skill.FirstAid, 3, 8), ["book_poradnik_przetrwania"] = (Skill.Searching, 0, 4), ["book_searching_2"] = (Skill.Searching, 3, 8),
    };

    /// <summary>The book you've read that helps with a skill at its level now.</summary>
    public string? Book(Skill s) { int l = Level(s); return Read.FirstOrDefault(id => Books.TryGetValue(id, out var b) && b.Of == s && l >= b.From && l < b.To); }

    /// <summary>Why not read it now, or null.</summary>
    public string? RefuseBook(string id)
    {
        if (CantRead) return "You can't read.";
        if (Read.Contains(id)) return "You've read it.";
        var b = Books[id]; int l = Level(b.Of);
        return l < b.From ? $"Too hard for you yet: it needs {Name(b.Of).ToLowerInvariant()} {b.From}." : l >= b.To ? "There's nothing new in it for you." : null;
    }

    // ---- words --------------------------------------------------------------------------------------------------------------------------

    public static string Name(Skill s) => s switch { Skill.FirstAid => "First aid", Skill.Blunt => "Blunt weapons", _ => s.ToString() };

    /// <summary>What your level does for you now.</summary>
    public string Does(Skill s)
    {
        int l = Level(s);
        if (s is Skill.Fitness or Skill.Strength ? l == 5 : l == 0) return l == 0 ? "no practice yet" : "like most people";
        static string Signed(float v) => v >= 0 ? $"+{v:0}%" : $"{v:0}%";
        return s switch
        {
            Skill.Fitness => $"breath {Signed((l - 5) * 5)}",
            Skill.Strength => $"{(l >= 5 ? "+" : "")}{(l - 5) * KilosEach:0.#} kg, blows {Signed((l - 5) * 3)}",
            Skill.Running => $"speed {Signed(l * 2)}, breath {Signed(l * 3)}",
            Skill.Sneaking => $"seen and heard {Signed(-l * 5)}",
            Skill.FirstAid => $"quicker {Signed(l * 8)}, healing {Signed(l * 5)}",
            Skill.Searching => $"quicker {Signed(l * 10)}",
            _ => $"damage {Signed(l * 5)}, speed {Signed(l * 2)}, breath {Signed(l * 4)}",
        };
    }

    // ---- what they change ------------------------------------------------------------------------------------------------------------------

    public const float KilosEach = 0.8f;
    public float ExtraKilos => (Level(Skill.Strength) - 5) * KilosEach;
    /// <summary>What running and blows cost in breath, and how fast it comes back.</summary>
    public float Cost => 1 - (Level(Skill.Fitness) - 5) * 0.05f;
    public float Recovery => 1 + (Level(Skill.Fitness) - 5) * 0.05f;
    public float Legs => 1 + Level(Skill.Running) * 0.02f;
    public float RunCost => 1 - Level(Skill.Running) * 0.03f;
    /// <summary>How far off you're seen and heard when sneaking; on foot it helps half as much.</summary>
    public float Stealth => 1 - Level(Skill.Sneaking) * 0.05f;
    public float Aid => 1 + Level(Skill.FirstAid) * 0.08f;
    public float Care => 1 + Level(Skill.FirstAid) * 0.05f;
    public float Eye => 1 + Level(Skill.Searching) * 0.1f;
    public float Damage(Skill with) => (1 + Level(with) * 0.05f) * (1 + (Level(Skill.Strength) - 5) * 0.03f);
    public float Pace(Skill with) => 1 + Level(with) * 0.02f;
    public float Tires(Skill with) => (1 - Level(with) * 0.04f) * Cost;
}
