using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Xml;
using PlotScript;

internal static class Program
{
    private static int passed = 0;
    private static int failed = 0;
    private static string root = "";
    private static readonly StringBuilder Report = new StringBuilder();

    private static void Check(string name, bool condition, string detail)
    {
        if (condition)
        {
            passed++;
            Report.AppendLine("PASS  " + name + (detail.Length > 0 ? "  [" + detail + "]" : ""));
        }
        else
        {
            failed++;
            Report.AppendLine("FAIL  " + name + "  " + detail);
        }
    }

    private static void CheckParse(string name, string script, bool shouldPass)
    {
        try
        {
            ProgramModel m;
            List<string> errs;
            bool ok = CommandParser.TryParse(script, out m, out errs);
            Check(name, ok == shouldPass, ok ? ("ops=" + m.Operations.Count) : ("errors=" + errs.Count + " first=" + (errs.Count > 0 ? errs[0] : "")));
        }
        catch (Exception ex)
        {
            Check(name, false, "threw " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static int CountOpaque(Bitmap bmp)
    {
        int n = 0;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
                if (bmp.GetPixel(x, y).A > 0) n++;
        return n;
    }

    private static string TempFile(string suffix)
    {
        return Path.Combine(Path.GetTempPath(), "plotscript_test_" + Guid.NewGuid().ToString("N") + suffix);
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        root = args.Length > 0 ? args[0] : Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        Console.WriteLine("root=" + root);
        try
        {
            ParserTests();
            FillTests();
            RegressionTests();
            OutputTests();
            PolygonTests();
            ExampleTests();
        }
        catch (Exception ex)
        {
            failed++;
            Report.AppendLine("FATAL " + ex);
        }
        Report.AppendLine();
        Report.AppendLine("RESULT passed=" + passed + " failed=" + failed + " total=" + (passed + failed));
        string reportPath = Path.Combine(root, "tests", "last-report.txt");
        try { File.WriteAllText(reportPath, Report.ToString(), new UTF8Encoding(false)); } catch { }
        Console.WriteLine("RESULT passed=" + passed + " failed=" + failed + " total=" + (passed + failed));
        return failed == 0 ? 0 : 1;
    }

    private static void ParserTests()
    {
        ProgramModel m; List<string> errs;
        string good = "# comment\r\nCANVAS 400 300\r\nCOLOR #ff8800 // orange\r\nWIDTH 12\r\nSPEED 200\r\nPEN UP\r\nMOVE 10 20\r\nPEN DOWN\r\nLINE 100 20\r\nCIRCLE 100 100 30\r\nELLIPSE 250 150 40 20\r\nRECT 300 200 360 250\r\nPEN UP\r\nFILL 10 20 ; last point\r\n";
        bool ok = CommandParser.TryParse(good, out m, out errs);
        Check("T01 完整脚本解析通过", ok && errs.Count == 0, ok ? "ops=" + m.Operations.Count : string.Join(" | ", errs));
        Check("T02 画布尺寸与指令计数", ok && m.CanvasWidth == 400 && m.CanvasHeight == 300 && m.Operations.Count == 6, ok ? ("canvas=" + m.CanvasWidth + "x" + m.CanvasHeight + " ops=" + m.Operations.Count) : "parse failed");
        if (ok)
        {
            int moves = 0, strokes = 0, fills = 0;
            foreach (Operation op in m.Operations) { if (op.Kind == OpKind.Move) moves++; else if (op.Kind == OpKind.Stroke) strokes++; else fills++; }
            Check("T03 MOVE/笔画/FILL 类型统计", moves == 1 && strokes == 4 && fills == 1, moves + "/" + strokes + "/" + fills);
            Check("T04 LINE 继承颜色与笔宽", m.Operations[1].ColorArgb == unchecked((int)0xFFFF8800) && Math.Abs(m.Operations[1].Width - 12f) < 0.001f && Math.Abs(m.Operations[1].Speed - 200f) < 0.001f, m.Operations[1].SourceLine.ToString());
            Check("T05 CIRCLE 闭合且长度≈周长", Math.Abs(m.Operations[2].Length - (float)(2 * Math.PI * 30)) < 0.3f && m.Operations[2].Points[0].Equals(m.Operations[2].Points[m.Operations[2].Points.Count - 1]), "len=" + m.Operations[2].Length.ToString("0.00"));
            Check("T06 RECT 长度=2*(宽+高)", Math.Abs(m.Operations[4].Length - 220f) < 0.01f, "len=" + m.Operations[4].Length.ToString("0.00"));
            Check("T07 FILL 捕获坐标与颜色", m.Operations[5].Kind == OpKind.Fill && m.Operations[5].X == 10f && m.Operations[5].Y == 20f && m.Operations[5].ColorArgb == unchecked((int)0xFFFF8800), "");
        }

        CheckParse("T08 未知指令被拒绝", "CANVAS 300 300\nDRAW 1 2\n", false);
        ok = CommandParser.TryParse("CANVAS 300 300\nMOVE 10 20\nGOTO 9 9\nLINE 50 50\n", out m, out errs);
        Check("T09 多个错误一次报全且带行号", !ok && errs.Count == 2 && errs[0].Contains("第 3 行") && errs[1].Contains("第 4 行"), errs.Count > 1 ? errs[0] + " | " + errs[1] : "errors=" + errs.Count);
        CheckParse("T10 超出画布的 MOVE 被拒绝", "CANVAS 300 300\nMOVE 301 20\n", false);
        CheckParse("T11 负坐标被拒绝", "CANVAS 300 300\nMOVE -1 20\n", false);
        CheckParse("T12 落笔状态 MOVE 被拒绝", "CANVAS 300 300\nMOVE 10 10\nPEN DOWN\nMOVE 50 50\n", false);
        CheckParse("T13 未落笔 LINE 被拒绝", "CANVAS 300 300\nMOVE 10 10\nLINE 50 50\n", false);
        CheckParse("T14 没有起点 LINE 被拒绝", "CANVAS 300 300\nPEN DOWN\nLINE 50 50\n", false);
        CheckParse("T15 零长度 LINE 被拒绝", "CANVAS 300 300\nMOVE 10 10\nPEN DOWN\nLINE 10 10\n", false);
        CheckParse("T16 非法颜色被拒绝", "CANVAS 300 300\nCOLOR red\n", false);
        CheckParse("T17 非法笔宽被拒绝", "CANVAS 300 300\nWIDTH 0\n", false);
        CheckParse("T18 非法速度被拒绝", "CANVAS 300 300\nSPEED 99999\n", false);
        CheckParse("T19 CANVAS 过小被拒绝", "CANVAS 100 100\n", false);
        CheckParse("T19b CANVAS 面积过大被拒绝", "CANVAS 4000 4000\n", false);
        CheckParse("T19c CANVAS 面积上限内通过", "CANVAS 4000 1000\nMOVE 10 10\n", true);
        CheckParse("T20 CANVAS 重复声明被拒绝", "CANVAS 300 300\nCANVAS 400 400\n", false);
        CheckParse("T21 CANVAS 出现在绘制后报错", "MOVE 10 10\nCANVAS 300 300\n", false);
        CheckParse("T22 空脚本被拒绝", "# only a comment\n\n", false);
        CheckParse("T23 圆超出画布被拒绝", "CANVAS 300 300\nPEN UP\nMOVE 50 50\nPEN DOWN\nCIRCLE 50 50 60\n", false);
        CheckParse("T24 负半径被拒绝", "CANVAS 300 300\nPEN UP\nMOVE 50 50\nPEN DOWN\nCIRCLE 50 50 -2\n", false);
        CheckParse("T25 FILL 超出画布被拒绝", "CANVAS 300 300\nFILL 310 20\n", false);
        CheckParse("T26 ARC 起点不在圆周被拒绝", "CANVAS 300 300\nMOVE 160 150\nPEN DOWN\nARC 150 150 50 90\n", false);
        CheckParse("T27 ARC 扫角超范围被拒绝", "CANVAS 300 300\nMOVE 200 150\nPEN DOWN\nARC 150 150 50 400\n", false);

        ok = CommandParser.TryParse("CANVAS 300 300\nMOVE 150 100\nPEN DOWN\nARC 150 150 50 90\n", out m, out errs);
        bool arcOk = ok && m.Operations.Count == 2;
        if (arcOk)
        {
            Operation a = m.Operations[1];
            PointF last = a.Points[a.Points.Count - 1];
            arcOk = Math.Abs(last.X - 200f) < 0.05f && Math.Abs(last.Y - 150f) < 0.05f && Math.Abs(a.Length - (float)(Math.PI * 50 / 2)) < 0.2f;
            Check("T28 ARC 90° 终点与弧长", arcOk, ok ? string.Format("end=({0:0.00},{1:0.00}) len={2:0.00}", last.X, last.Y, a.Length) : "parse failed");
        }
        else Check("T28 ARC 90° 终点与弧长", false, "parse failed");
        CheckParse("T29 小写指令与逗号分隔可用", "canvas 300 300\npen up\nmove 10,20\npen down\nline 100,20\n", true);
        CheckParse("T30 同一行行内注释与分号截断", "CANVAS 300 300\nSPEED 100 ; 半角分号后忽略\nWIDTH 4 // 行内注释\nPEN UP\nMOVE 20 20\nPEN DOWN\nLINE 80 80\n", true);
        ok = CommandParser.TryParse("CANVAS 300 300\nCOLOR #5f76b0\nFILL 20 20\nPAINT 30 30\n", out m, out errs);
        Check("T31 PAINT 解析为精确同色填充，FILL 保持宽容模式", ok && m.Operations.Count == 2 && !m.Operations[0].ExactFill && m.Operations[1].ExactFill, ok ? "operations=" + m.Operations.Count : string.Join(" | ", errs));
    }

    private static void FillTests()
    {
        string closed = "CANVAS 300 300\nCOLOR #ffffff\nWIDTH 8\nPEN UP\nMOVE 100 150\nPEN DOWN\nCIRCLE 150 150 50\nPEN UP\nCOLOR #ff2020\nFILL 150 150\n";
        ProgramModel m; List<string> errs;
        bool ok = CommandParser.TryParse(closed, out m, out errs);
        using (RasterEngine eng = new RasterEngine(m.CanvasWidth, m.CanvasHeight, 2))
        {
            eng.ExecuteProgram(m);
            Color inside = eng.ArtBitmap.GetPixel(300, 300);
            Color outside = eng.ArtBitmap.GetPixel(40, 40);
            Color ring = eng.ArtBitmap.GetPixel(400, 300);
            Check("F01 闭合圆内部被填成指定颜色", inside.A == 255 && inside.R == 255 && inside.G == 32 && inside.B == 32, inside.ToString());
            Check("F02 填充不越过闭合轮廓", outside.A == 0, outside.ToString());
            Check("F03 轮廓线保持原色", ring.A == 255 && ring.R > 230 && ring.G > 230 && ring.B > 230, ring.ToString());
            Check("F04 只有一次填充且已记录", eng.HasFilledPixels && m.Operations.Count == 3, "ops=" + m.Operations.Count);

            int same = eng.FloodFill(150f, 150f, Color.FromArgb(255, 32, 32));
            Check("F05 同色重复填充直接跳过", same == 0, "same-color fill=" + same);
            int recolored = eng.FloodFill(150f, 150f, Color.FromArgb(30, 120, 240));
            Color innerAfter = eng.ArtBitmap.GetPixel(300, 300);
            Color outsideAfter = eng.ArtBitmap.GetPixel(40, 40);
            Check("F05b 换色重填只改封闭区域内部", recolored > 20000 && innerAfter.R == 30 && innerAfter.G == 120 && innerAfter.B == 240 && outsideAfter.A == 0, "recolored=" + recolored + " inner=" + innerAfter + " outside=" + outsideAfter.A);
        }

        string open = "CANVAS 300 300\nCOLOR #ffffff\nWIDTH 4\nPEN UP\nMOVE 100 100\nPEN DOWN\nLINE 300 100\nLINE 300 300\nLINE 100 300\nPEN UP\nCOLOR #ff3030\nFILL 150 150\n";
        CommandParser.TryParse(open, out m, out errs);
        using (RasterEngine eng = new RasterEngine(300, 300, 1))
        {
            int filled = eng.FloodFill(150f, 150f, Color.FromArgb(255, 32, 32));
            Check("F06 有缺口的轮廓会流到外面（可预测行为）", filled > 50000, "filled=" + filled + " canvasArea=" + (301 * 301));
            // Clean-open canvas: the fill must be visible outside the unfinished shape.
            Color escaped = eng.ArtBitmap.GetPixel(20, 20);
            Check("F07 溢出颜色确实到达轮廓外部", escaped.A == 255 && escaped.R == 255 && escaped.G == 32, escaped.ToString());
        }

        string nested = "CANVAS 300 300\nCOLOR #ffffff\nWIDTH 8\nPEN UP\nMOVE 100 150\nPEN DOWN\nCIRCLE 150 150 50\nPEN UP\nCOLOR #102050\nFILL 150 150\nCOLOR #00c080\nPEN UP\nMOVE 150 150\nPEN DOWN\nCIRCLE 150 150 22\nPEN UP\nCOLOR #ffd000\nFILL 150 150\n";
        CommandParser.TryParse(nested, out m, out errs);
        using (RasterEngine eng = new RasterEngine(300, 300, 2))
        {
            eng.ExecuteProgram(m);
            Color inner = eng.ArtBitmap.GetPixel(300, 300);
            Color outer = eng.ArtBitmap.GetPixel(300, 230);
            Check("F08 嵌套填充只改内圈", inner.R == 255 && inner.G == 208 && outer.R == 16 && outer.G == 32 && outer.B == 80, "inner=" + inner + " outer=" + outer);
        }

        string lineScript = "CANVAS 300 300\nCOLOR #ff0000\nWIDTH 10\nSPEED 300\nPEN UP\nMOVE 100 100\nPEN DOWN\nLINE 200 100\nPEN UP\n";
        CommandParser.TryParse(lineScript, out m, out errs);
        using (RasterEngine eng = new RasterEngine(300, 300, 2))
        {
            Operation op = m.Operations[1];
            float[] cuts = new float[] { 0f, 12.5f, 30f, 55f, 80f, 100f };
            for (int i = 1; i < cuts.Length; i++) eng.DrawStrokeRange(op, cuts[i - 1], cuts[i]);
            eng.RecordStroke(op);
            int opaque = CountOpaque(eng.ArtBitmap);
            Color mid1 = eng.ArtBitmap.GetPixel(250, 400);
            Color mid2 = eng.ArtBitmap.GetPixel(360, 400);
            Color tip = eng.ArtBitmap.GetPixel(400, 400);
            Check("F09 分段增量绘制连成一条完整线", mid1.R >= 250 && mid1.A == 255 && mid2.R >= 250 && tip.R >= 250 && opaque > 3500, "opaque=" + opaque + " mid1=" + mid1 + " mid2=" + mid2 + " tip=" + tip);
        }

        string exactScript = "CANVAS 240 240\nCOLOR #ffffff\nWIDTH 6\nPEN UP\nMOVE 30 30\nPEN DOWN\nRECT 30 30 210 210\nPEN UP\nCOLOR #5a70ab\nFILL 120 120\nCOLOR #5f76b0\nWIDTH 3\nMOVE 120 120\nPEN DOWN\nCIRCLE 120 120 40\n";
        ok = CommandParser.TryParse(exactScript, out m, out errs);
        using (RasterEngine eng = new RasterEngine(m.CanvasWidth, m.CanvasHeight, 2))
        {
            eng.ExecuteProgram(m);
            int normal = eng.FloodFill(120f, 120f, Color.FromArgb(255, 0x5f, 0x76, 0xb0));
            Color before = eng.ArtBitmap.GetPixel(240, 240);
            int exact = eng.FloodFill(120f, 120f, Color.FromArgb(255, 0x5f, 0x76, 0xb0), true);
            Color insideExact = eng.ArtBitmap.GetPixel(240, 240);
            Color outsideCircle = eng.ArtBitmap.GetPixel(160, 320);
            Check("F10 普通 FILL 仍跳过低对比度换色", ok && normal == 0 && before.R == 0x5a && before.G == 0x70 && before.B == 0xab, "normal=" + normal + " before=" + before + " parsed=" + ok + " canvas=" + m.CanvasWidth + "x" + m.CanvasHeight + " errs=" + string.Join(" | ", errs.ToArray()));
            Check("F11 PAINT 精确填充低对比度色阶", exact > 3000 && exact < 25000 && Math.Abs(insideExact.R - 0x5f) <= 2 && Math.Abs(insideExact.G - 0x76) <= 2 && Math.Abs(insideExact.B - 0xb0) <= 2, "exact=" + exact + " inside=" + insideExact);
            Check("F12 PAINT 不越过轮廓且不改外部底色", outsideCircle.R == 0x5a && outsideCircle.G == 0x70 && outsideCircle.B == 0xab, outsideCircle.ToString());
        }
    }

    private static void OutputTests()
    {
        string script = "CANVAS 300 300\nCOLOR #ffffff\nWIDTH 8\nPEN UP\nMOVE 100 150\nPEN DOWN\nCIRCLE 150 150 50\nPEN UP\nCOLOR #ff2020\nFILL 150 150\n";
        ProgramModel m; List<string> errs;
        CommandParser.TryParse(script, out m, out errs);
        string png = TempFile(".png"), transparent = TempFile(".png"), svg = TempFile(".svg"), composed = TempFile(".png");
        try
        {
            using (RasterEngine eng = new RasterEngine(300, 300, 2))
            {
                eng.ExecuteProgram(m);
                eng.SaveCompositePng(composed);
                eng.SaveTransparentPng(transparent);
                SvgExporter.Export(svg, m, eng, eng.RenderedStrokes);
                png = composed;
            }
            using (Image img = Image.FromFile(png))
                Check("O01 合成 PNG 尺寸=600×600+1 超采样边", img.Width == 601 && img.Height == 601, img.Width + "x" + img.Height);
            using (Bitmap bmp = LoadWithoutLock(png))
            {
                Color bg = bmp.GetPixel(10, 10);
                Check("O02 合成 PNG 有不透明深色背景", bg.A == 255 && bg.R < 30 && bg.G < 50 && bg.B < 80, bg.ToString());
                Color center = bmp.GetPixel(300, 300);
                Check("O03 合成 PNG 保留填充内容", center.R == 255 && center.G == 32 && center.B == 32, center.ToString());
            }
            using (Bitmap bmp = LoadWithoutLock(transparent))
            {
                Check("O04 透明 PNG 保留透明通道", bmp.GetPixel(10, 10).A == 0 && bmp.GetPixel(300, 300).A == 255, bmp.PixelFormat.ToString());
            }
            XmlDocument doc = new XmlDocument();
            doc.Load(svg);
            XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("s", "http://www.w3.org/2000/svg");
            XmlNodeList polylines = doc.SelectNodes("//s:polyline", ns);
            XmlNodeList images = doc.SelectNodes("//s:image", ns);
            XmlElement rootEl = doc.DocumentElement;
            Check("O05 SVG 是合法 XML 且带 viewBox", rootEl != null && rootEl.GetAttribute("viewBox") == "0 0 300 300", rootEl != null ? rootEl.GetAttribute("viewBox") : "null");
            Check("O06 SVG 含矢量笔画和填充图层", polylines != null && polylines.Count == 1 && images != null && images.Count == 1, "polylines=" + (polylines == null ? 0 : polylines.Count) + " images=" + (images == null ? 0 : images.Count));
            Check("O07 SVG 填充内嵌 PNG 数据", images != null && images.Count == 1 && images[0].Attributes["xlink:href"] != null && images[0].Attributes["xlink:href"].Value.StartsWith("data:image/png;base64,"), "");
        }
        catch (Exception ex)
        {
            Check("O01-O07 导出测试无异常", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            foreach (string p in new string[] { png, transparent, svg }) { try { if (File.Exists(p)) File.Delete(p); } catch { } }
        }
    }

    private static void RegressionTests()
    {
        // R01: replacement colour within the fill tolerance must be a no-op, not an endless seed loop.
        ProgramModel nearModel; List<string> errs;
        string near = "CANVAS 200 200\nCOLOR #ffffff\nWIDTH 6\nPEN UP\nMOVE 50 100\nPEN DOWN\nCIRCLE 100 100 50\nPEN UP\nCOLOR #ff0000\nFILL 100 100\nCOLOR #ff0a0a\nFILL 100 100\n";
        bool parsedNear = CommandParser.TryParse(near, out nearModel, out errs);
        using (RasterEngine eng = new RasterEngine(200, 200, 1))
        {
            eng.ExecuteProgram(nearModel);
            int again = eng.FloodFill(100f, 100f, Color.FromArgb(255, 255, 10, 10));
            Color c = eng.ArtBitmap.GetPixel(100, 100);
            Check("R01 容差内的近色重填立即返回且不改变像素", parsedNear && again == 0 && c.R == 255 && c.G == 0 && c.B == 0, "parsed=" + parsedNear + " errors=" + string.Join(" | ", errs.ToArray()) + " filled=" + again + " pixel=" + c);
        }

        // R02: a bucket fill never erases an already drawn stroke.
        ProgramModel protectModel;
        string protect = "CANVAS 200 200\nCOLOR #ff0000\nWIDTH 20\nPEN UP\nMOVE 30 110\nPEN DOWN\nLINE 170 110\nPEN UP\nCOLOR #0000ff\nFILL 100 110\n";
        bool parsedProtect = CommandParser.TryParse(protect, out protectModel, out errs);
        using (RasterEngine eng = new RasterEngine(200, 200, 2))
        {
            eng.ExecuteProgram(protectModel);
            Color c = eng.ArtBitmap.GetPixel(200, 180);
            Check("R02 填充不覆盖已有笔画", parsedProtect && c.A == 255 && c.R >= 250 && c.G <= 5 && c.B <= 5, "parsed=" + parsedProtect + " errors=" + string.Join(" | ", errs.ToArray()) + " pixel=" + c);
        }

        // R03: progressive preview lives on its own layer; committing it must equal one-shot rendering pixel for pixel.
        ProgramModel previewModel;
        string previewScript = "CANVAS 260 200\nCOLOR #66c8ff\nWIDTH 11\nSPEED 300\nPEN UP\nMOVE 25 45\nPEN DOWN\nLINE 80 140\nLINE 190 90\nPEN UP\nCOLOR #ffaa22\nWIDTH 3\nPEN DOWN\nCIRCLE 190 90 27\nPEN UP\n";
        bool parsedPreview = CommandParser.TryParse(previewScript, out previewModel, out errs);
        using (RasterEngine oneShot = new RasterEngine(260, 200, 2))
        using (RasterEngine staged = new RasterEngine(260, 200, 2))
        {
            oneShot.ExecuteProgram(previewModel);
            bool noCommittedArtWhileActive = false;
            foreach (Operation op in previewModel.Operations)
            {
                if (op.Kind != OpKind.Stroke) continue;
                float[] fractions = new float[] { 0.1f, 0.35f, 0.7f, 1f };
                foreach (float f in fractions)
                {
                    staged.ShowStrokeProgress(op, op.Length * f);
                    if (op == previewModel.Operations[1] && f < 1f)
                    {
                        noCommittedArtWhileActive = CountOpaque(staged.ArtBitmap) == 0 && staged.ActiveStroke != null && CountOpaque(staged.ActiveLayer) > 0;
                    }
                }
                staged.CommitActiveStroke(op);
            }
            bool identical = true;
            Color firstDiff = Color.Empty;
            for (int y = 0; y < oneShot.ArtBitmap.Height && identical; y++)
                for (int x = 0; x < oneShot.ArtBitmap.Width; x++)
                    if (oneShot.ArtBitmap.GetPixel(x, y).ToArgb() != staged.ArtBitmap.GetPixel(x, y).ToArgb()) { identical = false; firstDiff = staged.ArtBitmap.GetPixel(x, y); break; }
            Check("R03 动画临时层不入成品", parsedPreview && noCommittedArtWhileActive, "parsed=" + parsedPreview + " errors=" + string.Join(" | ", errs.ToArray()) + " activeOnly=" + noCommittedArtWhileActive);
            Check("R04 动画完成与一次性渲染逐像素一致", parsedPreview && identical && staged.RenderedStrokes.Count == oneShot.RenderedStrokes.Count && staged.ActiveStroke == null, "identical=" + identical + " diff=" + firstDiff + " strokes=" + staged.RenderedStrokes.Count + "/" + oneShot.RenderedStrokes.Count);
        }

        // R05/R06: pause in the middle of a stroke, then Single Step must commit the whole stroke, not only its tail.
        ProgramModel stepModel;
        string stepScript = "CANVAS 300 200\nCOLOR #ff2020\nWIDTH 10\nSPEED 300\nPEN UP\nMOVE 50 100\nPEN DOWN\nLINE 250 100\nPEN UP\nCOLOR #2080ff\nWIDTH 4\nSPEED 300\nPEN UP\nMOVE 80 160\nPEN DOWN\nLINE 220 160\nPEN UP\n";
        bool parsedStep = CommandParser.TryParse(stepScript, out stepModel, out errs);
        Operation firstStroke = null, secondStroke = null;
        if (parsedStep) foreach (Operation item in stepModel.Operations) if (item.Kind == OpKind.Stroke) { if (firstStroke == null) firstStroke = item; else if (secondStroke == null) secondStroke = item; }
        using (RasterEngine eng = new RasterEngine(300, 200, 2))
        {
            bool stagedOk = parsedStep && firstStroke != null && secondStroke != null;
            Color beforeCommit = Color.Empty, afterCommit = Color.Empty, afterNextPreview = Color.Empty;
            bool activeCleared = false;
            if (stagedOk)
            {
                eng.ShowStrokeProgress(firstStroke, firstStroke.Length * 0.5f);
                beforeCommit = eng.ArtBitmap.GetPixel(200, 200);
                // Program.SingleStep uses this engine entry so the visible prefix is redrawn into finished art.
                eng.CommitActiveStroke(firstStroke);
                afterCommit = eng.ArtBitmap.GetPixel(200, 200);
                activeCleared = eng.ActiveStroke == null && CountOpaque(eng.ActiveLayer) == 0;
                eng.ShowStrokeProgress(secondStroke, secondStroke.Length * 0.4f);
                afterNextPreview = eng.ArtBitmap.GetPixel(200, 200);
            }
            Check("R05 动画中段暂停后单步提交保留整笔前缀", stagedOk && beforeCommit.A == 0 && afterCommit.A == 255 && afterCommit.R >= 250 && afterCommit.G <= 40 && afterCommit.B <= 40 && activeCleared && eng.RenderedStrokes.Count == 1, "before=" + beforeCommit + " after=" + afterCommit + " tempCleared=" + activeCleared + " strokes=" + eng.RenderedStrokes.Count);
            Check("R06 下一笔预览清空临时层但不丢上一笔前缀", stagedOk && afterNextPreview.A == 255 && afterNextPreview.R >= 250 && afterNextPreview.G <= 40 && afterNextPreview.B <= 40, "pixel=" + afterNextPreview + " active=" + (eng.ActiveStroke != null));
        }
    }

    private static Bitmap LoadWithoutLock(string path)
    {
        using (Image src = Image.FromFile(path))
            return new Bitmap(src);
    }

    private static void ExampleTests()
    {
        string[] names = new string[] { "01-小肥鱼.pscript", "02-线切割风格零件.pscript", "03-闭合曲线与填充.pscript" };
        for (int i = 0; i < names.Length; i++)
        {
            string path = Path.Combine(root, "examples", names[i]);
            if (!File.Exists(path)) { Check("E0" + (i + 1) + " 示例存在：" + names[i], false, path); continue; }
            ProgramModel m; List<string> errs;
            bool ok = CommandParser.TryParse(File.ReadAllText(path, Encoding.UTF8), out m, out errs);
            Check("E0" + (i + 1) + " 示例解析：" + names[i], ok && m.Operations.Count > 10, ok ? ("lines=" + m.SourceLineCount + " ops=" + m.Operations.Count) : ("errors=" + errs.Count));
            if (!ok) continue;
            using (RasterEngine eng = new RasterEngine(m.CanvasWidth, m.CanvasHeight, 2))
            {
                eng.ExecuteProgram(m);
                int opaque = CountOpaque(eng.ArtBitmap);
                int expectedW = i == 0 ? 2601 : 2001;
                int expectedH = i == 0 ? 2061 : 1401;
                Check("E0" + (i + 4) + " 示例实际绘制：" + names[i], eng.RenderedStrokes.Count > 5 && opaque > 50000 && eng.ArtBitmap.Width == expectedW && eng.ArtBitmap.Height == expectedH, "strokes=" + eng.RenderedStrokes.Count + " opaquePixels=" + opaque);
                if (i == 0)
                {
                    // 临摹示例会主动铺深色底；检查底色稳定，以及最大的肤色块确实落到了成品层。
                    Color corner = eng.ArtBitmap.GetPixel(20, 20);
                    Color face = eng.ArtBitmap.GetPixel(1295, 1313);
                    Check("E07 小肥鱼轮廓重绘：远角是均匀底色", corner.A == 255 && corner.R == 21 && corner.G == 21 && corner.B == 23, corner.ToString());
                    Check("E08 小肥鱼轮廓重绘：脸部肤色已落入成品层", face.A == 255 && face.R > 240 && face.G > 220 && face.B > 210, face.ToString());
                }
                if (i == 2)
                {
                    Check("E09 小星球实验了多次填充", eng.HasFilledPixels && CountFills(m) > 10, "fills=" + CountFills(m));
                }
            }
        }
    }

    private static int CountFills(ProgramModel m)
    {
        int n = 0;
        foreach (Operation o in m.Operations) if (o.Kind == OpKind.Fill) n++;
        return n;
    }

    private static void PolygonTests()
    {
        CheckParse("P01 POLY 解析成多边形填充", "CANVAS 200 200\nCOLOR #ff0000\nPOLY 20 20 180 20 100 180\n", true);
        ProgramModel m; List<string> errs;
        CommandParser.TryParse("CANVAS 200 200\nCOLOR #ff0000\nPOLY 20 20 180 20 100 180\n", out m, out errs);
        Check("P02 POLY 保留颜色与顶点", m.Operations.Count == 1 && m.Operations[0].Kind == OpKind.Fill && m.Operations[0].Points.Count == 3 && m.Operations[0].ColorArgb == unchecked((int)0xFFFF0000), "ops=" + m.Operations.Count);
        CheckParse("P03 POLY 顶点不成对要报错", "POLY 20 20 180 20 100\n", false);
        CheckParse("P04 POLY 越界顶点要报错", "CANVAS 200 200\nPOLY 20 20 250 20 100 180\n", false);
        CheckParse("P07 PLINE 整条折线只生成一笔", "CANVAS 200 200\nCOLOR #00ff00\nWIDTH 2\nPEN DOWN\nPLINE 20 20 80 20 80 80 20 20\n", true);
        ProgramModel pl; List<string> plerr;
        CommandParser.TryParse("CANVAS 200 200\nCOLOR #00ff00\nWIDTH 2\nPEN DOWN\nPLINE 20 20 80 20 80 80 20 20\n", out pl, out plerr);
        Check("P08 PLINE 保留顶点、线宽并按路径累计长度", pl.Operations.Count == 1 && pl.Operations[0].Kind == OpKind.Stroke && pl.Operations[0].Points.Count == 4 && Math.Abs(pl.Operations[0].Width - 2f) < 0.001f && pl.Operations[0].Length > 200f, "ops=" + pl.Operations.Count + " points=" + (pl.Operations.Count > 0 ? pl.Operations[0].Points.Count : 0) + " length=" + (pl.Operations.Count > 0 ? pl.Operations[0].Length : 0));
        CheckParse("P09 PLINE 顶点不成对要报错", "PLINE 20 20 80 20 80\n", false);
        using (RasterEngine eng = new RasterEngine(200, 200, 2))
        {
            eng.ExecuteProgram(m);
            Color inside = eng.ArtBitmap.GetPixel(200, 260);
            Color outside = eng.ArtBitmap.GetPixel(20, 20);
            Check("P05 POLY 的实色按设备比例填进抗锯齿画布", inside.A == 255 && inside.R == 255 && inside.G == 0 && inside.B == 0 && outside.A == 0, "inside=" + inside + " outside=" + outside);
            string svg = TempFile(".svg");
            try
            {
                SvgExporter.Export(svg, m, eng, eng.RenderedStrokes);
                string xml = File.ReadAllText(svg);
                Check("P06 纯 POLY 的 SVG 导出为真矢量多边形而非位图", xml.Contains("<polygon") && !xml.Contains("<image"), "polygon=" + xml.Contains("<polygon") + " image=" + xml.Contains("<image"));
            }
            finally { try { File.Delete(svg); } catch { } }
        }
    }
}
