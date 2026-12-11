"""Texture PBR procedurali per la hall dell'hotel (fase 3): tutte ripetibili senza cuciture per costruzione
(rumore e Voronoi su griglie periodiche, normali con differenze finite che si richiudono sui bordi).

Per ogni materiale scrive in godot/DesertPrototype/assets/Textures/Hotel:
  <nome>_base.png    colore (sRGB)
  <nome>_normal.png  normal map (convenzione OpenGL/Unity: verde = su)
  <nome>_mask.png    R metallicita', G occlusione, A lucidita' (va su _MetallicGlossMap e _OcclusionMap)
Piu' le forme (solo alfa) per pozzanghere e macchie.

uso: python -I genera_texture.py [cartella_uscita] [--anteprima file.png]
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import texlib as tl  # noqa: E402  (realistic periodic materials: see texlib.py)

OUT = Path(__file__).resolve().parents[2] / "godot" / "DesertPrototype" / "assets" / "Textures" / "Hotel"
F = np.float32


# ---------------------------------------------------------------- rumore periodico
def fade(t):
    return t * t * t * (t * (t * 6 - 15) + 10)


def perlin(n, cells, rng, cells_y=None):
    """Rumore a gradiente periodico n x n con 'cells' celle per lato (cells_y diverso: rumore allungato,
    per esempio le fibre del legno). Valori circa -0.7..0.7."""
    cx_, cy_ = cells, (cells_y or cells)
    ang = rng.random((cy_, cx_)) * 2 * np.pi
    gx, gy = np.cos(ang).astype(F), np.sin(ang).astype(F)

    def axis(cn):
        c = np.arange(n, dtype=F) * cn / n
        i0 = np.floor(c).astype(int)
        return i0, (i0 + 1) % cn, (c - i0).astype(F)

    x0, x1, fxv = axis(cx_)
    y0, y1, fyv = axis(cy_)
    fx, fy = fxv[None, :], fyv[:, None]

    def corner(iy, ix, dx, dy):
        return gx[np.ix_(iy, ix)] * dx + gy[np.ix_(iy, ix)] * dy

    n00 = corner(y0, x0, fx, fy)
    n10 = corner(y0, x1, fx - 1, fy)
    n01 = corner(y1, x0, fx, fy - 1)
    n11 = corner(y1, x1, fx - 1, fy - 1)
    u, v = fade(fx), fade(fy)
    a = n00 + (n10 - n00) * u
    b = n01 + (n11 - n01) * u
    return a + (b - a) * v


def sample(img, xs, ys):
    """Lettura bilineare periodica di img in coordinate pixel (anche frazionarie)."""
    n = img.shape[0]
    x0 = np.floor(xs).astype(int)
    y0 = np.floor(ys).astype(int)
    fx, fy = (xs - x0).astype(F), (ys - y0).astype(F)
    x0 %= n; y0 %= n
    x1, y1 = (x0 + 1) % n, (y0 + 1) % n
    a = img[y0, x0] * (1 - fx) + img[y0, x1] * fx
    b = img[y1, x0] * (1 - fx) + img[y1, x1] * fx
    return a * (1 - fy) + b * fy


def warped(n, rng, base, octaves, amount):
    """fbm deformato da altri due fbm (domain warping): forme organiche, ancora periodiche."""
    f = fbm(n, base, octaves, rng)
    wx, wy = fbm(n, base, 4, rng), fbm(n, base, 4, rng)
    y, x = np.mgrid[0:n, 0:n].astype(F)
    return sample(f, x + (wx - 0.5) * amount * n, y + (wy - 0.5) * amount * n)


def fbm(n, base, octaves, rng, gain=0.5):
    """Somma di ottave periodiche, normalizzata a 0..1."""
    acc = np.zeros((n, n), F)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        acc += perlin(n, base * 2 ** o, rng) * amp
        tot += amp
        amp *= gain
    acc /= tot
    return np.clip(acc * 0.9 + 0.5, 0, 1)


def voronoi(n, cells, rng):
    """Voronoi periodico a griglia perturbata: distanze al primo e al secondo punto (in celle) e id del piu' vicino."""
    pts = rng.random((cells, cells, 2)).astype(F) * 0.85 + 0.075
    c = (np.arange(n, dtype=F) + 0.5) * cells / n
    cy, cx = np.meshgrid(c, c, indexing="ij")
    ix, iy = np.floor(cx).astype(int), np.floor(cy).astype(int)
    d1 = np.full((n, n), 9, F)
    d2 = np.full((n, n), 9, F)
    ident = np.zeros((n, n), int)
    for oy in (-1, 0, 1):
        for ox in (-1, 0, 1):
            jx, jy = ix + ox, iy + oy
            p = pts[jy % cells, jx % cells]
            d = np.hypot(cx - (jx + p[..., 0]), cy - (jy + p[..., 1]))
            closer = d < d1
            d2 = np.where(closer, d1, np.minimum(d2, d))
            ident = np.where(closer, (jy % cells) * cells + (jx % cells), ident)
            d1 = np.minimum(d1, d)
    return d1, d2, ident


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def blur(a, r):
    """Sfocatura periodica (box ripetuto) di raggio r pixel."""
    out = a.astype(F)
    for _ in range(3):
        acc = np.zeros_like(out)
        for k in range(-r, r + 1):
            acc += np.roll(out, k, axis=1)
        out = acc / (2 * r + 1)
        acc = np.zeros_like(out)
        for k in range(-r, r + 1):
            acc += np.roll(out, k, axis=0)
        out = acc / (2 * r + 1)
    return out


def normals(h, strength):
    """Normal map da altezza (0..1), differenze finite periodiche. Riga 0 = alto della texture (v = 1)."""
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * strength
    nx, ny, nz = -dx, dy, np.ones_like(h)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / ln, ny / ln, nz / ln], -1) * 0.5 + 0.5


def lerp(a, b, t):
    t = t[..., None] if np.ndim(t) == 2 and np.ndim(a) == 3 else t
    return a + (b - a) * t


def col(rgb, n):
    return np.broadcast_to(np.array(rgb, F), (n, n, 3)).astype(F)


def scratches(n, count, rng, length=(0.02, 0.12), width=1.0):
    """Graffi sottili e dritti (periodici): maschera 0..1."""
    m = np.zeros((n, n), F)
    for _ in range(count):
        x0, y0 = rng.random(2) * n
        a = rng.random() * np.pi
        ln = rng.uniform(*length) * n
        steps = int(ln)
        xs = (x0 + np.cos(a) * np.arange(steps)).astype(int) % n
        ys = (y0 + np.sin(a) * np.arange(steps)).astype(int) % n
        m[ys, xs] = np.maximum(m[ys, xs], rng.uniform(0.3, 1.0))
    return np.clip(blur(m, int(max(1, width))) * 3.0, 0, 1)


def save(name, base, nrm, metal, ao, smooth_):
    OUT.mkdir(parents=True, exist_ok=True)
    Image.fromarray((np.clip(base, 0, 1) * 255 + 0.5).astype(np.uint8)).save(OUT / f"{name}_base.png")
    Image.fromarray((np.clip(nrm, 0, 1) * 255 + 0.5).astype(np.uint8)).save(OUT / f"{name}_normal.png")
    n = base.shape[0]
    mask = np.zeros((n, n, 4), F)
    mask[..., 0] = metal
    mask[..., 1] = ao
    mask[..., 2] = 0
    mask[..., 3] = smooth_
    Image.fromarray((np.clip(mask, 0, 1) * 255 + 0.5).astype(np.uint8)).save(OUT / f"{name}_mask.png")
    print(f"{name}: {n}px")


# ---------------------------------------------------------------- materiali
def save_mm(name, base, h_mm, smooth_, ao, mm_per_px, relief=1.0, metal=None):
    """Same three maps as save(), from a height map in millimetres (texlib.write_set): relief means the same at any resolution."""
    tl.write_set(OUT, name, base, h_mm, smooth_, ao, mm_per_px, relief, metal)


def match_luminance(img, target):
    """Scales a colour image so that its mean luminance is target. The game's light was tuned on the old textures: the new ones have
    to look better, not brighter or darker."""
    lum = float((img @ np.array([0.2126, 0.7152, 0.0722], F)).mean())
    return np.clip(img * (target / lum), 0.0, 1.0).astype(F)


def scan_set(name, n, target, relief, sheen, variation, *, prepare=None, metal=0, oxidized_paint=False):
    """Build a repeating material from a GPT Image diffuse scan."""
    source = Path(__file__).resolve().parent / "materials" / f"{name}_scan.png"
    with Image.open(source) as image:
        base = np.array(image.convert("RGB").resize((n, n), Image.Resampling.LANCZOS), F) / 255
    if prepare is not None:
        prepare(base)

    # Blend a narrow band across each pair of edges without smoothing the rest of the tile.
    edge = min(max(2, n * 14 // 1024), n // 2)
    weight = (0.5 * np.cos(np.linspace(0, np.pi / 2, edge)) ** 2)[:, None, None]
    for axis in (0, 1):
        view = np.swapaxes(base, 0, axis)
        opposite = view[: -edge - 1 : -1]
        delta = (opposite - view[:edge]) * weight
        view[:edge] += delta
        opposite -= delta

    base = np.clip(base * (np.array(target, F) / base.mean(axis=(0, 1))), 0, 1)
    luma = base @ np.array((0.2126, 0.7152, 0.0722), F)
    grain = blur(luma, 1) - blur(luma, 5)
    face = blur(luma, 8)
    shine = sheen + variation * np.clip((face - face.mean()) / (2 * max(face.std(), 0.001)), -1, 1)
    if oxidized_paint:
        oxide = smooth(0.09, 0.20, blur(base[..., 0] - base[..., 1], 2))
        grain -= oxide * 0.035
        shine = 0.44 - oxide * 0.28
    ao = 1 - np.clip(-grain * 2.5, 0, 0.13)
    save(name, base, normals(grain, relief), metal, ao, shine)


# ---------------------------------------------------------------- marmo
def marble_veins(n, rng, base, amount, width, soft):
    """Venature tipo marmo: creste (livello 0.5) di un fbm deformato, ramificate e organiche.
    width = spessore della cresta, soft = alone sfumato attorno (pixel di sfocatura)."""
    w = warped(n, rng, base, 6, amount)
    ridge = 1 - smooth(0.0, width, np.abs(w - 0.5))
    halo = blur(ridge, soft) if soft > 0 else ridge
    return np.clip(ridge * 0.75 + halo * 0.6, 0, 1)


def marmo_scacchiera(n=2048):
    """Pavimento: 2x2 piastrelle (bianco Carrara e nero Marquina) da 60 cm, fughe da 4 mm, graffi, sporco."""
    rng = np.random.default_rng(31)
    cell = n // 2
    y, x = np.mgrid[0:n, 0:n]
    cx, cy = x // cell, y // cell
    black = ((cx + cy) % 2 == 1)
    # venature diverse per ogni piastrella: quattro campi e si sceglie per cella
    fields = [(marble_veins(n, rng, 2, 0.35, 0.018, 6), marble_veins(n, rng, 4, 0.25, 0.006, 2)) for _ in range(4)]
    idx = cy * 2 + cx
    v_big = np.zeros((n, n), F)
    v_fine = np.zeros((n, n), F)
    for k in range(4):
        sel = idx == k
        v_big[sel] = fields[k][0][sel]
        v_fine[sel] = fields[k][1][sel]
    cloud = warped(n, rng, 3, 6, 0.3)
    white = col((0.87, 0.85, 0.81), n)
    white = lerp(white, col((0.72, 0.71, 0.70), n), smooth(0.35, 0.75, cloud) * 0.55)
    white = lerp(white, col((0.46, 0.46, 0.48), n), np.clip(v_big * 0.55 + v_fine * 0.45, 0, 1))
    blk = col((0.03, 0.03, 0.035), n)
    blk = lerp(blk, col((0.10, 0.095, 0.09), n), smooth(0.4, 0.8, cloud) * 0.6)
    blk = lerp(blk, col((0.82, 0.81, 0.77), n), np.clip(v_big * 0.7 + v_fine * 0.6, 0, 1))
    base = np.where(black[..., None], blk, white)

    # fughe: 4 mm su 60 cm di piastrella
    gw = max(2, int(n / 1.2 * 0.004))
    lx, ly = x % cell, y % cell
    edge = np.minimum(np.minimum(lx, cell - 1 - lx), np.minimum(ly, cell - 1 - ly)).astype(F)
    grout = 1 - smooth(gw * 0.5, gw * 1.6, edge)
    bevel = smooth(0, gw * 4, edge)                      # spigolo appena smussato
    # sporco: piu' vicino alle fughe e a chiazze grandi
    dirt_big = smooth(0.55, 0.85, fbm(n, 3, 5, rng))
    dirt_edge = (1 - smooth(gw, gw * 22, edge)) * 0.5
    dirt = np.clip(dirt_big * 0.45 + dirt_edge, 0, 1)
    scr = scratches(n, 350, rng, (0.01, 0.05), 1)
    scuff = smooth(0.6, 0.9, fbm(n, 8, 4, rng)) * 0.6      # zone opacizzate dal passaggio
    base = lerp(base, col((0.20, 0.18, 0.15), n), dirt * 0.35)
    base = lerp(base, col((0.62, 0.60, 0.57), n), scr * np.where(black, 0.25, 0.04))
    base = lerp(base, col((0.13, 0.12, 0.11), n), grout)

    h = bevel * (1 - grout) - scr * 0.02 + (fbm(n, 16, 3, rng) - 0.5) * 0.01
    nrm = normals(h, 9.0)
    smooth_ = np.where(black, 0.88, 0.84) - scuff * 0.35 - dirt * 0.25 - scr * 0.35
    smooth_ = smooth_ * (1 - grout) + 0.15 * grout
    ao = 1 - grout * 0.45 - dirt_edge * 0.15
    save("marmo_pavimento", base, nrm, np.zeros((n, n), F), ao, smooth_)


# the veined floor and the slab below are built from these helpers
VEIN_K = (0.8, 1.7)        # veins per tile across a free-standing tile: one or two long ones, not a fingerprint
VEIN_TURB = 0.20           # how far a vein wanders from its straight stripe, in stripe periods (more makes closed contour rings)
_PERIODIC_K = [(3, 2), (2, 3), (4, 1), (1, 4), (3, -2), (2, -3), (4, -1), (1, -4), (5, 2), (2, 5), (5, -2), (2, -5)]


def _kvec(rng, periodic, kscale):
    """Stripes per tile along x and y for one family of veins. Integers when the texture itself must repeat."""
    if periodic:
        k = _PERIODIC_K[int(rng.integers(0, len(_PERIODIC_K)))]
        return (k[0] * kscale, k[1] * kscale)
    big_k, th = rng.uniform(*VEIN_K) * kscale, rng.uniform(0.0, np.pi)
    return (big_k * np.cos(th), big_k * np.sin(th))


def _vein_family(ts, rng, kvec, turb_amp, turb_band, jitter_amp, jitter_band):
    """One family of veins: parallel stripes bent by slow turbulence (turb_amp in stripe periods) and roughened by fine jitter.
    The zero crossings of the returned sine field are the vein centres."""
    v, u = np.mgrid[0:ts, 0:ts].astype(F) / ts
    turb = tl.gauss_field(ts, rng, turb_band[0], turb_band[1], 1.4) * turb_amp
    jit = tl.gauss_field(ts, rng, jitter_band[0], jitter_band[1], 0.6) * jitter_amp
    return np.sin(2 * np.pi * (kvec[0] * u + kvec[1] * v + turb + jit + rng.random())).astype(F)


def _banded(ts, rng, kvec, s, periodic=False):
    """Soft cloud that runs along the veins: a random profile across the stripe direction. Wide bands (half the vein frequency) for a
    free-standing tile; with ``periodic`` the bands have the veins' own period, because half of an odd number of stripes per tile
    does not come back to where it started and leaves a seam."""
    v, u = np.mgrid[0:ts, 0:ts].astype(F) / ts
    turb = tl.gauss_field(ts, rng, 1 * s, 3 * s, 1.4)
    ph = (kvec[0] * u + kvec[1] * v) * (1.0 if periodic else 0.5) + 0.10 * turb
    prof = np.zeros((ts, ts), F)
    for j, amp in ((1, 1.0), (2, 0.7), (3, 0.45)):
        prof += amp * np.sin(2 * np.pi * (j * ph + rng.random()))
    return tl.zs(prof)


def _carrara(ts, rng, mm_per_px, kscale=1, periodic=False, vein_width=1.3):
    """Polished white marble (Carrara): soft grey bands that run along long crisp veins, hairline veinlets branching off them.
    ts px square, mm_per_px the size of a pixel; kscale multiplies the vein frequency for a bigger slab. Returns colour, smoothness."""
    px = 1.0 / mm_per_px
    g, s = tl.gauss_field, kscale
    k = _kvec(rng, periodic, s)
    bands = _banded(ts, rng, k, s, periodic)
    clouds = tl.zs(0.75 * bands + 0.45 * g(ts, rng, 1 * s, 6 * s, 1.2))
    mottle = g(ts, rng, 14 * s, ts // 3, 0.4)
    base = np.array([0.855, 0.845, 0.815], F) * (1 + 0.030 * clouds + 0.012 * mottle)[..., None]
    f1 = _vein_family(ts, rng, k, VEIN_TURB, (1 * s, 3 * s), 0.008, (8 * s, 30 * s))
    width = (2.0 + 2.2 * tl.smooth(-0.2, 1.6, g(ts, rng, 2 * s, 8 * s, 1.0))) * px * vein_width
    gate = tl.smooth(-0.7, 0.35, g(ts, rng, 1 * s, 3 * s, 1.4))
    faint = 0.45 + 0.55 * tl.smooth(-1.0, 1.0, g(ts, rng, 2 * s, 8 * s, 1.0))
    main = tl.contour(f1, width) * gate * faint
    k2 = _kvec(rng, periodic, s)
    f2 = _vein_family(ts, rng, k2, 0.9 * VEIN_TURB, (1 * s, 4 * s), 0.012, (10 * s, 40 * s))
    near = tl.smooth(0.02, 0.15, tl.blur(main, 13 * px))
    gate2 = tl.smooth(-0.5, 0.5, g(ts, rng, 2 * s, 8 * s, 1.0))
    fine = tl.contour(f2, (1.4 + 1.0 * tl.smooth(-1, 1, g(ts, rng, 4 * s, 20 * s, 1.0))) * px) * near * gate2
    tone = tl.smooth(-1.0, 1.0, g(ts, rng, 2 * s, 8 * s, 1.0))
    vein_col = tl.mix((0.46, 0.48, 0.53), (0.70, 0.70, 0.72), tone)
    a = np.clip(main * 0.85 + fine * 0.55, 0, 1)
    img = tl.mix(base, vein_col, a)
    band = np.clip(tl.blur(main, 8 * px) * 3.0, 0, 1)
    img = tl.mix(img, (0.72, 0.72, 0.73), band * 0.30)
    sm = 0.87 - 0.07 * a - 0.04 * tl.smooth(0.3, 1.8, mottle)
    return img, sm.astype(F)


def _marquina(ts, rng, mm_per_px, kscale=1, periodic=False):
    """Polished black marble (Nero Marquina): near-black with long white calcite veins and a network of healed fractures that
    breaks off and starts again. Returns colour, smoothness."""
    px = 1.0 / mm_per_px
    g, s = tl.gauss_field, kscale
    clouds = g(ts, rng, 1 * s, 6 * s, 1.3)
    base = tl.mix((0.024, 0.025, 0.029), (0.050, 0.051, 0.056), tl.smooth(0.3, 2.0, clouds))
    white = np.zeros((ts, ts), F)
    # one long family
    k = _kvec(rng, periodic, s)
    f = _vein_family(ts, rng, k, VEIN_TURB, (1 * s, 3 * s), 0.008, (8 * s, 30 * s))
    width = (1.6 + 2.2 * tl.smooth(0.0, 1.8, g(ts, rng, 2 * s, 10 * s, 1.0))) * px
    gate = tl.smooth(-0.3, 0.6, g(ts, rng, 1 * s, 3 * s, 1.4))
    white = np.maximum(white, tl.contour(f, width) * gate * 0.95)
    # the network of fractures healed with calcite: borders of a perturbed Voronoi diagram, only some of them visible
    cells = max(3, int(round(ts * mm_per_px / 95.0)))
    d1, d2, _, _, _ = tl.voronoi(ts, cells, rng, 0.9)
    y, x = np.mgrid[0:ts, 0:ts].astype(F)
    wx, wy = g(ts, rng, 6 * s, 24 * s, 0.8) * 3.0 * px / 1.0 * 1.2, g(ts, rng, 6 * s, 24 * s, 0.8) * 3.0 * px * 1.2
    edge = tl.sample(d2 - d1, x + wx, y + wy) * (ts / cells) * 0.5          # about the distance to the border in px
    w_net = (1.2 + 1.4 * tl.smooth(0.0, 1.8, g(ts, rng, 2 * s, 10 * s, 1.0))) * px
    net = 1 - tl.smooth(w_net * 0.35, w_net * 0.85, edge)
    gate_n = tl.smooth(0.0, 0.9, g(ts, rng, 1 * s, 3 * s, 1.4) + 0.1) * tl.smooth(-0.2, 1.2, g(ts, rng, 3 * s, 14 * s, 0.8) + 0.3)
    white = np.maximum(white, net * gate_n * 0.9)
    chalk = tl.smooth(3.0, 3.6, g(ts, rng, 10 * s, 80 * s, 0.3)) * 0.6
    white = np.clip(white + chalk, 0, 1)
    img = tl.mix(base, (0.84, 0.83, 0.79), white)
    img = tl.mix(img, (0.26, 0.26, 0.27), np.clip(tl.blur(white, 2.5 * px), 0, 1) * 0.30 * (1 - white))
    sm = 0.91 - 0.06 * white - 0.04 * tl.smooth(0.3, 1.8, clouds)
    return img, sm.astype(F)


def marmo_scacchiera_venato(n=2048):
    """Veined hotel floor (the other marble floor, alternating with the classic one room by room): 4 x 4 polished marble tiles of 60 cm (white Carrara, black Marquina) on a 2.4 m repetition, each tile cut from
    its own stone, tight joints with a little grime, and a dull haze where feet and wheels wore the polish."""
    rng = np.random.default_rng(31)
    cells = 4
    ts = n // cells
    mm = 2400.0 / n
    img = np.zeros((n, n, 3), F)
    sm = np.zeros((n, n), F)
    for ty in range(cells):
        for tx in range(cells):
            black_tile = (tx + ty) % 2 == 1
            t_img, t_sm = (_marquina if black_tile else _carrara)(ts, rng, mm)
            sl = (slice(ty * ts, (ty + 1) * ts), slice(tx * ts, (tx + 1) * ts))
            img[sl], sm[sl] = t_img, t_sm
    cx, cy, lx, ly, edge = tl.grid_cells(n, cells)
    black = (cx + cy) % 2 == 1
    gw = 2.4 / mm                                                 # 2.4 mm joints
    grout = 1 - tl.smooth(gw * 0.35, gw * 0.9, edge)
    bevel = 1 - tl.smooth(0.0, gw * 1.2, edge)
    grime = 1 - tl.smooth(gw * 0.6, gw * 5.0, edge)               # dirt creeping out of the joints
    dirt = tl.smooth(1.0, 2.4, tl.gauss_field(n, rng, 2, 8, 1.3))
    haze = tl.smooth(0.2, 2.2, tl.gauss_field(n, rng, 6, n // 8, 0.8))      # polish worn dull in small patches
    scratch = tl.strokes(n, rng, 500, (30, 140), 0.9)
    img = tl.mix(img, (0.28, 0.25, 0.20), np.clip(grime * 0.22 + np.where(black, 0.02, 0.10) * dirt, 0, 0.5))
    img = tl.mix(img, (0.50, 0.50, 0.50), scratch * np.where(black, 0.10, 0.02))
    img = tl.mix(img, (0.10, 0.095, 0.085), grout)
    sm = sm * (1 - 0.10 * haze) - 0.20 * scratch
    sm = sm * (1 - grout) + 0.12 * grout
    h = -1.0 * grout - 0.35 * bevel
    ao = 1 - 0.5 * grout - 0.10 * grime
    save_mm("marmo_pavimento_venato", match_luminance(img, 0.455), h, sm, ao, mm)


def marmo_bianco(n=1024):
    """Solid white marble for columns, stairs and the desk: a 2 m slab of Carrara, soft grey bands with crisp veins along them, the stone
    of the veined floor."""
    rng = np.random.default_rng(37)
    mm = 2000.0 / n
    img, sm = _carrara(n, rng, mm, kscale=1, periodic=True, vein_width=1.8)
    dirt = tl.smooth(1.0, 2.4, tl.gauss_field(n, rng, 2, 8, 1.3))
    haze = tl.smooth(0.2, 2.2, tl.gauss_field(n, rng, 6, n // 8, 0.8))
    scratch = tl.strokes(n, rng, 160, (20, 90), 0.8)
    img = tl.mix(img, (0.30, 0.27, 0.22), dirt * 0.14)
    sm = sm * (1 - 0.12 * haze) - 0.2 * scratch
    h = 0.04 * tl.gauss_field(n, rng, 60, n // 2, 0.3)
    save_mm("marmo_bianco", match_luminance(img, 0.783), h, sm, 1 - 0.08 * dirt, mm)


def damasco(n=1024):
    """Woven burgundy wallpaper with 64 cm repeat."""
    scan_set("damasco", n, (0.341272, 0.12862, 0.100824), 9.0, 0.28, 0.08)


def noce(n=1024):
    """Dark walnut for panelling, furniture and the stage."""
    scan_set("noce", n, (0.131019, 0.074364, 0.038717), 9.5, 0.53, 0.09)


def intonaco(n=1024):
    """A warm grey lime plaster for the kit wall tints."""
    scan_set("intonaco", n, (0.579535, 0.553158, 0.497227), 12.0, 0.19, 0.08)


def moquette(n=1024):
    """Wool carpet with a 1 m repeat."""
    scan_set("moquette", n, (0.356898, 0.062962, 0.060462), 8.0, 0.1, 0.04)


def ottone(n=512):
    """Antique brass with a fine directional brush."""
    scan_set("ottone", n, (0.618523, 0.471420, 0.222447), 6.0, 0.57, 0.045, metal=0.99)


def acciaio(n=512):
    """Steel with dense fine abrasion."""
    scan_set("acciaio", n, (0.544541, 0.554246, 0.573936), 6.0, 0.53, 0.042, metal=0.95)


def velluto(n=512):
    """Neutral velvet that the room kit tints for curtains and upholstery."""
    scan_set("velluto", n, (0.758220, 0.758220, 0.758220), 7.0, 0.08, 0.025)


def cuoio(n=1024):
    """Luggage leather from a GPT Image tile, with relief limited to the fine grain."""
    source = Path(__file__).resolve().parent / "materials" / "cuoio_scan.png"
    with Image.open(source) as scan:
        base = np.asarray(scan.convert("RGB").resize((n, n), Image.Resampling.LANCZOS), dtype=F) / 255
    base = match_luminance(base, 0.1708)
    lum = base @ np.array((0.2126, 0.7152, 0.0722), dtype=F)
    grain = blur(lum, 1) - blur(lum, 5)
    wear = smooth(0.145, 0.195, blur(lum, 8))
    ao = 1 - np.clip(-grain * 2.5, 0, 0.12)
    save("cuoio", base, normals(grain, 5.4), np.zeros((n, n), F), ao, 0.34 + 0.15 * wear)


def guanto(n=512):
    """Cuoio dei guanti del giocatore: grana fine e fitta, pori, pieghe corte e incrociate, lucido dove la pelle si consuma.
    Grigio (la tinta la da' il materiale Mani_Guanto)."""
    rng = np.random.default_rng(91)
    d1, d2, _ = voronoi(n, 110, rng)
    grain = smooth(0.0, 0.10, d2 - d1)
    pores = smooth(0.78, 1.0, perlin(n, 192, rng) * 0.5 + 0.5)
    # pieghe corte e spezzate (non linee continue): creste di un rumore, mascherate da un altro rumore
    creases = (1 - smooth(0.0, 0.030, np.abs(perlin(n, 18, rng)))) * smooth(0.45, 0.72, fbm(n, 6, 3, rng))
    fine = (1 - smooth(0.0, 0.050, np.abs(perlin(n, 40, rng, 20)))) * smooth(0.40, 0.80, fbm(n, 10, 3, rng))
    wear = smooth(0.55, 0.9, fbm(n, 4, 5, rng))
    g = 0.62 + 0.10 * grain + 0.16 * wear - 0.12 * creases - 0.05 * fine
    base = np.repeat(g[..., None], 3, -1) * np.array([1.0, 0.95, 0.90], F)
    h = grain * 0.22 - creases * 0.28 - fine * 0.12 - pores * 0.05
    smooth_ = 0.36 + 0.26 * wear - 0.16 * creases + 0.05 * grain
    save("guanto", base, normals(h, 3.0), np.zeros((n, n), F), 1 - creases * 0.35 - fine * 0.1, smooth_)


def giacca(n=1024):
    """Tela della giacca del giocatore: armatura a saia 2/2 (coste diagonali), fili con fiammature, peluria, usura sbiadita.
    Grigio (la tinta la da' il materiale Mani_Manica). 128 fili per ripetizione."""
    rng = np.random.default_rng(97)
    y, x = (np.mgrid[0:n, 0:n].astype(F) + 0.5) / n
    T = 128
    u, v = x * T, y * T
    warp = np.sin(np.pi * u) ** 2
    weft = np.sin(np.pi * v) ** 2
    diag = np.sin(2 * np.pi * (u + v) / 4.0) * 0.5 + 0.5          # costa della saia: periodo 4 fili, chiude sui bordi (T multiplo di 4)
    slub = perlin(n, 16, rng, 128) * 0.5 + 0.5                     # fiammature lungo il filo di trama
    fuzz = perlin(n, 256, rng) * 0.5 + 0.5
    # niente macchie d'usura: la ripetizione e' di 9 cm e sulla manica diventavano pois; l'usura la fanno le pieghe e la luce
    wear = smooth(0.50, 0.92, fbm(n, 3, 5, rng)) * 0.15
    h = 0.42 * diag + 0.18 * warp + 0.18 * weft + 0.14 * slub + 0.08 * fuzz
    g = 0.56 + 0.10 * (diag - 0.5) + 0.07 * (slub - 0.5) + 0.05 * (fuzz - 0.5) + 0.16 * wear
    base = np.repeat(g[..., None], 3, -1) * np.array([1.0, 0.98, 0.94], F)
    ao = 0.82 + 0.18 * h
    save("giacca", base, normals(h, 2.2), np.zeros((n, n), F), ao, 0.10 + 0.06 * diag + 0.04 * wear)


def rinforzo(n=512):
    """Gomma dei paranocche e del cinturino: buccia d'arancia fine, opaca, grigio scuro."""
    rng = np.random.default_rng(101)
    peel = fbm(n, 48, 3, rng)
    dots = perlin(n, 160, rng) * 0.5 + 0.5
    h = peel * 0.35 + dots * 0.20
    base = np.repeat((0.50 + 0.10 * peel)[..., None], 3, -1) * np.array([0.98, 0.99, 1.0], F)
    save("rinforzo", base, normals(h, 1.6), np.zeros((n, n), F), np.ones((n, n), F), 0.20 + 0.10 * peel)


def forme(n=512):
    """Forme in scala di grigi (alfa) per pozzanghere e macchie: bordo irregolare e sfumato."""
    rng = np.random.default_rng(71)
    y, x = (np.mgrid[0:n, 0:n].astype(F) + 0.5) / n
    r = np.hypot(x - 0.5, y - 0.5) * 2
    for name, rough, rim in (("pozzanghera", 0.35, 0.0), ("macchia", 0.5, 0.45)):
        noise = fbm(n, 4, 5, rng)
        shape = 1 - smooth(0.55, 0.75, r + (noise - 0.5) * rough * 1.6)
        if rim > 0:   # alone d'acqua: piu' scuro sul bordo
            edge = np.exp(-((r + (noise - 0.5) * rough * 1.6 - 0.66) / 0.05) ** 2)
            shape = np.clip(shape * 0.55 + edge * rim + (fbm(n, 16, 3, rng) - 0.5) * 0.2 * shape, 0, 1)
        img = np.zeros((n, n, 4), F)
        img[..., :3] = 1.0
        img[..., 3] = shape
        Image.fromarray((img * 255 + 0.5).astype(np.uint8)).save(OUT / f"{name}.png")
        print(f"{name}: {n}px")
    # sporco alla base dei muri: sfuma dal basso verso l'alto con bordo irregolare
    noise = fbm(n, 4, 5, rng)
    grad = 1 - smooth(0.0, 0.9, (1 - y) * 1.0 + (noise - 0.5) * 0.4)
    img = np.zeros((n, n, 4), F)
    img[..., :3] = 1.0
    img[..., 3] = np.clip(grad * (0.7 + 0.3 * fbm(n, 16, 3, rng)), 0, 1)
    Image.fromarray((img * 255 + 0.5).astype(np.uint8)).save(OUT / "sporco_base.png")
    print("sporco_base")


def _nz(a):
    """Normalizza un campo di rumore a 0..1."""
    return (a - a.min()) / (a.max() - a.min() + 1e-9)


def linoleo(n=1024):
    """A sage linoleum sheet with fine pressed granules."""
    scan_set("linoleo", n, (0.529217, 0.591704, 0.547921), 4.5, 0.23, 0.09)


def vernice_verde(n=1024):
    """Hospital-green oil paint for the lower part of walls, 2 m per repetition, semi-gloss: faint horizontal brush marks, orange
    peel, scuffs and scrapes from trolleys, ragged chips down to the cream undercoat. Nothing depends on the height above the
    floor, so the tile repeats without a seam (the old one had a damp gradient that jumped every 2 m)."""
    rng = np.random.default_rng(73)
    g = tl.gauss_field
    mm = 2000.0 / n
    brush = g(n, rng, 4, n // 3, 0.5, aniso=(24, 1))
    peel = g(n, rng, 50, n // 2, 0.3)
    mott = g(n, rng, 1, 5, 1.2)
    base = tl.rgb((0.395, 0.545, 0.460), n) * (1 + 0.016 * brush + 0.015 * peel + 0.030 * mott)[..., None]
    scuff = tl.strokes(n, rng, 70, (20, 90), 2.2, curve=1.2, weight=(0.3, 0.9))
    scrape = tl.strokes(n, rng, 170, (10, 60), 0.8, direction=0.0, spread=0.7, weight=(0.3, 0.9))
    base = tl.mix(base, (0.28, 0.38, 0.32), scuff * 0.30)
    base = tl.mix(base, (0.66, 0.72, 0.64), scrape * 0.20)
    pf = tl.zs(g(n, rng, 2, 6, 1.2) + 0.8 * g(n, rng, 12, 70, 0.5))
    chip = tl.smooth(2.0, 2.45, pf)
    lip = np.exp(-(((pf - 2.0) / 0.10) ** 2))
    base = tl.mix(base, (0.70, 0.68, 0.60), chip * 0.75)
    base = tl.mix(base, (0.20, 0.27, 0.23), lip * 0.40)
    h = 0.10 * brush + 0.05 * peel - 0.9 * chip + 0.2 * lip - 0.25 * scrape
    sm = 0.32 + 0.02 * brush - 0.12 * scuff - 0.22 * chip - 0.06 * scrape
    save_mm("vernice_verde", base, h, sm, 1 - 0.18 * chip - 0.05 * scuff, mm, relief=1.4)


def ruggine(n=1024):
    """Pale painted iron with local oxidation."""
    scan_set("ruggine", n, (0.537615, 0.458496, 0.383585), 13.0, 0.29, 0.10, oxidized_paint=True)


def anteprima(path):
    names = ["marmo_pavimento", "marmo_pavimento_venato", "marmo_bianco", "damasco", "noce", "intonaco", "moquette", "ottone", "acciaio", "velluto"]
    tiles = []
    for nm in names:
        b = Image.open(OUT / f"{nm}_base.png").convert("RGB").resize((256, 256), Image.LANCZOS)
        nr = Image.open(OUT / f"{nm}_normal.png").convert("RGB").resize((256, 256), Image.LANCZOS)
        mk = Image.open(OUT / f"{nm}_mask.png").getchannel("A").convert("RGB").resize((256, 256), Image.LANCZOS)
        row = Image.new("RGB", (256 * 3 + 8, 256), (0, 0, 0))
        row.paste(b, (0, 0)); row.paste(nr, (260, 0)); row.paste(mk, (520, 0))
        tiles.append(row)
    sheet = Image.new("RGB", (tiles[0].width * 3 + 16, 264 * ((len(tiles) + 2) // 3)), (0, 0, 0))
    for i, t in enumerate(tiles):
        sheet.paste(t, ((i % 3) * (t.width + 8), (i // 3) * 264))
    sheet.save(path)
    print(path, sheet.size)


if __name__ == "__main__":
    preview = None
    rest = []
    it = iter(sys.argv[1:])
    for a in it:
        if a == "--anteprima":
            preview = next(it)
        else:
            rest.append(a)
    # "--solo damasco,noce": rigenera solo questi
    only = None
    if "--solo" in rest:
        k = rest.index("--solo")
        only = set(rest[k + 1].split(","))
        rest = rest[:k] + rest[k + 2:]
    if rest:
        OUT = Path(rest[0])
    for fn in (marmo_scacchiera, marmo_scacchiera_venato, marmo_bianco, damasco, noce, intonaco, moquette, ottone, acciaio, velluto, cuoio, forme, linoleo, vernice_verde, ruggine,
               guanto, giacca, rinforzo):
        if only is None or fn.__name__ in only:
            fn()
    if preview:
        anteprima(preview)
