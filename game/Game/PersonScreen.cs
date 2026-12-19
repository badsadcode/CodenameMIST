using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Mist;

/// <summary>Before a life: who are you? A job in the middle, good and bad traits at the right, the face and the name at the left.
/// Good traits cost points, bad ones give them; with less than none you can't begin.</summary>
public sealed partial class PersonScreen : Control
{
    private static readonly Color Paper = new(0.90f, 0.93f, 0.84f), Accent = new(0.85f, 0.95f, 0.48f), Red = new(0.96f, 0.36f, 0.24f);
    private const float Wide = 1260, High = 780, Row = 29;
    private readonly Action<Person> _begin;
    private readonly Random _dice;
    private readonly SubViewport _room = new() { OwnWorld3D = true, TransparentBg = true, Size = new Vector2I(260, 440), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Msaa3D = Viewport.Msaa.Msaa4X };
    private Node3D? _model;
    private Vector2 _mouse;
    private bool _down;

    public Person Who { get; private set; }

    public PersonScreen(Action<Person> begin, int? seed = null) { _begin = begin; _dice = seed is { } s ? new Random(s) : new Random(); Who = new Person(_dice.Next(1, int.MaxValue), "none", new()); Name = "Person"; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddChild(_room);
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 2.15f, Position = new Vector3(-1.1f, 1.3f, -3) };
        _room.AddChild(camera);
        camera.LookAt(new Vector3(0, 0.95f, 0), Vector3.Up);
        _room.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, 205, 0), LightEnergy = 1.0f });
        _room.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.75f, 0.8f, 0.78f), AmbientLightEnergy = 0.45f } });
    }

    public void Ask()
    {
        Who = new Person(_dice.Next(1, int.MaxValue), "none", new());
        Visible = true;
        _room.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        Dress();
    }

    private void Dress()
    {
        if (_model != null) { _room.RemoveChild(_model); _model.QueueFree(); }
        _model = new Node3D();
        _room.AddChild(_model);
        Person.Look(Who.Seed).Build(_model);
    }

    private void Change(Person to) { bool face = to.Seed != Who.Seed; Who = to; if (face) Dress(); QueueRedraw(); }

    public void Begin()
    {
        if (!Visible || !Who.Fits) return;
        Visible = false;
        _room.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        _begin(Who);
    }

    public override void _Process(double delta) { if (Visible) QueueRedraw(); }

    // ---- what is where -----------------------------------------------------------------------------------------------------------------

    private Vector2 Corner => new((Size.X - Wide) / 2, MathF.Max(10, (Size.Y - High) / 2));

    private IEnumerable<(string Id, Rect2 At)> Places()
    {
        var o = Corner;
        yield return ("face", new Rect2(o + new Vector2(30, 590), new Vector2(240, 38)));
        yield return ("anybody", new Rect2(o + new Vector2(30, 636), new Vector2(240, 38)));
        yield return ("begin", new Rect2(o + new Vector2(Wide - 270, High - 66), new Vector2(240, 42)));
        for (int i = 0; i < Person.Jobs.Length; i++) yield return ("job:" + Person.Jobs[i].Id, new Rect2(o + new Vector2(300, 104 + i * 40), new Vector2(300, 38)));
        int good = 0, bad = 0;
        foreach (var t in Person.AllTraits)
            yield return ("trait:" + t.Id, new Rect2(o + new Vector2(t.Good ? 630 : 935, 104 + (t.Good ? good++ : bad++) * Row), new Vector2(295, Row - 2)));
    }
    private string? Under => Places().FirstOrDefault(p => p.At.HasPoint(_mouse)).Id;
    /// <summary>The middle of something to click, for the self-test's mouse.</summary>
    public Vector2 Middle(string id) => Places().First(p => p.Id == id).At.GetCenter();

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouse m) _mouse = m.Position;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
        {
            _down = b.Pressed;
            if (b.Pressed && Under is { } at)
            {
                if (at == "begin") Begin();
                else if (at == "face") Change(Who with { Seed = _dice.Next(1, int.MaxValue) });
                else if (at == "anybody") Change(Person.Anybody(_dice));
                else if (at.StartsWith("job:")) Change(Who with { Job = at[4..] });
                else Change(Who.Switch(at[6..]));
            }
        }
        AcceptEvent();
    }

    // ---- drawing -------------------------------------------------------------------------------------------------------------------------

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        void Write(Vector2 at, string s, int size, Color c, float wide = -1, HorizontalAlignment how = HorizontalAlignment.Left) => DrawString(font, at, s, how, wide, size, c);
        static string Signed(int n) => n > 0 ? "+" + n : n.ToString();
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.01f, 0.02f, 0.015f, 0.82f));
        var o = Corner; string? under = Under;
        this.Frame("panel", new Rect2(o, new Vector2(Wide, High)));
        Write(o + new Vector2(30, 50), "Who were you?", 26, Paper);
        Write(o + new Vector2(300, 88), "What you did", 16, new Color(Paper, 0.6f)); Write(o + new Vector2(630, 88), "What helps", 16, new Color(Paper, 0.6f)); Write(o + new Vector2(935, 88), "What doesn't", 16, new Color(Paper, 0.6f));
        this.Frame("slot", new Rect2(o + new Vector2(30, 80), new Vector2(240, 440)));
        DrawTextureRect(_room.GetTexture(), new Rect2(o + new Vector2(20, 80), new Vector2(260, 440)), false);
        Write(o + new Vector2(30, 552), Who.FullName, 20, Paper, 240, HorizontalAlignment.Center);
        Write(o + new Vector2(30, 574), Who.Work, 15, new Color(Paper, 0.65f), 240, HorizontalAlignment.Center);

        foreach (var (id, r) in Places())
        {
            bool over = id == under;
            if (id is "face" or "anybody" or "begin")
            {
                bool can = id != "begin" || Who.Fits;
                this.Frame(!can ? "button_down" : over ? _down ? "button_down" : "button_over" : "button", r);
                Write(r.Position + new Vector2(0, r.Size.Y / 2 + 6), id switch { "face" => "Another face", "anybody" => "Surprise me", _ => "Begin" }, 17, !can ? new Color(Paper, 0.35f) : over ? Accent : Paper, r.Size.X, HorizontalAlignment.Center);
            }
            else if (id.StartsWith("job:"))
            {
                var j = Person.Jobs.First(x => x.Id == id[4..]);
                bool on = j.Id == Who.Job;
                this.Frame(on ? "tab_on" : "tab", r);
                Write(r.Position + new Vector2(14, 24), j.Name, 16, on || over ? Accent : Paper);
                Write(r.Position + new Vector2(0, 24), Signed(j.Points), 15, new Color(Paper, 0.7f), r.Size.X - 14, HorizontalAlignment.Right);
            }
            else
            {
                var t = Person.AllTraits.First(x => x.Id == id[6..]);
                bool on = Who.Traits.Contains(t.Id);
                if (on || over) DrawRect(r, on ? new Color(Accent, 0.16f) : new Color(1, 1, 1, 0.05f));
                if (on) DrawRect(r, new Color(Accent, 0.7f), false, 1);
                Write(r.Position + new Vector2(10, 19), t.Name, 15, on ? Accent : Paper);
                Write(r.Position + new Vector2(0, 19), Signed(t.Points), 14, t.Good ? new Color(0.98f, 0.7f, 0.45f) : new Color(0.7f, 0.9f, 0.6f), r.Size.X - 10, HorizontalAlignment.Right);
            }
        }

        // what the thing under the mouse means, else what you have become
        string about = under == null ? "" : under.StartsWith("job:") ? About(Person.Jobs.First(x => x.Id == under[4..])) : under.StartsWith("trait:") ? Person.AllTraits.First(x => x.Id == under[6..]) is var h ? $"{h.Name}: {h.Does}." : "" : "";
        if (about == "") about = About(Who.Did);
        Write(o + new Vector2(300, High - 74), about, 15, Paper, 660);
        Write(o + new Vector2(300, High - 36), Who.Left >= 0 ? $"Points left: {Who.Left}" : $"{-Who.Left} points too many. Take something bad, or less that's good.", 19, Who.Left >= 0 ? Accent : Red);
    }

    private static string About(Job j)
    {
        string knows = string.Join(", ", j.Knows.Select(k => $"{Skills.Name(k.Of).ToLowerInvariant()} +{k.Levels}").Append(j.Does).Where(x => x != ""));
        return $"{j.Name}: {(knows == "" ? "nothing special, but more points to spend" : knows)}.";
    }
}
