using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Map;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// The dark tops of buildings that are cut open for the camera: without them a cut block is a hollow fence. One mesh of
/// footprints per map tile; the shader lays it just under the height where the walls are cut. Once buildings have insides,
/// the insides go here instead.
/// </summary>
public sealed partial class Caps : Node3D
{
    private readonly Dictionary<(int, int), Node3D> _tiles = new();
    private readonly Dictionary<(int, int), Task<Vector3[]>> _jobs = new();
    private readonly ShaderMaterial _dark = new();

    public bool Settled => _jobs.Count == 0 && _tiles.Count > 0;

    public override void _Ready()
    {
        Name = "Caps";
        _dark.Shader = GD.Load<Shader>("res://Game/Air/cap.gdshader");
    }

    public void Update(MapWorld world, double x, double z)
    {
        const double Reach = 150;
        var want = new HashSet<(int, int)>();
        foreach (double px in new[] { x - Reach, x + Reach })
            foreach (double pz in new[] { z - Reach, z + Reach })
                want.Add(((int)Math.Floor(px / MapTile.Size), (int)Math.Floor(pz / MapTile.Size)));
        foreach (var key in want.Where(k => !_tiles.ContainsKey(k) && !_jobs.ContainsKey(k)))
            _jobs[key] = Task.Run(() => Footprints(world, key.Item1, key.Item2));
        foreach (var (key, job) in _jobs.Where(j => j.Value.IsCompleted).ToList())
        {
            _jobs.Remove(key);
            var node = new Node3D();
            AddChild(node);
            WorldOrigin.Anchor(node, key.Item1 * (double)MapTile.Size, key.Item2 * (double)MapTile.Size);
            _tiles[key] = node;
            if (job.IsFaulted) { GD.PushError(job.Exception?.ToString() ?? "caps failed"); continue; }
            if (job.Result.Length == 0) continue;
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = job.Result;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            node.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = _dark, ExtraCullMargin = 400, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        foreach (var key in _tiles.Keys.Where(k => !want.Contains(k)).ToList()) { _tiles[key].QueueFree(); _tiles.Remove(key); }
    }

    /// <summary>Worker thread: triangles of every building standing on the ground; y is how high above the ground it begins.</summary>
    private static Vector3[] Footprints(MapWorld world, int tx, int tz)
    {
        var tile = world.Data.Tile(tx, tz);
        var ctx = new MapContext(world);
        var found = new List<Vector3>();
        var tris = new List<int>();
        foreach (var b in tile.Buildings)
        {
            if (b.Ghost || b.IsCanopy || b.MinHeight > 1.5f || b.Height < 2f) continue;
            ctx.Reset(tile.OriginX, tile.OriginZ, b.MinX, b.MinZ, b.MaxX, b.MaxZ, withPoints: false);
            bool drawn = true;
            foreach (var r in ctx.Buildings)
                if (ReferenceEquals(r.B, b)) { drawn = !MapMesher.BlocksRoad(ctx, r); break; }
            if (!drawn) continue;
            var xs = b.RX.SelectMany(r => r).ToArray();
            var zs = b.RZ.SelectMany(r => r).ToArray();
            if (b.Tris != null) foreach (ushort i in b.Tris) found.Add(new Vector3(xs[i], 0, zs[i]));
            else
            {
                tris.Clear();
                MapMesher.Triangulate(b.RX[0], b.RZ[0], tris);
                foreach (int i in tris) found.Add(new Vector3(b.RX[0][i], 0, b.RZ[0][i]));
            }
        }
        return found.ToArray();
    }
}
