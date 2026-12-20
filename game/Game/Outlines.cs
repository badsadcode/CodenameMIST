using System;
using System.Collections.Generic;
using System.Linq;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// Cruel, but fair (D71): somebody whom your figure really sees, but a building hides from the camera, gets a thin green outline. What
/// the figure sees is judged from its own eyes: the way it faces, how far the light lets it see, and nothing solid between.
/// You get one yourself when a building hides you. Eye.cs draws them.
/// </summary>
public sealed class Outlines(Figure you, Horde horde, Rooms rooms, Night night, Eye eye)
{
    /// <summary>The render layer the second, small picture is made of.</summary>
    public const uint Layer = 1u << 19;
    /// <summary>How far to either side the figure sees: the cosine of some 70 degrees, as with the infected.</summary>
    private const float Sideways = 0.35f;
    private const float LampReach = 14;

    private readonly Dictionary<Infected, double> _shown = new();
    private double _look, _now, _self = -1;

    public IEnumerable<Infected> Shown => _shown.Keys;
    /// <summary>A building hides you, and you are outlined.</summary>
    public bool Self => _self >= 0;

    public void Update(double dt, bool asleep)
    {
        _now += dt;
        if ((_look -= dt) > 0) return;
        _look = 0.1;
        foreach (var gone in _shown.Keys.Where(i => !GodotObject.IsInstanceValid(i) || i.IsQueuedForDeletion()).ToList()) _shown.Remove(gone);
        bool on = Rules.Outlined.On && !you.Frozen;
        if (on) foreach (var i in horde.All) if (!asleep && !you.Down && i.Now != Infected.State.Dead && i.Visible && CanSee(i) && Hidden(i.GlobalPosition)) _shown[i] = _now;
        // a moment longer than it's true, so that nothing flickers behind a lamp post
        foreach (var i in _shown.Keys.ToList()) if (!on || _now - _shown[i] > 0.25) { i.Mark(false); _shown.Remove(i); } else i.Mark(true);
        if (on && Hidden(you.GlobalPosition, all: true)) _self = _now; else if (!on || _now - _self > 0.25) _self = -1;
        you.Mark(Self);
        eye.Outlining(_shown.Count > 0 || Self, Self);
    }

    /// <summary>How far your figure can see somebody who stands there (m): by the moon, in its torch's light, under a street lamp.</summary>
    public float Reach(Vector3 at)
    {
        var to = at + Vector3.Up - you.GlobalPosition - Vector3.Up * 1.35f;
        float far = Rules.SeeDark;
        if (you.TorchOn && to.Normalized().Dot(you.Facing) > MathF.Cos(Mathf.DegToRad(you.Torch.SpotAngle))) far = MathF.Max(far, Rules.SeeTorch);
        if (night.Lit(at, LampReach)) far = MathF.Max(far, Rules.SeeLamps);
        return far * (1 - 0.5f * night.Mist);
    }

    public bool CanSee(Infected i)
    {
        var to = i.GlobalPosition - you.GlobalPosition;
        var flat = to with { Y = 0 };
        if (flat.LengthSquared() > 0.01f && flat.Normalized().Dot(you.Facing) < Sideways || to.Length() > Reach(i.GlobalPosition)) return false;
        bool through = you.Through && (i.In != null || rooms.AtADoor(i.GlobalPosition));
        var eyes = you.GlobalPosition + Vector3.Up * 1.6f;
        return i.Sees(eyes, i.GlobalPosition + Vector3.Up * 1.55f, through) || i.Sees(eyes, i.GlobalPosition + Vector3.Up, through);
    }

    /// <summary>A building or a bridge stands between somebody there and the camera: before the head or the chest
    /// (<paramref name="all"/>: before both).</summary>
    public bool Hidden(Vector3 feet, bool all = false)
    {
        bool head = Covered(feet + Vector3.Up * 1.6f), chest = Covered(feet + Vector3.Up);
        return all ? head && chest : head || chest;
    }

    private bool Covered(Vector3 from)
    {
        var up = eye.Camera.Basis.Z;
        var end = from + up * Eye.Back;
        for (int n = 0; n < 8; n++)
        {
            using var q = PhysicsRayQueryParameters3D.Create(from, end, Bodies.Buildings | Bodies.Roads);
            var hit = you.GetWorld3D().DirectSpaceState.IntersectRay(q);
            if (hit.Count == 0) return false;
            var at = hit["position"].AsVector3();
            // the floors above you aren't drawn, and a bridge opens round you
            bool bridge = hit["collider"].AsGodotObject() is CollisionObject3D { CollisionLayer: Bodies.Roads };
            if (!rooms.Away(at) && !(bridge && Beside(at, up) < 6)) return true;
            from = at + up * 0.05f;
        }
        return false;
    }

    private float Beside(Vector3 at, Vector3 up) { var d = at - you.GlobalPosition - Vector3.Up; return (d - up * d.Dot(up)).Length(); }

    /// <summary>Puts a model's meshes on the outline's layer, or takes them off.</summary>
    public static void Mark(Node3D model, bool on)
    {
        foreach (var m in model.FindChildren("*", "GeometryInstance3D", true, false).OfType<GeometryInstance3D>()) m.Layers = on ? m.Layers | Layer : m.Layers & ~Layer;
    }
}
