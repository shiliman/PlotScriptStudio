// Generates the bundled .pscript example programs. Run: node tools/make_examples.mjs
import fs from 'node:fs';
import path from 'node:path';

const outDir = path.resolve('examples');
fs.mkdirSync(outDir, { recursive: true });
const f = n => String(Number(n.toFixed(1)));
const xy = p => `${f(p[0])} ${f(p[1])}`;

function cubic(p0, p1, p2, p3, n = 26) {
  const pts = [];
  for (let i = 0; i <= n; i++) {
    const t = i / n, u = 1 - t;
    pts.push([
      u * u * u * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t * t * t * p3[0],
      u * u * u * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t * t * t * p3[1],
    ]);
  }
  return pts;
}

function makePen(lines) {
  return {
    raw: s => lines.push(s),
    color: h => lines.push(`COLOR #${h}`),
    width: w => lines.push(`WIDTH ${w}`),
    speed: s => lines.push(`SPEED ${s}`),
    pen: d => lines.push(`PEN ${d}`),
    move: (x, y) => lines.push(`MOVE ${f(x)} ${f(y)}`),
  };
}

function strokePath(p, pts, close = false) {
  p.pen('UP');
  p.move(pts[0][0], pts[0][1]);
  p.pen('DOWN');
  for (let i = 1; i < pts.length; i++) p.raw(`LINE ${xy(pts[i])}`);
  if (close) {
    const a = pts[pts.length - 1], b = pts[0];
    if (Math.abs(a[0] - b[0]) > 0.0001 || Math.abs(a[1] - b[1]) > 0.0001) p.raw(`LINE ${xy(b)}`);
  }
  p.pen('UP');
}

function ellipse(p, cx, cy, rx, ry, stroke, fill, width = 4) {
  p.color(stroke); p.width(width);
  p.pen('UP'); p.move(cx, cy); p.pen('DOWN');
  p.raw(`ELLIPSE ${f(cx)} ${f(cy)} ${f(rx)} ${f(ry)}`);
  p.pen('UP');
  if (fill) { p.color(fill); p.raw(`FILL ${f(cx)} ${f(cy)}`); }
}

function circle(p, cx, cy, r, stroke, fill, width = 4) {
  p.color(stroke); p.width(width);
  p.pen('DOWN');
  // MOVE is only allowed with the pen raised, so temporarily raise it and
  // place the nib; CIRCLE itself does not depend on the nib position.
  p.pen('UP'); p.move(cx, cy); p.pen('DOWN');
  p.raw(`CIRCLE ${f(cx)} ${f(cy)} ${f(r)}`);
  p.pen('UP');
  if (fill) { p.color(fill); p.raw(`FILL ${f(cx)} ${f(cy)}`); }
}

// ───────────────────────── 01 小肥鱼 ─────────────────────────
{
  const L = [];
  const p = makePen(L);
  L.push('# 小肥鱼 · 指令画');
  L.push('# 坐标原点在左下角，x 向右，y 向上，画布 1000 × 700。');
  L.push('# 先 PEN UP + MOVE 把笔放到起点，再 PEN DOWN 开始画；');
  L.push('# COLOR 选颜色，WIDTH 调笔宽，SPEED 调这一笔的速度。');
  L.push('CANVAS 1000 700');
  p.speed(520);
  p.width(3);
  p.color('3b8fb3');

  // Bubbles behind the character.
  for (const [x, y, r] of [[152, 582, 16], [200, 626, 9], [110, 634, 6], [860, 482, 18], [886, 542, 10], [844, 574, 6], [892, 264, 11], [850, 224, 6]]) {
    p.pen('UP'); p.move(x, y); p.pen('DOWN'); p.raw(`CIRCLE ${x} ${y} ${r}`); p.pen('UP');
  }

  // Tail: a closed, two-lobed crescent behind the body.
  L.push('');
  L.push('# 尾巴：先从背面画一条闭合曲线，再往里填色');
  const T = [318, 358], U = [92, 462], N = [205, 345], Lo = [92, 228], B = [318, 332];
  const tail = [];
  const push = arr => { for (let i = arr.length === 0 ? 0 : 1; i < arr.length; i++) tail.push(arr[i]); };
  push(cubic(T, [260, 392], [155, 448], U));
  push(cubic(U, [138, 402], [170, 358], N));
  push(cubic(N, [170, 332], [138, 288], Lo));
  push(cubic(Lo, [155, 242], [260, 298], B));
  push([T]);
  p.speed(240);
  p.color('56b8ff'); p.width(7);
  strokePath(p, tail, true);
  p.color('143f7d'); p.width(4); p.raw('FILL 260 345');
  // Inner luminous strokes following the two lobes.
  p.color('58d9f2'); p.width(4); p.speed(260);
  strokePath(p, cubic([292, 352], [235, 376], [160, 430], [116, 450], 20));
  strokePath(p, cubic([292, 339], [235, 314], [160, 262], [116, 240], 20));
  p.width(3); p.color('a4f5ff');
  for (const [x, y, r] of [[260, 352, 4], [230, 374, 3], [230, 318, 3], [170, 418, 3], [170, 271, 3]]) {
    circle(p, x, y, r, 'a4f5ff', 'a4f5ff', 1.5);
  }

  // Chubby body.
  L.push('');
  L.push('# 身体：椭圆轮廓 + 江蓝填色');
  p.speed(330);
  ellipse(p, 515, 350, 245, 195, '66c8ff', '2a72cf', 8);

  // Top-left glossy strokes.
  L.push('');
  L.push('# 额头柔光');
  p.width(8); p.color('8fe3ff'); p.speed(380);
  strokePath(p, cubic([354, 455], [384, 488], [425, 508], [468, 520], 18));
  p.width(5);
  strokePath(p, cubic([487, 523], [506, 526], [520, 526], [535, 524], 10));

  // Pale belly.
  ellipse(p, 515, 245, 170, 82, '9edfff', 'bce9ff', 4);
  L.push('');
  L.push('# 肚皮上的浅纹');
  p.color('74c4ef'); p.width(3); p.speed(300);
  strokePath(p, cubic([458, 300], [448, 270], [448, 245], [458, 215], 14));
  strokePath(p, cubic([508, 303], [498, 270], [498, 243], [508, 212], 14));
  strokePath(p, cubic([558, 300], [548, 270], [548, 245], [558, 215], 14));

  // Waving fin.
  L.push('');
  L.push('# 右侧小鳍：另一块有填色的封闭区域');
  const fin = [];
  const finStart = [[690, 292], [745, 300], [800, 318], [830, 322]];
  const finEnd = [[830, 322], [790, 290], [755, 260], [710, 248]];
  const tmpFin = cubic(finStart[0], finStart[1], finStart[2], finStart[3], 18).concat(cubic(finEnd[0], finEnd[1], finEnd[2], finEnd[3], 18).slice(1)).concat([[690, 292]]);
  for (const pt of tmpFin) fin.push(pt);
  p.color('85dbff'); p.width(5); p.speed(260);
  strokePath(p, fin, true);
  p.color('1c5db8'); p.width(3); p.raw('FILL 742 286');

  // Cheeks.
  L.push('');
  L.push('# 腮红');
  p.speed(430);
  ellipse(p, 346, 322, 31, 18, 'ff8fc1', 'ff9ecb', 3);
  ellipse(p, 686, 322, 29, 17, 'ff8fc1', 'ff9ecb', 3);

  // Eyes: dark outer oval, then rings of blue, dark pupil and white highlights.
  L.push('');
  L.push('# 眼睛：深色外框 → 蓝色虹膜 → 深色瞳孔 → 白色高光');
  p.speed(600);
  for (const [cx, dx] of [[430, 8], [602, -8]]) {
    p.color('0a203e'); p.width(4);
    p.pen('UP'); p.move(cx, 390); p.pen('DOWN'); p.raw(`ELLIPSE ${cx} 390 48 56`); p.pen('UP');
    p.color('0c203d'); p.raw(`FILL ${cx} 390`);

    const ix = cx + dx, iy = 387;
    p.color('168fe2'); p.width(3); p.pen('UP'); p.move(ix, iy); p.pen('DOWN'); p.raw(`ELLIPSE ${f(ix)} ${f(iy)} 34 44`); p.pen('UP');
    p.color('1b99e8'); p.raw(`FILL ${f(ix)} ${f(iy)}`);
    p.color('42d4ff'); p.width(2.5); p.pen('UP'); p.move(ix, iy); p.pen('DOWN'); p.raw(`ELLIPSE ${f(ix)} ${f(iy)} 26 36`); p.pen('UP');
    p.color('55dcff'); p.raw(`FILL ${f(ix)} ${f(iy)}`);
    p.color('0c1d3d'); p.width(2); p.pen('UP'); p.move(ix, iy + 2); p.pen('DOWN'); p.raw(`ELLIPSE ${f(ix)} ${f(iy + 2)} 14 26`); p.pen('UP');
    p.color('0c1d3d'); p.raw(`FILL ${f(ix)} ${f(iy + 2)}`);

    // Catch-lights sit on top of the pupil and iris.
    p.color('ffffff'); p.width(1.5);
    p.pen('UP'); p.move(ix - 12, iy + 18); p.pen('DOWN'); p.raw(`ELLIPSE ${f(ix - 12)} ${f(iy + 18)} 10 12`); p.pen('UP');
    p.raw(`FILL ${f(ix - 12)} ${f(iy + 18)}`);
    p.pen('UP'); p.move(ix + 13, iy - 9); p.pen('DOWN'); p.raw(`ELLIPSE ${f(ix + 13)} ${f(iy - 9)} 4.5 5.5`); p.pen('UP');
    p.raw(`FILL ${f(ix + 13)} ${f(iy - 9)}`);
  }

  // Little open smile with a pink tongue.
  L.push('');
  L.push('# 小嘴和舌头');
  p.color('0c203d'); p.width(3);
  p.pen('DOWN'); p.raw('ELLIPSE 522 313 23 15'); p.pen('UP');
  p.color('10294c'); p.raw('FILL 522 313');
  p.color('ff7fb5'); p.width(2);
  p.pen('DOWN'); p.raw('ELLIPSE 522 306 12 6'); p.pen('UP');
  p.color('ff8fc2'); p.raw('FILL 522 306');

  // Star hairpin.
  L.push('');
  L.push('# 星星发卡：五角星也只是一条闭合路径');
  const star = [];
  for (let i = 0; i < 10; i++) {
    const ang = Math.PI / 2 + i * Math.PI / 5;
    const r = i % 2 === 0 ? 27 : 12;
    star.push([668 + r * Math.cos(ang), 490 + r * Math.sin(ang)]);
  }
  p.color('fff6c2'); p.width(3); p.speed(240);
  strokePath(p, star, true);
  p.color('ffd65a'); p.width(2); p.raw('FILL 668 490');

  fs.writeFileSync(path.join(outDir, '01-小肥鱼.pscript'), L.join('\n') + '\n', 'utf8');
}

// ───────────────────────── 02 线切割风格零件 ─────────────────────────
{
  const L = [];
  const p = makePen(L);
  L.push('# 线切割风格 · 带圆角外轮廓的法兰盘');
  L.push('# 演示 LINE、ARC、RECT 与 CIRCLE。所有尺寸单位都是画布坐标。');
  L.push('CANVAS 1000 700');
  p.speed(300);
  L.push('');
  L.push('# 细红色基准线');
  p.color('c65b66'); p.width(1.5);
  strokePath(p, [[90, 350], [910, 350]]);
  strokePath(p, [[500, 78], [500, 622]]);
  L.push('');
  L.push('# 外轮廓：直线 + 四段 90° 圆弧');
  p.color('5fe3cf'); p.width(5); p.speed(230);
  p.pen('UP'); p.move(210, 120); p.pen('DOWN');
  L.push('LINE 790 120');
  L.push('ARC 790 180 60 90');
  L.push('LINE 850 520');
  L.push('ARC 790 520 60 90');
  L.push('LINE 210 580');
  L.push('ARC 210 520 60 90');
  L.push('LINE 150 180');
  L.push('ARC 210 180 60 90');
  p.pen('UP');
  L.push('');
  L.push('# 中心主孔与两圈配合线');
  p.color('67b7ff'); p.width(5); p.speed(320);
  p.pen('UP'); p.move(500, 350); p.pen('DOWN');
  L.push('CIRCLE 500 350 150');
  p.color('3b8fb3'); p.width(2.5);
  p.pen('UP'); p.move(500, 350); p.pen('DOWN');
  L.push('CIRCLE 500 350 162');
  p.pen('UP');
  L.push('');
  L.push('# 四个螺栓过孔');
  p.color('ffd166'); p.width(4); p.speed(360);
  for (const [x, y] of [[278, 222], [722, 222], [278, 478], [722, 478]]) {
    p.pen('UP'); p.move(x, y); p.pen('DOWN');
    L.push(`CIRCLE ${x} ${y} 24`);
    p.pen('UP');
  }
  L.push('');
  L.push('# 定位键槽（一个细长矩形）');
  p.color('ff8f70'); p.width(4);
  p.pen('DOWN'); L.push('RECT 694 342 806 358'); p.pen('UP');
  L.push('');
  L.push('# 主孔内的小倒角圆与中心点');
  p.color('9edfff'); p.width(2);
  p.pen('UP'); p.move(500, 350); p.pen('DOWN'); L.push('CIRCLE 500 350 7'); p.pen('UP');
  p.color('67b7ff'); p.width(2);
  p.pen('UP'); p.move(500, 350); p.pen('DOWN'); L.push('ELLIPSE 500 350 4 4'); p.pen('UP');
  L.push('');
  L.push('# 四处圆角圆心的小标记');
  p.color('3b8fb3'); p.width(1.5);
  for (const [x, y] of [[210, 180], [790, 180], [790, 520], [210, 520]]) {
    strokePath(p, [[x - 7, y], [x + 7, y]]);
    strokePath(p, [[x, y - 7], [x, y + 7]]);
  }
  fs.writeFileSync(path.join(outDir, '02-线切割风格零件.pscript'), L.join('\n') + '\n', 'utf8');
}

// ───────────────────────── 03 闭合曲线与填充 ─────────────────────────
{
  const L = [];
  const p = makePen(L);
  L.push('# 闭合曲线与填充 · 戴光环的小星球');
  L.push('# FILL 只填充笔尖所在的那个封闭区域；轮廓有缺口时颜色会流出去。');
  L.push('CANVAS 1000 700');
  p.speed(420);
  L.push('');
  L.push('# 远处的星点');
  for (const [x, y, r, c] of [[110, 610, 3, 'bfefff'], [208, 552, 2, '8bd8ff'], [880, 622, 3, 'ffe6a7'], [918, 390, 2.5, 'bfefff'], [125, 170, 2, 'ffe6a7'], [812, 128, 2.5, '8bd8ff'], [728, 224, 1.8, 'ffffff'], [298, 632, 2.2, 'ffffff'], [906, 548, 1.8, 'bfefff'], [92, 420, 2, '8bd8ff']]) {
    circle(p, x, y, r, c, c, 1.5);
  }

  const Rcx = 360, Rcy = 335, Rrx = 292, Rry = 80, tilt = -0.25;
  const ringPoint = theta => [
    Rcx + Rrx * Math.cos(theta) * Math.cos(tilt) - Rry * Math.sin(theta) * Math.sin(tilt),
    Rcy + Rrx * Math.cos(theta) * Math.sin(tilt) + Rry * Math.sin(theta) * Math.cos(tilt),
  ];
  const ringBack = [], ringFront = [];
  // Back half (drawn first, so the planet covers its middle).
  for (let i = 0; i <= 80; i++) ringBack.push(ringPoint(Math.PI + Math.PI * i / 80));
  // Front half (drawn again after the planet, crossing its face).
  for (let i = 0; i <= 80; i++) ringFront.push(ringPoint(Math.PI * i / 80));

  L.push('');
  L.push('# 光环的后半圈先画，随后会被星球挡住');
  p.color('d8b765'); p.width(10); p.speed(280);
  strokePath(p, ringBack);
  p.color('fff0b3'); p.width(2);
  const outerBack = ringBack.map(q => {
    const dx = q[0] - Rcx, dy = q[1] - Rcy;
    return [Rcx + dx * 1.055, Rcy + dy * 1.055];
  });
  strokePath(p, outerBack);

  L.push('');
  L.push('# 星球本体：闭合椭圆，内部填海蓝');
  p.speed(320);
  ellipse(p, Rcx, Rcy, 176, 176, '6bd7e8', '14516f', 6);

  L.push('');
  L.push('# 薄荷色的大陆：每条都是闭合曲线');
  const blob1 = [];
  const b1 = [];
  b1.push(...cubic([272, 425], [305, 470], [365, 476], [398, 448], 18).slice(1));
  b1.push(...cubic([398, 448], [442, 440], [454, 405], [425, 382], 18).slice(1));
  b1.push(...cubic([425, 382], [392, 348], [368, 365], [337, 373], 18).slice(1));
  b1.push(...cubic([337, 373], [302, 358], [272, 378], [272, 425], 18).slice(1));
  blob1.push([272, 425], ...b1);
  p.color('a8f7db'); p.width(3);
  strokePath(p, blob1, true);
  p.color('49d0a5'); p.width(3); p.raw('FILL 360 422');
  const blob2 = [];
  blob2.push(...cubic([392, 322], [420, 342], [460, 334], [493, 304], 16).slice(1));
  blob2.push(...cubic([493, 304], [505, 275], [478, 246], [448, 257], 16).slice(1));
  blob2.push(...cubic([448, 257], [410, 244], [398, 276], [374, 286], 16).slice(1));
  blob2.push(...cubic([374, 286], [362, 300], [374, 312], [392, 322], 16).slice(1));
  blob2.unshift([392, 322]);
  strokePath(p, blob2, true);
  p.color('49d0a5'); p.width(3); p.raw('FILL 440 300');
  const blob3 = [];
  blob3.push([478, 420]);
  blob3.push(...cubic([478, 420], [495, 445], [520, 437], [512, 410], 12).slice(1));
  blob3.push(...cubic([512, 410], [496, 392], [476, 398], [478, 420], 12).slice(1));
  strokePath(p, blob3, true);
  p.color('49d0a5'); p.width(3); p.raw('FILL 495 420');

  L.push('');
  L.push('# 光环前半圈：直接盖在星球上，形成穿过正面的效果');
  p.color('ffe39a'); p.width(9); p.speed(300);
  strokePath(p, ringFront);
  p.color('fff6d5'); p.width(2);
  strokePath(p, ringFront.map(q => {
    const dx = q[0] - Rcx, dy = q[1] - Rcy;
    return [Rcx + dx * 1.07, Rcy + dy * 1.07];
  }));

  L.push('');
  L.push('# 右上方的小月亮');
  ellipse(p, 744, 512, 94, 94, 'fff0b3', 'ffd166', 5);
  circle(p, 714, 526, 17, 'e8aa4c', 'f0b44e', 2.5);
  circle(p, 772, 541, 12, 'e8aa4c', 'f0b44e', 2.5);
  circle(p, 771, 475, 9, 'e8aa4c', 'f0b44e', 2.5);
  circle(p, 724, 485, 6, 'e8aa4c', 'f0b44e', 2);

  L.push('');
  L.push('# 一颗拖着青色尾巴的小流星');
  p.color('6ff0d2'); p.width(3); p.speed(240);
  strokePath(p, cubic([706, 118], [752, 158], [812, 188], [872, 200], 18));
  circle(p, 868, 199, 5, 'd8fff6', '6ff0d2', 2);

  fs.writeFileSync(path.join(outDir, '03-闭合曲线与填充.pscript'), L.join('\n') + '\n', 'utf8');
}

console.log('examples generated in ' + outDir);
