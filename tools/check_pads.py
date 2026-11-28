#!/usr/bin/env python3
"""Площадки домиков большой карты Леса теней — проверка глазами.

Берёт список BigForest из Assets/_Project/Scripts/Game/MapPads.cs, рисует у каждого места домик (тёмная постройка,
как в игре: ширина MapPads.Size·1,05, высота ·0,8, основание — точка площадки) поверх картины UI/map_wide_0.jpg
и складывает листы по 6 мест. Правило владельца (29.11): основание — на открытой земле; у дороги можно, на дороге нельзя;
лес и скалы — только позади здания; не на уступах скал, не над обрывом, не на воде, мосту, поверх нарисованных домов.
Запуск: python3 -I tools/check_pads.py [папка_вывода]   (по умолчанию build/pads)
"""
import json
import os
import re
import sys

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out_dir = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, 'build', 'pads')
os.makedirs(out_dir, exist_ok=True)

src = open(os.path.join(ROOT, 'Assets/_Project/Scripts/Game/MapPads.cs'), encoding='utf-8').read()
block = src[src.index('BigForest = {'):]
block = block[:block.index('};')]
pads = [tuple(map(float, m)) for m in re.findall(r'Vector4\(([\d.]+)f, ([\d.]+)f, ([\d.]+)f, ([\d.]+)f\)', block)]
size = float(re.search(r'const float Size = ([\d.]+)f', src).group(1))

m = Image.open(os.path.join(ROOT, 'Assets/_Project/Resources/UI/map_wide_0.jpg')).convert('RGBA')
W, H = m.size
places = {(round(p['x'], 4), round(p['y'], 4)): p['id']
          for p in json.load(open(os.path.join(ROOT, 'Assets/_Project/Resources/Maps/map_0.json'), encoding='utf-8'))['places']}
atlas = Image.open(os.path.join(ROOT, 'Assets/_Project/Resources/UI/MapObjects/objects_dark_0.png')).convert('RGBA')
AW, AH = atlas.size
house = atlas.crop((4 * AW // 5, 0, AW, AH // 4))
font = ImageFont.truetype(os.path.join(ROOT, 'Assets/_Project/Resources/Fonts/OldStandard-Bold.ttf'), 20)

w = size * (H / 1024.0) * 1.05
h = w * 0.8
tiles = []
for px, py, bx, by in pads:
    name = places.get((round(px, 4), round(py, 4)), '?')
    X, Y, BX, BY = px * W, py * H, bx * W, by * H
    ox, oy = X - 300, Y - 260
    tile = m.crop((int(ox), int(oy), int(ox) + 600, int(oy) + 500)).copy()
    tile.alpha_composite(house.resize((int(w), int(h))), (int(BX - w / 2 - ox), int(BY - h * 0.9 - oy)))
    d = ImageDraw.Draw(tile)
    d.ellipse((X - ox - 7, Y - oy - 7, X - ox + 7, Y - oy + 7), outline=(0, 255, 255), width=3)
    d.rectangle((0, 0, 600, 24), fill=(0, 0, 0))
    d.text((4, 1), name if name != '?' else f'? ({px}, {py}) — нет такого места', font=font, fill=(255, 255, 255))
    tiles.append(tile.convert('RGB'))

for b in range(0, len(tiles), 6):
    sheet = Image.new('RGB', (1800, 1000))
    for i, t in enumerate(tiles[b:b + 6]):
        sheet.paste(t, ((i % 3) * 600, (i // 3) * 500))
    sheet.save(os.path.join(out_dir, f'pads_{b // 6 + 1}.png'))
print(f'{len(pads)} площадок → {out_dir}')
