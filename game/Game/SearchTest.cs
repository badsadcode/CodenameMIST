using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BadBuilding.Interior;
using BalticDrive.Items;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--search: what is found in every building nearby, then a real rummage: R at a piece of furniture, taking things with the
/// mouse, filling the backpack, saving, loading. Uses its own save file.</summary>
public partial class Main
{
    private async Task SearchTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Search] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            // what turns up where, over every building nearby
            var lists = new SortedDictionary<string, (int N, int Bare, Dictionary<string, int> Things)>();
            int same = 0, all = 0, missing = 0;
            await Task.Run(() =>
            {
                foreach (var k in Rooms.Known.Values.ToList())
                {
                    if (InteriorGenerator.Generate(k.Shell, out _) is not { } m) continue;
                    var rooms = m.Rooms.ToDictionary(r => r.Id);
                    foreach (var (f, tecton) in Rooms.SearchableIn(m))
                    {
                        string? room = rooms.GetValueOrDefault(f.Room)?.Kind, list = Stash.ListFor(f.Kind, tecton, room), key = FormattableString.Invariant($"{k.X:F0},{k.Z:F0}/{f.Id}");
                        all++;
                        if (!LootTables.Has(list)) missing++;
                        var a = LootTables.Roll(list, room, key); var b = LootTables.Roll(list, room, key);
                        if (a.Select(s => (s.Id, s.Count)).SequenceEqual(b.Select(s => (s.Id, s.Count)))) same++;
                        string where = $"{list} ({f.Kind}, {room ?? "?"})";
                        var t = lists.TryGetValue(where, out var have) ? have : (0, 0, new Dictionary<string, int>());
                        foreach (var s in a) t.Item3[s.Id] = t.Item3.GetValueOrDefault(s.Id) + s.Count;
                        lists[where] = (t.Item1 + 1, t.Item2 + (a.Count == 0 ? 1 : 0), t.Item3);
                    }
                }
            });
            foreach (var (w, t) in lists.Where(x => x.Value.N >= 5)) GD.Print($"[Found] {w}: {t.N} pieces, {100 * t.Bare / t.N}% bare; {string.Join(", ", t.Things.OrderByDescending(x => x.Value).Take(7).Select(x => $"{x.Key} {x.Value}"))}");
            Check("the same piece always holds the same", same == all, $"{same} of {all}");
            Check("every piece has a list", missing == 0, $"{missing} without");

            var (b0, ox, oz) = await EnterFlats();
            async Task StandAt(FurnitureItem f) => await StandBy(b0, f);

            // the fullest kitchen in the house
            var pieces = b0.Searchable.Select(x => (x.Piece, Spot: Rooms.SpotOf(b0, x.Piece, x.Loot))).ToList();
            var (counter, spot) = pieces.Where(x => x.Piece.Kind == "counter").OrderByDescending(x => LootTables.Roll(x.Spot.List, x.Spot.Room, x.Spot.Key).Count).First();
            await StandAt(counter);
            Check("the prompt is over the kitchen", _prompt.Visible && _prompt.Text.Contains("kitchen"), _prompt.Text);
            await Picture(folder, "1_prompt");
            Key_(Key.R); await Frames(12);
            Check("R opens it, still looking", _pack.Visible && _pack.Showing == spot.Key && _pack.Looking);
            await Picture(folder, "2_looking");
            for (int i = 0; i < 200 && _pack.Looking; i++) await Tick(1);
            await Frames(3);
            var box = _stash.Open(spot);
            int had = box.Stacks.Sum(s => s.Count);
            Check("something is in it", had > 0, Inventory.Say(box.Stacks));
            await Mouse(_pack.Middle(box, 0)); await Picture(folder, "3_open");

            string first = box.Stacks[0].Id; int n0 = box.Stacks[0].Count;
            await Mouse(_pack.Middle(box, 0), MouseButton.Right, true); await Mouse(_mouseAt, MouseButton.Right);
            Check("a right click takes one", _stash.Pack.Count(first) == 1, $"{first} {_stash.Pack.Count(first)}");
            if (box.Stacks.Count > 0)
            {
                var s = box.Stacks[^1]; int i = box.Stacks.Count - 1, count = s.Count;
                int before = _stash.Pack.Count(s.Id);
                var from = _pack.Middle(box, i); var (w, h) = Inventory.Size(s);
                var to = _pack.Square(true, 5 + w / 2f, 1 + h / 2f);
                await Mouse(from); await Mouse(from, MouseButton.Left, true); await Mouse(from + new Vector2(20, 0)); await Mouse(to);
                await Picture(folder, "4_dragging");
                await Mouse(to, MouseButton.Left);
                Check("dragging puts it on that square", _stash.Pack.Stacks.Any(x => x.Id == s.Id && x.X == 5 && x.Y == 1) && _stash.Pack.Count(s.Id) == before + count, $"{s.Id} x{count}");
            }
            Key_(Key.Space); await Frames(4);
            Check("Space takes the rest", box.IsEmpty, Inventory.Say(_stash.Pack.Stacks));
            Check("nothing lost or made", _stash.Pack.Stacks.Sum(s => s.Count) == had, $"{_stash.Pack.Stacks.Sum(s => s.Count)} of {had}");
            await Picture(folder, "5_taken");
            Key_(Key.Escape); await Frames(4);
            Check("Escape shuts it, and only it", !_pack.Visible);
            Check("the prompt says empty", _prompt.Text.Contains("(empty)"), _prompt.Text);

            // until it's full
            int opened = 0;
            foreach (var (piece, sp) in pieces) { if (sp.Key == spot.Key) continue; opened++; _stash.SendAll(_stash.Open(sp), _stash.Pack); }
            Check("the backpack has an end", _stash.Pack.Weight <= Stash.PackHolds + 0.01f && _stash.Pack.Deep <= Stash.PackRows, $"{_stash.Pack.Weight:0.0} kg after {opened} pieces, {_stash.Pack.Stacks.Count} piles");
            int left = pieces.Sum(x => _stash.Open(x.Spot).Stacks.Sum(s => s.Count)), mine = _stash.Pack.Stacks.Sum(s => s.Count), rolled = pieces.Sum(x => LootTables.Roll(x.Spot.List, x.Spot.Room, x.Spot.Key).Sum(s => s.Count));
            Check("all that was in the house is still somewhere", left + mine == rolled, $"{left} left + {mine} in the backpack, {rolled} at first");
            var fridge = pieces.First(x => x.Piece.Kind == "fridge");
            await StandAt(fridge.Piece); Key_(Key.R); await Frames(12); for (int i = 0; i < 200 && _pack.Looking; i++) await Tick(1); await Frames(3);
            await Picture(folder, "6_full");

            // written down and read again
            _stash.Save();
            var again = new Stash(_tests + "stash.json");
            Check("it is all there after loading", again.Pack.Stacks.SequenceEqual(_stash.Pack.Stacks) && again.Opened == _stash.Opened && pieces.All(x => again.Open(x.Spot).Stacks.SequenceEqual(_stash.Open(x.Spot).Stacks)), $"{again.Opened} pieces, {again.Pack.Stacks.Count} piles");
            _pack.Hide();
            _you.Position = WorldOrigin.ToLocal(ox, _world.Height(ox, oz) + 0.2, oz); await Tick(40);
            Check("no prompt outside", !_prompt.Visible);
            GD.Print($"[Search] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[Search] " + e); }
        GetTree().Quit();
    }
    /// <summary>In by the street door of the nearest block of flats. Returns it, and the spot outside its door.</summary>
    private async Task<(Rooms.Inside In, double X, double Z)> EnterFlats()
    {
        var (px, _, pz) = WorldOrigin.ToWorld(_you!.GlobalPosition);
        var near = Rooms.Known.Values.Where(k => k.Shell.Style == "apartments").OrderBy(k => (k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)).First();
        var door = near.Shell.Entrances[0];
        double ox = near.X + door.Position.X + door.Out.X * 5, oz = near.Z + door.Position.Z + door.Out.Z * 5;
        _you.Position = WorldOrigin.ToLocal(ox, _world.Height(ox, oz) + 0.2, oz); _eye.Jump();
        for (int i = 0; i < 1200 && (_rooms.Busy || !_rooms.All.Any(r => r.Id == near.Shell.Id)); i++) await Tick(1);
        var b0 = _rooms.All.First(r => r.Id == near.Shell.Id);
        await WalkTo(b0.ToScene(door.Position - door.Out * 1.2f), 8);
        return (b0, ox, oz);
    }

    /// <summary>In front of a piece of furniture, looking at it, with the camera behind.</summary>
    private async Task StandBy(Rooms.Inside b0, FurnitureItem f)
    {
        var frame = b0.Model.Frame;
        var face = frame.AxisU * f.Facing.X + frame.AxisV * f.Facing.Y;
        var way = new Vector3(face.X, 0, face.Z).Normalized();
        float deep = MathF.Abs(f.Facing.Y) > 0.5f ? f.Max.Y - f.Min.Y : f.Max.X - f.Min.X;
        _you!.Position = b0.ToScene(frame.P((f.Min.X + f.Max.X) / 2, f.Floor + 0.05f, (f.Min.Y + f.Max.Y) / 2)) + way * (deep / 2 + 0.5f);
        _scripted = true; _aim = -way; _march = Vector3.Zero;
        for (int i = 0; i < 4 && _eye.Ahead.Dot(way) > -0.7f; i++) { _eye.Turn(1, 0); for (int n = 0; n < 90 && !_eye.Turned; n++) await Tick(1); }
        _eye.Jump(); await Tick(30);
    }

    private void Key_(Key k) { foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = down }); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private async Task Mouse(Vector2 at, MouseButton button = MouseButton.None, bool down = false, bool twice = false)
    {
        InputEventMouse e = button == MouseButton.None ? new InputEventMouseMotion() : new InputEventMouseButton { ButtonIndex = button, Pressed = down, DoubleClick = twice };
        e.Position = at; e.GlobalPosition = at;
        GetViewport().PushInput(e, true); await Frames(2);
    }

    private static readonly Vector2 _mouseAt = new(5, 5);
}
