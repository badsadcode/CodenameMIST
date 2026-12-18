# Codename MIST (MGŁA)

A separate game from Baltic Drive: top-down survival in a real-map Poland where Chernobyl went differently.
"MIST" and "MGŁA" are code names. If `HANDOFF.md` is present locally, read it first; it is private and stays out of git.

## Still Tom's to decide
The year it is set in, the engine, the number of players, the title. Ask; don't pick, and don't announce them in the devlog.

## The Death Log (`devlog/`)
- One static page, no build step. Pushing to `main` publishes it through `.github/workflows/devlog.yml`.
- The idea: a Polish stairwell wall. Entries are black-bordered notices, newest first; each ends with what "passed away" that day
  (an idea, a bug, a free evening). Jokes are about us and the fiction, never about the real victims of Chernobyl.
- Written for people who have never made a game: no jargon, no engine or file names.
- Be honest: a drawing is called a drawing, and nothing is claimed before it works. No invented quotes.
- `?air=green|mist|alarm` opens the page in one of its three looks.
- `img/share.png` is the picture shown when the link is shared: a 1200x630 capture of the top of the page.
