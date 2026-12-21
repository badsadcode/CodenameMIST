using System;
using System.Linq;
using BadBuilding.Generation;
using BalticDrive.OnFoot;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// One of the infected. Strolls about its home until it sees or hears you, then comes, slowly, by the way you went (your own
/// footsteps, <see cref="Horde"/>), and hits out at arm's length. It can't climb. Who is dead is the <see cref="Stash"/>'s to remember.
/// </summary>
public sealed partial class Infected : CharacterBody3D
{
    public enum State { Wander, Search, Chase, Down, Dead }

    public const float ArmsLength = 0.95f;
    private const float WalkClip = 0.9f;       // the speed the walking clip looks right at (m/s)

    public readonly string Key;
    public State Now { get; private set; } = State.Wander;
    public float Health { get; private set; } = Rules.Toughness;
    public Vector3 Home;
    /// <summary>How fast it comes after you (m/s); your walk is 1.8.</summary>
    public readonly float Pace;
    /// <summary>The building it is in, to show it only with its own storey.</summary>
    public Rooms.Inside? In;

    private readonly Horde _horde;
    private readonly ulong _seed;
    private readonly Feet _feet;
    private readonly Node3D _smooth = new(), _model = new();
    private readonly Random _dice;
    private AnimationPlayer? _player;
    private string _clip = "";
    private Vector3 _goal, _push;
    private double _think, _rest, _lost, _strike, _cool, _reel, _down, _hold;
    private bool _struck, _rising;
    private float _lastY;

    public Infected(string key, Horde horde)
    {
        (Key, _horde) = (key, horde);
        _seed = Rng.Fnv1a(key);
        _dice = new Random((int)_seed);
        _feet = new Feet(this);
        Pace = Mathf.Lerp(Rules.PaceSlowest, Rules.PaceFastest, _seed % 100 / 99f);
        _think = _dice.NextDouble() * 0.2;
    }

    /// <summary>One of those before you, up again, with what they carried.</summary>
    public bool WasYou => Key.StartsWith("gone/");
    /// <summary>And the looks they had. Set before it's put into the world.</summary>
    public int WasSeed;

    public Vector3 Facing => -GlobalBasis.Z;
    public bool Woman { get; private set; }
    /// <summary>How high its voice is (1: as anybody's).</summary>
    public float Throat => 0.88f + _seed % 25 / 100f;

    public override void _Ready()
    {
        CollisionLayer = Bodies.Characters;
        Outside(true);
        AddChild(Feet.Shape());
        AddChild(_smooth); _smooth.AddChild(_model);
        var look = Clothes(_seed);
        if (WasYou) { string skin = look.Skin; look = Person.Look(WasSeed); look.Skin = skin; }
        Woman = look.Body == "woman";
        var (_, tree) = look.Build(_model);
        _player = _model.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
        if (tree != null) { tree.Active = false; tree.QueueFree(); }       // the clips played straight cost far less than the blending
        foreach (string loop in new[] { "ZombieWalk", "IdleDrunk" }) if (_player?.HasAnimation(loop) == true) _player.GetAnimation(loop).LoopMode = Animation.LoopModeEnum.Linear;
        Play("IdleDrunk", 0.8f + _dice.NextSingle() * 0.4f);
        _player?.Advance(_dice.NextDouble() * 3);
        _lastY = GlobalPosition.Y; _goal = GlobalPosition; _rest = _dice.NextDouble() * 6;
    }

    /// <summary>What there is to wear: so many in so many have one of these.</summary>
    private static (string Slot, int One, int Of, string[] Ids)[] Racks(bool woman) => new[]
    {
        ("hair", 1, 1, woman ? new[] { "long", "bun", "ponytail", "messy" } : new[] { "short", "short", "messy" }),
        ("top", 1, 1, new[] { "tee", "longsleeve", "jacket", "coat", "sweater", "shirt", "shirt", "polo", "hoodie" }),
        ("bottom", 1, 1, woman ? new[] { "skirt", "pants", "jeans" } : new[] { "pants", "jeans", "pants", "cargo" }),
        ("feet", 7, 8, new[] { "boots", "sneakers", "sneakers" }),
        ("beard", woman ? 0 : 1, 3, new[] { "stubble", "full", "mustache" }),
        ("head", 1, 4, new[] { "beanie", "cap", "flatcap", "ushanka" }),
        ("armor", 1, 14, new[] { "hivis" }), ("neck", 1, 6, new[] { "scarf" }),
    };

    private static readonly System.Collections.Generic.List<Resource> Kept = new();

    /// <summary>Takes every piece of clothing off the disk once, behind the loading screen; otherwise the first few you meet make
    /// the game stutter.</summary>
    public static void OpenWardrobe(Node under)
    {
        if (Kept.Count > 0) return;
        foreach (bool woman in new[] { false, true })
        {
            string body = woman ? "woman" : "man";
            Kept.Add(ResourceLoader.Load($"{PlayerLook.Folder}{body}.glb"));
            var racks = Racks(woman);
            for (int i = 0; i < Math.Max(PlayerLook.Wardrobe.Faces, racks.Max(r => r.Ids.Length)); i++)
            {
                var look = new PlayerLook { Body = body, Face = i % PlayerLook.Wardrobe.Faces };
                foreach (var (slot, one, _, ids) in racks) if (one > 0) look.Wear[slot] = new PlayerLook.Garment { Id = ids[i % ids.Length] };
                var model = new Node3D { Visible = false };
                under.AddChild(model);
                look.Build(model);
                model.Free();
            }
        }
    }

    /// <summary>What they had on: ordinary clothes, faded, on greyish skin. The same one always wears the same.</summary>
    private static PlayerLook Clothes(ulong seed)
    {
        var r = new Random((int)(seed >> 8));
        string Of(params string[] of) => of[r.Next(of.Length)];
        string Faded() => "#" + Color.FromHsv(r.NextSingle(), 0.1f + r.NextSingle() * 0.28f, 0.18f + r.NextSingle() * 0.34f).ToHtml(false);
        bool woman = r.Next(2) == 0;
        var look = new PlayerLook
        {
            Body = woman ? "woman" : "man", Face = r.Next(PlayerLook.Wardrobe.Faces),
            Skin = Of("#8f9a80", "#9aa08c", "#87907f", "#a09c86", "#7d8a78"), Hair = Of("#2a241e", "#4a3a28", "#6a6258", "#1c1a18", "#84745c"),
        };
        void Wear(string slot, string id) => look.Wear[slot] = new PlayerLook.Garment { Id = id, Color = Faded(), Color2 = Faded() };
        var racks = Racks(woman);
        foreach (var (slot, one, of, ids) in racks) if (r.Next(of) < one) Wear(slot, Of(ids));
        return look;
    }

    private void Play(string clip, float speed = 1, float blend = 0.25f, bool again = false)
    {
        if (_player == null || !_player.HasAnimation(clip)) return;
        _player.SpeedScale = speed;
        if (_clip == clip && !again) return;
        if (_clip == clip) _player.Stop(true);
        _clip = clip;
        _player.Play(clip, blend);
    }
    private double Length(string clip) => _player?.HasAnimation(clip) == true ? _player.GetAnimation(clip).Length : 1;

    private void Outside(bool buildings) => CollisionMask = Bodies.Ground | Bodies.Roads | Bodies.Props | Bodies.Interior | (buildings ? Bodies.Buildings : 0);

    // ---- what it notices ----------------------------------------------------------------------------------------------------

    /// <summary>Nothing solid between two places. <paramref name="through"/>: both in a building or at its door, where its solid
    /// outside doesn't count.</summary>
    public bool Clear(Vector3 from, Vector3 to, bool through)
    {
        using var q = PhysicsRayQueryParameters3D.Create(from, to, Bodies.Interior | Bodies.Props | (through ? 0 : Bodies.Buildings));
        return GetWorld3D().DirectSpaceState.IntersectRay(q).Count == 0;
    }

    /// <summary>Like <see cref="Clear"/>, for eyes: a wire fence or a railing doesn't hide you.</summary>
    public bool Sees(Vector3 from, Vector3 to, bool through)
    {
        uint solid = Bodies.Interior | Bodies.Props | (through ? 0 : Bodies.Buildings);
        for (int fences = 0; fences < 4; fences++)
        {
            using var q = PhysicsRayQueryParameters3D.Create(from, to, solid);
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
            if (hit.Count == 0) return true;
            var at = hit["position"].AsVector3();
            if (!_horde.SeeThrough(at)) return false;
            var on = at + (to - from).Normalized() * 0.15f;
            if ((to - on).Dot(to - from) <= 0) return true;
            from = on;
        }
        return false;
    }

    /// <summary>1: your figure sees it; 0: it doesn't, and it isn't drawn; between: it fades (<see cref="Sight"/>).</summary>
    public float Shown { get; private set; } = 1;
    public void Show(bool seen, float dt)
    {
        float to = Mathf.MoveToward(Shown, seen ? 1 : 0, dt / (seen ? 0.15f : 0.5f));
        if (to == Shown) return;
        Shown = to;
        foreach (var m in _model.FindChildren("*", "GeometryInstance3D", true, false).OfType<GeometryInstance3D>()) m.Transparency = 1 - to;
    }

    private bool _marked;
    /// <summary>Outlined, or not (<see cref="Outlines"/>).</summary>
    public void Mark(bool on) { if (_marked != on) Outlines.Mark(_model, _marked = on); }

    /// <summary>Goes to see what that was.</summary>
    public void Hear(Vector3 at)
    {
        if (Now is not (State.Wander or State.Search)) return;
        Now = State.Search; _lost = 12;
        _goal = at + new Vector3(_dice.NextSingle() - 0.5f, 0, _dice.NextSingle() - 0.5f) * 2;
    }

    private void Notice()
    {
        var you = _horde.You;
        In = _horde.Rooms.Holding(GlobalPosition, In);
        bool through = In != null || _horde.Rooms.AtADoor(GlobalPosition);
        Outside(!through);
        if (you.Down) { if (Now is State.Chase or State.Search) Now = State.Wander; return; }
        var to = you.GlobalPosition - GlobalPosition;
        float d = to.Length();
        float sight = (you.Sneaking ? Rules.SightSneaking * you.Stealth : Rules.Sight) * (you.TorchOn ? Rules.TorchShows : 1) * (Now == State.Chase ? 1.4f : 1);
        bool ahead = Now == State.Chase || d < (you.Sneaking ? 1.3f : 2.6f) || Facing.Dot((to with { Y = 0 }).Normalized()) > 0.35f;
        if (d < sight && ahead && Sees(GlobalPosition + Vector3.Up * 1.5f, you.GlobalPosition + Vector3.Up * 1.3f, through && you.Through))
        {
            if (Now != State.Chase) _horde.Noise(GlobalPosition, Rules.Alerts, this, you.GlobalPosition);       // the others look up
            Now = State.Chase; _lost = Rules.Remembers;
        }
        else if (d < _horde.Loudness) Hear(you.GlobalPosition);
        if (Now == State.Chase) _goal = _horde.Way(this, through);
    }

    // ---- every step -----------------------------------------------------------------------------------------------------------

    public override void _PhysicsProcess(double delta)
    {
        if (Now == State.Dead || _horde.Asleep) return;
        float dt = (float)delta;
        if (Now == State.Down)
        {
            if ((_down -= delta) > 0) return;
            if (!_rising) { _rising = true; _down = Length("GetUpFromBack"); Play("GetUpFromBack", 1, 0.1f); return; }
            _rising = false; Now = State.Chase; _lost = 8;
        }
        if ((_think -= delta) <= 0) { _think = 0.18; Notice(); }
        _cool -= delta;

        var you = _horde.You;
        var flat = Vector3.Zero;
        var look = Vector3.Zero;
        var to = (you.GlobalPosition - GlobalPosition) with { Y = 0 };
        bool level = MathF.Abs(you.GlobalPosition.Y - GlobalPosition.Y) < 0.9f && !you.Down, reach = level && to.Length() < ArmsLength;
        if (_reel > 0) { _reel -= delta; flat = _push; _push = _push.MoveToward(Vector3.Zero, 7 * dt); }
        else if (_strike > 0)
        {
            _strike -= delta; look = to;
            if (!_struck && _strike < _hold) { _struck = true; if (level && to.Length() < ArmsLength + 0.2f) _horde.Caught(this); }
        }
        else if (Now == State.Chase && reach && _cool <= 0 && Clear(GlobalPosition + Vector3.Up, you.GlobalPosition + Vector3.Up, In != null || you.Through))
        {
            string clip = _dice.Next(2) == 0 ? "PunchLeftHigh" : "PunchRightHigh";
            _strike = Length(clip) / 0.8; _hold = _strike * 0.5; _struck = false; _cool = _strike + 0.5 + _dice.NextDouble() * 0.5;
            Play(clip, 0.8f, 0.15f, true); _horde.Tell(this, "attack");
        }
        else
        {
            var way = (_goal - GlobalPosition) with { Y = 0 };
            float pace = Now switch { State.Chase => Pace, State.Search => Pace * 0.8f, _ => 0.55f };
            bool there = way.Length() < (Now == State.Chase ? 0.25f : 0.6f);
            _lost -= delta;
            if (Now == State.Chase)
            {
                if (_lost <= 0) { Now = State.Search; _lost = 10; }
                else if (reach) there = true;
            }
            else if (Now == State.Search && _lost <= 0) { Now = State.Wander; _rest = 3; _goal = GlobalPosition; }
            if (Now == State.Wander && (there || _lost < -14))
            {
                // a few steps, a long stand
                if ((_rest -= delta) <= 0)
                {
                    float a = _dice.NextSingle() * MathF.Tau;
                    _goal = Home + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * _dice.NextSingle() * 9;
                    _rest = 3 + _dice.NextDouble() * 9; _lost = 0;
                }
                there = true;
            }
            if (!there) { flat = way.Normalized() * pace; look = way; }
            else if (Now == State.Chase) look = to;
        }
        flat += _horde.Apart(this);
        var was = GlobalPosition;
        if (flat.LengthSquared() > 1e-4f || !_feet.Standing)
        {
            Velocity = _feet.Slide(flat, dt);
            _feet.Stand(dt);
        }
        float moved = ((GlobalPosition - was) with { Y = 0 }).Length() / dt;
        if (look.LengthSquared() > 0.001f) Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, MathF.Atan2(-look.X, -look.Z), 1 - MathF.Exp(-5 * dt)), 0);
        float jolt = GlobalPosition.Y - _lastY; _lastY = GlobalPosition.Y;
        _smooth.Position = new Vector3(0, Mathf.Clamp(MathF.Abs(jolt) < 1 ? _smooth.Position.Y - jolt : 0, -0.6f, 0.6f) * MathF.Exp(-13 * dt), 0);
        if (_strike > 0 || _reel > 0) return;
        if (moved > 0.12f) Play("ZombieWalk", Math.Clamp(moved / WalkClip, 0.5f, 2));
        else Play("IdleDrunk");
    }

    // ---- what is done to it ------------------------------------------------------------------------------------------------------

    /// <summary>Hit or shoved from <paramref name="from"/>; <paramref name="floor"/>: hard enough to fall;
    /// otherwise it reels for <paramref name="stagger"/> seconds. Returns whether that was
    /// the end of it.</summary>
    public bool Take(float damage, Vector3 from, float push, float stagger, bool floor)
    {
        if (Now == State.Dead) return false;
        var away = ((GlobalPosition - from) with { Y = 0 }).Normalized();
        Health -= damage; _strike = 0;
        bool lying = Now == State.Down && !_rising;
        if (Health <= 0)
        {
            Now = State.Dead; CollisionLayer = 0;
            _horde.Tell(this, "die"); if (!lying) _horde.Tell(this, "fall");
            if (!lying) Play(Facing.Dot(away) < 0 ? "DeathBackward" : "DeathForward", 1, 0.1f, true);
            return true;
        }
        if (damage > 0) _horde.Tell(this, "hurt");
        if (lying) { _down = Math.Max(_down, 1.2); return false; }
        if (floor || Now == State.Down)
        {
            Now = State.Down; _rising = false; _down = 2.6 + _dice.NextDouble() * 1.4;
            if (away != Vector3.Zero) Rotation = new Vector3(0, MathF.Atan2(away.X, away.Z), 0);       // facing you, falling backwards
            Play("DeathBackward", 1.2f, 0.1f, true); _horde.Tell(this, "fall");
            return false;
        }
        _push = away * push; _reel = stagger; Now = State.Chase; _lost = Rules.Remembers;
        Play("HitTorsoFront", 0.7f / stagger, 0.08f, true);
        return false;
    }

    /// <summary>The world's middle moved.</summary>
    public void Shift(Vector3 by) { Position -= by; Home -= by; _goal -= by; }

    /// <summary>Lies there and gets up.</summary>
    public void GetUp() { Now = State.Down; _rising = false; _down = 0.6; Play("DeathBackward", 8, 0, true); }

    /// <summary>For the self-test: stands here, looking that way.</summary>
    public void Face(Vector3 way) { Rotation = new Vector3(0, MathF.Atan2(-way.X, -way.Z), 0); _goal = Home = GlobalPosition; _rest = 60; }
}
