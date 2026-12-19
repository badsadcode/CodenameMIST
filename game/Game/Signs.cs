using System;
using System.Collections.Generic;
using System.Linq;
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
    private readonly Func<Body> _you;
    private readonly int[] _level = new int[12];
    private readonly double[] _told = new double[12];
    /// <summary>How rested you are while you sleep; null when awake.</summary>
    public float? Asleep;
    private double _now, _saidFor, _dark;
    private bool _drawn;
    private string _said = "";

    /// <summary>What's being eaten and how far along (0..1), and where on the screen (0..1).</summary>
    public (string What, float Done, Vector2 At)? Doing;
    /// <summary>Where you fell; null while you live.</summary>
    public string? Over;

    public Signs(Func<Body> you) { _you = you; Name = "Signs"; }
    public override void _Ready() { SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); MouseFilter = MouseFilterEnum.Ignore; }

    /// <summary>Every badoodle and how bad it is, the most urgent first.</summary>
    private static (string Icon, (int Level, string Word) State)[] All(Body b) => new[]
    {
        b.Bleeding ? ("bleeding", (Math.Max(3, Body.Hurt(b.Health).Level), "Bleeding")) : ("health", Body.Hurt(b.Health)),
        ("pain", Body.Hurting(b.Pain)), ("fever", Body.Feverish(b.Fever)), ("fear", b.Afraid), ("breath", b.Winded),
        ("water", Body.Thirsty(b.Water)), ("food", Body.Hungry(b.Food)), ("tired", b.Drowsy), ("cold", b.Chilled), ("hot", b.Heated), ("wet", b.Soaked), ("load", b.Loaded),
    };

    /// <summary>A badoodle, the one drawn for this level if there is one (docs/ART_SPEC.md).</summary>
    private static Texture2D Badoodle(string name, int level) => Art.Picture("Badoodles/" + (ResourceLoader.Exists($"res://UI/Badoodles/{name}_{level}.png") ? $"{name}_{level}" : name));
    public static Texture2D Icon(string name) => Art.Picture("Badoodles/" + name);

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
        bool any = _hurt > 0 || Over != null || Doing != null || Asleep != null || _saidFor > 0 || All(b).Any(s => s.State.Level > 0);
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
            Line($"{(b.Who is { } who ? $"{who.FullName}, {who.Work}. " : "")}{Over}, after {Span(b.Lived)}.", mid + 42, 19, new Color(Paper, a * 0.8f));
            Line(b.WillRise ? "Enter: somebody else tries. You won't lie here long, and you have your things on you." : "Enter: somebody else tries. Your things stay where you fell.", mid + 110, 17, new Color(Bad[1], a));
            return;
        }
        if (_hurt > 0)
            for (int i = 0; i < 12; i++) DrawRect(new Rect2(Vector2.Zero, Size).Grow(-i * 9), new Color(0.75f, 0.08f, 0.05f, (float)_hurt * 0.4f * (1 - i / 12f)), false, 9);
        if (Asleep is { } rest)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.01f, 0.02f, 0.03f, 0.93f));
            var mid = Size / 2;
            DrawTextureRect(Art.Picture("Badoodles/tired"), new Rect2(mid - new Vector2(32, 96), new Vector2(64, 64)), false, Paper);
            this.Frame("bar", new Rect2(mid - new Vector2(120, 8), new Vector2(240, 16)));
            this.Frame("bar_fill", new Rect2(mid - new Vector2(117, 5), new Vector2(MathF.Max(8, 234 * rest / 100), 10)), Paper);
            Line("Asleep. Any key wakes you.", mid.Y + 46, 18, new Color(Paper, 0.8f));
            return;
        }
        var signs = All(b);
        float y = Size.Y * 0.13f;
        for (int i = 0; i < signs.Length; i++)
        {
            var (icon, (level, word)) = signs[i];
            if (level > _level[i]) _told[i] = _now + 6;       // worse: say it in words for a while
            _level[i] = level;
            if (level == 0) continue;
            float beat = level >= 3 ? 0.78f + 0.22f * (float)Math.Sin(_now * (level == 4 ? 6 : 3)) : 1;
            var c = new Color(Bad[level], beat);
            var box = new Rect2(Size.X - 66, y, 50, 50);
            this.Frame("sign", box, new Color(c * 0.9f, 0.95f));
            DrawTextureRect(Badoodle(icon, level), box.Grow(-9), false, c);
            if (level >= 3 || _now < _told[i]) Line(word, y + 32, 17, Bad[level], HorizontalAlignment.Right, 78);
            y += 55;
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
