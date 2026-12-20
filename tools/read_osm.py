"""The roads of the whole map, for Roadworks: first half. Reads the big OpenStreetMap file and writes what our roads need as
plain text; tools/pack_roads makes the game's file from it.

    python tools/read_osm.py poland.osm.pbf roads.txt

A line each: "w id tags nodes" and "n id lat lon tags". Needs pyosmium. Data: (c) OpenStreetMap contributors, ODbL."""
import sys
import osmium

source, target = sys.argv[1:3]
CLASSES = {"motorway", "trunk", "primary", "secondary", "tertiary", "unclassified", "residential", "living_street", "service", "pedestrian", "track"}
# what Roadworks' import asks for (lib/Roadworks, Osm/OsmImport.cs): anything else is left behind
WAY_TAGS = ("highway", "service", "access", "area", "layer", "tunnel", "bridge", "amenity", "parking", "place", "surface", "junction", "oneway",
            "lanes", "lanes:forward", "lanes:backward", "width", "width:carriageway", "maxspeed", "source:maxspeed", "zone:traffic",
            "sidewalk", "sidewalk:left", "sidewalk:right", "sidewalk:both", "cycleway", "cycleway:left", "cycleway:right", "cycleway:both",
            "lane_markings", "railway", "gauge")
NODE_TAGS = ("highway", "crossing", "crossing:markings")


def wanted(t):
    kind = t.get("highway", "")
    if kind.replace("_link", "") in CLASSES:
        return t.get("access") != "no" or t.get("area") == "yes"
    return kind == "footway" and t.get("area") == "yes" or t.get("amenity") == "parking" or t.get("place") == "square" or t.get("railway") == "tram"


def text(t, names):
    return "\x1f".join(f"{k}={t[k]}".replace("\t", " ").replace("\n", " ") for k in names if k in t)


def area(t):
    return t.get("amenity") == "parking" or t.get("place") == "square" or t.get("highway") in ("pedestrian", "footway") and t.get("type") == "multipolygon"


def rings(lines):
    """Joins the pieces of outlines into closed rings."""
    left = [list(l) for l in lines if len(l) > 1]
    while left:
        ring = left.pop()
        while ring[0] != ring[-1]:
            for i, l in enumerate(left):
                if l[0] == ring[-1] or l[-1] == ring[-1]:
                    left.pop(i)
                    ring += (l if l[0] == ring[-1] else l[::-1])[1:]
                    break
            else:
                break
        if ring[0] == ring[-1] and len(ring) > 3:
            yield ring


# squares and car parks drawn as compound shapes: their outer outlines count as ways of their own (holes are paved over)
shapes, members = [], {}
for r in osmium.FileProcessor(source, osmium.osm.RELATION):
    if r.tags.get("type") == "multipolygon" and area(r.tags):
        outer = [m.ref for m in r.members if m.type == "w" and m.role != "inner"]
        tags = text({**dict(r.tags), "area": "yes"} if r.tags.get("highway") else r.tags, WAY_TAGS)
        shapes.append((r.id, tags, outer))
        members.update(dict.fromkeys(outer))
print(len(shapes), "compound squares and car parks", flush=True)

used = set()
with open(target, "w", encoding="utf8", newline="\n") as out:
    ways = 0
    for w in osmium.FileProcessor(source, osmium.osm.WAY):
        if w.id in members:
            members[w.id] = [n.ref for n in w.nodes]
        if wanted(w.tags):
            ids = [n.ref for n in w.nodes]
            used.update(ids)
            out.write(f"w\t{w.id}\t{text(w.tags, WAY_TAGS)}\t{' '.join(map(str, ids))}\n")
            ways += 1
    for number, tags, outer in shapes:
        for i, ring in enumerate(rings(members[m] for m in outer if members.get(m))):
            used.update(ring)
            # numbers no way has: a relation's, out of the ways' reach, and which of its rings
            out.write(f"w\t{10**14 + number * 1000 + i}\t{tags}\t{' '.join(map(str, ring))}\n")
    print(ways, "ways,", len(used), "points", flush=True)
    for n in osmium.FileProcessor(source, osmium.osm.NODE):
        if n.id in used:
            t = text(n.tags, NODE_TAGS) if len(n.tags) and n.tags.get("highway") == "crossing" else ""
            out.write(f"n\t{n.id}\t{round(n.location.lat * 1e7)}\t{round(n.location.lon * 1e7)}\t{t}\n")
print("done")
