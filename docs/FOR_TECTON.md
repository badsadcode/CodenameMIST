# For Tecton

Found while walking into its buildings from MGŁA. Tecton isn't changed from here; `tools/borrow.py` can mend our own copy meanwhile.

Nothing open.

## Mended in `5d7b283` (BadBuilding D71): openings shrank on walls that run "against" the map's axes

`Interior/Shell.cs`, `Shell.OpeningsOf`: an opening's two ends are taken from the corners `(min.X, min.Z)` and `(max.X, max.Z)` of
its quad's box. Those are the quad's corners only where x and z grow together along the wall. Where they run against each other
(`Dir.X * Dir.Y < 0`: two of the four walls of every turned rectangle) the width comes out too small, by
|cos² - sin²| of the wall's angle: half at 30°, nothing at 45°, where the opening is dropped.

The same 30 x 16 m warehouse, turned (windows read back by `Shell.Of`):

| turned | as it is | mended |
|---|---|---|
| 0° | 43 windows, 1.70 m | 43 windows, 1.70 m |
| 30° | 43 windows, 0.85 to 1.70 m | 43 windows, 1.70 m |
| 45° | 27 windows | 43 windows, 1.70 m |

Doors too: in Warsaw we found warehouses with a street door and no opening behind it, and churches and garages whose opening was 24
to 30 cm wide. Baltic Drive's older copy of BadBuilding has the same line.

The mend:

```csharp
bool against = best.Dir.X * best.Dir.Y < 0;
float ta = Vector2.Dot(new Vector2(min.X, against ? max.Z : min.Z) - best.A, best.Dir),
      tb = Vector2.Dot(new Vector2(max.X, against ? min.Z : max.Z) - best.A, best.Dir);
```

A test worth having: one footprint turned through 90° in steps must give the same openings at every step.

Tried on a scratch copy of `6eac8cb` with its own tests: 347 of 348 pass. The one that fails is the golden file, as it should: 24 of
its buildings change, only inside (no facade does). It wants accepting on purpose.
