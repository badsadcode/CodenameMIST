using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;
using Roadworks;
using Roadworks.Geometry;
using Roadworks.Osm;
using Roadworks.Planning;
using Roadworks.Recipes;
using Surface = Roadworks.Recipes.Surface;

namespace Mist;

/// <summary>
/// Roads, pavements, car parks, squares, tram tracks and bridges made by Roadworks, everywhere in Poland. They replace Baltic
/// Drive's: the changed copies of its files (tools/borrow.py, CODE) ask here which of its roads to leave out, how the ground and the
/// posts make room, and take our surfaces into the squares it streams.
/// They are made while you play, in pieces of 256 m, well before you get there. Each is built from the street lines (RoadStore) of
/// a little more than its own square and then trimmed, so that it meets its neighbours: what a road looks like somewhere only depends
/// on what is within a few dozen metres (D69).
/// </summary>
public static class NewRoads
{
    /// <summary>The look menu's switch. Whoever changes it has the streets loaded again.</summary>
    public static volatile bool On = true;

    /// <summary>How high the road's surface lies over the ground that Baltic Drive levels for it.</summary>
    private const float Bias = 0.10f;
    private const float Square = MapContentStreamer.CellSize;
    private const double Raster = 0.5, Far = 4;
    private const double Side = 2 * Square, Margin = 60, Rim = 8;       // a piece; how much more is built; how much more is drawn as a picture
    private const double Lap = 0.01;                                    // neighbours lie this far over each other, against hairlines

    private enum Is : byte { Nothing, Walked, Driven, Grass }

    private sealed class Piece
    {
        public int X, Z;                          // which one: its corner is at X * Side, Z * Side
        public Task? Building;
        public bool Empty = true;                 // no roads here
        // the piece as a picture, two spots a metre: what is there, how far it is to it (8ths of a metre), and how much higher than the
        // bare ground the nearest of it lies (cm)
        public const int W = (int)((Side + 2 * Rim) / Raster);
        public byte[] Kind = [], Away = [];
        public short[] Rise = [];
        public byte[] Deck = [];                 // where our bridges are: 1 where one walks, 2 where one drives
        public readonly Dictionary<(long, long), MeshData> Hard = new(), Lawn = new();

        public int Spot(double x, double z)
        {
            int i = (int)Math.Floor((x - X * Side + Rim) / Raster), j = (int)Math.Floor((z - Z * Side + Rim) / Raster);
            return i < 0 || j < 0 || i >= W || j >= W ? -1 : j * W + i;
        }
    }

    private static RoadStore? _store;
    private static bool _opened;
    private static readonly Dictionary<(int, int), Piece> _pieces = new();         // main thread only
    // those that are ready, as a table that repeats every 64 pieces (16 km): it is asked many thousand times by many threads
    private const int Around = 64;
    private static readonly Piece?[] _ready = new Piece?[Around * Around];

    private static int Index(double v) => (int)Math.Floor(v / Side);

    private static Piece? At(double x, double z) => At(Index(x), Index(z));

    private static Piece? At(int px, int pz) => On && Volatile.Read(ref _ready[(pz & Around - 1) * Around + (px & Around - 1)]) is { } p && p.X == px && p.Z == pz ? p : null;

    // ---- what the rest of the world asks ---------------------------------------------------------------------------------

    /// <summary>How far it is to our roads (0: on them), what is there and how high it is raised.</summary>
    private static double Away(double x, double z, out Is kind, out float lift)
    {
        kind = Is.Nothing; lift = 0;
        if (At(x, z) is not { Empty: false } p) return Far;
        int s = p.Spot(x, z);
        kind = (Is)p.Kind[s]; lift = p.Rise[s] / 100f;
        return p.Away[s] / 8.0;
    }

    /// <summary>How far it is to our roads (m; far off: a lot).</summary>
    public static float Gap(double x, double z) => (float)Away(x, z, out _, out _);

    /// <summary>On our roads, or right beside them.</summary>
    public static bool Here(double x, double z) => Away(x, z, out _, out _) < 1.5;

    /// <summary>What one walks on there, for the ears; null: not on our roads.</summary>
    public static string? Underfoot(double x, double z) => Away(x, z, out var kind, out _) > 0 ? null : kind switch { Is.Driven => "asphalt", Is.Walked => "paving", Is.Grass => "grass", _ => null };

    public static bool OnIt(double x, double z) => Away(x, z, out _, out _) <= 0;

    /// <summary>Whether a piece of one of Baltic Drive's roads or tram tracks is left out. Tunnels stay its own for now, and so do
    /// lanes that Roadworks has none for.</summary>
    public static bool Replace(double x, double z, MapRoad road) => (road.IsTram || !road.IsRail) && (road.IsBridge ? Bridged(x, z) : road.Layer >= 0 && Here(x, z));

    /// <summary>One of our bridges passes here.</summary>
    public static bool Bridged(double x, double z) => Decked(x, z) != 0;

    private static byte Decked(double x, double z) => At(x, z) is { Empty: false } p ? p.Deck[p.Spot(x, z)] : (byte)0;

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

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MapJunction, object> _instead = new();

    /// <summary>Whether one of Baltic Drive's junctions, squares or yards is left out because ours lie there. A street of ours across
    /// the middle of a square isn't enough: most of the square has to be ours.</summary>
    public static bool Instead(MapContext ctx, MapJunctionRef r)
    {
        if (!On) return false;
        var j = r.J;
        double ox = ctx.Ox + r.OffX, oz = ctx.Oz + r.OffZ;
        if (j.Elevated) return Bridged(ox + j.Cx, oz + j.Cz);
        if (!j.Paved && !j.Pedestrian) return Here(ox + j.Cx, oz + j.Cz);
        if (_instead.TryGetValue(j, out var known)) return (bool)known;
        int inside = 0, ours = 0; bool sure = true;
        const int n = 12;
        for (int a = 0; a < n; a++)
            for (int b = 0; b < n; b++)
            {
                float x = j.MinX + (j.MaxX - j.MinX) * (a + 0.5f) / n, z = j.MinZ + (j.MaxZ - j.MinZ) * (b + 0.5f) / n;
                if (!j.Contains(x, z)) continue;
                inside++;
                if (OnIt(ox + x, oz + z)) ours++;
                else if (At(ox + x, oz + z) == null) sure = false;      // not made yet: ask again
            }
        bool instead = inside == 0 ? Here(ox + j.Cx, oz + j.Cz) : ours * 2 > inside;
        if (sure) _instead.AddOrUpdate(j, instead);
        return instead;
    }

    /// <summary>Inside an old square or yard that stays: its ground keeps out of the way as before, and nothing grows on it.</summary>
    public static bool Kept(MapContext ctx, float lx, float lz)
    {
        foreach (var r in ctx.Junctions)
            if ((r.J.Paved || r.J.Pedestrian) && !r.J.Elevated && !r.J.Ghost && r.J.Contains(lx - r.OffX, lz - r.OffZ) && !Instead(ctx, r)) return true;
        return false;
    }

    /// <summary>The ground: out of the way under our surfaces when it is drawn, at their height when somebody asks where to stand.</summary>
    public static void Ground(double x, double z, float depress, ref float h, ref float dirt)
    {
        double away = Away(x, z, out var kind, out float lift);
        if (away >= 1.25) return;
        // (a street that goes down to a bridge takes the ground with it)
        if (depress > 0) h -= (depress + Math.Max(0, -lift)) * (1 - MapContext.Smooth(0.15f, 1.25f, (float)away));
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
        var key = ((long)Math.Round(ox / Square), (long)Math.Round(oz / Square));
        if (_store != null && At(ox + Square / 2, oz + Square / 2) == null) Interlocked.Increment(ref Late);
        if (At(ox + Square / 2, oz + Square / 2) is not { Empty: false } p || !p.Hard.TryGetValue(key, out var m)) return;
        int first = geo.Roads.V.Count;
        geo.Roads.V.AddRange(m.V); geo.Roads.N.AddRange(m.N); geo.Roads.UV.AddRange(m.UV); geo.Roads.UV2.AddRange(m.UV2); geo.Roads.C.AddRange(m.C);
        foreach (int i in m.I) geo.Roads.I.Add(first + i);
        Solid(m, geo);
        if (p.Lawn.TryGetValue(key, out var l)) Solid(l, geo);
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
        return At((key.Item1 + 0.5) * Square, (key.Item2 + 0.5) * Square) is { } p && p.Lawn.TryGetValue(key, out var m) ? m.ToMesh(_lawn ??= GD.Load<Material>("res://Shaders/terrain.tres")) : null;
    }

    // ---- building --------------------------------------------------------------------------------------------------------

    /// <summary>Sees to it that the roads round a spot are there, or on their way, the nearest first. Main thread. True: nothing to
    /// wait for.</summary>
    /// <param name="hurry">Somebody waits for them: with half the machine, not two at a time.</param>
    public static bool Prepare(MapWorld world, double x, double z, double within, bool hurry)
    {
        if (!On) return true;
        if (!_opened)
        {
            _opened = true;
            string file = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "../map/poland.roads"));
            try { _store = new RoadStore(file); }
            catch (Exception e) when (e is IOException or InvalidDataException) { GD.PushError($"[NewRoads] the old roads stay: {e.Message} (tools/pack_roads makes the file)"); }
        }
        if (_store == null) return true;
        double Off(Piece p) => Math.Max(Math.Max(p.X * Side - x, x - (p.X + 1) * Side), Math.Max(p.Z * Side - z, z - (p.Z + 1) * Side));
        for (int pz = Index(z - within); pz <= Index(z + within); pz++)
            for (int px = Index(x - within); px <= Index(x + within); px++)
                if (!_pieces.ContainsKey((px, pz))) _pieces[(px, pz)] = new Piece { X = px, Z = pz };
        int room = (hurry ? Math.Clamp(System.Environment.ProcessorCount / 2, 2, 8) : 2) - _pieces.Values.Count(p => p.Building is { IsCompleted: false });
        foreach (var p in _pieces.Values.Where(p => p.Building == null && Off(p) <= within).OrderBy(Off).Take(Math.Max(0, room)).ToList()) p.Building = Task.Run(() => Make(world, p));
        // what lies far behind is forgotten
        Levelled.Forget(x, z, 2500);
        foreach (var p in _pieces.Values.Where(p => Off(p) > 1500 && p.Building is null or { IsCompleted: true } && Off(p) > 1500).ToList())
        {
            _pieces.Remove((p.X, p.Z));
            ref var slot = ref _ready[(p.Z & Around - 1) * Around + (p.X & Around - 1)];
            if (slot == p) slot = null;
        }
        return _pieces.Values.All(p => Off(p) > within || p.Building is { IsCompleted: true });
    }

    /// <summary>Squares that were made before our roads for them were there: they have the old ones. Should stay 0.</summary>
    public static int Late;

    /// <summary>Along the edges between pieces near a spot, every half metre: both sides of them, for the tests.</summary>
    public static IEnumerable<(double X, double Z, bool AlongX)> Edges(double x, double z, double within)
    {
        for (int k = Index(x - within) + 1; k * Side <= x + within; k++) for (double s = z - within; s <= z + within; s += 0.5) yield return (k * Side, s, false);
        for (int k = Index(z - within) + 1; k * Side <= z + within; k++) for (double s = x - within; s <= x + within; s += 0.5) yield return (s, k * Side, true);
    }

    /// <summary>How long the pieces took since this was last asked, for the tests.</summary>
    public static string Times()
    {
        lock (_times)
        {
            string s = _times.Count == 0 ? "no new pieces" : $"{_times.Count} pieces, {_times.Average(t => t.All):F2} s each (of it {_times.Average(t => t.Lines):F2} s the lines), {_times.Average(t => t.Garbage):F0} MB garbage measuring the ground, at most {_times.Max(t => t.All):F2} s";
            _times.Clear();
            return s;
        }
    }

    private static readonly List<(double All, double Lines, double Garbage)> _times = new();

    private static void Make(MapWorld world, Piece p)
    {
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var recipe = Lines(p);
            double lines = watch.Elapsed.TotalSeconds;
            if (recipe != null) Build(world, p, recipe);
            lock (_times) _times.Add((watch.Elapsed.TotalSeconds, lines, Interlocked.Exchange(ref Levelled.Garbage, 0) / 1e6));
        }
        // then the old roads stay
        catch (Exception e) { p.Empty = true; GD.PushError($"[NewRoads] piece {p.X}, {p.Z}: {e}"); }
        Volatile.Write(ref _ready[(p.Z & Around - 1) * Around + (p.X & Around - 1)], p);
    }

    // ---- the street lines ------------------------------------------------------------------------------------------------

    // neighbouring pieces mostly need the same square kilometre
    private static readonly List<((int, int) Key, Lazy<Recipe?> Recipe)> _read = new();

    private static Recipe? Region(int tx, int tz)
    {
        Lazy<Recipe?> it;
        lock (_read)
        {
            int i = _read.FindIndex(r => r.Key == (tx, tz));
            if (i >= 0) { it = _read[i].Recipe; _read.RemoveAt(i); }
            else
                it = new(() =>
                {
                    // whole roads, and enough round the square that nobody in it can tell the rest is missing
                    const double more = 200;
                    if (_store!.Read(tx * (double)RoadStore.Side - more, tz * (double)RoadStore.Side - more, (tx + 1) * (double)RoadStore.Side + more, (tz + 1) * (double)RoadStore.Side + more) is not { } lines) return null;
                    var recipe = OsmImport.Read(lines, "poland", Roadworks.Osm.Projection.Baltic);
                    // Baltic Drive has sunk roads at depths of its own; until our tunnels fit those, its own stay, and the street is cut
                    // straight off where they begin
                    var off = recipe.Roads.Where(r => r.Structure == Structure.Tunnel).ToHashSet();
                    var ends = off.SelectMany(r => new[] { r.From, r.To }).ToHashSet();
                    recipe.Roads.RemoveAll(off.Contains);
                    var roads = recipe.Roads.SelectMany(r => new[] { r.From, r.To }).GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
                    foreach (var n in recipe.Nodes) if (ends.Contains(n.Id) && roads.GetValueOrDefault(n.Id) == 1) n.Kind = NodeKind.OpenEnd;
                    return recipe;
                });
            _read.Add(((tx, tz), it));
            if (_read.Count > 16) _read.RemoveAt(0);
        }
        return it.Value;
    }

    /// <summary>What one piece is built from: every road, track and area that comes near it, whole. Null: nothing.</summary>
    private static Recipe? Lines(Piece p)
    {
        if (Region(RoadStore.Tile((p.X + 0.5) * Side), RoadStore.Tile((p.Z + 0.5) * Side)) is not { } all) return null;
        double x0 = p.X * Side - all.Place!.East - Margin, z0 = p.Z * Side + all.Place.North - Margin, x1 = x0 + Side + 2 * Margin, z1 = z0 + Side + 2 * Margin;
        bool Near(P2 a, P2 b) => Math.Min(a.X, b.X) <= x1 && Math.Max(a.X, b.X) >= x0 && Math.Min(a.Z, b.Z) <= z1 && Math.Max(a.Z, b.Z) >= z0;
        bool Box(List<P2> l) => l.Min(a => a.X) <= x1 && l.Max(a => a.X) >= x0 && l.Min(a => a.Z) <= z1 && l.Max(a => a.Z) >= z0;
        bool Line(IEnumerable<P2> l) { P2? last = null; foreach (var q in l) { if (last is { } a && Near(a, q)) return true; last = q; } return false; }
        var at = all.Nodes.ToDictionary(n => n.Id, n => n);
        var roads = all.Roads.Where(r => Line([at[r.From].At, .. r.Via, at[r.To].At])).ToList();
        var tracks = all.Tracks.Where(t => Line(t.Points)).ToList();
        var areas = all.Areas.Where(a => Box(a.Outline)).ToList();
        if (roads.Count + tracks.Count + areas.Count == 0) return null;
        var used = roads.SelectMany(r => new[] { r.From, r.To }).ToHashSet();
        var types = roads.Select(r => r.Type).ToHashSet();
        return new Recipe
        {
            Name = $"{p.X}_{p.Z}", Place = all.Place, Types = all.Types.Where(t => types.Contains(t.Id)).ToList(), Nodes = all.Nodes.Where(n => used.Contains(n.Id)).ToList(),
            Roads = roads, Tracks = tracks, Areas = areas, Crossings = all.Crossings.Where(c => Near(c.At, c.At)).ToList(),
        };
    }

    /// <summary>The ground as Baltic Drive levels it for its own roads (they follow the same lines as ours), measured once at every
    /// metre where it is asked for: Roadworks asks very often, and neighbouring pieces ask about the same spots.</summary>
    /// <param name="east">Where the recipe's [0, 0] lies; whole metres.</param>
    /// <param name="south">The same.</param>
    private sealed class Levelled(MapWorld world, double east, double south)
    {
        private const int Block = 32;
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int X, int Z), Lazy<(float[] At, float[] Deck)>> _blocks = new();
        private readonly int _east = (int)Math.Round(east), _south = (int)Math.Round(south);

        public static long Garbage;

        /// <summary>Forgets what was measured far from a spot.</summary>
        public static void Forget(double x, double z, double beyond)
        {
            if (_blocks.Count < 4000) return;
            foreach (var k in _blocks.Keys) if (Math.Abs(k.X * Block - x) > beyond || Math.Abs(k.Z * Block - z) > beyond) _blocks.TryRemove(k, out _);
        }
        private static readonly System.Collections.Concurrent.ConcurrentBag<MapContext> _contexts = new();

        private (float[] At, float[] Deck) Measure(int bx, int bz)
        {
            long made = GC.GetAllocatedBytesForCurrentThread();
            var (at, deck) = (new float[Block * Block], new float[Block * Block]);
            if (!_contexts.TryTake(out var ctx) || ctx.World != world) ctx = new MapContext(world);
            ctx.Reset(bx * (double)Block, bz * (double)Block, 0, 0, Block, Block, withPoints: false);
            var bridges = ctx.Segs.Where(r => r.Road.IsBridge && (!r.Road.IsRail || r.Road.IsTram)).ToList();
            var over = ctx.Segs.Any(r => r.Road.Layer < 0) ? ctx.Segs.Where(r => r.Road.Layer >= 0 && !r.Road.IsBridge && (!r.Road.IsRail || r.Road.IsTram)).ToList() : [];
            for (int j = 0; j < Block; j++)
                for (int i = 0; i < Block; i++)
                {
                    int s = j * Block + i;
                    float bare = at[s] = ctx.Bare(i, j);
                    // over a tunnel that "ground" is the tunnel's floor: a street or track across it is as high as the map has it
                    float beside = 4;
                    foreach (var r in over)
                    {
                        float d = r.Distance(i, j, out float u) - (r.Road.IsTram ? 1.5f : r.Hw), h = r.Ya + (r.Yb - r.Ya) * u;
                        if (d < beside && h > bare + 0.3f) { beside = d; at[s] = h; }
                    }
                    // the deck of the nearest bridge, as high as the map has it: that is what its ramps lead up to
                    (deck[s], float near) = (float.NaN, 8);
                    foreach (var r in bridges)
                    {
                        float d = r.Distance(i, j, out float u) - (r.Road.IsTram ? 0 : r.Hw);
                        if (d < near) { near = d; deck[s] = r.Ya + (r.Yb - r.Ya) * u; }
                    }
                }
            _contexts.Add(ctx);
            Interlocked.Add(ref Garbage, GC.GetAllocatedBytesForCurrentThread() - made);
            return (at, deck);
        }

        public double At(double x, double z) => Between(false, x, z);

        /// <summary>How high a bridge's deck is there; nothing away from bridges.</summary>
        public double? Deck(double x, double z) => Between(true, x, z) is var h && double.IsNaN(h) ? null : h;

        private double Between(bool deck, double x, double z)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(z);
            float a = (float)(x - i), b = (float)(z - j);
            i += _east; j += _south;
            int u = i & 31, v = j & 31;
            var g = Grid(i >> 5, j >> 5);
            if (u < 31 && v < 31)
            {
                int s = v * Block + u;
                return (g[s] * (1 - a) + g[s + 1] * a) * (1 - b) + (g[s + Block] * (1 - a) + g[s + Block + 1] * a) * b;
            }
            return (g[v * Block + u] * (1 - a) + One(i + 1, j) * a) * (1 - b) + (One(i, j + 1) * (1 - a) + One(i + 1, j + 1) * a) * b;

            float One(int px, int pz) => Grid(px >> 5, pz >> 5)[(pz & 31) * Block + (px & 31)];
            float[] Grid(int bx, int bz)
            {
                if (!_blocks.TryGetValue((bx, bz), out var block)) block = _blocks.GetOrAdd((bx, bz), k => new(() => Measure(k.X, k.Z)));
                return deck ? block.Value.Deck : block.Value.At;
            }
        }
    }

    private static void Build(MapWorld world, Piece p, Recipe recipe)
    {
        double east = recipe.Place!.East, south = -recipe.Place.North;
        var ground = new Levelled(world, east, south);
        // a bridge that Baltic Drive's map doesn't have: its ground there is level, so the street stays on it (and every piece agrees)
        var at = recipe.Nodes.ToDictionary(n => n.Id, n => n.At);
        bool Known(IEnumerable<P2> line)
        {
            P2? last = null;
            foreach (var q in line)
            {
                if (last is { } a) for (int i = 0, n = Math.Max(1, (int)(P2.Distance(a, q) / 4)); i <= n; i++) if (P2.Lerp(a, q, (double)i / n) is var s && ground.Deck(s.X, s.Z) != null) return true;
                last = q;
            }
            return false;
        }
        foreach (var r in recipe.Roads) if (r.Structure == Structure.Bridge && !Known([at[r.From], .. r.Via, at[r.To]])) r.Structure = Structure.Ground;
        foreach (var r in recipe.Tracks) if (r.Structure == Structure.Bridge && !Known(r.Points)) r.Structure = Structure.Ground;
        var result = Roadbuilder.Build(recipe, null, ground.At, ground.Deck);
        // the piece's own square, as the recipe counts
        float x0 = (float)(p.X * Side - east - Lap), z0 = (float)(p.Z * Side - south - Lap), x1 = (float)(x0 + Side + 2 * Lap), z1 = (float)(z0 + Side + 2 * Lap);
        // the patterns on the surfaces go on from piece to piece (and start afresh every 4 km, for the sake of small numbers)
        float ux = (float)(east - Math.Floor(p.X * Side / 4096) * 4096), uz = (float)(south - Math.Floor(p.Z * Side / 4096) * 4096);
        Draw(p, result, ground, east, south);
        var way = new Ways(recipe);
        var corners = new List<(System.Numerics.Vector3 At, System.Numerics.Vector3 N, System.Numerics.Vector2 Uv)>();
        foreach (var part in result.Meshes)
        {
            bool lawn = part.Material.EndsWith("_grass");
            var (color, flag, slabs) = Looks(part.Material);
            for (int t = 0; t < part.Indices.Count; t += 3)
            {
                corners.Clear();
                for (int k = 0; k < 3; k++) { int i = part.Indices[t + k]; corners.Add((part.Positions[i], part.Normals[i], part.Uv.Count > i ? part.Uv[i] : default)); }
                Trim(corners, x0, z0, x1, z1);
                if (corners.Count < 3) continue;
                var mid = corners.Aggregate(System.Numerics.Vector3.Zero, (s, c) => s + c.At) / corners.Count;
                // the pavement of a road below climbs the bank where a bridge begins: not up through the deck
                if (part.Layer == "ground" && Covered(p, east + mid.X, south + mid.Z) && ground.Deck(mid.X, mid.Z) is { } deck && corners.Max(c => c.At.Y) > deck - 0.4) continue;
                long cx = Math.Clamp((long)Math.Floor((east + mid.X) / Square), p.X * 2L, p.X * 2L + 1), cz = Math.Clamp((long)Math.Floor((south + mid.Z) / Square), p.Z * 2L, p.Z * 2L + 1);
                var into = lawn ? p.Lawn : p.Hard;
                if (!into.TryGetValue((cx, cz), out var m)) into[(cx, cz)] = m = new MeshData();
                float ox = (float)(east - cx * (double)Square), oz = (float)(south - cz * (double)Square);
                // pavement slabs lie along the street they belong to, those of a square along the map
                var along = slabs && !part.Material.StartsWith("square") ? way.Along(mid.X, mid.Z) : new Vector2(0, 1);
                int first = m.V.Count;
                foreach (var (v, n, own) in corners)
                {
                    float px = v.X + ux, pz = v.Z + uz;
                    var uv = part.Material == "track_gravel" ? new Vector2(own.X, own.Y) : slabs ? new Vector2(px * along.Y - pz * along.X, px * along.X + pz * along.Y) : new Vector2(px * 0.4f, pz * 1.2f);
                    if (lawn) m.Add(new(v.X + ox, v.Y + Bias, v.Z + oz), new(n.X, n.Y, n.Z), Vector2.Zero, Vector2.Zero, Turf);
                    else m.Add(new(v.X + ox, v.Y + Bias, v.Z + oz), new(n.X, n.Y, n.Z), uv, new Vector2(flag, 0), color);
                }
                var up = corners[0].N;
                for (int k = 1; k + 1 < corners.Count; k++) m.Tri(first, first + k, first + k + 1, new(up.X, up.Y, up.Z));
            }
        }
        p.Empty = false;
    }

    /// <summary>Cuts off what lies outside the rectangle (Sutherland and Hodgman).</summary>
    private static void Trim(List<(System.Numerics.Vector3 At, System.Numerics.Vector3 N, System.Numerics.Vector2 Uv)> c, float x0, float z0, float x1, float z1)
    {
        for (int side = 0; side < 4 && c.Count > 0; side++)
        {
            float In(System.Numerics.Vector3 v) => side switch { 0 => v.X - x0, 1 => x1 - v.X, 2 => v.Z - z0, _ => z1 - v.Z };
            bool all = true;
            foreach (var q in c) if (In(q.At) < 0) { all = false; break; }
            if (all) continue;
            var from = c.ToArray(); c.Clear();
            for (int i = 0; i < from.Length; i++)
            {
                var (a, b) = (from[i], from[(i + 1) % from.Length]);
                float da = In(a.At), db = In(b.At);
                if (da >= 0) c.Add(a);
                if (da >= 0 == db >= 0) continue;
                float u = da / (da - db);
                c.Add((System.Numerics.Vector3.Lerp(a.At, b.At, u), System.Numerics.Vector3.Lerp(a.N, b.N, u), System.Numerics.Vector2.Lerp(a.Uv, b.Uv, u)));
            }
        }
    }

    /// <summary>Well under one of the piece's bridges, not just at its edge.</summary>
    private static bool Covered(Piece p, double x, double z)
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
    private static void Draw(Piece p, RoadworksResult result, Levelled ground, double east, double south)
    {
        const int W = Piece.W;
        double x0 = p.X * Side - Rim - east, z0 = p.Z * Side - Rim - south;
        p.Kind = new byte[W * W]; p.Rise = new short[W * W]; p.Away = new byte[W * W]; p.Deck = new byte[W * W];
        foreach (var layer in result.Layers)
        {
            bool bridge = layer.Name.StartsWith("bridge");
            if (!bridge && layer.Name != "ground") continue;
            var plan = layer.Plan;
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
                int I(double x) => (int)Math.Floor((x - x0) / Raster - 0.5);
                int J(double z) => (int)Math.Floor((z - z0) / Raster - 0.5);
                int i0 = Math.Max(0, I(Math.Min(a.X, Math.Min(b.X, c.X)))), i1 = Math.Min(W - 1, I(Math.Max(a.X, Math.Max(b.X, c.X))) + 1);
                int j0 = Math.Max(0, J(Math.Min(a.Z, Math.Min(b.Z, c.Z)))), j1 = Math.Min(W - 1, J(Math.Max(a.Z, Math.Max(b.Z, c.Z))) + 1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        double x = x0 + (i + 0.5) * Raster, z = z0 + (j + 0.5) * Raster;
                        if (((b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X)) / area < 0 || ((c.X - b.X) * (z - b.Z) - (c.Z - b.Z) * (x - b.X)) / area < 0
                            || ((a.X - c.X) * (z - c.Z) - (a.Z - c.Z) * (x - c.X)) / area < 0) continue;
                        // where a bridge begins it still lies on the ground, which has to make room as under a street
                        if (bridge) p.Deck[j * W + i] = (byte)(kind == Is.Driven ? 2 : 1);
                        if (!bridge || ground.Deck(x, z) is { } deck && Math.Abs(deck - ground.At(x, z)) < 1) p.Kind[j * W + i] = (byte)kind;
                    }
            }
        }
        // how high it really lies, from the finished surfaces
        foreach (var part in result.Meshes)
        {
            bool bridge = part.Layer.StartsWith("bridge");
            if (part.Laid || !bridge && part.Layer != "ground") continue;
            for (int t = 0; t < part.Indices.Count; t += 3)
            {
                var (a, b, c) = (part.Positions[part.Indices[t]], part.Positions[part.Indices[t + 1]], part.Positions[part.Indices[t + 2]]);
                if (part.Normals[part.Indices[t]].Y < 0.3f) continue;
                double area = (b.X - a.X) * (double)(c.Z - a.Z) - (b.Z - a.Z) * (double)(c.X - a.X);
                if (Math.Abs(area) < 1e-9) continue;
                int i0 = Math.Max(0, (int)Math.Floor((Math.Min(a.X, Math.Min(b.X, c.X)) - x0) / Raster - 0.5)), i1 = Math.Min(W - 1, (int)Math.Floor((Math.Max(a.X, Math.Max(b.X, c.X)) - x0) / Raster + 0.5));
                int j0 = Math.Max(0, (int)Math.Floor((Math.Min(a.Z, Math.Min(b.Z, c.Z)) - z0) / Raster - 0.5)), j1 = Math.Min(W - 1, (int)Math.Floor((Math.Max(a.Z, Math.Max(b.Z, c.Z)) - z0) / Raster + 0.5));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        double x = x0 + (i + 0.5) * Raster, z = z0 + (j + 0.5) * Raster;
                        double w = ((b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X)) / area, u = ((c.X - b.X) * (z - b.Z) - (c.Z - b.Z) * (x - b.X)) / area, v = 1 - w - u;
                        if (w < 0 || u < 0 || v < 0 || p.Kind[j * W + i] == 0) continue;
                        double rise = u * a.Y + v * b.Y + w * c.Y - ground.At(x, z);
                        if (!bridge || Math.Abs(rise) < 1.5) p.Rise[j * W + i] = (short)Math.Clamp(rise * 100, -3000, 3000);
                    }
            }
        }
        // how far to the nearest of it, in two sweeps (4 a step, 6 a slanting one: 8ths of a metre, near enough)
        const int most = (int)(Far * 8);
        for (int s = 0; s < p.Away.Length; s++) p.Away[s] = p.Kind[s] == 0 ? (byte)most : (byte)0;
        void Relax(int s, int i, int j, int di, int dj, int step)
        {
            if (i + di < 0 || i + di >= W || j + dj < 0 || j + dj >= W) return;
            int d = p.Away[s + dj * W + di] + step;
            if (d < p.Away[s]) { p.Away[s] = (byte)d; p.Rise[s] = p.Rise[s + dj * W + di]; }
        }
        for (int j = 0; j < W; j++)
            for (int i = 0; i < W; i++) { int s = j * W + i; Relax(s, i, j, -1, 0, 4); Relax(s, i, j, 0, -1, 4); Relax(s, i, j, -1, -1, 6); Relax(s, i, j, 1, -1, 6); }
        for (int j = W - 1; j >= 0; j--)
            for (int i = W - 1; i >= 0; i--) { int s = j * W + i; Relax(s, i, j, 1, 0, 4); Relax(s, i, j, 0, 1, 4); Relax(s, i, j, 1, 1, 6); Relax(s, i, j, -1, 1, 6); }
    }
}
