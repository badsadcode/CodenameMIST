"""Makes recordings ready for the game: one ear, no silence before or after, no clicks at the ends, all takes of a sound equally loud.
Reads Inbox/Sounds, writes game/Sounds (neither is in git). The names are in docs/SOUND_SPEC.md; run it again whenever there are new ones.
  python tools/cut_sounds.py [from] [to]
Needs ffmpeg and numpy."""
import re, subprocess, sys, wave
from pathlib import Path
import numpy as np

HERE = Path(__file__).resolve().parent.parent
FROM = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "Inbox" / "Sounds"
TO = Path(sys.argv[2]) if len(sys.argv) > 2 else HERE / "game" / "Sounds"
RATE, TICK = 44100, 441                     # a tick: 10 ms
LOUDEST = {"infected_shuffle": -20, "you_breath": -20, "infected_idle": -14, "hit": -9, "body_fall": -9}      # dB, of the strongest moment; others -11
MOST = 20                                   # never louder by more than this (dB): the hiss would come up too
WOMEN = ("infected_attack", "infected_hurt", "infected_die")      # until there are hers: his, a sixth part higher and shorter


def read(path, voice):
    # (a voice has nothing below 80 Hz; the microphone has: thumps of breath)
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", str(path), "-af", "highpass=f=80,highpass=f=80" if voice else "anull", "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(raw, "f4").astype("f8")


def strength(x):
    """dB of every 10 ms, looked at over 30."""
    n = max(1, len(x) // TICK)
    e = np.array([np.mean(x[k * TICK:(k + 1) * TICK] ** 2) for k in range(n)])
    return 10 * np.log10(np.convolve(e, np.ones(3) / 3, "same") + 1e-12)


def trim(x, below=34):
    s = strength(x)
    on = np.nonzero(s > max(s.max() - below, -65))[0]
    return x[max(0, on[0] - 1) * TICK:(on[-1] + 3) * TICK]


def ends(x, cut):
    """Fades. A take that was still sounding when the recording stopped gets a longer one."""
    s = strength(x)
    x = x.copy()
    inn = min(len(x) // 4, int(0.003 * RATE))
    out = min(len(x) // 2, int((0.16 if cut and s[-3:].mean() > s.max() - 26 else 0.03) * RATE))
    x[:inn] *= np.linspace(0, 1, inn)
    x[-out:] *= np.linspace(1, 0, out) ** 1.5
    return x


def steps(x):
    """A shuffling walk, cut into single steps at its quietest moments."""
    s = np.convolve(strength(x), np.ones(7) / 7, "same")
    cuts, k = [0], 30
    while k < len(s) - 25:
        look = s[k:k + 45]
        k += int(np.argmin(look))
        cuts.append(k)
        k += 35
    cuts.append(len(s))
    parts = [x[a * TICK:b * TICK] for a, b in zip(cuts, cuts[1:]) if b - a >= 25]
    best = max(strength(p).max() for p in parts)
    return [p for p in parts if strength(p).max() > best - 10]


def level(x, to):
    gain = min(MOST, to - strength(x).max())
    x = x * 10 ** (gain / 20)
    # rounded off, not cut off, above 0.7
    a = np.abs(x)
    return np.where(a > 0.7, np.sign(x) * (0.7 + 0.27 * np.tanh((a - 0.7) / 0.27)), x), gain


def higher(x, by=1.19):
    return np.interp(np.arange(0, len(x) - 1, by), np.arange(len(x)), x)


def write(name, x):
    with wave.open(str(TO / f"{name}.wav"), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())


def main():
    TO.mkdir(parents=True, exist_ok=True)
    takes = {}
    for f in sorted(FROM.glob("*")):
        if f.suffix.lower() in (".wav", ".mp3", ".ogg", ".flac"):
            takes.setdefault(re.sub(r"_\d+$", "", f.stem), []).append(f)
    for name, files in takes.items():
        for old in TO.glob(f"{name}_*.wav"):
            if re.fullmatch(rf"{name}_\d+", old.stem): old.unlink()       # what this script made before
        to = next((v for k, v in LOUDEST.items() if name.startswith(k)), -11)
        k, said = 0, []
        for f in files:
            whole = trim(read(f, name.startswith(("infected", "you")) and name != "infected_shuffle"), 24 if name.startswith("hit") else 34)
            for part in steps(whole) if name == "infected_shuffle" else [whole]:
                x, gain = level(ends(trim(part) if name == "infected_shuffle" else part, True), to)
                k += 1
                write(f"{name}_{k}", x)
                if name in WOMEN and f"{name}_w" not in takes: write(f"{name}_w_{k}", higher(x))
                said.append(f"{len(x) / RATE:.2f}s {gain:+.0f}")
        print(f"{name:18} {k:2} takes: " + ", ".join(said))


main()
