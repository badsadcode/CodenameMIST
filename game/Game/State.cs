using System;

namespace Mist;

/// <summary>What is going on round a body, for how it feels.</summary>
/// <param name="Speed">How fast it moves (m/s).</param>
/// <param name="Threat">How frightening what's about is: 0 nothing, 1 the worst.</param>
/// <param name="Unaware">There are infected near who haven't noticed you.</param>
public readonly record struct Around(float Speed, bool Climbing, bool Indoors, bool InWater, float Kilos, float Threat, bool Sneaking = false, bool Unaware = false);

/// <summary>The state a <see cref="Body"/> is in: breath, sleep, the load on its back, fear, cold and wet. Each has a cause, a cost
/// and a cure. Wounds are in Wounds.cs, hunger and health in Body.cs.</summary>
public sealed partial class Body
{
    /// <summary>0 spent, 100 fresh.</summary>
    public float Breath = 100, Rest = 90;
    /// <summary>0 to 1.</summary>
    public float Fear, Wet;
    /// <summary>How warm it feels (degrees): 15 to 30 is comfortable.</summary>
    public float Warm = 21;
    /// <summary>How many infected this somebody has put down: one gets used to them.</summary>
    public int Kills;
    /// <summary>How much over a comfortable load: 0 to 1. Follows the backpack, isn't saved.</summary>
    public float Burden { get; private set; }

    public float Cold => Math.Clamp((15 - Warm) / 15, 0, 1);
    public float Hot => Math.Clamp((Warm - 30) / 12, 0, 1);
    private float Sleepy => Math.Clamp((30 - Rest) / 30, 0, 1);

    public bool CanJog => Breath > 3;
    private bool Ready => Breath > 12 && Burden < 0.75f && Rest > 8;
    /// <summary>What's left of your pace.</summary>
    private float Going => (1 - 0.2f * Burden) * (Breath < 15 ? 0.9f : 1) * (1 - 0.12f * Sleepy) * (1 - 0.1f * Cold);
    /// <summary>How quick your hands are, and how hard and fast your blows (1: fresh and whole).</summary>
    public float Deft => MathF.Max(0.25f, Arms * (1 - 0.25f * Fear) * (1 - 0.3f * Cold) * (1 - 0.2f * Sleepy));
    public float Might => (0.5f + 0.5f * Arms) * (1 - 0.2f * Fear) * (1 - 0.15f * Sleepy) * (0.55f + 0.45f * MathF.Min(1, Breath / 35));
    public float Quick => MathF.Sqrt(Arms) * (0.65f + 0.35f * MathF.Min(1, Breath / 35));

    /// <summary>A blow takes breath, a heavy weapon more of it.</summary>
    public void Swung(float tires, Skill with) => Breath = MathF.Max(0, Breath - tires * Can.Tires(with) * Mod.Breath * Rules.BlowsTire * (1 + 0.5f * Burden));

    /// <summary>Time passes. Asleep, the same clock runs, only faster (<see cref="Main"/> does that).</summary>
    public void Feel(float dt, Around a, bool asleep = false)
    {
        if (Dead) return;
        float holds = MathF.Max(1, Rules.PackHolds + ExtraKilos), light = MathF.Min(Rules.LightUpTo + ExtraKilos * 0.75f, holds - 0.1f);
        Burden = Math.Clamp((a.Kilos - light) / (holds - light), 0, 1);

        bool sprints = a.Speed > (Rules.Jog + Rules.Sprint) / 2, jogs = !sprints && a.Speed > (Rules.Walk + Rules.Jog) / 2;
        float takes = sprints ? 100 / Rules.SprintSeconds : jogs ? 100 / Rules.JogSeconds : a.Climbing ? 8 : 0;
        if (sprints || jogs) takes *= Can.RunCost;
        takes *= Can.Cost * Mod.Breath;
        if (!asleep)
        {
            Can.Learn(Skill.Running, dt * (sprints ? 0.5f : jogs ? 0.2f : 0));
            Can.Learn(Skill.Fitness, dt * (sprints ? 0.15f : jogs ? 0.07f : 0));
            if (a.Speed > 0.4f) { Can.Learn(Skill.Strength, dt * 0.2f * Burden); if (a.Sneaking) Can.Learn(Skill.Sneaking, dt * (a.Unaware ? 1 : 0.08f)); }
        }
        if (takes > 0) Breath -= dt * takes * (1 + Burden) * (1 + 0.4f * Sleepy) * (1 + 0.5f * Fever);
        else Breath += dt * 100 / Rules.RecoverSeconds * Can.Recovery * (a.Speed < 0.4f ? 1 : 0.45f) * (0.4f + 0.6f * Rest / 100) * (1 - 0.4f * Fear);
        Breath = Math.Clamp(Breath, 0, 100);

        if (!Rules.SleepNeeded.On) Rest = 100;
        else Rest = Math.Clamp(Rest + (asleep ? dt * 100 / (Rules.NightMinutes * 60) : -dt * 100 / (Rules.AwakeMinutes * 60) * Mod.Sleep * (sprints ? 1.5f : 1)), 0, 100);

        // fright comes at once and goes slowly; the more of them you've put down, the less it is
        float fright = asleep ? 0 : MathF.Min(1, MathF.Min(1, a.Threat * Rules.Fright * Mod.Fright) * (1 - 0.6f * MathF.Min(1, Kills / 50f)) + (Bleeding ? Mod.BloodFear * MathF.Min(1, Rules.Fright) : 0));
        Fear = fright > Fear ? MathF.Min(fright, Fear + dt * 0.8f) : MathF.Max(fright, Fear - dt / 25);

        Wet = Math.Clamp(Wet + (a.InWater ? dt / 4 : -dt / (a.Indoors ? 300 : 600)), 0, 1);
        // the air, your clothes, moving, a blanket; wet clothes keep nothing warm
        float feels = Rules.Outdoors + Mod.Degrees + (a.Indoors ? Rules.IndoorsWarmer : 0) + 12 * (1 - Wet) + (asleep ? 2 : sprints ? 14 : jogs ? 9 : a.Speed > 0.4f ? 3 : 0);
        Warm += (feels - Warm) * (1 - MathF.Exp(-dt / 240));
        Food = MathF.Max(0, Food - dt * Cold * 0.6f * 100 / (FoodMinutes * 60));
        Water = MathF.Max(0, Water - dt * Hot * 100 / (WaterMinutes * 60));
        if (Cold > 0.6f) { Health -= dt / 60 * (Cold - 0.6f) * 12 * Rules.ColdHurts; if (Health <= 0) { Health = 0; _cause = "cold"; } }
    }

    // ---- the words ------------------------------------------------------------------------------------------------------------------

    private static (int, string) Word(float v, params (float From, string Word)[] steps)
    {
        for (int i = steps.Length - 1; i >= 0; i--) if (v > steps[i].From) return (i + 1, steps[i].Word);
        return (0, "");
    }
    public (int Level, string Word) Winded => Word(100 - Breath, (45, "Breathing hard"), (65, "Out of breath"), (82, "Gasping"), (95, "Spent"));
    public (int Level, string Word) Drowsy => Word(100 - Rest, (55, "Drowsy"), (72, "Tired"), (86, "Very tired"), (97, "Asleep on your feet"));
    public (int Level, string Word) Loaded => Word(Burden, (0.05f, "Loaded"), (0.4f, "Heavy load"), (0.74f, "Too heavy to run"));
    public (int Level, string Word) Afraid => Word(Fear, (0.15f, "Uneasy"), (0.4f, "Afraid"), (0.65f, "Panic"), (0.88f, "Terror"));
    public (int Level, string Word) Chilled => Word(Cold, (0.08f, "Chilly"), (0.32f, "Cold"), (0.6f, "Freezing"), (0.85f, "Freezing to death"));
    public (int Level, string Word) Heated => Word(Hot, (0.15f, "Warm"), (0.45f, "Hot"), (0.75f, "Overheated"));
    public (int Level, string Word) Soaked => Word(Wet, (0.12f, "Damp"), (0.45f, "Wet"), (0.8f, "Soaked"));
}
