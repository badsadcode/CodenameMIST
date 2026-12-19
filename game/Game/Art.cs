using System.Collections.Generic;
using Godot;

namespace Mist;

/// <summary>The interface's pictures (UI/, by Spark; docs/ART_SPEC.md says what is what): frames that stretch between their corners,
/// and whole pictures. Loaded once, when first asked for.</summary>
public static class Art
{
    private static readonly Dictionary<string, StyleBoxTexture> Frames = new();
    private static readonly Dictionary<string, Texture2D> Pictures = new();

    public static Texture2D Picture(string path) => Pictures.TryGetValue(path, out var t) ? t : Pictures[path] = ResourceLoader.Load<Texture2D>($"res://UI/{path}.png");

    /// <summary>The pixels at each edge of a frame that don't stretch.</summary>
    private static int Corner(string name) => name switch { "panel" => 24, "bar" or "bar_fill" => 4, "sign" => 12, "slot" or "slot_over" => 18, _ => 16 };

    public static void Frame(this CanvasItem on, string name, Rect2 at, Color? tint = null)
    {
        if (!Frames.TryGetValue(name, out var box))
        {
            box = Frames[name] = new StyleBoxTexture { Texture = Picture("Frames/" + name) };
            box.SetTextureMarginAll(Corner(name));
        }
        var c = tint ?? Colors.White;
        if (box.ModulateColor != c) box.ModulateColor = c;
        on.DrawStyleBox(box, at);
    }
}
