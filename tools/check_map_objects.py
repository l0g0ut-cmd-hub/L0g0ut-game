#!/usr/bin/env python3
"""Всё, что стоит на большой карте Леса теней, — разом: значки мест, домики на площадках (MapPads), объекты «Героев»
(Realm.Objs: рудники, россыпи, сундуки, нейтралы с подписью, жилища, обелиски, артефакты). Ищет наложения прямоугольников
и рисует листы для проверки глазами (правило владельца 29.11: основание — на открытой земле, у дороги можно, на дороге нельзя,
лес и скалы — только позади, не на уступах, не над обрывом, не на воде и мосту, не поверх нарисованных домов и друг друга).
Размеры — в точках карты, как в игре (высота карты 1024 точки; картина 1608 пикс.).
Запуск: python3 -I tools/check_map_objects.py [папка]   (по умолчанию build/map_objects). Код выхода 1 — есть наложения.
"""
import json
import os
import re
import sys

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, 'build', 'map_objects')
os.makedirs(out, exist_ok=True)
G = os.path.join(ROOT, 'Assets/_Project/Scripts/Game')
m = Image.open(os.path.join(ROOT, 'Assets/_Project/Resources/UI/map_wide_0.jpg')).convert('RGBA')
W, H = m.size
K = H / 1024.0   # пикселей картины на точку карты
font = ImageFont.truetype(os.path.join(ROOT, 'Assets/_Project/Resources/Fonts/OldStandard-Bold.ttf'), 18)

data = json.load(open(os.path.join(ROOT, 'Assets/_Project/Resources/Maps/map_0.json'), encoding='utf-8'))
items = []   # (имя, вид, x0, y0, x1, y1) в пикселях картины
for p in data['places']:
    s = 74 if p['id'] == 'Z' else 46 if p['id'] == 'S' else 52
    X, Y = p['x'] * W, p['y'] * H
    items.append((p['id'], 'значок', X - s * K / 2, Y - s * K / 2, X + s * K / 2, Y + s * K / 2))

src = open(os.path.join(G, 'MapPads.cs'), encoding='utf-8').read()
blk = src[src.index('BigForest = {'):]; blk = blk[:blk.index('};')]
ids = {(round(p['x'], 4), round(p['y'], 4)): p['id'] for p in data['places']}
for px, py, bx, by in [tuple(map(float, t)) for t in re.findall(r'Vector4\(([\d.]+)f, ([\d.]+)f, ([\d.]+)f, ([\d.]+)f\)', blk)]:
    tag = 'Open'
    X, Y = bx * W, by * H
    items.append((ids.get((round(px, 4), round(py, 4)), '?') + ':дом', 'домик', X, Y))
tags = re.search(r'BigTag = \{ ([^}]*) \}', src)
tags = [t.strip() for t in tags.group(1).split(',')] if tags else []
fixed = []
for i, it in enumerate(items):
    if it[1] != 'домик':
        fixed.append(it); continue
    k = sum(1 for o in items[:i] if o[1] == 'домик')
    t = tags[k] if k < len(tags) else 'Open'
    size = (116 if t != 'Open' else 96) * K   # постройка атласа: ячейка-квадрат, основание (0,5; 0,948); видимая часть ~0,8 ячейки
    X, Y = it[2], it[3]
    fixed.append((it[0] + ('' if t == 'Open' else ' [' + t + ']'), 'домик', X - size * 0.4, Y - size * 0.86, X + size * 0.4, Y + size * 0.04))
items = fixed

rs = open(os.path.join(G, 'Realm.cs'), encoding='utf-8').read()
SIZES = {0: (70, 56), 1: (52, 42), 2: (52, 42), 3: (66, 53), 4: (74, 59), 5: (60, 48), 6: (40, 40)}
KIND = {0: 'рудник', 1: 'россыпь', 2: 'сундук', 3: 'нейтралы', 4: 'жилище', 5: 'обелиск', 6: 'артефакт'}
objs = re.findall(r'new Obj\((\d+), (\d+), ([\d.]+)f, ([\d.]+)f, ([\d.]+)f, ([\d.]+)f\),\s*// (\S+)', rs)
for i, (k, c, x, y, ax, ay, tag) in enumerate(objs):
    k = int(k); c = int(c)
    X, Y = float(x) * W, float(y) * H
    atlas = None
    if k == 0: atlas = 116
    elif k == 5: atlas = 96
    elif k == 4 and c in (2, 3, 4, 5): atlas = 96 if c == 2 else 116
    if atlas:
        size = atlas * K
        items.append((f'#{i} {KIND[k]} ({tag})', KIND[k], X - size * 0.4, Y - size * 0.86, X + size * 0.4, Y + size * 0.04))
    else:
        w, h = SIZES[k]; w *= K; h *= K
        items.append((f'#{i} {KIND[k]} ({tag})', KIND[k], X - w / 2, Y - h * 0.9, X + w / 2, Y + h * 0.1 + (14 * K if k == 3 else 0)))

def overlap(a, b):
    return max(0, min(a[4], b[4]) - max(a[2], b[2])) * max(0, min(a[5], b[5]) - max(a[3], b[3]))

bad = []
for i in range(len(items)):
    for j in range(i + 1, len(items)):
        a, b = items[i], items[j]
        if a[1] == 'значок' and b[0].startswith(a[0] + ':'):
            continue
        o = overlap(a, b)
        area = min((a[4] - a[2]) * (a[5] - a[3]), (b[4] - b[2]) * (b[5] - b[3]))
        if o > 0.08 * area:
            bad.append((a[0], b[0], o / area))
for a, b, f in bad:
    print(f'НАЛОЖЕНИЕ {a} ↔ {b}: {f:.0%} меньшего')

# листы: каждый объект «Героев» и домик — со всем, что вокруг
colors = {'значок': (0, 255, 255), 'домик': (255, 255, 0), 'рудник': (255, 140, 0), 'россыпь': (120, 255, 120), 'сундук': (255, 220, 120),
          'нейтралы': (255, 80, 80), 'жилище': (200, 120, 255), 'обелиск': (200, 200, 200), 'артефакт': (255, 120, 220)}
tiles = []
for it in items:
    if it[1] == 'значок':
        continue
    cx, cy = (it[2] + it[4]) / 2, (it[3] + it[5]) / 2
    ox, oy = cx - 260, cy - 190
    t = m.crop((int(ox), int(oy), int(ox) + 520, int(oy) + 380)).copy()
    d = ImageDraw.Draw(t)
    for o in items:
        if o[4] < ox or o[2] > ox + 520 or o[5] < oy or o[3] > oy + 380:
            continue
        d.rectangle((o[2] - ox, o[3] - oy, o[4] - ox, o[5] - oy), outline=colors[o[1]], width=3 if o is it else 1)
    d.rectangle((0, 0, 520, 22), fill=(0, 0, 0)); d.text((4, 1), it[0], font=font, fill=(255, 255, 255))
    tiles.append(t.convert('RGB'))
for b in range(0, len(tiles), 6):
    sheet = Image.new('RGB', (1560, 760))
    for i, t in enumerate(tiles[b:b + 6]):
        sheet.paste(t, ((i % 3) * 520, (i // 3) * 380))
    sheet.save(os.path.join(out, f'objects_{b // 6 + 1:02d}.png'))
print(f'объектов {len(items)}, наложений {len(bad)} → {out}')
sys.exit(1 if bad else 0)
