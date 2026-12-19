using System;
using System.Collections.Generic;
using System.Linq;
using BalticDrive.Items;
using BalticDrive.UI;
using Godot;

namespace Mist;

/// <summary>
/// The backpack (I) beside what you're searching (R). Drag things to a square, R turns the one in your hand, a double click or a
/// right click sends it across (right: one of a pile), E eats, drinks or uses it. Below your things: how you are. You can walk with it open; what's out of reach goes from the screen. It only
/// asks the <see cref="Stash"/> to move things.
/// </summary>
public sealed partial class PackScreen : Control
{
    private const int Cell = 44, Pad = 20, Head = 64, Foot = 40;
    private static readonly Color Paper = new(0.90f, 0.93f, 0.84f), Accent = new(0.85f, 0.95f, 0.48f), Back = new(0.035f, 0.06f, 0.05f, 0.94f), Slot = new(0.10f, 0.14f, 0.12f), Edge = new(0.24f, 0.32f, 0.27f);
    /// <summary>How long the first look into a piece takes (s).</summary>
    public static float LookTime => MathF.Max(0.001f, Rules.LookTime / Rules.Hands);

    private readonly Stash _stash;
    private readonly Func<List<Spot>> _near;
    private List<Spot> _spots = new();
    private string? _at;                       // the piece shown on the right
    private float _looking;                    // still rummaging: seconds left
    private readonly Action<Inventory, ItemStack, Wound?> _use;
    private Vector2 _mouse, _pressed;
    private bool _down;
    private (Inventory From, int Index, int Count, bool Turned, ItemStack Stack)? _hand;
    private string _said = "";
    private double _saidFor;

    public PackScreen(Stash stash, Func<List<Spot>> near, Action<Inventory, ItemStack, Wound?> use) { _stash = stash; _near = near; _use = use; Name = "Pack"; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    private Spot? At => _spots.FirstOrDefault(s => s.Key == _at);
    public string? Showing => _at;
    public bool Looking => _looking > 0;

    /// <summary>Opens on a piece of furniture, or the backpack alone.</summary>
    public void Show(Spot? at)
    {
        Visible = true;
        MouseFilter = MouseFilterEnum.Stop;
        _hand = null; _down = false; _said = "";
        _spots = _near();
        Choose(at?.Key ?? _spots.FirstOrDefault(_stash.Searched)?.Key);
    }

    public new void Hide() { Visible = false; MouseFilter = MouseFilterEnum.Ignore; _hand = null; _at = null; _looking = 0; }

    private void Choose(string? key)
    {
        _at = key;
        _hand = null;
        _looking = At is { } s && !_stash.Searched(s) ? LookTime / _stash.You.Can.Eye : 0;
        QueueRedraw();
    }

    /// <summary>The thing under the mouse that can be eaten, drunk or used.</summary>
    private (Inventory Inv, ItemStack What, ItemDef Def)? Edible => Visible && _hand == null && PileAt(_mouse) is { } p && ItemDb.Get(p.Inv.Stacks[p.Index].Id) is { } d && Body.Verb(d) != null ? (p.Inv, p.Inv.Stacks[p.Index], d) : null;
    /// <summary>E is for eating now, not for turning the view.</summary>
    public bool WantsE => Edible != null;
    /// <summary>Is this place still in front of you?</summary>
    public bool Reaches(Inventory i) => i == _stash.Pack || _near().Any(s => _stash.Searched(s) && _stash.Open(s) == i);

    public void Say(string what) { _said = what; _saidFor = 2.5; }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _spots = _near();
        if (_at != null && At == null) Choose(null);        // walked away from it
        if (_looking > 0 && (_looking -= (float)delta) <= 0 && At is { } s)
        {
            if (_stash.Open(s).IsEmpty) Say("Nothing.");
        }
        _saidFor -= delta;
        QueueRedraw();
    }

    // ---- where things are on the screen -------------------------------------------------------------------------------------

    private Inventory? There => At is { } s && _looking <= 0 && _stash.Searched(s) ? _stash.Open(s) : null;

    private static Vector2 SizeOf(int cols, int rows) => new(cols * Cell + Pad * 2, rows * Cell + Head + Pad);
    private Rect2 PackBox
    {
        get
        {
            var s = SizeOf(Stash.PackCols, Math.Max(Stash.PackRows, _stash.Pack.Deep)) + new Vector2(0, Foot);
            return new Rect2(new Vector2(Size.X / 2 - s.X - 10, MathF.Max(20, Size.Y * 0.42f - s.Y / 2)), s);
        }
    }
    private Rect2 ThereBox
    {
        get
        {
            var i = There;
            var s = SizeOf(Math.Max(7, i?.Cols ?? 8), i == null ? 3 : Math.Max(i.Rows, i.Deep));
            return new Rect2(new Vector2(Size.X / 2 + 10, PackBox.Position.Y), s);
        }
    }
    private static Vector2 Corner(Rect2 box) => box.Position + new Vector2(Pad, Head);
    private Rect2 AllButton => new(ThereBox.End - new Vector2(Pad + 110, ThereBox.Size.Y - 12), new Vector2(110, 30));
    private Rect2 Tab(int i) => new(ThereBox.Position + new Vector2(0, -44 - 42 * i), new Vector2(ThereBox.Size.X, 40));

    /// <summary>The middle of a pile on the screen, for the self-test's mouse.</summary>
    public Vector2 Middle(Inventory inv, int index)
    {
        var s = inv.Stacks[index]; var (w, h) = Inventory.Size(s);
        return Corner(inv == _stash.Pack ? PackBox : ThereBox) + new Vector2(s.X + w / 2f, s.Y + h / 2f) * Cell;
    }
    public Vector2 Square(bool pack, float x, float y) => Corner(pack ? PackBox : ThereBox) + new Vector2(x, y) * Cell;

    private (Inventory Inv, Vector2 Corner)? Over(Vector2 at)
    {
        if (PackBox.HasPoint(at)) return (_stash.Pack, Corner(PackBox));
        if (There is { } t && ThereBox.HasPoint(at)) return (t, Corner(ThereBox));
        return null;
    }

    private (Inventory Inv, int Index)? PileAt(Vector2 at)
    {
        if (Over(at) is not { } o) return null;
        var q = (at - o.Corner) / Cell;
        int i = o.Inv.At((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y));
        return i < 0 ? null : (o.Inv, i);
    }

    // ---- hands ---------------------------------------------------------------------------------------------------------------

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion m)
        {
            _mouse = m.Position;
            if (_down && _hand == null && _mouse.DistanceTo(_pressed) > 6 && PileAt(_pressed) is { } p)
            {
                var s = p.Inv.Stacks[p.Index];
                _hand = (p.Inv, p.Index, Input.IsKeyPressed(Key.Ctrl) ? 1 : s.Count, s.Turned, s);
            }
        }
        else if (e is InputEventMouseButton b)
        {
            _mouse = b.Position;
            if (b.ButtonIndex == MouseButton.Left && b.Pressed) Press(b.DoubleClick);
            else if (b.ButtonIndex == MouseButton.Left) Release();
            else if (b is { ButtonIndex: MouseButton.Right, Pressed: true } && PileAt(_mouse) is { } p) Across(p.Inv, p.Index, 1);
        }
        AcceptEvent();
        QueueRedraw();
    }

    private void Press(bool twice)
    {
        for (int i = 0; i < _spots.Count; i++) if (_spots.Count > 1 && Tab(i).HasPoint(_mouse)) { Choose(_spots[i].Key); return; }
        if (There is { IsEmpty: false } t && AllButton.HasPoint(_mouse)) { TakeAll(t); return; }
        if (Remedy() is { } cure) { _use(_stash.Pack, cure.With, cure.On); return; }
        if (twice && PileAt(_mouse) is { } p) { _down = false; Across(p.Inv, p.Index, int.MaxValue); return; }
        _down = true; _pressed = _mouse;
    }

    private void Release()
    {
        _down = false;
        if (_hand is not { } h) return;
        _hand = null;
        if (Over(_mouse) is not { } o) return;
        if (h.Index >= h.From.Stacks.Count || h.From.Stacks[h.Index] != h.Stack) return;       // it changed under your hand
        var (x, y) = Target(h, o);
        if (_stash.Move(h.From, h.Index, h.Count, o.Inv, x, y, h.Turned, out string why) == 0 && why != "") Say(why);
    }

    private static (int X, int Y) Target((Inventory From, int Index, int Count, bool Turned, ItemStack Stack) h, (Inventory Inv, Vector2 Corner) o, Vector2 at)
    {
        var (w, hh) = Inventory.Size(h.Stack.Id, h.Turned);
        var q = (at - o.Corner) / Cell;
        return (Math.Clamp((int)MathF.Round(q.X - w / 2f), 0, Math.Max(0, o.Inv.Cols - w)), Math.Clamp((int)MathF.Round(q.Y - hh / 2f), 0, Math.Max(0, o.Inv.Rows - hh)));
    }
    private (int X, int Y) Target((Inventory From, int Index, int Count, bool Turned, ItemStack Stack) h, (Inventory Inv, Vector2 Corner) o) => Target(h, o, _mouse);

    private void Across(Inventory from, int index, int count)
    {
        var to = from == _stash.Pack ? There : _stash.Pack;
        if (to == null) { Say("Nowhere to put it. Stand by some furniture."); return; }
        if (_stash.Send(from, index, count, to, out string why) == 0) Say(why);
    }

    private void TakeAll(Inventory t)
    {
        _stash.SendAll(t, _stash.Pack);
        if (!t.IsEmpty) Say("The rest doesn't fit.");
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.R when _hand is { } h: _hand = h with { Turned = !h.Turned }; break;
            case Key.E when Edible is { } e2: _use(e2.Inv, e2.What, null); break;
            case Key.R or Key.I or Key.H or Key.Escape: Hide(); break;
            case Key.Space when There is { IsEmpty: false } t: TakeAll(t); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    // ---- drawing ---------------------------------------------------------------------------------------------------------------

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        Panel(PackBox, "Your backpack", $"{_stash.Pack.Weight:0.0} of {_stash.Pack.MaxWeight:0.#} kg", font);
        DrawGrid(_stash.Pack, Corner(PackBox), font);
        Bars();
        DrawWounds(font);
        for (int i = 0; i < _spots.Count && _spots.Count > 1; i++)
        {
            var r = Tab(i); var s = _spots[i];
            bool on = s.Key == _at;
            this.Frame(on || r.HasPoint(_mouse) ? "tab_on" : "tab", r);
            DrawString(font, r.Position + new Vector2(12, 22), Cap(Stash.NameOf(s.Furniture)), HorizontalAlignment.Left, r.Size.X - 120, 15, on ? Accent : Paper);
            string state = !_stash.Searched(s) ? "not searched" : _stash.Empty(s) ? "empty" : "";
            DrawString(font, r.Position + new Vector2(r.Size.X - 112, 22), state, HorizontalAlignment.Right, 100, 13, new Color(Paper, 0.6f));
        }
        if (At is { } at)
        {
            Panel(ThereBox, Cap(Stash.NameOf(at.Furniture)), "", font);
            if (There is { } t)
            {
                DrawGrid(t, Corner(ThereBox), font);
                if (!t.IsEmpty)
                {
                    bool over = AllButton.HasPoint(_mouse);
                    this.Frame(over ? _down ? "button_down" : "button_over" : "button", AllButton);
                    DrawString(font, AllButton.Position + new Vector2(0, 21), "Take all", HorizontalAlignment.Center, AllButton.Size.X, 15, over ? Accent : Paper);
                }
            }
            else
            {
                var bar = new Rect2(Corner(ThereBox) + new Vector2(0, 40), new Vector2(ThereBox.Size.X - Pad * 2, 10));
                DrawString(font, bar.Position + new Vector2(0, -14), "Looking through it...", HorizontalAlignment.Left, -1, 17, Paper);
                this.Frame("bar", bar.Grow(3)); this.Frame("bar_fill", new Rect2(bar.Position, new Vector2(MathF.Max(8, bar.Size.X * Math.Clamp(1 - _looking / LookTime, 0, 1)), bar.Size.Y)), Accent);
            }
        }
        if (_hand is { } h)
        {
            var (w, hh) = Inventory.Size(h.Stack.Id, h.Turned);
            if (Over(_mouse) is { } o)
            {
                var (x, y) = Target(h, o);
                bool whole = h.From == o.Inv && h.Count == h.Stack.Count;
                int under = o.Inv.At(x, y, w, hh, whole ? h.Index : -1);
                bool ok = o.Inv.Free(x, y, w, hh, o.Inv.Rows, whole ? h.Index : -1) || under >= 0 && o.Inv.Stacks[under].Id == h.Stack.Id;
                var r = new Rect2(o.Corner + new Vector2(x, y) * Cell, new Vector2(w, hh) * Cell);
                var c = ok ? Accent : new Color(0.95f, 0.35f, 0.25f);
                DrawRect(r, new Color(c, 0.18f)); DrawRect(r, c, false, 2);
            }
            var size = new Vector2(w, hh) * Cell;
            Pile(h.Stack with { Turned = h.Turned, Count = h.Count }, new Rect2(_mouse - size / 2, size), 0.9f, font);
        }
        string? what = _hand is { } held ? Tell(held.Stack with { Count = held.Count }) : PileAt(_mouse) is { } p ? Tell(p.Inv.Stacks[p.Index]) : null;
        string line = _saidFor > 0 ? _said : what ?? (At != null ? "Drag, or double-click to send it across.  Right click: just one.  R in hand: turn.  E: eat or use.  Space: take all." : "Stand by some furniture and press R to search it.");
        float bottom = MathF.Max(PackBox.End.Y, At != null ? ThereBox.End.Y : 0) + 30;
        DrawStringOutline(font, new Vector2(0, bottom), line, HorizontalAlignment.Center, Size.X, 16, 6, Colors.Black);
        DrawString(font, new Vector2(0, bottom), line, HorizontalAlignment.Center, Size.X, 16, _saidFor > 0 || what != null ? Accent : Paper);
    }

    /// <summary>Health, water and food under your things; what the thing under the mouse would add is drawn in paler.</summary>
    private void Bars()
    {
        var b = _stash.You;
        var gives = Edible is { } e ? Body.Gives(e.Def, Freshness.Stage(e.What)) : default;
        float w = (PackBox.Size.X - Pad * 2 - 24) / 3, y = PackBox.End.Y - Foot - 4;
        int i = 0;
        foreach (var (icon, have, more, level) in new[] { ("health", b.Health, gives.Health, Body.Hurt(b.Health).Level), ("water", b.Water, gives.Water, Body.Thirsty(b.Water).Level), ("food", b.Food, gives.Food, Body.Hungry(b.Food).Level) })
        {
            var at = new Vector2(PackBox.Position.X + Pad + i++ * (w + 12), y);
            var c = level >= 3 ? new Color(0.96f, 0.36f, 0.24f) : level == 2 ? new Color(0.97f, 0.80f, 0.38f) : Paper;
            DrawTextureRect(Signs.Icon(icon), new Rect2(at, new Vector2(22, 22)), false, c);
            var bar = new Rect2(at + new Vector2(28, 7), new Vector2(w - 28, 9));
            Rect2 Part(float from, float to) => new(bar.Position + new Vector2(bar.Size.X * Math.Clamp(from, 0, 100) / 100, 0), new Vector2(bar.Size.X * (Math.Clamp(to, 0, 100) - Math.Clamp(from, 0, 100)) / 100, bar.Size.Y));
            this.Frame("bar", bar.Grow(3));
            if (more > 0) this.Frame("bar_fill", Part(0, have + more), new Color(Accent, 0.6f));
            if (have > 4) this.Frame("bar_fill", Part(0, have), c); else DrawRect(Part(0, have), c);
            if (more < 0) DrawRect(Part(have + more, have), new Color(0.96f, 0.30f, 0.22f));
        }
    }

    private static string Cap(string s) => char.ToUpperInvariant(s[0]) + s[1..];

    private void Panel(Rect2 r, string title, string right, Font font)
    {
        this.Frame("panel", r);
        DrawString(font, r.Position + new Vector2(Pad, 38), title, HorizontalAlignment.Left, -1, 22, Paper);
        if (right != "") DrawString(font, r.Position + new Vector2(0, 38), right, HorizontalAlignment.Right, r.Size.X - Pad, 16, _stash.Pack.Weight > _stash.Pack.MaxWeight * 0.9f ? new Color(0.98f, 0.62f, 0.35f) : new Color(Paper, 0.75f));
    }

    private void DrawGrid(Inventory inv, Vector2 corner, Font font)
    {
        for (int y = 0; y < Math.Max(inv.Rows, inv.Deep); y++)
            for (int x = 0; x < inv.Cols; x++) DrawTextureRect(Art.Picture("Frames/slot"), new Rect2(corner + new Vector2(x, y) * Cell, Vector2.One * Cell), false);
        for (int i = 0; i < inv.Stacks.Count; i++)
        {
            var s = inv.Stacks[i]; var (w, h) = Inventory.Size(s);
            Pile(s, new Rect2(corner + new Vector2(s.X, s.Y) * Cell, new Vector2(w, h) * Cell), _hand is { } hand && hand.From == inv && hand.Index == i ? 0.25f : 1, font);
        }
    }

    /// <summary>A pile in its squares (after Baltic Drive's ItemGrid.DrawItem): its picture as large as it goes, how many, gone off or not.</summary>
    private void Pile(ItemStack s, Rect2 r, float alpha, Font font)
    {
        var d = ItemDb.Get(s.Id);
        int stage = Freshness.Stage(s);
        var box = r.Grow(-1);
        this.Frame(r.HasPoint(_mouse) ? "slot_over" : "slot", box, new Color(1.25f, 1.3f, 1.25f, alpha));
        DrawRect(box.Grow(-3), new Color(ItemIcons.Of(d?.Category), 0.16f * alpha));
        if (ItemIcons.Get(s.Id) is { } icon)
        {
            var (w, h) = Inventory.Size(s.Id, false);
            var src = ItemIcons.Used(icon);
            float slant = ItemIcons.Slant(s.Id);
            var room = new Vector2(w * Cell - 8, h * Cell - 8);
            float k = slant == 0 ? MathF.Min(room.X / src.Size.X, room.Y / src.Size.Y) : MathF.Min(room.Y / (src.Size.Length() * 0.93f), room.X / (src.Size.X * 0.5f));
            DrawSetTransform(r.GetCenter(), (s.Turned ? MathF.PI / 2 : 0) + slant, Vector2.One);
            DrawTextureRectRegion(icon, new Rect2(-src.Size * k / 2, src.Size * k), src, stage == Freshness.Rotten ? new Color(0.6f, 0.75f, 0.45f, alpha) : new Color(1, 1, 1, alpha));
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
        else DrawString(font, new Vector2(r.Position.X + 3, r.GetCenter().Y + 5), Cap(d?.Name ?? s.Id), HorizontalAlignment.Center, r.Size.X - 6, 12, new Color(Paper, alpha));
        if (s.Count > 1)
        {
            var at = new Vector2(r.Position.X, r.End.Y - 6);
            DrawStringOutline(font, at, $"×{s.Count}", HorizontalAlignment.Right, r.Size.X - 6, 14, 5, new Color(0, 0, 0, alpha));
            DrawString(font, at, $"×{s.Count}", HorizontalAlignment.Right, r.Size.X - 6, 14, new Color(Paper, alpha));
        }
    }

    /// <summary>The name and weight of a pile.</summary>
    private static string Tell(ItemStack s)
    {
        if (ItemDb.Get(s.Id) is not { } d) return s.Id;
        string off = Freshness.Word(Freshness.Stage(s));
        return $"{Cap(d.Count(s.Count))}{(off == "" ? "" : ", " + off)}   {d.Weight * s.Count:0.##} kg{(Body.Verb(d) is { } verb ? $"      E: {verb}" : "")}";
    }
}
