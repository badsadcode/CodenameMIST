using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Core;
using BalticDrive.Items;
using BalticDrive.Map;
using BalticDrive.Trees;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// The first test: one small figure, one dark neighbourhood, one torch. Starts in a courtyard near Czerniakowska in Mokotów.
/// Options after "--": --at=lat,lon (anywhere in the map), --map=folder, --shots=folder (takes pictures, times itself, quits),
/// --kerbs (kerbs and walls), --fences=folder (goes over real fences), --atlas=folder (the map and a jump across Poland),
/// --rooms=folder (into the nearest block of flats, up its stairs, and out again),
/// --lines=folder (the same places with each kind of outline, and what each costs),
/// --bright (with any of these: light and close, to see how things stand),
/// --search=folder (rummages with the real keys and mouse, and counts what is found where),
/// --needs=folder (hunger, thirst, eating, and the end),
/// --water=folder (taps, boiling, a riverbank, a well),
/// --infected=folder (what they notice, how they follow, fighting; with --crowd: what a crowd costs),
/// --sounds=folder (every made sound as a file, and what is heard where; tests are silent),
/// --plots=folder (does the ground come up through a floor or before a door; --before: as it was),
/// --rules=folder (the settings file),
/// --wounds=folder (wounds, bandages, infection, getting up again),
/// --state=folder (breath, sleep, load, fear, cold and wet),
/// --skills=folder (learning, books),
/// --people=folder (jobs, traits, names),
/// --lake=folder (water by dusk and torch, and what it costs; --still: without waves),
/// --roads=folder (how roads join, at a dozen real places),
/// --old (with any of these: without Roadworks' roads),
/// --pieces=folder (does the furniture fit, how fast it draws, and a picture of each kind; --boxes: without our models),
/// --open=folder --kinds=church,shop (real buildings of those kinds).
/// </summary>
public partial class Main : Node
{
    private readonly Dictionary<string, string> _args = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--"))
        .Select(a => a[2..].Split('=', 2)).ToDictionary(a => a[0], a => a.Length > 1 ? a[1] : "");
    private Look _look = null!;
    private Eye _eye = null!;
    private Figure? _you;
    private Night _night = null!;
    private LookMenu _menu = null!;
    private Label _wait = null!, _where = null!;
    private MapWorld _world = null!;
    private TerrainStreamer _terrain = null!;
    private MapContentStreamer _content = null!;
    private TreeField _trees = null!;
    private GrassField _grass = null!;
    private PolandMap _map = null!;
    private Rooms _rooms = null!;
    private Stash _stash = null!;
    private string _tests = "user://";
    private string _news = "";       // what there is to say about the rules
    private PackScreen _pack = null!;
    private Label _prompt = null!;
    private Signs _signs = null!;
    private TheOnesBefore _bodies = null!;
    private Job? _using;       // what your hands are busy with
    private Waters _waters = null!;
    private Horde _horde = null!;
    private Outlines _outlines = null!;
    private Sight _sight = null!;
    private Openings _openings = null!;
    private Sounds _sounds = null!;
    private SkillsScreen _skills = null!;
    private PersonScreen _person = null!;
    private (double X, double Z) _start;
    private (int, int) _trimmedAt;
    private double _whereIn, _waited, _patience = 10;      // how long to wait for trees where there may be none
    private bool _scripted;
    private bool _streets;             // Roadworks' roads are there, or there are none round here
    private double _streetsIn;
    private double _tellAt = 20;       // when to say in the log what loading waits for
    private Vector3 _march, _aim = Vector3.Forward;       // the self-test's hands

    private bool Settled => _streets && _terrain.Settled && _terrain.PendingCollision == 0 && _content.Pending == 0 && _content.Cells > 0 && _trees.Missing == 0 && _grass.Pending == 0 && (_trees.Instances3D > 0 || _waited > _patience);

    public override void _Ready()
    {
        Log.Sink = (level, line) => { if (level == Log.Level.Error) GD.PushError(line); else GD.Print(line); };
        _scripted = new[] { "shots", "kerbs", "fences", "atlas", "rooms", "open", "lines", "pieces", "search", "needs", "water", "infected", "outline", "sight", "opens", "sounds", "plots", "rules", "wounds", "state", "skills", "people", "lake", "roads" }.Any(_args.ContainsKey);
        _look = _scripted ? new Look { Keep = false, Darkness = _args.ContainsKey("bright") ? 0.05f : 0.8f, Zoom = _args.ContainsKey("bright") ? 11 : 18 } : Look.Load();
        if (_args.ContainsKey("old")) _look.Roads = 1;
        NewRoads.On = _look.Roads == 0;
        foreach (var (k, v) in _args) BalticDrive.Main.Args[k] = v;
        // a test keeps its own files, apart from the player's and from other tests running beside it
        // its window never takes the keyboard: somebody may be typing elsewhere, and their keys would end up in the test
        if (_scripted) TestWindow.PutAway();
        if (_scripted) { _tests = $"user://test_{OS.GetProcessId()}_"; WorldClock.FilePath = _tests + "clock.json"; }
        // tests run by the normal rules, whatever the player has changed
        if (_scripted) Rules.Normal(); else _news = Rules.Open(ProjectSettings.GlobalizePath("user://sandbox.json")) ?? "";
        _feels = !_scripted || _args.ContainsKey("needs") || _args.ContainsKey("state") || _args.ContainsKey("skills") || _args.ContainsKey("duels");
        _stash = new Stash(_tests + "stash.json");
        Furniture.Off = _args.ContainsKey("boxes");
        _eye = new Eye(_look);
        AddChild(_eye);
        Words();

        string dir = _args.GetValueOrDefault("map", Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "../../BalticDrive/map")));
        string? name = new[] { "poland", "mazowsze" }.FirstOrDefault(n => File.Exists(MapData.IndexPath(dir, n)));
        if (name == null) { _wait.Text = $"No map found in {dir}"; SetProcess(false); return; }
        BadBuildingAdapter.Enabled = true;
        _world = new MapWorld(new MapData(dir, name));
        double lat = 52.20917, lon = 21.06282;
        if (_args.TryGetValue("at", out var at))
        {
            var p = at.Split(',');
            lat = double.Parse(p[0], CultureInfo.InvariantCulture); lon = double.Parse(p[1], CultureInfo.InvariantCulture);
        }
        var asked = BalticDrive.Core.Projection.ToWorld(lat, lon);
        var (x, z) = Open(asked.X, asked.Z);
        WorldOrigin.Reset(x, z);
        _start = (x, z);

        _terrain = new TerrainStreamer { Name = "Terrain", Levels = 4 };
        _content = new MapContentStreamer { Name = "Content", Radius = 220, CollisionRadius = 160, FarOn = false };
        _trees = new TreeField { NearRange = 135, DetailRange = 165, ImpostorRange = 205 };
        _grass = new GrassField();
        // its patches switch off 84 m from the camera, and ours stands 110 m back; the shader already thins them out round the player
        _grass.ChildEnteredTree += n => Callable.From(() =>
        {
            if (!IsInstanceValid(n)) return;
            foreach (var g in n.FindChildren("*", "GeometryInstance3D", true, false).Append(n).OfType<GeometryInstance3D>()) g.VisibilityRangeEnd = 0;
        }).CallDeferred();
        _rooms = new Rooms();
        _you = new Figure();
        _rooms.World = _world;
        _bodies = new TheOnesBefore(_stash, _rooms);
        _waters = new Waters(_stash, _rooms, _world);
        // tests of other things are left in peace; the pictures and timings have them about, but come to no harm
        _horde = new Horde(_you, _rooms, _stash, _world) { Empty = _scripted && !_args.ContainsKey("shots"), Harmless = _args.ContainsKey("shots") };
        _horde.Hit += Caught;
        _bodies.Horde = _horde;
        _night = new Night();
        _outlines = new Outlines(_you, _horde, _rooms, _night, _eye);
        _openings = new Openings(_you, _rooms, _eye, _world);
        // tests of other things need to see everything
        _sight = new Sight(_you, _horde, _rooms, _night, _eye, _tests + "seen.bin") { Off = _scripted && !_args.ContainsKey("sight") && !_args.ContainsKey("opens") && !_args.ContainsKey("shots") };
        _sounds = new Sounds(_you, _horde, _rooms, _night, _eye, _world, _look, () => _stash.You) { Mute = _scripted };
        _eye.World.AudioListenerEnable3D = true;
        foreach (var n in new Node[] { _sounds, _terrain, _content, _trees, _grass, _rooms, _bodies, _night, _you, _horde }) _eye.World.AddChild(n);
        _terrain.Configure(_world); _content.Configure(_world); _trees.Configure(_world); _grass.Configure(_world);
        _you.Position = WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.1, z);
        _you.LookAtPoint = _you.Position + Vector3.Forward * 5;
        WorldOrigin.Shifted += OnShift;
        _map = new PolandMap(dir, name, () => { var (hx, _, hz) = WorldOrigin.ToWorld(_you.GlobalPosition); return (hx, hz, _you.Facing); }, Travel);
        _signs = new Signs(() => _stash.You);
        _words.AddChild(_signs);
        _map.Crosses = () => _stash.Gone.Select(g => (g.X, g.Z, g.Cause, !_stash.Empty(_bodies.SpotOf(g)), g.Walks, g.Name));
        _words.AddChild(_map);
        _pack = new PackScreen(_stash, Reachable, Use);
        _words.AddChild(_pack);
        _skills = new SkillsScreen(() => _stash.You);
        _words.AddChild(_skills);
        _words.MoveChild(_map, -1);
        _person = new PersonScreen(Begin, _scripted ? 11 : null);
        _words.AddChild(_person);
        if (_stash.You.Who is { } who) { var look = Person.Look(who.Seed); _you.Wear(look); _sounds.Be(look.Body == "woman"); }
        if (_args.TryGetValue("shots", out var folder)) _ = Shots(folder);
        else if (_args.TryGetValue("fences", out folder)) _ = Fences(folder);
        else if (_args.TryGetValue("atlas", out folder)) _ = MapTest(folder);
        else if (_args.TryGetValue("rooms", out folder)) _ = RoomsTest(folder);
        else if (_args.TryGetValue("open", out folder)) _ = OpenTest(folder);
        else if (_args.TryGetValue("lines", out folder)) _ = LinesTest(folder);
        else if (_args.TryGetValue("search", out folder)) _ = SearchTest(folder);
        else if (_args.TryGetValue("needs", out folder)) _ = NeedsTest(folder);
        else if (_args.TryGetValue("water", out folder)) _ = WaterTest(folder);
        else if (_args.TryGetValue("infected", out folder)) _ = InfectedTest(folder);
        else if (_args.TryGetValue("outline", out folder)) _ = OutlineTest(folder);
        else if (_args.TryGetValue("sight", out folder)) _ = SightTest(folder);
        else if (_args.TryGetValue("opens", out folder)) _ = OpeningsTest(folder);
        else if (_args.TryGetValue("sounds", out folder)) _ = SoundsTest(folder);
        else if (_args.TryGetValue("plots", out folder)) _ = PlotsTest(folder);
        else if (_args.TryGetValue("rules", out folder)) _ = RulesTest(folder);
        else if (_args.TryGetValue("wounds", out folder)) _ = WoundsTest(folder);
        else if (_args.TryGetValue("state", out folder)) _ = StateTest(folder);
        else if (_args.TryGetValue("skills", out folder)) _ = SkillsTest(folder);
        else if (_args.TryGetValue("people", out folder)) _ = PeopleTest(folder);
        else if (_args.TryGetValue("lake", out folder)) _ = LakeTest(folder);
        else if (_args.TryGetValue("roads", out folder)) _ = RoadsTest(folder);
        else if (_args.TryGetValue("pieces", out folder)) _ = PiecesTest(folder);
        else if (_scripted) _ = Kerbs();
    }

    /// <summary>Roadworks' roads: made before anything stands on them, and well before you walk to where they begin.</summary>
    private void Streets(double x, double z, double delta)
    {
        if (NewRoads.On != (_look.Roads == 0)) { NewRoads.On = _look.Roads == 0; Travel(x, z); }
        if (!_streets)
        {
            if (!NewRoads.Prepare(_world, x, z, 400, true)) { _waited = 0; return; }
            _streets = true;
            _you!.Position = WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.1, z);      // a pavement may have come under your feet
        }
        else if ((_streetsIn -= delta) < 0) { _streetsIn = 0.25; NewRoads.Prepare(_world, x, z, 640, false); }
    }

    /// <summary>Straight to another place in Poland (T on the map).</summary>
    private void Travel(double x, double z)
    {
        (x, z) = Open(x, z);
        WorldOrigin.Reset(x, z);
        StopUsing(); _asleep = false; _signs.Asleep = null;
        _you!.Frozen = true; _you.Velocity = Vector3.Zero;
        _you.Position = WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.1, z);
        _you.LookAtPoint = _you.Position + _you.Facing * 5;
        _terrain.Configure(_world); _content.Configure(_world); _trees.Configure(_world); _grass.Configure(_world);
        _night.Jump(); _eye.Jump(); _rooms.Jump(); _horde.Jump(); _openings.Jump(); _sounds.Jump();
        _streets = false; _waited = 0; _patience = 1.5; _whereIn = 0; _tellAt = 20;
        _wait.Text = "Getting there..."; _wait.Visible = true;
    }

    public override void _ExitTree()
    {
        if (_scripted || _tests != "user://") foreach (string f in new[] { "stash.json", "clock.json", "seen.bin" }) File.Delete(ProjectSettings.GlobalizePath(_tests + f));
        else { _stash.Save(); _sight?.Save(true); }
        Leave();
    }

    private void Leave() => WorldOrigin.Shifted -= OnShift;

    private void OnShift(double dx, double dz)
    {
        var by = new Vector3((float)dx, 0, (float)dz);
        _you!.Position -= by; _you.LookAtPoint -= by; _eye.Shift(by); _night.Shift(by); _horde.Shift(by); _sounds.Shift(by);
    }

    /// <summary>The nearest dry spot to the place asked for that isn't inside a building.</summary>
    private (double X, double Z) Open(double x, double z)
    {
        for (double r = 0; r < 200; r += 2)
            for (int i = 0; i < 12; i++)
            {
                double px = x + Math.Cos(i * Math.Tau / 12) * r, pz = z + Math.Sin(i * Math.Tau / 12) * r;
                if (!_world.InBuilding(px, pz, 2.5f) && float.IsNaN(_world.Water(px, pz))) return (px, pz);
            }
        return (x, z);
    }

    /// <summary>What can be searched from here: whoever lies at your feet, then the furniture.</summary>
    private List<Spot> Reachable() => _you!.Frozen ? new() : [.. _bodies.WithinReach(_you.GlobalPosition), .. _rooms.WithinReach(_you.GlobalPosition, _you.Facing)];

    /// <summary>The rules are not what they were.</summary>
    private void Changed() { _stash.Refit(); _horde.Recount(); }

    /// <summary>Has sandbox.json been saved? Then the new rules hold from now.</summary>
    private void Ruled(double delta)
    {
        string? news = Rules.Watch(delta);
        if (news != null) { _news = news; Changed(); }
        if (news != null || _news != "" && !_scripted) Tell(_news);
        if (!_scripted) _news = "";
    }

    // ---- eating, and the end --------------------------------------------------------------------------------------------

    private void Tell(string what) { if (_pack.Visible) _pack.Say(what); else _signs.Say(what); }

    /// <summary>Something that takes a moment. Only at its end does anything change; <see cref="Still"/> says if it can go on.</summary>
    private sealed record Job(string What, string Clip, double Whole, Func<bool> Still, Func<string?> Done) { public double Left = Whole, Again = double.MaxValue; }

    private void Start(string what, string clip, double atLeast, Func<bool> still, Func<string?> done, double quicker = 1)
    {
        if (_you!.Down || _you.Climbing) return;
        if (_using != null || _swing != null) { Tell("One thing at a time."); return; }
        float length = _you.WithHands(clip, 3);
        _using = new Job(what, clip, Math.Max(length, atLeast) / (Rules.Hands * _stash.You.Deft * quicker), still, done) { Again = length };
        _you.Busy = true;
    }

    /// <summary>Eats, drinks or uses a thing; at the end of it the thing is gone.</summary>
    private void Use(Inventory from, ItemStack what) => Use(from, what, null);
    private void Use(Inventory from, ItemStack what, Wound? on)
    {
        if (ItemDb.Get(what.Id) is not { } d || Body.Verb(d) is not { } verb) return;
        if (_using == null && _stash.You.Refuse(d, on) is { } no) { Tell(no); return; }
        if (verb == "read")
        {
            Start(what.Id, "Read", Math.Max(0.1, Rules.ReadingSeconds / _stash.You.Mod.Reads), () => _pack.Reaches(from) && (_you!.Moved with { Y = 0 }).Length() < 0.4f, () =>
            {
                _stash.You.Can.Read.Add(what.Id); _stash.Save();
                return $"You've read it. You'll learn {Skills.Name(Skills.Books[what.Id].Of).ToLowerInvariant()} quicker now.";
            });
            return;
        }
        Start(what.Id, verb switch { "eat" => "Eat", "drink" => "Drink", _ => d.Id == "painkillers" ? "Drink" : (on ?? _stash.You.Needs(d.Id))?.At is Part.LeftLeg or Part.RightLeg ? "BandageLeg" : "BandageArm" },
            verb == "use" && d.Id != "painkillers" ? 4 : 0, () => _pack.Reaches(from), () => _stash.Use(from, what, on), verb == "use" ? _stash.You.Can.Aid : 1);
    }

    /// <summary>What your hands are doing, as the name of its sound.</summary>
    private string? HandsSound() => _using is not { } u ? null : u.Clip switch
    {
        "Eat" => u.What is "crackers" or "wafer" or "rusks" or "kabanos" or "kabanos_rusks" or "kielbasa" or "onion" or "potatoes" or "cabbage" or "dried_mushrooms" or "prunes" or "placki" ? "eat_dry" : "eat_tin",
        "Drink" => "drink", "FillBottle" => _waters.Now?.Tap != null ? "tap" : "fill_river", "StirPot" => "boil", "Read" => "page",
        _ => u.Clip.StartsWith("Bandage") ? "bandage" : null,
    };

    private void StopUsing()
    {
        if (_using == null) return;
        _using = null; _you!.Busy = _swing != null; _you.HandsDown();
    }

    private void Needs(double delta)
    {
        var b = _stash.You;
        b.Can.Learns = _feels;
        _you!.Fast = b.Can.Legs; _you.Stealth = b.Can.Stealth; _you.Noise = b.Mod.Noise;
        while (b.Can.Rose.TryDequeue(out var up))
        {
            Tell($"{Skills.Name(up.Of)} {up.Level}: {b.Can.Does(up.Of)}.");
            if (up.Of == Skill.Strength) _stash.Refit();
        }
        if (_feels && !Night(delta))
        {
            float speed = _you!.Down ? 0 : (_you.Moved with { Y = 0 }).Length();
            b.Tick((float)delta, Body.Effort(speed));
            b.Feel((float)delta, Surroundings(speed, delta));
        }
        _you!.Strength = b.Strength * _horde.Drag; _you.CanSprint = b.CanSprint; _you.CanJog = b.CanJog;
        if (_using is { } u)
        {
            if (_you.Climbing || !u.Still()) { StopUsing(); Tell("You stop."); }
            else if ((u.Left -= delta) > 0) { if (u.Left > 1 && (u.Again -= delta) <= 0) u.Again = _you.WithHands(u.Clip, 3); }
            else { StopUsing(); if (u.Done() is { } said) Tell(said); }
        }
        _signs.Doing = _using is { } n ? (n.What, (float)(1 - n.Left / n.Whole), _eye.OnScreen(_you.Seen + Vector3.Up * 2.1f)) : null;
        if (b.Dead && !_you.Down)
        {
            StopUsing(); _swing = null; _you.Busy = false; _pack.Hide(); if (_map.Visible) _map.Toggle();
            _you.Fall(); _sounds.Fell();
            var (x, y, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
            string where = _world.WhereAmI(x, z);
            _signs.Over = where == "" ? "Somewhere in Poland" : char.ToUpperInvariant(where[0]) + where[1..];
            _stash.Died(x, y, z, _you.Rotation.Y, _rooms.Here?.Id ?? "", _rooms.Here != null ? _rooms.Storey : 0);
        }
    }

    /// <summary>Tests of other things don't get hungry, tired or afraid.</summary>
    private bool _feels;
    private double _lookAbout;
    private bool _inWater, _unaware;
    private ShaderMaterial? _waterLook;
    private double _waterSought;
    private bool _waterNear;
    private float _threat;

    /// <summary>What's round you, for how you feel: the slower questions a few times a second.</summary>
    private Around Surroundings(float speed, double delta)
    {
        if ((_lookAbout -= delta) <= 0)
        {
            _lookAbout = 0.25;
            _threat = _horde.Threat(); _unaware = _horde.Unaware(15);
            var (x, y, z) = WorldOrigin.ToWorld(_you!.GlobalPosition);
            _inWater = _rooms.Here == null && _world.Water(x, z) > y + 0.25;       // (not a number on dry land: never more)
        }
        return new Around(speed, _you!.Climbing, _rooms.Here != null, _inWater, _stash.Pack.Weight, _threat, _you.Sneaking, _unaware);
    }

    /// <summary>The waves (Baltic Drive's, computed on the graphics card), only while there's water near enough to be seen.</summary>
    private void Waves(double x, double z, double delta)
    {
        if (_args.ContainsKey("still")) return;
        if ((_waterSought -= delta) <= 0)
        {
            _waterSought = 1; _waterNear = false;
            for (int i = 0; i < 49 && !_waterNear; i++) _waterNear = !float.IsNaN(_world.Water(x + (i % 7 - 3) * 18, z + (i / 7 - 3) * 18));
        }
        if (!_waterNear) return;
        _waterLook ??= ResourceLoader.Load<ShaderMaterial>("res://Shaders/water.tres");
        _waterLook.SetShaderParameter("sun_up", 0f);
        _waterLook.SetShaderParameter("night_sky", _look.Mood.Ambient.SrgbToLinear() * (0.05f + 0.35f * (1 - _look.Darkness)));
        _world.Waters?.Update(_waterLook, delta, new Vector2(0.86f, 0.51f), Wind);
    }
    /// <summary>The wind on the water (m/s), until there is weather.</summary>
    private const float Wind = 4.5f;

    /// <summary>G: fills, drinks or boils, whichever the place and the backpack call for.</summary>
    private void Water()
    {
        if (_waters.Now is not { } w || _pack.Visible && _using == null && w.Does == Waters.What.Nothing) return;
        if (w.Does == Waters.What.Nothing) { if (w.Why != "") Tell(w.Why); return; }
        bool Same() => _waters.Now is { } n && n.Place == w.Place;
        if (w.Does == Waters.What.Boil) Start("boil", "StirPot", Rules.BoilSeconds, Same, _stash.Boil);
        else if (w.Does == Waters.What.Fill) Start("fill", "FillBottle", 0, Same, () => _stash.Fill(w.Tap, w.Clean));
        else Start("drink", "Drink", 0, Same, () => _stash.Drink(w.Tap, w.Clean));
    }

    /// <summary>A life that hasn't begun: ask who it is. Saves from before there were people go on as they were.
    /// (Not _scripted: some tests switch that off halfway, to use the real keys.)</summary>
    private bool Asks() => Rules.Choose.On && (_tests == "user://" || _args.ContainsKey("people")) && _stash.You is { Who: null, Lived: < 1 };

    private void Begin(Person who)
    {
        _stash.Begin(who);
        var look = Person.Look(who.Seed); _you!.Wear(look); _sounds.Be(look.Body == "woman");
        Tell($"You are {who.FullName}.");
    }

    private void SomebodyElse()
    {
        _stash.SomebodyElse(); _sight.Forget();
        _signs.Over = null;
        _you!.Rise();
        Travel(_start.X, _start.Z);
        _wait.Text = "Somebody else...";
    }

    /// <summary>Over the piece of furniture R would search.</summary>
    private void Prompt()
    {
        var at = _pack.Visible || _map.Visible || _you!.Frozen || _you.Down || _you.Climbing || _using != null ? null : Reachable().FirstOrDefault();
        var water = _pack.Visible || _map.Visible || _you!.Frozen || _you.Down || _you.Climbing || _using != null ? null : _waters.Now;
        var bed = _pack.Visible || _map.Visible || _you!.Climbing || _using != null || _asleep ? null : Bed();
        if (_asleep) { at = null; water = null; }
        _prompt.Visible = at != null || water != null || bed != null;
        if (!_prompt.Visible) return;
        string state = "";
        if (at != null) state = !_stash.Searched(at) ? "" : at.Furniture == "gone" && !_stash.Empty(at) ? "" : _stash.Empty(at) ? "  (empty)" : "  (searched)";
        _prompt.Text = string.Join("\n", new[] { at != null ? $"R  search {at.Called}{state}" : null, water?.Says, bed is { } b ? $"Z  sleep {b.Name}" : null }.Where(l => l != null));
        _prompt.Modulate = new Color(1, 1, 1, state == "" || bed != null || water is { Does: not Waters.What.Nothing } ? 1 : 0.6f);
        _prompt.ResetSize();
        _prompt.Position = _eye.OnScreen((at?.At ?? water?.At ?? bed!.Value.At) + Vector3.Up * 0.5f) * _words.Size - new Vector2(_prompt.Size.X / 2, _prompt.Size.Y);
    }

    private string Indoors() => _rooms.Here == null ? "" : $" · {(_rooms.Storey == 0 ? "ground floor" : $"floor {_rooms.Storey}")}{(_rooms.Room is { } r ? ", " + r.Kind.Replace('_', ' ') : "")}";

    private Control _words = null!;

    private void Words()
    {
        var layer = new CanvasLayer { Layer = 1 };
        AddChild(layer);
        var all = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        all.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(all);
        _words = all;
        Label Text(string t, Control.LayoutPreset at, Control.GrowDirection across, Control.GrowDirection down, int size, float bright)
        {
            var l = new Label { Text = t, GrowHorizontal = across, GrowVertical = down };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", new Color(0.85f, 0.92f, 0.82f, bright));
            l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, bright)); l.AddThemeConstantOverride("outline_size", 4);
            all.AddChild(l);
            l.SetAnchorsAndOffsetsPreset(at, Control.LayoutPresetMode.Minsize, 14);
            return l;
        }
        // (a line up: the keys need the whole width below)
        Text("Map data © OpenStreetMap contributors\n ", Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin, 13, 0.6f);
        _where = Text("", Control.LayoutPreset.BottomLeft, Control.GrowDirection.End, Control.GrowDirection.Begin, 16, 0.8f);
        _wait = Text("Finding your street...", Control.LayoutPreset.Center, Control.GrowDirection.Both, Control.GrowDirection.Both, 30, 1);
        _prompt = Text("", Control.LayoutPreset.TopLeft, Control.GrowDirection.End, Control.GrowDirection.End, 17, 1);
        _prompt.Visible = false;
        _menu = new LookMenu(_look);
        all.AddChild(_menu);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_you == null) return;
        if (e is InputEventMouseButton { Pressed: true } b)
        {
            if (b.ButtonIndex == MouseButton.Left) { if (_asleep) WakeUp("You get up."); else Strike(); }
            if (b.ButtonIndex == MouseButton.WheelUp) _look.Zoom = Math.Max(14, _look.Zoom - 2);
            if (b.ButtonIndex == MouseButton.WheelDown) _look.Zoom = Math.Min(46, _look.Zoom + 2);
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (_person.Visible && k.PhysicalKeycode is not (Key.Escape or Key.Tab or Key.F11)) { if (k.PhysicalKeycode is Key.Enter or Key.KpEnter) _person.Begin(); return; }
        if (_asleep && k.PhysicalKeycode != Key.F11) { WakeUp("You get up."); return; }
        if (_you.Down && k.PhysicalKeycode is not (Key.Escape or Key.Tab or Key.F11))
        {
            if (k.PhysicalKeycode is Key.Enter or Key.KpEnter) SomebodyElse();
            return;
        }
        switch (k.PhysicalKeycode)
        {
            case Key.M: _pack.Hide(); _map.Toggle(); _sounds.Click(); break;
            case Key.I or Key.H: _pack.Show(null); _sounds.Rustle(); break;
            case Key.G: Water(); break;
            case Key.Z: LieDown(); break;
            case Key.K: _pack.Hide(); _skills.Visible = true; _sounds.Click(); break;
            case Key.R:
                var spot = Reachable().FirstOrDefault();
                if (spot != null && !_stash.Searched(spot)) _sounds.Search(spot.Furniture == "gone"); else _sounds.Rustle();
                _pack.Show(spot); break;
            case Key.Space when _horde.InFront(Hands.Reach).Count > 0: Strike(shove: true); break;
            case Key.Space: _you.TryClimb(_you.Go.LengthSquared() > 0.1f ? _you.Go : _you.Facing); break;
            case Key.Tab: _menu.Toggle(); break;
            case Key.F: _you.TorchOn = !_you.TorchOn; _sounds.Torch(); break;
            case Key.C: _you.Sneaking = !_you.Sneaking; break;
            case Key.Q: if (!_eye.Free) _eye.Turn(1, 0); break;
            case Key.E: if (!_eye.Free) _eye.Turn(-1, 0); break;
            case Key.Key1 or Key.Key2 or Key.Key3 or Key.Key4: _look.Air = (int)(k.PhysicalKeycode - Key.Key1); _look.Save(); break;
            case Key.F11: GetWindow().Mode = GetWindow().Mode == Window.ModeEnum.Fullscreen ? Window.ModeEnum.Windowed : Window.ModeEnum.Fullscreen; break;
            case Key.Escape: if (_menu.Visible) _menu.Toggle(); else { _look.Save(); GetTree().Quit(); } break;
        }
    }

    public override void _Process(double delta)
    {
        if (_you == null) return;
        float dt = (float)Math.Min(delta, 0.1);
        _waited += delta;
        var lean = Vector3.Zero;
        if (_scripted) { _you.Go = _march; _you.Aiming = _march == Vector3.Zero; _you.LookAtPoint = _you.GlobalPosition + _aim * 10; }
        else
        {
            bool reading = _map.Visible;       // the hands are on the map
            float Held(Key k) => !reading && Input.IsPhysicalKeyPressed(k) ? 1 : 0;
            if (_eye.Free) _eye.Turn(Held(Key.Q) - (_pack.WantsE ? 0 : Held(Key.E)), dt);
            _you.Go = _eye.Right * (Held(Key.D) - Held(Key.A)) + _eye.Ahead * (Held(Key.W) - Held(Key.S));
            if (_asleep) _you.Go = Vector3.Zero;
            _you.Jogging = Held(Key.Shift) > 0; _you.Sprinting = Held(Key.Alt) > 0;
            _you.Aiming = !reading && !_pack.Visible && Input.IsMouseButtonPressed(MouseButton.Right) || Held(Key.Ctrl) > 0 || _swing != null;
            var spot = GetViewport().GetMousePosition() / GetViewport().GetVisibleRect().Size;
            _you.LookAtPoint = _eye.Under(spot, _you.GlobalPosition.Y + 1);
            if (_you.Aiming && _swing == null)
            {
                var off = (spot - Vector2.One * 0.5f).Clamp(-Vector2.One * 0.5f, Vector2.One * 0.5f) * 2;
                lean = (_eye.Right * off.X - _eye.Ahead * off.Y) * _look.Zoom * 0.22f;
            }
        }

        var (x, y, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
        WorldOrigin.Follow(x, z);
        var square = ((int)Math.Floor(x / MapTile.Size), (int)Math.Floor(z / MapTile.Size));
        if (square != _trimmedAt) { _trimmedAt = square; _world.Trim(x, z, 3); }      // forget the map far behind
        Streets(x, z, delta);
        if (_streets) { _terrain.Update(x, z); _content.Update(x, z); _trees.Update(x, z, _you.GlobalPosition); _grass.Update(x, z, 1f); }
        if (_you.Frozen && !_person.Visible && !Settled && _waited > _tellAt)
        {
            _tellAt += 10;
            Log.Warn("Main", $"still loading after {_waited:0} s: terrain {_terrain.Settled} (collision {_terrain.PendingCollision}), cells {_content.Cells} (pending {_content.Pending}), trees {_trees.Instances3D} (missing {_trees.Missing}), grass pending {_grass.Pending}");
        }
        if (_you.Frozen && Settled && !_person.Visible)
        {
            _wait.Visible = false;
            if (Asks()) _person.Ask(); else _you.Frozen = false;
        }
        if (!_you.Frozen && y < _world.Height(x, z) - 4)      // fell through a hole in the ground
        {
            _you.Position = WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.5, z); _you.Velocity = Vector3.Zero;
        }
        _openings.Update(delta, _look.Houses == 0);
        if (!_you.Frozen) _rooms.Update(_you, _look, _eye, dt);
        Waves(x, z, delta);
        _bodies.Update(x, z, _you.Down);
        if (!_you.Frozen) { Ruled(delta); _waters.Look(_you, delta); _stash.Tick(delta); Fight(delta); Needs(delta); }
        _sight.Update(delta);
        _horde.Update(delta);
        _outlines.Update(delta, _asleep);
        _sounds.Hands(HandsSound());
        _sounds.Update(delta);
        Prompt();
        _you.Light(_look);
        _night.Update(_look, _world, _content, _you, _eye, dt);
        _eye.Follow(_you.Seen, lean, _you.Torch.GlobalPosition, _you.Facing, _you.TorchOn, _night.Glows(), _night.Mist, dt);
        if ((_whereIn -= delta) < 0)
        {
            _whereIn = 1;
            _where.Text = $"{_world.WhereAmI(x, z)}{Indoors()}\nWASD walk   Shift jog   Alt sprint   C sneak   Space climb   Right mouse aim   Left mouse hit   Q E turn   Wheel distance   F torch   R search   I backpack   K skills   M map   1-4 the air   Tab look menu";
        }
    }

    // ---- the self-test -----------------------------------------------------------------------------------------------

    private async Task Shots(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
            async Task Save(string name)
            {
                await Frames(3);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            }
            ulong t0 = Time.GetTicksMsec();
            while (_you!.Frozen && Time.GetTicksMsec() - t0 < 180000) await Frames(1);
            GD.Print($"[Test] ready: {!_you.Frozen} after {(Time.GetTicksMsec() - t0) / 1000.0:F1} s; terrain missing {_terrain.Missing}, cells {_content.Cells}, trees {_trees.Instances3D}");
            _aim = new Vector3(0.6f, 0, -0.8f);
            await Seconds(1.5); await Save("01_green");
            for (int i = 1; i < Mood.All.Length; i++) { _look.Air = i; await Frames(5); await Save($"0{i + 1}_{Mood.All[i].Name.ToLowerInvariant()}"); }
            _look.Air = 0;
            _eye.Turn(1, 0); await Seconds(1.5); GD.Print($"[Test] settled on a quarter turn: {_eye.Turned}"); await Save("05_turned");
            _look.Darkness = 0.15f; _you.TorchOn = false; await Frames(5); await Save("06_dusk");
            _look.Darkness = 0.8f; _you.TorchOn = true; _look.Zoom = 14; await Seconds(1); await Save("07_close");
            _look.Style = 1; await Seconds(1); await Save("07b_close_high");
            _look.Zoom = 44; await Seconds(1); await Save("08_far_high"); _look.Style = 0; await Seconds(0.5); await Save("08_far");
            _look.Mist = 2; _look.Zoom = 18; await Seconds(1.6); await Save("08b_mist"); _look.Mist = 0; _menu.Toggle(); await Seconds(0.8); await Save("09_menu"); _menu.Toggle();
            var times = new List<double>();
            double gone = 0;
            _you.Sprinting = true;
            foreach (var way in new[] { Vector3.Right, Vector3.Back, Vector3.Left, Vector3.Forward })
            {
                _march = _aim = way;
                var from = WorldOrigin.ToWorld(_you.GlobalPosition);
                ulong a = Time.GetTicksUsec(), end = a + 5_000_000;
                while (a < end) { await Frames(1); ulong b = Time.GetTicksUsec(); times.Add((b - a) / 1000.0); a = b; }
                var to = WorldOrigin.ToWorld(_you.GlobalPosition);
                gone += Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Z - from.Z, 2));
                if (way == Vector3.Right) await Save("10_running");
            }
            _look.Style = 1; await Seconds(0.5); _march = _aim = Vector3.Right;
            var high = new List<double>();
            for (ulong a = Time.GetTicksUsec(), end = a + 4_000_000; a < end;) { await Frames(1); ulong b = Time.GetTicksUsec(); high.Add((b - a) / 1000.0); a = b; }
            high.Sort();
            GD.Print($"[Test] high fidelity: {high.Count / 4.0:F0} fps average, worst 1% {high[high.Count * 99 / 100]:F1} ms");
            await Save("10b_high"); _look.Style = 0;
            _march = Vector3.Zero;
            times.Sort();
            var (x, y, z) = WorldOrigin.ToWorld(_you.GlobalPosition);
            GD.Print($"[Test] ran 20 s, {gone:F0} m: {times.Count / 20.0:F0} fps average, median {times[times.Count / 2]:F1} ms, worst 1% {times[times.Count * 99 / 100]:F1} ms, longest {times[^1]:F1} ms; lamps lit {_night.LampsLit} of {_night.LampsWorking} working nearby, above ground by {y - _world.Height(x, z):F2} m");
            await Seconds(1); await Save("11_after");

            // the real keys and the real mouse maths
            _you.Sprinting = false; _scripted = false;
            void Press(Key k, bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = down });
            async Task Tap(Key k) { Press(k, true); await Frames(3); Press(k, false); await Frames(3); }
            var walked = new List<string>();
            foreach (var (key, way) in new[] { (Key.W, _eye.Ahead), (Key.S, -_eye.Ahead), (Key.A, -_eye.Right), (Key.D, _eye.Right) })
            {
                var was = _you.GlobalPosition;
                Press(key, true); await Seconds(0.7); Press(key, false); await Seconds(0.3);
                walked.Add($"{key} {(_you.GlobalPosition - was).Dot(way):F1} m, looking that way {_you.Facing.Dot(way) > 0.95f}");
            }
            foreach (var key in new[] { Key.None, Key.Shift, Key.Alt, Key.C })
            {
                if (key == Key.C) await Tap(key); else if (key != Key.None) Press(key, true);
                float top = 0;
                foreach (var side in new[] { Key.A, Key.D })      // there and back, in case one way is blocked
                {
                    Press(side, true);
                    for (int i = 0; i < 70; i++) { await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); if (i > 45) top = Math.Max(top, new Vector2(_you.Moved.X, _you.Moved.Z).Length()); }
                    if (side == Key.D) await Save($"13_{(key == Key.None ? "walk" : key.ToString().ToLowerInvariant())}");
                    Press(side, false); await Seconds(0.3);
                }
                if (key == Key.C) await Tap(key); else if (key != Key.None) Press(key, false);
                GD.Print($"[Test] {(key == Key.None ? "walking" : key)}: {top:F1} m/s");
            }
            {
                var aimAt = new Vector2(1200, 250);
                Input.WarpMouse(aimAt);
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = aimAt, GlobalPosition = aimAt });
                await Seconds(1.2);
                var to = (_you.LookAtPoint - _you.GlobalPosition) with { Y = 0 };
                GD.Print($"[Test] aiming {_you.Aiming}, at the mouse {to.Normalized().Dot(_you.Facing) > 0.99f}");
                Press(Key.S, true); await Seconds(0.8);
                var back = _eye.Ahead * -1;
                GD.Print($"[Test] backing off while aiming {_you.Velocity.Dot(back) > 0.8f}, still at the mouse {((_you.LookAtPoint - _you.GlobalPosition) with { Y = 0 }).Normalized().Dot(_you.Facing) > 0.97f}");
                await Save("14_aiming"); Press(Key.S, false);
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false, Position = aimAt, GlobalPosition = aimAt });
                await Seconds(0.8);
            }
            bool torch = _you.TorchOn, menu = _menu.Visible; var ahead = _eye.Ahead;
            await Tap(Key.F); await Tap(Key.Key2); await Tap(Key.Tab); await Tap(Key.Q); await Seconds(1.5);
            var mark = _you.GlobalPosition + new Vector3(4, 1, -3);
            var spot = (_eye.Camera.UnprojectPosition(mark) - Vector2.One) / (_eye.World.Size - new Vector2I(2, 2));
            GD.Print($"[Test] keys: {string.Join(", ", walked)}; F {torch != _you.TorchOn}, 2 {_look.Air == 1}, Tab {menu != _menu.Visible}, Q {ahead.Dot(_eye.Ahead) < 0.01f}; mouse off by {_eye.Under(spot, mark.Y).DistanceTo(mark) * 100:F0} cm");
            await Save("12_menu_by_key");
        }
        catch (Exception e) { GD.PushError("[Test] " + e); }
        GetTree().Quit();
    }
}
