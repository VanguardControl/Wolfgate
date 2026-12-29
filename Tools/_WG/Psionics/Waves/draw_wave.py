"""Draws Surge and Ebb: the wave's front, the streaks it leaves on the floor, and nothing wider than its three tiles.

python Tools/_WG/Psionics/Waves/draw_wave.py [OUT_DIR]     write into Resources/Textures/_WG/Psionics/Kinesis, or OUT_DIR

Greyscale `-c1` layers are tinted in the Esper's colour by the client; `-core` layers stay white. One pixel is one pixel. The
way it travels is up. The client moves the front along and cuts it off at walls, lane by lane, so nothing here is timed to a distance. Needs numpy and Pillow.
"""
import json, math, os, sys
from pathlib import Path
import numpy as np
from PIL import Image

RAMP = [(66, 66, 84), (112, 112, 134), (164, 164, 184), (214, 214, 228), (255, 255, 255)]
CREDIT = "Drawn for Wolfgate by Claude (Anthropic), 2026. No stock pixels."
W, H, N, LEAD = 96, 96, 12, 10            # three tiles wide, three deep, a loop of twelve; the crest's middle is LEAD px down
BOW = 13                                  # px the ends of the crest hang back


def rgba(tone, alpha):
    out = np.zeros(tone.shape + (4,), np.uint8)
    for i, c in enumerate(RAMP): out[tone == i, :3] = c
    out[..., 3] = np.where(tone >= 0, alpha, 0)
    return out


def hang(u, ebb=False):
    """Px each part of the crest hangs back. Surge bulges ahead in the middle; Ebb cups, its ends ahead, gathering things in."""
    return BOW * np.abs(u) ** 2.4 if not ebb else BOW * (1 - np.abs(u) ** 1.8)


def front(f, ebb=False):
    """The wave itself. Surge is one heavy crest with its echoes after it; Ebb is hollow, its lines drawn in behind it."""
    yy, xx = np.mgrid[0:H, 0:W]
    a = xx // 3 * 3 + 1.5 - W / 2; u = a / (W / 2); q = f / N * math.tau
    tone = np.full((H, W), -1); alpha = np.zeros((H, W), int); white = np.zeros((H, W), bool)
    # the crest is made of five swells side by side that breathe in turn, so the edge is never one ruled line
    ripple = 1.3 * np.sin(u * math.pi * 1.5 + q) + .8 * np.sin(u * math.pi * 3.5 - q)
    depth = yy - LEAD - np.round(hang(u, ebb) + ripple)
    thick = np.round((24 if not ebb else 13) * (1 - .45 * np.abs(u) ** 2))
    body = (depth >= 0) & (depth < thick); v = depth / thick
    if ebb:                                                  # thin, brightest at the back where it pulls
        for lim, t, al in ((1.01, 3, 240), (.70, 2, 210), (.42, 1, 160), (.2, 0, 115)):
            m = body & (v < lim); tone[m] = t; alpha[m] = al
        white |= (depth >= thick - 1) & (depth < thick + 1) & (np.abs(u) < .97)
    else:                                                    # full, brightest at the lip
        for lim, t, al in ((1.01, 0, 120), (.86, 1, 165), (.62, 2, 215), (.34, 3, 240)):
            m = body & (v < lim); tone[m] = t; alpha[m] = al
        white |= (depth >= 0) & (depth < 2 + (np.abs(u) < .55)) & (np.abs(u) < .985)
        for at, lo in ((.46, -.1), (.72, .15)):               # light running along inside it
            c = np.sin(u * (13 if at < .5 else 19) + q * (1 if at < .5 else -1)) - lo
            on = body & (np.abs(depth - thick * at) < .9 * np.sqrt(np.clip(c, 0, 1)) + .05) & (c > 0); tone[on] = 3 if at < .5 else 2; alpha[on] = 235
    # echoes after it, each narrower, thinner and more broken
    for k, (gap, wide, reach, t) in enumerate(((8, 2.3, .94, 2), (18, 1.9, .84, 1), (30, 1.5, .7, 1), (43, 1.2, .55, 0))):
        back = depth - thick - gap
        cut = np.sin(u * math.pi * (2.5 + .7 * k) + q * (1 if k % 2 else -1) + 1.7 * k) + .55 - .2 * k
        on = (np.abs(back) < wide * np.sqrt(np.clip(cut, 0, 1))) & (np.abs(u) < reach) & (cut > .04)   # each piece tapers to its ends
        on &= tone < 0; tone[on] = t; alpha[on] = 225 - 34 * k
    # lines along the way it travels: thrown forward by Surge, drawn after Ebb
    rng = np.random.default_rng(5 if not ebb else 9)
    for i in range(22 if not ebb else 34):
        x = int(rng.integers(3, W - 3)); n = int(rng.integers(5, 13)) + (4 if ebb else 0); off = rng.integers(0, N)
        uu = (x + .5 - W / 2) / (W / 2); run = ((f + off) % N) / N
        top = LEAD + hang(uu, ebb) + thick[0, x] + 4 + (44 - n) * (run if not ebb else 1 - run)
        s = slice(int(top), min(H, int(top) + n)); keep = tone[s, x] < 0
        tone[s, x] = np.where(keep, 1 if run < .6 else 0, tone[s, x]); alpha[s, x] = np.where(keep, 200 if run < .6 else 150, alpha[s, x])
        if ebb and run < .5: white[int(top), x] = True
    for i in range(11):                                      # drops ahead of the lip
        x = int(rng.integers(4, W - 4)); off = int(rng.integers(0, N)); run = ((f + off) % N) / N
        uu = (x + .5 - W / 2) / (W / 2); y = int(LEAD + hang(uu, ebb) - 2 - 6 * run)
        if 0 <= y < H - 1 and run < .8:
            tone[y:y + 2, x] = 3 if run < .5 else 2; alpha[y:y + 2, x] = 235
    # the last third thins out in whole pixels
    grain = np.random.default_rng(3).random((H, W)); far = np.clip((yy - 62) / 34, 0, 1)
    gone = grain < far * 1.05; tone[gone] = -1; white &= ~gone
    k = np.zeros((H, W, 4), np.uint8); k[white] = (255, 255, 255, 250)
    return rgba(tone, alpha), k


def streaks(ebb=False):
    """What is left on the floor: scuffs along its way, one tile long and tiling end to end. Four variants."""
    out = []
    for n in range(4):
        rng = np.random.default_rng(40 + n + (9 if ebb else 0)); tone = np.full((32, W), -1); alpha = np.zeros((32, W), int)
        for _ in range(13):
            x = int(rng.integers(2, W - 3)); y = int(rng.integers(0, 32)); L = int(rng.integers(6, 20)); w = 1 + (rng.random() < .3)
            for i in range(L):
                t = i / L if not ebb else 1 - i / L
                tone[(y + i) % 32, x:x + w] = 2 if t < .35 else 1; alpha[(y + i) % 32, x:x + w] = int(150 * (1 - .6 * t))
        out.append(rgba(tone, alpha))
    return out


def sheet(frames):
    h, w = frames[0].shape[:2]; cols = min(len(frames), 4); rows = math.ceil(len(frames) / cols); out = np.zeros((rows * h, cols * w, 4), np.uint8)
    for i, f in enumerate(frames):
        r, c = divmod(i, cols); out[r * h:(r + 1) * h, c * w:(c + 1) * w] = f
    return Image.fromarray(out)


def save(out, name, size, states):
    path = os.path.join(out, name); os.makedirs(path, exist_ok=True); meta = []
    for state, frames, delay in states:
        sheet(frames).save(os.path.join(path, state + '.png')); entry = {"name": state}
        if len(frames) > 1: entry["delays"] = [[delay] * len(frames)]
        meta.append(entry)
    with open(os.path.join(path, 'meta.json'), 'w', newline='\n') as f:
        json.dump({"version": 1, "license": "CC-BY-SA-3.0", "copyright": CREDIT, "size": {"x": size[0], "y": size[1]}, "states": meta}, f, indent=2); f.write('\n')


if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parents[4] / 'Resources/Textures/_WG/Psionics/Kinesis'
    for name, ebb in (('surge', False), ('ebb', True)):
        got = [front(f, ebb) for f in range(N)]
        save(out, name + '.rsi', (W, H), [('front-c1', [g[0] for g in got], .05), ('front-core', [g[1] for g in got], .05)])
        save(out, name + '_floor.rsi', (W, 32), [(f'streaks{i}-c1', [s], 0) for i, s in enumerate(streaks(ebb))])
