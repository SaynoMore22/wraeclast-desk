#!/usr/bin/env python3
"""
Reusable batch vectorizer for PoE 2 campaign layout images (PNG/WEBP).
Converts Campaign Codex / poe2-helper style cyan-on-dark layout maps into compact
normalized vector polygons (outer walkable terrain + interior obstacle holes +
pink entrance + orange exit clusters) ready for layouts-poe2-vectors.json.

Usage:
    python tools/vectorize_layouts.py <input_image_file_or_dir> [output_json]
"""
import glob
import json
import math
import os
import sys
from collections import deque
from PIL import Image


def is_cyan(r, g, b, a):
    return a > 100 and b >= 115 and g >= 90 and (b - r) >= 36 and r <= 130


def is_pink(r, g, b, a):
    return a > 100 and r >= 180 and b >= 100 and g <= 95 and (r - g) >= 85


def is_orange(r, g, b, a):
    return a > 100 and r >= 195 and 55 <= g <= 155 and b <= 65 and (r - g) >= 50


def trace_contours(mask, w, h):
    adj = {}

    def add_edge(p1, p2):
        adj.setdefault(p1, []).append(p2)

    for y in range(h):
        row = mask[y]
        for x in range(w):
            if not row[x]:
                continue
            if y == 0 or not mask[y - 1][x]:
                add_edge((x, y), (x + 1, y))
            if x == w - 1 or not mask[y][x + 1]:
                add_edge((x + 1, y), (x + 1, y + 1))
            if y == h - 1 or not mask[y + 1][x]:
                add_edge((x + 1, y + 1), (x, y + 1))
            if x == 0 or not mask[y][x - 1]:
                add_edge((x, y + 1), (x, y))

    loops = []
    while adj:
        start = next(iter(adj))
        pts = [start]
        cur = start
        while True:
            nxts = adj.get(cur)
            if not nxts:
                break
            nxt = nxts.pop()
            if not nxts:
                del adj[cur]
            if nxt == start:
                break
            pts.append(nxt)
            cur = nxt
        if len(pts) >= 8:
            loops.append(pts)
    return loops


def poly_area(pts):
    a = 0.0
    n = len(pts)
    for i in range(n):
        x1, y1 = pts[i]
        x2, y2 = pts[(i + 1) % n]
        a += x1 * y2 - x2 * y1
    return 0.5 * a


def rdp(pts, eps):
    if len(pts) <= 3:
        return pts
    x0, y0 = pts[0]
    far_i = max(range(1, len(pts)), key=lambda i: (pts[i][0] - x0) ** 2 + (pts[i][1] - y0) ** 2)

    def simplify_open(seq):
        if len(seq) <= 2:
            return seq
        ax, ay = seq[0]
        bx, by = seq[-1]
        dx, dy = bx - ax, by - ay
        denom = math.hypot(dx, dy)
        best_d, best_i = -1.0, 0
        for i in range(1, len(seq) - 1):
            px, py = seq[i]
            d = math.hypot(px - ax, py - ay) if denom < 1e-6 else abs(dy * px - dx * py + bx * ay - by * ax) / denom
            if d > best_d:
                best_d, best_i = d, i
        if best_d > eps:
            left = simplify_open(seq[:best_i + 1])
            right = simplify_open(seq[best_i:])
            return left[:-1] + right
        return [seq[0], seq[-1]]

    a = simplify_open(pts[:far_i + 1])
    b = simplify_open(pts[far_i:] + [pts[0]])
    return a[:-1] + b[:-1]


def find_clusters(points, radius=10):
    clusters = []
    used = [False] * len(points)
    for i, p in enumerate(points):
        if used[i]:
            continue
        q = deque([i])
        used[i] = True
        grp = []
        while q:
            ci = q.popleft()
            cx, cy = points[ci]
            grp.append((cx, cy))
            for j, qpt in enumerate(points):
                if not used[j] and abs(qpt[0] - cx) <= radius and abs(qpt[1] - cy) <= radius:
                    used[j] = True
                    q.append(j)
        if len(grp) >= 4:
            clusters.append((sum(p[0] for p in grp) / len(grp), sum(p[1] for p in grp) / len(grp), len(grp)))
    clusters.sort(key=lambda c: -c[2])
    return clusters


def vectorize_image(path):
    im = Image.open(path).convert("RGBA")
    sw = min(210, im.width)
    sh = max(32, int(im.height * sw / im.width))
    sm = im.resize((sw, sh), Image.Resampling.BILINEAR)
    px = sm.load()

    mask = [[False] * sw for _ in range(sh)]
    pinks, oranges = [], []
    for y in range(sh):
        for x in range(sw):
            r, g, b, a = px[x, y]
            if is_cyan(r, g, b, a):
                mask[y][x] = True
            elif is_pink(r, g, b, a):
                pinks.append((x, y))
            elif is_orange(r, g, b, a):
                oranges.append((x, y))

    dil = [[mask[y][x] for x in range(sw)] for y in range(sh)]
    for y in range(1, sh - 1):
        for x in range(1, sw - 1):
            if not mask[y][x] and (mask[y - 1][x] + mask[y + 1][x] + mask[y][x - 1] + mask[y][x + 1]) >= 3:
                dil[y][x] = True
    mask = dil

    loops = trace_contours(mask, sw, sh)
    if not loops:
        return None
    all_pts = [p for lp in loops for p in lp]
    minx = min(p[0] for p in all_pts)
    maxx = max(p[0] for p in all_pts)
    miny = min(p[1] for p in all_pts)
    maxy = max(p[1] for p in all_pts)
    span = max(maxx - minx, maxy - miny, 1)
    ox = (span - (maxx - minx)) / 2.0
    oy = (span - (maxy - miny)) / 2.0

    def norm(x, y):
        return [round((x - minx + ox) / span, 3), round((y - miny + oy) / span, 3)]

    outers, holes = [], []
    for lp in loops:
        area = poly_area(lp)
        if abs(area) < 26:
            continue
        simp = rdp(lp, 1.45)
        if len(simp) < 3:
            continue
        npts = [norm(x, y) for x, y in simp]
        (outers if area > 0 else holes).append(npts)

    if not outers:
        return None

    pink_c = [norm(x, y) for x, y, _ in find_clusters(pinks, 10)]
    orange_c = [norm(x, y) for x, y, _ in find_clusters(oranges, 10)]
    return {
        "outers": outers,
        "holes": holes,
        "entrance": pink_c[0] if pink_c else None,
        "pins": [{"x": p[0], "y": p[1], "kind": "exit", "label": f"Exit {i + 1}"} for i, p in enumerate(orange_c[:6])],
    }


def main():
    if len(sys.argv) < 2:
        print("Usage: python tools/vectorize_layouts.py <input_image_or_dir> [output_json]")
        sys.exit(1)

    src = sys.argv[1]
    out_json = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(__file__), "vectorized_preview.json")
    files = [src] if os.path.isfile(src) else sorted(
        glob.glob(os.path.join(src, "*.png")) + glob.glob(os.path.join(src, "*.webp"))
    )

    result = {}
    for f in files:
        key = os.path.splitext(os.path.basename(f))[0]
        vec = vectorize_image(f)
        if vec:
            result[key] = [vec]
            print(f"OK {key}: {len(vec['outers'])} outers, {len(vec['holes'])} holes, ent={vec['entrance']}, pins={len(vec['pins'])}")
        else:
            print(f"SKIP {key}: no cyan terrain detected")

    with open(out_json, "w", encoding="utf-8") as fh:
        json.dump(result, fh, ensure_ascii=False, separators=(",", ":"))
    print(f"Saved {len(result)} vectorized layouts -> {out_json}")


if __name__ == "__main__":
    main()
