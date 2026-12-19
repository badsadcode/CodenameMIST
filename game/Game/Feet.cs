using System;
using Godot;

namespace Mist;

/// <summary>How anybody on two legs moves here: slides along walls, and stands on whatever is under the feet. The body's capsule
/// hangs above the ground and only bumps into walls; the ground is measured (Figure.cs tells why).</summary>
public sealed class Feet(CharacterBody3D body)
{
    /// <summary>The highest thing stepped onto without slowing: kerbs, stairs, low walls.</summary>
    public const float StepUp = 0.4f;
    public bool Standing = true;
    private float _fall;
    /// <summary>The layer of what was last bumped into (0: nothing).</summary>
    public uint Against { get; private set; }

    public static CollisionShape3D Shape() => new() { Shape = new CapsuleShape3D { Radius = 0.28f, Height = 1.75f - StepUp }, Position = new Vector3(0, StepUp + (1.75f - StepUp) / 2, 0) };

    /// <summary>Moves, sliding along walls with only the part of the speed that runs along them. (Godot's MoveAndSlide gives the
    /// whole speed to the slide: pushing nearly straight at a wall sent the figure along it at full pace.)</summary>
    public Vector3 Slide(Vector3 speed, float dt)
    {
        Against = 0;
        var left = speed * dt;
        for (int i = 0; i < 4 && left.LengthSquared() > 1e-8f; i++)
        {
            var hit = body.MoveAndCollide(left);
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

    /// <summary>Puts the feet on the ground: up or down a step at once, else falling.</summary>
    public void Stand(float dt)
    {
        var at = body.GlobalPosition;
        _fall = Standing ? 0 : _fall + 18 * dt;
        float lowest = at.Y - (Standing ? StepUp + 0.05f : _fall * dt);
        float? ground = Ground(at);
        // feet have width: with nothing just under the middle, the edge of something beside it holds them (there is a gap as
        // thin as a hair between a flight of stairs and its landing)
        for (int i = 0; i < 16 && !(ground >= lowest); i++)
        {
            float r = i < 8 ? 0.1f : 0.2f, turn = i % 8 * MathF.PI / 4;
            if (Ground(at + new Vector3(MathF.Cos(turn) * r, 0, MathF.Sin(turn) * r)) is { } side && side >= lowest) ground = side;
        }
        Standing = ground >= lowest;
        body.GlobalPosition = at with { Y = Standing ? ground!.Value : lowest };
    }

    public float? Ground(Vector3 at, float down = 3)
    {
        using var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * StepUp, at + Vector3.Down * down, body.CollisionMask);
        var hit = body.GetWorld3D().DirectSpaceState.IntersectRay(q);
        return hit.Count > 0 && hit["normal"].AsVector3().Y > 0.6f ? hit["position"].AsVector3().Y : null;
    }
}
