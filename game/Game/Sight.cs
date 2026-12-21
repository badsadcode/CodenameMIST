using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Core;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// What your figure sees now, and what it has seen (D74): places never seen are black, places it remembers are dimmed, and nobody who
/// moves is shown there. A fan of rays from its eyes says how far it could see each way; a spot counts as seen when it is nearer than
/// that, in front of the figure (or close behind), and light falls on it. Kept in squares of half a metre: the nearest ones go to
/// Air/air.gdshader as a small picture, all of them into seen.bin beside the save. Whoever comes after you has seen nothing.
/// </summary>
public sealed class Sight(Figure you, Horde horde, Rooms rooms, Night night, Eye eye, string file)
{
    private const double Cell = 0.5;
    private const int Side = 256, Rays = 360, Tile = 128;      // squares across the picture; squares across a piece of memory
    private const float Far = 64, Wall = 0.45f;                // how much of what stops a ray is still seen
    private const float Ahead = 0.17f;                         // the cosine of some 80 degrees to either side
    private const float LampReach = 14;

    /// <summary>Everything is shown (tests of other things).</summary>
    public bool Off;

    private readonly string _path = ProjectSettings.GlobalizePath(file);
    private readonly float[] _reach = new float[Rays];
    private readonly object _lock = new();
    /// <summary>Pieces of memory: storey (0 the ground, inside and out), and place; a bit a square.</summary>
    private readonly Dictionary<(int Storey, int X, int Z), byte[]> _known = new();
    private readonly byte[] _picture = new byte[Side * Side * 2];
    private byte[] _now = new byte[Side * Side];
    private long _x0, _z0, _shownX, _shownZ;                   // the corner of the picture, and of the one shown, in squares of the world
    private int _next;
    private double _cast, _since, _sinceSave;
    private float _high = 1;
    private bool _changed, _loaded;
    private volatile bool _fresh;
    private Task? _work;
    private ImageTexture? _texture;

    // ---- every frame ----------------------------------------------------------------------------------------------------------

    public void Update(double dt)
    {
        if (!_loaded) { _loaded = true; Load(); }
        bool on = !Off && Rules.HideUnseen.On;
        if (on && !you.Frozen)
        {
            // a third of the fan sixty times a second
            for (_cast = Math.Min(_cast + dt, 0.05); _cast > 1 / 60.0; _cast -= 1 / 60.0) Cast(Rays / 3);
            _since += dt;
            if (_work is null or { IsCompleted: true })
            {
                if (_work is { IsFaulted: true } bad) Log.Error("Sight", bad.Exception!.ToString());
                if (_fresh) Show();
                if (_since > 0.04) { Look(_since); _since = 0; }
            }
        }
        _high = Mathf.MoveToward(_high, you.Indoors ? 0 : 1, (float)dt / 0.4f);
        if (_texture != null)
        {
            var at = WorldOrigin.ToLocal(_shownX * Cell, 0, _shownZ * Cell);
            eye.Sight(on ? _texture : null, new Vector2(at.X, at.Z), (float)(Side * Cell), 1 - Rules.RememberedDim, _high);
        }
        foreach (var i in horde.All) i.Show(!on || i.Now == Infected.State.Dead || Sees(i.GlobalPosition), (float)dt);
        if ((_sinceSave += dt) > 60) Save(false);
    }

    private void Show()
    {
        _fresh = false;
        using var image = Image.CreateFromData(Side, Side, false, Image.Format.Rg8, _picture);
        if (_texture == null) _texture = ImageTexture.CreateFromImage(image); else _texture.Update(image);
        (_shownX, _shownZ) = (_x0, _z0);
    }

    // ---- the rays ----------------------------------------------------------------------------------------------------------------

    private void Cast(int count)
    {
        var from = you.GlobalPosition + Vector3.Up * 1.6f;
        for (int n = 0; n < count; n++, _next = (_next + 1) % Rays)
        {
            float a = _next * MathF.Tau / Rays;
            _reach[_next] = Free(from, new Vector3(MathF.Cos(a), 0, MathF.Sin(a)));
        }
    }

    /// <summary>How far one can see that way (m).</summary>
    private float Free(Vector3 from, Vector3 way)
    {
        float least = Far, start = 0;
        if (you.Through)
        {
            // rooms and their openings; then, from where the line leaves the building, the other buildings: its own solid outside
            // would shut its windows
            if (Hit(from, way, 0, Bodies.Interior) is { } inner) least = inner;
            var own = rooms.Here ?? rooms.Beside(you.GlobalPosition);
            while (own != null && start < least && rooms.Over(own, from + way * start)) start += 0.5f;
            if (start >= least) return least;
        }
        for (int fences = 0; fences < 5; fences++)
        {
            if (Hit(from, way, start, Bodies.Buildings) is not { } d || d >= least) break;
            if (!horde.SeeThrough(from + way * d)) return d;
            start = d + 0.15f;
        }
        return least;
    }

    private float? Hit(Vector3 from, Vector3 way, float start, uint what)
    {
        using var q = PhysicsRayQueryParameters3D.Create(from + way * start, from + way * Far, what);
        using var hit = you.GetWorld3D().DirectSpaceState.IntersectRay(q);
        return hit.Count == 0 ? null : hit["position"].AsVector3().DistanceTo(from);
    }

    // ---- the squares ---------------------------------------------------------------------------------------------------------------

    /// <summary>Works out the picture on another thread, from a copy of everything it needs.</summary>
    private void Look(double dt)
    {
        var (wx, _, wz) = WorldOrigin.ToWorld(you.GlobalPosition);
        long x0 = (long)Math.Floor(wx / Cell) - Side / 2, z0 = (long)Math.Floor(wz / Cell) - Side / 2;
        var me = you.GlobalPosition;
        var corner = WorldOrigin.ToLocal(x0 * Cell, 0, z0 * Cell) - me;
        var reach = (float[])_reach.Clone();
        var facing = new Vector2(you.Facing.X, you.Facing.Z).Normalized();
        float clear = 1 - 0.5f * night.Mist, open = Rules.SeePlaces * clear, dark = Rules.SeeDarkRooms, torch = you.TorchOn ? Rules.SeeTorch * clear : 0;
        float cone = MathF.Cos(Mathf.DegToRad(you.Torch.SpotAngle)), behind = Rules.SeeBehind;
        var lamps = night.Burning().Select(l => new Vector2(l.X - me.X, l.Z - me.Z)).ToArray();
        var house = rooms.Here ?? (you.Through ? rooms.Beside(me) : null);
        int storey = rooms.Here != null ? rooms.Storey : 0;
        byte[]? plan = house?.Plan;
        Vector2 planAt = house == null ? default : new(house.Node.Position.X + house.MaskAt.X - me.X, house.Node.Position.Z + house.MaskAt.Y - me.Z);
        Vector2 planBy = house == null ? default : new(Rooms.MaskSide / house.MaskSize.X, Rooms.MaskSide / house.MaskSize.Y);
        bool remember = Rules.Remember.On;
        int step = Math.Max(1, (int)(dt * 255 / 0.18));
        _work = Task.Run(() =>
        {
            lock (_lock)
            {
                if (x0 != _x0 || z0 != _z0) Move(x0, z0);
                (int, int, int) last = (int.MinValue, 0, 0);
                byte[]? piece = null;
                for (int j = 0; j < Side; j++)
                {
                    float dz = corner.Z + (j + 0.5f) * (float)Cell;
                    for (int i = 0; i < Side; i++)
                    {
                        float dx = corner.X + (i + 0.5f) * (float)Cell;
                        bool indoors = false;
                        if (plan != null)
                        {
                            int u = (int)MathF.Floor((dx - planAt.X) * planBy.X), v = (int)MathF.Floor((dz - planAt.Y) * planBy.Y);
                            indoors = u >= 0 && v >= 0 && u < Rooms.MaskSide && v < Rooms.MaskSide && plan[v * Rooms.MaskSide + u] != 0;
                        }
                        bool seen = Seen(dx, dz, indoors);
                        int s = j * Side + i, n = Math.Clamp(_now[s] + (seen ? step : -step), 0, 255);
                        _now[s] = (byte)n;
                        // what is seen through a window from upstairs lies on the ground
                        long cx = x0 + i, cz = z0 + j;
                        var key = (indoors ? storey : 0, (int)(cx >> 7), (int)(cz >> 7));
                        if (key != last) { last = key; _known.TryGetValue(key, out piece); }
                        int bit = (int)(cz & 127) * Tile + (int)(cx & 127);
                        if (seen && n > 127)
                        {
                            if (piece == null) _known[key] = piece = new byte[Tile * Tile / 8];
                            if ((piece[bit >> 3] & 1 << (bit & 7)) == 0) { piece[bit >> 3] |= (byte)(1 << (bit & 7)); _changed = true; }
                        }
                        _picture[s * 2] = (byte)n;
                        _picture[s * 2 + 1] = remember && piece != null && (piece[bit >> 3] & 1 << (bit & 7)) != 0 ? (byte)255 : (byte)0;
                    }
                }
            }
            _fresh = true;
        });

        bool Seen(float dx, float dz, bool indoors)
        {
            float d2 = dx * dx + dz * dz;
            if (d2 > Far * Far) return false;
            float d = MathF.Sqrt(d2);
            if (d < 0.8f) return true;
            float way = (dx * facing.X + dz * facing.Y) / d;
            if (way < Ahead && d > behind) return false;
            bool lit = d < (indoors ? dark : open) || d < torch && way > cone;
            if (!lit) foreach (var l in lamps) if ((l.X - dx) * (l.X - dx) + (l.Y - dz) * (l.Y - dz) < LampReach * LampReach) { lit = true; break; }
            if (!lit) return false;
            float a = MathF.Atan2(dz, dx) * (Rays / MathF.Tau);
            return d < reach[(int)(a + Rays + 0.5f) % Rays] + Wall;
        }
    }

    /// <summary>The picture follows you: what is in both stays.</summary>
    private void Move(long x0, long z0)
    {
        var to = new byte[Side * Side];
        long dx = x0 - _x0, dz = z0 - _z0;
        for (int j = 0; j < Side; j++)
            for (int i = 0; i < Side; i++)
                if (i + dx is >= 0 and < Side && j + dz is >= 0 and < Side) to[j * Side + i] = _now[(j + dz) * Side + i + dx];
        (_now, _x0, _z0) = (to, x0, z0);
    }

    // ---- questions ------------------------------------------------------------------------------------------------------------------

    /// <summary>Your figure sees that spot now.</summary>
    public bool Sees(Vector3 at)
    {
        var (x, _, z) = WorldOrigin.ToWorld(at);
        lock (_lock)
        {
            long i = (long)Math.Floor(x / Cell) - _x0, j = (long)Math.Floor(z / Cell) - _z0;
            return i >= 0 && j >= 0 && i < Side && j < Side && _now[j * Side + i] > 100;
        }
    }

    /// <summary>It has seen that spot, on that storey.</summary>
    public bool Knows(Vector3 at, int storey = 0)
    {
        var (x, _, z) = WorldOrigin.ToWorld(at);
        long cx = (long)Math.Floor(x / Cell), cz = (long)Math.Floor(z / Cell);
        int bit = (int)(cz & 127) * Tile + (int)(cx & 127);
        lock (_lock) return _known.TryGetValue((storey, (int)(cx >> 7), (int)(cz >> 7)), out var p) && (p[bit >> 3] & 1 << (bit & 7)) != 0;
    }

    // ---- remembering -------------------------------------------------------------------------------------------------------------------

    /// <summary>Somebody else, who hasn't been anywhere.</summary>
    public void Forget()
    {
        lock (_lock) { _known.Clear(); Array.Clear(_now); _changed = true; }
        Save(true);
    }

    /// <param name="wait">Now, not in the background: the game is closing.</param>
    public void Save(bool wait)
    {
        _sinceSave = 0;
        if (Off || !_loaded || !_changed) return;
        if (wait) Write(); else Task.Run(Write);
    }

    private readonly object _writing = new();

    private void Write()
    {
        lock (_writing)
            try
            {
                using var to = new MemoryStream();
                lock (_lock)
                {
                    _changed = false;
                    using var w = new BinaryWriter(new BrotliStream(to, CompressionLevel.Fastest, true));
                    w.Write(1); w.Write(_known.Count);
                    foreach (var ((s, x, z), p) in _known) { w.Write(s); w.Write(x); w.Write(z); w.Write(p); }
                }
                File.WriteAllBytes(_path + ".new", to.ToArray());      // whole or not at all
                File.Move(_path + ".new", _path, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("Sight", e.Message); }
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            using var r = new BinaryReader(new BrotliStream(File.OpenRead(_path), CompressionMode.Decompress));
            if (r.ReadInt32() != 1) return;
            lock (_lock)
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var key = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
                    var p = r.ReadBytes(Tile * Tile / 8);
                    if (p.Length == Tile * Tile / 8) _known[key] = p;
                }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException) { Log.Error("Sight", $"what was seen is lost: {e.Message}"); }
    }

    /// <summary>For the self-test: writes the file, forgets, and reads it again.</summary>
    public void Reread()
    {
        _changed = true; Save(true);
        lock (_lock) _known.Clear();
        Load();
    }
}
