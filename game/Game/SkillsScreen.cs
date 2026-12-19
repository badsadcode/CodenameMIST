using System;
using System.Linq;
using BalticDrive.Items;
using Godot;

namespace Mist;

/// <summary>What you can do (K): each skill's level, how far the next one is, what it does for you, and the book that helps.</summary>
public sealed partial class SkillsScreen : Control
{
    private static readonly Color Paper = new(0.90f, 0.93f, 0.84f), Accent = new(0.85f, 0.95f, 0.48f);
    private const float Row = 50, Wide = 780;
    private readonly Func<Body> _you;

    public SkillsScreen(Func<Body> you) { _you = you; Name = "Skills"; }
    public override void _Ready() { SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); MouseFilter = MouseFilterEnum.Ignore; Visible = false; }
    public override void _Process(double delta) { if (Visible) QueueRedraw(); }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.K or Key.Escape }) return;
        Visible = false;
        GetViewport().SetInputAsHandled();
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        var k = _you().Can;
        var box = new Rect2((Size.X - Wide) / 2, MathF.Max(20, Size.Y * 0.44f - 310), Wide, 112 + Skills.All.Length * Row);
        this.Frame("panel", box);
        DrawString(font, box.Position + new Vector2(24, 42), _you().Who is { } who ? $"{who.FullName}, {who.Work}" : "What you can do", HorizontalAlignment.Left, -1, 22, Paper);
        DrawString(font, box.Position + new Vector2(0, 42), "You learn by doing. Books make it quicker.", HorizontalAlignment.Right, Wide - 24, 15, new Color(Paper, 0.65f));
        if (_you().Who is { Traits.Count: > 0 } p) DrawString(font, box.Position + new Vector2(24, box.Size.Y - 22), string.Join(", ", p.Are.Select(t => t.Name)), HorizontalAlignment.Left, Wide - 48, 15, new Color(Paper, 0.8f));
        for (int i = 0; i < Skills.All.Length; i++)
        {
            var s = Skills.All[i];
            var at = box.Position + new Vector2(24, 66 + i * Row);
            int level = k.Level(s);
            DrawString(font, at + new Vector2(0, 24), Skills.Name(s), HorizontalAlignment.Left, -1, 17, Paper);
            for (int n = 0; n < Skills.Most; n++)
            {
                var pip = new Rect2(at + new Vector2(150 + n * 22, 10), new Vector2(18, 18));
                DrawRect(pip, n < level ? Accent : new Color(0.10f, 0.14f, 0.12f));
                if (n == level) DrawRect(new Rect2(pip.Position, new Vector2(pip.Size.X * k.Part(s), pip.Size.Y)), new Color(Accent, 0.45f));
                DrawRect(pip, new Color(0.24f, 0.32f, 0.27f), false, 1);
            }
            DrawString(font, at + new Vector2(384, 24), k.Does(s), HorizontalAlignment.Left, Wide - 420, 15, level > 0 ? Paper : new Color(Paper, 0.55f));
            if (k.Book(s) is { } book) DrawString(font, at + new Vector2(150, 42), $"Quicker, thanks to \"{Title(book)}\"", HorizontalAlignment.Left, Wide - 180, 13, Accent);
        }
    }

    /// <summary>A book's name without what it's about.</summary>
    private static string Title(string id) => (ItemDb.Get(id)?.Name ?? id).Split(" (")[0];
}
