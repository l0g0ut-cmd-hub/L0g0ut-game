#!/usr/bin/env python3
"""Проверка вертикальной центровки надписей боя по картинкам, без Unity.

Для каждой надписи: рамка надписи (в точках картинки) из Tactics.cs, по столбцу в середине рамки ищется
светлая (золотая) кромка выше и ниже середины рамки — между ними поле плашки. Печатает середину поля,
середину рамки и расхождение; |расхождение| > допуска — ОШИБКА (код выхода 1).
Запуск: python3 -I tools/check_centering.py
Держи список LABELS в согласии с Tactics.cs (DrawResult, DrawInfo, DrawBook, DrawHud).
"""
import sys
from PIL import Image

B = 'Assets/_Project/Resources/UI/Battle/'
# (картинка, имя, x, y, w, h) — рамка надписи в точках картинки; доли (0…1) пересчитываются от размера картинки
LABELS = [
    ('result_window.png', 'итог: НАШИ ПОТЕРИ', 198, 208, 393, 58),
    ('result_window.png', 'итог: ПОТЕРИ ВРАГА', 857, 208, 393, 58),
    ('result_window.png', 'итог: текст', 352, 819, 744, 60),
    ('result_window.png', 'итог: главная кнопка', 520, 932, 408, 62),
    ('recruit_window.png', 'отряд: Бойцов', 690, 795, 290, 70),
    ('recruit_window.png', 'отряд: ЗАКРЫТЬ', 1082, 795, 299, 70),
    ('recruit_window.png', 'отряд: Атака', 830, 148, 555, 68),
    ('recruit_window.png', 'отряд: Защита', 830, 273, 555, 68),
    ('recruit_window.png', 'отряд: Здоровье', 830, 398, 555, 68),
    ('recruit_window.png', 'отряд: Скорость', 830, 521, 555, 68),
    ('spell_book.png', 'книга: заголовок слева', 290, 137, 296, 57),
    ('spell_book.png', 'книга: заголовок справа', 950, 137, 288, 57),
    ('Kit/btn_secondary.png', 'плашка btn_secondary (ВЫЙТИ, ЗАКРЫТЬ книги)', .12, .22, .76, .59),
    ('Kit/btn_secondary.png', 'плашка РАУНД', .10, .20, .80, .63),
    ('Kit/count_badge.png', 'плашка count_badge (итог)', .18, .26, .64, .48),
    ('Kit/count_badge.png', 'плашка count_badge (книга)', .20, .23, .60, .52),
    ('Kit/hud_slot_label.png', 'подпись кнопки HUD', .07, .10, .86, .72),
]
TOL = 0.03   # допуск: доля высоты поля (3 % — на глаз уже не заметно)


def edge(px):
    r, g, b = px[:3]
    a = px[3] if len(px) > 3 else 255
    return a < 128 or (r > 140 and g > 90 and r + g > 300)   # золото / свет / край картинки


def main():
    bad = 0
    for img, name, x, y, w, h in LABELS:
        im = Image.open(B + img).convert('RGBA')
        W, H = im.size
        if w <= 1 and h <= 1:
            x, y, w, h = x * W, y * H, w * W, h * H
        cx, cy = int(x + w / 2), int(y + h / 2)
        res = []
        for col in (int(x + w * .3), cx, int(x + w * .7)):
            up = next((yy for yy in range(cy, -1, -1) if edge(im.getpixel((col, yy))) and edge(im.getpixel((col, max(0, yy - 1))))), 0)
            dn = next((yy for yy in range(cy, H) if edge(im.getpixel((col, yy))) and edge(im.getpixel((col, min(H - 1, yy + 1))))), H - 1)
            res.append((up, dn))
        up = sorted(r[0] for r in res)[1]; dn = sorted(r[1] for r in res)[1]   # медиана по трём столбцам
        mid = (up + dn) / 2; field = max(1, dn - up)
        off = (y + h / 2) - mid
        flag = 'ОШИБКА' if abs(off) > TOL * field else 'ок'
        if flag != 'ок': bad += 1
        print(f'{flag:6} {name:28} поле {up}…{dn} (середина {mid:.1f}), рамка {y:.1f}…{y + h:.1f} (середина {y + h / 2:.1f}), сдвиг {off:+.1f}')
    sys.exit(1 if bad else 0)


main()
