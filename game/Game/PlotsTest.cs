using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BadBuilding.Geometry;
using BalticDrive.World;
using Godot;
using NVec2 = System.Numerics.Vector2;

namespace Mist;

/// <summary>--plots=folder: at places on slopes and off them, does any ground come up through a floor or stand in front of a street
/// door? Measured on the solid ground itself, with a ray at every metre.</summary>
public partial class Main
{
    private async Task PlotsTest(string folder)
    {
        int wrong = 0, all = 0, was = 0;
        try
        {
            Plots.Off = _args.ContainsKey("before");
            while (_you!.Frozen) await Tick(1);
            var places = new (string Name, double Lat, double Lon)[] { ("start", 52.20917, 21.06282), ("siekierki", 52.2006, 21.0790), ("gdynia", 54.5078, 18.5370), ("zakopane", 49.2960, 19.9500), ("krakow", 50.0440, 19.9560), ("sandomierz", 50.6795, 21.7490) };
            // at each place the buildings with the biggest hump under them within a kilometre or so; and one asked for by its number
            var stops = new List<(string Name, double X, double Z)>();
            if (_args.TryGetValue("only", out var only)) places = places.Where(p => p.Name == only).ToArray();
            string find = _args.GetValueOrDefault("find", "c7ff29c1");
            foreach (var (name, lat, lon) in places)
            {
                var to = BalticDrive.Core.Projection.ToWorld(lat, lon); const double Size = BalticDrive.Map.MapTile.Size;
                int tx = (int)Math.Floor(to.X / Size), tz = (int)Math.Floor(to.Z / Size), round = name == "start" ? 4 : 0;
                stops.Add((name, to.X, to.Z));
                if (round > 0)
                    for (int i = -round; i <= round; i++) for (int j = -round; j <= round; j++)
                        if (_world.Data.HasTile(tx + i, tz + j) && _world.Data.Tile(tx + i, tz + j) is var near)
                            foreach (var b in near.Buildings)
                                if ($"{BalticDrive.Core.Hash.Of(tx + i, tz + j, b.IsPart && b.Group >= 0 ? b.Group : b.Index, 91):x8}" == find)
                                { GD.Print($"[Plots] {find} is in {_world.WhereAmI(near.OriginX + b.Cx, near.OriginZ + b.Cz)}, {b.Use}, hump {Plots.Hump(_world, near, b):0.00} m"); stops.Insert(0, (find, near.OriginX + b.Cx, near.OriginZ + b.Cz)); }
                if (!_world.Data.HasTile(tx, tz)) continue;
                var t = _world.Data.Tile(tx, tz);
                var worst = await Task.Run(() => t.Buildings.Where(b => !b.Ghost && !b.IsCanopy && (b.MaxX - b.MinX) * (b.MaxZ - b.MinZ) is > 300 and < 12000).Select(b => (B: b, Up: Plots.Hump(_world, t, b))).OrderByDescending(x => x.Up).Take(3).ToList());
                foreach (var (b, up) in worst.Where(x => x.Up > 0.3f).Take(2)) stops.Add(($"{name}, a hump of {up:0.0} m", t.OriginX + b.Cx, t.OriginZ + b.Cz));
            }
            foreach (var (name, x0, z0) in stops)
            {
                Travel(x0, z0);
                do await Tick(10); while (_you.Frozen || !_terrain.Settled || _terrain.PendingCollision > 0 || _content.Pending > 0);
                await Tick(30);
                var space = _you.GetWorld3D().DirectSpaceState; var here = _you.GlobalPosition;
                float? Solid(Vector3 at, uint of)
                {
                    using var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 12, at + Vector3.Down * 15, of);
                    var hit = space.IntersectRay(q); return hit.Count > 0 ? hit["position"].AsVector3().Y : null;
                }
                int houses = 0, rising = 0, shut = 0; float worst = 0; var said = new List<string>();
                foreach (var (id, k) in Rooms.Known)
                {
                    var o = WorldOrigin.ToLocal(k.X, 0, k.Z);
                    if (o.DistanceTo(here with { Y = 0 }) > 130 || !Rooms.Open.Contains(k.Shell.Style)) continue;
                    houses++;
                    float up = float.MinValue; int high = 0, spots = 0; string why = ""; var ring = k.Shell.Outer;
                    for (float x = ring.Min(p => p.X) + 0.5f; x < ring.Max(p => p.X); x++)
                        for (float z = ring.Min(p => p.Y) + 0.5f; z < ring.Max(p => p.Y); z++)
                            if (Polygon.Contains(ring, new NVec2(x, z)) && Plots.Indoors(_world, k.X + x, k.Z + z)      // (a courtyard is outdoors)
                                && Solid(o + new Vector3(x, k.Shell.Datum, z), Bodies.Ground) is { } g)
                            {
                                spots++; if (g > k.Shell.Datum + 0.02f) high++;
                                if (g - k.Shell.Datum > up) { up = g - k.Shell.Datum; why = $"old road {_world.RoadEdgeDistance(k.X + x, k.Z + z):0.0} m off, ours {NewRoads.Gap(k.X + x, k.Z + z):0.0}"; }
                            }
                    float door = float.MinValue;
                    foreach (var e in k.Shell.Entrances.Concat(k.Shell.ShopDoors))
                        foreach (float d in new[] { 0.3f, 1, 1.8f })
                            if (Solid(o + new Vector3(e.Position.X + e.Out.X * d, k.Shell.Datum, e.Position.Z + e.Out.Z * d), Bodies.Ground | Bodies.Roads) is { } g) door = MathF.Max(door, g - k.Shell.Datum);
                    if (up > 0.02f) rising++;
                    if (door > Feet.StepUp) shut++;
                    worst = MathF.Max(worst, MathF.Max(up, door));
                    if (up > 0.02f || door > Feet.StepUp || id == "bd:" + find) said.Add($"{id} {k.Shell.Style} ground {up:+0.00;-0.00} m over the floor ({high} of {spots} spots, highest with the {why}), at a door {door:+0.00;-0.00}");
                }
                if (name == find && _rooms != null)
                {
                    // in by the door, to the far rooms, and out again
                    for (int w = 0; w < 600 && !_rooms.All.Any(i => i.Id == "bd:" + find); w++)
                    {
                        if (w == 0 && Rooms.Known.TryGetValue("bd:" + find, out var k)) { var e = k.Shell.Entrances.Concat(k.Shell.ShopDoors).First(); double ex = k.X + e.Position.X + e.Out.X * 4, ez = k.Z + e.Position.Z + e.Out.Z * 4; _you.Position = WorldOrigin.ToLocal(ex, _world.Height(ex, ez) + 0.2, ez); _you.Velocity = Vector3.Zero; _eye.Jump(); }
                        await Tick(1);
                    }
                    if (_rooms.All.FirstOrDefault(i => i.Id == "bd:" + find) is { } shop)
                        foreach (var e in shop.Model.Entrances)
                        {
                            Vector3 At(float d) => shop.ToScene(e.Position + e.Out * d);
                            _you.Position = At(4) with { Y = Solid(At(4), Bodies.Ground | Bodies.Roads | Bodies.Interior) ?? 0 }; _you.Velocity = Vector3.Zero; _eye.Jump(); await Tick(10);
                            bool inn = await WalkTo(At(-2), 8) && _rooms.Here == shop; float stood = _you.GlobalPosition.Y - shop.Model.Floor; await Tick(30);
                            await Picture(folder, $"shop_{e.Id.Split('/')[^1]}");
                            bool back = await WalkTo(At(3), 8) && _rooms.Here != shop;
                            GD.Print($"[Plots] {(inn && back ? "ok   " : "WRONG")} {find}, door {e.Id.Split('/')[^1]}: in {inn}, stood {stood:+0.00;-0.00} m over the floor, out again {back}"); if (!(inn && back)) wrong++;
                        }
                    else { wrong++; GD.Print("[Plots] WRONG the shop never opened"); }
                }
                all += houses; was += rising; bool ok = houses > 0 && rising == 0 && shut == 0; if (!ok) wrong++;
                GD.Print($"[Plots] {(ok ? "ok   " : "WRONG")} {name}: {houses} houses, ground through the floor of {rising}, higher than a step at a door of {shut}, at most {worst:0.00} m{(said.Count > 0 ? "; " + string.Join("; ", said.Take(8)) : "")}");
            }
            GD.Print(wrong == 0 ? "[Plots] all fine" : $"[Plots] {wrong} WRONG");
        }
        catch (Exception e) { GD.PushError("[Plots] " + e); GD.Print("[Plots] WRONG it stopped halfway"); }
        GetTree().Quit();
    }
}
