using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BadBuilding.Geometry;
using BadBuilding.Interior;
using BalticDrive.Core;
using BalticDrive.World;
using Godot;
using NVec2 = System.Numerics.Vector2;
using NVec3 = System.Numerics.Vector3;

namespace Mist;

/// <summary>
/// Buildings you can walk into. Tecton makes the rooms (one fixed version, tools/borrow.py); this only shows them: it asks for
/// the inside of a building when you come near, opens its street doors, lets you through, and takes away the floors above
/// you. The way of it is Baltic Drive's World/Interiors.cs; the view from above is ours.
/// </summary>
public sealed partial class Rooms : Node3D
{
    /// <summary>The kinds of buildings that open: every one Tecton can plan. A new kind in a newer Tecton opens by itself.</summary>
    public static IReadOnlySet<string> Open => Shell.Styles;

    /// <summary>How high a building is cut above the floor you're on, at most: halls and churches are far taller than a room.</summary>
    private const float Tallest = 3.2f;

    /// <summary>Every building nearby that can have an inside, told by the map's workers: its shell and origin in the world.</summary>
    public static readonly ConcurrentDictionary<string, (Shell Shell, double X, double Z)> Known = new();

    /// <summary>The map, to tell a building's own eaves from its neighbour's wall.</summary>
    public BalticDrive.Map.MapWorld World = null!;

    private const float Near = 24, Far = 48, Margin = 2.6f;
    public const int MaskSide = 256;
    public const uint Layer = 1u << 17;        // what street lamps without shadows must not light through the walls

    public sealed class Inside
    {
        public required string Id;
        public required InteriorModel Model;
        public required double X, Z;
        public required Node3D Node;
        public required MeshInstance3D Mesh;
        public required ImageTexture Mask;
        /// <summary>The same as numbers: 0 is outside.</summary>
        public required byte[] Plan;
        /// <summary>The corner and size of the mask, in metres from the building's origin.</summary>
        public required Vector2 MaskAt, MaskSize;
        /// <summary>The furniture models, by storey: only the storey you're on is drawn.</summary>
        public readonly List<(int Storey, MultiMeshInstance3D Show)> Pieces = new();
        /// <summary>The furniture that can be searched, and what sort of thing Tecton says is in it.</summary>
        public required List<(FurnitureItem Piece, string Loot)> Searchable;
        public float Distance;
        /// <summary>A spot well within its outline, from its origin.</summary>
        public required Vector2 Middle;
        public NVec3 ToBuilding(Vector3 p) => new(p.X - Node.Position.X, p.Y, p.Z - Node.Position.Z);
        public Vector3 ToScene(NVec3 p) => new(p.X + Node.Position.X, p.Y, p.Z + Node.Position.Z);
    }

    private sealed record Ready(string Id, InteriorModel? Model, double X, double Z, List<(string Role, Vector3[] V, Vector3[] N, Vector2[] Uv)> Surfaces,
        Vector3[] Walls, Dictionary<(string Model, int Storey), List<Transform3D>> Pieces, byte[] Mask, Vector2 MaskAt, Vector2 MaskSize, string Why);

    private readonly Dictionary<string, Inside> _loaded = new();
    private readonly HashSet<string> _asked = new();
    private readonly Dictionary<string, string> _none = new();
    private readonly ConcurrentQueue<Ready> _ready = new();
    private readonly Queue<(Inside In, ArrayMesh Mesh, (string Role, Vector3[] V, Vector3[] N, Vector2[] Uv) S)> _uploads = new();
    private readonly Dictionary<string, ShaderMaterial> _materials = new();
    /// <summary>The furniture you can reach from where you stand and search, the nearest first: in the same room, on the same floor.</summary>
    public List<Spot> WithinReach(Vector3 at, Vector3 facing, float reach = 1.0f)
    {
        var found = new List<(Spot S, float D)>();
        if (Here is not { } i) return new();
        foreach (var (f, list) in i.Searchable)
        {
            if (Away(i, f, at) is not { } d || d > reach) continue;
            var spot = SpotOf(i, f, list);
            var to = (spot.At - at) with { Y = 0 };
            found.Add((spot, d - (to.Length() > 0.1f ? to.Normalized().Dot(facing) * 0.5f : 0)));       // what you look at comes first
        }
        return found.OrderBy(x => x.D).Select(x => x.S).ToList();
    }

    /// <summary>The building somebody at a place is in, if any; <paramref name="was"/>: the one they were in before.</summary>
    public Inside? Holding(Vector3 at, Inside? was) => _loaded.Values.FirstOrDefault(i => Holds(i, at, i == was));
    /// <summary>The building whose street door you stand at.</summary>
    public Inside? Beside(Vector3 at) => _loaded.Values.FirstOrDefault(i => AtTheDoor(i, at));
    /// <summary>Whether a spot lies within a building's outline, seen from above.</summary>
    public bool Over(Inside i, Vector3 at)
    {
        int u = (int)MathF.Floor((at.X - i.Node.Position.X - i.MaskAt.X) / i.MaskSize.X * MaskSide), v = (int)MathF.Floor((at.Z - i.Node.Position.Z - i.MaskAt.Y) / i.MaskSize.Y * MaskSide);
        return u >= 0 && v >= 0 && u < MaskSide && v < MaskSide && i.Plan[v * MaskSide + u] != 0;
    }
    public bool AtADoor(Vector3 at) => _loaded.Values.Any(i => AtTheDoor(i, at));
    /// <summary>On the stairs the next storey takes over a little after halfway.</summary>
    public static int StoreyAt(Inside i, float y) => Math.Clamp((int)MathF.Floor((y - i.Model.Floor) / i.Model.StoreyHeight + 0.42f), 0, i.Model.Levels - 1);

    /// <summary>How far a piece in your room is from a place (m); null: another room or floor.</summary>
    private float? Away(Inside i, FurnitureItem f, Vector3 at)
    {
        var p = i.ToBuilding(at);
        if (MathF.Abs(f.Floor - p.Y) > 0.6f || Room != null && f.Room != Room.Id) return null;
        var (u, v) = i.Model.Frame.Local(new NVec2(p.X, p.Z));
        float du = MathF.Max(0, MathF.Max(f.Min.X - u, u - f.Max.X)), dv = MathF.Max(0, MathF.Max(f.Min.Y - v, v - f.Max.Y));
        return MathF.Sqrt(du * du + dv * dv);
    }

    /// <summary>Has it a tap? A bathroom basin, or a kitchen wide enough for a sink (Furniture.cs puts one in from that width).</summary>
    public static bool HasTap(FurnitureItem f) => f.Kind == "basin" || f.Kind == "counter" && MathF.Max(f.Max.X - f.Min.X, f.Max.Y - f.Min.Y) > Furniture.SinkFrom;

    /// <summary>The nearest tap, or cooker, in reach: its name in the world and where it is.</summary>
    public (string Key, Vector3 At)? Fixture(Vector3 at, Func<FurnitureItem, bool> which, float reach = 1.0f)
    {
        if (Here is not { } i) return null;
        var f = i.Model.Furniture.Where(which).Select(f => (F: f, D: Away(i, f, at))).Where(x => x.D <= reach).OrderBy(x => x.D).FirstOrDefault().F;
        return f == null ? null : (SpotOf(i, f, "").Key, SpotOf(i, f, "").At);
    }

    /// <summary>A piece's name in the world: the building's place and the piece's own id, the same for everybody, every time.</summary>
    public static Spot SpotOf(Inside i, FurnitureItem f, string tecton)
    {
        string? room = i.Model.Rooms.FirstOrDefault(r => r.Id == f.Room)?.Kind;
        var c = i.ToScene(i.Model.Frame.P((f.Min.X + f.Max.X) / 2, f.Floor + MathF.Min(f.Height, 1.2f), (f.Min.Y + f.Max.Y) / 2));
        return new Spot(FormattableString.Invariant($"{i.X:F0},{i.Z:F0}/{f.Id}"), f.Kind, Stash.ListFor(f.Kind, tecton, room), room, c);
    }

    private Shader _solid = null!, _glass = null!;
    private ShaderMaterial _facade = null!, _painted = null!;
    private double _scan;
    private float _cut, _floor;
    private bool _low;
    private Vector3 _focus, _view;
    /// <summary>Whether a spot's building stands open because it hid you (<see cref="Openings"/>); null: none does.</summary>
    public Func<Vector3, bool>? Opened;
    private Inside? _cutting;
    private int _from;      // counts jumps across the map: what was asked for before one is thrown away

    /// <summary>The building you're in, the room, and the storey (0 the ground floor).</summary>
    public Inside? Here { get; private set; }
    public Room? Room { get; private set; }
    public int Storey { get; private set; }
    public IEnumerable<Inside> All => _loaded.Values;
    /// <summary>Whether Tecton could not plan a building's inside, and why.</summary>
    public bool Shut(string id, out string why) => _none.TryGetValue(id, out why!);
    public bool Busy => _asked.Count > 0 || _uploads.Count > 0;

    public override void _Ready()
    {
        Name = "Rooms";
        _solid = GD.Load<Shader>("res://Game/Air/room.gdshader");
        _glass = new Shader { Code = _solid.Code.Replace("//GLASS", "ALPHA = strength; ROUGHNESS = 0.1;") };
        _painted = new ShaderMaterial { Shader = _solid };
        _painted.SetShaderParameter("painted", true);
        Furniture.Load();
        _facade = GD.Load<ShaderMaterial>("res://Shaders/building.tres");
        Whole();
    }

    public void Jump()
    {
        _from++;
        foreach (var i in _loaded.Values) i.Node.QueueFree();
        _loaded.Clear(); _asked.Clear(); _none.Clear(); _uploads.Clear();
        while (_ready.TryDequeue(out _)) { }
        Here = null; Room = null; _cutting = null; _scan = 0;
        Whole();
    }

    // ---- every frame ---------------------------------------------------------------------------------------------------

    public void Update(Figure you, Look look, Eye eye, float dt)
    {
        Upload();
        while (_ready.TryDequeue(out var r))
        {
            _asked.Remove(r.Id);
            if (r.Model == null) { _none[r.Id] = r.Why; Log.Info("Rooms", $"{r.Id} stays shut: {r.Why}"); }
            else Build(r);
        }
        if ((_scan -= dt) <= 0) { _scan = 0.3; Scan(you.GlobalPosition); }

        Here = _loaded.Values.FirstOrDefault(i => Holds(i, you.GlobalPosition, i == Here));
        you.Indoors = Here != null;
        you.Through = Here != null || _loaded.Values.Any(i => i.Distance < 7 && AtTheDoor(i, you.GlobalPosition));
        if (Here != null)
        {
            var m = Here.Model;
            float y = you.GlobalPosition.Y;
            Storey = StoreyAt(Here, y);
            Room = m.RoomAt(Here.ToBuilding(you.GlobalPosition + Vector3.Up * 0.3f));
            if (_cutting != Here) { _cutting = Here; _cut = m.Top + 1; }
        }
        else Room = null;

        // the floors above go (and come back when you leave) in a moment, from the roof down
        if (_cutting != null && !_loaded.ContainsValue(_cutting)) { _cutting = null; Whole(); }
        if (_cutting is { } c)
        {
            var m = c.Model;
            float floor = m.Floor + Storey * m.StoreyHeight, target = Here == c ? floor + MathF.Min(m.StoreyHeight - 0.32f, Tallest) : m.Top + 1.5f;
            _cut = Mathf.Lerp(_cut, target, 1 - MathF.Exp(-11 * dt));
            if (Here != c && _cut > m.Top + 1) { _cutting = null; Whole(); }
            else
            {
                var at = new Vector4(c.Node.Position.X + c.MaskAt.X, c.Node.Position.Z + c.MaskAt.Y, 1 / c.MaskSize.X, 1 / c.MaskSize.Y);
                _facade.SetShaderParameter("inside_mask", c.Mask);
                _facade.SetShaderParameter("inside_frame", at);
                eye.Indoors(c.Mask, at);
                RenderingServer.GlobalShaderParameterSet("cut_room", new Vector4(_cut, floor, look.Walls == 0 ? 1 : 0, 1));
                (_floor, _low, _focus) = (floor, look.Walls == 0 && Here == c, you.GlobalPosition);
                _view = (-eye.Camera.Basis.Z with { Y = 0 }).Normalized();
            }
        }
        else eye.Indoors(null, Vector4.Zero);
        foreach (var i in _loaded.Values)
        {
            bool open = i != _cutting && Opened?.Invoke(i.Node.Position + new Vector3(i.Middle.X, 0, i.Middle.Y)) == true;
            i.Node.Visible = i == _cutting || i.Distance < 9 || open;        // through an open door you see the hall
            i.Mesh.SetInstanceShaderParameter("cut_y", i == _cutting ? _cut : 1e6f);
            var ground = new Vector2(i.Model.Floor, i.Model.Floor + MathF.Min(i.Model.StoreyHeight - 0.32f, Tallest));
            i.Mesh.SetInstanceShaderParameter("open_at", ground);
            int seen = i == _cutting ? Storey : 0;
            foreach (var (storey, show) in i.Pieces)
            {
                show.Visible = storey == seen;
                if (!show.Visible) continue;
                show.SetInstanceShaderParameter("cut_y", i == _cutting ? _cut : 1e6f);
                show.SetInstanceShaderParameter("open_at", ground);
            }
        }
        Doors(you);
    }

    /// <summary>A spot on the part of your building that isn't drawn now: the floors above you, and the walls in front of you where they
    /// stand low (the same rule as Air/room.gdshader).</summary>
    public bool Away(Vector3 at)
    {
        if (Opened?.Invoke(at) == true) return true;
        if (_cutting is not { } c) return false;
        bool low = _low && at.Y - _floor > 0.5f && ((at - _focus) with { Y = 0 }).Dot(_view) < -0.15f && ((at - _focus) with { Y = 0 }).Length() < 8;
        if (at.Y < _cut - 0.1f && !low) return false;
        float x = at.X - c.Node.Position.X - c.MaskAt.X, z = at.Z - c.Node.Position.Z - c.MaskAt.Y;
        return x > -0.5f && z > -0.5f && x < c.MaskSize.X + 0.5f && z < c.MaskSize.Y + 0.5f;
    }

    /// <summary>Nothing is cut.</summary>
    private void Whole()
    {
        _facade.SetShaderParameter("inside_frame", Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet("cut_room", new Vector4(1e6f, 0, 0, 0));
    }

    /// <summary>On the way up to a street door: the strip in front of it, as far as the longest flights of steps reach.</summary>
    private static bool AtTheDoor(Inside i, Vector3 at) => i.Model.Entrances.Any(e =>
    {
        var d = i.ToBuilding(at) - e.Position;
        float outward = d.X * e.Out.X + d.Z * e.Out.Z, along = MathF.Abs(d.X * -e.Out.Z + d.Z * e.Out.X);
        // against the wall only as wide as the door: wider, you could lean into the wall beside it and be squeezed out
        return along < (outward < 0.4f ? 0.55f : 1.1f) && outward > -0.5f && outward < 5 && d.Y < 1
            && d.Y > -0.45f - MathF.Max(0, outward) * 0.62f;       // on the steps, not on the ground beside or under them
    });

    /// <summary>You come in through a street door and no other way: the outline alone isn't enough, because a ground floor can be
    /// set back under it, and then a piece of the pavement lies inside the outline. Once in (<paramref name="already"/>) you stay
    /// in as long as you're in the outline, on a balcony or in the doorway.</summary>
    private static bool Holds(Inside i, Vector3 at, bool already)
    {
        var p = i.ToBuilding(at);
        var m = i.Model;
        bool By(NVec3 position, NVec3 way, float half, float back, float front, float low)
        {
            var d = p - position;
            float outward = d.X * way.X + d.Z * way.Z, along = MathF.Abs(d.X * -way.Z + d.Z * way.X);
            return along < half && outward > -back && outward < front && d.Y > -low && d.Y < 2.4f;
        }
        if (m.Entrances.Any(e => By(e.Position, e.Out, 0.55f, 0.4f, 1.1f, 0.6f))) return true;
        if (!already) return false;
        return p.Y > m.Floor - 1.5f && p.Y < m.Top + 1 && Polygon.Contains(m.Footprint, new NVec2(p.X, p.Z))
            || m.Balconies.Any(b => By(b.Position, b.Out, MathF.Max(0.8f, b.Width * 0.5f), 0.5f, b.Depth + 0.4f, 0.6f));
    }

    /// <summary>The street doors nearest you stand open (the facade's shader leaves them out), and balcony doors open as you
    /// come up to them from inside.</summary>
    private void Doors(Figure you)
    {
        var doors = _loaded.Values.OrderBy(i => i.Distance).SelectMany(i => i.Model.Entrances.Select(e => i.ToScene(e.Position + NVec3.UnitY * 1.15f - e.Out * 0.25f))).Take(4).ToList();
        for (int k = 0; k < 4; k++)
            RenderingServer.GlobalShaderParameterSet($"open_door{k}", k < doors.Count ? new Vector4(doors[k].X, doors[k].Y, doors[k].Z, 1.5f) : Vector4.Zero);
        var chest = you.GlobalPosition + Vector3.Up * 1.1f;
        RenderingServer.GlobalShaderParameterSet("player_near", Here != null ? new Vector4(chest.X, chest.Y, chest.Z, 2.2f) : Vector4.Zero);
    }

    // ---- coming and going ------------------------------------------------------------------------------------------------

    private void Scan(Vector3 at)
    {
        var (px, _, pz) = WorldOrigin.ToWorld(at);
        foreach (var (id, k) in Known)
        {
            double dx = px - k.X, dz = pz - k.Z;
            if (dx * dx + dz * dz > 500 * 500) { Known.TryRemove(id, out _); continue; }
            if (!Open.Contains(k.Shell.Style) || _loaded.ContainsKey(id) || _asked.Contains(id) || _none.ContainsKey(id)) continue;
            if (From(k.Shell.Outer, (float)dx, (float)dz) > Near) continue;
            _asked.Add(id);
            int from = _from;
            Task.Run(() =>
            {
                var r = Make(World, id, k.Shell, k.X, k.Z);
                if (from == _from) _ready.Enqueue(r);
            });
        }
        foreach (var i in _loaded.Values.ToList())
        {
            i.Distance = From(i.Model.Footprint, (float)(px - i.X), (float)(pz - i.Z));
            if (i.Distance < Far || i == Here) continue;
            i.Node.QueueFree();
            _loaded.Remove(i.Id);
        }
    }

    private static float From(IReadOnlyList<NVec2> ring, float x, float z)
    {
        var p = new NVec2(x, z);
        if (Polygon.Contains(ring, p)) return 0;
        float best = float.MaxValue;
        for (int i = 0; i < ring.Count; i++) best = MathF.Min(best, Polygon.DistanceToSegment(p, ring[i], ring[(i + 1) % ring.Count]));
        return best;
    }

    /// <summary>Worker thread: asks Tecton for the rooms and lays them out for Godot.</summary>
    private static Ready Make(BalticDrive.Map.MapWorld world, string id, Shell shell, double x, double z)
    {
        InteriorModel? m = null;
        string why = "";
        try { m = InteriorGenerator.Generate(shell, out why); }
        catch (Exception e) { why = e.Message; }
        if (m == null) return new Ready(id, null, x, z, new(), Array.Empty<Vector3>(), new(), Array.Empty<byte>(), default, default, why);

        var parts = new List<BadBuilding.Geometry.Mesh> { m.Mesh };
        var pieces = new Dictionary<(string, int), List<Transform3D>>();
        var rooms = m.Rooms.ToDictionary(r => r.Id);
        foreach (var f in m.Furniture)
        {
            var set = Furniture.Arrange(f, m.Frame, rooms.GetValueOrDefault(f.Room));
            if (set == null) { parts.Add(f.Shape); continue; }
            int storey = m.StoreyAt(f.Floor + 0.1f);
            foreach (var p in set) (pieces.TryGetValue((p.Model, storey), out var l) ? l : pieces[(p.Model, storey)] = new()).Add(p.At);
        }
        var surfaces = new List<(string, Vector3[], Vector3[], Vector2[])>();
        foreach (string role in parts.SelectMany(p => p.Groups.Keys).Distinct())
        {
            int count = parts.Sum(p => p.Groups.TryGetValue(role, out var g) ? g.Count : 0);
            if (count == 0) continue;
            var v = new Vector3[count]; var n = new Vector3[count]; var uv = new Vector2[count];
            int k = 0;
            foreach (var part in parts)
                if (part.Groups.TryGetValue(role, out var list))
                    foreach (int i in list)
                    {
                        var p = part.Positions[i]; var q = part.Normals[i];
                        v[k] = new Vector3(p.X, p.Y, p.Z); n[k] = new Vector3(q.X, q.Y, q.Z);
                        uv[k++] = MathF.Abs(q.Y) > 0.5f ? new Vector2(p.X * m.Frame.U.X + p.Z * m.Frame.U.Y, p.X * m.Frame.In.X + p.Z * m.Frame.In.Y) : new Vector2(p.X * -q.Z + p.Z * q.X, p.Y);
                    }
            for (int t = 0; t + 2 < count; t += 3)       // Godot's front is the other way round
            {
                (v[t + 1], v[t + 2]) = (v[t + 2], v[t + 1]); (n[t + 1], n[t + 2]) = (n[t + 2], n[t + 1]); (uv[t + 1], uv[t + 2]) = (uv[t + 2], uv[t + 1]);
            }
            surfaces.Add((role, v, n, uv));
        }

        var walls = new Vector3[m.Colliders.Count * 36];
        int n3 = 0;
        foreach (var c in m.Colliders)
        {
            Vector3 ax = new(c.AxisX.X, c.AxisX.Y, c.AxisX.Z), ay = new(c.AxisY.X, c.AxisY.Y, c.AxisY.Z), o = new(c.Centre.X, c.Centre.Y, c.Centre.Z);
            Vector3 az = ax.Cross(ay) * c.Half.Z;
            ax *= c.Half.X; ay *= c.Half.Y;
            Vector3 At(int i) => o + ((i & 1) != 0 ? ax : -ax) + ((i & 2) != 0 ? ay : -ay) + ((i & 4) != 0 ? az : -az);
            foreach (var (a, b, d, e) in new[] { (0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3) })
                foreach (int i in new[] { a, b, d, a, d, e }) walls[n3++] = At(i);
        }

        // where the facade belongs to this building: its outline and its balconies, as a small picture for the shaders
        var low = new NVec2(m.Footprint.Min(p => p.X) - Margin, m.Footprint.Min(p => p.Y) - Margin);
        var size = new NVec2(m.Footprint.Max(p => p.X) + Margin, m.Footprint.Max(p => p.Y) + Margin) - low;
        var mask = new byte[MaskSide * MaskSide];
        for (int j = 0; j < MaskSide; j++)
            for (int i = 0; i < MaskSide; i++)
            {
                var p = low + new NVec2((i + 0.5f) / MaskSide * size.X, (j + 0.5f) / MaskSide * size.Y);
                float away = From(m.Footprint, p.X, p.Y);
                // the eaves and gutters hang out further than the walls; only where no other building stands
                bool on = away < 0.35f || away < 1.1f && !world.InBuilding(x + p.X, z + p.Y, 0.05f);
                foreach (var b in m.Balconies)
                {
                    if (on) break;
                    var d = p - new NVec2(b.Position.X, b.Position.Z);
                    float outward = d.X * b.Out.X + d.Y * b.Out.Z, along = MathF.Abs(d.X * -b.Out.Z + d.Y * b.Out.X);
                    on = outward > -0.2f && outward < b.Depth + 0.45f && along < b.Width * 0.5f + 0.45f;
                }
                mask[j * MaskSide + i] = on ? (byte)255 : (byte)0;
            }
        return new Ready(id, m, x, z, surfaces, walls, pieces, mask, new Vector2(low.X, low.Y), new Vector2(size.X, size.Y), "");
    }

    public static List<(FurnitureItem Piece, string Loot)> SearchableIn(InteriorModel m)
    {
        var loot = m.Markers.Where(k => k.Kind.StartsWith("loot_")).ToDictionary(k => k.Id, k => k.Kind[5..]);
        return m.Furniture.Where(f => loot.ContainsKey(f.Id + ".loot")).Select(f => (f, loot[f.Id + ".loot"])).ToList();
    }

    private void Build(Ready r)
    {
        var m = r.Model!;
        var node = new Node3D { Visible = false };
        AddChild(node);
        WorldOrigin.Anchor(node, r.X, r.Z);
        var mesh = new ArrayMesh();
        var show = new MeshInstance3D { Mesh = mesh, Layers = Layer, CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided };
        node.AddChild(show);
        var body = new StaticBody3D { CollisionLayer = Bodies.Interior, CollisionMask = 0 };
        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(r.Walls);
        body.AddChild(new CollisionShape3D { Shape = shape });
        node.AddChild(body);
        var made = new Inside
        {
            Id = r.Id, Model = m, Searchable = SearchableIn(m), X = r.X, Z = r.Z, Node = node, Mesh = show, MaskAt = r.MaskAt, MaskSize = r.MaskSize, Distance = 20,
            Plan = r.Mask, Middle = Within(m),
            Mask = ImageTexture.CreateFromImage(Image.CreateFromData(MaskSide, MaskSide, false, Image.Format.L8, r.Mask)),
        };
        foreach (var ((model, storey), list) in r.Pieces)
        {
            var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Furniture.Get(model).Mesh, InstanceCount = list.Count };
            for (int i = 0; i < list.Count; i++) many.SetInstanceTransform(i, list[i]);
            var all = new MultiMeshInstance3D { Multimesh = many, MaterialOverride = _painted, Layers = Layer, Visible = false };
            node.AddChild(all);
            made.Pieces.Add((storey, all));
        }
        _loaded[r.Id] = made;
        foreach (var s in r.Surfaces) _uploads.Enqueue((made, mesh, s));
        Log.Info("Rooms", $"{r.Id}: {m.Rooms.Count} rooms on {m.Levels} storeys, {m.Furniture.Count} pieces of furniture");
    }

    /// <summary>The middle of the ground floor's biggest room: the middle of an outline may lie in its courtyard.</summary>
    private static Vector2 Within(InteriorModel m)
    {
        var r = m.Rooms.OrderBy(r => r.Storey).ThenByDescending(r => r.Area).First();
        return new Vector2(r.Centre.X, r.Centre.Z);
    }

    /// <summary>Puts waiting surfaces on the graphics card, a few milliseconds' worth a frame.</summary>
    private void Upload()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (_uploads.Count > 0 && watch.Elapsed.TotalMilliseconds < 3)
        {
            var (made, mesh, (role, v, n, uv)) = _uploads.Dequeue();
            if (!IsInstanceValid(made.Node)) continue;
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = v; arrays[(int)Godot.Mesh.ArrayType.Normal] = n; arrays[(int)Godot.Mesh.ArrayType.TexUV] = uv;
            MeshArrays.Add(mesh, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, Finish(made.Model, role));
        }
    }

    private ShaderMaterial Finish(InteriorModel m, string role)
    {
        var d = m.Materials.TryGetValue(role, out var def) ? def : new BadBuilding.Model.MaterialDef(role, new NVec3(0.6f), 0.9f, 0f);
        string key = $"{role} {d.Color}";
        if (_materials.TryGetValue(key, out var have)) return have;
        var mat = new ShaderMaterial { Shader = d.Alpha < 0.99f ? _glass : _solid };
        if (role is "glass" or "glass_block" or "balcony_door" or "door" or "door_leaf" or "shopfront") mat.SetShaderParameter("kept", true);
        mat.SetShaderParameter("colour", new Vector3(d.Color.X, d.Color.Y, d.Color.Z));
        mat.SetShaderParameter("strength", d.Alpha); mat.SetShaderParameter("rough", d.Roughness); mat.SetShaderParameter("metal", d.Metallic);
        mat.SetShaderParameter("finish", role is "parquet" ? 1 : role.Contains("tile") || role is "terrazzo" ? 2 : 0);
        return _materials[key] = mat;
    }
}
