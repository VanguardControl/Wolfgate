"""The bedside monitor: a pole stand with a hexagon trace of six lines over a pulse.

python3 Tools/_WG/Psionics/Lab/bedside_sprites.py OUT_RESOURCES [--preview PNG]
"""
import math, os, sys
sys.path.insert(0, os.path.dirname(__file__))
from qpix import *

COPY = "Drawn for Wolfgate by Claude (Anthropic) for Kiki, in the palette of OpenAI Codex's (Astra's) R6 Esper lab"
LEFT, TOP, RIGHT, BOTTOM = 7, 3, 24, 15
CENTRE = (12, 9)
PULSE = [0, 0, 0, -1, 0, -3, 2, 0, 0, 0, 0, 0]


def body():
    c = Px()
    # wheeled foot, seen a little from above
    c.rect(11, 27, 20, 27, p); c.hline(12, 19, 26, q); c.rect(10, 28, 21, 28, m)
    for x in (10, 15, 20):
        c.rect(x, 29, x + 1, 29, D)
    # pole with a brass collar and a hook for a line
    c.vline(15, 17, 25, r); c.vline(16, 17, 25, m)
    c.hline(14, 17, 20, B); c.hline(14, 17, 21, bb)
    c.hline(17, 19, 23, o); c.set(19, 24, o)
    # screen housing: ceramic rim, purple lower trim
    c.rect(LEFT - 1, TOP - 1, RIGHT + 1, BOTTOM + 2, r)
    c.hline(LEFT, RIGHT, TOP - 1, u); c.vline(LEFT - 1, TOP, BOTTOM + 1, t)
    c.vline(RIGHT + 1, TOP, BOTTOM + 1, p)
    c.hline(LEFT, RIGHT, BOTTOM + 1, P); c.hline(LEFT, RIGHT, BOTTOM + 2, o)
    for corner in ((LEFT - 1, TOP - 1), (RIGHT + 1, TOP - 1), (LEFT - 1, BOTTOM + 2), (RIGHT + 1, BOTTOM + 2)):
        c.a[corner[1]][corner[0]] = None
    c.rect(LEFT, TOP, RIGHT, BOTTOM, GLASS)
    c.hline(LEFT, RIGHT, TOP, K)
    for i in range(4):
        c.set(RIGHT - 1 - i, TOP + 2 + i, GLASS2)
    c.set(LEFT + 1, BOTTOM + 1, B)
    c.outline()
    return c


def corners(radius):
    return [(CENTRE[0] + 0.5 + radius * math.sin(math.pi * k / 3), CENTRE[1] + 0.5 - radius * math.cos(math.pi * k / 3))
            for k in range(6)]


def line(c, a, b, colour):
    steps = max(1, int(max(abs(b[0] - a[0]), abs(b[1] - a[1])) * 2))
    for i in range(steps + 1):
        c.set(int(a[0] + (b[0] - a[0]) * i / steps), int(a[1] + (b[1] - a[1]) * i / steps), colour)


def web(c):
    ring = corners(5.4)
    for k in range(6):
        line(c, ring[k], ring[(k + 1) % 6], C1)


def trace(c, frame, frames, beat):
    """The pulse on the right-hand strip, drawn as far as the sweep has come."""
    last = 0
    for i in range(6):
        value = PULSE[(i + frame * 2) % len(PULSE)] if beat else 0
        for y in range(min(last, value), max(last, value) + 1):
            c.set(19 + i, CENTRE[1] + y, C2)
        c.set(19 + i, CENTRE[1] + value, C4 if i == 5 else C3)
        last = value


def idle(frame, frames):
    c = Px()
    web(c)
    c.set(*CENTRE, C3 if frame % frames < frames // 2 else C1)
    trace(c, frame, frames, False)
    return c


def live(frame, frames):
    c = Px()
    web(c)
    phase = 2 * math.pi * frame / frames
    lean = [4.6, 2.2, 1.6, 2.4, 1.4, 3.2]
    points = []
    for k in range(6):
        reach = lean[k] + 0.7 * math.sin(phase + k * 2.1)
        points.append((CENTRE[0] + 0.5 + reach * math.sin(math.pi * k / 3), CENTRE[1] + 0.5 - reach * math.cos(math.pi * k / 3)))
    for k in range(6):
        line(c, points[k], points[(k + 1) % 6], C4)
    c.set(*CENTRE, C5)
    trace(c, frame, frames, True)
    return c


def main():
    frames = 8
    housing, resting, reading = body(), [idle(i, frames) for i in range(frames)], [live(i, frames) for i in range(frames)]
    write_rsi(os.path.join(sys.argv[1], 'Textures/_WG/Psionics/Lab/bedside.rsi'), (32, 32), [
        ('body', [[housing]], None),
        ('idle-1-c1', [resting], [0.25] * frames),
        ('live-1-c1', [reading], [0.18] * frames),
    ], COPY)
    if '--preview' in sys.argv:
        tint = lambda im: Image.merge('RGBA', [band.point(lambda v, f=f: int(v * f / 255)) for band, f in zip(im.split(), (111, 182, 255, 255))])
        out = Image.new('RGBA', (36 * 10, 36), (58, 58, 68, 255))
        for i, light in enumerate([None, resting[0]] + reading):
            out.alpha_composite(housing.image(), (36 * i + 2, 2))
            if light:
                out.alpha_composite(tint(light.image()), (36 * i + 2, 2))
        out.resize((out.width * 5, out.height * 5), 0).save(sys.argv[sys.argv.index('--preview') + 1])


if __name__ == '__main__':
    main()
