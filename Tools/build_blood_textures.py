"""Generates the blood art in Assets/_Project/Resources/Vfx (run from anywhere: python Tools/build_blood_textures.py).

BloodSplats.png  2x2 atlas for the world marks (BloodDecals.Mark): splat, directional splatter (streaks run toward +v,
                 which BloodDecals lines up with the spray), a pool, and a cluster of drips. Dark red albedo with alpha.
BloodScreen.png  2x2 atlas of splashes for the hurt player's view (BloodScreenOverlay), with runs dripping downward.

Shapes are metaballs (summed gaussian blobs) thresholded with a soft edge, so they read as liquid, not as noise.
Needs numpy and Pillow. Deterministic: the same seed gives the same art.
"""
import os
import numpy as np
from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "_Project", "Resources", "Vfx")
rng = np.random.default_rng(4471)
CELL = 512


def grid(n):
    y, x = np.mgrid[0:n, 0:n].astype(np.float64)
    return x / n, y / n


def blob(field, x, y, cx, cy, r, w=1.0, sx=1.0, sy=1.0):
    field += w * np.exp(-(((x - cx) / sx) ** 2 + ((y - cy) / sy) ** 2) / (r * r))


def edge(field, level, soft):
    t = np.clip((field - level) / soft, 0, 1)
    return t * t * (3 - 2 * t)


def value_noise(n, cells):
    g = rng.random((cells + 1, cells + 1))
    x, y = grid(n)
    gx, gy = x * cells, y * cells
    i, j = gx.astype(int), gy.astype(int)
    fx, fy = gx - i, gy - j
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    a, b, c, d = g[j, i], g[j, i + 1], g[j + 1, i], g[j + 1, i + 1]
    return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy


def colour(alpha, base, dark, n):
    # Thicker blood (deeper into the shape) is darker; a little value noise keeps it from looking flat.
    depth = np.clip(alpha, 0, 1)
    tint = .85 + .15 * value_noise(n, 9)
    rgb = (base[None, None, :] * (1 - depth[..., None] * .55) + dark[None, None, :] * depth[..., None] * .55) * tint[..., None]
    return np.dstack([np.clip(rgb, 0, 255), np.clip(alpha * 255, 0, 255)]).astype(np.uint8)


def splat(n):
    x, y = grid(n); f = np.zeros((n, n))
    blob(f, x, y, .5, .5, .16, 1.2)
    for _ in range(14):
        a = rng.uniform(0, 2 * np.pi); d = rng.uniform(.08, .2)
        blob(f, x, y, .5 + np.cos(a) * d, .5 + np.sin(a) * d, rng.uniform(.04, .08), rng.uniform(.6, 1))
    for _ in range(26):  # flung droplets
        a = rng.uniform(0, 2 * np.pi); d = rng.uniform(.24, .44)
        blob(f, x, y, .5 + np.cos(a) * d, .5 + np.sin(a) * d, rng.uniform(.008, .022), 1)
    f *= .8 + .4 * value_noise(n, 12)
    return edge(f, .55, .12)


def splatter(n):
    x, y = grid(n); f = np.zeros((n, n))
    # Impact near the bottom of the image (v low), streaks flying up the image toward +v.
    blob(f, x, y, .5, .8, .1, 1.2)
    for _ in range(10):
        blob(f, x, y, .5 + rng.uniform(-.1, .1), .8 + rng.uniform(-.06, .06), rng.uniform(.03, .06), rng.uniform(.7, 1))
    for _ in range(16):
        cx = .5 + rng.uniform(-.28, .28); length = rng.uniform(.18, .55)
        steps = 18
        for s in range(steps):
            k = s / (steps - 1)
            blob(f, x, y, cx + (cx - .5) * .4 * k, .8 - length * k, .022 * (1 - .6 * k), 1, 1, 1.8)
        blob(f, x, y, cx + (cx - .5) * .4, .8 - length - .03, .02, 1)  # droplet at the end of the streak
    for _ in range(30):
        blob(f, x, y, rng.uniform(.15, .85), rng.uniform(.05, .7), rng.uniform(.006, .016), 1)
    f *= .85 + .3 * value_noise(n, 14)
    return edge(f, .55, .12)


def pool(n):
    x, y = grid(n); f = np.zeros((n, n))
    blob(f, x, y, .5, .5, .3, 1.3)
    for _ in range(9):
        a = rng.uniform(0, 2 * np.pi); d = rng.uniform(.12, .26)
        blob(f, x, y, .5 + np.cos(a) * d, .5 + np.sin(a) * d, rng.uniform(.1, .17), rng.uniform(.6, .9))
    f *= .9 + .2 * value_noise(n, 6)
    return edge(f, .5, .06)


def drips(n):
    x, y = grid(n); f = np.zeros((n, n))
    for _ in range(6):
        cx, cy = rng.uniform(.2, .8), rng.uniform(.2, .8); r = rng.uniform(.04, .09)
        blob(f, x, y, cx, cy, r, 1.1)
        for _ in range(5):
            a = rng.uniform(0, 2 * np.pi); d = r * rng.uniform(1.3, 2.6)
            blob(f, x, y, cx + np.cos(a) * d, cy + np.sin(a) * d, r * rng.uniform(.12, .3), 1)
    return edge(f, .55, .1)


def screen(n, seed):
    local = np.random.default_rng(seed)
    x, y = grid(n); f = np.zeros((n, n))
    cx, cy = .5 + local.uniform(-.08, .08), .42
    blob(f, x, y, cx, cy, .2, 1.2)
    for _ in range(16):
        a = local.uniform(0, 2 * np.pi); d = local.uniform(.1, .3)
        blob(f, x, y, cx + np.cos(a) * d, cy + np.sin(a) * d * .8, local.uniform(.03, .08), local.uniform(.6, 1))
    for _ in range(int(local.integers(4, 7))):  # runs dripping down the screen (image y grows downward)
        rx = cx + local.uniform(-.22, .22); length = local.uniform(.15, .42)
        for s in range(24):
            k = s / 23
            blob(f, x, y, rx, cy + .1 + length * k, .018 * (1 - .4 * k), 1, 1, 1.6)
        blob(f, x, y, rx, cy + .1 + length + .02, .028, 1)
    for _ in range(40):
        a = local.uniform(0, 2 * np.pi); d = local.uniform(.25, .48)
        blob(f, x, y, cx + np.cos(a) * d, cy + np.sin(a) * d, local.uniform(.005, .018), 1)
    f *= .85 + .3 * value_noise(n, 10)
    alpha = edge(f, .5, .14)
    # Keep the middle of the splash a touch see-through, like blood on a lens, and fade the outer edge of the cell.
    r = np.sqrt((x - .5) ** 2 + (y - .5) ** 2)
    return alpha * (.92 - .25 * np.exp(-((r / .12) ** 2))) * np.clip((.5 - r) / .06, 0, 1)


def atlas(cells, base, dark, name):
    out = np.zeros((CELL * 2, CELL * 2, 4), np.uint8)
    for i, alpha in enumerate(cells):
        # Cell i sits at uv (i % 2, i // 2) * .5; image rows run top-down, so the bottom half of the image is v 0..0.5.
        cx, cy = i % 2, 1 - i // 2
        out[cy * CELL:(cy + 1) * CELL, cx * CELL:(cx + 1) * CELL] = colour(alpha, base, dark, CELL)
    Image.fromarray(out, "RGBA").save(os.path.join(OUT, name))
    print(name, out.shape, "coverage", [round(float((c > .5).mean()), 3) for c in cells])


def flip(a):
    # The world marks are authored in uv space (v up); numpy rows run down.
    return a[::-1]


# splatter() is drawn with its impact at the bottom of the image and streaks rising, which is already +v: no flip.
atlas([flip(splat(CELL)), splatter(CELL), flip(pool(CELL)), flip(drips(CELL))],
      np.array([118., 8., 10.]), np.array([48., 2., 4.]), "BloodSplats.png")
atlas([screen(CELL, s) for s in (11, 23, 37, 58)], np.array([150., 10., 12.]), np.array([70., 3., 5.]), "BloodScreen.png")
