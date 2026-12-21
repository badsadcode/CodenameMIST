using System;
using System.Collections.Generic;
using Godot;

namespace Mist;

/// <summary>
/// Makes every sound out of nothing, for as long as there is no recording of it (<see cref="SoundShelf"/>). A sound is a row of numbers
/// from -1 to 1, <see cref="Rate"/> a second. The same name and take always sound the same.
/// </summary>
public static class SoundMaker
{
    public const int Rate = 32000;

    /// <summary>What there is: the name, how many takes, how loud its loudest moment is, and whether it goes round and round.</summary>
    public static readonly (string Name, int Takes, float Peak, bool Loop, Func<Random, float[]> Make)[] All =
    {
        ("infected_idle", 6, 0.7f, false, r => Idle(r, false)), ("infected_idle_w", 6, 0.7f, false, r => Idle(r, true)),
        ("infected_notice", 4, 0.9f, false, r => Notice(r, false)), ("infected_notice_w", 4, 0.9f, false, r => Notice(r, true)),
        ("infected_chase", 6, 0.8f, false, r => Chase(r, false)), ("infected_chase_w", 6, 0.8f, false, r => Chase(r, true)),
        ("infected_attack", 4, 0.9f, false, r => Attack(r, false)), ("infected_attack_w", 4, 0.9f, false, r => Attack(r, true)),
        ("infected_hurt", 4, 0.8f, false, r => Grunt(r, false, 0.8f)), ("infected_hurt_w", 4, 0.8f, false, r => Grunt(r, true, 0.8f)),
        ("infected_die", 4, 0.8f, false, r => Die(r, false)), ("infected_die_w", 4, 0.8f, false, r => Die(r, true)),
        ("infected_shuffle", 8, 0.6f, false, Shuffle),
        ("you_hurt_m", 5, 0.8f, false, r => Grunt(r, false, 0.25f)), ("you_hurt_f", 5, 0.8f, false, r => Grunt(r, true, 0.25f)),
        ("you_breath_m", 1, 0.5f, true, r => Panting(r, false)), ("you_breath_f", 1, 0.5f, true, r => Panting(r, true)),
        ("hit_blunt", 5, 0.95f, false, r => Hit(r, false)), ("hit_sharp", 5, 0.85f, false, r => Hit(r, true)),
        ("shove", 3, 0.7f, false, Shove), ("swing", 4, 0.5f, false, Swing), ("pan", 3, 0.6f, false, Pan), ("body_fall", 4, 0.9f, false, BodyFall),
        ("step_asphalt", 8, 0.7f, false, r => Step(r, "asphalt")), ("step_paving", 8, 0.7f, false, r => Step(r, "paving")),
        ("step_grass", 8, 0.6f, false, r => Step(r, "grass")), ("step_gravel", 8, 0.7f, false, r => Step(r, "gravel")),
        ("step_wood", 8, 0.7f, false, r => Step(r, "wood")), ("step_tiles", 8, 0.7f, false, r => Step(r, "tiles")),
        ("search_furniture", 3, 0.6f, false, r => Rummage(r, true)), ("search_clothes", 3, 0.5f, false, r => Rummage(r, false)),
        ("eat_tin", 3, 0.5f, false, r => Eat(r, true)), ("eat_dry", 3, 0.5f, false, r => Eat(r, false)), ("drink", 3, 0.5f, false, Drink),
        ("bandage", 2, 0.5f, false, Bandage), ("page", 3, 0.4f, false, Page),
        ("tap", 2, 0.5f, false, Tap), ("fill_river", 2, 0.5f, false, Bubbles), ("boil", 1, 0.5f, false, Boil),
        ("climb_fence", 3, 0.8f, false, r => Climb(r, true)), ("climb_wall", 3, 0.6f, false, r => Climb(r, false)),
        ("wind", 1, 0.6f, true, r => Wind(r, false)), ("wind_gust", 1, 0.6f, true, r => Wind(r, true)),
        ("lamp_hum", 1, 0.4f, true, LampHum), ("lamp_buzz", 3, 0.6f, false, LampBuzz), ("water_edge", 1, 0.5f, true, WaterEdge),
        ("heartbeat", 1, 0.9f, false, Heartbeat), ("ringing", 1, 0.3f, false, Ringing),
        ("torch_click", 2, 0.5f, false, r => Click(r, 2600)), ("ui_open", 2, 0.4f, false, Cloth), ("ui_click", 2, 0.3f, false, r => Click(r, 1500)),
        ("far_metal", 3, 0.7f, false, FarMetal),
    };

    public static float[] Make(int which, int take)
    {
        var (name, _, peak, loop, make) = All[which];
        var x = make(new Random((int)BadBuilding.Generation.Rng.Fnv1a($"{name} {take}")));
        if (loop) x = Round(x); else Edges(x);
        float most = 1e-6f;
        foreach (float v in x) most = MathF.Max(most, MathF.Abs(v));
        for (int i = 0; i < x.Length; i++) x[i] *= peak / most;
        return x;
    }

    // ---- tools --------------------------------------------------------------------------------------------------------------

    private static float[] Silence(float seconds) => new float[(int)(seconds * Rate)];
    private static float Hiss(Random r) => r.NextSingle() * 2 - 1;
    private static float Between(Random r, float a, float b) => a + (b - a) * r.NextSingle();
    /// <summary>Up over the first part, down over the last (parts of the whole, 0..1).</summary>
    private static float Swell(float t, float up, float down) => Mathf.SmoothStep(0, up, t) * (1 - Mathf.SmoothStep(1 - down, 1, t));

    /// <summary>A filter for one row of numbers; its pitch may change as it goes.</summary>
    private sealed class Filter
    {
        private float _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;
        public static Filter Low(float hz, float q = 0.7f) => new Filter().Set('l', hz, q);
        public static Filter High(float hz, float q = 0.7f) => new Filter().Set('h', hz, q);
        public static Filter Band(float hz, float q) => new Filter().Set('b', hz, q);
        public Filter Set(char kind, float hz, float q)
        {
            float w = MathF.Tau * Math.Clamp(hz, 20, Rate * 0.45f) / Rate, c = MathF.Cos(w), a = MathF.Sin(w) / (2 * q), n = 1 + a;
            (_b0, _b1, _b2) = kind switch { 'l' => ((1 - c) / 2 / n, (1 - c) / n, (1 - c) / 2 / n), 'h' => ((1 + c) / 2 / n, -(1 + c) / n, (1 + c) / 2 / n), _ => (a / n, 0, -a / n) };
            (_a1, _a2) = (-2 * c / n, (1 - a) / n);
            return this;
        }
        public float Do(float x)
        {
            float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            (_x2, _x1, _y2, _y1) = (_x1, x, _y1, y);
            return y;
        }
    }

    /// <summary>A short burst of noise that dies away: a scrape, a tick, a thud, by its pitch and length.</summary>
    private static void Burst(float[] to, Random r, float at, float length, float hz, float q, float loud, float rise = 0.001f)
    {
        var f = Filter.Band(hz, q); int from = (int)(at * Rate);
        for (int i = 0; i < length * 6 * Rate && from + i < to.Length; i++)
        {
            float t = i / (float)Rate;
            if (from + i >= 0) to[from + i] += f.Do(Hiss(r)) * loud * MathF.Exp(-t / length) * MathF.Min(1, t / rise) * MathF.Sqrt(q) * 2;
        }
    }

    /// <summary>Something struck that rings: a board, a pan, a fence.</summary>
    private static void Ring(float[] to, float at, float hz, float length, float loud, float bend = 0)
    {
        int from = (int)(at * Rate); float turn = 0;
        for (int i = 0; i < length * 6 * Rate && from + i < to.Length; i++)
        {
            float t = i / (float)Rate;
            turn += MathF.Tau * hz * (1 + bend * MathF.Exp(-t / 0.03f)) / Rate;
            if (from + i >= 0) to[from + i] += MathF.Sin(turn) * loud * MathF.Exp(-t / length) * MathF.Min(1, t / 0.0008f);
        }
    }

    /// <summary>Many small bursts over a while: gravel, leaves, rummaging.</summary>
    private static void Grains(float[] to, Random r, float at, float over, int many, float lowest, float highest, float loud, float length = 0.004f)
    {
        for (int i = 0; i < many; i++) Burst(to, r, at + over * r.NextSingle(), length * Between(r, 0.5f, 2), Between(r, lowest, highest), 2, loud * Between(r, 0.2f, 1));
    }

    private static void Edges(float[] x)
    {
        int inn = Math.Min(x.Length / 4, 32), end = Math.Min(x.Length / 4, 640);
        for (int i = 0; i < inn; i++) x[i] *= i / (float)inn;
        for (int i = 0; i < end; i++) x[^(i + 1)] *= i / (float)end;
    }

    /// <summary>The end laid over the beginning, so that it goes round without a seam.</summary>
    private static float[] Round(float[] x)
    {
        int lap = Math.Min(Rate, x.Length / 4);
        var y = new float[x.Length - lap];
        Array.Copy(x, y, y.Length);
        for (int i = 0; i < lap; i++) { float t = i / (float)lap; y[i] = x[i] * MathF.Sqrt(t) + x[y.Length + i] * MathF.Sqrt(1 - t); }
        return y;
    }

    // ---- throats --------------------------------------------------------------------------------------------------------------

    // the first three ringings of a mouth, by what it says (a man's; a woman's lie a sixth higher)
    private static readonly Vector3 Uh = new(560, 1080, 2450), Aah = new(730, 1190, 2550), Ooh = new(360, 780, 2300), Rrh = new(470, 1320, 1750), Eh = new(520, 1650, 2500);

    /// <summary>A voice: vocal cords that open and shut, breath rushing through them, and a mouth. All depend on the time, 0..1.</summary>
    /// <param name="hoarse">How unsteady the cords are (0..1).</param>
    /// <param name="breath">How much is only air (0..1).</param>
    /// <param name="wet">Something bubbling in it (0..1).</param>
    private static float[] Voice(Random r, float seconds, bool woman, Func<float, float> pitch, Func<float, Vector3> mouth, Func<float, float> loud, float hoarse, Func<float, float> breath, float wet)
    {
        var x = Silence(seconds);
        var ring = new[] { new Filter(), new Filter(), new Filter(), new Filter() };
        var bubble = Filter.Low(Between(r, 14, 22)); var soft = Filter.Low(woman ? 5200 : 4600);
        float phase = 0, wobble = 1, strength = 1, was = 0, size = woman ? 1.17f : 1; bool odd = false;
        float drift = r.NextSingle() * 10;
        for (int i = 0; i < x.Length; i++)
        {
            float t = i / (float)x.Length, s = i / (float)Rate;
            if (i % 64 == 0)
            {
                var m = mouth(t) * size;
                ring[0].Set('b', m.X, 5); ring[1].Set('b', m.Y, 8); ring[2].Set('b', m.Z, 10); ring[3].Set('b', 3500 * size, 6);
            }
            float hz = pitch(t) * wobble * (1 + 0.03f * MathF.Sin(s * 11 + drift) + 0.02f * MathF.Sin(s * 27 + drift * 2));
            phase += hz / Rate;
            if (phase >= 1)
            {
                phase -= 1; odd = !odd;
                wobble = 1 + hoarse * 0.12f * Hiss(r);
                strength = (1 - hoarse * 0.45f * r.NextSingle()) * (odd ? 1 - hoarse * 0.4f : 1);
            }
            // the cords let through a puff of air, more slowly open than shut
            float open = phase < 0.42f ? 0.5f * (1 - MathF.Cos(MathF.PI * phase / 0.42f)) : phase < 0.58f ? MathF.Cos(MathF.PI / 2 * (phase - 0.42f) / 0.16f) : 0;
            float buzz = (open - was) * Rate / 900 * strength; was = open;
            float air = Hiss(r) * (0.25f + 0.75f * open), b = breath(t);
            float gurgle = 1 - wet * Math.Clamp(0.5f + bubble.Do(Hiss(r)) * 9, 0, 1);
            float from = (buzz * (1 - b) + air * (0.12f + b * 0.9f)) * gurgle;
            float y = ring[0].Do(from) + ring[1].Do(from) * 0.7f + ring[2].Do(from) * 0.35f + ring[3].Do(from) * 0.16f;
            x[i] = soft.Do(y) * loud(t);
        }
        return x;
    }

    private static float Low(Random r, bool woman) => woman ? Between(r, 125, 165) : Between(r, 68, 92);

    private static float[] Idle(Random r, bool woman)
    {
        float low = Low(r, woman), top = Between(r, 1.05f, 1.3f), airy = Between(r, 0.35f, 0.8f), peak = Between(r, 0.25f, 0.5f);
        var (from, to) = r.Next(3) switch { 0 => (Uh, Ooh), 1 => (Ooh, Uh), _ => (Rrh, Uh) };
        // a wet breath in, then a tired moan out
        var inn = Voice(r, Between(r, 0.6f, 1), woman, _ => low, t => Eh.Lerp(Uh, t), t => Swell(t, 0.5f, 0.35f) * 0.35f, 1, _ => 0.97f, 0.7f);
        var hum = Voice(r, Between(r, 1.3f, 2.6f), woman, t => low * Mathf.Lerp(top, 0.82f, Mathf.SmoothStep(peak, 1, t)), t => from.Lerp(to, t), t => Swell(t, 0.25f, 0.55f),
            0.75f, t => Mathf.Lerp(airy, 0.95f, t * t), 0.45f);
        return Join(inn, hum, Between(r, 0.02f, 0.2f));
    }

    private static float[] Join(float[] a, float[] b, float gap)
    {
        int at = a.Length + (int)(gap * Rate); var x = new float[at + b.Length];
        a.CopyTo(x, 0); b.CopyTo(x, at);
        return x;
    }

    private static float[] Notice(Random r, bool woman)
    {
        float low = Low(r, woman) * 1.25f;
        var gasp = Voice(r, Between(r, 0.18f, 0.3f), woman, _ => low, t => Uh.Lerp(Eh, t), t => Swell(t, 0.7f, 0.2f) * 0.6f, 1, _ => 1, 0.2f);
        var growl = Voice(r, Between(r, 0.7f, 1.1f), woman, t => low * (0.9f + 0.9f * Mathf.SmoothStep(0, 0.45f, t) - 0.35f * Mathf.SmoothStep(0.5f, 1, t)), t => Rrh.Lerp(Aah, Mathf.SmoothStep(0, 0.5f, t)),
            t => Swell(t, 0.12f, 0.45f), 0.95f, t => 0.3f + 0.4f * t, 0.5f);
        return Join(gasp, growl, 0.03f);
    }

    private static float[] Chase(Random r, bool woman)
    {
        float low = Low(r, woman) * Between(r, 1.15f, 1.5f), jolt = Between(r, 1.6f, 2.4f), at = r.NextSingle();
        var (from, to) = r.Next(3) switch { 0 => (Aah, Uh), 1 => (Uh, Aah), _ => (Rrh, Aah) };
        return Voice(r, Between(r, 1.1f, 2.1f), woman, t => low * (1.1f + 0.25f * MathF.Sin(t * 3 + at * 6) - 0.25f * t), t => from.Lerp(to, t),
            t => Swell(t, 0.15f, 0.4f) * (0.72f + 0.28f * MathF.Sin(MathF.Tau * (t * jolt + at))), 0.9f, t => 0.35f + 0.35f * t, 0.4f);
    }

    private static float[] Attack(Random r, bool woman)
    {
        float low = Low(r, woman) * 1.5f;
        var x = Voice(r, Between(r, 0.5f, 0.75f), woman, t => low * (1.3f - 0.5f * t), t => Rrh.Lerp(Aah, t * 1.5f), t => Swell(t, 0.1f, 0.5f), 1, _ => 0.45f, 0.5f);
        float snap = 0.42f * x.Length / Rate;       // teeth
        Burst(x, r, snap, 0.004f, 2300, 2, 0.6f); Ring(x, snap, 1150, 0.006f, 0.25f);
        return x;
    }

    private static float[] Grunt(Random r, bool woman, float hoarse)
    {
        float low = Low(r, woman) * Between(r, 1.4f, 1.8f);
        return Voice(r, Between(r, 0.28f, 0.45f), woman, t => low * (1.25f - 0.55f * t), t => Uh.Lerp(Rrh, t), t => Mathf.SmoothStep(0, 0.06f, t) * MathF.Exp(-4 * t), hoarse, t => 0.2f + 0.5f * t, hoarse * 0.4f);
    }

    private static float[] Die(Random r, bool woman)
    {
        float low = Low(r, woman);
        return Voice(r, Between(r, 1.5f, 2.2f), woman, t => low * (1.4f - 0.8f * t), t => Aah.Lerp(Ooh, t), t => Mathf.SmoothStep(0, 0.05f, t) * (1 - t) * (1 - 0.4f * t), 1, t => 0.3f + 0.7f * t, 0.6f);
    }

    /// <summary>In and out through the mouth, four times.</summary>
    private static float[] Panting(Random r, bool woman)
    {
        const float each = 1.15f;
        var x = Silence(each * 5);       // (the fifth is lapped over the first)
        for (int k = 0; k < 5; k++)
        {
            var inn = Voice(r, 0.42f, woman, _ => 100, _ => Eh * 1.1f, t => Swell(t, 0.5f, 0.3f) * 0.6f, 0.5f, _ => 1, 0);
            var gone = Voice(r, 0.52f, woman, _ => woman ? 170 : 100, t => Uh.Lerp(Aah, t), t => Swell(t, 0.2f, 0.6f), 0.5f, _ => 0.98f, 0);
            int at = (int)(k * each * Rate);
            for (int i = 0; i < inn.Length; i++) x[at + i] += inn[i];
            at += (int)(0.5f * Rate);
            for (int i = 0; i < gone.Length; i++) x[at + i] += gone[i];
        }
        return x;
    }

    // ---- feet, blows ---------------------------------------------------------------------------------------------------------

    private static float[] Step(Random r, string on)
    {
        var x = Silence(0.4f);
        float roll = Between(r, 0.055f, 0.09f), f = Between(r, 0.9f, 1.1f);       // from heel to toe
        void Thud(float loud) { Ring(x, 0, 78 * f, 0.022f, loud, 0.6f); Burst(x, r, 0, 0.014f, 240 * f, 1, loud * 0.8f); }
        switch (on)
        {
            case "asphalt": Thud(0.8f); Burst(x, r, 0, 0.009f, 1500 * f, 0.8f, 0.35f); Burst(x, r, roll, 0.022f, 2300 * f, 0.7f, 0.16f, 0.01f); Grains(x, r, 0, 0.12f, 14, 2200, 5200, 0.14f, 0.002f); break;
            case "paving": Thud(0.8f); Ring(x, 0, 410 * f, 0.012f, 0.2f); Burst(x, r, 0, 0.006f, 2100 * f, 1, 0.45f); Burst(x, r, roll, 0.015f, 1900 * f, 0.8f, 0.2f, 0.006f); Grains(x, r, 0, 0.1f, 7, 2500, 5500, 0.1f, 0.002f); break;
            case "grass": Thud(0.35f); Burst(x, r, 0, 0.045f, 1300 * f, 0.5f, 0.22f, 0.02f); Grains(x, r, 0, 0.17f, 70, 1800, 6500, 0.2f, 0.003f); break;
            case "gravel": Thud(0.5f); Grains(x, r, 0, 0.17f, 110, 1100, 5500, 0.4f, 0.0035f); Grains(x, r, roll, 0.1f, 40, 900, 3000, 0.4f, 0.005f); break;
            case "wood":
                Thud(0.7f); foreach (float hz in new[] { 118f, 187, 342, 515 }) { Ring(x, 0, hz * f, 0.035f, 0.35f); Ring(x, roll, hz * f * 1.05f, 0.025f, 0.13f); }
                Burst(x, r, 0, 0.006f, 1100, 1, 0.3f);
                if (r.Next(4) == 0) for (int i = 0; i < 26; i++) Ring(x, 0.05f + i * 0.0075f + r.NextSingle() * 0.002f, 420 + i * 9, 0.004f, 0.1f);      // a board creaks
                break;
            default: Thud(0.6f); Burst(x, r, 0, 0.004f, 3100 * f, 1.5f, 0.55f); Ring(x, 0, 930 * f, 0.012f, 0.14f); Ring(x, 0, 2140 * f, 0.007f, 0.1f); Burst(x, r, roll, 0.007f, 2700 * f, 1.2f, 0.25f); break;
        }
        return x;
    }

    /// <summary>One foot down, one dragged after it.</summary>
    private static float[] Shuffle(Random r)
    {
        var x = Silence(0.65f);
        Ring(x, 0.02f, 72, 0.025f, 0.5f, 0.5f); Burst(x, r, 0.02f, 0.016f, 300, 1, 0.5f);
        var f = Filter.Band(Between(r, 1300, 2100), 0.8f); var rough = Filter.Low(45); float from = Between(r, 0.1f, 0.18f), length = Between(r, 0.25f, 0.4f);
        for (int i = 0; i < length * Rate; i++)
        {
            float t = i / (length * Rate);
            x[(int)(from * Rate) + i] += f.Do(Hiss(r)) * Swell(t, 0.2f, 0.5f) * Math.Clamp(0.35f + rough.Do(Hiss(r)) * 8, 0, 1) * 0.8f;
        }
        return x;
    }

    private static float[] Hit(Random r, bool sharp)
    {
        var x = Silence(0.45f);
        if (sharp)
        {
            Burst(x, r, 0, 0.012f, Between(r, 2500, 3300), 0.8f, 0.4f, 0.004f); Burst(x, r, 0.012f, 0.03f, 520, 0.8f, 0.7f);
            Ring(x, 0.012f, 105, 0.03f, 0.5f, 0.5f); Grains(x, r, 0.02f, 0.12f, 22, 500, 1700, 0.3f, 0.006f);
            return x;
        }
        Ring(x, 0, Between(r, 58, 72), 0.06f, 1, 1.2f); Burst(x, r, 0, 0.03f, 210, 0.8f, 0.9f); Burst(x, r, 0, 0.006f, 1200, 0.8f, 0.45f);
        Burst(x, r, 0.02f, 0.05f, 700, 0.6f, 0.15f, 0.01f);       // the coat
        if (r.Next(2) == 0) { Burst(x, r, 0.004f, 0.003f, 1900, 3, 0.5f); Burst(x, r, 0.011f, 0.003f, 1500, 3, 0.35f); }      // a bone
        return x;
    }

    private static float[] Shove(Random r)
    {
        var x = Silence(0.35f);
        Burst(x, r, 0, 0.05f, 900, 0.5f, 0.3f, 0.02f); Ring(x, 0.02f, 85, 0.04f, 0.6f, 0.4f); Burst(x, r, 0.02f, 0.03f, 330, 0.8f, 0.6f);
        return x;
    }

    private static float[] Swing(Random r)
    {
        var x = Silence(Between(r, 0.24f, 0.34f)); var f = new Filter(); float top = Between(r, 900, 1500);
        for (int i = 0; i < x.Length; i++)
        {
            float t = i / (float)x.Length, k = MathF.Sin(MathF.PI * MathF.Pow(t, 0.8f));
            if (i % 32 == 0) f.Set('b', 250 + top * k, 1.6f);
            x[i] = f.Do(Hiss(r)) * k * k;
        }
        return x;
    }

    private static float[] Pan(Random r)
    {
        var x = Silence(1.1f); float f = Between(r, 0.95f, 1.06f);
        foreach (var (hz, loud, l) in new[] { (612f, 0.5f, 0.12f), (1430f, 0.4f, 0.16f), (2288f, 0.3f, 0.1f), (3390f, 0.2f, 0.07f), (4710f, 0.12f, 0.04f) }) { Ring(x, 0, hz * f, l, loud); Ring(x, 0, hz * f * 1.004f, l, loud * 0.5f); }
        Burst(x, r, 0, 0.004f, 2600, 1, 0.5f);
        return x;
    }

    private static float[] BodyFall(Random r)
    {
        var x = Silence(1.1f); float second = Between(r, 0.13f, 0.22f), third = second + Between(r, 0.12f, 0.2f);
        void Down(float at, float loud) { Ring(x, at, Between(r, 50, 66), 0.055f, loud, 0.8f); Burst(x, r, at, 0.04f, 190, 0.7f, loud); Burst(x, r, at, 0.05f, 1100, 0.5f, loud * 0.2f, 0.015f); }
        Burst(x, r, 0, 0.12f, 1500, 0.4f, 0.07f, 0.06f);      // cloth
        Down(0.06f, 0.6f); Down(second, 1); Down(third, 0.45f);
        Burst(x, r, third + 0.05f, 0.1f, 1700, 0.5f, 0.05f, 0.04f);
        return x;
    }

    // ---- hands -----------------------------------------------------------------------------------------------------------------

    /// <summary>Cloth that moves: soft noise in strokes.</summary>
    private static void Rustle(float[] x, Random r, float at, float length, float hz, float loud)
    {
        var f = Filter.Band(hz, 0.5f); var rough = Filter.Low(28);
        for (int i = 0; i < length * Rate; i++)
        {
            int k = (int)(at * Rate) + i;
            if (k >= x.Length) break;
            float t = i / (length * Rate);
            x[k] += f.Do(Hiss(r)) * Swell(t, 0.35f, 0.5f) * Math.Clamp(0.5f + rough.Do(Hiss(r)) * 9, 0, 1) * loud;
        }
    }

    private static float[] Cloth(Random r) { var x = Silence(0.4f); Rustle(x, r, 0, 0.35f, Between(r, 1400, 2200), 1); return x; }

    private static float[] Rummage(Random r, bool furniture)
    {
        var x = Silence(2.4f);
        for (float t = 0.1f; t < 2.1f; t += Between(r, 0.12f, 0.35f))
            switch (r.Next(furniture ? 5 : 3))
            {
                case 0 or 1: Rustle(x, r, t, Between(r, 0.15f, 0.4f), Between(r, 1200, 3000), 0.5f); break;
                case 2: Ring(x, t, Between(r, 1900, 3400), 0.02f, 0.12f); Ring(x, t, Between(r, 3500, 5200), 0.012f, 0.08f); Burst(x, r, t, 0.003f, 3000, 1, 0.15f); break;      // small metal
                case 3: foreach (float hz in new[] { 430f, 890, 1730 }) Ring(x, t, hz * Between(r, 0.8f, 1.2f), 0.03f, 0.16f); Burst(x, r, t, 0.004f, 1500, 1, 0.3f); break;           // a tin put down
                default: Ring(x, t, Between(r, 130, 210), 0.03f, 0.4f, 0.3f); Burst(x, r, t, 0.006f, 800, 1, 0.3f); break;                                                               // wood
            }
        if (!furniture) for (int i = 0; i < 60; i++) Burst(x, r, 1.2f + i * 0.006f, 0.0012f, 2400 + i * 25, 2, 0.16f);      // a zip
        return x;
    }

    private static float[] Eat(Random r, bool tin)
    {
        var x = Silence(2.6f);
        for (float t = 0.05f; t < 2.3f; t += Between(r, 0.28f, 0.42f))
            if (tin && r.Next(3) == 0) { Ring(x, t, Between(r, 1500, 2100), 0.03f, 0.2f); Ring(x, t, Between(r, 2900, 3900), 0.02f, 0.14f); Burst(x, r, t, 0.05f, 3300, 1, 0.12f, 0.03f); }      // the spoon
            else { Burst(x, r, t, 0.03f, tin ? 620 : 900, 0.8f, 0.3f, 0.015f); Grains(x, r, t, 0.12f, tin ? 14 : 45, tin ? 400 : 1200, tin ? 1500 : 4200, tin ? 0.25f : 0.4f, tin ? 0.008f : 0.003f); }
        return x;
    }

    private static float[] Drink(Random r)
    {
        var x = Silence(2.3f);
        for (float t = 0.1f; t < 1.9f; t += Between(r, 0.42f, 0.56f))
        {
            Ring(x, t, Between(r, 190, 250), 0.035f, 0.6f, -0.45f); Burst(x, r, t, 0.02f, 480, 1.5f, 0.4f, 0.01f); Ring(x, t + 0.09f, Between(r, 300, 380), 0.02f, 0.3f, -0.3f);      // a gulp
            Grains(x, r, t + 0.2f, 0.1f, 5, 2500, 5000, 0.12f, 0.003f);       // the bottle
        }
        return x;
    }

    private static float[] Bandage(Random r)
    {
        var x = Silence(3);
        for (int i = 0; i < 90; i++) Burst(x, r, 0.05f + i * 0.0062f + r.NextSingle() * 0.004f, 0.004f, Between(r, 1500, 4500), 1, 0.35f);      // tearing
        for (float t = 0.8f; t < 2.6f; t += Between(r, 0.35f, 0.5f)) Rustle(x, r, t, 0.32f, Between(r, 1300, 2300), 0.6f);
        return x;
    }

    private static float[] Page(Random r) { var x = Silence(0.7f); Rustle(x, r, 0, 0.45f, 3600, 0.8f); Grains(x, r, 0.05f, 0.4f, 24, 2800, 7000, 0.25f, 0.003f); return x; }

    private static float[] Tap(Random r)
    {
        var x = Silence(3); var a = Filter.Band(2400, 0.5f); var b = Filter.Band(560, 0.8f); var shake = Filter.Low(9);
        for (int i = 0; i < x.Length; i++) { float t = i / (float)x.Length, h = Hiss(r); x[i] = (a.Do(h) * 0.35f + b.Do(h) * 0.5f) * Swell(t, 0.05f, 0.08f) * (0.8f + 3 * shake.Do(Hiss(r))); }
        Blobs(x, r, 60, 350 , 900, 0.08f);
        return x;
    }

    /// <summary>Bubbles: each a small ringing whose pitch goes up.</summary>
    private static void Blobs(float[] x, Random r, int many, float low, float high, float loud)
    {
        for (int i = 0; i < many; i++) Ring(x, r.NextSingle() * (x.Length / (float)Rate - 0.1f), Between(r, low, high), Between(r, 0.008f, 0.025f), loud * Between(r, 0.3f, 1), -0.35f);
    }

    private static float[] Bubbles(Random r) { var x = Silence(2.6f); Blobs(x, r, 55, 250, 800, 0.6f); Rustle(x, r, 0, 2.3f, 900, 0.12f); return x; }

    private static float[] Boil(Random r)
    {
        var x = Silence(3); var f = Filter.Low(500);
        for (int i = 0; i < x.Length; i++) x[i] = f.Do(Hiss(r)) * 0.25f * Swell(i / (float)x.Length, 0.1f, 0.1f);
        Blobs(x, r, 260, 160, 620, 0.35f);
        return x;
    }

    private static float[] Climb(Random r, bool wire)
    {
        var x = Silence(1.3f);
        foreach (float t in new[] { 0.02f, 0.3f, 0.62f })
        {
            if (wire) for (int i = 0; i < 22; i++) { float at = t + MathF.Pow(r.NextSingle(), 2) * 0.3f; Ring(x, at, Between(r, 1300, 5200), 0.012f, 0.13f); Burst(x, r, at, 0.002f, 3800, 1, 0.1f); }
            Burst(x, r, t, 0.04f, 1100, 0.6f, 0.25f, 0.02f); Ring(x, t, 110, 0.03f, 0.35f, 0.4f);
        }
        return x;
    }

    private static float[] Click(Random r, float hz) { var x = Silence(0.12f); Burst(x, r, 0, 0.002f, hz, 2, 0.8f); Ring(x, 0, hz * 0.7f, 0.004f, 0.4f); Burst(x, r, 0.035f, 0.0015f, hz * 1.3f, 2, 0.4f); return x; }

    // ---- the world ---------------------------------------------------------------------------------------------------------------

    private static float[] Wind(Random r, bool gust)
    {
        var x = Silence(14); var a = Filter.Low(gust ? 2200 : 320, 0.6f); var b = Filter.High(gust ? 350 : 45); var whistle = new Filter();
        float s1 = r.NextSingle() * 9, s2 = r.NextSingle() * 9;
        for (int i = 0; i < x.Length; i++)
        {
            float s = i / (float)Rate, sway = 0.6f + 0.25f * MathF.Sin(s * 0.9f + s1) + 0.15f * MathF.Sin(s * 2.3f + s2);
            float h = Hiss(r), y = b.Do(a.Do(h)) * sway;
            if (gust)
            {
                if (i % 64 == 0) whistle.Set('b', 520 + 260 * MathF.Sin(s * 0.7f + s2) + 90 * MathF.Sin(s * 1.9f + s1), 9);
                y = y * 0.5f + whistle.Do(h) * 0.9f * sway * sway;
            }
            x[i] = y;
        }
        return x;
    }

    /// <summary>The mains: 50 times a second there and back, so everything hums at 100.</summary>
    private static float[] LampHum(Random r)
    {
        var x = Silence(4); var f = Filter.Band(3200, 1);
        for (int i = 0; i < x.Length; i++)
        {
            float w = MathF.Tau * 100 * i / Rate;
            x[i] = 0.5f * MathF.Sin(w) + 0.35f * MathF.Sin(2 * w + 1) + 0.18f * MathF.Sin(3 * w) + 0.14f * MathF.Sin(6 * w + 2) + 0.08f * MathF.Sin(9 * w) + f.Do(Hiss(r)) * 0.12f * MathF.Max(0, MathF.Sin(w));
        }
        return x;
    }

    private static float[] LampBuzz(Random r)
    {
        var x = Silence(Between(r, 0.25f, 0.5f)); var f = Filter.High(900);
        for (int i = 0; i < x.Length; i++)
        {
            float at = i * 100f / Rate % 1, t = i / (float)x.Length;
            x[i] = f.Do((at < 0.12f ? 1 : 0) * (0.6f + 0.4f * Hiss(r))) * (1 - t);
        }
        Burst(x, r, 0, 0.003f, 2800, 1, 0.7f);
        return x;
    }

    private static float[] WaterEdge(Random r)
    {
        var x = Silence(11); var f = Filter.Band(700, 0.5f);
        for (int i = 0; i < x.Length; i++) { float s = i / (float)Rate; x[i] = f.Do(Hiss(r)) * (0.12f + 0.2f * MathF.Pow(0.5f + 0.5f * MathF.Sin(s * 1.9f), 3) + 0.14f * MathF.Pow(0.5f + 0.5f * MathF.Sin(s * 2.7f + 1), 4)); }
        Blobs(x, r, 220, 280, 950, 0.14f);
        return x;
    }

    private static float[] Heartbeat(Random r)
    {
        var x = Silence(0.55f);
        Ring(x, 0, 46, 0.045f, 1, 0.5f); Burst(x, r, 0, 0.03f, 95, 1, 0.3f, 0.005f);
        Ring(x, 0.27f, 56, 0.035f, 0.65f, 0.4f); Burst(x, r, 0.27f, 0.02f, 120, 1, 0.2f, 0.005f);
        return x;
    }

    private static float[] Ringing(Random r)
    {
        var x = Silence(4);
        for (int i = 0; i < x.Length; i++) { float s = i / (float)Rate; x[i] = (MathF.Sin(MathF.Tau * 3150 * s) + 0.5f * MathF.Sin(MathF.Tau * 3163 * s)) * MathF.Min(1, s / 0.05f) * MathF.Exp(-s / 1.1f); }
        return x;
    }

    /// <summary>A sheet of metal, a gate, somewhere: only its low ringing gets this far.</summary>
    private static float[] FarMetal(Random r)
    {
        var x = Silence(3.2f); float f = Between(r, 0.8f, 1.25f);
        foreach (float at in r.Next(2) == 0 ? new[] { 0f } : new[] { 0, Between(r, 0.35f, 0.6f) })
            foreach (var (hz, loud) in new[] { (96f, 0.8f), (158f, 0.6f), (243f, 0.45f), (371f, 0.3f), (522f, 0.18f) }) Ring(x, at, hz * f, 0.45f * 96 / hz + 0.1f, loud);
        var dull = Filter.Low(700);
        for (int i = 0; i < x.Length; i++) x[i] = dull.Do(x[i]);
        int late = (int)(0.21f * Rate);       // off the blocks
        for (int i = late; i < x.Length; i++) x[i] += x[i - late] * 0.35f;
        return x;
    }
}
