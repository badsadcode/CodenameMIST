using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Core;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>Every sound by name, in several takes: recordings from game/Sounds (name.wav, or name_1.wav, name_2.ogg, name_3.mp3 ...)
/// where there are any, else what <see cref="SoundMaker"/> makes. docs/SOUND_SPEC.md lists the names.</summary>
public static class SoundShelf
{
    public static string Folder = ProjectSettings.GlobalizePath("res://Sounds/");
    private static readonly ConcurrentDictionary<string, AudioStream[]> _made = new();
    private static readonly Dictionary<string, AudioStream[]> _recorded = new();
    private static readonly Dictionary<string, int> _last = new();
    private static readonly Random _dice = new();
    /// <summary>For the test: always the first take.</summary>
    public static bool Same;
    public static Task Ready { get; private set; } = Task.CompletedTask;

    /// <summary>Reads the recordings, and makes the rest while the world loads.</summary>
    public static void Open()
    {
        _recorded.Clear();
        if (Directory.Exists(Folder))
            foreach (var g in Directory.GetFiles(Folder).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".wav" or ".ogg" or ".mp3").OrderBy(f => f).GroupBy(f => NameOf(Path.GetFileNameWithoutExtension(f))))
            {
                var takes = g.Select(Read).OfType<AudioStream>().ToArray();
                if (takes.Length > 0) _recorded[g.Key] = takes;
            }
        if (_recorded.Count > 0) Log.Info("Sound", $"recordings of {string.Join(", ", _recorded.Select(r => $"{r.Key} ({r.Value.Length})"))}");
        if (_made.IsEmpty) Ready = Task.Run(() => Parallel.For(0, SoundMaker.All.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
        {
            var (name, takes, _, loop, _) = SoundMaker.All[i];
            _made[name] = Enumerable.Range(0, takes).Select(k => (AudioStream)Wav(SoundMaker.Make(i, k), loop)).ToArray();
        }));
    }

    /// <summary>infected_idle_3 is a take of infected_idle.</summary>
    private static string NameOf(string file) => file.LastIndexOf('_') is > 0 and var at && int.TryParse(file[(at + 1)..], out _) ? file[..at] : file;

    private static AudioStream? Read(string path)
    {
        try
        {
            return Path.GetExtension(path).ToLowerInvariant() switch { ".wav" => AudioStreamWav.LoadFromFile(path), ".ogg" => AudioStreamOggVorbis.LoadFromFile(path), _ => AudioStreamMP3.LoadFromFile(path) };
        }
        catch (Exception e) { Log.Warn("Sound", $"can't read {path}: {e.Message}"); return null; }
    }

    private static AudioStreamWav Wav(float[] x, bool loop)
    {
        var bytes = new byte[x.Length * 2];
        for (int i = 0; i < x.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 2), (short)(Math.Clamp(x[i], -1, 1) * 32767));
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = SoundMaker.Rate, Data = bytes, LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = loop ? x.Length : 0 };
    }

    public static bool Recorded(string name) => _recorded.ContainsKey(name);

    /// <summary>One take, never the same twice running. Null: there's none (yet).</summary>
    public static AudioStream? Take(string name)
    {
        if (!_recorded.TryGetValue(name, out var takes) && !_made.TryGetValue(name, out takes)) return null;
        int last = _last.GetValueOrDefault(name, -1), k = _dice.Next(takes.Length);
        if (k == last && takes.Length > 1) k = (k + 1) % takes.Length;
        if (Same) k = 0;
        _last[name] = k;
        return takes[k];
    }
}

/// <summary>
/// What you hear, with your figure's ears: left on the screen is left, a wall in between makes it dull, a stairwell echoes. A groan always
/// belongs to somebody who is there. Volumes are in decibels (6 less is half as strong).
/// </summary>
public sealed partial class Sounds : Node3D
{
    private const string All = "All", World = "World", Walled = "Walled", Own = "Own", Air = "Air";

    private readonly Figure _you;
    private readonly Horde _horde;
    private readonly Rooms _rooms;
    private readonly Night _night;
    private readonly Eye _eye;
    private readonly MapWorld _world;
    private readonly Look _look;
    private readonly Func<Body> _body;
    private readonly AudioListener3D _ears = new();
    private readonly Random _dice = new();
    private readonly AudioEffectReverb _echo = new() { Dry = 1, Hipass = 0.15f, Spread = 0.7f };
    private readonly AudioEffectLowPassFilter _outside = new() { CutoffHz = 18000 };

    /// <summary>One thing being heard somewhere.</summary>
    private sealed class Heard { public required AudioStreamPlayer3D From; public Node3D? With; public float Up, Loud; public bool Dull; public double Look; public string Name = ""; }
    private sealed class Throat { public Infected.State Was; public double Next; public float Walked; public Vector3 At; public Heard? Says; public double Until; }

    private readonly List<Heard> _heard = new();
    private readonly Dictionary<Infected, Throat> _throats = new();
    private readonly List<(double In, Action Do)> _later = new();
    private readonly AudioStreamPlayer _wind = new() { Bus = Air }, _gust = new() { Bus = Air }, _breath = new() { Bus = Own };
    private readonly AudioStreamPlayer3D[] _lamps = [new(), new(), new()];
    private readonly AudioStreamPlayer3D _water = new();
    private readonly Vector4[] _lampWas = new Vector4[3];
    private double _buzzed;
    private AudioStreamPlayer? _hands;
    private string? _handsDo;
    private double _time, _beat, _waterIn, _farIn = 60, _roomIn;
    private float _stepped, _waterLoud, _gustNow;
    private bool _left, _climbed, _started;

    /// <summary>For the test: everything that was started, and how.</summary>
    public readonly List<(string Name, Vector3 At, bool Dull)> Diary = new();

    public Sounds(Figure you, Horde horde, Rooms rooms, Night night, Eye eye, MapWorld world, Look look, Func<Body> body)
    {
        (_you, _horde, _rooms, _night, _eye, _world, _look, _body) = (you, horde, rooms, night, eye, world, look, body);
        Name = "Sounds";
        horde.Voice += Voice;
    }

    /// <summary>The paths sound takes to the loudspeakers. <paramref name="mute"/>: a test, made and measured but not heard.</summary>
    private void Paths(bool mute)
    {
        void Add(string name, string to, params AudioEffect[] through)
        {
            AudioServer.AddBus(); int i = AudioServer.BusCount - 1;
            AudioServer.SetBusName(i, name); AudioServer.SetBusSend(i, to);
            foreach (var e in through) AudioServer.AddBusEffect(i, e);
        }
        Add(All, "Master", new AudioEffectHardLimiter { CeilingDb = -1 }); Add(World, All, _echo); Add(Own, All); Add(Air, All, _outside);
        Add(Walled, World, new AudioEffectLowPassFilter { CutoffHz = 520 });
        AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(Walled), -7);
        AudioServer.SetBusMute(0, mute);
    }

    public bool Mute { get; init; }
    /// <summary>A test wants no wind, lamps or water.</summary>
    public bool Still;
    public float EchoNow => _echo.Wet;
    public void TestSay(Infected i, string what) => Say(i, what, 0);

    public override void _Ready()
    {
        Paths(Mute);
        SoundShelf.Open();
        AddChild(_ears); _ears.MakeCurrent();
        foreach (var p in new[] { _wind, _gust, _breath }) { p.VolumeDb = -80; AddChild(p); }
        foreach (var p in _lamps.Append(_water)) { p.Bus = World; p.VolumeDb = -80; p.MaxDistance = p == _water ? 40 : 16; p.UnitSize = p == _water ? 5 : 2.5f; AddChild(p); }
    }

    /// <summary>The loops go on for ever; a recorded one is started again when it ends.</summary>
    private void StartLoops()
    {
        if (_started || !SoundShelf.Ready.IsCompleted) return;
        _started = true;
        void Loop(Node p, string name)
        {
            if (p is AudioStreamPlayer a) { a.Stream = SoundShelf.Take(name); a.Finished += () => { if (SoundShelf.Recorded(name)) a.Stream = SoundShelf.Take(p == _breath ? Woman ? "you_breath_f" : "you_breath_m" : name); a.Play(); }; a.Play(); }
            if (p is AudioStreamPlayer3D b) { b.Stream = SoundShelf.Take(name); b.Finished += () => b.Play(); b.Play(_dice.NextSingle()); }
        }
        Loop(_wind, "wind"); Loop(_gust, "wind_gust"); Loop(_breath, Woman ? "you_breath_f" : "you_breath_m"); Loop(_water, "water_edge");
        foreach (var l in _lamps) Loop(l, "lamp_hum");
    }

    public bool Woman { get; private set; }
    /// <summary>Whose voice yours is.</summary>
    public void Be(bool woman) { Woman = woman; if (_started) { _breath.Stream = SoundShelf.Take(woman ? "you_breath_f" : "you_breath_m"); _breath.Play(); } }

    // ---- playing --------------------------------------------------------------------------------------------------------------

    /// <summary>Plays a sound at a place, or with somebody who moves. <paramref name="full"/>: up to so many metres it's at its loudest;
    /// <paramref name="reach"/>: beyond so many it isn't heard.</summary>
    private Heard? At(string name, Vector3 at, float loud, float full = 4, float reach = 35, float pitch = 1, Node3D? with = null, float up = 0)
    {
        var ears = Ears;
        if (at.DistanceTo(ears) > reach || SoundShelf.Take(name) is not { } s) return null;
        var h = _heard.FirstOrDefault(x => !x.From.Playing);
        if (h == null)
        {
            if (_heard.Count >= 28) return null;
            _heard.Add(h = new Heard { From = new AudioStreamPlayer3D() }); AddChild(h.From);
        }
        (h.With, h.Up, h.Loud, h.Name) = (with, up, loud, name);
        h.Dull = Behind(at); h.Look = 0.2;
        var p = h.From;
        p.Stream = s; p.VolumeDb = loud; p.UnitSize = full; p.MaxDistance = reach; p.PitchScale = pitch * (SoundShelf.Same ? 1 : 0.96f + 0.08f * _dice.NextSingle());
        p.Bus = h.Dull ? Walled : World; p.GlobalPosition = at;
        p.Play();
        Note(name, at, h.Dull);
        return h;
    }

    /// <summary>Your own: in both ears, from no direction.</summary>
    private AudioStreamPlayer? Mine(string name, float loud, float pitch = 1, string through = Own)
    {
        if (SoundShelf.Take(name) is not { } s) return null;
        var p = new AudioStreamPlayer { Stream = s, VolumeDb = loud, PitchScale = pitch * (0.97f + 0.06f * _dice.NextSingle()), Bus = through };
        AddChild(p); p.Play(); p.Finished += p.QueueFree;
        Note(name, _you.GlobalPosition, false);
        return p;
    }

    private void Note(string name, Vector3 at, bool dull) { Diary.Add((name, at, dull)); if (Diary.Count > 600) Diary.RemoveRange(0, 300); }

    private Vector3 Ears => _you.GlobalPosition + Vector3.Up * 1.6f;

    /// <summary>Is there a wall or a floor between your ears and a place? Fences and tree trunks don't stop a sound.</summary>
    private bool Behind(Vector3 at)
    {
        var from = Ears;
        if (from.DistanceTo(at) < 0.8f) return false;
        bool inside = _rooms.Holding(at, null) != null || _rooms.AtADoor(at);
        uint solid = Bodies.Interior | (inside && _you.Through ? 0 : Bodies.Buildings);
        for (int fences = 0; fences < 4; fences++)
        {
            using var q = PhysicsRayQueryParameters3D.Create(from, at, solid);
            var hit = _you.GetWorld3D().DirectSpaceState.IntersectRay(q);
            if (hit.Count == 0) return false;
            var on = hit["position"].AsVector3();
            if (!_horde.SeeThrough(on)) return true;
            on += (at - from).Normalized() * 0.15f;
            if ((at - on).Dot(at - from) <= 0) return false;
            from = on;
        }
        return true;
    }

    private void Later(double seconds, Action what) => _later.Add((seconds, what));

    // ---- what others make --------------------------------------------------------------------------------------------------------

    private static string Of(Infected i, string what) => $"infected_{what}{(i.Woman ? "_w" : "")}";

    private void Say(Infected i, string what, float loud, bool now = true)
    {
        if (!_throats.TryGetValue(i, out var t)) _throats[i] = t = new Throat { Was = i.Now, At = i.GlobalPosition };
        if (t.Until > _time) { if (!now) return; if (t.Says is { } old && old.With == i) old.From.Stop(); }
        t.Says = At(Of(i, what), i.GlobalPosition + Vector3.Up * 1.6f, loud, 8, Rules.HearThem, i.Throat, i, 1.6f);
        t.Until = _time + (t.Says?.From.Stream.GetLength() ?? 0);
    }

    /// <summary>What happens to them (<see cref="Infected"/> tells).</summary>
    private void Voice(Infected i, string what)
    {
        switch (what)
        {
            case "attack": Say(i, what, 0); break;
            case "hurt": Say(i, what, -2); break;
            case "die": Say(i, what, -1); break;
            case "fall": Later(0.45, () => { if (IsInstanceValid(i) && i.IsInsideTree()) At("body_fall", i.GlobalPosition + Vector3.Up * 0.3f, -3, 3); }); break;
        }
    }

    private void Others(double dt)
    {
        foreach (var gone in _throats.Keys.Where(i => !IsInstanceValid(i) || !i.IsInsideTree()).ToList()) _throats.Remove(gone);
        int speaking = _throats.Values.Count(t => t.Until > _time);
        foreach (var i in _horde.All)
        {
            float d = i.GlobalPosition.DistanceTo(_you.GlobalPosition);
            if (!_throats.TryGetValue(i, out var t))
            {
                if (d > Rules.HearThem) continue;
                _throats[i] = t = new Throat { Was = i.Now, At = i.GlobalPosition, Next = _dice.NextDouble() * 6 };
            }
            // their feet
            t.Walked += ((i.GlobalPosition - t.At) with { Y = 0 }).Length(); t.At = i.GlobalPosition;
            if (t.Walked > 0.62f && i.Now is not (Infected.State.Dead or Infected.State.Down)) { t.Walked = 0; if (d < 20) At("infected_shuffle", i.GlobalPosition + Vector3.Up * 0.1f, -9, 2.5f, 20); }
            // their voices
            if (i.Now == Infected.State.Dead) { t.Was = i.Now; continue; }
            if (i.Now == Infected.State.Chase && t.Was is Infected.State.Wander or Infected.State.Search && i.Now == Infected.State.Chase) { Say(i, "notice", 0); t.Next = 1.5 + _dice.NextDouble() * 1.5; }
            t.Was = i.Now;
            if (i.Now == Infected.State.Down || (t.Next -= dt) > 0) continue;
            bool after = i.Now == Infected.State.Chase;
            t.Next = after ? 1.8 + _dice.NextDouble() * 3.2 : i.Now == Infected.State.Search ? 3 + _dice.NextDouble() * 4 : 5 + _dice.NextDouble() * 10;
            if (speaking >= 6 || d > Rules.HearThem) continue;       // a crowd doesn't drown the rest
            speaking++;
            Say(i, after ? "chase" : "idle", after ? -2 : -6, now: false);
        }
    }

    // ---- what you make --------------------------------------------------------------------------------------------------------------

    /// <summary>What is under your feet.</summary>
    public string Underfoot()
    {
        if (_rooms.Here != null)
            return _rooms.Room?.Kind switch
            {
                "bathroom" or "toilet" or "kitchen" or "stair" or "nave" or "sanctuary" or "porch" or "shop" or "changing" => "tiles",
                "workshop" or "warehouse" or "garage" => "asphalt",
                _ => "wood",
            };
        var (x, _, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
        if (NewRoads.Underfoot(x, z) is { } on) return on;
        if (_world.RoadEdgeDistance(x, z, 2) <= 0) return "asphalt";
        return _world.LandAt(x, z) switch { MapLand.Paved => "paving", MapLand.Sand or MapLand.Farmyard => "gravel", _ => "grass" };
    }

    private void Feet()
    {
        if (_you.Climbing != _climbed)
        {
            _climbed = _you.Climbing; _stepped = 0;
            if (_climbed) At(_horde.SeeThrough(_you.GlobalPosition + _you.Facing * 0.5f) || _horde.SeeThrough(_you.GlobalPosition + _you.Facing * 0.9f) ? "climb_fence" : "climb_wall", _you.GlobalPosition + Vector3.Up, -5, 3);
            else Tread(-3, 0.9f);
        }
        float v = (_you.Moved with { Y = 0 }).Length();
        if (_you.Down || _you.Climbing || v < 0.25f) { _stepped = 0.3f; return; }
        // as long as a step is at that pace
        _stepped += v * (float)_dt;
        if (_stepped < (v < 1.4f ? 0.58f : Mathf.Lerp(0.74f, 1.35f, Mathf.Clamp((v - 1.8f) / 4.6f, 0, 1)))) return;
        _stepped = 0; _left = !_left;
        // as loud to you as to them
        Tread(Mathf.LinearToDb(Math.Clamp(_horde.Loudness / Rules.HearSprint, 0.03f, 1.2f)) * 0.75f - 5, _left ? 1 : 1.04f);
    }
    private double _dt;
    private void Tread(float loud, float pitch) => At("step_" + Underfoot(), _you.GlobalPosition + _eye.Right * (_left ? -0.25f : 0.25f) + Vector3.Up * 0.8f, loud, 3, 20, pitch);

    /// <summary>What your hands are busy with, as a sound's name; null: nothing.</summary>
    public void Hands(string? what)
    {
        if (what == _handsDo && (what == null || _hands != null && IsInstanceValid(_hands) && _hands.Playing)) return;
        if (what != _handsDo && _hands != null && IsInstanceValid(_hands)) { var old = _hands; var t = CreateTween(); t.TweenProperty(old, "volume_db", -60, 0.15); t.TweenCallback(Callable.From(old.QueueFree)); }
        _handsDo = what;
        _hands = what == null ? null : Mine(what, -8, 1, World);
    }

    public void Swing() => Mine("swing", -9, 1, World);
    public void Torch() => Mine("torch_click", -12);
    public void Click() => Mine("ui_click", -16);
    public void Rustle() => Mine("ui_open", -14);
    public void Search(bool body) => Mine(body ? "search_clothes" : "search_furniture", -9, 1, World);
    public void Struck(bool head) { Mine(Woman ? "you_hurt_f" : "you_hurt_m", -4, 1, World); At("hit_blunt", Ears, -6); if (head) Mine("ringing", -10); }
    public void Fell() => Later(0.5, () => Mine("body_fall", -2, 1, World));
    public void Landed(Vector3 on, string arm, bool hands, bool blade)
    {
        At(hands ? "shove" : blade ? "hit_sharp" : "hit_blunt", on + Vector3.Up * 1.2f, hands ? -6 : -1, 4, 35, arm == "axe" ? 0.8f : 1);
        if (arm == "saucepan") At("pan", on + Vector3.Up * 1.4f, -5);
    }

    private void Inside(double dt)
    {
        var b = _body();
        // the heart: when frightened, or badly off
        float f = _you.Down ? 0 : MathF.Max((b.Fear - 0.3f) / 0.7f, (38 - b.Health) / 38);
        if (f > 0 && (_beat -= dt) <= 0) { _beat = 60.0 / Mathf.Lerp(72, 138, Math.Clamp(f, 0, 1)); Mine("heartbeat", Mathf.Lerp(-22, -7, Math.Clamp(f, 0, 1))); }
        int winded = _you.Down ? 0 : b.Winded.Level;
        Ease(_breath, winded switch { 0 => -80, 1 => -26, 2 => -18, 3 => -13, _ => -9 }, dt, 1.5f);
        _breath.PitchScale = 0.92f + 0.08f * winded;
    }

    /// <summary>A loop's loudness on its way to another (as strength, not decibels: from nothing it could never get going).</summary>
    private static void Ease(AudioStreamPlayer p, float to, double dt, float quick)
    {
        float now = p.VolumeDb <= -79 ? 0 : Mathf.DbToLinear(p.VolumeDb), next = Mathf.Lerp(now, to <= -60 ? 0 : Mathf.DbToLinear(to), 1 - MathF.Exp(-quick * (float)dt));
        p.VolumeDb = next < 0.0002f && next <= now ? -80 : Mathf.LinearToDb(MathF.Max(next, 0.00011f));
    }

    // ---- the world ------------------------------------------------------------------------------------------------------------------

    private void Weather(double dt)
    {
        bool inside = _rooms.Here != null;
        float t = (float)_time;
        // the wind comes and goes; mist lies still
        float g = Math.Clamp(0.5f + 0.32f * MathF.Sin(t * 0.21f) + 0.24f * MathF.Sin(t * 0.083f + 2) + 0.16f * MathF.Sin(t * 0.51f + 4), 0, 1);
        _gustNow = Mathf.Lerp(_gustNow, g, 1 - MathF.Exp(-(float)dt));
        float still = 1 - 0.75f * _night.Mist;
        Ease(_wind, Mathf.LinearToDb(still * (0.05f + 0.05f * _gustNow)) - (inside ? 5 : 0), dt, 2);
        Ease(_gust, Mathf.LinearToDb(MathF.Max(0.0005f, still * 0.07f * _gustNow * _gustNow)) - (inside ? 6 : 0), dt, 2);
        _outside.CutoffHz = Mathf.Lerp(_outside.CutoffHz, inside ? 420 : 16000, 1 - MathF.Exp(-5 * (float)dt));
        // each room answers in its own way
        if ((_roomIn -= dt) <= 0)
        {
            _roomIn = 0.2;
            float area = _rooms.Room?.Area ?? 0;
            var (size, wet, damp) = !inside ? (0.25f, 0.025f, 0.8f) : _rooms.Room?.Kind switch
            {
                "nave" or "sanctuary" => (0.95f, 0.38f, 0.25f), "stair" => (0.7f, 0.26f, 0.3f), "bathroom" or "toilet" => (0.35f, 0.18f, 0.2f),
                _ => area > 80 ? (0.8f, 0.25f, 0.4f) : (0.28f, 0.07f, 0.7f),
            };
            _echo.RoomSize = Mathf.Lerp(_echo.RoomSize, size, 0.4f); _echo.Wet = Mathf.Lerp(_echo.Wet, wet, 0.4f); _echo.Damping = Mathf.Lerp(_echo.Damping, damp, 0.4f);
        }
    }

    private void Lamps()
    {
        var near = _night.Glows().Where(l => l.W > 0).OrderBy(l => new Vector3(l.X, l.Y, l.Z).DistanceSquaredTo(Ears)).Take(_lamps.Length).ToArray();
        for (int k = 0; k < _lamps.Length; k++)
        {
            if (k >= near.Length) { _lamps[k].VolumeDb = -80; _lampWas[k] = default; continue; }
            var at = new Vector3(near[k].X, near[k].Y - 3.5f, near[k].Z);       // (lower than it hangs: 8 m up it would hardly be heard)
            bool same = new Vector3(_lampWas[k].X, _lampWas[k].Y, _lampWas[k].Z).DistanceTo(new Vector3(near[k].X, near[k].Y, near[k].Z)) < 1;
            // (a bad contact goes many times a second; not every one is heard)
            if (same && near[k].W < 0.5f && _lampWas[k].W >= 0.5f && _time - _buzzed > 2.5) { _buzzed = _time - 2 * _dice.NextDouble(); At("lamp_buzz", at, -12, 3, 18); }
            _lamps[k].GlobalPosition = at; _lamps[k].VolumeDb = near[k].W < 0.5f ? -36 : -21; _lamps[k].Bus = _rooms.Here != null ? Walled : World;
            _lampWas[k] = near[k];
        }
    }

    /// <summary>The nearest water's edge, looked for once a second.</summary>
    private void Shore(double dt)
    {
        if ((_waterIn -= dt) <= 0)
        {
            _waterIn = 1;
            var (x, _, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
            (_waterLoud, float d) = (0, 0);
            foreach (float r in new[] { 0.5f, 5, 11, 19, 29 })
            {
                for (int k = 0; k < (r < 1 ? 1 : 12) && _waterLoud == 0; k++)
                {
                    double px = x + Math.Cos(k * Math.Tau / 12) * r, pz = z + Math.Sin(k * Math.Tau / 12) * r; float level = _world.Water(px, pz);
                    if (float.IsNaN(level) || level < _world.Height(px, pz)) continue;
                    _waterLoud = 1; d = r; _water.GlobalPosition = WorldOrigin.ToLocal(px, level + 0.3, pz);
                }
                if (_waterLoud > 0) break;
            }
        }
        _water.VolumeDb = Mathf.Lerp(_water.VolumeDb, _waterLoud > 0 ? _rooms.Here != null ? -26 : -10 : -60, 1 - MathF.Exp(-2 * (float)dt));
        // far off, now and then. Barking, screams and crows only as recordings: made-up ones fool nobody
        if (Rules.FarSounds <= 0 || (_farIn -= dt) > 0) return;
        _farIn = Rules.FarSounds * 60 * (0.4 + 1.2 * _dice.NextDouble());
        var some = new[] { "far_metal", "far_dog", "far_scream", "crows" }.Where(n => n == "far_metal" || SoundShelf.Recorded(n)).ToArray();
        float a = _dice.NextSingle() * MathF.Tau;
        At(some[_dice.Next(some.Length)], Ears + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * (55 + 30 * _dice.NextSingle()), -9, 30, 120);
    }

    // ---- all of it -------------------------------------------------------------------------------------------------------------------

    public void Update(double dt)
    {
        _time += dt; _dt = dt;
        AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(All), _look.Volume <= 0.001f ? -80 : Mathf.LinearToDb(_look.Volume * _look.Volume) + 6);
        _ears.GlobalTransform = new Transform3D(Basis.LookingAt(_eye.Ahead, Vector3.Up), Ears);
        StartLoops();
        if (!_started || _you.Frozen) { foreach (var p in new[] { _wind, _gust, _breath }) p.VolumeDb = -80; return; }
        for (int k = _later.Count - 1; k >= 0; k--)
        {
            var (left, what) = _later[k];
            if (left > dt) _later[k] = (left - dt, what); else { _later.RemoveAt(k); what(); }
        }
        foreach (var h in _heard)
        {
            if (!h.From.Playing) { h.With = null; continue; }
            if (h.With != null && IsInstanceValid(h.With) && h.With.IsInsideTree()) h.From.GlobalPosition = h.With.GlobalPosition + Vector3.Up * h.Up;
            if ((h.Look -= dt) > 0) continue;
            h.Look = 0.2; h.Dull = Behind(h.From.GlobalPosition); h.From.Bus = h.Dull ? Walled : World;
        }
        Others(dt); Feet(); Inside(dt); Weather(dt);
        if (Still) { foreach (var p in _lamps.Append(_water)) p.VolumeDb = -80; _wind.VolumeDb = _gust.VolumeDb = -80; } else { Lamps(); Shore(dt); }
    }

    /// <summary>The world's middle moved.</summary>
    public void Shift(Vector3 by)
    {
        foreach (var h in _heard) h.From.Position -= by;
        foreach (var t in _throats.Values) t.At -= by;
        for (int k = 0; k < 3; k++) _lampWas[k] = default;
        _water.Position -= by;
    }

    /// <summary>Somewhere else: nothing from there is heard here.</summary>
    public void Jump() { foreach (var h in _heard) h.From.Stop(); _throats.Clear(); _later.Clear(); _waterIn = 0; _waterLoud = 0; _water.VolumeDb = -80; }
}
