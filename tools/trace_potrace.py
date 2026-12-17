"""用 Potrace 的平滑曲线把参考图重绘成 PlotScript 的 POLY 色块。

每个色块是一条平滑矢量轮廓；底层先铺、内层细节后画。开发脚本，成品运行不需要 Python。
"""
from __future__ import annotations
import argparse
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools" / "trace_reference.py"))
sys.path.insert(0, str(ROOT / "tools" / "_vendor"))
import cv2
import numpy as np
import potrace
from PIL import Image
from trace_reference import clean_labels


def curve_points(curve, steps=4):
    pts = [(float(curve.start_point.x), float(curve.start_point.y))]
    cur = pts[0]
    for seg in curve:
        if seg.is_corner:
            pts.append((float(seg.c.x), float(seg.c.y)))
            pts.append((float(seg.end_point.x), float(seg.end_point.y)))
            cur = pts[-1]
        else:
            c1 = (float(seg.c1.x), float(seg.c1.y))
            c2 = (float(seg.c2.x), float(seg.c2.y))
            end = (float(seg.end_point.x), float(seg.end_point.y))
            x0, y0 = cur
            for k in range(1, steps + 1):
                t = k / steps
                u = 1.0 - t
                x = u*u*u*x0 + 3*u*u*t*c1[0] + 3*u*t*t*c2[0] + t*t*t*end[0]
                y = u*u*u*y0 + 3*u*u*t*c1[1] + 3*u*t*t*c2[1] + t*t*t*end[1]
                pts.append((x, y))
            cur = end
    if len(pts) > 1 and pts[-1] == pts[0]:
        pts.pop()
    return pts


def signed_area(pts):
    s = 0.0
    for i, (x0, y0) in enumerate(pts):
        x1, y1 = pts[(i + 1) % len(pts)]
        s += x0 * y1 - x1 * y0
    return s / 2.0


def trace_mask(mask, pad=6, alphamax=1.0, opttolerance=0.18, steps=3):
    padded = np.pad(mask, pad, mode="constant", constant_values=False)
    # potracer 先在内部取反；它的布尔输入约定与直觉相反，这里传反相掩码。
    traced = potrace.Bitmap(~padded).trace(
        turdsize=0, turnpolicy=potrace.POTRACE_TURNPOLICY_MINORITY,
        alphamax=alphamax, opticurve=True, opttolerance=opttolerance)
    best = None
    best_area = -1.0
    for curve in traced:
        pts = curve_points(curve, steps)
        if len(pts) < 3:
            continue
        area = abs(signed_area(pts))
        if area > best_area:
            best_area = area
            best = [(x - pad, y - pad) for x, y in pts]
    return best, best_area


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--input", default=str(ROOT / "reference" / "xiaofeiyu.png"))
    ap.add_argument("--out", default=str(ROOT / "examples" / "01-小肥鱼.pscript"))
    ap.add_argument("--colors", type=int, default=18)
    ap.add_argument("--min-area", type=int, default=12)
    ap.add_argument("--scale", type=float, default=5.0)
    ap.add_argument("--alphamax", type=float, default=1.0)
    ap.add_argument("--tolerance", type=float, default=0.22)
    ap.add_argument("--steps", type=int, default=3)
    args = ap.parse_args()
    src = Image.open(args.input).convert("RGB")
    iw, ih = src.size
    ids, palette = clean_labels(src, args.colors, args.min_area)
    bg = int(ids[0, 0])
    cw, ch = iw * args.scale, ih * args.scale
    bg_rgb = tuple(int(v) for v in palette[bg])
    out = [
        "# 小肥鱼 · 平滑轮廓重绘",
        f"# 根据蓝发小女孩参考图提取 {args.colors} 级色阶，用平滑曲线重画轮廓。",
        "# 坐标原点在左下角，x 向右，y 向上；POLY 按给定顶点一次落一整个抗锯齿色块。",
        f"CANVAS {cw:g} {ch:g}",
        "# 每个色块先让笔尖沿轮廓走一圈，落色的一瞬填满；笔速可自行调小或暂停细看。",
        "SPEED 3800",
        f"COLOR #{bg_rgb[0]:02x}{bg_rgb[1]:02x}{bg_rgb[2]:02x}",
        "WIDTH 1",
        "PEN UP",
        f"MOVE 0 0",
        "PEN DOWN",
        f"PLINE {cw:g} 0 {cw:g} {ch:g} 0 {ch:g} 0 0",
        "PEN UP",
        f"POLY 0 0 {cw:g} 0 {cw:g} {ch:g} 0 {ch:g}",
    ]
    regions = []
    for ci in range(len(palette)):
        if ci == bg:
            continue
        mask = (ids == ci)
        if not mask.any():
            continue
        n, comps, stats, _ = cv2.connectedComponentsWithStats(mask.astype(np.uint8), connectivity=4)
        for j in range(1, n):
            area = int(stats[j, cv2.CC_STAT_AREA])
            comp = comps == j
            pts, poly_area = trace_mask(comp, alphamax=args.alphamax, opttolerance=args.tolerance, steps=args.steps)
            if pts is None or len(pts) < 3 or poly_area < 0.35:
                continue
            dist = cv2.distanceTransform(comp.astype(np.uint8), cv2.DIST_L2, 3)
            _, _, _, maxloc = cv2.minMaxLoc(dist)
            regions.append({"ci": ci, "area": area, "rep": (float(maxloc[0]) + .5, float(maxloc[1]) + .5),
                            "pts": pts, "geom_area": abs(signed_area(pts))})
    # 算出每个色块的直接底色：代表点落在哪些别的轮廓内，取面积最小的那个。
    polys = [np.array(r["pts"], dtype=np.float32).reshape(-1, 1, 2) for r in regions]
    for i, r in enumerate(regions):
        best, best_area = -1, 1e30
        for j, p in enumerate(polys):
            if i == j or regions[j]["geom_area"] <= r["geom_area"] * 1.02:
                continue
            if cv2.pointPolygonTest(p, r["rep"], False) >= 0 and regions[j]["geom_area"] < best_area:
                best, best_area = j, regions[j]["geom_area"]
        r["parent"] = best
    def depth(i, seen=()):
        p = regions[i]["parent"]
        return 0 if p < 0 or p in seen else 1 + depth(p, seen + (i,))
    for i, r in enumerate(regions):
        r["depth"] = depth(i)
    regions.sort(key=lambda r: (r["depth"], -r["geom_area"]))
    for i, r in enumerate(regions, 1):
        rgb = tuple(int(v) for v in palette[r["ci"]])
        hx = "#%02x%02x%02x" % rgb
        r["hex"] = hx
        coords = []
        for x, y in r["pts"]:
            # Potrace 的坐标以像素格边界为基准；映射到左下原点画布。
            lx = min(max(x * args.scale, 0.0), cw)
            ly = min(max(ch - y * args.scale, 0.0), ch)
            coords.append(f"{lx:.2f} {ly:.2f}")
        out.append(f"# 色块 {i:03d} · 深度 {r['depth']} · {r['area']} 像素 · {len(r['pts'])} 个曲线采样点")
        out.append(f"COLOR {hx}")
        out.append("WIDTH 0.8")
        out.append("PEN UP")
        out.append(f"MOVE {coords[0]}")
        out.append("PEN DOWN")
        out.append("PLINE " + " ".join(coords[1:]) + " " + coords[0])
        out.append("PEN UP")
        out.append(f"COLOR {hx}")
        out.append("POLY " + " ".join(coords))
    dst = Path(args.out)
    dst.parent.mkdir(parents=True, exist_ok=True)
    dst.write_text("\n".join(out) + "\n", encoding="utf-8")
    depths = {}
    for r in regions:
        depths[r["depth"]] = depths.get(r["depth"], 0) + 1
    print(f"palette={len(np.unique(ids))} regions={len(regions)} depths={depths} points={sum(len(r['pts']) for r in regions)} bytes={dst.stat().st_size}")


if __name__ == "__main__":
    main()
