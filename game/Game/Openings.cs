using System;
using System.Collections.Generic;
using System.Linq;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// Buildings that would hide you open as a whole, roof and walls, down to the ground (D75, as in Project Zomboid); all others stay
/// whole. What you haven't seen of their insides is black (<see cref="Sight"/>), so an open house gives nothing away. Lines from round
/// your feet and head to the camera say which ones stand in the way; their outlines go to the shaders as a small picture from above.
/// </summary>
public sealed class Openings(Figure you, Rooms rooms, Eye eye, MapWorld world)
{
    private const int Side = 256;
    private const double Cell = 0.5;
    private const float Eaves = 1.6f;                  // balconies and eaves belong to their building this far out

    private sealed class House
    {
        public required MapBuilding B;
        public required double X, Z;                   // where its map tile's corner lies in the world
        public required List<(long X, long Z)> Squares;
        public double Asked, Since;                    // last in the way; in the way without a break since
        public float Open;
    }

    private readonly Dictionary<MapBuilding, House> _houses = new();
    private readonly byte[] _picture = new byte[Side * Side];
    private readonly MapContext _near = new(world);
    private (double X, double Z)? _gathered;
    private long _x0, _z0;
    private double _now, _look;
    private bool _drawn;
    private ImageTexture? _texture;

    /// <summary>How many stand open now.</summary>
    public int Count => _houses.Values.Count(h => h.Open > 0.5f);

    /// <summary>How many that is with the parts of one house counted once.</summary>
    public int Whole => _houses.Values.Where(h => h.Open > 0.5f).Select(h => h.B.IsPart ? (h.X, h.Z, h.B.Group) : (h.X, h.Z, -1 - h.B.Index)).Distinct().Count();

    public void Jump() { _houses.Clear(); _gathered = null; }

    /// <param name="outdoors">Also while you're outdoors.</param>
    public void Update(double dt, bool outdoors)
    {
        _now += dt;
        if ((_look -= dt) <= 0)
        {
            _look = 0.1;
            if (!you.Frozen && (outdoors || you.Indoors)) foreach (var h in InTheWay()) { if (_now - h.Asked > 0.25) h.Since = _now; h.Asked = _now; }
        }
        bool changed = false;
        foreach (var (b, h) in _houses.ToList())
        {
            // it must be in the way for a moment, and stays open for a moment: walking past a corner nothing flickers
            bool open = _now - h.Asked < 0.7 && h.Asked - h.Since > 0.05;
            float was = h.Open;
            h.Open = Mathf.MoveToward(h.Open, open ? 1 : 0, (float)dt / 0.3f);
            changed |= h.Open != was;
            if (h.Open <= 0 && _now - h.Asked > 1) { _houses.Remove(b); changed = true; }
        }
        rooms.Opened = _houses.Count == 0 ? null : IsOpen;
        if (_houses.Count > 0 || _drawn) Draw(changed);
    }

    /// <summary>A spot in the world that isn't drawn because its building stands open.</summary>
    public bool IsOpen(Vector3 at)
    {
        var (x, _, z) = WorldOrigin.ToWorld(at);
        return _houses.Values.Any(h => h.Open > 0.5f && Away(h.B, (float)(x - h.X), (float)(z - h.Z)) < Eaves);
    }

    // ---- which ones -----------------------------------------------------------------------------------------------------------

    private List<House> InTheWay()
    {
        var (x, _, z) = WorldOrigin.ToWorld(you.GlobalPosition);
        if (_gathered is not { } g || Math.Abs(g.X - x) + Math.Abs(g.Z - z) > 12) { _near.Reset(x, z, -110, -110, 110, 110, withPoints: false); _gathered = (x, z); }
        var found = new List<House>();
        var up = eye.Camera.Basis.Z;
        var space = you.GetWorld3D().DirectSpaceState;
        foreach (var (side, ahead) in new[] { (0f, 0f), (1.3f, 0f), (-1.3f, 0f), (0f, 1.3f), (0f, -1.3f) })
            foreach (float high in new[] { 0.4f, 1.6f })
            {
                var from = you.GlobalPosition + eye.Right * side + eye.Ahead * ahead + Vector3.Up * high;
                var end = from + up * Eye.Back;
                for (int n = 0; n < 16; n++)
                {
                    using var q = PhysicsRayQueryParameters3D.Create(from, end, Bodies.Buildings);
                    using var hit = space.IntersectRay(q);
                    if (hit.Count == 0) break;
                    var at = hit["position"].AsVector3();
                    from = at + up * 0.3f;
                    if (rooms.Here is { } own && rooms.Over(own, at)) continue;
                    if (At(at) is { } h && !found.Contains(h)) found.Add(h);
                }
            }
        // a house mapped in parts opens with all of them
        foreach (var h in found.Where(h => h.B.IsPart).ToList())
            foreach (var r in _near.Buildings)
                if (r.B != h.B && r.B.IsPart && r.B.Group == h.B.Group && Same(r, h) && Of(r) is var other && !found.Contains(other)) found.Add(other);
        return found;
    }

    private bool Same(MapBuildingRef r, House h) => Math.Abs(_near.Ox + r.OffX - h.X) < 1 && Math.Abs(_near.Oz + r.OffZ - h.Z) < 1;

    /// <summary>The building at a spot on its walls or roof; null: a fence.</summary>
    private House? At(Vector3 at)
    {
        var (x, _, z) = WorldOrigin.ToWorld(at);
        MapBuildingRef? best = null; float least = Eaves;
        foreach (var r in _near.Buildings)
        {
            if (r.B.Ghost) continue;
            float d = Away(r.B, (float)(x - _near.Ox - r.OffX), (float)(z - _near.Oz - r.OffZ));
            if (d < least) (least, best) = (d, r);
        }
        return best is { } b ? Of(b) : null;
    }

    private House Of(MapBuildingRef r)
    {
        if (_houses.TryGetValue(r.B, out var have)) return have;
        var h = new House { B = r.B, X = _near.Ox + r.OffX, Z = _near.Oz + r.OffZ, Squares = new(), Asked = -9 };
        // the squares its walls, balconies and eaves lie over, but none of a neighbour's
        for (long cz = (long)Math.Floor((h.Z + r.B.MinZ - Eaves) / Cell); cz <= (long)Math.Floor((h.Z + r.B.MaxZ + Eaves) / Cell); cz++)
            for (long cx = (long)Math.Floor((h.X + r.B.MinX - Eaves) / Cell); cx <= (long)Math.Floor((h.X + r.B.MaxX + Eaves) / Cell); cx++)
            {
                double x = (cx + 0.5) * Cell, z = (cz + 0.5) * Cell;
                float d = Away(r.B, (float)(x - h.X), (float)(z - h.Z));
                if (d >= Eaves) continue;
                bool others = false;
                if (d > 0)
                    foreach (var o in _near.Buildings)
                        if (o.B != r.B && !o.B.Ghost && Away(o.B, (float)(x - _near.Ox - o.OffX), (float)(z - _near.Oz - o.OffZ)) < d) { others = true; break; }
                if (!others) h.Squares.Add((cx, cz));
            }
        return _houses[r.B] = h;
    }

    /// <summary>How far a spot is from a building's outline (0: within).</summary>
    private static float Away(MapBuilding b, float x, float z)
    {
        if (x < b.MinX - Eaves || x > b.MaxX + Eaves || z < b.MinZ - Eaves || z > b.MaxZ + Eaves) return 99;
        if (b.Contains(x, z)) return 0;
        float least = 99; var p = new Vector2(x, z);
        for (int r = 0; r < b.RX.Length; r++)
            for (int i = 0, j = b.RX[r].Length - 1; i < b.RX[r].Length; j = i++)
                least = MathF.Min(least, Geometry2D.GetClosestPointToSegment(p, new Vector2(b.RX[r][j], b.RZ[r][j]), new Vector2(b.RX[r][i], b.RZ[r][i])).DistanceTo(p));
        return least;
    }

    // ---- for the shaders ---------------------------------------------------------------------------------------------------------

    private void Draw(bool changed)
    {
        var (x, _, z) = WorldOrigin.ToWorld(you.GlobalPosition);
        long x0 = (long)Math.Floor(x / Cell) - Side / 2, z0 = (long)Math.Floor(z / Cell) - Side / 2;
        if (changed || Math.Abs(x0 - _x0) > 20 || Math.Abs(z0 - _z0) > 20)
        {
            (_x0, _z0) = (x0, z0);
            Array.Clear(_picture);
            foreach (var h in _houses.Values)
            {
                byte open = (byte)(h.Open * 255);
                if (open == 0) continue;
                foreach (var (cx, cz) in h.Squares)
                    if (cx - x0 is >= 0 and < Side and var i && cz - z0 is >= 0 and < Side and var j) _picture[j * Side + i] = Math.Max(_picture[j * Side + i], open);
            }
            using var image = Image.CreateFromData(Side, Side, false, Image.Format.R8, _picture);
            if (_texture == null) { _texture = ImageTexture.CreateFromImage(image); RenderingServer.GlobalShaderParameterSet("open_mask", _texture); }
            else _texture.Update(image);
        }
        _drawn = _houses.Count > 0;
        var at = WorldOrigin.ToLocal(_x0 * Cell, 0, _z0 * Cell);
        float by = (float)(1 / (Side * Cell));
        RenderingServer.GlobalShaderParameterSet("open_frame", _drawn ? new Vector4(at.X, at.Z, by, by) : Vector4.Zero);
    }
}
