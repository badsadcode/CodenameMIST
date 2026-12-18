using System;
using System.Linq;
using BalticDrive.OnFoot;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>You: walks relative to the camera, looks where the mouse points, holds the torch.</summary>
public sealed partial class Figure : CharacterBody3D
{
    /// <summary>The figure's own render layer: the torch in its hand neither lights it nor is blocked by it.</summary>
    private const uint Own = 1u << 18;
    public const float Walk = 3.0f, Run = 6.2f;
    public readonly SpotLight3D Torch = new()
    {
        SpotRange = 34, SpotAngle = 27, SpotAngleAttenuation = 0.6f, SpotAttenuation = 0.6f, ShadowEnabled = true, ShadowBias = 0.04f,
        ShadowBlur = 0.6f, LightSpecular = 0.3f, LightCullMask = ~Own, ShadowCasterMask = ~Own,
    };
    private readonly OmniLight3D _near = new() { OmniRange = 6.5f, OmniAttenuation = 0.9f, LightSpecular = 0, Position = new Vector3(0, 2.4f, 0) };
    /// <summary>Lights only the figure, so that it stands out from the ground.</summary>
    private readonly OmniLight3D _self = new() { OmniRange = 5, OmniAttenuation = 0.5f, LightSpecular = 0, LightCullMask = Own, Position = new Vector3(0, 3.2f, 0) };
    private readonly Node3D _model = new();
    private AnimationTree? _tree;
    public bool TorchOn = true, Frozen = true, Hurry;
    /// <summary>Where to go (along the ground, up to length 1), and the point to look at.</summary>
    public Vector3 Go, LookAtPoint;

    public override void _Ready()
    {
        Name = "Figure";
        CollisionLayer = Bodies.Characters;
        CollisionMask = Bodies.Ground | Bodies.Roads | Bodies.Buildings | Bodies.Props;
        FloorSnapLength = 0.45f; FloorMaxAngle = Mathf.DegToRad(52);
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.75f }, Position = new Vector3(0, 0.875f, 0) });
        AddChild(_model);
        (_, _tree) = PlayerLook.Default().Build(_model);
        foreach (var m in _model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>()) m.Layers = Own;
        Torch.Position = new Vector3(0.22f, 1.35f, -0.36f);
        Torch.RotationDegrees = new Vector3(-12, 0, 0);
        AddChild(Torch);
        AddChild(_near);
        AddChild(_self);
    }

    public Vector3 Facing => -GlobalBasis.Z;

    public void Light(Look look)
    {
        var m = look.Mood;
        Torch.Visible = TorchOn;
        Torch.LightColor = m.Torch; Torch.LightEnergy = 16f * look.Torch;
        _near.LightColor = m.Ambient.Lerp(Colors.White, 0.3f); _near.LightEnergy = 0.45f;
        _self.LightColor = m.Torch.Lerp(Colors.White, 0.5f); _self.LightEnergy = 1.1f;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Frozen) return;
        float dt = (float)delta;
        var want = Go.LimitLength(1) * (Hurry ? Run : Walk);
        var flat = new Vector3(Velocity.X, 0, Velocity.Z).MoveToward(want, 26 * dt);
        Velocity = new Vector3(flat.X, IsOnFloor() ? -0.5f : Velocity.Y - 18 * dt, flat.Z);
        MoveAndSlide();
        var to = LookAtPoint - GlobalPosition;
        if (to.X * to.X + to.Z * to.Z > 0.25f)
            Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, MathF.Atan2(-to.X, -to.Z), 1 - MathF.Exp(-14 * dt)), 0);
        if (_tree == null) return;
        var v = GlobalBasis.Inverse() * new Vector3(GetRealVelocity().X, 0, GetRealVelocity().Z);
        CharacterRig.Animate(_tree, new Vector2(v.X, -v.Z), 0, 0);
    }
}
