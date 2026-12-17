"""把参考位图归并成色块，再按「先底层后细节」的顺序写成 PlotScript 逐轮廓描边脚本。

仅用于生成内置临摹示例。依赖 Pillow、numpy、opencv-python-headless（项目内 tools/_vendor）。
"""
from __future__ import annotations
import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools" / "_vendor"))
import cv2
import numpy as np
from PIL import Image


@dataclass
class Region:
    id: int
    rgb: tuple[int, int, int]
    area: int
    xy: tuple[int, int]
    contour: np.ndarray
    poly: np.ndarray
    thin: bool
    parent: int = -1
    depth: int = 0


def clean_labels(rgb: Image.Image, colors: int, min_area: int):
    q = rgb.quantize(colors=colors, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    arr = np.array(q)
    palette = np.unique(arr.reshape(-1, 3), axis=0)
    ids = np.zeros(arr.shape[:2], dtype=np.uint8)
    for i, color in enumerate(palette):
        ids[np.all(arr == color, axis=2)] = i
    palette = palette.astype(int)
    # 把只有几个像素的杂色岛并入四邻域里接触最多的颜色，保留长而细的线条。
    for _ in range(20):
        changed = 0
        for ci in range(len(palette)):
            mask = (ids == ci).astype(np.uint8)
            if not mask.any():
                continue
            n, labels, stats, _ = cv2.connectedComponentsWithStats(mask, connectivity=4)
            for j in range(1, n):
                if stats[j, cv2.CC_STAT_AREA] >= min_area:
                    continue
                ys, xs = np.nonzero(labels == j)
                votes: dict[int, int] = {}
                for y, x in zip(ys, xs):
                    for yy, xx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1)):
                        if 0 <= yy < ids.shape[0] and 0 <= xx < ids.shape[1] and labels[yy, xx] != j:
                            k = int(ids[yy, xx])
                            votes[k] = votes.get(k, 0) + 1
                if votes:
                    best = max(votes, key=lambda k: (votes[k], -int(np.abs(palette[k] - palette[ci]).sum())))
                    ids[labels == j] = best
                    changed += 1
        if not changed:
            break
    return ids, palette


def build_regions(ids: np.ndarray, palette: np.ndarray, epsilon: float):
    h, w = ids.shape
    bg_label = int(ids[0, 0])
    regions: list[Region] = []
    for ci in range(len(palette)):
        if ci == bg_label:
            continue
        mask_all = (ids == ci).astype(np.uint8)
        if not mask_all.any():
            continue
        n, comps, stats, _ = cv2.connectedComponentsWithStats(mask_all, connectivity=4)
        for j in range(1, n):
            if stats[j, cv2.CC_STAT_AREA] < 1:
                continue
            x0, y0, bw, bh, area = [int(v) for v in stats[j]]
            mask = (comps == j).astype(np.uint8)
            contours, _ = cv2.findContours(mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
            if not contours:
                continue
            contour = max(contours, key=lambda c: len(c))
            if len(contour) < 3:
                continue
            dist = cv2.distanceTransform(mask, cv2.DIST_L2, 3)
            _, _, _, maxloc = cv2.minMaxLoc(dist)
            poly = cv2.approxPolyDP(contour, epsilon, True)
            # 轮廓内部点；对细线取沿线最深处，描线本身就能盖住。
            thin = len(poly) < 3 or cv2.contourArea(poly) < 0.5
            if thin:
                poly = contour
            r, g, b = [int(v) for v in palette[ci]]
            regions.append(Region(len(regions), (r, g, b), area, (int(maxloc[0]), int(maxloc[1])), contour, poly, thin))
    # 把一个区域的代表点放进候选外轮廓里：包含它的最小区域就是直接底色。
    for a in regions:
        best = -1
        best_area = 10**9
        for b in regions:
            if a.id == b.id or b.area <= a.area + 0.5 or b.thin:
                continue
            inside = cv2.pointPolygonTest(b.contour, (float(a.xy[0]), float(a.xy[1])), False)
            if inside >= 0 and b.area < best_area:
                best_area = b.area
                best = b.id
        a.parent = best
    def depth_of(i: int, seen: frozenset[int] = frozenset()) -> int:
        p = regions[i].parent
        if p < 0:
            return 0
        if p in seen:
            return 0
        return 1 + depth_of(p, seen | {i})
    for r in regions:
        r.depth = depth_of(r.id)
    regions.sort(key=lambda r: (r.depth, -r.area))
    return bg_label, regions


def emit(regions: list[Region], palette: np.ndarray, bg_label: int, scale: float, width: float, speed: int, out_path: Path):
    iw, ih = 260, 206  # replaced below from first contour bounds? caller passes via palette only, so derive from max rep not reliable


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--input", default=str(ROOT / "reference" / "xiaofeiyu.png"))
    ap.add_argument("--out", default=str(ROOT / "reference-probe" / "traced.pscript"))
    ap.add_argument("--colors", type=int, default=24)
    ap.add_argument("--min-area", type=int, default=6)
    ap.add_argument("--epsilon", type=float, default=0.45)
    ap.add_argument("--scale", type=float, default=4.0)
    ap.add_argument("--width", type=float, default=4.2)
    ap.add_argument("--speed", type=int, default=2600)
    args = ap.parse_args()
    src = Image.open(args.input).convert("RGB")
    iw, ih = src.size
    ids, palette = clean_labels(src, args.colors, args.min_area)
    bg, regions = build_regions(ids, palette, args.epsilon)
    cols = np.unique(ids)
    print(f"palette={len(cols)} regions={len(regions)} thin={sum(r.thin for r in regions)} maxdepth={max(r.depth for r in regions)}")
    cw, ch = int(iw * args.scale), int(ih * args.scale)
    def pt(x, y):
        return args.scale * (x + 0.5), ch - args.scale * (y + 0.5)
    br, bgc, bb = [int(v) for v in palette[bg]]
    lines = [
        "# 小肥鱼 · 逐轮廓临摹",
        "# 依据 reference/xiaofeiyu.png 归并色阶后描出；坐标原点在左下角，x 向右，y 向上。",
        "# 先铺底色，再由大到小描每一块轮廓；PAINT 只填完全相同颜色围出的内部区域。",
        f"CANVAS {cw} {ch}",
        f"SPEED {args.speed}",
        f"COLOR #{br:02x}{bgc:02x}{bb:02x}",
        "WIDTH 4",
        "PEN UP",
        f"MOVE 0 0",
        "PEN DOWN",
        f"LINE {cw} 0",
        f"LINE {cw} {ch}",
        f"LINE 0 {ch}",
        "LINE 0 0",
        "PEN UP",
        f"COLOR #{br:02x}{bgc:02x}{bb:02x}",
        f"FILL {cw/2:g} {ch/2:g}",
    ]
    total_len = 0.0
    vertices = 0
    for idx, r in enumerate(regions, 1):
        rr, gg, bb = r.rgb
        hexc = f"#{rr:02x}{gg:02x}{bb:02x}"
        p = r.poly.reshape(-1, 2)
        if len(p) < 2:
            continue
        # 对简化后多边形补回首尾闭合；细线保留原始轮廓点顺序。
        seq = [(int(x), int(y)) for x, y in p]
        if len(seq) >= 3:
            seq.append(seq[0])
        else:
            seq.append(seq[0])
        lines += [f"# {idx:03d} 轮廓 · {r.area} 像素 · {hexc}", f"COLOR {hexc}", f"WIDTH {args.width:g}"]
        x, y = pt(*seq[0])
        lines += ["PEN UP", f"MOVE {x:g} {y:g}", "PEN DOWN"]
        px, py = x, y
        for nx, ny in seq[1:]:
            tx, ty = pt(nx, ny)
            if abs(tx - px) < 1e-6 and abs(ty - py) < 1e-6:
                continue
            lines.append(f"LINE {tx:g} {ty:g}")
            total_len += abs(tx - px) + abs(ty - py)  # conservative only; replaced below with Euclidean
            px, py = tx, ty
        lines.append("PEN UP")
        if not r.thin:
            x, y = pt(*r.xy)
            lines += [f"COLOR {hexc}", f"PAINT {x:g} {y:g}"]
        vertices += len(seq) - 1
    out_path = Path(args.out)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"wrote {out_path} lines={len(lines)} edges={vertices} bytes={out_path.stat().st_size}")


if __name__ == "__main__":
    main()
