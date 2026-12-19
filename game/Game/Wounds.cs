using System;
using System.Collections.Generic;
using System.Linq;
using BalticDrive.Items;

namespace Mist;

public enum Part { Head, Neck, Chest, Belly, Back, LeftArm, RightArm, LeftHand, RightHand, LeftLeg, RightLeg }
public enum Harm { Scratch, Cut, Bite }

/// <summary>One wound. Times are minutes of play.</summary>
public sealed class Wound
{
    public Part At;
    public Harm Kind;
    /// <summary>How much of it is left: 1 fresh, 0 healed.</summary>
    public float Open = 1;
    /// <summary>How long it would still bleed if nobody did anything.</summary>
    public float Blood;
    /// <summary>0 clean to 1 filthy; from a half it festers.</summary>
    public float Dirt;
    /// <summary>What's on it (an item), or "".</summary>
    public string Bandage = "";
    /// <summary>0 fresh to 1 filthy.</summary>
    public float Worn;
    /// <summary>How well it was dressed: 1, or more by somebody who knows how.</summary>
    public float Care = 1;

    public bool Bleeds => Blood > 0 && Bandage == "";
    public bool Festers => Dirt >= 0.5f;
    public bool BandageDirty => Bandage != "" && Worn >= 0.5f;

    public static string Name(Part p) => p switch
    {
        Part.LeftArm => "left arm", Part.RightArm => "right arm", Part.LeftHand => "left hand", Part.RightHand => "right hand",
        Part.LeftLeg => "left leg", Part.RightLeg => "right leg", _ => p.ToString().ToLowerInvariant(),
    };
    public string Name() => Kind switch { Harm.Scratch => "a scratch", Harm.Cut => "a deep cut", _ => "a bite" };
    /// <summary>How it looks, in a few words.</summary>
    public string Looks() => (Bandage != "" ? BandageDirty ? "the bandage is dirty" : "bandaged" : Bleeds ? "bleeding" : Open < 0.4f ? "healing" : "open") + (Festers ? ", festering" : "");
}

/// <summary>The wounds on a <see cref="Body"/>, what they do to it, and the illness the infected carry. Nobody is told whether they have
/// it: a festering wound brings a fever just the same.</summary>
public sealed partial class Body
{
    public readonly List<Wound> Wounds = new();
    /// <summary>When the illness got in and when it ends you (seconds of this life); below 0: not at all.</summary>
    public double CaughtAt = -1, EndsAt = -1;
    /// <summary>Seconds the painkillers still work.</summary>
    public float Painless;
    public bool Infected => CaughtAt >= 0;
    /// <summary>Will this body get up again?</summary>
    public bool WillRise => Rules.Rise.On && (Infected || Rules.Everybody.On);

    // how long a wound bleeds and takes to heal (minutes), and the health it bleeds away a minute
    private static (float Bleeds, float Heals, float Loss) Of(Harm k) => k switch { Harm.Scratch => (3, 12, 1), Harm.Cut => (15, 35, 5), _ => (25, 70, 8) };

    // ---- getting them --------------------------------------------------------------------------------------------------------

    /// <summary>One of the infected got you. Returns what to say about it.</summary>
    public string Struck(Random luck, bool behind, float blow)
    {
        Health = MathF.Max(0, Health - blow);
        _cause = ByInfected;
        if (luck.NextDouble() >= Rules.Skin * Mod.Skin) return "";
        double k = luck.NextDouble(), bite = behind ? Rules.BitesBehind : Rules.Bites;
        var kind = k < bite ? Harm.Bite : k < bite + Rules.Cuts ? Harm.Cut : Harm.Scratch;
        var at = Pick(luck, behind);
        Wounded(at, kind);
        if (luck.NextDouble() < (kind == Harm.Bite ? Rules.BiteInfects : kind == Harm.Cut ? Rules.CutInfects : Rules.ScratchInfects)) Catch(luck);
        return $"{char.ToUpperInvariant(new Wound { Kind = kind }.Name()[0])}{new Wound { Kind = kind }.Name()[1..]} on your {Wound.Name(at)}.";
    }

    /// <summary>A new wound; a worse one on the same place opens the old one again.</summary>
    public Wound Wounded(Part at, Harm kind)
    {
        var w = new Wound { At = at, Kind = kind, Blood = Of(kind).Bleeds * Rules.Severity, Dirt = kind == Harm.Bite ? 0.2f : 0.08f };
        Wounds.Add(w);
        return w;
    }

    public void Catch(Random luck)
    {
        if (Infected) return;
        CaughtAt = Lived;
        EndsAt = Lived + (Rules.DaysLeast + (MathF.Max(Rules.DaysLeast, Rules.DaysMost) - Rules.DaysLeast) * luck.NextDouble()) * 3600;       // (a day is an hour of play)
    }

    private static Part Pick(Random luck, bool behind)
    {
        var odds = behind ? new[] { (Part.Back, 40), (Part.Neck, 20), (Part.Head, 10), (Part.LeftArm, 15), (Part.RightArm, 15) }
            : new[] { (Part.LeftArm, 18), (Part.RightArm, 18), (Part.LeftHand, 13), (Part.RightHand, 13), (Part.Chest, 13), (Part.Belly, 8), (Part.Neck, 5), (Part.Head, 5), (Part.LeftLeg, 4), (Part.RightLeg, 3) };
        int roll = luck.Next(100);
        foreach (var (p, o) in odds) if ((roll -= o) < 0) return p;
        return odds[0].Item1;
    }

    // ---- what they do ---------------------------------------------------------------------------------------------------------

    private void TickWounds(float dt)
    {
        float min = dt / 60;
        Painless = MathF.Max(0, Painless - dt);
        foreach (var w in Wounds)
        {
            var (_, heals, loss) = Of(w.Kind);
            if (w.Bleeds)
            {
                w.Blood -= min;
                Health -= loss * Rules.Bleeding * min;
                if (Health <= 0) _cause = "blood loss";
            }
            // an open wound gets dirty in a third of an hour, a bandaged one only when the bandage has
            if (w.Bandage == "") w.Dirt += min / 40 * Rules.Dirt * w.Open;
            else { w.Worn = MathF.Min(1, w.Worn + min / 60); if (w.BandageDirty) w.Dirt += min / 25 * Rules.Dirt; else w.Dirt -= min / 60; }
            w.Dirt = Math.Clamp(w.Dirt, 0, 1);
            if (w.Festers) { Health -= 1.2f * (w.Dirt - 0.3f) * Rules.Dirt * min; if (Health <= 0) _cause = "a dirty wound"; }
            if (!w.Festers) w.Open -= min / (heals * Rules.Severity) * Rules.Heals * Mod.Heals * (w.Bandage == "" ? 0.5f : w.Care) * (Food > 30 && Water > 30 ? 1 : 0.5f);
        }
        Wounds.RemoveAll(w => w.Open <= 0);
        if (!Infected) return;
        // the illness takes your strength from its middle on, and all of it at the end
        Health = MathF.Min(Health, 100 * (1 - Math.Clamp((Illness - 0.55f) / 0.45f, 0, 1) * 0.85f));
        if (Lived >= EndsAt) { Health = 0; _cause = "the infection"; }
    }

    /// <summary>How far the illness is: 0 to 1.</summary>
    public float Illness => !Infected ? 0 : (float)Math.Clamp((Lived - CaughtAt) / Math.Max(1, EndsAt - CaughtAt), 0, 1);
    /// <summary>How feverish you feel, from whatever it is: 0 to 1.</summary>
    public float Fever => MathF.Max(Illness, Wounds.Count == 0 ? 0 : Wounds.Max(w => w.Festers ? 0.3f + (w.Dirt - 0.5f) * 0.9f : 0));
    public bool Bleeding => Wounds.Any(w => w.Bleeds);

    /// <summary>0 none, 1 hardly bearable.</summary>
    public float Pain => Math.Clamp(Wounds.Sum(w => (w.Kind switch { Harm.Scratch => 0.08f, Harm.Cut => 0.28f, _ => 0.4f } + (w.Festers ? 0.25f : 0)) * (0.3f + 0.7f * w.Open) * (w.Bandage != "" && !w.BandageDirty ? 0.55f : 1)) * Rules.Severity, 0, 1) * (Painless > 0 ? 0.2f : 1);
    private float On(params Part[] at) => Math.Clamp(Wounds.Where(w => at.Contains(w.At)).Sum(w => w.Kind switch { Harm.Scratch => 0.05f, Harm.Cut => 0.25f, _ => 0.35f } * (0.3f + 0.7f * w.Open)) * Rules.Severity * (Painless > 0 ? 0.5f : 1), 0, 0.6f);
    /// <summary>What your wounds leave of your legs, and of your arms and hands (1: all).</summary>
    public float Legs => 1 - On(Part.LeftLeg, Part.RightLeg);
    public float Arms => 1 - On(Part.LeftArm, Part.RightArm, Part.LeftHand, Part.RightHand);

    // ---- looking after them ---------------------------------------------------------------------------------------------------

    /// <summary>What can go on a wound, and how clean it is (0 clean).</summary>
    private static readonly Dictionary<string, float> Dressings = new() { ["medkit"] = 0, ["bandage"] = 0, ["plasters"] = 0, ["makeshift_bandage"] = 0.1f, ["rag"] = 0.3f };
    public static bool IsMedicine(ItemDef d) => Dressings.ContainsKey(d.Id) || d.Id is "disinfectant" or "painkillers";

    /// <summary>The wound a thing would go on: the one that needs it most. Null: none.</summary>
    public Wound? Needs(string id) => Wounds.Where(w => Fits(id, w)).OrderByDescending(w => (w.Bleeds ? 10 : 0) + (w.Festers ? 5 : 0) + (int)w.Kind + w.Open).FirstOrDefault();

    public static bool Fits(string id, Wound w) => id switch
    {
        "disinfectant" => w.Dirt > 0.05f,
        "plasters" => w.Kind == Harm.Scratch && (w.Bandage == "" || w.BandageDirty),
        _ => Dressings.ContainsKey(id) && (w.Bandage == "" || w.BandageDirty),
    };

    private string? RefuseMedicine(string id, Wound? on) => id == "painkillers"
        ? Painless > 60 ? "They're still working." : Pain < 0.03f && Fever < 0.25f ? "Nothing hurts." : null
        : on != null ? Fits(id, on) ? null : "That's no use there." : Needs(id) != null ? null
        : Wounds.Count == 0 ? "You're not wounded." : id == "plasters" ? "Plasters are only good for scratches." : "Your wounds are looked after.";

    /// <summary>Puts it on, or takes it. Returns what to say.</summary>
    private string Treat(ItemDef d, Wound? on)
    {
        if (d.Id == "painkillers") { Painless = 600; return "You swallow a painkiller. It'll be better in a moment."; }
        var w = on ?? Needs(d.Id)!;
        string where = Wound.Name(w.At);
        Can.Learn(Skill.FirstAid, d.Id == "disinfectant" ? 8 : w.Care > 1 || w.Bandage != "" ? 5 : 12);
        if (d.Id is "disinfectant" or "medkit") w.Dirt = 0;
        if (d.Id == "disinfectant") return $"You clean the wound on your {where}. It burns.";
        w.Bandage = d.Id; w.Worn = Dressings[d.Id]; w.Care = Can.Care; w.Dirt = MathF.Min(1, w.Dirt + Dressings[d.Id] * 0.3f);
        if (d.Id == "medkit") Healing += 20 * Rules.BandageHeals;
        return d.Id switch
        {
            "medkit" => $"You clean and dress the wound on your {where}.", "plasters" => $"You put a plaster on your {where}.",
            "rag" => $"You tie a rag round your {where}. It isn't clean.", _ => $"You bandage your {where}.",
        };
    }

    // ---- how it feels -----------------------------------------------------------------------------------------------------------

    /// <summary>The same words whatever the fever is from.</summary>
    public static (int Level, string Word) Feverish(float fever) => fever switch { > 0.85f => (4, "Burning up"), > 0.6f => (3, "High fever"), > 0.4f => (2, "Feverish"), > 0.25f => (1, "Queasy"), _ => (0, "") };
    public static (int Level, string Word) Hurting(float pain) => pain switch { > 0.75f => (4, "Agony"), > 0.5f => (3, "Great pain"), > 0.25f => (2, "Pain"), > 0.1f => (1, "It hurts"), _ => (0, "") };
}
