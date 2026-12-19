using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BadBuilding.Interior;
using BalticDrive.Items;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--water: taps until they're dry, boiling, a real riverbank and a real well or pump, with the real key. Its own save file.</summary>
public partial class Main
{
    private async Task WaterTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Water] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            while (_you!.Frozen) await Tick(1);
            var you = _stash.You; var pack = _stash.Pack;
            async Task<string> G()
            {
                await Tick(15);
                Key_(Key.G); await Frames(3);
                for (int i = 0; i < 900 && _using != null; i++) await Tick(1);
                await Tick(15);
                return _signs.Said;
            }
            string Seen() => _prompt.Visible ? _prompt.Text.Replace("\n", " | ") : "";

            var (house, ox, oz) = await EnterFlats();
            var taps = house.Model.Furniture.Where(Rooms.HasTap).Select(f => (F: f, Key: Rooms.SpotOf(house, f, "").Key)).Select(t => (t.F, t.Key, Held: Stash.TapHeld(t.Key))).ToList();
            Check("some taps are dry, some not", taps.Any(t => t.Held == 0) && taps.Any(t => t.Held >= 4), string.Join(" ", taps.GroupBy(t => t.Held).OrderBy(g => g.Key).Select(g => $"{g.Count()}x{g.Key / 2f}")) + " bottles");

            // a good tap until it's dry
            var good = taps.Where(t => t.Held >= 4).OrderBy(t => t.F.Kind == "counter" ? 0 : 1).First();
            for (int i = 0; i < 4; i++) pack.Add("empty_bottle", 1);
            you.Water = 40;
            await StandBy(house, good.F); await Tick(20);
            Check("an unknown tap: try it", Seen().Contains("G  try the tap (4 empty)"), Seen());
            await Picture(folder, "1_tap");
            string said = await G();
            Check("a bottle is filled", pack.Count("water") == 1 && pack.Count("empty_bottle") == 3 && _stash.TapLeft(good.Key) == good.Held - 2, said);
            Check("now it's known", Seen().Contains("G  fill a bottle at the tap (3 empty)"), Seen());
            Key_(Key.G); await Tick(30); await Picture(folder, "2_filling");
            float far = 0; var back = _you.GlobalPosition;
            _march = -_aim; for (int i = 0; i < 80 && _using != null; i++) await Tick(1); _march = Vector3.Zero; far = _you.GlobalPosition.DistanceTo(back);
            Check("walking away stops it", _using == null && pack.Count("water") == 1 && _stash.TapLeft(good.Key) == good.Held - 2, $"after {far:0.0} m");
            await StandBy(house, good.F); await G();
            if (good.Held == 5) { Check("a trickle is for drinking", Seen().Contains("drink from the tap"), Seen()); float w = you.Water; await G(); Check("it's drunk", you.Water > w + 20, $"{w:0} to {you.Water:0}"); }
            Check("then it's dry", _stash.TapLeft(good.Key) == 0 && Seen().Contains("the tap is dry") && pack.Count("water") == 2, Seen());
            int now = pack.Count("water"); said = await G();
            Check("and gives no more", pack.Count("water") == now, said);
            var dry = taps.First(t => t.Held == 0);
            await StandBy(house, dry.F); said = await G();
            Check("a dry one coughs", said.Contains("coughs") && pack.Count("empty_bottle") == 2 && _stash.TapLeft(dry.Key) == 0, said);

            // the riverbank: the nearest open water with a bank you can stand on
            double sx = _start.X, sz = _start.Z, bx = 0, bz = 0, wx = 0, wz = 0; bool found = false;
            await Task.Run(() =>
            {
                var map = new MapWorld(new MapData(_args.GetValueOrDefault("map", System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "../../BalticDrive/map"))), "poland"));
                for (double r = 50; r < 4000 && !found; r += 25)
                    for (int i = 0; i < 48 && !found; i++)
                    {
                        double a = i * Math.Tau / 48, x = sx + Math.Cos(a) * r, z = sz + Math.Sin(a) * r;
                        float level = map.Water(x, z);
                        if (float.IsNaN(level)) continue;
                        for (double t = 1; t < 40; t += 0.5)       // back towards land
                        {
                            double lx = x - Math.Cos(a) * t, lz = z - Math.Sin(a) * t;
                            if (!float.IsNaN(map.Water(lx, lz)) && map.Water(lx, lz) > map.Height(lx, lz)) continue;
                            float up = map.Height(lx, lz) - level;
                            if (up < 1.2f && !map.InBuilding(lx, lz, 3)) { (bx, bz, wx, wz, found) = (lx, lz, x, z, true); }
                            break;
                        }
                    }
            });
            Check("there is a river or a lake to go to", found, $"{Math.Sqrt((bx - sx) * (bx - sx) + (bz - sz) * (bz - sz)):0} m from the start");
            async Task StandOutside(double x, double z, double tox, double toz)
            {
                Travel(x, z); while (_you.Frozen) await Tick(1);
                var way = new Vector3((float)(tox - x), 0, (float)(toz - z)).Normalized();
                _you.Position = WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.1, z); _aim = way; _march = Vector3.Zero; _eye.Jump(); await Tick(60);
            }
            await StandOutside(bx, bz, wx, wz);
            for (int i = 0; i < 60 && _waters.Now == null; i++) { _march = _aim * 0.4f; await Tick(4); }
            _march = Vector3.Zero; await Tick(15);
            Check("the water's edge is offered", Seen().Contains("G  fill a bottle at the water's edge"), $"{Seen()}; {_where.Text.Split('\n')[0]}");
            await Picture(folder, "3_river");
            said = await G();
            Check("river water in the bottle", pack.Count("dirty_water") == 1 && pack.Count("empty_bottle") == 1, said);
            await G(); Check("never runs out; no bottles left: drink", pack.Count("dirty_water") == 2 && (Seen().Contains("not boiled") || you.Water >= 95), Seen());
            you.Water = 50; you.Health = 90; await Tick(15); await G();
            Check("unboiled makes you ill", you.Water > 70 && you.Health is > 80 and < 84, $"water {you.Water:0}, health {you.Health:0}");

            // a well or pump from the map
            (double X, double Z, byte Kind)? well = null;
            await Task.Run(() =>
            {
                var map = new MapData(_args.GetValueOrDefault("map", System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "../../BalticDrive/map"))), "poland");
                int cx = (int)Math.Floor(sx / MapTile.Size), cz = (int)Math.Floor(sz / MapTile.Size);
                for (int r = 0; r < 12 && well == null; r++)
                    for (int tx = cx - r; tx <= cx + r; tx++)
                        for (int tz = cz - r; tz <= cz + r; tz++)
                        {
                            if (Math.Max(Math.Abs(tx - cx), Math.Abs(tz - cz)) != r || !map.HasTile(tx, tz)) continue;
                            var t = map.Tile(tx, tz);
                            for (int i = 0; i < t.PointKind.Length; i++)
                                if (t.PointKind[i] is MapPointKind.Well or MapPointKind.Pump or MapPointKind.Spring) well ??= (t.OriginX + t.PointX[i], t.OriginZ + t.PointZ[i], t.PointKind[i]);
                        }
            });
            if (well is not { } at) Check("a well within 12 squares", false);
            else
            {
                pack.Add("empty_bottle", 1); you.Water = 60;
                await StandOutside(at.X, at.Z + 1.3, at.X, at.Z);
                Check("a well or a pump is offered", Seen().Contains("G  fill a bottle at the"), $"{Seen()}; {_where.Text.Split('\n')[0]}");
                await Picture(folder, "4_well");
                int had = pack.Count("water"); said = await G(); Check("clean water", pack.Count("water") == had + 1, said);
            }

            // home to boil it
            Travel(_start.X, _start.Z); while (_you.Frozen) await Tick(1);
            (house, ox, oz) = await EnterFlats();
            var kitchen = house.Model.Furniture.First(f => f.Kind == "counter");
            await StandBy(house, kitchen); await Tick(20);
            Check("no fire, no boiling", !Seen().Contains("G  boil"), Seen());
            pack.Add("matches", 1); await Tick(20);
            Check("with matches", Seen().Contains("G  boil the river water"), Seen());
            int clean = pack.Count("water"), dirty = pack.Count("dirty_water");
            Key_(Key.G); await Tick(200); await Picture(folder, "5_boiling");
            for (int i = 0; i < 900 && _using != null; i++) await Tick(1);
            Check("boiled: clean, and the matches stay", pack.Count("water") == clean + 1 && pack.Count("dirty_water") == dirty - 1 && pack.Count("matches") == 1, _signs.Said);
            float health = you.Health; await G(); Check("the rest too", pack.Count("dirty_water") == 0);

            // too heavy, and remembered
            pack.Stacks.Clear(); pack.Add("empty_bottle", 1); while (pack.Add("beans", 1) > 0) { }
            string no = _stash.Fill(null, true); Check("a full backpack takes no water", no.StartsWith("Too heavy") || pack.Weight <= Stash.PackHolds && pack.Count("water") == 1, $"{no} {pack.Weight:0.0} kg");
            _stash.Save(); var again = new Stash(_tests + "stash.json");
            Check("dry taps stay dry after loading", again.TapLeft(good.Key) == 0 && again.TapLeft(dry.Key) == 0 && again.TapLeft("nobody's") == null);
            GD.Print($"[Water] {(wrong == 0 ? "all fine" : wrong + " WRONG")}");
        }
        catch (Exception e) { GD.PushError("[Water] " + e); }
        GetTree().Quit();
    }
}
