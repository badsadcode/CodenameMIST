using System;
using System.Runtime.CompilerServices;
using BalticDrive.Map;

namespace Mist;

/// <summary>
/// Levels the ground a building stands on. Tecton sets the floor on the highest corner of the outline; between the corners the land may be
/// higher still, and then a slope came up through the floor and shut the door (D78). So under a building the ground stays below its
/// floor, for a few steps round it no higher than its highest corner, and from there it rises again. Only ever lowered; roads
/// keep their height.
/// </summary>
public static class Plots
{
    /// <summary>For the test: the ground as it was.</summary>
    public static bool Off;
    /// <summary>How far below the highest corner it lies indoors; how far round a building it is level; and to where it matters (m).</summary>
    private const float Under = 0.15f, Level = 2.5f, Reach = 9;

    private static readonly ConditionalWeakTable<MapBuilding, StrongBox<float>> _high = new();
    [ThreadStatic] private static MapContext? _corner;

    /// <summary>The highest corner, on the land as it is (the adapter tells Tecton the same).</summary>
    private static float High(MapContext at, MapBuildingRef r)
    {
        if (_high.TryGetValue(r.B, out var known)) return known.Value;
        var c = _corner;
        if (c == null || c.World != at.World) _corner = c = new MapContext(at.World);
        float high = float.MinValue; var (x, z) = (r.B.RX[0], r.B.RZ[0]);
        for (int k = 0; k < x.Length; k++)
        {
            c.Reset(at.Ox + r.OffX + x[k], at.Oz + r.OffZ + z[k], 0, 0, 0, 0, withPoints: false);
            float g = c.Bare(0, 0), w = c.Water(0, 0);
            high = MathF.Max(high, float.IsNaN(w) || w < g ? g : w);
        }
        _high.AddOrUpdate(r.B, new StrongBox<float>(high));
        return high;
    }

    /// <summary>For the test: how much higher than the highest corner the land under a building gets (m), measured every 3 m.</summary>
    public static float Hump(MapWorld world, MapTile tile, MapBuilding b)
    {
        var c = new MapContext(world); c.Reset(tile.OriginX, tile.OriginZ, b.MinX, b.MinZ, b.MaxX, b.MaxZ, withPoints: false);
        float high = High(c, new MapBuildingRef { B = b }), most = float.MinValue;
        for (float x = b.MinX + 1; x < b.MaxX; x += 3) for (float z = b.MinZ + 1; z < b.MaxZ; z += 3) if (b.Contains(x, z)) most = MathF.Max(most, c.Bare(x, z) - high);
        return most;
    }

    /// <summary>For the test: within a building's walls, not in its courtyard.</summary>
    public static bool Indoors(MapWorld world, double x, double z)
    {
        foreach (var r in world.Point(x, z).Buildings) if (!r.B.IsCanopy && !r.B.Ghost) { Wall(r.B, -r.OffX, -r.OffZ, out bool inside); if (inside) return true; }
        return false;
    }

    /// <param name="road">How far it is to the nearest of Baltic Drive's roads (m).</param>
    public static float Ground(MapContext at, float lx, float lz, float h, float road)
    {
        if (Off) return h;
        float most = float.MaxValue;
        foreach (var r in at.Buildings)
        {
            var b = r.B;
            if (b.IsCanopy || b.Ghost) continue;
            float x = lx - r.OffX, z = lz - r.OffZ;
            if (x < b.MinX - Reach || x > b.MaxX + Reach || z < b.MinZ - Reach || z > b.MaxZ + Reach) continue;
            float away = Wall(b, x, z, out bool inside);
            if (!inside && away >= Reach) continue;
            float over = MathF.Max(0, away - Level), far = over / (Reach - Level);
            most = MathF.Min(most, High(at, r) + (inside ? -Under * MapContext.Smooth(0.1f, 0.8f, away) : over * 0.6f + far * far * far * far * 20));
        }
        if (h <= most) return h;
        return MapContext.Lerp(h, most, MapContext.Smooth(0.2f, 1.5f, MathF.Min(road, NewRoads.Gap(at.Ox + lx, at.Oz + lz))));
    }

    /// <summary>How far it is to the nearest wall, a courtyard's too; a courtyard isn't inside.</summary>
    private static float Wall(MapBuilding b, float x, float z, out bool inside)
    {
        float best = float.MaxValue; inside = false;
        for (int q = 0; q < b.RX.Length; q++)
        {
            var rx = b.RX[q]; var rz = b.RZ[q];
            for (int k = 0, j = rx.Length - 1; k < rx.Length; j = k++)
            {
                if ((rz[k] > z) != (rz[j] > z) && x < (rx[j] - rx[k]) * (z - rz[k]) / (rz[j] - rz[k]) + rx[k]) inside = !inside;
                float bx = rx[k] - rx[j], bz = rz[k] - rz[j], len = bx * bx + bz * bz;
                float u = len > 1e-6f ? Math.Clamp(((x - rx[j]) * bx + (z - rz[j]) * bz) / len, 0, 1) : 0, ex = x - rx[j] - bx * u, ez = z - rz[j] - bz * u;
                best = MathF.Min(best, ex * ex + ez * ez);
            }
        }
        return MathF.Sqrt(best);
    }
}
