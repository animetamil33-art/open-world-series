#!/usr/bin/env python3
"""Measure the shore foam band's width in a frame, the way main and the worker both measure it.

Near-white = every channel above 225. Runs are vertical, over every column.
The HUD is excluded, because the compass, the clock panel and the aiming
crosshair put the same white runs in every frame and they are not the band.

usage: foam-width.py FRAME.png [FRAME.png ...]
"""
import sys
from PIL import Image

HUD = [(940, 100, 1130, 170), (1090, 0, 1280, 200), (1150, 580, 1280, 680), (625, 340, 655, 380)]


def in_hud(x, y):
    return any(a <= x <= c and b <= y <= d for a, b, c, d in HUD)


def measure(path):
    im = Image.open(path).convert('RGB')
    px = im.load()
    w, h = im.size
    runs, total = [], 0
    for x in range(w):
        y = 0
        while y < h:
            r, g, b = px[x, y]
            if r > 225 and g > 225 and b > 225 and not in_hud(x, y):
                start = y
                while y < h:
                    r, g, b = px[x, y]
                    if r > 225 and g > 225 and b > 225 and not in_hud(x, y):
                        y += 1
                    else:
                        break
                runs.append(y - start)
                total += y - start
            else:
                y += 1
    runs.sort()
    median = runs[len(runs) // 2] if runs else 0
    longest = runs[-1] if runs else 0
    wide = sum(1 for r in runs if r >= 8)
    print(f'{path}: near-white={total} median_run={median} longest_run={longest} columns_8plus={wide}')
    return total, median, longest, wide


if __name__ == '__main__':
    if len(sys.argv) < 2:
        raise SystemExit(__doc__)
    for p in sys.argv[1:]:
        measure(p)
