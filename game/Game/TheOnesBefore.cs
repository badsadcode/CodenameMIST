using System;
using System.Collections.Generic;
using System.Linq;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// The ones before you, lying where they fell, backpack and all. Who lies where and what's on them is the <see cref="Stash"/>'s;
/// this only shows those nearby, and only on the floor you're on.
/// </summary>
public sealed partial class TheOnesBefore : Node3D
{
    private const float Near = 70, Far = 90, Reach = 1.4f;
    private readonly Stash _stash;
    private readonly Rooms _rooms;
    private readonly Dictionary<string, (Node3D Node, Skeleton3D? Skeleton)> _shown = new();

    public TheOnesBefore(Stash stash, Rooms rooms) { _stash = stash; _rooms = rooms; Name = "TheOnesBefore"; }

    /// <summary>The infected, to leave out those of them who were you and are on their feet, or still lie where they were put down.</summary>
    public Horde? Horde;
    private bool AsInfected(Gone g) => Horde != null && Horde.All.Any(i => i.Key == g.Key);

    private bool OnYourFloor(Gone g) => (_rooms.Here?.Id ?? "") == g.In && (g.In == "" || _rooms.Storey == g.Storey);

    /// <param name="down">You lie there yourself: the last one is you.</param>
    public void Update(double x, double z, bool down)
    {
        for (int i = 0; i < _stash.Gone.Count; i++)
        {
            var g = _stash.Gone[i];
            double away = Math.Sqrt((g.X - x) * (g.X - x) + (g.Z - z) * (g.Z - z));
            bool have = _shown.TryGetValue(g.Key, out var s);
            if (have && (away > Far || g.Walks || AsInfected(g))) { s.Node.QueueFree(); _shown.Remove(g.Key); continue; }
            if (!have)
            {
                if (away > Near || g.Walks || AsInfected(g) || down && i == _stash.Gone.Count - 1) continue;
                var node = new Node3D();
                AddChild(node);
                _shown[g.Key] = s = (node, Figure.Lie(node, g.In == "" ? 1 : Rooms.Layer, g.Seed));
            }
            s.Node.Position = WorldOrigin.ToLocal(g.X, g.Y, g.Z);       // (the world's middle moves with you)
            s.Node.Rotation = new Vector3(0, g.Turn, 0);
            // outdoors they're seen from anywhere; indoors only when that floor is open to view
            s.Node.Visible = g.In == "" || OnYourFloor(g);
        }
    }

    public Spot SpotOf(Gone g) => new(g.Key, "gone", "", null, WorldOrigin.ToLocal(g.X, g.Y + 0.35, g.Z), g.Name == "" ? null : g.Name);

    /// <summary>Those at your feet, the nearest first; not through a wall.</summary>
    public List<Spot> WithinReach(Vector3 at)
    {
        var found = new List<(Spot S, float D)>();
        foreach (var g in _stash.Gone)
        {
            if (g.Walks || !OnYourFloor(g)) continue;
            var p = WorldOrigin.ToLocal(g.X, g.Y, g.Z);
            float d = new Vector2(p.X - at.X, p.Z - at.Z).Length();
            if (d > Reach || MathF.Abs(p.Y - at.Y) > 0.9f) continue;
            using var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 1.1f, p + Vector3.Up * 1.1f, g.In == "" ? Bodies.Buildings | Bodies.Interior : Bodies.Interior);
            if (d > 0.05f && GetWorld3D().DirectSpaceState.IntersectRay(q).Count > 0) continue;
            found.Add((SpotOf(g), d));
        }
        return found.OrderBy(f => f.D).Select(f => f.S).ToList();
    }

    // ---- for the self-test ---------------------------------------------------------------------------------------------

    public bool Seen(Gone g) => _shown.TryGetValue(g.Key, out var s) && s.Node.Visible;
    /// <summary>How high the head is above the ground (m); null when nobody is shown.</summary>
    public float? Lying(Gone g) => _shown.TryGetValue(g.Key, out var s) && s.Skeleton is { } k ? (k.GlobalTransform * k.GetBoneGlobalPose(k.FindBone("Head")).Origin).Y - s.Node.GlobalPosition.Y : null;
}
