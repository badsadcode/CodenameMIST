using System;
using System.Collections.Generic;
using System.Linq;
using BadBuilding.Generation;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// All the infected near you. Where they live follows from the map alone (more houses, more of them), so it is the same for everybody;
/// each has a name, and the <see cref="Stash"/> remembers whose is crossed out. Also keeps your last footsteps, by which they find
/// you round corners, through doors and up stairs, and how loud you are.
/// </summary>
public sealed partial class Horde : Node3D
{
    /// <summary>Side of a square of the world that has its own few (m).</summary>
    private const double Cell = 48;
    /// <summary>They appear nearer than Near but never closer than Hidden, and are put away beyond Far (m).</summary>
    private const float Near = 78, Hidden = 34, Far = 110;

    public readonly Figure You;
    public readonly Rooms Rooms;
    private readonly Stash _stash;
    private readonly MapWorld _world;
    private readonly List<Infected> _all = new();
    private readonly List<(Vector3 At, bool Through)> _steps = new();
    private readonly Dictionary<(int, int), double> _density = new();
    private readonly Dictionary<(int, int), List<(string, double, double)>> _homes = new();
    private double _look;

    /// <summary>Nobody moves: the world is loading.</summary>
    public bool Asleep { get; private set; } = true;
    /// <summary>Nobody is added (a test puts its own); nobody hits (a test of something else).</summary>
    public bool Empty, Harmless;
    public IReadOnlyList<Infected> All => _all;
    /// <summary>Somebody's hand has landed.</summary>
    public event Action<Infected>? Hit;
    /// <summary>One of them cries out, or falls ("attack", "hurt", "die", "fall").</summary>
    public event Action<Infected, string>? Voice;
    public void Tell(Infected i, string what) => Voice?.Invoke(i, what);
    /// <summary>How far off you are heard (m).</summary>
    public float Loudness { get; private set; }

    public Horde(Figure you, Rooms rooms, Stash stash, MapWorld world) { (You, Rooms, _stash, _world) = (you, rooms, stash, world); Name = "Horde"; }

    public override void _Ready()
    {
        if (Empty) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Infected.OpenWardrobe(this);
        BalticDrive.Core.Log.Info("Horde", $"wardrobe opened in {watch.ElapsedMilliseconds} ms");
    }

    /// <summary>How much of your pace those hanging on you leave.</summary>
    public float Drag => Harmless ? 1 : MathF.Max(0.15f, MathF.Pow(1 - Rules.HoldOn, _all.Count(i => i.Now == Infected.State.Chase && i.GlobalPosition.DistanceTo(You.GlobalPosition) < 1)));

    public void Update(double dt)
    {
        Asleep = You.Frozen;
        if (Asleep) return;
        float v = (You.Moved with { Y = 0 }).Length();
        Loudness = You.Down ? 0 : You.Climbing ? 10 : v < 0.2f ? 0 : You.Sneaking ? Rules.HearSneak * You.Stealth
            : v > (Rules.Jog + Rules.Sprint) / 2 ? Rules.HearSprint : v > (Rules.Walk + Rules.Jog) / 2 ? Rules.HearJog : Rules.HearWalk * (0.5f + 0.5f * You.Stealth);
        Loudness *= You.Noise;
        if (!You.Down && (_steps.Count == 0 || _steps[^1].At.DistanceTo(You.GlobalPosition) > 0.6f))
        {
            _steps.Add((You.GlobalPosition, You.Through));
            if (_steps.Count > 90) _steps.RemoveAt(0);
        }
        // in the building you're in, only those on your floor
        foreach (var i in _all) i.Visible = i.Shown > 0.02f && (i.In == null || Rooms.Here != i.In || Rooms.StoreyAt(i.In, i.GlobalPosition.Y) == Rooms.Storey);
        if ((_look -= dt) > 0) return;
        _look = 0.12;
        for (int k = _all.Count - 1; k >= 0; k--)
        {
            var i = _all[k];
            if (i.GlobalPosition.DistanceTo(You.GlobalPosition) < Far && (i.In == null || Rooms.All.Contains(i.In))) continue;
            if (i.WasYou) Report(i);
            i.QueueFree(); _all.RemoveAt(k);
        }
        foreach (var i in _all) if (i.WasYou && i.Now != Infected.State.Dead) Report(i);
        Risen();
        if (!Empty) AddOne();
    }

    /// <summary>Tells the stash where one of those before you is now.</summary>
    public void Report(Infected i, bool down = false)
    {
        var (x, y, z) = WorldOrigin.ToWorld(i.GlobalPosition);
        _stash.Moved(i.Key, x, y, z, i.Rotation.Y, i.In?.Id ?? "", i.In != null ? Rooms.StoreyAt(i.In, i.GlobalPosition.Y) : 0, down);
    }

    /// <summary>Those before you whose time has come get up where they lay, however near you are. Not the one you still are.</summary>
    private void Risen()
    {
        if (You.Down) return;
        foreach (var g in _stash.Gone)
        {
            if (!g.Walks || _all.Any(i => i.Key == g.Key)) continue;
            var at = WorldOrigin.ToLocal(g.X, g.Y + 0.05, g.Z);
            if (at.DistanceTo(You.GlobalPosition) > Near) continue;
            var inside = g.In == "" ? null : Rooms.All.FirstOrDefault(b => b.Id == g.In);
            if (g.In != "" && inside == null) continue;       // there's no floor to stand on until the building is there
            var i = Put(g.Key, at, g.Seed);
            i.In = inside; i.Rotation = new Vector3(0, g.Turn, 0); i.GetUp();
            return;
        }
    }

    /// <summary>One new one a look, so that dressing them never holds up the game.</summary>
    private void AddOne()
    {
        var (x, _, z) = WorldOrigin.ToWorld(You.GlobalPosition);
        foreach (var h in Around(x, z, Near))
        {
            if ((h.X - x) * (h.X - x) + (h.Z - z) * (h.Z - z) < Hidden * Hidden || _stash.Killed(h.Key) || _all.Any(i => i.Key == h.Key)) continue;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Put(h.Key, WorldOrigin.ToLocal(h.X, _world.Height(h.X, h.Z) + 0.05, h.Z));
            if (watch.ElapsedMilliseconds > 12) BalticDrive.Core.Log.Info("Horde", $"{h.Key} took {watch.ElapsedMilliseconds} ms to dress");
            return;
        }
    }

    public Infected Put(string key, Vector3 at, int seed = 0)
    {
        var i = new Infected(key, this) { Position = at, Home = at, Rotation = new Vector3(0, Rng.Fnv1a(key) % 628 / 100f, 0), WasSeed = seed };
        _all.Add(i);
        AddChild(i);
        return i;
    }

    /// <summary>Everybody away, and your footsteps forgotten: you're somewhere else.</summary>
    public void Jump()
    {
        foreach (var i in _all) { if (i.WasYou && i.Now != Infected.State.Dead) Report(i); i.QueueFree(); }
        _all.Clear(); _steps.Clear(); _look = 0;
    }

    /// <summary>The rules changed: how many live where is worked out anew. Those already about stay.</summary>
    public void Recount() => _homes.Clear();

    public void Shift(Vector3 by)
    {
        foreach (var i in _all) i.Shift(by);
        for (int k = 0; k < _steps.Count; k++) _steps[k] = (_steps[k].At - by, _steps[k].Through);
    }

    // ---- where they live ------------------------------------------------------------------------------------------------------

    /// <summary>Everybody whose home is within so many metres of a place in the world, dead or not.</summary>
    public IEnumerable<(string Key, double X, double Z)> Around(double x, double z, double reach)
    {
        for (int cx = (int)Math.Floor((x - reach) / Cell); cx <= (int)Math.Floor((x + reach) / Cell); cx++)
            for (int cz = (int)Math.Floor((z - reach) / Cell); cz <= (int)Math.Floor((z + reach) / Cell); cz++)
                foreach (var h in Homes(cx, cz))
                    if ((h.X - x) * (h.X - x) + (h.Z - z) * (h.Z - z) < reach * reach) yield return h;
    }

    private List<(string Key, double X, double Z)> Homes(int cx, int cz)
    {
        if (_homes.TryGetValue((cx, cz), out var have)) return have;
        if (_homes.Count > 400) _homes.Clear();
        var list = new List<(string, double, double)>();
        var dice = new Random((int)Rng.Fnv1a($"infected {cx},{cz}"));
        int n = (int)(Expected(cx, cz) * Rules.HowMany + dice.NextDouble());
        for (int i = 0; i < n; i++)
            for (int go = 0; go < 6; go++)
            {
                double x = (cx + dice.NextDouble()) * Cell, z = (cz + dice.NextDouble()) * Cell;
                if (_world.InBuilding(x, z, 1) || _world.Water(x, z) > _world.Height(x, z)) continue;
                list.Add(($"{cx},{cz}/{i}", x, z));
                break;
            }
        return _homes[(cx, cz)] = list;
    }

    /// <summary>How many live in a square, on average: as many as the neighbourhood has houses for.</summary>
    private double Expected(int cx, int cz)
    {
        var t = ((int)Math.Floor((cx + 0.5) * Cell / MapTile.Size), (int)Math.Floor((cz + 0.5) * Cell / MapTile.Size));
        if (_density.TryGetValue(t, out double have)) return have;
        double built = 0;
        if (_world.Data.HasTile(t.Item1, t.Item2))
            foreach (var b in _world.Data.Tile(t.Item1, t.Item2).Buildings)
            {
                double area = 0; var (rx, rz) = (b.RX[0], b.RZ[0]);
                for (int i = 0, j = rx.Length - 1; i < rx.Length; j = i++) area += rx[j] * (double)rz[i] - rx[i] * (double)rz[j];
                built += Math.Abs(area) / 2;
            }
        double share = built / (MapTile.Size * (double)MapTile.Size);       // how much of the ground is built on
        return _density[t] = Math.Clamp(0.03 + share * 4.5, 0.03, 1.5);
    }

    // ---- what goes between them ----------------------------------------------------------------------------------------------

    /// <summary>Something is heard by all within so many metres: they go to <paramref name="about"/>, or to where it was.</summary>
    public void Noise(Vector3 at, float reach, Infected? by = null, Vector3? about = null)
    {
        foreach (var i in _all) if (i != by && i.GlobalPosition.DistanceTo(at) < reach) i.Hear(about ?? at);
    }

    /// <summary>Is what stands here a wire fence or a railing? (The map's solid shapes don't tell them from house walls; its list of
    /// barriers does.)</summary>
    public bool SeeThrough(Vector3 at)
    {
        var (x, _, z) = WorldOrigin.ToWorld(at);
        int tx = (int)Math.Floor(x / MapTile.Size), tz = (int)Math.Floor(z / MapTile.Size);
        if (!_world.Data.HasTile(tx, tz)) return false;
        var t = _world.Data.Tile(tx, tz);
        var p = new Vector2((float)(x - t.OriginX), (float)(z - t.OriginZ));
        int cx = Math.Clamp((int)(p.X / MapTile.CellSize), 0, MapTile.Cells - 1), cz = Math.Clamp((int)(p.Y / MapTile.CellSize), 0, MapTile.Cells - 1);
        if (t.BarrierCell(cx, cz) is not { } cell) return false;
        foreach (int i in cell)
        {
            var b = t.Barriers[i];
            if (b.Kind is not (BarrierKind.Fence or BarrierKind.Railing or BarrierKind.Guard)) continue;
            for (int k = 0; k + 1 < b.X.Length; k++)
                if (Geometry2D.GetClosestPointToSegment(p, new Vector2(b.X[k], b.Z[k]), new Vector2(b.X[k + 1], b.Z[k + 1])).DistanceTo(p) < 0.2f) return true;
        }
        return false;
    }

    /// <summary>The way to you: straight if it's clear, else your latest footstep that can be reached from there.</summary>
    public Vector3 Way(Infected i, bool through)
    {
        var from = i.GlobalPosition + Vector3.Up * 0.9f;
        var you = You.GlobalPosition;
        if (from.DistanceTo(you) < 25 && MathF.Abs(you.Y - i.GlobalPosition.Y) < 1.5f && i.Clear(from, you + Vector3.Up * 0.9f, through && You.Through)) return you;
        for (int k = _steps.Count - 1; k >= 0; k--)
        {
            var (at, inside) = _steps[k];
            float d = at.DistanceTo(i.GlobalPosition);
            if (d > 16 || d < 0.3f || MathF.Abs(at.Y - i.GlobalPosition.Y) > 1.2f) continue;
            if (i.Clear(from, at + Vector3.Up * 0.9f, through && inside)) return at;
        }
        return you;
    }

    /// <summary>They don't stand in each other, nor in you.</summary>
    public Vector3 Apart(Infected me)
    {
        var push = Vector3.Zero;
        void From(Vector3 at, float room)
        {
            var off = (me.GlobalPosition - at) with { Y = 0 };
            float d = off.Length();
            if (d < room && d > 0.001f && MathF.Abs(me.GlobalPosition.Y - at.Y) < 1) push += off / d * (room - d) * 4;
        }
        foreach (var i in _all) if (i != me && i.Now is not (Infected.State.Dead or Infected.State.Down)) From(i.GlobalPosition, 0.65f);
        if (!You.Down) From(You.GlobalPosition, 0.6f);
        return push.LimitLength(1.5f);
    }

    /// <summary>Is anybody after you within so many metres?</summary>
    public bool Hunted(float within) => _all.Any(i => i.Now == Infected.State.Chase && i.GlobalPosition.DistanceTo(You.GlobalPosition) < within);

    /// <summary>Is there one within so many metres who hasn't noticed you?</summary>
    public bool Unaware(float within) => _all.Any(i => i.Now is Infected.State.Wander or Infected.State.Search && i.GlobalPosition.DistanceTo(You.GlobalPosition) < within);

    /// <summary>How frightening it is here: those after you, the nearer the worse, and those you see. Your own old face counts double.</summary>
    public float Threat()
    {
        float sum = 0;
        foreach (var i in _all)
        {
            if (i.Now is Infected.State.Dead or Infected.State.Down || !i.Visible) continue;
            var to = i.GlobalPosition - You.GlobalPosition;
            float d = to.Length(), fright = 0;
            if (i.Now == Infected.State.Chase && d < 18) fright = 0.4f * (1 - d / 22);
            else if (d < 11 && to.Dot(You.Facing) > 0 && i.Clear(You.GlobalPosition + Vector3.Up * 1.4f, i.GlobalPosition + Vector3.Up * 1.4f, You.Through)) fright = 0.2f * (1 - d / 14);
            sum += i.WasYou ? fright * 2 : fright;
        }
        return MathF.Min(1, sum);
    }

    public void Caught(Infected by) { if (!Harmless) Hit?.Invoke(by); }

    /// <summary>Those you could hit now: near enough, in front of you, not behind a wall; the nearest first.</summary>
    public List<Infected> InFront(float reach)
    {
        var you = You.GlobalPosition;
        return _all.Where(i => i.Now != Infected.State.Dead && i.Visible && MathF.Abs(i.GlobalPosition.Y - you.Y) < 1)
            .Select(i => (I: i, To: (i.GlobalPosition - you) with { Y = 0 }))
            .Where(x => x.To.Length() < reach && (x.To.Length() < 0.5f || x.To.Normalized().Dot(You.Facing) > 0.5f))
            .OrderBy(x => x.To.Length()).Select(x => x.I)
            .Where(i => i.Clear(you + Vector3.Up, i.GlobalPosition + Vector3.Up, You.Through)).ToList();
    }
}
