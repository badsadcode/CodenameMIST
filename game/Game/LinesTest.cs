using System;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--lines: the same views with each kind of outline, outside by night and at dusk and in a flat, and what each costs.</summary>
public partial class Main
{
    private async Task LinesTest(string folder)
    {
        try
        {
            while (_you!.Frozen) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var names = new[] { "dark", "light", "peltola" };
            async Task Each(string view)
            {
                for (int i = 0; i < names.Length; i++) { _look.Lines = i; await Tick(4); await Picture(folder, $"{view}_{names[i]}"); }
                _look.Lines = 0;
            }
            _aim = new Vector3(0.6f, 0, -0.8f); _eye.Turn(1, 0); await Tick(100);
            await Each("night");
            _look.Darkness = 0.15f; _you.TorchOn = false; await Tick(5); await Each("dusk");
            _look.Pixels = 240; await Tick(5); await Each("dusk240"); _look.Pixels = 360;
            _look.Darkness = 0.8f; _you.TorchOn = true;

            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            for (int round = 0; round < 2; round++)
                for (int i = 0; i < names.Length; i++)
                {
                    _look.Lines = i; await Tick(20);
                    int frames = 0; ulong t0 = Time.GetTicksMsec();
                    while (Time.GetTicksMsec() - t0 < 2500) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); frames++; }
                    GD.Print($"[Lines] {names[i]}: {frames / 2.5:F0} fps");
                }
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);

            var (px, _, pz) = WorldOrigin.ToWorld(_you.GlobalPosition);
            var near = Rooms.Known.Values.Where(k => k.Shell.Style is "apartments" or "prl_block").OrderBy(k => (k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)).Skip(1).First();
            var door = near.Shell.Entrances[0];
            double ox = near.X + door.Position.X + door.Out.X * 4.5, oz = near.Z + door.Position.Z + door.Out.Z * 4.5;
            _you.Position = WorldOrigin.ToLocal(ox, _world.Height(ox, oz) + 0.2, oz); _eye.Jump();
            for (int i = 0; i < 1200 && (_rooms.Busy || !_rooms.All.Any(r => r.Id == near.Shell.Id)); i++) await Tick(1);
            var b = _rooms.All.First(r => r.Id == near.Shell.Id);
            await WalkTo(b.ToScene(door.Position - door.Out * 1.2f), 8);
            var room = b.Model.Rooms.Where(r => r.Kind == "living").OrderByDescending(r => r.Area).First();
            _you.Position = new Vector3(room.Centre.X + b.Node.Position.X, room.Floor + 0.05f, room.Centre.Z + b.Node.Position.Z); _eye.Jump();
            await Tick(60);
            await Each("room");
        }
        catch (Exception e) { GD.PushError("[Lines] " + e); }
        GetTree().Quit();
    }
}
