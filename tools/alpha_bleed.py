#!/usr/bin/env python3
"""Окрашивает прозрачные пиксели цветом соседних непрозрачных (alpha bleed).

Под прозрачностью в атласах, сгенерированных на белом, остаётся белый RGB. На устройстве фильтрация текстуры
и mip-уровни подмешивают его к краю — вокруг фигур вылезают белые ошмётки. Альфа не меняется, вид на ПК тот же.
  python3 tools/alpha_bleed.py <png> [<png> …]
"""
import sys
import numpy as np
from PIL import Image, ImageFilter

def bleed(path):
    im = Image.open(path).convert("RGBA"); a = np.asarray(im).astype(np.float32)
    rgb, al = a[..., :3], a[..., 3]
    known = al >= 200                       # надёжный цвет — только почти непрозрачные пиксели
    acc = rgb * known[..., None]; w = known.astype(np.float32)
    out = rgb.copy(); filled = known.copy()
    k = np.ones((3, 3), np.float32)
    for _ in range(64):                      # растим цвет наружу по кольцу за проход
        if filled.all(): break
        s = np.zeros_like(acc); n = np.zeros_like(w)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                s += np.roll(np.roll(acc, dy, 0), dx, 1); n += np.roll(np.roll(w, dy, 0), dx, 1)
        new = (~filled) & (n > 0)
        out[new] = s[new] / n[new][:, None]
        acc[new] = out[new]; w[new] = 1; filled |= new
    # полупрозрачные края: их RGB тоже берём от плотного цвета (белый ореол уходит)
    semi = (al > 0) & (al < 200)
    mix = np.clip((al[..., None] - 0) / 200.0, 0, 1)
    out[semi] = (rgb * mix + out * (1 - mix))[semi]
    res = np.dstack([np.clip(out, 0, 255), al]).astype(np.uint8)
    Image.fromarray(res, "RGBA").save(path, optimize=True)
    print("ok", path)

for p in sys.argv[1:]: bleed(p)
