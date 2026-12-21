using System;
using System.Collections.Generic;
using System.Linq;
using BalticDrive.Core;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>The dark and what is in it: moonlight, the few street lamps that still work, and the eyes.</summary>
public sealed partial class Night : Node3D
{
    private readonly DirectionalLight3D _moon = new()
    {
        ShadowEnabled = true, RotationDegrees = new Vector3(-48, 35, 0), DirectionalShadowMaxDistance = 190, DirectionalShadowSplit1 = 0.42f, LightAngularDistance = 0.4f,
        DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
    };
    private readonly Godot.Environment _env = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, AmbientLightSource = Godot.Environment.AmbientSource.Color,
        TonemapMode = Godot.Environment.ToneMapper.Agx, SsaoEnabled = true, SsaoRadius = 1.6f, SsaoIntensity = 2.2f,
        GlowEnabled = true, GlowIntensity = 0.5f, GlowHdrThreshold = 1.1f,
    };

    private sealed class Lamp { public required OmniLight3D Light; public required MeshInstance3D Bulb; public uint Id; public float Strength; }
    private sealed class Pair { public required Node3D Node; public float Wait; }

    private readonly List<Lamp> _lamps = new();
    private readonly List<Pair> _eyes = new();
    /// <summary>Working lamp posts by map cell, in world metres.</summary>
    private readonly Dictionary<ulong, (double X, float Y, double Z, uint Id)[]> _posts = new();
    private readonly StandardMaterial3D _bulb = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }, _glint = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
    private readonly Random _random = new(1986);
    private double _time, _nextLook, _mistTurns = 400;
    private bool _misty;

    /// <summary>How much mist there is now, 0..1. Mist is weather: most of the night is clear; now and then it gathers over
    /// a minute and a half, stays a few minutes, and thins out again.</summary>
    public float Mist { get; private set; }

    public int LampsLit => _lamps.Count(l => l.Light.Visible);
    /// <summary>Each lamp's place and how strongly it burns (0: none), for the glow in the mist.</summary>
    public Vector4[] Glows() => _lamps.Select(l => new Vector4(l.Light.Position.X, l.Light.Position.Y, l.Light.Position.Z, l.Light.Visible ? l.Strength : 0)).ToArray();
    /// <summary>Is there a burning street lamp within so many metres of a place?</summary>
    public bool Lit(Vector3 at, float within) => _lamps.Any(l => l.Light.Visible && ((l.Light.Position - at) with { Y = 0 }).Length() < within);
    /// <summary>Where the burning lamps near you are.</summary>
    public IEnumerable<Vector3> Burning() => _lamps.Where(l => l.Light.Visible).Select(l => l.Light.Position);
    public int LampsWorking => _posts.Values.Sum(p => p.Length);

    public override void _Ready()
    {
        Name = "Night";
        AddChild(new WorldEnvironment { Environment = _env });
        AddChild(_moon);
        for (int i = 0; i < 10; i++)
        {
            var light = new OmniLight3D { OmniRange = 17, OmniAttenuation = 1.1f, ShadowEnabled = i < 4, ShadowBias = 0.08f, LightCullMask = i < 4 ? uint.MaxValue : ~(1u << 17), Visible = false };
            var bulb = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.34f, 0.1f, 0.5f) }, MaterialOverride = _bulb, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            light.AddChild(bulb);
            AddChild(light);
            _lamps.Add(new Lamp { Light = light, Bulb = bulb });
        }
        for (int i = 0; i < 6; i++)
        {
            var n = new Node3D { Visible = false };
            foreach (float s in new[] { -0.11f, 0.11f })
                n.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * 0.085f }, Position = new Vector3(s, 0, 0), MaterialOverride = _glint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            AddChild(n);
            _eyes.Add(new Pair { Node = n, Wait = 1 + i * 1.3f });
        }
    }

    public void Shift(Vector3 by)
    {
        foreach (var e in _eyes) e.Node.Position -= by;
        _nextLook = 0;      // the lamps are placed again at once
    }

    public void Update(Look look, MapWorld world, MapContentStreamer content, Figure you, Eye eye, float dt)
    {
        _time += dt;
        var m = look.Mood;
        _env.AmbientLightColor = m.Ambient; _env.AmbientLightEnergy = Mathf.Lerp(1.2f, 0.05f, look.Darkness);
        _env.SsilEnabled = look.Style == 1;
        _moon.LightColor = m.Moon; _moon.LightEnergy = Mathf.Lerp(1.8f, 0.06f, look.Darkness);
        _bulb.AlbedoColor = m.Lamp * 2.2f;
        _glint.AlbedoColor = m.Lamp.Lerp(new Color(0.85f, 1f, 0.45f), 0.6f) * 1.6f;
        if ((_nextLook -= dt) < 0) { _nextLook = 0.4; FindLamps(content, you.GlobalPosition); }
        foreach (var l in _lamps.Where(l => l.Light.Visible))
        {
            float k = 1;
            if (l.Id % 3 == 0)      // a bad contact
            {
                double t = _time * 1.7 + l.Id % 97;
                k = Math.Sin(t * 7.1) + Math.Sin(t * 12.7) + Math.Sin(t * 1.3) > 1.35 ? 0.12f : 1;
            }
            l.Light.LightColor = m.Lamp; l.Light.LightEnergy = 5f * k;
            l.Strength = k;
            l.Bulb.Visible = k > 0.5f;
        }
        Weather(look, dt);
        if (look.Eyes == 1) Watch(world, you, eye, dt);
        else foreach (var e in _eyes) e.Node.Visible = false;
    }

    public void Jump() { _posts.Clear(); _nextLook = 0; foreach (var e in _eyes) e.Node.Visible = false; }

    private void Weather(Look look, float dt)
    {
        if (look.Mist != 0) { Mist = Mathf.MoveToward(Mist, look.Mist == 2 ? 1 : 0, dt); return; }      // chosen in the menu: a second
        if ((_mistTurns -= dt) < 0)
        {
            _misty = !_misty;
            _mistTurns = _misty ? 200 + _random.NextDouble() * 200 : 500 + _random.NextDouble() * 700;
        }
        Mist = Mathf.MoveToward(Mist, _misty ? 1 : 0, dt / 90);
    }

    /// <summary>Lamp posts are drawn in bulk by the map; this reads where they stand, once per map cell, and puts real
    /// lights on the nearest ones that still work (two in five).</summary>
    private void FindLamps(MapContentStreamer content, Vector3 at)
    {
        var alive = new HashSet<ulong>();
        foreach (var cell in content.GetChildren().OfType<Node3D>().Where(c => c.HasMeta("wx")))
        {
            ulong id = cell.GetInstanceId();
            alive.Add(id);
            if (_posts.ContainsKey(id)) continue;
            double wx = cell.GetMeta("wx").AsDouble(), wz = cell.GetMeta("wz").AsDouble();
            var found = new List<(double, float, double, uint)>();
            foreach (var mm in cell.GetChildren().OfType<MultiMeshInstance3D>())
            {
                var box = mm.Multimesh.Mesh.GetAabb();
                if (box.Size.Y is < 8f or > 9f || box.End.Z < 1.5f) continue;       // only the lamp has this shape
                var b = mm.Multimesh.Buffer;
                for (int i = 0; i + 15 < b.Length; i += 16)
                {
                    double x = wx + b[i + 3] + b[i + 2] * 1.68, z = wz + b[i + 11] + b[i + 10] * 1.68;      // the end of the arm
                    uint h = Hash.Of((int)Math.Round(x * 2), (int)Math.Round(z * 2), 11);
                    if (Hash.F01(h) < 0.4f) found.Add((x, b[i + 7] + 7.9f, z, h));
                }
            }
            _posts[id] = found.ToArray();
        }
        foreach (var gone in _posts.Keys.Where(k => !alive.Contains(k)).ToList()) _posts.Remove(gone);
        var near = _posts.Values.SelectMany(p => p).Select(p => (P: WorldOrigin.ToLocal(p.X, p.Y, p.Z), p.Id))
            .Where(p => p.P.DistanceTo(at) < 60).OrderBy(p => p.P.DistanceSquaredTo(at)).Take(_lamps.Count).ToList();
        for (int i = 0; i < _lamps.Count; i++)
        {
            _lamps[i].Light.Visible = i < near.Count;
            if (i >= near.Count) continue;
            _lamps[i].Light.Position = near[i].P + Vector3.Down * 0.1f; _lamps[i].Id = near[i].Id;
        }
    }

    /// <summary>Eyes open in the dark round you and are gone the moment the torch finds them.</summary>
    private void Watch(MapWorld world, Figure you, Eye eye, float dt)
    {
        var me = you.GlobalPosition;
        foreach (var e in _eyes)
        {
            var to = e.Node.Position - me; to.Y = 0;
            float d = to.Length();
            if (e.Node.Visible)
            {
                bool lit = you.TorchOn && d < 24 && to.Normalized().Dot(you.Facing) > 0.86f;
                if (lit || d < 4.5f || d > 34) { e.Node.Visible = false; e.Wait = 3 + _random.NextSingle() * 7; continue; }
                e.Node.Rotation = new Vector3(0, MathF.Atan2(eye.Ahead.X, eye.Ahead.Z), 0);
                e.Node.Scale = new Vector3(1, (_time + e.Wait * 10) % 4.3 < 0.12 ? 0.05f : 1, 1);      // a blink
                continue;
            }
            if ((e.Wait -= dt) > 0 || you.Frozen) continue;
            e.Wait = 0.5f;
            float a = _random.NextSingle() * MathF.Tau, r = 8 + _random.NextSingle() * 12;
            var way = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
            if (you.TorchOn && way.Dot(you.Facing) > 0.7f) continue;
            var (x, _, z) = WorldOrigin.ToWorld(me + way * r);
            if (world.InBuilding(x, z, 0.6f) || world.RoadEdgeDistance(x, z) < 1) continue;
            e.Node.Position = WorldOrigin.ToLocal(x, world.Height(x, z) + 0.5 + _random.NextSingle() * 0.9, z);
            e.Node.Visible = true;
            e.Wait = _random.NextSingle();
        }
    }
}
