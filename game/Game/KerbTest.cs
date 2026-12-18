using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--kerbs: walks from the road onto the pavement and back at real kerbs round the start, and counts where the
/// figure gets stuck. Places with a wall, a post or a tree in the way are left out.</summary>
public partial class Main
{
    /// <summary>What the figure is touching, and the heights just ahead of it.</summary>
    private string Holding()
    {
        var said = new List<string>();
        for (int i = 0; i < _you!.GetSlideCollisionCount(); i++)
        {
            var c = _you.GetSlideCollision(i);
            uint layer = c.GetCollider() is CollisionObject3D o ? o.CollisionLayer : 0;
            said.Add($"layer {layer} at {(c.GetPosition().Y - _you.GlobalPosition.Y) * 100:F0} cm up, normal {c.GetNormal()}");
        }
        var space = _you.GetWorld3D().DirectSpaceState;
        foreach (float d in new[] { 0f, 0.2f, 0.3f, 0.4f, 0.6f })
        {
            var at = _you.GlobalPosition + _march * d;
            var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 1.6f, at + Vector3.Down * 2, _you.CollisionMask);
            var hit = space.IntersectRay(q);
            said.Add(hit.Count == 0 ? $"{d} m ahead: nothing" : $"{d} m ahead: {(hit["position"].AsVector3().Y - _you.GlobalPosition.Y) * 100:F0} cm");
        }
        var (x, _, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
        var (lat, lon) = BalticDrive.Core.Projection.ToGeo(x, z);
        return string.Join("; ", said) + FormattableString.Invariant($"; speed {_you.GetRealVelocity().Length():F2}, place {lat:F6},{lon:F6}");
    }

    private async Task Kerbs()
    {
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var (hx, _, hz) = WorldOrigin.ToWorld(_you.GlobalPosition);
            var tile = _world.Data.TileAt(hx, hz);
            var spots = new List<(double X, double Z, Vector3 Out, float Far)>();
            foreach (var r in tile.Roads.Where(r => r.Drivable && (r.WalkLeft || r.WalkRight)))
                for (int k = 2; k + 2 < r.X.Length; k += 2)
                {
                    double x = tile.OriginX + r.X[k], z = tile.OriginZ + r.Z[k];
                    if (Math.Abs(x - hx) > 90 || Math.Abs(z - hz) > 90) continue;
                    var along = new Vector3(r.X[k + 1] - r.X[k - 1], 0, r.Z[k + 1] - r.Z[k - 1]).Normalized();
                    var right = new Vector3(-along.Z, 0, along.X);
                    foreach (int side in new[] { -1, 1 })
                        if (side > 0 ? r.WalkRight : r.WalkLeft)      // straight across, and at a slant
                            spots.Add((x, z, (right * side + along * (k % 4 == 0 ? 0 : 1)).Normalized(), (r.HalfWidth + 1.4f) * (k % 4 == 0 ? 1 : 1.42f)));
                }
            int tried = 0, stuck = 0, walls = 0;
            float highest = 0;
            foreach (var s in spots.OrderBy(s => Math.Abs(Math.Sin(s.X * 12.9 + s.Z * 7.7))).ToList())
            {
                if (tried >= 40) break;
                Vector3 At(float d, float up) { double x = s.X + s.Out.X * d, z = s.Z + s.Out.Z * d; return WorldOrigin.ToLocal(x, _world.Height(x, z) + up, z); }
                Vector3 a = At(0.5f, 0.15f), b = At(s.Far, 0.15f);
                var high = new Transform3D(Basis.Identity, a + Vector3.Up * 0.6f);
                if (_you.TestMove(high, b - a) || _you.TestMove(new Transform3D(Basis.Identity, b + Vector3.Up * 0.6f), a - b)) continue;
                foreach (var (from, to, what) in new[] { (a, b, "up"), (b, a, "down") })
                {
                    _you.Position = from; _you.Velocity = Vector3.Zero; _march = Vector3.Zero;
                    for (int i = 0; i < 15; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                    var way = new Vector3(to.X - from.X, 0, to.Z - from.Z);
                    _march = _aim = way.Normalized();
                    bool there = false;
                    for (int i = 0; i < 60 * (way.Length() / 1.5f + 1) && !there; i++)
                    {
                        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                        highest = Math.Max(highest, _you.GlobalPosition.Y - Math.Max(from.Y, to.Y));
                        there = (_you.GlobalPosition - from).Dot(_march) > way.Length() - 0.4f;
                    }
                    tried++;
                    if (there) continue;
                    bool wall = Enumerable.Range(0, _you.GetSlideCollisionCount()).Any(i => _you.GetSlideCollision(i).GetCollider() is CollisionObject3D { CollisionLayer: Bodies.Buildings or Bodies.Props });
                    if (wall) { walls++; continue; }
                    stuck++;
                    GD.Print($"[Kerb] stuck going {what} after {(_you.GlobalPosition - from).Dot(_march):F1} of {way.Length():F1} m: {Holding()}");
                }
            }
            GD.Print($"[Kerb] {tried} crossings, stuck {stuck} times, met a wall or a post {walls} times; never more than {highest * 100:F0} cm above the higher side");
        }
        catch (Exception e) { GD.PushError("[Kerb] " + e); }
        GetTree().Quit();
    }
}
