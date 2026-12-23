"""Image maths on numpy arrays. Runs inside Blender (bpy for files) and in plain Python (Pillow for files).
Images are float32, rows top to bottom, values 0..1 as stored in the file (sRGB for colour)."""
import math
import numpy as np

try:
    import bpy
except ImportError:          # plain Python: the preview tools
    bpy = None
try:
    from PIL import Image
except ImportError:          # Blender's Python has no Pillow
    Image = None


def load_rgba(path):
    if Image is not None:
        return np.asarray(Image.open(path).convert('RGBA'), dtype=np.float32) / 255.0
    im = bpy.data.images.load(path, check_existing=False)
    w, h = im.size
    buf = np.empty(w * h * 4, np.float32)
    im.pixels.foreach_get(buf)
    bpy.data.images.remove(im)
    return np.ascontiguousarray(buf.reshape(h, w, 4)[::-1])


def save_png(path, arr, srgb=True):
    arr = np.clip(arr, 0.0, 1.0)
    if arr.ndim == 2:
        arr = np.repeat(arr[:, :, None], 3, 2)
    if Image is not None:
        Image.fromarray((arr * 255.0 + 0.5).astype(np.uint8)).save(path, compress_level=4)
        return
    h, w, c = arr.shape
    if c == 3:
        arr = np.concatenate([arr, np.ones((h, w, 1), np.float32)], 2)
    im = bpy.data.images.new('forge_out', w, h, alpha=True, float_buffer=False)
    im.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    im.alpha_mode = 'STRAIGHT'
    im.pixels.foreach_set(np.ascontiguousarray(arr[::-1], dtype=np.float32).ravel())
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)


# ---------------------------------------------------------------- filters
def _box(a, r, axis):
    if r <= 0:
        return a
    pad = [(0, 0)] * a.ndim
    pad[axis] = (r + 1, r)
    c = np.cumsum(np.pad(a, pad, mode='edge'), axis=axis, dtype=np.float64)
    n = a.shape[axis]
    hi = np.take(c, np.arange(2 * r + 1, 2 * r + 1 + n), axis=axis)
    lo = np.take(c, np.arange(0, n), axis=axis)
    return ((hi - lo) / (2 * r + 1)).astype(np.float32)


def _box_radii(sigma, n=3):
    w = math.sqrt(12.0 * sigma * sigma / n + 1.0)
    wl = int(math.floor(w))
    if wl % 2 == 0:
        wl -= 1
    m = round((12.0 * sigma * sigma - n * wl * wl - 4 * n * wl - 3 * n) / (-4.0 * wl - 4.0))
    return [((wl if i < m else wl + 2) - 1) // 2 for i in range(n)]


def gauss(a, sigma):
    """Gaussian blur (three box passes)."""
    if sigma < 0.35:
        return a
    a = a.astype(np.float32, copy=False)
    for r in _box_radii(sigma):
        a = _box(_box(a, r, 0), r, 1)
    return a


def box(a, r):
    return _box(_box(a.astype(np.float32, copy=False), r, 0), r, 1)


def dilate(mask, r):
    """Grow a mask by r pixels (square)."""
    return box(mask.astype(np.float32), r) > 1e-6 if r > 0 else mask


def erode(mask, r):
    return ~dilate(~mask, r) if r > 0 else mask


def down(a, f):
    """Shrink by a whole factor, averaging blocks."""
    if f == 1:
        return a
    h, w = a.shape[0] // f * f, a.shape[1] // f * f
    a = a[:h, :w]
    return a.reshape((h // f, f, w // f, f) + a.shape[2:]).mean((1, 3), dtype=np.float32)


def down_max(a, f):
    h, w = a.shape[0] // f * f, a.shape[1] // f * f
    return a[:h, :w].reshape(h // f, f, w // f, f).max((1, 3))


def resize(a, nh, nw):
    """Bilinear resize, blurred first when shrinking."""
    h, w = a.shape[:2]
    if (nh, nw) == (h, w):
        return a
    a = a.astype(np.float32, copy=False)
    sy, sx = h / nh, w / nw
    if max(sy, sx) > 1.05:
        a = gauss(a, 0.45 * math.sqrt(max(max(sy, sx) ** 2 - 1.0, 0.0)))
    y = np.clip((np.arange(nh) + 0.5) * sy - 0.5, 0, h - 1)
    x = np.clip((np.arange(nw) + 0.5) * sx - 0.5, 0, w - 1)
    y0 = np.floor(y).astype(np.int64); y1 = np.minimum(y0 + 1, h - 1); fy = (y - y0).astype(np.float32)
    x0 = np.floor(x).astype(np.int64); x1 = np.minimum(x0 + 1, w - 1); fx = (x - x0).astype(np.float32)
    e = (slice(None), None) + (None,) * (a.ndim - 2)
    rows = a[y0] * (1 - fy)[e[0], None][(...,) + (None,) * (a.ndim - 2)] + a[y1] * fy[:, None][(...,) + (None,) * (a.ndim - 2)]
    fxe = fx[None, :][(...,) + (None,) * (a.ndim - 2)]
    return rows[:, x0] * (1 - fxe) + rows[:, x1] * fxe


def sample(a, ys, xs):
    """Bilinear lookup of a (H,W[,C]) at float pixel positions."""
    h, w = a.shape[:2]
    ys = np.clip(ys, 0, h - 1); xs = np.clip(xs, 0, w - 1)
    y0 = np.floor(ys).astype(np.int64); x0 = np.floor(xs).astype(np.int64)
    y1 = np.minimum(y0 + 1, h - 1); x1 = np.minimum(x0 + 1, w - 1)
    fy = (ys - y0).astype(np.float32); fx = (xs - x0).astype(np.float32)
    if a.ndim == 3:
        fy = fy[..., None]; fx = fx[..., None]
    return (a[y0, x0] * (1 - fy) * (1 - fx) + a[y0, x1] * (1 - fy) * fx + a[y1, x0] * fy * (1 - fx) + a[y1, x1] * fy * fx)


def dist_in(mask, maxd):
    """For each pixel inside the mask: distance in pixels to the nearest pixel outside, capped at maxd."""
    maxd = float(maxd)
    p = np.zeros((mask.shape[0] + 2, mask.shape[1] + 2), np.float32)
    p[1:-1, 1:-1] = np.where(mask, maxd, 0.0)
    d = 1.41421356
    for _ in range(int(math.ceil(maxd)) + 1):
        m = np.minimum.reduce([p[:-2, 1:-1] + 1, p[2:, 1:-1] + 1, p[1:-1, :-2] + 1, p[1:-1, 2:] + 1,
                               p[:-2, :-2] + d, p[:-2, 2:] + d, p[2:, :-2] + d, p[2:, 2:] + d])
        new = np.minimum(p[1:-1, 1:-1], m)
        if np.array_equal(new, p[1:-1, 1:-1]):
            break
        p[1:-1, 1:-1] = new
    return p[1:-1, 1:-1].copy()


def pull_push(val, w):
    """Fill the pixels where w is 0 from the pixels where w is 1 (smoothly, any distance). val is (H,W) or (H,W,C)."""
    flat = val.ndim == 2
    if flat:
        val = val[:, :, None]
    c = (val * w[:, :, None]).astype(np.float32)
    w = w.astype(np.float32)
    levels = []
    while min(c.shape[:2]) > 1:
        levels.append((c, w))
        h, wd = c.shape[:2]
        if h % 2 or wd % 2:
            c = np.pad(c, ((0, h % 2), (0, wd % 2), (0, 0))); w = np.pad(w, ((0, h % 2), (0, wd % 2)))
            h, wd = c.shape[:2]
        c = c.reshape(h // 2, 2, wd // 2, 2, -1).sum((1, 3))
        w = w.reshape(h // 2, 2, wd // 2, 2).sum((1, 3))
        over = np.maximum(w, 1.0)
        c = c / over[:, :, None]; w = w / over
    fill = c / np.maximum(w, 1e-6)[:, :, None]
    for c, w in reversed(levels):
        up = resize(fill, c.shape[0] + c.shape[0] % 2, c.shape[1] + c.shape[1] % 2)[:c.shape[0], :c.shape[1]]
        fill = c + (1.0 - w)[:, :, None] * up
    return fill[:, :, 0] if flat else fill


def rgb_to_hsv(rgb):
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    mx = np.max(rgb[..., :3], -1); mn = np.min(rgb[..., :3], -1); d = mx - mn
    s = np.where(mx > 1e-6, d / np.maximum(mx, 1e-6), 0.0)
    dd = np.maximum(d, 1e-6)
    h = np.where(mx == r, ((g - b) / dd) % 6.0, np.where(mx == g, (b - r) / dd + 2.0, (r - g) / dd + 4.0))
    h = np.where(d < 1e-6, 0.0, h) * 60.0
    return h.astype(np.float32), s.astype(np.float32), mx.astype(np.float32)


def hsv_to_rgb(h, s, v):
    h = (h % 360.0) / 60.0
    i = np.floor(h).astype(np.int64) % 6
    f = h - np.floor(h)
    p = v * (1 - s); q = v * (1 - s * f); t = v * (1 - s * (1 - f))
    r = np.choose(i, [v, q, p, p, t, v]); g = np.choose(i, [t, v, v, q, p, p]); b = np.choose(i, [p, p, t, v, v, q])
    return np.stack([r, g, b], -1).astype(np.float32)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def luminance(rgb):
    return (rgb[..., 0] * 0.299 + rgb[..., 1] * 0.587 + rgb[..., 2] * 0.114).astype(np.float32)
