using System;
using System.Linq;
using BalticDrive.OnFoot;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// You. Moves the way Project Zomboid does: you walk where you head and look where you walk; holding aim turns you to the
/// mouse, and then you step slowly forwards, backwards and sideways. Starting, stopping and turning take a moment.
/// </summary>
public sealed partial class Figure : CharacterBody3D
{
    /// <summary>The figure's own render layer: the torch in its hand neither lights it nor is blocked by it.</summary>
    private const uint Own = 1u << 18;
    /// <summary>Metres a second. Aiming: forwards; backwards and sideways are slower.</summary>
    public const float Walk = 1.8f, Jog = 4.2f, Sprint = 6.4f, Sneak = 1.2f, AimWalk = 1.5f;
    /// <summary>The highest thing the figure steps onto without slowing: kerbs, stairs, low walls.</summary>
    private const float StepUp = 0.4f;

    public readonly SpotLight3D Torch = new()
    {
        SpotRange = 34, SpotAngle = 27, SpotAngleAttenuation = 0.6f, SpotAttenuation = 0.6f, ShadowEnabled = true, ShadowBias = 0.04f,
        ShadowBlur = 0.6f, LightSpecular = 0.3f, LightCullMask = ~Own, ShadowCasterMask = ~Own,
    };
    private readonly OmniLight3D _near = new() { OmniRange = 6.5f, OmniAttenuation = 0.9f, LightSpecular = 0, ShadowCasterMask = ~Own, Position = new Vector3(0, 2.1f, 0) };
    /// <summary>Lights only the figure, so that it stands out from the ground.</summary>
    private readonly OmniLight3D _self = new() { OmniRange = 5, OmniAttenuation = 0.5f, LightSpecular = 0, LightCullMask = Own, Position = new Vector3(0, 3.2f, 0) };
    /// <summary>Holds the body and the torch; glides up and down where the figure itself steps.</summary>
    private readonly Node3D _smooth = new();
    private readonly Node3D _model = new();
    private Skeleton3D? _skeleton;
    private AnimationTree? _tree;
    private float _crouch, _lastY, _fall;
    private bool _standing = true;
    private Vector3 _moved;

    // a climb under way: from here, over this height, to there
    private Vector3 _from, _to;
    private float _climbAt, _climbFor, _lift, _settle;
    private Over _over;

    public enum Over { Nothing, Hurdle, Vault, Climb }

    public bool TorchOn = true, Frozen = true;
    /// <summary>What the player is holding down.</summary>
    public bool Aiming, Jogging, Sprinting, Sneaking;
    /// <summary>How much of the usual pace is left (1: all), and whether there's breath for a sprint.</summary>
    public float Strength = 1;
    public bool CanSprint = true;
    /// <summary>Hands full (eating): walking pace only.</summary>
    public bool Busy;
    /// <summary>Lying where you fell.</summary>
    public bool Down { get; private set; }
    /// <summary>Where to go (along the ground, up to length 1), and the point to aim at.</summary>
    public Vector3 Go, LookAtPoint;

    /// <summary>In a building that is open (its rooms light and hold you).</summary>
    public bool Indoors;

    /// <summary>In an open building or at its street door: the solid outside of buildings doesn't count, their rooms and
    /// steps do.</summary>
    public bool Through
    {
        get => _through;
        set { _through = value; CollisionMask = Bodies.Ground | Bodies.Roads | Bodies.Props | Bodies.Interior | (value ? 0 : Bodies.Buildings); }
    }
    private bool _through;

    /// <summary>How fast the figure really moved in the last tick.</summary>
    public Vector3 Moved => _moved;
    /// <summary>Why the last climb was refused, for the self-test.</summary>
    public string WhyNot { get; private set; } = "";
    public bool Climbing => _over != Over.Nothing;
    /// <summary>The layer of what it last bumped into (0: nothing), for the self-test.</summary>
    public uint Against { get; private set; }

    public Vector3 Facing => -GlobalBasis.Z;
    /// <summary>Where the figure is drawn: its place without the jolt of a step.</summary>
    public Vector3 Seen => _smooth.GlobalPosition;

    public override void _Ready()
    {
        Name = "Figure";
        CollisionLayer = Bodies.Characters;
        Through = false;      // (the rooms count outside too: the steps up to a street door are theirs)
        // The body hangs above the ground and only bumps into walls; Stand() measures the ground under the feet. A capsule
        // standing on the ground caught on kerbs (its round end met a 12 cm edge at 53 degrees, which counts as a wall), and a
        // SeparationRayShape3D for feet stalled on flat road where surfaces overlap.
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.28f, Height = 1.75f - StepUp }, Position = new Vector3(0, StepUp + (1.75f - StepUp) / 2, 0) });
        AddChild(_smooth);
        _smooth.AddChild(_model);
        (_skeleton, _tree) = PlayerLook.Default().Build(_model);
        FreeArms();
        foreach (var m in _model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>()) m.Layers = Own;
        Torch.Position = new Vector3(0.22f, 1.35f, -0.36f);
        Torch.RotationDegrees = new Vector3(-12, 0, 0);
        _smooth.AddChild(Torch);
        _smooth.AddChild(_near);
        _smooth.AddChild(_self);
        _lastY = Position.Y;
    }

    public void Light(Look look)
    {
        var m = look.Mood;
        Torch.Visible = TorchOn;
        Torch.LightColor = m.Torch; Torch.LightEnergy = (Indoors ? 8f : 16f) * look.Torch;
        Torch.SpotAngle = Indoors ? 38 : 27;
        _near.LightColor = m.Ambient.Lerp(Colors.White, 0.3f); _near.LightEnergy = Indoors ? 1.5f : 0.45f;
        _near.ShadowEnabled = Indoors;       // lights your room, not the neighbours'
        _self.LightColor = m.Torch.Lerp(Colors.White, 0.5f); _self.LightEnergy = 1.1f;
    }

    /// <summary>How fast the figure wants to go towards <paramref name="way"/> (length 1) as it stands now.</summary>
    private float Pace(Vector3 way)
    {
        if (Aiming) return Strength * (Sneaking ? Sneak : AimWalk) * Mathf.Lerp(0.75f, 1f, Mathf.Clamp(way.Dot(Facing), 0, 1));
        return Strength * (Sneaking ? Sneak : Busy ? Walk : Sprinting && CanSprint ? Sprint : Jogging || Sprinting ? Jog : Walk);
    }

    /// <summary>Moves, sliding along walls with only the part of the speed that runs along them. (Godot's MoveAndSlide gives the
    /// whole speed to the slide: pushing nearly straight at a wall sent the figure along it at full pace.)</summary>
    private Vector3 Slide(Vector3 speed, float dt)
    {
        Against = 0;
        var left = speed * dt;
        for (int i = 0; i < 4 && left.LengthSquared() > 1e-8f; i++)
        {
            var hit = MoveAndCollide(left);
            if (hit == null) break;
            Against = hit.GetCollider() is CollisionObject3D o ? o.CollisionLayer : 0;
            var wall = hit.GetNormal() with { Y = 0 };
            if (wall.LengthSquared() < 0.01f) break;
            wall = wall.Normalized();
            left = (hit.GetRemainder() with { Y = 0 }).Slide(wall);
            if (speed.Dot(wall) < 0) speed = speed.Slide(wall);
            if (left.Dot(speed) < 0) break;      // a corner
        }
        return speed;
    }

    // ---- over fences -------------------------------------------------------------------------------------------------

    /// <summary>The highest fence vaulted with a hand on it, and the highest one climbed (m).</summary>
    public const float VaultUpTo = 1.25f, ClimbUpTo = 2.7f;

    /// <summary>Goes over what stands that way if it is thin, not too high, and there is ground to land on behind it. On the
    /// run (<paramref name="running"/>) only low things count, and only just before they are reached.</summary>
    public bool TryClimb(Vector3 way, bool running = false)
    {
        if (Frozen || Down || Climbing || !_standing || Through) return false;
        var space = GetWorld3D().DirectSpaceState;
        var at = GlobalPosition;
        way = (way with { Y = 0 }).Normalized();
        bool Blocked(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal)
        {
            using var q = PhysicsRayQueryParameters3D.Create(from, to, Bodies.Buildings | Bodies.Props);
            var hit = space.IntersectRay(q);
            point = hit.Count > 0 ? hit["position"].AsVector3() : to; normal = hit.Count > 0 ? hit["normal"].AsVector3() : Vector3.Zero;
            return hit.Count > 0;
        }
        float reach = running ? 0.45f + _moved.Length() * 0.1f : 1.1f, top = 0;
        Vector3 near = default, face = default;
        bool any = false;
        for (float y = 0.45f; y < ClimbUpTo + 0.5f; y += 0.1f)
        {
            if (!Blocked(at + Vector3.Up * y, at + Vector3.Up * y + way * reach, out var p, out var n)) { if (any && y > top + 0.45f) break; continue; }
            if (!any) { near = p; face = n; }
            any = true; top = y + 0.1f;
        }
        if (!any || top > (running ? VaultUpTo : ClimbUpTo)) { WhyNot = any ? $"too high ({top:F1} m)" : "nothing there"; return false; }
        face.Y = 0;
        if (face.LengthSquared() < 0.2f) return false;
        face = face.Normalized();
        if (face.Dot(way) > 0) face = -face;
        if (running && face.Dot(way) > -0.6f) return false;       // running along it, not at it
        var through = running ? way : -face;
        WhyNot = "";
        foreach (float far in new[] { 0.6f, 0.85f, 1.1f })
        {
            var to = (near with { Y = at.Y }) + through * far;
            if (Ground(to + Vector3.Up * 1.5f, 3.2f) is not { } y || MathF.Abs(y - at.Y) > 1.6f) { WhyNot += "no ground behind; "; continue; }
            to.Y = y;
            if (Blocked(at + Vector3.Up * (top + 0.25f), (to with { Y = at.Y }) + Vector3.Up * (top + 0.25f), out _, out _)) { WhyNot += "something above it; "; continue; }
            if (TestMove(new Transform3D(GlobalBasis, to + Vector3.Up * 0.03f), Vector3.Up * 0.01f)) { WhyNot += "no room behind; "; continue; }
            (_from, _to, _climbAt) = (at, to, 0);
            _over = top > VaultUpTo ? Over.Climb : running ? Over.Hurdle : Over.Vault;
            // how much higher the body must go than the move itself lifts it
            _lift = MathF.Max(0, top - (_over == Over.Climb ? 1.25f : 0.6f));
            string clip = _over switch { Over.Climb => "ClimbOver", Over.Vault => "Vault", _ => "JumpHurdle" };
            float length = _tree != null ? CharacterRig.Act(_tree, clip, false) : 0;
            _climbFor = _over == Over.Hurdle ? MathF.Max(0.45f, at.DistanceTo(to) / MathF.Max(3.5f, _moved.Length())) : length > 0 ? length : 1.2f;
            _smooth.Position = Vector3.Zero;
            return true;
        }
        return false;
    }

    // ---- hands, and the end -------------------------------------------------------------------------------------------

    private float _fallen;

    /// <summary>Plays a clip with the upper body while the legs go on walking. Returns its length (s), 0 if there's none.</summary>
    public float WithHands(string clip, float fallback = 0) => Length(clip) is var l && l > 0 ? l : fallback;
    private float Length(string clip) => _tree == null ? 0 : CharacterRig.Act(_tree, clip, true);

    public void HandsDown() => _tree?.Set("parameters/hit/request", (int)AnimationNodeOneShot.OneShotRequest.FadeOut);

    /// <summary>Baltic Drive's upper-body clip moves only the spine and the head (its arms hold a gun); ours brings food to the
    /// mouth, so everything above the hips joins in.</summary>
    private void FreeArms()
    {
        if (_tree?.TreeRoot is not AnimationNodeBlendTree root || _skeleton == null || root.GetNode("hit") is not AnimationNodeOneShot hit) return;
        string? path = hit.Get("filters").AsGodotArray().Select(f => f.ToString()).FirstOrDefault(f => f.Contains(':'));
        int spine = _skeleton.FindBone("Spine");
        if (path == null || spine < 0) return;
        path = path[..path.IndexOf(':')];
        for (int b = 0; b < _skeleton.GetBoneCount(); b++)
            for (int up = b; up >= 0; up = _skeleton.GetBoneParent(up))
                if (up == spine) { hit.SetFilterPath($"{path}:{_skeleton.GetBoneName(b)}", true); break; }
        hit.FadeInTime = 0.25f;
    }

    public void Fall()
    {
        if (Down) return;
        if (Climbing) GlobalPosition = _to;
        if (Ground(GlobalPosition, 30) is { } y) GlobalPosition = GlobalPosition with { Y = y };       // not in the air
        Down = true; _over = Over.Nothing; Velocity = _moved = Vector3.Zero;
        float length = _tree != null ? CharacterRig.Act(_tree, "DeathCrumple", false) : 0;
        _fallen = length > 0 ? length - StillBefore : 0;
    }

    /// <summary>The falling clip is held this long before its end, where it would fade back to standing (s).</summary>
    private const float StillBefore = 0.35f;

    /// <summary>Somebody lying as they fell, for the ones before you: no physics, no moving. Must be in the tree already.</summary>
    public static Skeleton3D? Lie(Node3D under, uint layer)
    {
        var (skeleton, tree) = PlayerLook.Default().Build(under);
        foreach (var m in under.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>()) m.Layers = layer;
        if (tree?.GetNodeOrNull<AnimationPlayer>(tree.AnimPlayer) is not { } player || !player.HasAnimation("DeathCrumple")) return skeleton;
        tree.Active = false;       // it has never run; asked to jump ahead, it stayed standing
        player.Play("DeathCrumple");
        player.Seek(player.GetAnimation("DeathCrumple").Length - StillBefore, true, true);
        player.Pause();
        return skeleton;
    }

    public void Rise()
    {
        Down = false; _fallen = 0;
        if (_tree == null) return;
        _tree.Active = true;
        _tree.Set("parameters/act/request", (int)AnimationNodeOneShot.OneShotRequest.Abort);
    }

    private void ClimbOn(float dt)
    {
        _climbAt += dt;
        float t = MathF.Min(1, _climbAt / _climbFor);
        float along = _over switch { Over.Climb => Mathf.SmoothStep(0.45f, 0.85f, t), Over.Vault => Mathf.SmoothStep(0.15f, 0.85f, t), _ => t };
        float up = Mathf.SmoothStep(0.08f, _over == Over.Climb ? 0.5f : 0.4f, t) * (1 - Mathf.SmoothStep(_over == Over.Climb ? 0.68f : 0.6f, 0.92f, t));
        var was = GlobalPosition;
        var p = _from.Lerp(_to, along);
        GlobalPosition = p with { Y = p.Y + _lift * up };
        _moved = ((GlobalPosition - was) / dt) with { Y = 0 };
        var way = _to - _from;
        Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, MathF.Atan2(-way.X, -way.Z), 1 - MathF.Exp(-18 * dt)), 0);
        _lastY = GlobalPosition.Y;
        HoldHips();
        if (t < 1) return;
        Velocity = _over == Over.Hurdle ? way.Normalized() * Pace(way.Normalized()) : Vector3.Zero;
        _over = Over.Nothing; _standing = true; _settle = 0.45f;
    }

    /// <summary>The climbing clips carry the hips a metre forwards; the figure itself already moves, so the model is held
    /// back by as much and the body stays where the figure is.</summary>
    private void HoldHips()
    {
        if (_skeleton == null) return;
        int hips = _skeleton.FindBone("Hips");
        if (hips < 0) return;
        var off = _smooth.GlobalTransform.AffineInverse() * (_skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(hips).Origin) - _model.Position;
        _model.Position = new Vector3(-off.X, _model.Position.Y, -off.Z);
    }

    /// <summary>Puts the feet on the ground: up or down a step at once, else falling.</summary>
    private void Stand(float dt)
    {
        var at = GlobalPosition;
        _fall = _standing ? 0 : _fall + 18 * dt;
        float lowest = at.Y - (_standing ? StepUp + 0.05f : _fall * dt);
        float? ground = Ground(at);
        // feet have width: with nothing just under the middle, the edge of something beside it holds them (there is a gap as
        // thin as a hair between a flight of stairs and its landing)
        for (int i = 0; i < 16 && !(ground >= lowest); i++)
        {
            float r = i < 8 ? 0.1f : 0.2f, turn = i % 8 * MathF.PI / 4;
            if (Ground(at + new Vector3(MathF.Cos(turn) * r, 0, MathF.Sin(turn) * r)) is { } side && side >= lowest) ground = side;
        }
        _standing = ground >= lowest;
        GlobalPosition = at with { Y = _standing ? ground!.Value : lowest };
    }

    private float? Ground(Vector3 at, float down = 3)
    {
        using var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * StepUp, at + Vector3.Down * down, CollisionMask);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        return hit.Count > 0 && hit["normal"].AsVector3().Y > 0.6f ? hit["position"].AsVector3().Y : null;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Frozen) return;
        float dt = (float)delta;
        if (Down)
        {
            // the clip would end on its feet again: hold it once the body lies still
            if (_tree != null && _fallen > 0 && (_fallen -= dt) <= 0) _tree.Active = false;
            return;
        }
        if (Climbing) { ClimbOn(dt); return; }
        var go = new Vector3(Go.X, 0, Go.Z).LimitLength(1);
        var flat = new Vector3(Velocity.X, 0, Velocity.Z);
        var want = go.LengthSquared() > 0.001f ? go * Pace(go.Normalized()) : Vector3.Zero;
        flat = flat.MoveToward(want, (want.Length() < flat.Length() - 0.1f ? 16 : 11) * dt);       // weight: a moment to start, less to stop
        var was = GlobalPosition;
        Velocity = Slide(flat, dt);
        Stand(dt);
        _moved = (GlobalPosition - was) / dt;
        if ((Jogging || Sprinting) && !Busy && !Sneaking && !Aiming && go.LengthSquared() > 0.5f) TryClimb(go.Normalized(), true);

        // look at the mouse when aiming, else where you're heading; standing still you keep looking where you looked
        var to = Aiming ? LookAtPoint - GlobalPosition : go;
        if (to.X * to.X + to.Z * to.Z > (Aiming ? 0.25f : 0.001f))
            Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, MathF.Atan2(-to.X, -to.Z), 1 - MathF.Exp((Aiming ? -14 : -9) * dt)), 0);

        // a step lifts the figure at once; what you see follows softly
        float jolt = GlobalPosition.Y - _lastY;
        _lastY = GlobalPosition.Y;
        float left = MathF.Abs(jolt) < 1 ? _smooth.Position.Y - jolt : 0;
        _smooth.Position = new Vector3(0, Mathf.Clamp(left, -0.6f, 0.6f) * MathF.Exp(-13 * dt), 0);

        _crouch = Mathf.MoveToward(_crouch, Sneaking ? 1 : 0, 5 * dt);
        if (_tree == null) return;
        var v = GlobalBasis.Inverse() * new Vector3(_moved.X, 0, _moved.Z);
        CharacterRig.Animate(_tree, new Vector2(v.X, -v.Z), _crouch, 0);
        if (_settle > 0) { _settle -= dt; HoldHips(); }
        else if (_skeleton != null)
        {
            _model.Position = new Vector3(0, _model.Position.Y, 0);
            CharacterRig.GroundFeet(_model, _skeleton, _crouch, dt);
        }
    }
}
