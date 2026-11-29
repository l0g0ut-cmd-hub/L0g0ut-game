#!/usr/bin/env python3
"""Убирает белый фон из атласов, сгенерированных на белом (ореолы, белые дыры между фигурами, белые точки).
Запуск: python3 -I tools/clean_white_fringe.py [--holes] файл.png [...]  (--holes — ещё и белые дыры внутри: только для отрядов neutrals)  — файлы перезаписываются (оригинал — в git)."""
import sys
import numpy as np
from PIL import Image
from scipy import ndimage

def clean(path, holes=False):
    a = np.array(Image.open(path).convert('RGBA')).astype(np.float32)
    R, G, B, A = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    mx = np.maximum(np.maximum(R, G), B); mn = np.minimum(np.minimum(R, G), B); S = (mx - mn) / np.maximum(mx, 1)
    before = (A > 40).sum()
    # 1. белое, связанное с прозрачностью
    white = (mx > 195) & (S < 0.16) & (A > 10)
    lab, n = ndimage.label(white)
    touch = np.unique(lab[ndimage.binary_dilation(A < 20, iterations=2) & white])
    A[np.isin(lab, touch[touch > 0])] = 0
    # 2. чисто-белые пятна ≥25 пикс. (дыры между фигурами) — только с --holes: на рудниках это вода, сталь, рис
    white = (mx > 218) & (S < 0.09) & (A > 10)
    lab, n = ndimage.label(white)
    if n and holes:
        sz = ndimage.sum(white, lab, range(1, n + 1))
        A[ndimage.binary_dilation(np.isin(lab, np.where(sz >= 25)[0] + 1), iterations=1) & (mx > 185) & (S < 0.15)] = 0
    # 3. светлая кайма у края (3 прохода)
    for _ in range(3):
        light = (mx > 165) & ((mx - mn) < 50) & (A >= 40) & ndimage.binary_dilation(A < 40, iterations=2)
        A[light] = 0
    # 4. мелкие белые точки у краёв и оторванные островки
    m = (mx > 195) & ((mx - mn) < 45) & (A > 40)
    lab, n = ndimage.label(m)
    if n and holes:
        sz = ndimage.sum(m, lab, range(1, n + 1))
        small = np.isin(lab, np.where(sz < 40)[0] + 1)
        A[ndimage.binary_dilation(small & ndimage.binary_dilation(A < 40, iterations=6), iterations=1) & (mx > 150) & ((mx - mn) < 60)] = 0
    op = A > 40; lab, n = ndimage.label(op)
    if n:
        sz = ndimage.sum(op, lab, range(1, n + 1))
        A[np.isin(lab, np.where(sz < 120)[0] + 1)] = 0
    a[..., 3] = A
    Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).save(path, optimize=True)
    print(f'{path}: непрозрачных {before} → {(A > 40).sum()}')

holes = '--holes' in sys.argv
for p in sys.argv[1:]:
    if p != '--holes': clean(p, holes)
