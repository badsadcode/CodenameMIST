using System;
using Godot;

namespace Mist;

/// <summary>One colour mood: the lights in the world, the mist, and the grade laid over the finished picture.</summary>
public sealed record Mood(string Name, Color Ambient, Color Moon, Color Torch, Color Lamp, Color Haze,
    Color Shadows, Color Lights, Color Lift, float Saturation, float Contrast)
{
    public static readonly Mood[] All =
    {
        new("Green", new(0.42f, 0.52f, 0.52f), new(0.66f, 0.84f, 0.86f), new(1f, 0.90f, 0.68f), new(1f, 0.66f, 0.30f), new(0.40f, 0.48f, 0.42f),
            new(0.90f, 1.04f, 0.98f), new(1.05f, 1.02f, 0.90f), new(0.012f, 0.026f, 0.026f), 0.92f, 1.04f),
        new("Cold", new(0.36f, 0.46f, 0.62f), new(0.62f, 0.78f, 1f), new(1f, 0.96f, 0.86f), new(0.86f, 0.92f, 1f), new(0.46f, 0.56f, 0.64f),
            new(0.84f, 0.96f, 1.16f), new(1f, 1.01f, 1.02f), new(0.010f, 0.022f, 0.042f), 0.82f, 1.05f),
        new("Wrong", new(0.58f, 0.34f, 0.32f), new(1f, 0.46f, 0.34f), new(1f, 0.86f, 0.66f), new(1f, 0.34f, 0.18f), new(0.50f, 0.22f, 0.16f),
            new(1.16f, 0.84f, 0.84f), new(1.08f, 0.98f, 0.84f), new(0.040f, 0.010f, 0.014f), 1.05f, 1.10f),
        new("Plain", new(0.46f, 0.50f, 0.56f), new(0.80f, 0.88f, 1f), new(1f, 0.95f, 0.84f), new(1f, 0.80f, 0.52f), new(0.48f, 0.52f, 0.52f),
            Colors.White, Colors.White, Colors.Black, 1f, 1f),
    };
}

/// <summary>Everything the look menu changes. Saved in user://look.cfg.</summary>
public sealed class Look
{
    public const string FilePath = "user://look.cfg";
    public int Air;
    public float Pixels = 360, Darkness = 0.8f, Haze = 0.45f, Torch = 1f, Outline = 0.55f, Colours = 20, Saturation = 1f, Zoom = 18, Tilt = 52, Volume = 0.8f;
    /// <summary>0: the camera settles on quarter turns, 1: on eighths, 2: it turns freely.</summary>
    public int Turning;
    /// <summary>0: the small picture with hard pixels; 1: high fidelity, the whole window with everything turned up.</summary>
    public int Style;
    /// <summary>Lines round things, in pixels: 0 dark, 1 dark and light, 2 as in Leo Peltola's demo.</summary>
    public int Lines;
    /// <summary>0: mist is weather, it comes and goes; 1: never; 2: now. <see cref="Haze"/> is how thick it gets.</summary>
    public int Mist;
    /// <summary>Walls between the camera and you indoors: 0 they stand low, as in Project Zomboid, 1 they open round you.</summary>
    public int Walls;
    /// <summary>Buildings that would hide you: 0 they open, 1 only while you're indoors.</summary>
    public int Houses;
    /// <summary>Eyes in the dark (Tom isn't sure about them): 0 off, 1 on.</summary>
    public int Eyes;
    /// <summary>The test of Roadworks: 0 its roads, where we have them; 1 the old ones everywhere.</summary>
    public int Roads;

    public Mood Mood => Mood.All[Mathf.PosMod(Air, Mood.All.Length)];

    public static Look Load()
    {
        var l = new Look();
        var f = new ConfigFile();
        if (f.Load(FilePath) != Error.Ok) return l;
        float G(string k, float or) => f.GetValue("look", k, or).AsSingle();
        l.Air = (int)G("air", l.Air); l.Turning = (int)G("turning", l.Turning); l.Mist = (int)G("mist_when", l.Mist); l.Eyes = (int)G("eyes", l.Eyes); l.Style = (int)G("style", l.Style); l.Walls = (int)G("walls", l.Walls); l.Lines = (int)G("lines", l.Lines); l.Roads = (int)G("roads", l.Roads); l.Houses = (int)G("houses", l.Houses);
        l.Pixels = G("pixels", l.Pixels); l.Darkness = G("darkness", l.Darkness); l.Haze = G("mist", l.Haze); l.Torch = G("torch", l.Torch);
        l.Outline = G("outline", l.Outline); l.Colours = G("colours", l.Colours); l.Saturation = G("saturation", l.Saturation);
        l.Zoom = G("zoom", l.Zoom); l.Tilt = G("tilt", l.Tilt); l.Volume = G("volume", l.Volume);
        return l;
    }

    /// <summary>The self-test changes the look but must not overwrite the player's.</summary>
    public bool Keep = true;

    public void Save()
    {
        if (!Keep) return;
        var f = new ConfigFile();
        foreach (var (k, v) in new (string, float)[] { ("air", Air), ("turning", Turning), ("mist_when", Mist), ("eyes", Eyes), ("style", Style), ("walls", Walls), ("lines", Lines), ("roads", Roads), ("houses", Houses), ("pixels", Pixels), ("darkness", Darkness), ("mist", Haze),
                     ("torch", Torch), ("outline", Outline), ("colours", Colours), ("saturation", Saturation), ("zoom", Zoom), ("tilt", Tilt), ("volume", Volume) })
            f.SetValue("look", k, v);
        f.Save(FilePath);
    }

    public void Reset()
    {
        var d = new Look();
        (Air, Turning, Mist, Eyes, Roads, Style, Walls, Lines, Pixels, Darkness, Haze, Torch, Outline, Colours, Saturation, Zoom, Tilt)
            = (d.Air, d.Turning, d.Mist, d.Eyes, d.Roads, d.Style, d.Walls, d.Lines, d.Pixels, d.Darkness, d.Haze, d.Torch, d.Outline, d.Colours, d.Saturation, d.Zoom, d.Tilt);
        Houses = d.Houses;
        Save();
    }
}

/// <summary>The menu (Tab): every control acts at once on the running picture.</summary>
public sealed partial class LookMenu : PanelContainer
{
    private static readonly float[] Heights = { 240, 300, 360, 450, 540 };
    private readonly Look _look;
    private readonly VBoxContainer _rows = new();

    public LookMenu(Look look) { _look = look; }

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        OffsetLeft = -404; OffsetRight = -24; OffsetTop = 24;
        CustomMinimumSize = new Vector2(380, 0);
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.07f, 0.06f, 0.92f), ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 18, ContentMarginBottom = 18,
        });
        _rows.AddThemeConstantOverride("separation", 4);
        AddChild(_rows);
        Fill();
    }

    public void Toggle() { Visible = !Visible; if (Visible) Fill(); }

    private void Fill()
    {
        foreach (var c in _rows.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        Choice("Style", new[] { "Pixels", "High fidelity" }, _look.Style, i => { _look.Style = i; Callable.From(Fill).CallDeferred(); });
        Choice("The air", Array.ConvertAll(Mood.All, m => m.Name), _look.Air, i => _look.Air = i);
        Choice("Camera turns", new[] { "90°", "45°", "Freely" }, _look.Turning, i => _look.Turning = i);
        if (_look.Style == 0) Choice("Picture height, pixels", Array.ConvertAll(Heights, h => h.ToString("0")), Array.IndexOf(Heights, _look.Pixels), i => _look.Pixels = Heights[i]);
        Choice("Walls indoors", new[] { "Low in front of you", "Open round you" }, _look.Walls, i => _look.Walls = i);
        Choice("Buildings that hide you", new[] { "Open", "Open only from indoors" }, _look.Houses, i => _look.Houses = i);
        Choice("Mist", new[] { "Now and then", "Never", "Now" }, _look.Mist, i => _look.Mist = i);
        Choice("Eyes in the dark", new[] { "Off", "On" }, _look.Eyes, i => _look.Eyes = i);
        Choice("Roads (a test; loads again)", new[] { "New", "Old" }, _look.Roads, i => _look.Roads = i);
        Slide("Sound", 0, 1, 0.01f, _look.Volume, v => _look.Volume = v);
        Slide("Darkness", 0, 1, 0.01f, _look.Darkness, v => _look.Darkness = v);
        Slide("How thick mist gets", 0, 1, 0.01f, _look.Haze, v => _look.Haze = v);
        Slide("Torch", 0.2f, 2.5f, 0.05f, _look.Torch, v => _look.Torch = v);
        if (_look.Style == 0) Choice("Lines", new[] { "Dark", "Dark and light", "Peltola" }, _look.Lines, i => _look.Lines = i);
        if (_look.Style == 0) Slide("Outlines", 0, 1, 0.01f, _look.Outline, v => _look.Outline = v);
        if (_look.Style == 0) Slide("Colour steps (right end: smooth)", 5, 40, 1, _look.Colours, v => _look.Colours = v);
        Slide("Colour strength", 0, 2, 0.05f, _look.Saturation, v => _look.Saturation = v);
        Slide("Distance (also the wheel)", 14, 46, 1, _look.Zoom, v => _look.Zoom = v);
        Slide("Camera tilt", 35, 75, 1, _look.Tilt, v => _look.Tilt = v);
        var reset = new Button { Text = "Back to how it was", FocusMode = FocusModeEnum.None };
        reset.Pressed += () => { _look.Reset(); Callable.From(Fill).CallDeferred(); };
        _rows.AddChild(reset);
    }

    private void Choice(string name, string[] options, int at, Action<int> set)
    {
        _rows.AddChild(new Label { Text = name });
        var row = new HBoxContainer();
        var group = new ButtonGroup();
        for (int i = 0; i < options.Length; i++)
        {
            int k = i;
            var b = new Button { Text = options[i], ToggleMode = true, ButtonGroup = group, ButtonPressed = i == at, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
            b.Pressed += () => { set(k); _look.Save(); };
            row.AddChild(b);
        }
        _rows.AddChild(row);
    }

    private void Slide(string name, float min, float max, float step, float at, Action<float> set)
    {
        _rows.AddChild(new Label { Text = name });
        var s = new HSlider { MinValue = min, MaxValue = max, Step = step, Value = at, CustomMinimumSize = new Vector2(0, 20), FocusMode = FocusModeEnum.None };
        s.ValueChanged += v => set((float)v);
        s.DragEnded += _ => _look.Save();
        _rows.AddChild(s);
    }
}
