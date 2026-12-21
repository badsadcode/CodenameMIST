using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BalticDrive.Items;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>--sounds=folder: every made sound as a file to listen to, and what is heard where, measured from a recording of what
/// would have come out of the loudspeakers (nothing does).</summary>
public partial class Main
{
    private async Task SoundsTest(string folder)
    {
        int wrong = 0;
        void Check(string what, bool ok, string more = "") { if (!ok) wrong++; GD.Print($"[Sounds] {(ok ? "ok   " : "WRONG")} {what}{(more == "" ? "" : ": " + more)}"); }
        try
        {
            Directory.CreateDirectory(folder);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await SoundShelf.Ready;
            while (_you!.Frozen) await Tick(1);

            // ---- each by itself
            var odd = new List<string>();
            for (int k = 0; k < SoundMaker.All.Length; k++)
            {
                var (name, takes, peak, loop, _) = SoundMaker.All[k];
                for (int t = 0; t < takes; t++)
                {
                    var x = SoundMaker.Make(k, t);
                    float most = x.Max(MathF.Abs), step = MathF.Abs(x[0] - x[^1]);
                    double strong = Math.Sqrt(x.Average(v => (double)v * v));
                    if (x.Any(v => !float.IsFinite(v)) || MathF.Abs(most - peak) > 0.01f || strong < 0.005 || step > (loop ? 0.25f : 0.02f)) odd.Add($"{name} {t} (peak {most:F2}, strength {strong:F3}, seam {step:F2})");
                    WriteWav($"{folder}/{name}_{t + 1}.wav", x);
                }
            }
            Check($"{SoundMaker.All.Length} sounds in {SoundMaker.All.Sum(s => s.Takes)} takes are whole", odd.Count == 0, string.Join("; ", odd));

            // ---- what comes out
            var tape = new AudioEffectRecord { Format = AudioStreamWav.FormatEnum.Format16Bits };
            AudioServer.AddBusEffect(0, tape);      // (after the volume, before the silence of tests)
            async Task<(float Left, float Right, float Bright)> Hear(string? keep, int ticks, Action? go = null)
            {
                tape.SetRecordingActive(true); go?.Invoke(); await Tick(ticks);
                var got = tape.GetRecording(); tape.SetRecordingActive(false);
                if (got == null) return (0, 0, 0);
                if (keep != null) got.SaveToWav($"{folder}/_{keep}.wav");
                var d = got.Data; double l = 0, r = 0, all = 0, high = 0; short was = 0; int n = d.Length / 4;
                for (int i = 0; i < n; i++)
                {
                    short a = BitConverter.ToInt16(d, i * 4), b = BitConverter.ToInt16(d, i * 4 + 2);
                    l += (double)a * a; r += (double)b * b; all += (double)a * a; high += (double)(a - was) * (a - was); was = a;
                }
                return ((float)Math.Sqrt(l / Math.Max(1, n)) / 32768, (float)Math.Sqrt(r / Math.Max(1, n)) / 32768, (float)Math.Sqrt(high / Math.Max(1, all)));
            }
            Vector3 Ground(Vector3 p) { var (x, _, z) = WorldOrigin.ToWorld(p); return WorldOrigin.ToLocal(x, _world.Height(x, z) + 0.05, z); }
            string Off(float a) => $"{(a <= 0 ? -99 : Mathf.LinearToDb(a)):0} dB";
            _march = Vector3.Zero; _aim = _eye.Ahead; await Tick(60);
            var here = _you.GlobalPosition;

            // a clear way to one side, and a wall
            var space = _you.GetWorld3D().DirectSpaceState;
            float Clear(Vector3 way) { using var q = PhysicsRayQueryParameters3D.Create(here + Vector3.Up * 1.6f, here + way * 40 + Vector3.Up * 1.6f, Bodies.Buildings); var hit = space.IntersectRay(q); return hit.Count > 0 ? hit["position"].AsVector3().DistanceTo(here + Vector3.Up * 1.6f) : 40; }
            var turns = Enumerable.Range(0, 72).Select(k => new Vector3(MathF.Cos(k * MathF.Tau / 72), 0, MathF.Sin(k * MathF.Tau / 72))).ToList();
            var walled = turns.Where(w => !_horde.SeeThrough(here + w * Clear(w))).MinBy(Clear); float wall = Clear(walled);

            Infected? one = null;
            async Task<(float Left, float Right, float Bright)> Groan(string keep, Vector3 at, string what = "chase")
            {
                one = _horde.Put("sound 1", Ground(at)); one.Face(-(at - here)); one.ProcessMode = ProcessModeEnum.Disabled;
                await Tick(4);
                var heard = await Hear(keep, 130, () => { for (int k = 0; k < 1; k++) _sounds.TestSay(one, what); });
                one.QueueFree(); _horde.Jump(); _sounds.Jump(); await Tick(20);
                return heard;
            }
            _look.Mist = 2; _sounds.Still = true; SoundShelf.Same = true; await Tick(40);
            var quiet = await Hear("nothing", 60);
            Check("nobody there: next to nothing", quiet.Left < 0.004f && quiet.Right < 0.004f, $"{Off(quiet.Left)}, {Off(quiet.Right)}");
            float side = MathF.Min(6, Clear(_eye.Right) - 1), other = MathF.Min(6, Clear(-_eye.Right) - 1);
            var right = await Groan("on_the_right", here + _eye.Right * side); var left = await Groan("on_the_left", here - _eye.Right * other);
            Check("somebody right of you is heard on the right", right.Right > right.Left * 1.3f && right.Right > 0.004f, $"{side:0} m off, left {Off(right.Left)}, right {Off(right.Right)}");
            Check("and on the left, on the left", left.Left > left.Right * 1.3f, $"{other:0} m off, left {Off(left.Left)}, right {Off(left.Right)}");
            var open = turns.MaxBy(Clear); float to = wall + 2.5f;
            var clear = await Groan("in_the_open", here + open * to); _sounds.Diary.Clear();
            var behind = await Groan("behind_a_wall", here + walled * to);
            Check("behind a wall: quieter and duller", _sounds.Diary.Any(d => d.Dull) && behind.Left + behind.Right < (clear.Left + clear.Right) * 0.7f && behind.Bright < clear.Bright * 0.7f,
                $"{to:0.0} m off; {Off(clear.Left)} in the open, {Off(behind.Left)} behind it; brightness {clear.Bright:F2} and {behind.Bright:F2}");
            _sounds.Diary.Clear(); await Groan("too_far", here + open * (Rules.HearThem + 4)); Check("too far off: not at all", !_sounds.Diary.Any(d => d.Name.StartsWith("infected")));

            SoundShelf.Same = false;
            // the world by itself, by night outdoors
            _look.Mist = 1; _sounds.Still = false; _sounds.Diary.Clear(); await Tick(120); var night = await Hear("the_night", 360);
            Check("the night: there, and much quieter than a groan", night.Left > 0.0006f && night.Left < clear.Left * 0.6f, $"{Off(night.Left)}; a groan in the open {Off(clear.Left)}");
            _sounds.Still = true; _sounds.Diary.Clear(); await Tick(20);

            // ---- feet
            foreach (var (name, go, sneak) in new (string, Vector3, bool)[] { ("walk", open, false), ("sneak", -open, true) })
            {
                _you.Sneaking = sneak; _sounds.Diary.Clear(); var from = _you.GlobalPosition; string on = _sounds.Underfoot();
                var got = await Hear(name, 200, () => _march = go); _march = Vector3.Zero;
                float far = from.DistanceTo(_you.GlobalPosition); int steps = _sounds.Diary.Count(d => d.Name.StartsWith("step_"));
                Check($"{name}: a step for every step", steps > 2 && MathF.Abs(far / steps - (sneak ? 0.62f : 0.77f)) < 0.2f, $"{steps} steps over {far:0.0} m, first on {on}; {string.Join(", ", _sounds.Diary.Where(d => d.Name.StartsWith("step_")).Select(d => d.Name[5..]).Distinct())}; {Off(got.Left)}");
            }
            _you.Sneaking = false; await Tick(40);

            // ---- one that comes for you, and a fight
            _sounds.Still = false; _horde.Harmless = false; _sounds.Diary.Clear();
            var foe = _horde.Put("sound foe", Ground(_you.GlobalPosition + open * 7)); foe.Face(-open); _aim = open;
            await Hear("a_fight", 420, () => _you.TorchOn = true);
            bool Was(string what) => _sounds.Diary.Any(d => d.Name.StartsWith("infected_" + what));
            Check("it notices you, comes and hits out, and all of it is heard", Was("notice") && Was("shuffle") && Was("attack"), Names());
            Check("you're hurt", _sounds.Diary.Any(d => d.Name.StartsWith("you_hurt")));
            _stash.Pack.Add("hammer", 1); _sounds.Diary.Clear();
            _stash.You.Health = 100;
            await Hear("hitting_back", 60, null);
            for (int k = 0; k < 14 && foe.Now != Infected.State.Dead; k++)
            {
                _aim = ((foe.GlobalPosition - _you.GlobalPosition) with { Y = 0 }).Normalized(); await Tick(12); Strike(); await Tick(50); _stash.You.Health = 100;
            }
            await Tick(60);
            Check("blows land, it dies and falls", foe.Now == Infected.State.Dead && _sounds.Diary.Any(d => d.Name == "swing") && _sounds.Diary.Any(d => d.Name == "hit_blunt") && Was("die") && _sounds.Diary.Any(d => d.Name == "body_fall"), Names());
            string Names() => string.Join(", ", _sounds.Diary.GroupBy(d => d.Name).Select(g => $"{g.Key} {g.Count()}"));

            // ---- hands
            foreach (var (id, sound) in new[] { ("beans", "eat_tin"), ("crackers", "eat_dry"), ("water", "drink"), ("book_axes_1", "page") })
            {
                _stash.You.Food = _stash.You.Water = 40; _stash.Pack.Add(id, 1); _sounds.Diary.Clear();
                if (_stash.Pack.Stacks.FirstOrDefault(s => s.Id == id) is { } thing) Use(_stash.Pack, thing);
                await Tick(40); Check($"{id}: {sound}", _sounds.Diary.Any(d => d.Name == sound), Names());
                StopUsing(); await Tick(20);
            }

            // ---- your own state
            _sounds.Diary.Clear(); _stash.You.Health = 8; await Tick(200); Check("badly hurt: your heart", _sounds.Diary.Count(d => d.Name == "heartbeat") is >= 3 and < 12, Names());
            _stash.You.Health = 100; await Tick(20);

            // ---- indoors
            _horde.Harmless = true; _horde.Jump();
            Rooms.Inside? house = null;
            for (int k = 0; k < 400 && house == null; k++) { await Tick(1); house = _rooms.All.Where(i => i.Model.Entrances.Count > 0).OrderBy(i => i.Distance).FirstOrDefault(); }
            Check("a building to go into", house != null);
            if (house != null)
            {
                var door = house.Model.Entrances[0]; Vector3 step = house.ToScene(door.Position), inwards = new(-door.Out.X, 0, -door.Out.Z);
                _you.Position = step + Vector3.Up * 0.1f; _you.Velocity = Vector3.Zero; _eye.Jump(); await Tick(20);
                for (int k = 0; k < 150 && (_you.GlobalPosition - step).Dot(inwards) < 1.6f; k++) { _march = _aim = inwards; await Tick(1); }
                _march = Vector3.Zero; await Tick(150);
                Check("inside: hard floor, and the stairwell echoes", _rooms.Here == house && _sounds.Underfoot() == "tiles" && _sounds.EchoNow > 0.15f, $"{_rooms.Room?.Kind}, on {_sounds.Underfoot()}, echo {_sounds.EchoNow:F2}");
                _sounds.Diary.Clear(); var same = _horde.Put("sound 1", step + inwards * 0.5f);      // (where you just came from: nothing in between)
                await Tick(4); _sounds.TestSay(same, "chase"); await Tick(4);
                Check("somebody in the same stairwell is heard clearly", _sounds.Diary.Any(d => d.Name.StartsWith("infected_chase") && !d.Dull)); _horde.Jump(); _sounds.Jump(); await Tick(4);
                _sounds.Diary.Clear(); var out_ = _horde.Put("sound 1", Ground(step - inwards * 2 + inwards.Rotated(Vector3.Up, MathF.PI / 2) * 7)); await Tick(4); _sounds.TestSay(out_, "chase"); await Tick(4);
                Check("somebody outside the wall is dull", _sounds.Diary.Any(d => d.Name.StartsWith("infected_chase") && d.Dull)); _horde.Jump(); _sounds.Jump();
            }

            // ---- a recording takes over
            string shelf = SoundShelf.Folder, mine = Path.GetFullPath(folder) + "/recordings/"; Directory.CreateDirectory(mine);
            WriteWav(mine + "infected_idle_1.wav", new float[8000]); WriteWav(mine + "infected_idle_2.wav", new float[8000]);
            SoundShelf.Folder = mine; SoundShelf.Open();
            Check("a recording takes the place of what's made", SoundShelf.Recorded("infected_idle") && SoundShelf.Take("infected_idle")!.GetLength() < 0.3 && !SoundShelf.Recorded("infected_chase"));
            SoundShelf.Folder = shelf; SoundShelf.Open();
            _look.Volume = 0; await Tick(5); var none = await Hear(null, 40); Check("turned down: silence", none.Left < 0.0005f); _look.Volume = 0.8f;
            GD.Print($"[Sounds] took {watch.ElapsedMilliseconds / 1000} s");
            GD.Print(wrong == 0 ? "[Sounds] all fine" : $"[Sounds] {wrong} wrong");
        }
        catch (Exception e) { GD.PushError($"[Sounds] {e}"); GD.Print("[Sounds] WRONG it stopped halfway"); }
        GetTree().Quit();
    }

    private static void WriteWav(string path, float[] x)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + x.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SoundMaker.Rate); w.Write(SoundMaker.Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(x.Length * 2);
        foreach (float v in x) w.Write((short)(Math.Clamp(v, -1, 1) * 32767));
    }
}
