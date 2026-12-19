using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Map;
using BalticDrive.UI;
using Godot;

namespace Mist;

/// <summary>
/// The map (M), after Baltic Drive's road atlas, but it zooms out until all of Poland fits: streets and houses drawn as
/// shapes up close, a picture of each tile further out, then the atlas sheets and the overview (Atlas.cs). T travels to
/// where the mouse points.
/// </summary>
public sealed partial class PolandMap : Control
{
    private const int TileSide = 256;
    private const float Closest = 0.6f, ShapesTo = 4.5f, TilesTo = 14f, SheetsTo = 130f;       // metres per screen pixel
    private static readonly Color Paper = new(0.92f, 0.93f, 0.86f), Accent = new(0.85f, 0.95f, 0.48f), Dark = new(0.035f, 0.055f, 0.05f);

    private readonly string _folder, _name;
    private readonly Func<(double X, double Z, Vector3 Facing)> _here;
    private readonly Action<double, double> _travel;
    private readonly Atlas _atlas;
    private Task<MapData>? _opening;
    private MapData? _data;
    private MapPlace[] _places = Array.Empty<MapPlace>();
    private readonly MapVectors _shapes = new(60);
    private readonly HashSet<long> _shaped = new();
    private readonly StreetLabels _streets = new();
    private readonly List<StreetLabels.Label> _streetNames = new();
    private readonly Dictionary<long, (ImageTexture Full, ImageTexture Ground)> _tiles = new();
    private readonly Dictionary<(int, int), ImageTexture?> _sheets = new();
    private readonly HashSet<long> _tileJobs = new();
    private readonly HashSet<(int, int)> _sheetJobs = new();
    private readonly ConcurrentQueue<(long Key, byte[] Full, byte[] Ground)> _tilesDone = new();
    private readonly ConcurrentQueue<((int, int) Key, Image? Picture)> _sheetsDone = new();
    private Task<Image?>? _overviewJob;
    private ImageTexture? _overview;
    private double _x, _z, _scale = 3, _wantScale = 3, _redraw;
    private Vector2 _mouse, _pressed;
    private bool _dragging;
    private string _said = "";
    private double _saidFor;

    /// <summary>Where the ones before you lie, of what they died, and whether there's anything left on them.</summary>
    public Func<IEnumerable<(double X, double Z, string What, bool Left, bool Up, string Name)>>? Crosses;

    /// <summary>On screen, with its data read.</summary>
    public bool Open => Visible && _data != null;
    /// <summary>Metres per screen pixel.</summary>
    public double ScaleNow => _scale;
    public bool AtlasReady => _atlas.Ready && _overview != null;
    /// <summary>Nothing more to load for what is on screen.</summary>
    public bool Settled => _data != null && _tileJobs.Count == 0 && _sheetJobs.Count == 0 && AtlasReady && Math.Abs(_scale - _wantScale) < _wantScale * 0.01;

    public PolandMap(string folder, string name, Func<(double, double, Vector3)> here, Action<double, double> travel)
    {
        (_folder, _name, _here, _travel) = (folder, name, here, travel);
        _atlas = new Atlas(folder, name);
        Name = "Map";
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        Visible = false;
    }

    public void Toggle()
    {
        Visible = !Visible;
        _dragging = false;
        if (!Visible) return;
        _opening ??= Task.Run(() => new MapData(_folder, _name));       // its own copy: the world trims the one it uses
        _overviewJob ??= Task.Run(() => { _atlas.Make(); return Outline(Image.LoadFromFile(_atlas.OverviewPath)); });
        var h = _here();
        (_x, _z) = (h.X, h.Z);
        _mouse = GetLocalMousePosition();
        QueueRedraw();
    }

    /// <summary>Where there is no map the overview is black; clear it away so the country stands on the map's own dark.</summary>
    private static Image Outline(Image picture)
    {
        picture.Convert(Image.Format.Rgba8);
        var px = picture.GetData();
        for (int i = 0; i < px.Length; i += 4) if (px[i] == 0 && px[i + 1] == 0 && px[i + 2] == 0) px[i + 3] = 0;
        return Image.CreateFromData(picture.GetWidth(), picture.GetHeight(), false, Image.Format.Rgba8, px);
    }

    /// <summary>For the self-test: look at a place from a height.</summary>
    public void Look(double x, double z, double scale) { (_x, _z, _scale, _wantScale) = (x, z, scale, scale); QueueRedraw(); }
    public void LookAtPoland()
    {
        _scale = _wantScale = Furthest;       // at once: a glide would hold on to the spot under the mouse
        (_x, _z) = (-52000, 672000);
        QueueRedraw();
    }

    private double Furthest => Math.Max(700000 / Math.Max(200, Size.X), 690000 / Math.Max(200, Size.Y));
    private (double X, double Z) Under(Vector2 at) => (_x + (at.X - Size.X / 2) * _scale, _z + (at.Y - Size.Y / 2) * _scale);
    private Vector2 OnScreen(double x, double z) => new((float)((x - _x) / _scale) + Size.X / 2, (float)((z - _z) / _scale) + Size.Y / 2);

    // ---- hands --------------------------------------------------------------------------------------------------------

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion m)
        {
            _mouse = m.Position;
            if (_dragging) { _x -= m.Relative.X * _scale; _z -= m.Relative.Y * _scale; }
            QueueRedraw();
        }
        else if (e is InputEventMouseButton b)
        {
            _mouse = b.Position;
            if (b is { ButtonIndex: MouseButton.Left }) { _dragging = b.Pressed; _pressed = b.Position; }
            else if (b is { Pressed: true, ButtonIndex: MouseButton.WheelUp }) Zoom(1 / 1.35);
            else if (b is { Pressed: true, ButtonIndex: MouseButton.WheelDown }) Zoom(1.35);
        }
        AcceptEvent();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!Visible || e is not InputEventKey k) return;
        GetViewport().SetInputAsHandled();
        if (!k.Pressed) return;
        switch (k.PhysicalKeycode)
        {
            case Key.M or Key.Escape when !k.Echo: Toggle(); break;
            case Key.Equal or Key.KpAdd: Zoom(1 / 1.35); break;
            case Key.Minus or Key.KpSubtract: Zoom(1.35); break;
            case Key.Home: LookAtPoland(); break;
            case Key.Space: { var h = _here(); (_x, _z) = (h.X, h.Z); break; }
            case Key.T when !k.Echo && !Rules.Teleport.On: _said = "You'll have to walk: travelling is switched off in sandbox.json."; _saidFor = 3; break;
            case Key.T when !k.Echo && _data != null:
                var (x, z) = Under(_mouse);
                if (!_data.HasTile((int)Math.Floor(x / MapTile.Size), (int)Math.Floor(z / MapTile.Size))) { _said = "There's no map there. Officially, there's nothing there at all."; _saidFor = 3; break; }
                Toggle();
                _travel(x, z);
                break;
        }
        QueueRedraw();
    }

    private void Zoom(double by) { _wantScale = Math.Clamp(_wantScale * by, Closest, Furthest); QueueRedraw(); }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (_data == null && _opening is { IsCompleted: true })
        {
            if (_opening.IsFaulted) { GD.PushError(_opening.Exception!.ToString()); _opening = null; Toggle(); return; }
            _data = _opening.Result;
            _places = _data.Places.Where(p => p.Rank <= 3).OrderBy(p => p.Rank).ThenByDescending(p => p.Population).ToArray();
        }
        if (_overview == null && _overviewJob is { IsCompleted: true })
        {
            if (_overviewJob.IsFaulted) { GD.PushError(_overviewJob.Exception!.ToString()); _overviewJob = Task.FromResult<Image?>(null); }
            else if (_overviewJob.Result is { } img) { _overview = ImageTexture.CreateFromImage(img); _redraw = 0; }
        }
        while (_tilesDone.TryDequeue(out var d))
        {
            _tileJobs.Remove(d.Key);
            ImageTexture T(byte[] px) => ImageTexture.CreateFromImage(Image.CreateFromData(TileSide, TileSide, false, Image.Format.Rgb8, px));
            _tiles[d.Key] = (T(d.Full), T(d.Ground));
            _redraw = 0;
        }
        while (_sheetsDone.TryDequeue(out var s)) { _sheetJobs.Remove(s.Key); _sheets[s.Key] = s.Picture == null ? null : ImageTexture.CreateFromImage(s.Picture); _redraw = 0; }
        if (Math.Abs(_scale - _wantScale) > _wantScale * 0.002)      // glides, keeping the spot under the mouse still
        {
            var before = Under(_mouse);
            _scale = Math.Exp(Mathf.Lerp(Math.Log(_scale), Math.Log(_wantScale), 1 - Math.Exp(-14 * delta)));
            var after = Under(_mouse);
            _x += before.X - after.X; _z += before.Z - after.Z;
            _redraw = 0;
        }
        _saidFor -= delta;
        if ((_redraw -= delta) <= 0) { _redraw = 0.25; QueueRedraw(); }
    }

    // ---- drawing -----------------------------------------------------------------------------------------------------

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Dark);
        var font = ThemeDB.FallbackFont;
        const double T = MapTile.Size;
        var (x0, z0) = Under(Vector2.Zero);
        var (x1, z1) = Under(Size);
        int tx0 = (int)Math.Floor(x0 / T), tx1 = (int)Math.Floor(x1 / T), tz0 = (int)Math.Floor(z0 / T), tz1 = (int)Math.Floor(z1 / T);

        if (_overview != null)
        {
            var a = OnScreen(Atlas.X0 * T, Atlas.Z0 * T);
            var b = OnScreen((Atlas.X0 + Atlas.SheetsX * Atlas.SheetTiles) * T, (Atlas.Z0 + Atlas.SheetsZ * Atlas.SheetTiles) * T);
            DrawTextureRect(_overview, new Rect2(a, b - a), false);
        }
        if (_scale < SheetsTo && _scale > TilesTo / 3 && _atlas.Ready) Sheets(tx0, tx1, tz0, tz1);
        if (_scale < TilesTo && _data != null) Tiles(tx0, tx1, tz0, tz1, font);
        Names(font);

        foreach (var g in Rules.Crosses.On ? Crosses?.Invoke() ?? [] : [])
        {
            var p = OnScreen(g.X, g.Z);
            var ink = new Color(Paper, g.Left ? 1 : 0.45f);
            foreach (var (c1, o) in new[] { (Dark, new Vector2(1, 2)), (ink, Vector2.Zero) }) DrawTextureRect(Art.Picture("Frames/cross"), new Rect2(p - new Vector2(20, 26) + o, new Vector2(40, 40)), false, c1);
            if (_scale < 30) Say(font, p + new Vector2(12, 5), $"{(g.Name == "" ? "" : g.Name + ", ")}{Body.Fate(g.What)}{(g.Up ? ", and got up again" : g.Left ? "" : ", nothing left")}", 13, ink);
        }

        // you
        var h = _here();
        var c = OnScreen(h.X, h.Z);
        var dir = new Vector2(h.Facing.X, h.Facing.Z).Normalized();
        var side = new Vector2(-dir.Y, dir.X);
        DrawColoredPolygon(new[] { c + dir * 17, c - dir * 11 + side * 11, c - dir * 5, c - dir * 11 - side * 11 }, Dark);
        DrawColoredPolygon(new[] { c + dir * 13, c - dir * 8 + side * 8, c - dir * 3, c - dir * 8 - side * 8 }, Accent);

        // the spot under the mouse
        foreach (var d in new[] { Vector2.Right, Vector2.Left, Vector2.Up, Vector2.Down }) DrawLine(_mouse + d * 4, _mouse + d * 13, Paper, 2);
        var (mx, mz) = Under(_mouse);
        Say(font, _mouse + new Vector2(17, -7), Length(Math.Sqrt((mx - h.X) * (mx - h.X) + (mz - h.Z) * (mz - h.Z))), 14, Paper);

        // scale
        double bar = new[] { 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000, 50000, 100000, 200000.0 }.FirstOrDefault(m => m / _scale > 90, 200000);
        var at = new Vector2(28, Size.Y - 28);
        DrawLine(at, at + new Vector2((float)(bar / _scale), 0), Dark, 6); DrawLine(at, at + new Vector2((float)(bar / _scale), 0), Paper, 2);
        Say(font, at + new Vector2(0, -8), Length(bar), 14, Paper);

        const string help = "M close    Wheel zoom    Drag to move    Space back to you    Home all of Poland    T travel to the mouse";
        Say(font, new Vector2(Size.X - font.GetStringSize(help, HorizontalAlignment.Left, -1, 14).X - 24, Size.Y - 40), help, 14, Paper);
        Say(font, new Vector2(Size.X - font.GetStringSize("Map data © OpenStreetMap contributors", HorizontalAlignment.Left, -1, 13).X - 24, Size.Y - 18), "Map data © OpenStreetMap contributors", 13, new Color(Paper, 0.7f));
        string? top = _saidFor > 0 ? _said : _data == null ? "Unfolding the map..." : !AtlasReady ? $"Drawing Poland, once: {_atlas.Progress * 100:F0}%" : null;
        if (top != null) Say(font, new Vector2(Size.X / 2 - font.GetStringSize(top, HorizontalAlignment.Left, -1, 20).X / 2, 40), top, 20, Accent);
    }

    private static string Length(double m) => m >= 10000 ? $"{m / 1000:F0} km" : m >= 1000 ? $"{m / 1000:0.#} km" : $"{m:F0} m";

    private void Say(Font font, Vector2 at, string text, int size, Color ink)
    {
        DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, size, 5, Dark);
        DrawString(font, at, text, HorizontalAlignment.Left, -1, size, ink);
    }

    private void Sheets(int tx0, int tx1, int tz0, int tz1)
    {
        static int Of(int t, int first) => (int)Math.Floor((t - first) / (double)Atlas.SheetTiles);
        for (int sz = Math.Max(0, Of(tz0, Atlas.Z0)); sz <= Math.Min(Atlas.SheetsZ - 1, Of(tz1, Atlas.Z0)); sz++)
            for (int sx = Math.Max(0, Of(tx0, Atlas.X0)); sx <= Math.Min(Atlas.SheetsX - 1, Of(tx1, Atlas.X0)); sx++)
            {
                var key = (sx, sz);
                if (_sheets.TryGetValue(key, out var pic))
                {
                    if (pic == null) continue;
                    var a = OnScreen((Atlas.X0 + sx * Atlas.SheetTiles) * (double)MapTile.Size, (Atlas.Z0 + sz * Atlas.SheetTiles) * (double)MapTile.Size);
                    DrawTextureRect(pic, new Rect2(a, Vector2.One * (float)(Atlas.SheetTiles * MapTile.Size / _scale + 0.5)), false);
                }
                else if (_sheetJobs.Count < 8 && _sheetJobs.Add(key))
                {
                    string path = _atlas.SheetPath(sx, sz);
                    Task.Run(() =>
                    {
                        Image? img = null;
                        try { if (File.Exists(path)) img = Image.LoadFromFile(path); } catch (Exception e) { GD.PushError(e.Message); }
                        _sheetsDone.Enqueue((key, img));
                    });
                }
            }
        if (_sheets.Count > 120) _sheets.Clear();
    }

    private void Tiles(int tx0, int tx1, int tz0, int tz1, Font font)
    {
        bool shapes = _scale < ShapesTo;
        int made = 0;
        var seen = new List<MapTile>();
        for (int tz = tz0; tz <= tz1; tz++)
            for (int tx = tx0; tx <= tx1; tx++)
            {
                if (!_data!.HasTile(tx, tz)) continue;
                long key = MapVectors.Key(tx, tz);
                if (!_tiles.TryGetValue(key, out var pic))
                {
                    if (_tileJobs.Count < 8 && _tileJobs.Add(key))
                    {
                        var data = _data; int x = tx, z = tz;
                        Task.Run(() =>
                        {
                            byte[] full, ground;
                            try { (full, ground) = Paint(data.Tile(x, z)); }
                            catch (Exception e) { GD.PushError(e.Message); full = ground = new byte[TileSide * TileSide * 3]; }
                            _tilesDone.Enqueue((key, full, ground));
                        });
                    }
                    continue;
                }
                var a = OnScreen(tx * (double)MapTile.Size, tz * (double)MapTile.Size);
                bool shaped = shapes && (_shaped.Contains(key) || made++ < 1);      // one new tile of shapes a frame
                DrawTextureRect(shaped ? pic.Ground : pic.Full, new Rect2(a, Vector2.One * (float)(MapTile.Size / _scale + 0.5)), false);
                if (!shaped) continue;
                var tile = _data.Tile(tx, tz);
                if (_shaped.Add(key)) _redraw = 0;
                seen.Add(tile);
                var (roads, houses) = _shapes.Get(tile);
                MapVectors.Draw(this, roads, houses, new Transform2D(new Vector2((float)(1 / _scale), 0), new Vector2(0, (float)(1 / _scale)), a));
            }
        _streets.Clear(); _streetNames.Clear();
        foreach (var tile in seen)
            foreach (var r in tile.Roads)
            {
                if (r.Name.Length == 0 || r.IsRail || r.IsTram || r.X.Length < 2 || _scale > 2.4 && r.Cls > RoadClass.Secondary) continue;
                var pts = new Vector2[r.X.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = OnScreen(tile.OriginX + r.X[i], tile.OriginZ + r.Z[i]);
                _streets.Place(r.Name, pts, font, 13, 500, 350, p => p.X > 20 && p.Y > 20 && p.X < Size.X - 20 && p.Y < Size.Y - 20, _streetNames);
            }
        foreach (var l in _streetNames) StreetLabels.Draw(this, font, 13, l, Paper);
        if (_tiles.Count < 260) return;
        foreach (long key in _tiles.Keys.Where(k => { int x = (int)(k >> 32), z = (int)(uint)k; return x < tx0 - 2 || x > tx1 + 2 || z < tz0 - 2 || z > tz1 + 2; }).ToList())
        {
            _tiles.Remove(key); _shaped.Remove(key); _shapes.Forget(key);
        }
        _data!.Trim(_x, _z, (int)((tx1 - tx0) / 2 + 4));
    }

    /// <summary>Place names, the biggest first; one that would lie over another is left out.</summary>
    private void Names(Font font)
    {
        var taken = new List<Rect2>();
        int most = _scale > 300 ? 100000 : _scale > 120 ? 30000 : _scale > 60 ? 8000 : 0;
        int rank = _scale > 25 ? 1 : _scale > 4 ? 2 : 3;
        foreach (var p in _places)
        {
            if (p.Rank > rank) break;
            if (p.Population < most) continue;
            var s = OnScreen(p.X, p.Z);
            if (s.X < -80 || s.Y < -10 || s.X > Size.X + 80 || s.Y > Size.Y + 10) continue;
            int size = p.Population > 400000 ? 22 : p.Rank == 0 ? 18 : p.Rank == 1 ? 15 : 13;
            var wide = font.GetStringSize(p.Name, HorizontalAlignment.Left, -1, size);
            var box = new Rect2(s.X - wide.X / 2 - 4, s.Y - size, wide.X + 8, size + 8);
            if (taken.Any(t => t.Intersects(box))) continue;
            taken.Add(box);
            Say(font, new Vector2(s.X - wide.X / 2, s.Y + 2), p.Name, size, p.Rank >= 2 ? new Color(Paper, 0.8f) : Paper);
            if (taken.Count > 220) break;
        }
    }

    /// <summary>Worker thread: one tile at 8 m a pixel, with and without roads and houses (Baltic Drive's MapScreen.Bake).</summary>
    private static (byte[] Full, byte[] Ground) Paint(MapTile tile)
    {
        var px = new byte[TileSide * TileSide * 3];
        const int step = MapTile.LandRes / TileSide;
        for (int y = 0; y < TileSide; y++)
            for (int x = 0; x < TileSide; x++)
            {
                byte cls = tile.Land[y * step * MapTile.LandRes + x * step];
                var c = Atlas.Land[cls < Atlas.Land.Length ? cls : 0];
                int o = (y * TileSide + x) * 3;
                px[o] = c.R; px[o + 1] = c.G; px[o + 2] = c.B;
            }
        var ground = (byte[])px.Clone();
        foreach (var b in tile.Buildings)
            for (int i = 0, j = b.RX[0].Length - 1; i < b.RX[0].Length; j = i++)
                Atlas.Line(px, TileSide, b.RX[0][j], b.RZ[0][j], b.RX[0][i], b.RZ[0][i], (150, 136, 120));
        foreach (var r in tile.Roads.Where(r => !r.IsTram).OrderByDescending(r => r.IsRail ? 99 : r.Cls))
        {
            var c = MapVectors.RoadColour(r);
            for (int k = 0; k + 1 < r.X.Length; k++)
                Atlas.Line(px, TileSide, r.X[k], r.Z[k], r.X[k + 1], r.Z[k + 1], ((byte)(c.R * 255), (byte)(c.G * 255), (byte)(c.B * 255)));
        }
        return (px, ground);
    }
}
