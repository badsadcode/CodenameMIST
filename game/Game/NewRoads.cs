using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;
using Roadworks;
using Roadworks.Geometry;
using Roadworks.Planning;
using Roadworks.Recipes;
using Surface = Roadworks.Recipes.Surface;

namespace Mist;

/// <summary>
/// A test: roads, pavements, car parks and squares made by Roadworks, where we have a recipe for the place (game/Data/roads). There
/// they replace Baltic Drive's: the changed copies of its files (tools/borrow.py, CODE) ask here which of its roads to leave out,
/// how the ground and the posts make room, and take our surfaces into the squares it streams.
/// A place takes some seconds to build, so it is done ahead in the background and kept in user://roads.
/// </summary>
public static class NewRoads
{
    /// <summary>The look menu's switch. Whoever changes it has the streets loaded again.</summary>
    public static volatile bool On = true;

    /// <summary>Change it when what is kept on disk changes.</summary>
    private const int Format = 5;
    /// <summary>How high the road's surface lies over the ground that Baltic Drive levels for it.</summary>
    private const float Bias = 0.10f;
    private const float Square = MapContentStreamer.CellSize;
    private const double Raster = 0.5, Far = 4;

    private enum Is : byte { Nothing, Walked, Driven, Grass }

    private sealed class Place
    {
        public string Name = "", File = "";
        public double X, Z;                       // where the recipe's [0, 0] lies in the world
        public double MinX, MinZ, MaxX, MaxZ;     // the piece's reach, world metres
        public Task? Building;
        // the piece as a picture, two spots a metre: what is there, how high it is raised (cm), how far it is to it (8ths of a metre)
        public int W, H;
        public byte[] Kind = [], Lift = [], Away = [];
        public byte[] Deck = [];                 // where our bridges are: 1 where one walks, 2 where one drives
        public readonly Dictionary<(long, long), MeshData> Hard = new(), Lawn = new();

        public int Spot(double x, double z)
        {
            int i = (int)Math.Floor((x - MinX) / Raster), j = (int)Math.Floor((z - MinZ) / Raster);
            return i < 0 || j < 0 || i >= W || j >= H ? -1 : j * W + i;
        }
    }

    private static List<Place>? _known;
    private static volatile Place[] _ready = [];

    // ---- what the rest of the world asks ---------------------------------------------------------------------------------

    /// <summary>How far it is to our roads (0: on them), what is there and how high it is raised.</summary>
    private static double Away(double x, double z, out Is kind, out float lift)
    {
        kind = Is.Nothing; lift = 0;
        if (!On) return Far;
        foreach (var p in _ready)
        {
            int s = p.Spot(x, z);
            if (s < 0) continue;
            kind = (Is)p.Kind[s]; lift = p.Lift[s] / 100f;
            return p.Away[s] / 8.0;
        }
        return Far;
    }

    /// <summary>On our roads, or right beside them.</summary>
    public static bool Here(double x, double z) => Away(x, z, out _, out _) < 1.5;

    public static bool OnIt(double x, double z) => Away(x, z, out _, out _) <= 0;

    /// <summary>Whether a piece of one of Baltic Drive's roads or tram tracks is left out. Tunnels stay its own for now, and so do
    /// lanes that Roadworks has none for.</summary>
    public static bool Replace(double x, double z, MapRoad road) => (road.IsTram || !road.IsRail) && (road.IsBridge ? Bridged(x, z) : road.Layer >= 0 && Here(x, z));

    /// <summary>One of our bridges passes here.</summary>
    public static bool Bridged(double x, double z) => Decked(x, z) != 0;

    private static byte Decked(double x, double z)
    {
        if (On) foreach (var p in _ready) if (p.Spot(x, z) is >= 0 and var s) return p.Deck[s];
        return 0;
    }

    /// <summary>A lamp or a tram's pole on one of our bridges: how high it stands, and off the carriageway, up to 4 m away. NaN:
    /// there is no bridge, or it stays above <paramref name="below"/>, the wire the pole is for.</summary>
    public static float OnDeck(MapContext ctx, ref float x, ref float z, float below = float.MaxValue)
    {
        if (!Bridged(ctx.Ox + x, ctx.Oz + z)) return float.NaN;
        var (px, pz) = (x, z);
        for (float r = 0; r <= 4 && Decked(ctx.Ox + px, ctx.Oz + pz) != 1; r += 0.5f)
            for (int i = 0; i < 16; i++)
            {
                float a = i * MathF.Tau / 16;
                (px, pz) = (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
                if (Decked(ctx.Ox + px, ctx.Oz + pz) == 1) break;
            }
        if (Decked(ctx.Ox + px, ctx.Oz + pz) != 1) (px, pz) = (x, z);
        float near = float.MaxValue, deck = float.NaN;
        foreach (var s in ctx.Segs)
        {
            if (!s.Road.IsBridge || s.Road.IsRail && !s.Road.IsTram) continue;
            float d = s.Distance(px, pz, out float u) - (s.Road.IsTram ? 0 : s.Hw), h = s.Ya + (s.Yb - s.Ya) * u;
            if (d < near && h < below) { near = d; deck = h + Bias; }
        }
        if (!float.IsNaN(deck)) (x, z) = (px, pz);
        return deck;
    }

    /// <summary>Inside an old square or yard that stays: its ground keeps out of the way as before, and nothing grows on it.</summary>
    public static bool Kept(MapContext ctx, float lx, float lz)
    {
        foreach (var r in ctx.Junctions)
            if ((r.J.Paved || r.J.Pedestrian) && !r.J.Elevated && !r.J.Ghost && r.J.Contains(lx - r.OffX, lz - r.OffZ) && !Here(ctx.Ox + r.OffX + r.J.Cx, ctx.Oz + r.OffZ + r.J.Cz)) return true;
        return false;
    }

    /// <summary>The ground: out of the way under our surfaces when it is drawn, at their height when somebody asks where to stand.</summary>
    public static void Ground(double x, double z, float depress, ref float h, ref float dirt)
    {
        double away = Away(x, z, out var kind, out float lift);
        if (away >= 1.25) return;
        if (depress > 0) h -= depress * (1 - MapContext.Smooth(0.15f, 1.25f, (float)away));
        else if (away <= 0) h += Bias + lift;
        if (away <= 0) dirt = kind == Is.Grass ? 0 : 1;
    }

    /// <summary>Moves a post off the carriageway, to the nearest spot up to 4 m away. False: there is none.</summary>
    public static bool StepOff(double ox, double oz, ref float x, ref float z)
    {
        bool Free(double px, double pz) => !Driven(px, pz) && !Driven(px + 0.3, pz) && !Driven(px - 0.3, pz) && !Driven(px, pz + 0.3) && !Driven(px, pz - 0.3);
        if (Free(ox + x, oz + z)) return true;
        for (float r = 0.5f; r <= 4; r += 0.5f)
            for (int i = 0; i < 16; i++)
            {
                float a = i * MathF.Tau / 16, px = x + MathF.Cos(a) * r, pz = z + MathF.Sin(a) * r;
                if (!Free(ox + px, oz + pz)) continue;
                (x, z) = (px, pz);
                return true;
            }
        return false;
    }

    private static bool Driven(double x, double z) { Away(x, z, out var kind, out _); return kind == Is.Driven; }

    /// <summary>Whether a tree may stand there: a mapped one also in a pavement, a made-up one keeps its distance.</summary>
    public static bool Grows(double x, double z, bool scattered) => scattered ? Away(x, z, out _, out _) > 2 : !Driven(x, z);

    /// <summary>Puts our surfaces into the square that is being made (on a worker thread).</summary>
    public static void AddTo(double ox, double oz, MapChunkGeometry geo)
    {
        if (!On) return;
        var key = ((long)Math.Round(ox / Square), (long)Math.Round(oz / Square));
        foreach (var p in _ready)
        {
            if (!p.Hard.TryGetValue(key, out var m)) continue;
            int first = geo.Roads.V.Count;
            geo.Roads.V.AddRange(m.V); geo.Roads.N.AddRange(m.N); geo.Roads.UV.AddRange(m.UV); geo.Roads.UV2.AddRange(m.UV2); geo.Roads.C.AddRange(m.C);
            foreach (int i in m.I) geo.Roads.I.Add(first + i);
            Solid(m, geo);
            if (p.Lawn.TryGetValue(key, out var l)) Solid(l, geo);
        }
        static void Solid(MeshData m, MapChunkGeometry geo)
        {
            if (geo.PavedFaces == null) return;
            for (int t = 0; t < m.I.Count; t += 3)
                if (m.UV2[m.I[t]].X is < 150000 or (> 250000 and < 350000)) for (int k = 0; k < 3; k++) geo.PavedFaces.Add(m.V[m.I[t + k]]);     // not the paint and the rails
        }
    }

    private static Material? _lawn;

    /// <summary>The grass in medians and verges: it looks like the ground round it. Main thread.</summary>
    public static ArrayMesh? Lawns((long, long) key)
    {
        if (!On) return null;
        foreach (var p in _ready) if (p.Lawn.TryGetValue(key, out var m)) return m.ToMesh(_lawn ??= GD.Load<Material>("res://Shaders/terrain.tres"));
        return null;
    }

    // ---- building --------------------------------------------------------------------------------------------------------

    /// <summary>Sees to it that the roads round a spot are there, or on their way. True: nothing to wait for.</summary>
    public static bool Prepare(MapWorld world, double x, double z, double within)
    {
        if (!On) return true;
        _known ??= Find();
        bool ready = true;
        foreach (var p in _known)
        {
            double dx = Math.Max(0, Math.Abs(x - p.X) - 900), dz = Math.Max(0, Math.Abs(z - p.Z) - 900);
            if (dx * dx + dz * dz > within * within) continue;
            p.Building ??= Task.Run(() => Make(world, p));
            ready &= p.Building.IsCompleted;
        }
        return ready;
    }

    private static List<Place> Find()
    {
        var found = new List<Place>();
        string dir = ProjectSettings.GlobalizePath("res://Data/roads");
        if (!Directory.Exists(dir)) return found;
        foreach (string f in Directory.GetFiles(dir, "*.recipe.json").Order())
        {
            // only where it is, for now: the rest is read when somebody comes near
            var place = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f)).RootElement.GetProperty("place");
            found.Add(new Place { Name = Path.GetFileName(f).Replace(".recipe.json", ""), File = f, X = place.GetProperty("east").GetDouble(), Z = -place.GetProperty("north").GetDouble() });
        }
        return found;
    }

    private static void Make(MapWorld world, Place p)
    {
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            string text = File.ReadAllText(p.File);
            string mark = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{Format} {Roadbuilder.Version} {world.Data.Name} {text}")))[..12];
            string kept = Path.Combine(ProjectSettings.GlobalizePath("user://roads"), $"{p.Name}_{mark}.bin");
            bool had = Read(p, kept);
            if (!had) { Build(world, p, RecipeFile.Parse(text)); Write(p, kept); }
            lock (typeof(NewRoads)) _ready = [.. _ready, p];
            GD.Print($"[NewRoads] {p.Name}: {(had ? "read" : "built")} in {watch.Elapsed.TotalSeconds:F1} s, {p.Hard.Values.Concat(p.Lawn.Values).Sum(m => m.I.Count) / 3} triangles in {p.Hard.Count} squares");
        }
        // then the old roads stay, as everywhere else
        catch (Exception e) { GD.PushError($"[NewRoads] {p.Name}: {e}"); }
    }

    /// <summary>The ground as Baltic Drive levels it for its own roads (they follow the same lines as ours), measured once at every
    /// metre: Roadworks asks for it many million times.</summary>
    private sealed class Levelled
    {
        private const int Block = 32;
        private readonly int _w, _h;
        private readonly double _x0, _z0;
        private readonly float[] _at, _deck;

        public Levelled(MapWorld world, Place p, Recipe recipe)
        {
            var all = recipe.Nodes.Select(n => n.At).Concat(recipe.Roads.SelectMany(r => r.Via)).Concat(recipe.Areas.SelectMany(a => a.Outline)).ToList();
            _x0 = Math.Floor(all.Min(a => a.X)) - 50; _z0 = Math.Floor(all.Min(a => a.Z)) - 50;
            _w = ((int)(all.Max(a => a.X) - _x0) + 50) / Block + 1; _h = ((int)(all.Max(a => a.Z) - _z0) + 50) / Block + 1;      // in blocks
            var at = _at = new float[_w * Block * _h * Block]; var deck = _deck = new float[at.Length];
            var (w, x0, z0) = (_w, p.X + _x0, p.Z + _z0);
            // half the machine: somebody may be walking about meanwhile
            Parallel.For(0, _w * _h, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount / 2) }, () => new MapContext(world), (b, _, ctx) =>
            {
                int bx = b % w * Block, bz = b / w * Block;
                ctx.Reset(x0 + bx, z0 + bz, 0, 0, Block, Block, withPoints: false);
                for (int j = 0; j < Block; j++)
                    for (int i = 0; i < Block; i++)
                    {
                        int s = (bz + j) * w * Block + bx + i;
                        at[s] = ctx.Height(i, j, 0, out float _);
                        // the deck of the nearest bridge, as high as the map has it: that is what its ramps lead up to
                        (deck[s], float near) = (float.NaN, 8);
                        foreach (var r in ctx.Segs)
                        {
                            if (!r.Road.IsBridge || r.Road.IsRail && !r.Road.IsTram) continue;
                            float d = r.Distance(i, j, out float u) - (r.Road.IsTram ? 0 : r.Hw);
                            if (d < near) { near = d; deck[s] = r.Ya + (r.Yb - r.Ya) * u; }
                        }
                    }
                return ctx;
            }, _ => { });
        }

        public double At(double x, double z) => Between(_at, x, z);

        /// <summary>How high a bridge's deck is there; nothing away from bridges.</summary>
        public double? Deck(double x, double z) => Between(_deck, x, z) is var h && double.IsNaN(h) ? null : h;

        private double Between(float[] grid, double x, double z)
        {
            int side = _w * Block;
            double fx = Math.Clamp(x - _x0, 0, side - 1.001), fz = Math.Clamp(z - _z0, 0, _h * Block - 1.001);
            int i = (int)fx, j = (int)fz, s = j * side + i;
            double a = fx - i, b = fz - j;
            return (grid[s] * (1 - a) + grid[s + 1] * a) * (1 - b) + (grid[s + side] * (1 - a) + grid[s + side + 1] * a) * b;
        }
    }

    private static void Build(MapWorld world, Place p, Recipe recipe)
    {
        // Baltic Drive has sunk roads at depths of its own; until our tunnels fit those, its own stay, and the street is cut straight
        // off where they begin
        var off = recipe.Roads.Where(r => r.Structure == Structure.Tunnel).ToList();
        var ends = off.SelectMany(r => new[] { r.From, r.To }).ToHashSet();
        recipe.Roads.RemoveAll(off.Contains);
        foreach (var n in recipe.Nodes)
            if (ends.Contains(n.Id) && recipe.Roads.Count(r => r.From == n.Id || r.To == n.Id) == 1) n.Kind = NodeKind.OpenEnd;
        var used = recipe.Roads.SelectMany(r => new[] { r.From, r.To }).ToHashSet();
        recipe.Nodes.RemoveAll(n => !used.Contains(n.Id));

        var ground = new Levelled(world, p, recipe);
        var result = Roadbuilder.Build(recipe, null, ground.At, ground.Deck);
        Draw(p, result, ground);
        var way = new Ways(recipe);
        foreach (var part in result.Meshes)
        {
            bool lawn = part.Material.EndsWith("_grass");
            var (color, flag, slabs) = Looks(part.Material);
            for (int t = 0; t < part.Indices.Count; t += 3)
            {
                Span<int> at = [part.Indices[t], part.Indices[t + 1], part.Indices[t + 2]];
                var mid = (part.Positions[at[0]] + part.Positions[at[1]] + part.Positions[at[2]]) / 3;
                // the pavement of a road below climbs the bank where a bridge begins: not up through the deck
                if (part.Layer == "ground" && Covered(p, p.X + mid.X, p.Z + mid.Z) && ground.Deck(mid.X, mid.Z) is { } deck
                    && Math.Max(part.Positions[at[0]].Y, Math.Max(part.Positions[at[1]].Y, part.Positions[at[2]].Y)) > deck - 0.4) continue;
                var key = ((long)Math.Floor((p.X + mid.X) / Square), (long)Math.Floor((p.Z + mid.Z) / Square));
                var into = lawn ? p.Lawn : p.Hard;
                if (!into.TryGetValue(key, out var m)) into[key] = m = new MeshData();
                float ox = (float)(p.X - key.Item1 * (double)Square), oz = (float)(p.Z - key.Item2 * (double)Square);
                // pavement slabs lie along the street they belong to, those of a square along the map
                var along = slabs && !part.Material.StartsWith("square") ? way.Along(mid.X, mid.Z) : new Vector2(0, 1);
                int first = m.V.Count;
                foreach (int i in at)
                {
                    var (v, n) = (part.Positions[i], part.Normals[i]);
                    var uv = part.Material == "track_gravel" ? new Vector2(part.Uv[i].X, part.Uv[i].Y) : slabs ? new Vector2(v.X * along.Y - v.Z * along.X, v.X * along.X + v.Z * along.Y) : new Vector2(v.X * 0.4f, v.Z * 1.2f);
                    if (lawn) m.Add(new(v.X + ox, v.Y + Bias, v.Z + oz), new(n.X, n.Y, n.Z), Vector2.Zero, Vector2.Zero, Turf);
                    else m.Add(new(v.X + ox, v.Y + Bias, v.Z + oz), new(n.X, n.Y, n.Z), uv, new Vector2(flag, 0), color);
                }
                var up = part.Normals[at[0]];
                m.Tri(first, first + 1, first + 2, new(up.X, up.Y, up.Z));
            }
        }
    }

    /// <summary>Well under one of the piece's bridges, not just at its edge.</summary>
    private static bool Covered(Place p, double x, double z)
    {
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                if (p.Spot(x + i * Raster, z + j * Raster) is var s && (s < 0 || p.Deck[s] == 0)) return false;
        return true;
    }

    private static readonly Color Turf = new(0.05f, 0, 0, 0);      // a little forest floor, as on a lawn (Shaders/terrain.gdshader)
    private static Color Code(float kind) => new(kind, 0, 1, 2 / 255f);

    /// <summary>Which of the road shader's surfaces a material is (Shaders/map_road.gdshader and tools/borrow.py, ROAD).</summary>
    private static (Color Color, float Flag, bool Slabs) Looks(string material)
    {
        const float surface = 100000, paint = 200000, red = 300000, rail = 400000;
        if (material == "marking_white") return (Code(0), paint, false);
        if (material == "rail") return (Code(0.75f), rail, false);
        if (material == "track_gravel") return (Code(1), surface, false);      // ballast, with sleepers
        if (material.StartsWith("bike_lane")) return (Code(0), red, false);
        if (material is "kerb" or "parapet" || material.EndsWith("concrete")) return (Code(0.25f), surface, false);
        if (material.EndsWith("_paving") || material.EndsWith("_cobble")) return (Code(0.89f), surface, true);
        if (material.EndsWith("_gravel") || material.EndsWith("_dirt")) return (Code(0.5f), surface, false);
        return (Code(0), surface, false);
    }

    /// <summary>Which way the nearest street runs.</summary>
    private sealed class Ways
    {
        private const float Side = 32;
        private readonly Dictionary<(int, int), List<(Vector2 A, Vector2 B)>> _near = new();

        public Ways(Recipe recipe)
        {
            var at = recipe.Nodes.ToDictionary(n => n.Id, n => n.At);
            foreach (var r in recipe.Roads)
            {
                P2[] line = [at[r.From], .. r.Via, at[r.To]];
                for (int i = 1; i < line.Length; i++)
                {
                    var (a, b) = (new Vector2((float)line[i - 1].X, (float)line[i - 1].Z), new Vector2((float)line[i].X, (float)line[i].Z));
                    if (a.DistanceTo(b) < 0.1f) continue;
                    for (int cx = Cell(MathF.Min(a.X, b.X) - Side / 2); cx <= Cell(MathF.Max(a.X, b.X) + Side / 2); cx++)
                        for (int cz = Cell(MathF.Min(a.Y, b.Y) - Side / 2); cz <= Cell(MathF.Max(a.Y, b.Y) + Side / 2); cz++)
                        {
                            if (!_near.TryGetValue((cx, cz), out var l)) _near[(cx, cz)] = l = new();
                            l.Add((a, b));
                        }
                }
            }
        }

        private static int Cell(float v) => (int)MathF.Floor(v / Side);

        public Vector2 Along(float x, float z)
        {
            var (p, best, way) = (new Vector2(x, z), float.MaxValue, new Vector2(0, 1));
            if (!_near.TryGetValue((Cell(x), Cell(z)), out var l)) return way;
            foreach (var (a, b) in l)
            {
                float d = Geometry2D.GetClosestPointToSegment(p, a, b).DistanceSquaredTo(p);
                if (d < best) { best = d; way = (b - a).Normalized(); }
            }
            return way;
        }
    }

    /// <summary>The plan as a picture that can be asked quickly: the ground, the posts and the trees ask many thousand times.</summary>
    private static void Draw(Place p, RoadworksResult result, Levelled ground)
    {
        var plan = result.Plan;
        double x0 = plan.Vertices.Min(v => v.X) / Mm.PerMetre - 8, z0 = plan.Vertices.Min(v => v.Z) / Mm.PerMetre - 8;
        double x1 = plan.Vertices.Max(v => v.X) / Mm.PerMetre + 8, z1 = plan.Vertices.Max(v => v.Z) / Mm.PerMetre + 8;
        (p.MinX, p.MinZ, p.MaxX, p.MaxZ) = (p.X + x0, p.Z + z0, p.X + x1, p.Z + z1);
        p.W = (int)Math.Ceiling((x1 - x0) / Raster); p.H = (int)Math.Ceiling((z1 - z0) / Raster);
        p.Kind = new byte[p.W * p.H]; p.Lift = new byte[p.W * p.H]; p.Away = new byte[p.W * p.H];
        p.Deck = new byte[p.W * p.H];
        foreach (var layer in result.Layers)
        {
            bool bridge = layer.Name.StartsWith("bridge");
            if (!bridge && layer.Name != "ground") continue;
            plan = layer.Plan;
            for (int t = 0; t < plan.Triangles.Count; t++)
            {
                var own = plan.Owner[t];
                if (own.Kind == Kind.Outside) continue;
                bool track = own.Name.StartsWith("track");
                var kind = track ? Is.Driven : own.Surface == Surface.Grass && !own.Driven && own.Kind != Kind.Kerb ? Is.Grass : own.Driven ? Is.Driven : Is.Walked;
                var (ia, ib, ic) = plan.Triangles[t];
                var (a, b, c) = (plan.Vertices[ia].ToP2(), plan.Vertices[ib].ToP2(), plan.Vertices[ic].ToP2());
                double area = (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
                if (Math.Abs(area) < 1e-9) continue;
                byte lift = own.Raised ? (byte)Math.Clamp((plan.Lift[ia] + plan.Lift[ib] + plan.Lift[ic]) / 3 * 100, 0, 255) : (byte)0;
                int I(double x) => (int)Math.Floor((x - x0) / Raster - 0.5);
                int J(double z) => (int)Math.Floor((z - z0) / Raster - 0.5);
                int i0 = Math.Max(0, I(Math.Min(a.X, Math.Min(b.X, c.X)))), i1 = Math.Min(p.W - 1, I(Math.Max(a.X, Math.Max(b.X, c.X))) + 1);
                int j0 = Math.Max(0, J(Math.Min(a.Z, Math.Min(b.Z, c.Z)))), j1 = Math.Min(p.H - 1, J(Math.Max(a.Z, Math.Max(b.Z, c.Z))) + 1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        double x = x0 + (i + 0.5) * Raster, z = z0 + (j + 0.5) * Raster;
                        if (((b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X)) / area < 0 || ((c.X - b.X) * (z - b.Z) - (c.Z - b.Z) * (x - b.X)) / area < 0
                            || ((a.X - c.X) * (z - c.Z) - (a.Z - c.Z) * (x - c.X)) / area < 0) continue;
                        // where a bridge begins it still lies on the ground, which has to make room as under a street
                        if (bridge) p.Deck[j * p.W + i] = (byte)(kind == Is.Driven ? 2 : 1);
                        if (!bridge || ground.Deck(x, z) is { } deck && Math.Abs(deck - ground.At(x, z)) < 1) { p.Kind[j * p.W + i] = (byte)kind; p.Lift[j * p.W + i] = lift; }
                    }
            }
        }
        // how far to the nearest of it, in two sweeps (4 a step, 6 a slanting one: 8ths of a metre, near enough)
        const int most = (int)(Far * 8);
        for (int s = 0; s < p.Away.Length; s++) p.Away[s] = p.Kind[s] == 0 ? (byte)most : (byte)0;
        void Relax(int s, int i, int j, int di, int dj, int step)
        {
            if (i + di < 0 || i + di >= p.W || j + dj < 0 || j + dj >= p.H) return;
            int d = p.Away[s + dj * p.W + di] + step;
            if (d < p.Away[s]) p.Away[s] = (byte)d;
        }
        for (int j = 0; j < p.H; j++)
            for (int i = 0; i < p.W; i++) { int s = j * p.W + i; Relax(s, i, j, -1, 0, 4); Relax(s, i, j, 0, -1, 4); Relax(s, i, j, -1, -1, 6); Relax(s, i, j, 1, -1, 6); }
        for (int j = p.H - 1; j >= 0; j--)
            for (int i = p.W - 1; i >= 0; i--) { int s = j * p.W + i; Relax(s, i, j, 1, 0, 4); Relax(s, i, j, 0, 1, 4); Relax(s, i, j, 1, 1, 6); Relax(s, i, j, -1, 1, 6); }
    }

    // ---- kept for next time ----------------------------------------------------------------------------------------------

    private static void Write(Place p, string file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string part = $"{file}.{OS.GetProcessId()}";
            using (var w = new BinaryWriter(new System.IO.Compression.BrotliStream(File.Create(part), System.IO.Compression.CompressionLevel.Fastest)))
            {
                w.Write(p.MinX); w.Write(p.MinZ); w.Write(p.MaxX); w.Write(p.MaxZ); w.Write(p.W); w.Write(p.H);
                w.Write(p.Kind); w.Write(p.Lift); w.Write(p.Away); w.Write(p.Deck);
                foreach (var all in new[] { p.Hard, p.Lawn })
                {
                    w.Write(all.Count);
                    foreach (var ((kx, kz), m) in all)
                    {
                        w.Write(kx); w.Write(kz); w.Write(m.V.Count);
                        for (int i = 0; i < m.V.Count; i++)
                        {
                            w.Write(m.V[i].X); w.Write(m.V[i].Y); w.Write(m.V[i].Z); w.Write(m.UV[i].X); w.Write(m.UV[i].Y);
                            for (int k = 0; k < 3; k++) w.Write((short)(m.N[i][k] * 32000));
                            w.Write((byte)(m.UV2[i].X / 100000)); w.Write((byte)(m.C[i].R * 100));
                            w.Write((byte)(m.I[i] - i / 3 * 3));      // every triangle has its own three points
                        }
                    }
                }
            }
            File.Move(part, file, true);
            foreach (string old in Directory.GetFiles(Path.GetDirectoryName(file)!, p.Name + "_*.bin")) if (Path.GetFileName(old) != Path.GetFileName(file)) File.Delete(old);
        }
        catch (IOException e) { GD.Print($"[NewRoads] couldn't keep {file}: {e.Message}"); }      // it is built again next time
    }

    private static bool Read(Place p, string file)
    {
        if (!File.Exists(file)) return false;
        try
        {
            using var r = new BinaryReader(new System.IO.Compression.BrotliStream(File.OpenRead(file), System.IO.Compression.CompressionMode.Decompress));
            p.MinX = r.ReadDouble(); p.MinZ = r.ReadDouble(); p.MaxX = r.ReadDouble(); p.MaxZ = r.ReadDouble(); p.W = r.ReadInt32(); p.H = r.ReadInt32();
            p.Kind = r.ReadBytes(p.W * p.H); p.Lift = r.ReadBytes(p.W * p.H); p.Away = r.ReadBytes(p.W * p.H); p.Deck = r.ReadBytes(p.W * p.H);
            foreach (var all in new[] { p.Hard, p.Lawn })
                for (int squares = r.ReadInt32(); squares > 0; squares--)
                {
                    var key = (r.ReadInt64(), r.ReadInt64());
                    var m = all[key] = new MeshData();
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        float F() => r.ReadSingle();
                        float S() => r.ReadInt16() / 32000f;
                        var (v, uv, nrm) = (new Vector3(F(), F(), F()), new Vector2(F(), F()), new Vector3(S(), S(), S()));
                        float flag = r.ReadByte() * 100000f, kind = r.ReadByte() / 100f;
                        m.Add(v, nrm, uv, new(flag, 0), all == p.Lawn ? Turf : Code(kind));
                        m.I.Add(m.I.Count / 3 * 3 + r.ReadByte());
                    }
                }
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException)
        {
            p.Hard.Clear(); p.Lawn.Clear();
            return false;
        }
    }
}
