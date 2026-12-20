// The roads of the whole map, for Roadworks: second half. Packs what tools/read_osm.py wrote into the game's file.
//
//     dotnet run -c Release --project tools/pack_roads -- roads.txt map/poland.roads
//
// One thing is settled here because it needs a way's surroundings along its whole length, and the game only looks at small squares:
// whether the other half of a divided road runs on its left. Then there is no pavement on that side (Roadworks' OsmImport.HasTwin).
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Mist;
using Roadworks.Geometry;
using Roadworks.Osm;

var watch = Stopwatch.StartNew();
var tagSets = new Dictionary<string, int> { [""] = 0 };
int SetOf(string tags) { if (!tagSets.TryGetValue(tags, out int i)) tagSets[tags] = i = tagSets.Count; return i; }
var ways = new List<RoadStore.Way>();
var texts = new List<string>();
var points = new Dictionary<long, (RoadStore.Point Point, P2 At)>();
using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
foreach (string line in File.ReadLines(args[0]))
{
    hash.AppendData(Encoding.UTF8.GetBytes(line));
    var c = line.Split('\t');
    if (c[0] == "w") { ways.Add(new() { Id = long.Parse(c[1]), Nodes = c[3].Split(' ').Select(long.Parse).ToArray() }); texts.Add(c[2]); }
    else { var (id, lat, lon) = (long.Parse(c[1]), int.Parse(c[2]), int.Parse(c[3])); points[id] = (new(id, lat, lon, SetOf(c[4])), Projection.Baltic.ToMetres(lat / 1e7, lon / 1e7)); }
}
Console.WriteLine($"{ways.Count} ways, {points.Count} points, {watch.Elapsed.TotalSeconds:F0} s");

// points a border extract left out
foreach (var w in ways) if (w.Nodes.Any(n => !points.ContainsKey(n))) w.Nodes = w.Nodes.Where(points.ContainsKey).ToArray();

var tags = new List<Dictionary<string, string>>();
for (int i = 0; i < texts.Count; i++)
{
    var parts = texts[i].Split('\x1f', StringSplitOptions.RemoveEmptyEntries);
    var t = new Dictionary<string, string>();
    foreach (var p in parts) t[p[..p.IndexOf('=')]] = p[(p.IndexOf('=') + 1)..];
    tags.Add(t);
    if (t.Count < parts.Length) texts[i] = string.Join('\x1f', t.Select(x => $"{x.Key}={x.Value}"));      // said twice: the last one counts
}
string Class(int i) => tags[i].GetValueOrDefault("highway", "").Replace("_link", "");
int OneWay(int i)
{
    var t = tags[i]; string o = t.GetValueOrDefault("oneway", "");
    return o is "yes" or "true" or "1" || t.GetValueOrDefault("junction", "") is "roundabout" or "circular" || t.GetValueOrDefault("highway", "") == "motorway" ? 1 : o == "-1" ? -1 : 0;
}
const double Cell = 64;
var near = new Dictionary<(int, int), List<(int Way, int Segment)>>();
for (int i = 0; i < ways.Count; i++)
{
    if (Class(i) is not ("motorway" or "trunk" or "primary" or "secondary" or "tertiary") || OneWay(i) == 0 || tags[i].GetValueOrDefault("junction", "") is "roundabout" or "circular") continue;
    for (int k = 0; k + 1 < ways[i].Nodes.Length; k++)
    {
        var (a, b) = (points[ways[i].Nodes[k]].At, points[ways[i].Nodes[k + 1]].At);
        int steps = (int)(P2.Distance(a, b) / (Cell / 2)) + 1;
        for (int s = 0; s <= steps; s++)
        {
            var p = P2.Lerp(a, b, (double)s / steps);
            var key = ((int)Math.Floor(p.X / Cell), (int)Math.Floor(p.Z / Cell));
            if (!near.TryGetValue(key, out var l)) near[key] = l = [];
            if (l.Count == 0 || l[^1] != (i, k)) l.Add((i, k));
        }
    }
}
int twins = 0;
for (int i = 0; i < ways.Count; i++)
{
    var n = ways[i].Nodes;
    if (Class(i) is "motorway" or "trunk" or "primary" or "secondary" or "tertiary" && OneWay(i) > 0 && n.Length > 1 && Twin(i))
    {
        tags[i]["sidewalk:left"] = "no";
        texts[i] = string.Join('\x1f', tags[i].Select(t => $"{t.Key}={t.Value}"));
        twins++;
    }
    ways[i].Tags = SetOf(texts[i]);
}
bool Twin(int i)
{
    var n = ways[i].Nodes;
    int m = (n.Length - 1) / 2;
    P2 a = points[n[m]].At, b = points[n[Math.Min(m + 1, n.Length - 1)]].At;
    P2 p = P2.Lerp(a, b, 0.5), d = (b - a).Unit();
    for (int cx = (int)Math.Floor(p.X / Cell) - 1; cx <= (int)Math.Floor(p.X / Cell) + 1; cx++)
        for (int cz = (int)Math.Floor(p.Z / Cell) - 1; cz <= (int)Math.Floor(p.Z / Cell) + 1; cz++)
            if (near.TryGetValue((cx, cz), out var l))
                foreach (var (o, k) in l)
                {
                    if (o == i || Class(o) != Class(i)) continue;
                    P2 c = points[ways[o].Nodes[k]].At, e = points[ways[o].Nodes[k + 1]].At;
                    if (P2.Dot(d, (e - c).Unit()) > -0.85) continue;
                    double far = p.ToSegment(c, e, out double t);
                    if (far is > 4 and < 35 && P2.Cross(d, P2.Lerp(c, e, t) - p) < 0) return true;
                }
    return false;
}
Console.WriteLine($"{twins} halves of divided roads, {tagSets.Count} different sets of tags, {watch.Elapsed.TotalSeconds:F0} s");

var tiles = new Dictionary<(int, int), List<int>>();
for (int i = 0; i < ways.Count; i++)
{
    var line = ways[i].Nodes.Select(n => points[n].At).ToList();
    if (line.Count < 2) continue;
    var mine = new HashSet<(int, int)>();
    for (int k = 0; k + 1 < line.Count; k++)
        for (int tx = RoadStore.Tile(Math.Min(line[k].X, line[k + 1].X)); tx <= RoadStore.Tile(Math.Max(line[k].X, line[k + 1].X)); tx++)
            for (int tz = RoadStore.Tile(Math.Min(line[k].Z, line[k + 1].Z)); tz <= RoadStore.Tile(Math.Max(line[k].Z, line[k + 1].Z)); tz++) mine.Add((tx, tz));
    // a car park's or square's ring also belongs to the squares inside it
    if (line[0].Equals(line[^1]))
        for (int tx = mine.Min(t => t.Item1); tx <= mine.Max(t => t.Item1); tx++) for (int tz = mine.Min(t => t.Item2); tz <= mine.Max(t => t.Item2); tz++) mine.Add((tx, tz));
    foreach (var t in mine) { if (!tiles.TryGetValue(t, out var l)) tiles[t] = l = []; l.Add(i); }
}
var keys = tiles.Keys.OrderBy(k => k.Item2).ThenBy(k => k.Item1).ToArray();
var blobs = new byte[keys.Length][];
Parallel.For(0, keys.Length, i =>
{
    var its = tiles[keys[i]].Select(w => ways[w]).OrderBy(w => w.Id).ToList();
    blobs[i] = RoadStore.Pack(its.SelectMany(w => w.Nodes).Distinct().Order().Select(n => points[n].Point).ToList(), its);
});
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1]))!);
using (var f = File.Create(args[1]))
using (var w = new BinaryWriter(f))
{
    w.Write(RoadStore.Mark); w.Write(Convert.ToHexString(hash.GetHashAndReset())[..12]);
    long hole = f.Position; w.Write(0L);
    var at = new long[keys.Length];
    for (int i = 0; i < keys.Length; i++) { at[i] = f.Position; w.Write(blobs[i]); }
    long index = f.Position;
    using (var z = new BinaryWriter(new BrotliStream(f, CompressionLevel.Optimal, true), Encoding.UTF8))
    {
        z.Write(tagSets.Count); foreach (string t in tagSets.OrderBy(t => t.Value).Select(t => t.Key)) z.Write(t);
        z.Write(keys.Length); for (int i = 0; i < keys.Length; i++) { z.Write(keys[i].Item1); z.Write(keys[i].Item2); z.Write(at[i]); z.Write(blobs[i].Length); }
    }
    f.Position = hole; w.Write(index);
}
Console.WriteLine($"{keys.Length} squares, {new FileInfo(args[1]).Length / 1e6:F0} MB, {watch.Elapsed.TotalSeconds:F0} s");
