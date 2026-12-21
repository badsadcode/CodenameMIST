using System;
using Godot;

namespace Mist;

/// <summary>
/// The camera and the pixels. The world is drawn small into its own viewport through a parallel (orthographic) camera that
/// only ever stands on whole pixels, so nothing shimmers when it moves; the part of a pixel left over is made up when the
/// picture is enlarged, so the movement is still smooth.
/// </summary>
public sealed partial class Eye : Node
{
    /// <summary>How far behind the player the camera stands (m). A parallel camera sees the same from any distance; this far, it
    /// stands above nearly every building that could be in front of it.</summary>
    public const float Back = 110f;
    public readonly SubViewport World = new() { Name = "World", OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, PositionalShadowAtlasSize = 4096 };
    public readonly Camera3D Camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Near = 0.5f, Far = 320f };
    /// <summary>Only those who are outlined, in white on nothing, as the camera sees them: the enlarging shader draws their edge.</summary>
    private readonly SubViewport _outlined = new()
    {
        Name = "Outlined", TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, PositionalShadowAtlasSize = 0, DebugDraw = Viewport.DebugDrawEnum.Unshaded,
        World3D = null,
    };
    private readonly Camera3D _second = new()
    {
        Projection = Camera3D.ProjectionType.Orthogonal, Near = 0.5f, Far = 320f, CullMask = Outlines.Layer,
        Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Disabled },
    };
    private bool _outlining, _self;
    private readonly TextureRect _screen = new() { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly ShaderMaterial _enlarge = new(), _air = new();
    private readonly Look _look;
    private float _yaw, _want, _zoom;
    private Vector3 _focus;
    private bool _placed;
    private float _leaves = 1;
    private int _style = -1;

    /// <summary>The way the camera faces along the ground, and its right.</summary>
    public Vector3 Ahead => new(-MathF.Sin(_yaw), 0, -MathF.Cos(_yaw));
    public Vector3 Right => new(MathF.Cos(_yaw), 0, -MathF.Sin(_yaw));
    public bool Free => _look.Turning == 2;
    public bool Turned => MathF.Abs(Mathf.AngleDifference(_yaw, Wanted)) < 0.002f;
    private float Step => _look.Turning == 0 ? MathF.PI / 2 : MathF.PI / 4;
    private float Wanted => Free ? _want : MathF.Round(_want / Step) * Step;

    public Eye(Look look) { _look = look; _zoom = look.Zoom; Name = "Eye"; }

    public override void _Ready()
    {
        AddChild(World);
        World.AddChild(Camera);
        Camera.Current = true;
        _outlined.World3D = World.FindWorld3D();
        AddChild(_outlined);
        _outlined.AddChild(_second);
        _second.Current = true;
        _air.Shader = GD.Load<Shader>("res://Game/Air/air.gdshader");
        _air.RenderPriority = 127;
        Camera.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(2, 2) }, MaterialOverride = _air, ExtraCullMargin = 16384, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _enlarge.Shader = GD.Load<Shader>("res://Game/Air/screen.gdshader");
        _screen.Material = _enlarge;
        _screen.Texture = World.GetTexture();
        _enlarge.SetShaderParameter("outlined", _outlined.GetTexture());
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var layer = new CanvasLayer { Layer = 0 };
        layer.AddChild(_screen);
        AddChild(layer);
    }

    /// <summary>Is anybody outlined, and are you? Without them the second picture isn't drawn at all.</summary>
    public void Outlining(bool any, bool self)
    {
        (_outlining, _self) = (any, self);
        _outlined.RenderTargetUpdateMode = any ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
    }

    /// <summary>What your figure sees and remembers, from above (Sight.cs); null: everything is shown.</summary>
    /// <param name="remembered">How bright remembered places are, 0..1.</param>
    /// <param name="high">How much of roofs and treetops shows wherever they stand: 1 outdoors, 0 indoors.</param>
    public void Sight(Texture2D? seen, Vector2 corner, float size, float remembered, float high)
    {
        _air.SetShaderParameter("sight_on", seen != null);
        if (seen == null) return;
        _air.SetShaderParameter("sight", seen);
        _air.SetShaderParameter("sight_frame", new Vector4(corner.X, corner.Y, 1 / size, remembered));
        _air.SetShaderParameter("sight_high", high);
    }

    /// <summary>One step of the turn (or, turning freely, a little of it).</summary>
    public void Turn(float way, float dt) => _want = Free ? _want + way * dt * 1.9f : Wanted + way * Step;

    /// <summary>The point at height <paramref name="y"/> under a spot on the screen (0..1 across and down).</summary>
    public Vector3 Under(Vector2 spot, float y)
    {
        var win = GetWindow().Size;
        var b = Camera.Basis;
        var p = _focus + b.Z * Back + b.X * ((spot.X - 0.5f) * _zoom * win.X / win.Y) + b.Y * ((0.5f - spot.Y) * _zoom);
        return p - b.Z * ((p.Y - y) / b.Z.Y);
    }

    /// <summary>Where a point in the world is on the screen (0..1 across and down).</summary>
    public Vector2 OnScreen(Vector3 p)
    {
        var win = GetWindow().Size;
        var d = p - _focus;
        return new Vector2(0.5f + d.Dot(Camera.Basis.X) / (_zoom * win.X / win.Y), 0.5f - d.Dot(Camera.Basis.Y) / _zoom);
    }

    /// <summary>The building the player is in: no mist in there.</summary>
    public void Indoors(Texture2D? mask, Vector4 frame)
    {
        _leaves = mask != null ? 2.6f : 1;
        if (mask != null) _air.SetShaderParameter("inside_mask", mask);
        _air.SetShaderParameter("inside_frame", frame);
    }

    public void Shift(Vector3 by) => _focus -= by;
    /// <summary>After a jump across the map: look at the player at once.</summary>
    public void Jump() => _placed = false;

    private void Style(bool high)
    {
        World.Msaa3D = high ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Disabled;
        World.PositionalShadowAtlasSize = high ? 8192 : 4096;
        RenderingServer.DirectionalShadowAtlasSetSize(high ? 8192 : 4096, false);
        var soft = high ? RenderingServer.ShadowQuality.SoftHigh : RenderingServer.ShadowQuality.SoftLow;
        RenderingServer.DirectionalSoftShadowFilterSetQuality(soft);
        RenderingServer.PositionalSoftShadowFilterSetQuality(soft);
    }

    /// <param name="ahead">How far the picture leans away from the player (aiming looks further that way).</param>
    public void Follow(Vector3 target, Vector3 ahead, Vector3 torchAt, Vector3 torchWay, bool torchOn, Vector4[] lamps, float mist, float dt)
    {
        _focus = _placed ? _focus.Lerp(target + ahead, 1 - MathF.Exp(-7 * dt)) : target;
        _placed = true;
        _yaw = Mathf.LerpAngle(_yaw, Wanted, 1 - MathF.Exp(-7 * dt));
        if (Turned) _yaw = Wanted;
        _zoom = Mathf.Lerp(_zoom, _look.Zoom, 1 - MathF.Exp(-8 * dt));

        if (_style != _look.Style) Style((_style = _look.Style) == 1);
        bool high = _style == 1;
        var win = GetWindow().Size;
        int h = high ? Math.Max(16, win.Y) : (int)_look.Pixels, w = Math.Max(16, (int)MathF.Round(h * win.X / (float)Math.Max(1, win.Y)));
        if (World.Size != new Vector2I(w + 2, h + 2)) World.Size = new Vector2I(w + 2, h + 2);      // a spare pixel all round
        if (_outlined.Size != World.Size) _outlined.Size = World.Size;
        float unit = _zoom / h;
        Camera.Size = unit * (h + 2);
        var basis = Basis.FromEuler(new Vector3(-Mathf.DegToRad(_look.Tilt), _yaw, 0));
        var at = _focus + basis.Z * Back;
        float a = at.Dot(basis.X) / unit, b = at.Dot(basis.Y) / unit, ra = high ? a : MathF.Round(a), rb = high ? b : MathF.Round(b);
        Camera.Transform = new Transform3D(basis, at + basis.X * ((ra - a) * unit) + basis.Y * ((rb - b) * unit));
        (_second.Transform, _second.Size) = (Camera.Transform, Camera.Size);
        _enlarge.SetShaderParameter("outlining", _outlining);
        var self = target + Vector3.Up * 0.9f - Camera.Position;
        _enlarge.SetShaderParameter("self", _self ? new Vector4(self.Dot(basis.X) / unit + (w + 2) / 2f, (h + 2) / 2f - self.Dot(basis.Y) / unit, 0.75f / unit, 1.25f / unit) : Vector4.Zero);

        var m = _look.Mood;
        _enlarge.SetShaderParameter("seen", new Vector2(w, h));
        _enlarge.SetShaderParameter("rest", new Vector2(a - ra, rb - b));
        _enlarge.SetShaderParameter("shadows", V(m.Shadows)); _enlarge.SetShaderParameter("lights", V(m.Lights)); _enlarge.SetShaderParameter("lift", V(m.Lift));
        _enlarge.SetShaderParameter("saturation", m.Saturation * _look.Saturation);
        _enlarge.SetShaderParameter("contrast", m.Contrast);
        _enlarge.SetShaderParameter("steps", high || _look.Colours >= 40 ? 0f : _look.Colours);
        _enlarge.SetShaderParameter("whole", high);
        _air.SetShaderParameter("mist", _look.Haze * mist);
        _air.SetShaderParameter("mist_colour", V(m.Haze) * Mathf.Lerp(0.75f, 0.05f, _look.Darkness));
        _air.SetShaderParameter("torch_colour", V(m.Torch) * (torchOn ? 0.42f * _look.Torch : 0));
        _air.SetShaderParameter("torch_at", torchAt); _air.SetShaderParameter("torch_way", torchWay);
        _air.SetShaderParameter("lamps", lamps); _air.SetShaderParameter("lamp_colour", V(m.Lamp) * 0.34f);
        _air.SetShaderParameter("focus", target);
        _air.SetShaderParameter("lines", _look.Lines);
        _air.SetShaderParameter("outline", high ? 0f : _look.Outline);
        RenderingServer.GlobalShaderParameterSet("cut_focus", new Vector4(target.X, target.Y, target.Z, _leaves));
        RenderingServer.GlobalShaderParameterSet("cut_view", new Vector4(-basis.Z.X, -basis.Z.Y, -basis.Z.Z, 0));
    }

    private static Vector3 V(Color c) => new(c.R, c.G, c.B);
}
