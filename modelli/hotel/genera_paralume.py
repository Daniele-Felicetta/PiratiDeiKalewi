"""The light a lit lampshade gives off, as an emission map: bright and creamy level with the bulb, amber and dimmer towards the two rims.

The U axis is the height of the shade in metres, as the box-projected UVs of the floor lamp (arr_lampada, arredi5_lib.grain_uv) write it
on every side face; the table lamp of RoomKitsAlbergo.cs follows the same rule. The shade of the floor lamp spans 1.105 to 1.405 m, so with a
repeating texture it samples U 0.105 to 0.405; everything outside that band (the bulb inside the shade, caps) stays evenly lit.

Run with any Python that has Pillow:  python modelli/hotel/genera_paralume.py
"""
import math
import os

from PIL import Image

W, H = 512, 4
SHADE_LO, SHADE_HI, BULB = 0.105, 0.405, 0.285          # metres: the two rims of the shade and the height of the bulb
OUT = os.path.join(os.path.dirname(__file__), '..', '..', 'godot', 'DesertPrototype', 'assets', 'Textures', 'Lampade',
                   'paralume_luce.png')


def level(u):
    """Brightness (linear, 0..1) at texture coordinate u."""
    if not SHADE_LO <= u <= SHADE_HI:
        return 0.80
    if u - SHADE_LO < 0.010 or SHADE_HI - u < 0.012:
        return 0.22                                      # the trimmed rims let little light through
    # a soft hump level with the bulb: it fades faster towards the near rim above than towards the far one below
    span = (BULB - SHADE_LO) if u < BULB else (SHADE_HI - BULB)
    d = min(1.0, abs(u - BULB) / span)
    glow = 0.5 + 0.5 * math.cos(math.pi * d)             # 1 at the bulb, 0 at the rim
    weave = 1.0 + 0.025 * math.sin(u * 2 * math.pi * 125)  # a faint ribbing of the cloth
    return min(1.0, (0.38 + 0.62 * glow ** 0.8) * weave)


def colour(v):
    """Cream where bright, amber where dim (the cloth eats the blue first)."""
    warm = (1.0, 0.74, 0.50)
    return tuple(v * (warm[i] + (1.0 - warm[i]) * v) for i in range(3))


def srgb(x):
    x = max(0.0, min(1.0, x))
    return 12.92 * x if x <= 0.0031308 else 1.055 * x ** (1 / 2.4) - 0.055


def main():
    img = Image.new('RGB', (W, H))
    px = img.load()
    for x in range(W):
        c = tuple(int(round(255 * srgb(k))) for k in colour(level((x + 0.5) / W)))
        for y in range(H):
            px[x, y] = c
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    img.save(OUT)
    print(os.path.normpath(OUT))


if __name__ == '__main__':
    main()
