using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BalticDrive.Map;
using Godot;

namespace Mist;

/// <summary>
/// Pictures of the whole country for the map, made once from the same tiles the world is built from and kept in
/// user://atlas: sheets of 16 x 16 tiles at 64 m a pixel, and one overview at 256 m a pixel. Made again when the map changes.
/// </summary>
public sealed class Atlas
{
    public const int SheetTiles = 16, TilePixels = 32, SmallPixels = 8;
    /// <summary>The tiles that can hold Poland (the map's projection, 2048 m tiles).</summary>
    public const int X0 = -15 * SheetTiles, Z0 = 9 * SheetTiles, SheetsX = 27, SheetsZ = 25;
    private const int Version = 1;

    private readonly string _folder = ProjectSettings.GlobalizePath("user://atlas"), _mapFolder, _map;
    private int _done, _all;

    public float Progress => _all == 0 ? 0 : _done / (float)_all;
    public bool Ready { get; private set; }

    public Atlas(string mapFolder, string map) { _mapFolder = mapFolder; _map = map; }

    public string SheetPath(int sx, int sz) => Path.Combine(_folder, $"{sx}_{sz}.png");
    public string OverviewPath => Path.Combine(_folder, "overview.png");

    /// <summary>Makes the pictures if they aren't there. Takes a minute or two the first time; run it on a worker.</summary>
    public void Make()
    {
        var idx = new FileInfo(MapData.IndexPath(_mapFolder, _map));
        string stamp = $"{Version} {_map} {idx.Length} {idx.LastWriteTimeUtc.Ticks}", stampPath = Path.Combine(_folder, "stamp.txt");
        if (File.Exists(stampPath) && File.ReadAllText(stampPath) == stamp && File.Exists(OverviewPath)) { Ready = true; return; }
        Directory.CreateDirectory(_folder);
        foreach (var f in Directory.GetFiles(_folder, "*.png")) File.Delete(f);
        _all = SheetsX * SheetsZ;
        int wide = SheetsX * SheetTiles * SmallPixels, high = SheetsZ * SheetTiles * SmallPixels;
        var small = new byte[wide * high * 3];
        // each worker reads through its own MapData, emptied after every sheet: the country doesn't fit in memory
        var readers = new ConcurrentBag<MapData>();
        Parallel.For(0, _all, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount / 3) }, n =>
        {
            int sx = n % SheetsX, sz = n / SheetsX;
            if (!readers.TryTake(out var data)) data = new MapData(_mapFolder, _map);
            const int side = SheetTiles * TilePixels;
            byte[]? sheet = null;
            for (int j = 0; j < SheetTiles; j++)
                for (int i = 0; i < SheetTiles; i++)
                {
                    int tx = X0 + sx * SheetTiles + i, tz = Z0 + sz * SheetTiles + j;
                    if (!data.HasTile(tx, tz)) continue;
                    sheet ??= new byte[side * side * 4];
                    var (big, tiny) = Paint(data.Tile(tx, tz));
                    for (int y = 0; y < TilePixels; y++)
                        for (int x = 0; x < TilePixels; x++)
                        {
                            int from = (y * TilePixels + x) * 3, to = ((j * TilePixels + y) * side + i * TilePixels + x) * 4;
                            sheet[to] = big[from]; sheet[to + 1] = big[from + 1]; sheet[to + 2] = big[from + 2]; sheet[to + 3] = 255;
                        }
                    for (int y = 0; y < SmallPixels; y++)
                        Array.Copy(tiny, y * SmallPixels * 3, small, (((sz * SheetTiles + j) * SmallPixels + y) * wide + (sx * SheetTiles + i) * SmallPixels) * 3, SmallPixels * 3);
                }
            if (sheet != null) Image.CreateFromData(side, side, false, Image.Format.Rgba8, sheet).SavePng(SheetPath(sx, sz));
            data.Trim(1e12, 1e12, 0);
            readers.Add(data);
            Interlocked.Increment(ref _done);
        });
        foreach (var r in readers) r.Dispose();
        Image.CreateFromData(wide, high, false, Image.Format.Rgb8, small).SavePng(OverviewPath);
        File.WriteAllText(stampPath, stamp);
        Ready = true;
    }

    public static readonly (byte R, byte G, byte B)[] Land =
    {
        (66, 78, 54), (32, 60, 38), (98, 96, 62), (72, 92, 56), (40, 74, 98), (92, 84, 76), (92, 88, 84),   // open forest field meadow water homes paved
        (56, 72, 46), (48, 74, 68), (124, 112, 80), (66, 86, 50), (52, 84, 50), (62, 72, 58), (94, 86, 68),  // scrub wetland sand orchard park cemetery farmyard
    };

    /// <summary>One tile at 64 m and at 256 m a pixel.</summary>
    private static (byte[] Big, byte[] Tiny) Paint(MapTile tile)
    {
        const int sub = 4;      // looks at the land every 16 m and averages
        var sum = new float[TilePixels * TilePixels * 3];
        for (int y = 0; y < TilePixels * sub; y++)
            for (int x = 0; x < TilePixels * sub; x++)
            {
                int step = MapTile.LandRes / (TilePixels * sub);
                byte cls = tile.Land[(y * step + step / 2) * MapTile.LandRes + x * step + step / 2];
                var c = Land[cls < Land.Length ? cls : 0];
                int o = (y / sub * TilePixels + x / sub) * 3;
                sum[o] += c.R; sum[o + 1] += c.G; sum[o + 2] += c.B;
            }
        var built = new float[TilePixels * TilePixels];
        const float cell = MapTile.Size / TilePixels;
        foreach (var b in tile.Buildings)
        {
            int x = Math.Clamp((int)(b.Cx / cell), 0, TilePixels - 1), y = Math.Clamp((int)(b.Cz / cell), 0, TilePixels - 1);
            built[y * TilePixels + x] += (b.MaxX - b.MinX) * (b.MaxZ - b.MinZ) / (cell * cell);
        }
        var big = new byte[sum.Length];
        for (int i = 0; i < built.Length; i++)
        {
            float k = MathF.Min(0.8f, built[i] * 2.2f);
            big[i * 3] = (byte)Mathf.Lerp(sum[i * 3] / (sub * sub), 176, k);
            big[i * 3 + 1] = (byte)Mathf.Lerp(sum[i * 3 + 1] / (sub * sub), 160, k);
            big[i * 3 + 2] = (byte)Mathf.Lerp(sum[i * 3 + 2] / (sub * sub), 138, k);
        }
        var tiny = new byte[SmallPixels * SmallPixels * 3];
        const int few = TilePixels / SmallPixels;
        for (int y = 0; y < SmallPixels; y++)
            for (int x = 0; x < SmallPixels; x++)
                for (int c = 0; c < 3; c++)
                {
                    int t = 0;
                    for (int v = 0; v < few; v++) for (int u = 0; u < few; u++) t += big[((y * few + v) * TilePixels + x * few + u) * 3 + c];
                    tiny[(y * SmallPixels + x) * 3 + c] = (byte)(t / (few * few));
                }
        foreach (var r in tile.Roads.Where(r => !r.IsRail && !r.IsTram && r.Cls <= RoadClass.Secondary).OrderByDescending(r => r.Cls))
        {
            var ink = r.Cls <= RoadClass.Trunk ? ((byte)226, (byte)142, (byte)62) : r.Cls == RoadClass.Primary ? ((byte)214, (byte)190, (byte)112) : ((byte)158, (byte)150, (byte)122);
            for (int k = 0; k + 1 < r.X.Length; k++)
            {
                Line(big, TilePixels, r.X[k], r.Z[k], r.X[k + 1], r.Z[k + 1], ink);
                if (r.Cls <= RoadClass.Trunk) Line(tiny, SmallPixels, r.X[k], r.Z[k], r.X[k + 1], r.Z[k + 1], ((byte)190, (byte)122, (byte)60));
            }
        }
        return (big, tiny);
    }

    /// <summary>A one-pixel line in tile metres on a square picture of the tile.</summary>
    public static void Line(byte[] px, int side, float x0, float z0, float x1, float z1, (byte R, byte G, byte B) c)
    {
        float k = side / MapTile.Size;
        x0 *= k; z0 *= k; x1 *= k; z1 *= k;
        int steps = (int)MathF.Ceiling(MathF.Max(MathF.Abs(x1 - x0), MathF.Abs(z1 - z0))) + 1;
        for (int s = 0; s <= steps; s++)
        {
            int x = (int)MathF.Floor(x0 + (x1 - x0) * s / steps), y = (int)MathF.Floor(z0 + (z1 - z0) * s / steps);
            if ((uint)x >= side || (uint)y >= side) continue;
            int o = (y * side + x) * 3;
            px[o] = c.R; px[o + 1] = c.G; px[o + 2] = c.B;
        }
    }
}
