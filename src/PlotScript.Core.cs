using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PlotScript
{
    public enum OpKind
    {
        Move,
        Stroke,
        Fill
    }

    public sealed class Operation
    {
        public OpKind Kind;
        public int SourceLine;
        public float Speed;
        public float Width;
        public int ColorArgb;
        public List<PointF> Points;
        public float Length;
        public float X;
        public float Y;
        public bool ExactFill;

        public Operation(OpKind kind, int line, float speed)
        {
            Kind = kind;
            SourceLine = line;
            Speed = speed;
            Points = new List<PointF>();
            ColorArgb = unchecked((int)0xFF67B7FF);
            Width = 6f;
            Length = 0f;
        }

        public Color StrokeColor
        {
            get { return Color.FromArgb(ColorArgb); }
        }
    }

    public sealed class ProgramModel
    {
        public int CanvasWidth = 1000;
        public int CanvasHeight = 700;
        public int SourceLineCount;
        public readonly List<Operation> Operations = new List<Operation>();
    }

    public static class CommandParser
    {
        // At the fixed 2x supersampling and four ARGB layers, 4M logical pixels
        // already needs about 256 MB just for the bitmaps. Keep the guard here
        // so every entry point (GUI, CLI and tests) rejects oversized canvases
        // before RasterEngine starts allocating.
        public const int MaxCanvasPixels = 4000000;

        private static readonly Regex TokenSplit = new Regex(@"[\s,]+", RegexOptions.Compiled);

        private static string CleanLine(string raw)
        {
            string s = raw ?? string.Empty;
            int semi = s.IndexOf(';');
            if (semi >= 0) s = s.Substring(0, semi);
            int slash = s.IndexOf("//", StringComparison.Ordinal);
            if (slash >= 0) s = s.Substring(0, slash);
            s = s.Trim();
            if (s.Length > 0 && s[0] == '\uFEFF') s = s.Substring(1).Trim();
            if (s.Length == 0 || s[0] == '#') return string.Empty;
            return s;
        }

        private static bool TryFloat(string token, out float value)
        {
            return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool InBounds(float x, float y, float w, float h)
        {
            return x >= 0f && y >= 0f && x <= w && y <= h;
        }

        private static void AddPoint(Operation op, float x, float y)
        {
            op.Points.Add(new PointF(x, y));
        }

        private static float CalculateLength(List<PointF> pts)
        {
            double total = 0.0;
            for (int i = 1; i < pts.Count; i++)
            {
                double dx = pts[i].X - pts[i - 1].X;
                double dy = pts[i].Y - pts[i - 1].Y;
                total += Math.Sqrt(dx * dx + dy * dy);
            }
            return (float)total;
        }

        private static List<PointF> MakeEllipse(float cx, float cy, float rx, float ry)
        {
            const int segments = 180;
            List<PointF> pts = new List<PointF>(segments + 1);
            for (int i = 0; i <= segments; i++)
            {
                double a = Math.PI * 2.0 * i / segments;
                pts.Add(new PointF(cx + rx * (float)Math.Cos(a), cy + ry * (float)Math.Sin(a)));
            }
            pts[segments] = pts[0];
            return pts;
        }

        private static void Fail(List<string> errors, int line, string message)
        {
            errors.Add(string.Format("第 {0} 行：{1}", line, message));
        }

        public static bool TryParse(string text, out ProgramModel model, out List<string> errors)
        {
            model = new ProgramModel();
            errors = new List<string>();
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            model.SourceLineCount = lines.Length;

            int color = unchecked((int)0xFF67B7FF);
            float width = 6f;
            float speed = 180f;
            bool penDown = false;
            bool hasPosition = false;
            float curX = 0f;
            float curY = 0f;
            bool sawCanvas = false;
            float cw = model.CanvasWidth;
            float ch = model.CanvasHeight;

            for (int li = 0; li < lines.Length; li++)
            {
                int lineNo = li + 1;
                string clean = CleanLine(lines[li]);
                if (clean.Length == 0) continue;
                string[] tok = TokenSplit.Split(clean.Trim());
                string cmd = tok[0].ToUpperInvariant();
                int argCount = tok.Length - 1;
                try
                {
                    switch (cmd)
                    {
                        case "CANVAS":
                        {
                            if (sawCanvas) { Fail(errors, lineNo, "CANVAS 只能声明一次。"); break; }
                            if (argCount != 2) { Fail(errors, lineNo, "用法：CANVAS 宽 高，例如 CANVAS 1000 700。"); break; }
                            int iw, ih;
                            if (!int.TryParse(tok[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out iw)
                                || !int.TryParse(tok[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ih))
                            { Fail(errors, lineNo, "CANVAS 的宽高必须是整数。"); break; }
                            if (iw < 200 || iw > 4000 || ih < 200 || ih > 4000)
                            { Fail(errors, lineNo, "画布宽高允许范围是 200 到 4000。"); break; }
                            if ((long)iw * ih > MaxCanvasPixels)
                            { Fail(errors, lineNo, string.Format("画布面积过大：宽×高不能超过 {0:N0} 像素（例如 2000×2000）。", MaxCanvasPixels)); break; }
                            if (model.Operations.Count > 0)
                            { Fail(errors, lineNo, "CANVAS 必须在绘制指令之前声明。"); break; }
                            sawCanvas = true;
                            cw = iw; ch = ih;
                            model.CanvasWidth = iw; model.CanvasHeight = ih;
                            break;
                        }
                        case "COLOR":
                        {
                            if (argCount != 1) { Fail(errors, lineNo, "用法：COLOR #RRGGBB，例如 COLOR #6ff0d2。"); break; }
                            string hex = tok[1];
                            if (!Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$"))
                            { Fail(errors, lineNo, "颜色必须是 # 加 6 位十六进制数，例如 #6ff0d2。"); break; }
                            int rgb = int.Parse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                            color = unchecked((int)(0xFF000000u | (uint)rgb));
                            break;
                        }
                        case "WIDTH":
                        {
                            float v;
                            if (argCount != 1 || !TryFloat(tok[1], out v)) { Fail(errors, lineNo, "用法：WIDTH 笔宽，例如 WIDTH 8。"); break; }
                            if (v < 0.5f || v > 80f) { Fail(errors, lineNo, "笔宽允许范围是 0.5 到 80。"); break; }
                            width = v;
                            break;
                        }
                        case "SPEED":
                        {
                            float v;
                            if (argCount != 1 || !TryFloat(tok[1], out v)) { Fail(errors, lineNo, "用法：SPEED 每秒走过的画布单位，例如 SPEED 180。"); break; }
                            if (v < 5f || v > 5000f) { Fail(errors, lineNo, "速度允许范围是 5 到 5000。"); break; }
                            speed = v;
                            break;
                        }
                        case "PEN":
                        {
                            if (argCount != 1) { Fail(errors, lineNo, "用法：PEN DOWN 落笔，PEN UP 抬笔。"); break; }
                            string state = tok[1].ToUpperInvariant();
                            if (state == "DOWN") penDown = true;
                            else if (state == "UP") penDown = false;
                            else Fail(errors, lineNo, "PEN 后面只能是 DOWN 或 UP。");
                            break;
                        }
                        case "MOVE":
                        {
                            float x, y;
                            if (argCount != 2 || !TryFloat(tok[1], out x) || !TryFloat(tok[2], out y))
                            { Fail(errors, lineNo, "用法：MOVE x y，抬笔快速移动到目标点。"); break; }
                            if (!InBounds(x, y, cw, ch)) { Fail(errors, lineNo, string.Format("目标点 ({0}, {1}) 超出画布 {2}×{3}。", x, y, cw, ch)); break; }
                            if (penDown) { Fail(errors, lineNo, "MOVE 只用于抬笔快移；落笔状态请先 PEN UP，落笔画直线请用 LINE。"); break; }
                            if (hasPosition && Math.Abs(x - curX) < 0.0001f && Math.Abs(y - curY) < 0.0001f) break;
                            Operation op = new Operation(OpKind.Move, lineNo, speed);
                            op.Points.Add(new PointF(hasPosition ? curX : 0f, hasPosition ? curY : 0f));
                            op.Points.Add(new PointF(x, y));
                            op.Length = CalculateLength(op.Points);
                            model.Operations.Add(op);
                            curX = x; curY = y; hasPosition = true;
                            break;
                        }
                        case "LINE":
                        {
                            float x, y;
                            if (argCount != 2 || !TryFloat(tok[1], out x) || !TryFloat(tok[2], out y))
                            { Fail(errors, lineNo, "用法：LINE x y，从当前位置落笔画直线到目标点。"); break; }
                            if (!penDown) { Fail(errors, lineNo, "LINE 需要先 PEN DOWN 落笔。"); break; }
                            if (!hasPosition) { Fail(errors, lineNo, "LINE 之前必须先用 MOVE 或已经画过一条线来设定当前位置。"); break; }
                            if (!InBounds(x, y, cw, ch)) { Fail(errors, lineNo, string.Format("目标点 ({0}, {1}) 超出画布 {2}×{3}。", x, y, cw, ch)); break; }
                            if (Math.Abs(x - curX) < 0.0001f && Math.Abs(y - curY) < 0.0001f) { Fail(errors, lineNo, "LINE 的起点和终点重合；画点请用很小的 CIRCLE 或 ELLIPSE。"); break; }
                            Operation op = new Operation(OpKind.Stroke, lineNo, speed);
                            op.ColorArgb = color; op.Width = width;
                            op.Points.Add(new PointF(curX, curY)); op.Points.Add(new PointF(x, y));
                            op.Length = CalculateLength(op.Points);
                            model.Operations.Add(op);
                            curX = x; curY = y;
                            break;
                        }
                        case "ARC":
                        {
                            float cx, cy, r, sweep;
                            if (argCount != 4 || !TryFloat(tok[1], out cx) || !TryFloat(tok[2], out cy)
                                || !TryFloat(tok[3], out r) || !TryFloat(tok[4], out sweep))
                            { Fail(errors, lineNo, "用法：ARC 圆心x 圆心y 半径 扫过角度；正数逆时针，负数顺时针，范围 -360 到 360。"); break; }
                            if (!penDown) { Fail(errors, lineNo, "ARC 需要先 PEN DOWN 落笔。"); break; }
                            if (!hasPosition) { Fail(errors, lineNo, "ARC 之前必须先用 MOVE 或 LINE 把笔尖放到圆弧起点。"); break; }
                            if (r <= 0f) { Fail(errors, lineNo, "ARC 的半径必须大于 0。"); break; }
                            if (sweep == 0f || Math.Abs(sweep) > 360f) { Fail(errors, lineNo, "ARC 扫过角度必须在 -360 到 360 之间且不能为 0。"); break; }
                            if (cx - r < 0f || cy - r < 0f || cx + r > cw || cy + r > ch)
                            { Fail(errors, lineNo, "ARC 所在的整圆超出了画布边界。"); break; }
                            double dx = curX - cx, dy = curY - cy;
                            double actualR = Math.Sqrt(dx * dx + dy * dy);
                            if (Math.Abs(actualR - r) > Math.Max(0.75, r * 0.002))
                            { Fail(errors, lineNo, string.Format("ARC 要求当前位置就在圆周上：半径是 {0}，当前位置到圆心距离是 {1:0.###}。", r, actualR)); break; }
                            double start = Math.Atan2(dy, dx);
                            int n = Math.Max(8, (int)Math.Ceiling(Math.Abs(sweep) / 2.0));
                            Operation op = new Operation(OpKind.Stroke, lineNo, speed);
                            op.ColorArgb = color; op.Width = width;
                            op.Points.Add(new PointF(curX, curY));
                            double sweepRad = sweep * Math.PI / 180.0;
                            for (int i = 1; i <= n; i++)
                            {
                                double a = start + sweepRad * i / n;
                                op.Points.Add(new PointF(cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a)));
                            }
                            if (Math.Abs(sweep) == 360f) op.Points[n] = op.Points[0];
                            op.Length = CalculateLength(op.Points);
                            model.Operations.Add(op);
                            curX = op.Points[n].X; curY = op.Points[n].Y;
                            break;
                        }
                        case "CIRCLE":
                        case "ELLIPSE":
                        {
                            bool circle = cmd == "CIRCLE";
                            int need = circle ? 3 : 4;
                            float cx, cy, rx, ry = 0f;
                            if (argCount != need || !TryFloat(tok[1], out cx) || !TryFloat(tok[2], out cy) || !TryFloat(tok[3], out rx)
                                || (!circle && !TryFloat(tok[4], out ry)))
                            { Fail(errors, lineNo, circle ? "用法：CIRCLE 圆心x 圆心y 半径。" : "用法：ELLIPSE 圆心x 圆心y 横向半径 纵向半径。"); break; }
                            if (circle) ry = rx;
                            if (!penDown) { Fail(errors, lineNo, cmd + " 需要先 PEN DOWN 落笔。"); break; }
                            if (rx <= 0f || ry <= 0f) { Fail(errors, lineNo, cmd + " 的半径必须大于 0。"); break; }
                            if (cx - rx < 0f || cy - ry < 0f || cx + rx > cw || cy + ry > ch)
                            { Fail(errors, lineNo, cmd + " 超出了画布边界。"); break; }
                            Operation op = new Operation(OpKind.Stroke, lineNo, speed);
                            op.ColorArgb = color; op.Width = width;
                            op.Points = MakeEllipse(cx, cy, rx, ry);
                            op.Length = CalculateLength(op.Points);
                            model.Operations.Add(op);
                            curX = cx + rx; curY = cy; hasPosition = true;
                            break;
                        }
                        case "RECT":
                        {
                            float x1, y1, x2, y2;
                            if (argCount != 4 || !TryFloat(tok[1], out x1) || !TryFloat(tok[2], out y1) || !TryFloat(tok[3], out x2) || !TryFloat(tok[4], out y2))
                            { Fail(errors, lineNo, "用法：RECT x1 y1 x2 y2，画轴对齐矩形。"); break; }
                            if (!penDown) { Fail(errors, lineNo, "RECT 需要先 PEN DOWN 落笔。"); break; }
                            float minX = Math.Min(x1, x2), maxX = Math.Max(x1, x2), minY = Math.Min(y1, y2), maxY = Math.Max(y1, y2);
                            if (maxX - minX < 0.0001f || maxY - minY < 0.0001f) { Fail(errors, lineNo, "RECT 的宽和高都必须大于 0。"); break; }
                            if (!InBounds(minX, minY, cw, ch) || !InBounds(maxX, maxY, cw, ch)) { Fail(errors, lineNo, "RECT 超出了画布边界。"); break; }
                            Operation op = new Operation(OpKind.Stroke, lineNo, speed);
                            op.ColorArgb = color; op.Width = width;
                            op.Points.Add(new PointF(minX, minY)); op.Points.Add(new PointF(maxX, minY));
                            op.Points.Add(new PointF(maxX, maxY)); op.Points.Add(new PointF(minX, maxY)); op.Points.Add(new PointF(minX, minY));
                            op.Length = CalculateLength(op.Points);
                            model.Operations.Add(op);
                            curX = minX; curY = minY; hasPosition = true;
                            break;
                        }
                        case "PLINE":
                        {
                            if (argCount < 4 || argCount % 2 != 0)
                            { Fail(errors, lineNo, "用法：PLINE x1 y1 x2 y2 ...，至少两个顶点，坐标成对。"); break; }
                            if (!penDown) { Fail(errors, lineNo, "PLINE 需要先 PEN DOWN 落笔。"); break; }
                            Operation op = new Operation(OpKind.Stroke, lineNo, speed);
                            op.ColorArgb = color; op.Width = width;
                            bool valid = true;
                            for (int i = 1; i < tok.Length; i += 2)
                            {
                                float px, py;
                                if (!TryFloat(tok[i], out px) || !TryFloat(tok[i + 1], out py)
                                    || !InBounds(px, py, cw, ch))
                                { Fail(errors, lineNo, "PLINE 的每个顶点都必须是画布范围内的成对数字。"); valid = false; break; }
                                op.Points.Add(new PointF(px, py));
                            }
                            if (valid)
                            {
                                op.Length = CalculateLength(op.Points);
                                model.Operations.Add(op);
                                curX = op.Points[op.Points.Count - 1].X; curY = op.Points[op.Points.Count - 1].Y; hasPosition = true;
                            }
                            break;
                        }
                        case "FILL":
                        case "PAINT":
                        {
                            float x, y;
                            if (argCount != 2 || !TryFloat(tok[1], out x) || !TryFloat(tok[2], out y)) { Fail(errors, lineNo, cmd == "PAINT" ? "用法：PAINT x y，用当前颜色只填充与该点像素完全同色的封闭区域。" : "用法：FILL x y，用当前颜色填满该点所在的封闭区域。"); break; }
                            if (x < 0f || y < 0f || x > cw || y > ch) { Fail(errors, lineNo, string.Format("填充点 ({0}, {1}) 超出画布 {2}×{3}。", x, y, cw, ch)); break; }
                            Operation op = new Operation(OpKind.Fill, lineNo, speed);
                            op.ColorArgb = color; op.Width = width; op.X = x; op.Y = y;
                            op.ExactFill = cmd == "PAINT";
                            model.Operations.Add(op);
                            break;
                        }
                        case "POLY":
                        {
                            if (argCount < 6 || argCount % 2 != 0)
                            { Fail(errors, lineNo, "用法：POLY x1 y1 x2 y2 x3 y3 ...，至少三个顶点，坐标成对。"); break; }
                            Operation op = new Operation(OpKind.Fill, lineNo, speed);
                            op.ColorArgb = color; op.Width = width;
                            bool valid = true;
                            for (int i = 1; i < tok.Length; i += 2)
                            {
                                float px, py;
                                if (!TryFloat(tok[i], out px) || !TryFloat(tok[i + 1], out py)
                                    || !InBounds(px, py, cw, ch))
                                { Fail(errors, lineNo, "POLY 的每个顶点都必须是画布范围内的成对数字。"); valid = false; break; }
                                op.Points.Add(new PointF(px, py));
                            }
                            if (valid) model.Operations.Add(op);
                            break;
                        }
                        default:
                            Fail(errors, lineNo, string.Format("不认识的指令「{0}」。支持：CANVAS、COLOR、WIDTH、SPEED、PEN、MOVE、LINE、PLINE、ARC、CIRCLE、ELLIPSE、RECT、FILL、PAINT、POLY。", tok[0]));
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Fail(errors, lineNo, "解析时出错：" + ex.Message);
                }
            }
            if (errors.Count == 0 && model.Operations.Count == 0)
                errors.Add("脚本里没有可绘制的内容。请至少写一条 MOVE / LINE / PLINE / ARC / CIRCLE / ELLIPSE / RECT / FILL / PAINT / POLY。");
            if (model.Operations.Count > 20000) errors.Add("绘制操作超过 20000 条，请拆成多个脚本。");
            return errors.Count == 0;
        }
    }

    public sealed class RasterEngine : IDisposable
    {
        public readonly int CanvasWidth;
        public readonly int CanvasHeight;
        public readonly int Scale;
        public readonly Bitmap ArtBitmap;
        public readonly Bitmap FillsLayer;
        // 当前正在动画绘制的一笔只画在这一层；笔尖抵达终点前不并入成品，
        // 避免每一帧的圆帽反复叠在抗锯齿边缘上，成品随帧率变粗。
        public readonly Bitmap ActiveLayer;
        public readonly List<Operation> RenderedStrokes = new List<Operation>();
        public bool HasFilledPixels;
        public Operation ActiveStroke { get; private set; }
        public float ActiveStrokeProgress { get; private set; }

        private readonly Graphics artGraphics;
        private readonly Graphics fillsGraphics;
        private readonly Graphics activeGraphics;
        private readonly Bitmap strokeMask;
        private readonly Graphics strokeMaskGraphics;
        private bool disposed;

        public RasterEngine(int canvasWidth, int canvasHeight, int scale)
        {
            CanvasWidth = canvasWidth;
            CanvasHeight = canvasHeight;
            Scale = scale;
            int pw = canvasWidth * scale + 1;
            int ph = canvasHeight * scale + 1;
            try
            {
                ArtBitmap = new Bitmap(pw, ph, PixelFormat.Format32bppArgb);
                FillsLayer = new Bitmap(pw, ph, PixelFormat.Format32bppArgb);
                ActiveLayer = new Bitmap(pw, ph, PixelFormat.Format32bppArgb);
                strokeMask = new Bitmap(pw, ph, PixelFormat.Format32bppArgb);
                artGraphics = Graphics.FromImage(ArtBitmap);
                fillsGraphics = Graphics.FromImage(FillsLayer);
                activeGraphics = Graphics.FromImage(ActiveLayer);
                strokeMaskGraphics = Graphics.FromImage(strokeMask);
                Configure(artGraphics);
                Configure(fillsGraphics);
                Configure(activeGraphics);
                Configure(strokeMaskGraphics);
                Clear();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static void Configure(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.CompositingMode = CompositingMode.SourceOver;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public void Clear()
        {
            artGraphics.Clear(Color.Transparent);
            fillsGraphics.Clear(Color.Transparent);
            activeGraphics.Clear(Color.Transparent);
            strokeMaskGraphics.Clear(Color.Transparent);
            RenderedStrokes.Clear();
            HasFilledPixels = false;
            ActiveStroke = null;
            ActiveStrokeProgress = 0f;
        }

        public PointF ToDevice(float logicalX, float logicalY)
        {
            return new PointF(logicalX * Scale, (CanvasHeight - logicalY) * Scale);
        }

        private static PointF Lerp(PointF a, PointF b, float t)
        {
            return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        private void DrawStrokeRangeTo(Graphics target, Operation op, float startDist, float endDist)
        {
            if (op == null || op.Kind != OpKind.Stroke || op.Points.Count < 2) return;
            if (endDist <= startDist + 0.00001f) return;
            if (startDist < 0f) startDist = 0f;
            if (endDist > op.Length) endDist = op.Length;
            if (endDist <= startDist + 0.00001f) return;
            List<PointF> pts = BuildStrokePoints(op, startDist, endDist);
            if (pts.Count < 2) return;
            float penWidth = Math.Max(1f, op.Width * Scale);
            using (Pen pen = new Pen(Color.FromArgb(op.ColorArgb), penWidth))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                target.DrawLines(pen, pts.ToArray());
            }
        }

        // 直接画到成品。起终帽只画一次；笔画同时登记到遮罩，填充不会回写线条。
        public void DrawStrokeRange(Operation op, float startDist, float endDist)
        {
            DrawStrokeRangeTo(artGraphics, op, startDist, endDist);
            if (op == null || op.Kind != OpKind.Stroke) return;
            float a = Math.Max(0f, startDist), b = Math.Min(op.Length, endDist);
            if (b <= a + 0.00001f) return;
            List<PointF> pts = BuildStrokePoints(op, a, b);
            if (pts.Count < 2) return;
            using (Pen maskPen = new Pen(Color.White, Math.Max(1f, op.Width * Scale)))
            {
                maskPen.StartCap = LineCap.Round;
                maskPen.EndCap = LineCap.Round;
                maskPen.LineJoin = LineJoin.Round;
                strokeMaskGraphics.DrawLines(maskPen, pts.ToArray());
            }
        }

        private List<PointF> BuildStrokePoints(Operation op, float startDist, float endDist)
        {
            List<PointF> pts = new List<PointF>();
            float traversed = 0f;
            for (int i = 1; i < op.Points.Count; i++)
            {
                PointF a = op.Points[i - 1];
                PointF b = op.Points[i];
                float dx = b.X - a.X, dy = b.Y - a.Y;
                float segLen = (float)Math.Sqrt(dx * dx + dy * dy);
                if (segLen < 0.000001f) continue;
                float segStart = traversed;
                float segEnd = traversed + segLen;
                if (segEnd > startDist + 0.00001f && segStart < endDist - 0.00001f)
                {
                    float t0 = Math.Max(0f, (startDist - segStart) / segLen);
                    float t1 = Math.Min(1f, (endDist - segStart) / segLen);
                    PointF d0 = ToDevice(Lerp(a, b, t0).X, Lerp(a, b, t0).Y);
                    PointF d1 = ToDevice(Lerp(a, b, t1).X, Lerp(a, b, t1).Y);
                    if (pts.Count == 0) pts.Add(d0);
                    else
                    {
                        PointF last = pts[pts.Count - 1];
                        if (Math.Abs(last.X - d0.X) + Math.Abs(last.Y - d0.Y) > 0.001f) pts.Add(d0);
                    }
                    pts.Add(d1);
                }
                traversed = segEnd;
                if (traversed >= endDist - 0.00001f) break;
            }
            return pts;
        }

        // 动画中的笔画：每帧清掉临时层，从笔迹起点重画到当前进度，而不是把增量块叠进成品。
        public void ShowStrokeProgress(Operation op, float progress)
        {
            if (op == null || op.Kind != OpKind.Stroke) return;
            activeGraphics.Clear(Color.Transparent);
            float p = Math.Max(0f, Math.Min(op.Length, progress));
            ActiveStroke = op;
            ActiveStrokeProgress = p;
            if (p > 0.00001f) DrawStrokeRangeTo(activeGraphics, op, 0f, p);
        }

        // 抵达终点：弃掉临时层，按静态渲染同一入口把整笔只画一次到成品。
        public void CommitActiveStroke(Operation op)
        {
            activeGraphics.Clear(Color.Transparent);
            ActiveStroke = null;
            ActiveStrokeProgress = 0f;
            if (op == null || op.Kind != OpKind.Stroke) return;
            DrawStrokeRange(op, 0f, op.Length);
            RecordStroke(op);
        }

        // 暂停/运行中导出时，把正在画的这一笔已到笔尖的部分也交给 SVG。
        public List<PointF> ActiveStrokeLogicalPoints()
        {
            List<PointF> logical = new List<PointF>();
            if (ActiveStroke == null || ActiveStrokeProgress <= 0.00001f) return logical;
            foreach (PointF d in BuildStrokePoints(ActiveStroke, 0f, ActiveStrokeProgress))
                logical.Add(new PointF(d.X / Scale, CanvasHeight - d.Y / Scale));
            return logical;
        }

        public void RecordStroke(Operation op)
        {
            if (op != null && op.Kind == OpKind.Stroke) RenderedStrokes.Add(op);
        }

        private static int Channel(int argb, int shift) { return (argb >> shift) & 255; }

        private static bool Matches(int pixel, int target, bool targetTransparent)
        {
            int a = Channel(pixel, 24);
            if (targetTransparent) return a <= 48;
            if (a < 240) return false;
            int diff = Math.Abs(Channel(pixel, 16) - Channel(target, 16))
                     + Math.Abs(Channel(pixel, 8) - Channel(target, 8))
                     + Math.Abs(Channel(pixel, 0) - Channel(target, 0));
            return diff <= 36;
        }

        public int FloodFill(float logicalX, float logicalY, Color replacement, bool exact = false)
        {
            int w = ArtBitmap.Width, h = ArtBitmap.Height;
            int sx = (int)Math.Round(logicalX * Scale);
            int sy = (int)Math.Round((CanvasHeight - logicalY) * Scale);
            if (sx < 0) sx = 0; if (sx >= w) sx = w - 1;
            if (sy < 0) sy = 0; if (sy >= h) sy = h - 1;
            int repl = replacement.ToArgb();
            Rectangle rect = new Rectangle(0, 0, w, h);
            int rowInts;
            int[] pixels;
            BitmapData bd = ArtBitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                rowInts = bd.Stride / 4;
                pixels = new int[rowInts * h];
                Marshal.Copy(bd.Scan0, pixels, 0, pixels.Length);
            }
            finally
            {
                ArtBitmap.UnlockBits(bd);
            }
            int target = pixels[sy * rowInts + sx];
            bool targetTransparent = Channel(target, 24) <= 48;
            // 写入色若仍落在目标色的容差内，扫描线永远无法把新像素与旧区域区分开。
            // 同色/近色重填没有可见变化，直接跳过，不能进入洪泛循环。
            if (exact ? repl == target : Matches(repl, target, targetTransparent)) return 0;

            // 笔画保护层只需要 alpha 是否存在，压成 0/1/2 的字节数组，避免再持有一份 int[]。
            // 0 = 可填，1 = 被已有笔画保护，2 = 本次已填。
            byte[] mask = new byte[rowInts * h];
            BitmapData md = strokeMask.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int[] row = new int[rowInts];
                IntPtr rowPtr = md.Scan0;
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(rowPtr, row, 0, rowInts);
                    rowPtr = new IntPtr(rowPtr.ToInt64() + md.Stride);
                    int baseIdx = y * rowInts;
                    for (int x = 0; x < rowInts; x++)
                        if (((row[x] >> 24) & 255) != 0) mask[baseIdx + x] = 1;
                }
            }
            finally
            {
                strokeMask.UnlockBits(md);
            }

            Stack<int> seeds = new Stack<int>();
            seeds.Push(sy * rowInts + sx);
            int filled = 0;
            while (seeds.Count > 0)
            {
                int seed = seeds.Pop();
                int y = seed / rowInts;
                int x = seed - y * rowInts;
                if (!CanFill(pixels, mask, y * rowInts + x, target, targetTransparent, exact)) continue;
                int xl = x;
                while (xl > 0 && CanFill(pixels, mask, y * rowInts + xl - 1, target, targetTransparent, exact)) xl--;
                int xr = x;
                while (xr < w - 1 && CanFill(pixels, mask, y * rowInts + xr + 1, target, targetTransparent, exact)) xr++;
                for (int xi = xl; xi <= xr; xi++)
                {
                    int idx = y * rowInts + xi;
                    pixels[idx] = repl;
                    mask[idx] = 2;
                    filled++;
                }
                if (y > 0) PushRuns(pixels, mask, seeds, y - 1, xl, xr, rowInts, target, targetTransparent, exact);
                if (y < h - 1) PushRuns(pixels, mask, seeds, y + 1, xl, xr, rowInts, target, targetTransparent, exact);
            }
            if (filled == 0) return 0;

            bd = ArtBitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                Marshal.Copy(pixels, 0, bd.Scan0, pixels.Length);
            }
            finally
            {
                ArtBitmap.UnlockBits(bd);
            }

            BitmapData fd = FillsLayer.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int frow = fd.Stride / 4;
                int[] row = new int[frow];
                IntPtr rowPtr = fd.Scan0;
                for (int y = 0; y < h; y++)
                {
                    int baseIdx = y * rowInts;
                    bool changed = false;
                    for (int x = 0; x < w; x++)
                        if (mask[baseIdx + x] == 2) { changed = true; break; }
                    if (changed)
                    {
                        Marshal.Copy(rowPtr, row, 0, frow);
                        for (int x = 0; x < w; x++)
                            if (mask[baseIdx + x] == 2) row[x] = repl;
                        Marshal.Copy(row, 0, rowPtr, frow);
                    }
                    rowPtr = new IntPtr(rowPtr.ToInt64() + fd.Stride);
                }
            }
            finally
            {
                FillsLayer.UnlockBits(fd);
            }
            HasFilledPixels = true;
            return filled;
        }

        // 平滑多边形：由 GraphicsPath 在高倍画布上抗锯齿填充，供轮廓临摹脚本直接落一整个色块。
        public void FillPolygon(Operation op)
        {
            if (op == null || op.Points == null || op.Points.Count < 3) return;
            PointF[] pts = new PointF[op.Points.Count];
            for (int i = 0; i < op.Points.Count; i++)
                pts[i] = ToDevice(op.Points[i].X, op.Points[i].Y);
            using (SolidBrush brush = new SolidBrush(op.StrokeColor))
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(pts);
                artGraphics.FillPath(brush, path);
                fillsGraphics.FillPath(brush, path);
                using (Pen edge = new Pen(op.StrokeColor, 0.35f * Scale))
                {
                    edge.LineJoin = LineJoin.Round;
                    artGraphics.DrawPath(edge, path);
                    fillsGraphics.DrawPath(edge, path);
                }
            }
            HasFilledPixels = true;
        }

        private static bool CanFill(int[] pixels, byte[] mask, int idx, int target, bool targetTransparent, bool exact)
        {
            return mask[idx] == 0 && (exact ? pixels[idx] == target : Matches(pixels[idx], target, targetTransparent));
        }

        private static void PushRuns(int[] pixels, byte[] mask, Stack<int> seeds, int y, int xl, int xr, int rowInts, int target, bool targetTransparent, bool exact)
        {
            bool inRun = false;
            for (int x = xl; x <= xr; x++)
            {
                bool ok = CanFill(pixels, mask, y * rowInts + x, target, targetTransparent, exact);
                if (ok && !inRun) { seeds.Push(y * rowInts + x); inRun = true; }
                else if (!ok) inRun = false;
            }
        }

        public void ExecuteProgram(ProgramModel program)
        {
            foreach (Operation op in program.Operations)
            {
                if (op.Kind == OpKind.Stroke)
                {
                    DrawStrokeRange(op, 0f, op.Length);
                    RecordStroke(op);
                }
                else if (op.Kind == OpKind.Fill)
                {
                    if (op.Points.Count >= 3) FillPolygon(op);
                    else FloodFill(op.X, op.Y, Color.FromArgb(op.ColorArgb), op.ExactFill);
                }
            }
        }

        public void SaveCompositePng(string path)
        {
            using (Bitmap composite = new Bitmap(ArtBitmap.Width, ArtBitmap.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(composite))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, composite.Width, composite.Height), Color.FromArgb(7, 18, 32), Color.FromArgb(12, 34, 54), 90f))
                    {
                        g.FillRectangle(bg, 0, 0, composite.Width, composite.Height);
                    }
                    g.DrawImageUnscaled(ArtBitmap, 0, 0);
                    if (ActiveStroke != null) g.DrawImageUnscaled(ActiveLayer, 0, 0);
                }
                composite.Save(path, ImageFormat.Png);
            }
        }

        public void SaveTransparentPng(string path)
        {
            if (ActiveStroke == null)
            {
                ArtBitmap.Save(path, ImageFormat.Png);
                return;
            }
            using (Bitmap composite = new Bitmap(ArtBitmap.Width, ArtBitmap.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(composite))
                {
                    g.DrawImageUnscaled(ArtBitmap, 0, 0);
                    g.DrawImageUnscaled(ActiveLayer, 0, 0);
                }
                composite.Save(path, ImageFormat.Png);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (artGraphics != null) artGraphics.Dispose();
            if (fillsGraphics != null) fillsGraphics.Dispose();
            if (activeGraphics != null) activeGraphics.Dispose();
            if (strokeMaskGraphics != null) strokeMaskGraphics.Dispose();
            if (ArtBitmap != null) ArtBitmap.Dispose();
            if (FillsLayer != null) FillsLayer.Dispose();
            if (ActiveLayer != null) ActiveLayer.Dispose();
            if (strokeMask != null) strokeMask.Dispose();
        }
    }

    public static class SvgExporter
    {
        private static string Hex(int argb)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", (argb >> 16) & 255, (argb >> 8) & 255, argb & 255);
        }

        public static void Export(string path, ProgramModel program, RasterEngine engine, List<Operation> strokes)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendFormat(inv, "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"{0}\" height=\"{1}\" viewBox=\"0 0 {0} {1}\">\n", program.CanvasWidth, program.CanvasHeight);
            sb.AppendFormat(inv, "  <rect width=\"{0}\" height=\"{1}\" fill=\"#0b1c2b\"/>\n", program.CanvasWidth, program.CanvasHeight);
            bool hasFloodFill = false;
            foreach (Operation op in program.Operations)
                if (op.Kind == OpKind.Fill && op.Points.Count < 3) { hasFloodFill = true; break; }
            bool rasterFills = engine.HasFilledPixels && hasFloodFill;
            if (rasterFills)
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    engine.FillsLayer.Save(ms, ImageFormat.Png);
                    sb.AppendFormat(inv, "  <image x=\"0\" y=\"0\" width=\"{0}\" height=\"{1}\" image-rendering=\"auto\" xlink:href=\"data:image/png;base64,{2}\"/>\n", program.CanvasWidth, program.CanvasHeight, Convert.ToBase64String(ms.ToArray()));
                }
            }
            else
            {
                foreach (Operation op in program.Operations)
                {
                    if (op.Kind != OpKind.Fill || op.Points.Count < 3) continue;
                    sb.AppendFormat(inv, "  <polygon fill=\"{0}\" stroke=\"{0}\" stroke-width=\"0.35\" stroke-linejoin=\"round\" points=\"", Hex(op.ColorArgb));
                    for (int i = 0; i < op.Points.Count; i++)
                    {
                        if (i > 0) sb.Append(' ');
                        sb.AppendFormat(inv, "{0:0.###},{1:0.###}", op.Points[i].X, program.CanvasHeight - op.Points[i].Y);
                    }
                    sb.AppendLine("\"/>");
                }
            }
            foreach (Operation op in strokes)
            {
                if (op.Kind != OpKind.Stroke || op.Points.Count < 2) continue;
                AppendPolyline(sb, inv, op, op.Points, program.CanvasHeight);
            }
            if (engine.ActiveStroke != null)
                AppendPolyline(sb, inv, engine.ActiveStroke, engine.ActiveStrokeLogicalPoints(), program.CanvasHeight);
            sb.AppendLine("</svg>");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static void AppendPolyline(StringBuilder sb, CultureInfo inv, Operation op, List<PointF> points, int canvasHeight)
        {
            if (op == null || op.Kind != OpKind.Stroke || points == null || points.Count < 2) return;
            sb.AppendFormat(inv, "  <polyline fill=\"none\" stroke=\"{0}\" stroke-width=\"{1:0.###}\" stroke-linecap=\"round\" stroke-linejoin=\"round\" points=\"", Hex(op.ColorArgb), op.Width);
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.AppendFormat(inv, "{0:0.###},{1:0.###}", points[i].X, canvasHeight - points[i].Y);
            }
            sb.AppendLine("\"/>");
        }
    }
}
