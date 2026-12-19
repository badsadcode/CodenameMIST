using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BadBuilding.Interior;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--pieces: measures the furniture in every building nearby against the space Tecton gave it, then takes a picture of one
/// piece of each kind in the nearest flats, from its front.</summary>
public partial class Main
{
    private async Task PiecesTest(string folder)
    {
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var tally = new SortedDictionary<string, (int N, int Kept, float Over, string Worst)>();
            int buildings = 0;
            await Task.Run(() =>
            {
                foreach (var k in Rooms.Known.Values.ToList())
                {
                    var m = InteriorGenerator.Generate(k.Shell, out _);
                    if (m == null) continue;
                    buildings++;
                    var rooms = m.Rooms.ToDictionary(r => r.Id);
                    foreach (var f in m.Furniture)
                    {
                        var t = tally.GetValueOrDefault(f.Kind, (0, 0, 0f, ""));
                        t.Item1++;
                        var set = Furniture.Arrange(f, m.Frame, rooms.GetValueOrDefault(f.Room));
                        if (set == null) t.Item2++;
                        else foreach (var p in set)
                        {
                            var box = Furniture.Box(p.Model);
                            for (int i = 0; i < 8; i++)
                            {
                                var at = p.At * box.GetEndpoint(i);
                                var (u, v) = m.Frame.Local(new System.Numerics.Vector2(at.X, at.Z));
                                float over = MathF.Max(MathF.Max(f.Min.X - u, u - f.Max.X), MathF.Max(f.Min.Y - v, v - f.Max.Y));
                                if (over > t.Item3) { t.Item3 = over; t.Item4 = $"{p.Model} in {f.Max.X - f.Min.X:F2} x {f.Max.Y - f.Min.Y:F2}"; }
                            }
                        }
                        tally[f.Kind] = t;
                    }
                }
            });
            GD.Print($"[Pieces] {buildings} buildings");
            foreach (var (kind, t) in tally) GD.Print($"[Pieces] {kind}: {t.N}, Tecton's own shape kept {t.Kept}, sticks out at most {t.Over * 100:F0} cm{(t.Over > 0.03f ? " (" + t.Worst + ")" : "")}");

            var (px, _, pz) = WorldOrigin.ToWorld(_you.GlobalPosition);
            var near = Rooms.Known.Values.Where(k => k.Shell.Style == _args.GetValueOrDefault("style", "apartments")).OrderBy(k => (k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)).First();
            var door = near.Shell.Entrances.Concat(near.Shell.ShopDoors).First();
            double ox = near.X + door.Position.X + door.Out.X * 5, oz = near.Z + door.Position.Z + door.Out.Z * 5;
            _you.Position = WorldOrigin.ToLocal(ox, _world.Height(ox, oz) + 0.2, oz); _eye.Jump();
            for (int i = 0; i < 1200 && (_rooms.Busy || !_rooms.All.Any(r => r.Id == near.Shell.Id)); i++) await Tick(1);
            var b = _rooms.All.First(r => r.Id == near.Shell.Id);
            await WalkTo(b.ToScene(door.Position - door.Out * 1.2f), 8);
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            foreach (int style in new[] { 0, 1 })
            {
                _look.Style = style; _look.Zoom = 30; await Tick(40);
                int frames = 0; ulong t0 = Time.GetTicksMsec();
                while (Time.GetTicksMsec() - t0 < 3000) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); frames++; }
                GD.Print($"[Pieces] {(style == 0 ? "pixels" : "high fidelity")}, {b.Model.Furniture.Count} pieces in the building: {frames / 3} fps");
            }
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
            _look.Style = 0;
            if (Furniture.Off) { GetTree().Quit(); return; }
            _look.Zoom = 6; _you.TorchOn = false;
            foreach (var f in b.Model.Furniture.Where(f => Furniture.Arrange(f, b.Model.Frame, null) != null).GroupBy(f => f.Kind).Select(g => g.OrderBy(f => f.Id.Contains("/s1/") ? 0 : 1).First()))
            {
                var frame = b.Model.Frame;
                var face = frame.AxisU * f.Facing.X + frame.AxisV * f.Facing.Y;
                var way = new Vector3(face.X, 0, face.Z).Normalized();
                float deep = MathF.Abs(f.Facing.Y) > 0.5f ? f.Max.Y - f.Min.Y : f.Max.X - f.Min.X;
                var mid = b.ToScene(frame.P((f.Min.X + f.Max.X) / 2, f.Floor + 0.05f, (f.Min.Y + f.Max.Y) / 2));
                _you.Position = mid + way * (deep / 2 + 0.75f); _aim = -way;
                for (int i = 0; i < 4 && _eye.Ahead.Dot(way) > -0.7f; i++) { _eye.Turn(1, 0); for (int n = 0; n < 90 && !_eye.Turned; n++) await Tick(1); }
                _eye.Jump(); await Tick(45);
                await Picture(folder, "p_" + f.Kind);
            }
        }
        catch (Exception e) { GD.PushError("[Pieces] " + e); }
        GetTree().Quit();
    }
}
