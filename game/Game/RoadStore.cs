using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Mist;

/// <summary>
/// The street lines of the whole country, as OpenStreetMap has them, in one file: squares of about a kilometre, each with every way
/// that touches it, whole, and every point of those ways. Made by tools/read_osm.py and tools/pack_roads (which compiles this file
/// too); NewRoads takes from it what lies round a spot. Data: © OpenStreetMap contributors, ODbL.
/// </summary>
public sealed class RoadStore
{
    public const int Side = 1024;      // metres, in the world's own x and z
    public const string Mark = "MISTROADS1";

    public sealed class Way { public long Id; public int Tags; public long[] Nodes = []; }
    public readonly record struct Point(long Id, int Lat, int Lon, int Tags);

    private readonly string _file;
    private readonly string[] _tags;
    private readonly Dictionary<(int, int), (long At, int Length)> _index = new();

    /// <summary>Changes when the file does: goes into the names of what is kept from it.</summary>
    public string Version { get; }

    public RoadStore(string file)
    {
        _file = file;
        using var f = File.OpenRead(file);
        using var r = new BinaryReader(f);
        if (r.ReadString() != Mark) throw new InvalidDataException($"{file} is not a road store of this version");
        Version = r.ReadString();
        f.Position = r.ReadInt64();
        using var z = new BinaryReader(new BrotliStream(f, CompressionMode.Decompress), Encoding.UTF8);
        _tags = new string[z.ReadInt32()];
        for (int i = 0; i < _tags.Length; i++) _tags[i] = z.ReadString();
        int n = z.ReadInt32();
        for (int i = 0; i < n; i++) _index[(z.ReadInt32(), z.ReadInt32())] = (z.ReadInt64(), z.ReadInt32());
    }

    /// <summary>Everything that touches the squares which a rectangle touches, in the form Roadworks' import reads; null: nothing there.</summary>
    public string? Read(double x0, double z0, double x1, double z1)
    {
        var points = new SortedDictionary<long, Point>();
        var ways = new SortedDictionary<long, Way>();
        for (int tz = Tile(z0); tz <= Tile(z1); tz++)
            for (int tx = Tile(x0); tx <= Tile(x1); tx++)
                if (_index.TryGetValue((tx, tz), out var at)) Unpack(Blob(at), points, ways);
        if (ways.Count == 0) return null;
        var s = new StringBuilder("{\"elements\":[");
        bool first = true;
        void Open(string kind, long id) { if (!first) s.Append(','); first = false; s.Append("{\"type\":\"").Append(kind).Append("\",\"id\":").Append(id); }
        void Tags(int set)
        {
            if (_tags[set].Length == 0) return;
            s.Append(",\"tags\":{");
            bool one = false;
            foreach (string t in _tags[set].Split('\x1f'))
            {
                int e = t.IndexOf('=');
                s.Append(one ? ",\"" : "\"").Append(System.Text.Json.JsonEncodedText.Encode(t[..e])).Append("\":\"").Append(System.Text.Json.JsonEncodedText.Encode(t[(e + 1)..])).Append('"');
                one = true;
            }
            s.Append('}');
        }
        foreach (var p in points.Values)
        {
            Open("node", p.Id);
            s.Append(CultureInfo.InvariantCulture, $",\"lat\":{p.Lat / 1e7:F7},\"lon\":{p.Lon / 1e7:F7}");
            Tags(p.Tags); s.Append('}');
        }
        foreach (var w in ways.Values)
        {
            Open("way", w.Id);
            s.Append(",\"nodes\":[").AppendJoin(',', w.Nodes).Append(']');
            Tags(w.Tags); s.Append('}');
        }
        return s.Append("]}").ToString();
    }

    public static int Tile(double v) => (int)Math.Floor(v / Side);

    private byte[] Blob((long At, int Length) at)
    {
        using var f = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess);
        f.Position = at.At;
        var b = new byte[at.Length];
        f.ReadExactly(b);
        return b;
    }

    // ---- one square: points by rising number, each as the step from the one before, then the ways --------------------------

    public static byte[] Pack(IReadOnlyList<Point> points, IReadOnlyList<Way> ways)
    {
        using var to = new MemoryStream();
        using (var w = new BinaryWriter(new BrotliStream(to, CompressionLevel.SmallestSize)))
        {
            static long Fold(long v) => v << 1 ^ v >> 63;
            var index = new Dictionary<long, int>();
            w.Write7BitEncodedInt(points.Count);
            long id = 0; int lat = 0, lon = 0;
            foreach (var p in points)
            {
                index[p.Id] = index.Count;
                w.Write7BitEncodedInt64(p.Id - id); w.Write7BitEncodedInt64(Fold(p.Lat - lat)); w.Write7BitEncodedInt64(Fold(p.Lon - lon)); w.Write7BitEncodedInt(p.Tags);
                (id, lat, lon) = (p.Id, p.Lat, p.Lon);
            }
            w.Write7BitEncodedInt(ways.Count);
            id = 0;
            foreach (var y in ways)
            {
                w.Write7BitEncodedInt64(y.Id - id); id = y.Id;
                w.Write7BitEncodedInt(y.Tags); w.Write7BitEncodedInt(y.Nodes.Length);
                int last = 0;
                foreach (long n in y.Nodes) { int i = index[n]; w.Write7BitEncodedInt64(Fold(i - last)); last = i; }
            }
        }
        return to.ToArray();
    }

    private static void Unpack(byte[] blob, SortedDictionary<long, Point> points, SortedDictionary<long, Way> ways)
    {
        using var r = new BinaryReader(new BrotliStream(new MemoryStream(blob), CompressionMode.Decompress));
        static long Unfold(long v) => (long)((ulong)v >> 1) ^ -(v & 1);
        var ids = new long[r.Read7BitEncodedInt()];
        long id = 0; int lat = 0, lon = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = id += r.Read7BitEncodedInt64();
            lat += (int)Unfold(r.Read7BitEncodedInt64()); lon += (int)Unfold(r.Read7BitEncodedInt64());
            points[id] = new(id, lat, lon, r.Read7BitEncodedInt());
        }
        id = 0;
        for (int n = r.Read7BitEncodedInt(); n > 0; n--)
        {
            id += r.Read7BitEncodedInt64();
            var w = new Way { Id = id, Tags = r.Read7BitEncodedInt(), Nodes = new long[r.Read7BitEncodedInt()] };
            int at = 0;
            for (int i = 0; i < w.Nodes.Length; i++) w.Nodes[i] = ids[at += (int)Unfold(r.Read7BitEncodedInt64())];
            ways[id] = w;
        }
    }
}
