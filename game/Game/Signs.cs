using System;
using System.Collections.Generic;
using BalticDrive.Items;
using Godot;

namespace Mist;

/// <summary>
/// What your body tells you: small signs at the right edge, only when something is wrong; a ring over your head while you eat;
/// and the dark when it's over. The exact numbers are in the backpack (<see cref="PackScreen"/>).
/// </summary>
public sealed partial class Signs : Control
{
    private static readonly Color Paper = new(0.90f, 0.93f, 0.84f);
    private static readonly Color[] Bad = { Paper, new(0.86f, 0.88f, 0.70f), new(0.97f, 0.80f, 0.38f), new(0.98f, 0.56f, 0.26f), new(0.96f, 0.30f, 0.22f) };
    private static readonly Dictionary<string, Texture2D> _icons = new();
    private readonly Func<Body> _you;
    private readonly int[] _level = new int[5];
    private readonly double[] _told = new double[5];
    private double _now, _saidFor, _dark;
    private bool _drawn;
    private string _said = "";

    /// <summary>What's being eaten and how far along (0..1), and where on the screen (0..1).</summary>
    public (string What, float Done, Vector2 At)? Doing;
    /// <summary>Where you fell; null while you live.</summary>
    public string? Over;

    public Signs(Func<Body> you) { _you = you; Name = "Signs"; }
    public override void _Ready() { SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); MouseFilter = MouseFilterEnum.Ignore; }

    private static readonly Dictionary<string, Texture2D?> _own = new();

    /// <summary>Our own badoodle (docs/ART_SPEC.md), the one for this level if there is one; null until it's drawn.</summary>
    private static Texture2D? Own(string name, int level = 0)
    {
        string key = $"{name}_{level}";
        if (_own.TryGetValue(key, out var have)) return have;
        foreach (string file in new[] { key, name })
            if (ResourceLoader.Exists($"res://UI/Badoodles/{file}.png")) return _own[key] = ResourceLoader.Load<Texture2D>($"res://UI/Badoodles/{file}.png");
        return _own[key] = null;
    }

    public static Texture2D Icon(string name) => Own(name) ?? (_icons.TryGetValue(name, out var t) ? t : _icons[name] = ResourceLoader.Load<Texture2D>($"res://Assets/UI/bar_icons/icon_{name}.png"));

    /// <summary>Red at the edges: you were hit.</summary>
    public void Flash() => _hurt = 1;
    private double _hurt;

    public void Say(string what) { _said = what; _saidFor = 3.5; }
    public string Said => _saidFor > 0 ? _said : "";

    public override void _Process(double delta)
    {
        _now += delta; _saidFor -= delta; _hurt = Math.Max(0, _hurt - delta * 2.2);
        _dark = Over != null ? Math.Min(1, _dark + delta / 2.5) : 0;
        var b = _you();
        bool any = _hurt > 0 || Over != null || Doing != null || _saidFor > 0 || b.Wounds.Count + Body.Hurt(b.Health).Level + Body.Feverish(b.Fever).Level + Body.Thirsty(b.Water).Level + Body.Hungry(b.Food).Level > 0;
        if (any || _drawn) QueueRedraw();       // (once more after the last of it, to wipe it)
        _drawn = any;
    }

    private void Line(string s, float y, int size, Color c, HorizontalAlignment how = HorizontalAlignment.Center, float right = 0)
    {
        var font = ThemeDB.FallbackFont;
        DrawStringOutline(font, new Vector2(0, y), s, how, Size.X - right, size, 6, new Color(0, 0, 0, c.A));
        DrawString(font, new Vector2(0, y), s, how, Size.X - right, size, c);
    }

    public override void _Draw()
    {
        var b = _you();
        if (Over != null)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.01f, 0.02f, 0.015f, (float)_dark * 0.86f));
            float a = (float)Math.Clamp(_dark * 2 - 1, 0, 1), mid = Size.Y * 0.42f;
            Line(b.Cause == Body.ByInfected ? "The infected caught you." : $"You died of {b.Cause}.", mid, 40, new Color(Paper, a));
            Line($"{Over}, after {Span(b.Lived)}.", mid + 42, 19, new Color(Paper, a * 0.8f));
            Line(b.WillRise ? "Enter: somebody else tries. You won't lie here long, and you have your things on you." : "Enter: somebody else tries. Your things stay where you fell.", mid + 110, 17, new Color(Bad[1], a));
            return;
        }
        if (_hurt > 0)
            for (int i = 0; i < 12; i++) DrawRect(new Rect2(Vector2.Zero, Size).Grow(-i * 9), new Color(0.75f, 0.08f, 0.05f, (float)_hurt * 0.4f * (1 - i / 12f)), false, 9);
        var signs = new[] { ("health", b.Bleeding ? (Math.Max(3, Body.Hurt(b.Health).Level), "Bleeding") : Body.Hurt(b.Health)), ("pain", Body.Hurting(b.Pain)), ("temperature", Body.Feverish(b.Fever)), ("water", Body.Thirsty(b.Water)), ("food", Body.Hungry(b.Food)) };
        float y = Size.Y * 0.22f;
        for (int i = 0; i < signs.Length; i++)
        {
            var (icon, (level, word)) = signs[i];
            if (level > _level[i]) _told[i] = _now + 6;       // worse: say it in words for a while
            _level[i] = level;
            if (level == 0) continue;
            float beat = level >= 3 ? 0.72f + 0.28f * (float)Math.Sin(_now * (level == 4 ? 6 : 3)) : 1;
            var c = new Color(Bad[level], beat);
            var box = new Rect2(Size.X - 64, y, 46, 46);
            DrawRect(box, new Color(0.035f, 0.06f, 0.05f, 0.8f)); DrawRect(box, c, false, level >= 3 ? 2.5f : 1.5f);
            string mine = icon == "temperature" ? "fever" : icon == "health" && b.Bleeding ? "bleeding" : icon;
            if (Own(mine, level) is { } own) DrawTextureRect(own, box.Grow(-8), false, c);
            else if (icon != "pain") DrawTextureRect(Icon(icon), box.Grow(-8), false, c);
            else       // (there's no picture for it: a bolt)
            {
                var o = box.Position;
                DrawColoredPolygon(new[] { o + new Vector2(27, 8), o + new Vector2(14, 25), o + new Vector2(22, 25) }, c);
                DrawColoredPolygon(new[] { o + new Vector2(19, 38), o + new Vector2(32, 21), o + new Vector2(24, 21) }, c);
            }
            if (level >= 3 || _now < _told[i]) Line(word, y + 30, 17, Bad[level], HorizontalAlignment.Right, 76);
            y += 56;
        }
        if (Doing is { } d)
        {
            var at = d.At * Size - new Vector2(0, 12);
            DrawArc(at, 13, 0, MathF.Tau, 40, new Color(0, 0, 0, 0.7f), 7, true);
            DrawArc(at, 13, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * Math.Clamp(d.Done, 0.01f, 1), 40, new Color(0.85f, 0.95f, 0.48f), 4, true);
        }
        if (Said != "") Line(_said, Size.Y * 0.80f, 19, Paper);
    }

    private static string Span(double s) => s < 90 ? "a minute" : s < 5400 ? $"{s / 60:0} minutes" : FormattableString.Invariant($"{s / 3600:0.0} hours");
}
