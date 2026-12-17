using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PlotScript
{
    public sealed class CanvasView : Control
    {
        public RasterEngine Engine;
        public float PenX;
        public float PenY;
        public bool ShowPen;

        public event Action<float, float> CursorMoved;

        private void GetView(out float vx, out float vy, out float scale)
        {
            vx = 0f;
            vy = 0f;
            scale = 1f;
            if (Engine == null || Engine.CanvasWidth <= 0 || Engine.CanvasHeight <= 0 || Width <= 0 || Height <= 0) return;
            scale = Math.Min(Width / (float)Engine.CanvasWidth, Height / (float)Engine.CanvasHeight);
            vx = (Width - Engine.CanvasWidth * scale) / 2f;
            vy = (Height - Engine.CanvasHeight * scale) / 2f;
        }

        public CanvasView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Cross;
            TabStop = false;
        }

        private static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), Color.FromArgb(7, 18, 32), Color.FromArgb(12, 34, 54), 90f))
                g.FillRectangle(bg, ClientRectangle);

            using (Pen grid = new Pen(Color.FromArgb(20, 124, 170, 196), 1f))
            {
                for (int x = 50; x < Width; x += 50) g.DrawLine(grid, x, 0, x, Height);
                for (int y = 50; y < Height; y += 50) g.DrawLine(grid, 0, y, Width, y);
            }

            if (Engine != null && Width > 0 && Height > 0)
            {
                float vx, vy, scale;
                GetView(out vx, out vy, out scale);
                float vw = Engine.CanvasWidth * scale;
                float vh = Engine.CanvasHeight * scale;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(Engine.ArtBitmap, new RectangleF(vx, vy, vw, vh));
                if (Engine.ActiveStroke != null)
                    g.DrawImage(Engine.ActiveLayer, new RectangleF(vx, vy, vw, vh));
                using (Pen edge = new Pen(Color.FromArgb(70, 105, 147, 176), 1f))
                    g.DrawRectangle(edge, vx - 0.5f, vy - 0.5f, vw + 1f, vh + 1f);
            }

            if (ShowPen)
            {
                float vx, vy, scale;
                GetView(out vx, out vy, out scale);
                float x = vx + PenX * scale;
                float y = vy + PenY * scale;
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(55, 111, 240, 210)))
                    g.FillEllipse(glow, x - 13f, y - 13f, 26f, 26f);
                using (Pen cross = new Pen(Color.FromArgb(245, 255, 190, 110), 1.8f))
                {
                    g.DrawLine(cross, x - 11f, y, x + 11f, y);
                    g.DrawLine(cross, x, y - 11f, x, y + 11f);
                }
                using (SolidBrush core = new SolidBrush(Color.FromArgb(255, 255, 145, 86)))
                    g.FillEllipse(core, x - 3f, y - 3f, 6f, 6f);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float vx, vy, scale;
            GetView(out vx, out vy, out scale);
            float lx = (e.X - vx) / scale;
            float ly = Engine == null ? 0f : Engine.CanvasHeight - (e.Y - vy) / scale;
            if (CursorMoved != null) CursorMoved(lx, ly);
        }
    }

    public sealed class AccentBar : Control
    {
        private float fraction;
        public float Fraction
        {
            get { return fraction; }
            set { fraction = Math.Max(0f, Math.Min(1f, value)); Invalidate(); }
        }
        public AccentBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 8;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath track = Rounded(new RectangleF(0, 0, Width, Height), Height / 2f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 44, 62)))
                e.Graphics.FillPath(b, track);
            float w = Width * fraction;
            if (w > 1f)
            {
                using (GraphicsPath fill = Rounded(new RectangleF(0, 0, w, Height), Height / 2f))
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(2f, w), Height), Color.FromArgb(66, 203, 220), Color.FromArgb(95, 235, 190), 0f))
                    e.Graphics.FillPath(b, fill);
            }
        }
        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    public sealed class MainForm : Form
    {
        private static readonly Color C_Window = Color.FromArgb(10, 19, 31);
        private static readonly Color C_Panel = Color.FromArgb(15, 29, 45);
        private static readonly Color C_Panel2 = Color.FromArgb(19, 36, 54);
        private static readonly Color C_Border = Color.FromArgb(35, 57, 76);
        private static readonly Color C_Text = Color.FromArgb(232, 240, 248);
        private static readonly Color C_Sub = Color.FromArgb(141, 163, 185);
        private static readonly Color C_Accent = Color.FromArgb(91, 215, 194);
        private static readonly Color C_Blue = Color.FromArgb(103, 183, 255);
        private static readonly Color C_Warn = Color.FromArgb(255, 132, 112);

        private TextBox editor;
        private CanvasView canvas;
        private Label lblStatus;
        private Label lblProgress;
        private Label lblCoords;
        private Label lblSpeed;
        private Label lblScriptInfo;
        private Button btnRun;
        private Button btnPause;
        private Button btnStep;
        private Button btnReset;
        private Button btnSavePng;
        private Button btnSaveSvg;
        private Button btnOpen;
        private ComboBox cmbExamples;
        private TrackBar trkSpeed;
        private AccentBar progressBar;
        private Timer timer;
        private Stopwatch watch;
        private double lastTickSeconds;

        private RasterEngine engine;
        private ProgramModel program;
        private bool dirty;
        private bool running;
        private bool paused;
        private bool finished;
        private int cursorOp;
        private float progressInOp;
        private int totalMoves;
        private int totalStrokes;
        private int totalFills;
        private long filledPixels;
        private float speedFactor = 1f;
        private bool suppressDirty;
        private SplitContainer split;

        private const string ProductTitle = "画线台  ·  PlotScript Studio";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--render")
            {
                RunHeadless(args);
                return;
            }
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs a)
            {
                MessageBox.Show(a.Exception.Message, "画线台遇到错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            Application.Run(new MainForm(args));
        }

        private static void RunHeadless(string[] args)
        {
            const string usage = "用法：PlotScriptStudio.exe --render 输入.pscript 输出.png [--svg 输出.svg] [--transparent]";
            string svgPath = null;
            bool transparent = false;
            string argError = null;
            for (int i = 3; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == "--svg")
                {
                    if (svgPath != null) { argError = "--svg 不能重复指定。"; break; }
                    if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--"))
                    { argError = "--svg 后面缺少输出文件路径。"; break; }
                    svgPath = args[++i];
                }
                else if (arg == "--transparent")
                {
                    if (transparent) { argError = "--transparent 不能重复指定。"; break; }
                    transparent = true;
                }
                else { argError = "不认识的参数：" + arg; break; }
            }
            if (args.Length < 3 || argError != null)
            {
                if (argError != null) Console.Error.WriteLine("参数错误：" + argError);
                Console.Error.WriteLine(usage);
                Environment.ExitCode = 64;
                return;
            }
            try
            {
                ProgramModel model;
                List<string> errors;
                if (!CommandParser.TryParse(File.ReadAllText(args[1], Encoding.UTF8), out model, out errors))
                {
                    foreach (string line in errors) Console.Error.WriteLine(line);
                    Environment.ExitCode = 2;
                    return;
                }
                using (RasterEngine engine = new RasterEngine(model.CanvasWidth, model.CanvasHeight, 2))
                {
                    engine.ExecuteProgram(model);
                    if (svgPath != null)
                        SvgExporter.Export(svgPath, model, engine, engine.RenderedStrokes);
                    if (transparent) engine.SaveTransparentPng(args[2]);
                    else engine.SaveCompositePng(args[2]);
                    Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "OK strokes={0} filledPixelsLayer={1} canvas={2}x{3} output={4}", engine.RenderedStrokes.Count, engine.HasFilledPixels, model.CanvasWidth, model.CanvasHeight, args[2]));
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("渲染失败：" + ex);
                Environment.ExitCode = 1;
            }
        }

        private static string BaseDirectory
        {
            get { return AppDomain.CurrentDomain.BaseDirectory; }
        }

        public MainForm(string[] args)
        {
            Text = ProductTitle;
            BackColor = C_Window;
            ForeColor = C_Text;
            Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Regular);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1360, 840);
            MinimumSize = new Size(1180, 700);
            KeyPreview = true;
            BuildLayout();
            engine = new RasterEngine(1000, 700, 2);
            canvas.Engine = engine;
            timer = new Timer();
            timer.Interval = 16;
            timer.Tick += OnTimerTick;
            watch = new Stopwatch();
            LoadInitialScript();
            UpdateUi();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // SplitterDistance 必须等句柄和实际尺寸建立后再设，否则会被 WinForms 夹回默认的窄栏。
            if (split != null)
            {
                split.Panel1MinSize = 620;
                split.Panel2MinSize = 480;
                split.SplitterDistance = 660;
            }
        }

        private Button MakeButton(string text, bool primary, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = 38;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.Cursor = Cursors.Hand;
            b.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular);
            if (primary)
            {
                b.BackColor = Color.FromArgb(43, 166, 160);
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Color.FromArgb(94, 226, 207);
            }
            else
            {
                b.BackColor = Color.FromArgb(22, 42, 62);
                b.ForeColor = C_Text;
                b.FlatAppearance.BorderColor = Color.FromArgb(50, 79, 103);
            }
            b.TabStop = false;
            b.MouseEnter += delegate(object s, EventArgs e) { b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(50, 184, 176) : Color.FromArgb(28, 52, 75); };
            b.MouseLeave += delegate(object s, EventArgs e) { b.FlatAppearance.MouseOverBackColor = Color.Empty; };
            return b;
        }

        private Label MakeLabel(string text, float size, Color color, bool bold)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = color;
            l.BackColor = Color.Transparent;
            l.Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            return l;
        }

        private void BuildLayout()
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 64;
            header.BackColor = Color.FromArgb(9, 23, 39);
            header.Padding = new Padding(20, 0, 20, 0);
            Label title = MakeLabel(ProductTitle, 16.5f, C_Text, true);
            title.Location = new Point(20, 13);
            Label sub = MakeLabel("把画写成指令，让笔尖照着走。", 9.5f, C_Sub, false);
            sub.Location = new Point(20 + title.PreferredWidth + 18, 26);
            Label badge = MakeLabel("Windows 原生  ·  GDI+ 双倍超采样  ·  绿色独立版", 9f, C_Accent, false);
            badge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            badge.Location = new Point(header.Width - 470, 24);
            header.Controls.Add(title);
            header.Controls.Add(sub);
            header.Controls.Add(badge);
            header.Resize += delegate(object s, EventArgs e) { badge.Location = new Point(header.ClientSize.Width - badge.Width - 22, 24); };

            Panel accentLine = new Panel();
            accentLine.Dock = DockStyle.Top;
            accentLine.Height = 1;
            accentLine.BackColor = Color.FromArgb(41, 88, 104);

            split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.FixedPanel = FixedPanel.Panel1;
            split.IsSplitterFixed = false;
            split.SplitterWidth = 5;
            split.BackColor = C_Window;
            split.Panel1.BackColor = C_Window;
            split.Panel2.BackColor = C_Window;

            Panel left = new Panel();
            left.Dock = DockStyle.Fill;
            left.Padding = new Padding(18, 14, 7, 14);
            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.Padding = new Padding(7, 14, 18, 14);
            split.Panel1.Controls.Add(left);
            split.Panel2.Controls.Add(right);

            Panel editorHeader = new Panel();
            editorHeader.Dock = DockStyle.Top;
            editorHeader.Height = 34;
            Label editorTitle = MakeLabel("绘图指令", 11.5f, C_Text, true);
            editorTitle.Location = new Point(0, 2);
            lblScriptInfo = MakeLabel("等待编辑", 9f, C_Sub, false);
            lblScriptInfo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            editorHeader.Controls.Add(editorTitle);
            editorHeader.Controls.Add(lblScriptInfo);
            editorHeader.Resize += delegate(object s, EventArgs e) { lblScriptInfo.Location = new Point(Math.Max(0, editorHeader.ClientSize.Width - lblScriptInfo.Width), 7); };

            editor = new TextBox();
            editor.Multiline = true;
            editor.AcceptsReturn = true;
            editor.AcceptsTab = false;
            editor.WordWrap = false;
            editor.ScrollBars = ScrollBars.Both;
            editor.Dock = DockStyle.Fill;
            editor.BackColor = Color.FromArgb(7, 17, 29);
            editor.ForeColor = Color.FromArgb(215, 231, 245);
            editor.BorderStyle = BorderStyle.FixedSingle;
            editor.Font = new Font("Consolas", 11.5f, FontStyle.Regular);
            editor.ShortcutsEnabled = true;
            editor.TextChanged += delegate(object s, EventArgs e)
            {
                if (!suppressDirty) dirty = true;
                UpdateScriptInfo();
                UpdateUi();
            };
            editor.KeyDown += OnEditorKeyDown;

            Panel leftBottom = new Panel();
            leftBottom.Dock = DockStyle.Bottom;
            leftBottom.Height = 116;
            leftBottom.BackColor = C_Window;
            leftBottom.Padding = new Padding(0, 10, 0, 0);
            btnRun = MakeButton("▶  运行", true, 106);
            btnPause = MakeButton("暂停", false, 82);
            btnStep = MakeButton("单步", false, 74);
            btnReset = MakeButton("重置", false, 74);
            btnRun.Location = new Point(0, 2);
            btnPause.Location = new Point(114, 2);
            btnStep.Location = new Point(204, 2);
            btnReset.Location = new Point(286, 2);
            btnRun.Click += delegate(object s, EventArgs e) { StartOrResume(); };
            btnPause.Click += delegate(object s, EventArgs e) { TogglePause(); };
            btnStep.Click += delegate(object s, EventArgs e) { SingleStep(); };
            btnReset.Click += delegate(object s, EventArgs e) { ResetDrawing(); };

            Label speedTitle = MakeLabel("速度", 9.5f, C_Sub, false);
            speedTitle.Location = new Point(388, 13);
            lblSpeed = MakeLabel("1.00×", 9.5f, C_Accent, true);
            lblSpeed.Location = new Point(434, 13);
            trkSpeed = new TrackBar();
            trkSpeed.Minimum = 1;
            trkSpeed.Maximum = 8;
            trkSpeed.Value = 4;
            trkSpeed.TickStyle = TickStyle.None;
            trkSpeed.AutoSize = false;
            trkSpeed.Width = 128;
            trkSpeed.Height = 28;
            trkSpeed.Location = new Point(488, 5);
            trkSpeed.BackColor = C_Window;
            trkSpeed.ValueChanged += delegate(object s, EventArgs e)
            {
                speedFactor = trkSpeed.Value / 4f;
                lblSpeed.Text = speedFactor.ToString("0.00", CultureInfo.InvariantCulture) + "×";
            };

            btnOpen = MakeButton("打开脚本…", false, 128);
            btnOpen.Location = new Point(0, 58);
            btnOpen.Click += delegate(object s, EventArgs e) { OpenScriptFile(); };

            cmbExamples = new ComboBox();
            cmbExamples.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbExamples.Width = 240;
            cmbExamples.Height = 34;
            cmbExamples.FlatStyle = FlatStyle.Flat;
            cmbExamples.BackColor = Color.FromArgb(22, 42, 62);
            cmbExamples.ForeColor = C_Text;
            cmbExamples.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            cmbExamples.Location = new Point(138, 61);
        cmbExamples.Items.Add("示例：小肥鱼 · 平滑轮廓重绘");
            cmbExamples.Items.Add("示例：线切割风格 · 零件剖面");
            cmbExamples.Items.Add("示例：闭合曲线与填充");
            cmbExamples.SelectedIndex = 0;
            cmbExamples.SelectedIndexChanged += OnExampleChanged;

            Label hint = MakeLabel("Ctrl + Enter 运行 / 继续", 8.5f, C_Sub, false);
            hint.Location = new Point(394, 72);

            leftBottom.Controls.Add(btnRun);
            leftBottom.Controls.Add(btnPause);
            leftBottom.Controls.Add(btnStep);
            leftBottom.Controls.Add(btnReset);
            leftBottom.Controls.Add(speedTitle);
            leftBottom.Controls.Add(lblSpeed);
            leftBottom.Controls.Add(trkSpeed);
            leftBottom.Controls.Add(btnOpen);
            leftBottom.Controls.Add(cmbExamples);
            leftBottom.Controls.Add(hint);

            Panel editorWrap = new Panel();
            editorWrap.Dock = DockStyle.Fill;
            editorWrap.Padding = new Padding(0, 0, 0, 2);
            editorWrap.Controls.Add(editor);
            left.Controls.Add(editorWrap);
            left.Controls.Add(leftBottom);
            left.Controls.Add(editorHeader);

            Panel canvasHeader = new Panel();
            canvasHeader.Dock = DockStyle.Top;
            canvasHeader.Height = 34;
            Label canvasTitle = MakeLabel("绘图台", 11.5f, C_Text, true);
            canvasTitle.Location = new Point(0, 2);
            lblCoords = MakeLabel("笔尖坐标  x —   y —", 9f, C_Sub, false);
            lblCoords.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            canvasHeader.Controls.Add(canvasTitle);
            canvasHeader.Controls.Add(lblCoords);
            canvasHeader.Resize += delegate(object s, EventArgs e) { lblCoords.Location = new Point(Math.Max(0, canvasHeader.ClientSize.Width - lblCoords.Width), 7); };

            Panel statusPanel = new Panel();
            statusPanel.Dock = DockStyle.Bottom;
            statusPanel.Height = 116;
            statusPanel.BackColor = C_Panel;
            statusPanel.Padding = new Padding(15, 10, 15, 8);
            lblStatus = MakeLabel("就绪", 10f, C_Text, true);
            lblStatus.Location = new Point(15, 10);
            lblProgress = MakeLabel("尚未检查", 9f, C_Sub, false);
            lblProgress.Location = new Point(15, 35);
            progressBar = new AccentBar();
            progressBar.Location = new Point(15, 62);
            progressBar.Width = 520;
            progressBar.Height = 8;
            progressBar.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            btnSavePng = MakeButton("保存 PNG", false, 112);
            btnSaveSvg = MakeButton("导出 SVG", false, 112);
            btnSavePng.Location = new Point(15, 76);
            btnSaveSvg.Location = new Point(135, 76);
            btnSavePng.Height = 32;
            btnSaveSvg.Height = 32;
            btnSavePng.Click += delegate(object s, EventArgs e) { SavePng(); };
            btnSaveSvg.Click += delegate(object s, EventArgs e) { SaveSvg(); };
            statusPanel.Controls.Add(lblStatus);
            statusPanel.Controls.Add(lblProgress);
            statusPanel.Controls.Add(progressBar);
            statusPanel.Controls.Add(btnSavePng);
            statusPanel.Controls.Add(btnSaveSvg);
            statusPanel.Resize += delegate(object s, EventArgs e) { progressBar.Width = Math.Max(120, statusPanel.ClientSize.Width - 30); };

            Label tip = MakeLabel("填充前请先把区域闭合；未闭合时颜色会流到外面。", 8.5f, C_Sub, false);
            tip.Dock = DockStyle.Bottom;
            tip.Height = 24;
            tip.TextAlign = ContentAlignment.MiddleLeft;
            tip.Padding = new Padding(2, 0, 0, 0);
            tip.ForeColor = Color.FromArgb(109, 137, 161);

            Panel canvasWrap = new Panel();
            canvasWrap.Dock = DockStyle.Fill;
            canvasWrap.Padding = new Padding(0, 0, 0, 6);
            canvas = new CanvasView();
            canvas.Dock = DockStyle.Fill;
            canvas.Engine = null;
            canvas.CursorMoved += delegate(float x, float y)
            {
                lblCoords.Text = string.Format(CultureInfo.InvariantCulture, "光标  x {0:0.0}   y {1:0.0}", x, y);
            };
            canvasWrap.Controls.Add(canvas);

            right.Controls.Add(canvasWrap);
            right.Controls.Add(statusPanel);
            right.Controls.Add(tip);
            right.Controls.Add(canvasHeader);

            Controls.Add(split);
            Controls.Add(accentLine);
            Controls.Add(header);
        }

        private void OnEditorKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Tab)
            {
                editor.SelectedText = "  ";
                e.SuppressKeyPress = true;
            }
            if (e.Control && e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                StartOrResume();
            }
        }

        private static string NormalizeForEditor(string text)
        {
            // WinForms 多行 TextBox 只把 CRLF 当换行；统一后再交给编辑器。
            return text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
        }

        private void LoadInitialScript()
        {
            string path = "";
            string[] args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && File.Exists(args[1])) path = args[1];
            if (path.Length == 0)
            {
                string ex = Path.Combine(BaseDirectory, "examples", "01-小肥鱼.pscript");
                if (File.Exists(ex)) path = ex;
            }
            suppressDirty = true;
            if (path.Length > 0) editor.Text = NormalizeForEditor(File.ReadAllText(path, Encoding.UTF8));
            suppressDirty = false;
            dirty = true;
        }

        private string ExamplesDir
        {
            get { return Path.Combine(BaseDirectory, "examples"); }
        }

        private void OnExampleChanged(object sender, EventArgs e)
        {
            if (cmbExamples.SelectedIndex < 0 || editor == null) return;
            string[] names = new string[] { "01-小肥鱼.pscript", "02-线切割风格零件.pscript", "03-闭合曲线与填充.pscript" };
            int idx = cmbExamples.SelectedIndex;
            if (idx >= names.Length) return;
            string path = Path.Combine(ExamplesDir, names[idx]);
            if (!File.Exists(path)) return;
            StopAndClear();
            suppressDirty = true;
            editor.Text = NormalizeForEditor(File.ReadAllText(path, Encoding.UTF8));
            editor.SelectionStart = 0;
            editor.SelectionLength = 0;
            suppressDirty = false;
            dirty = true;
            lblStatus.Text = "已载入示例 · 点「运行」开始";
            lblStatus.ForeColor = C_Text;
            lblProgress.Text = "脚本尚未检查";
            progressBar.Fraction = 0f;
            UpdateUi();
        }

        private void StopAndClear()
        {
            if (timer != null) timer.Stop();
            running = false; paused = false; finished = false;
            program = null; cursorOp = 0; progressInOp = 0f;
            totalMoves = totalStrokes = totalFills = 0; filledPixels = 0;
            if (engine != null)
            {
                engine.Clear();
                canvas.ShowPen = false;
                canvas.Invalidate();
            }
        }

        private bool PrepareRun()
        {
            ProgramModel candidate;
            List<string> errors;
            bool ok = CommandParser.TryParse(editor.Text, out candidate, out errors);
            if (!ok)
            {
                timer.Stop();
                running = false; paused = false;
                lblStatus.ForeColor = C_Warn;
                lblStatus.Text = string.Format("检查未通过 · 发现 {0} 处问题 · 一笔也没有画", errors.Count);
                lblProgress.Text = "请按弹窗提示的行号修改脚本，然后再次运行。";
                int max = Math.Min(errors.Count, 14);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < max; i++) { sb.AppendLine("• " + errors[i]); }
                if (errors.Count > max) sb.AppendLine(string.Format("……另有 {0} 条，先修好前面的再运行。", errors.Count - max));
                MessageBox.Show(sb.ToString(), "指令没有通过检查", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1);
                UpdateUi();
                return false;
            }

            timer.Stop();
            watch.Reset();
            // 先释放旧引擎再创建新引擎，避免新旧两份四层位图同时驻留；
            // 极端情况下构造函数失败时由 RasterEngine 自己清理半成品。
            if (engine != null)
            {
                engine.Dispose();
                engine = null;
                canvas.Engine = null;
            }
            RasterEngine nextEngine = null;
            try
            {
                nextEngine = new RasterEngine(candidate.CanvasWidth, candidate.CanvasHeight, 2);
            }
            catch (OutOfMemoryException)
            {
                program = null; running = false; paused = false; finished = false;
                cursorOp = 0; progressInOp = 0f;
                totalMoves = totalStrokes = totalFills = 0; filledPixels = 0;
                progressBar.Fraction = 0f;
                lblStatus.ForeColor = C_Warn;
                lblStatus.Text = "内存不足 · 未开始绘制";
                lblProgress.Text = "画布太大，请把 CANVAS 宽高调小，或关闭其他占用内存的程序后再试。";
                MessageBox.Show("画布过大，内存不足。请把 CANVAS 宽高调小（总像素不超过 4,000,000，例如 2000×2000）后再试。", "内存不足", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                UpdateUi();
                canvas.Invalidate();
                return false;
            }
            catch (Exception ex)
            {
                program = null; running = false; paused = false; finished = false;
                cursorOp = 0; progressInOp = 0f;
                totalMoves = totalStrokes = totalFills = 0; filledPixels = 0;
                progressBar.Fraction = 0f;
                lblStatus.ForeColor = C_Warn;
                lblStatus.Text = "画布创建失败 · 未开始绘制";
                lblProgress.Text = "请检查画布尺寸后重试。";
                MessageBox.Show("无法创建画布：" + ex.Message, "画布创建失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                UpdateUi();
                canvas.Invalidate();
                return false;
            }
            engine = nextEngine;
            canvas.Engine = engine;
            program = candidate;
            dirty = false;
            finished = false;
            cursorOp = 0;
            progressInOp = 0f;
            totalMoves = totalStrokes = totalFills = 0;
            filledPixels = 0;
            foreach (Operation op in program.Operations)
            {
                if (op.Kind == OpKind.Move) totalMoves++;
                else if (op.Kind == OpKind.Stroke) totalStrokes++;
                else totalFills++;
            }
            canvas.ShowPen = true;
            UpdatePen();
            lblProgress.Text = string.Format(CultureInfo.InvariantCulture, "画布 {0} × {1}  ·  {2} 条移动  ·  {3} 段笔画  ·  {4} 次填充  ·  共 {5} 步", program.CanvasWidth, program.CanvasHeight, totalMoves, totalStrokes, totalFills, program.Operations.Count);
            canvas.Invalidate();
            return true;
        }

        private void StartOrResume()
        {
            if (running && !paused) return;
            if (running && paused)
            {
                paused = false;
                ResumeClock();
                lblStatus.ForeColor = C_Accent;
                lblStatus.Text = "继续绘制中…";
                UpdateUi();
                return;
            }
            if (program == null || dirty || finished)
            {
                if (!PrepareRun()) return;
            }
            running = true;
            paused = false;
            finished = false;
            lblStatus.ForeColor = C_Accent;
            lblStatus.Text = "正在按指令绘制…";
            watch.Restart();
            lastTickSeconds = 0;
            timer.Start();
            UpdateUi();
        }

        // 自动运行、暂停恢复、单步后恢复都走这里：计时器与秒表必须一起续上。
        private void ResumeClock()
        {
            watch.Start();
            lastTickSeconds = watch.Elapsed.TotalSeconds;
            timer.Start();
        }

        private void TogglePause()
        {
            if (!running) return;
            paused = !paused;
            if (paused)
            {
                watch.Stop();
                timer.Stop();
                lblStatus.ForeColor = Color.FromArgb(255, 190, 110);
                lblStatus.Text = "已暂停 · 笔尖停在当前位置";
            }
            else
            {
                ResumeClock();
                lblStatus.ForeColor = C_Accent;
                lblStatus.Text = "继续绘制中…";
            }
            UpdateUi();
        }

        private void ResetDrawing()
        {
            if (engine == null) return;
            timer.Stop();
            running = false; paused = false; finished = false;
            program = null;
            dirty = true;
            cursorOp = 0; progressInOp = 0f;
            totalMoves = totalStrokes = totalFills = 0; filledPixels = 0;
            engine.Clear();
            canvas.ShowPen = false;
            progressBar.Fraction = 0f;
            lblStatus.ForeColor = C_Text;
            lblStatus.Text = "已重置 · 画布清空，可重新运行";
            lblProgress.Text = "下一步点「运行」从头开始，或点「单步」一步一步来。";
            canvas.Invalidate();
            UpdateUi();
        }

        private void SingleStep()
        {
            if (running && !paused) return;
            timer.Stop();
            if (program == null || dirty || finished)
            {
                if (finished && program != null && !dirty) ResetDrawing();
                if (!PrepareRun()) return;
                running = true; paused = true;
            }
            if (finished) { lblStatus.Text = "已经画完 · 点「重置」可以重新开始"; return; }
            Operation op = null;
            while (cursorOp < program.Operations.Count)
            {
                op = program.Operations[cursorOp];
                if (op.Kind == OpKind.Move)
                {
                    cursorOp++;
                    progressInOp = 0f;
                    continue;
                }
                break;
            }
            if (cursorOp >= program.Operations.Count) { FinishRun(); return; }
            if (op.Kind == OpKind.Stroke)
            {
                // 暂停中的笔迹只有前缀在临时层；单步提交整笔，不能只补画尾段再丢掉前缀。
                try { engine.CommitActiveStroke(op); }
                catch (OutOfMemoryException) { AbortForOutOfMemory(); return; }
                cursorOp++;
                progressInOp = 0f;
                lblStatus.ForeColor = C_Text;
                lblStatus.Text = string.Format("单步暂停 · 第 {0} 行完成了 1 段笔画", op.SourceLine);
            }
            else if (op.Kind == OpKind.Fill)
            {
                lblStatus.ForeColor = C_Text;
                if (op.Points.Count >= 3)
                {
                    try { engine.FillPolygon(op); }
                    catch (OutOfMemoryException) { AbortForOutOfMemory(); return; }
                    cursorOp++;
                    lblStatus.Text = string.Format("单步暂停 · 第 {0} 行填好了一块轮廓", op.SourceLine);
                }
                else
                {
                    int n;
                    try { n = engine.FloodFill(op.X, op.Y, op.StrokeColor, op.ExactFill); }
                    catch (OutOfMemoryException) { AbortForOutOfMemory(); return; }
                    cursorOp++;
                    filledPixels += n;
                    lblStatus.Text = string.Format(CultureInfo.InvariantCulture, "单步暂停 · 第 {0} 行填充了 {1:N0} 个像素", op.SourceLine, n);
                }
            }
            running = true; paused = true;
            watch.Stop();
            UpdatePen();
            UpdateProgress();
            canvas.Invalidate();
            UpdateUi();
            if (cursorOp >= program.Operations.Count) FinishRun();
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            if (!running || paused || program == null) return;
            try
            {
                double now = watch.Elapsed.TotalSeconds;
                double dt = now - lastTickSeconds;
                lastTickSeconds = now;
                if (dt <= 0) return;
                if (dt > 0.06) dt = 0.06;
                Advance((float)dt * speedFactor);
                UpdatePen();
                UpdateProgress();
                canvas.Invalidate();
                if (!running) UpdateUi();
            }
            catch (OutOfMemoryException)
            {
                AbortForOutOfMemory();
            }
        }

        private void AbortForOutOfMemory()
        {
            timer.Stop();
            running = false; paused = false; finished = false;
            lblStatus.ForeColor = C_Warn;
            lblStatus.Text = "内存不足 · 绘制已停止";
            lblProgress.Text = "请把 CANVAS 调小，或去掉较大的 FILL/PAINT 后再试。";
            UpdateUi();
            canvas.Invalidate();
            MessageBox.Show("绘制时内存不足，已停止。请把 CANVAS 宽高调小（总像素不超过 4,000,000），或去掉较大的 FILL/PAINT 后重试。", "内存不足", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void Advance(float elapsedSeconds)
        {
            float budget = elapsedSeconds;
            while (budget > 0f && cursorOp < program.Operations.Count)
            {
                Operation op = program.Operations[cursorOp];
                if (op.Kind == OpKind.Fill)
                {
                    if (op.Points.Count >= 3)
                    {
                        engine.FillPolygon(op);
                    }
                    else
                    {
                        int n = engine.FloodFill(op.X, op.Y, op.StrokeColor, op.ExactFill);
                        filledPixels += n;
                    }
                    cursorOp++;
                    progressInOp = 0f;
                    budget -= 0.15f;
                    continue;
                }
                float need = op.Length - progressInOp;
                if (need <= 0.0001f)
                {
                    if (op.Kind == OpKind.Stroke) engine.RecordStroke(op);
                    cursorOp++;
                    progressInOp = 0f;
                    continue;
                }
                float take = Math.Min(need, budget * op.Speed);
                if (take <= 0f) break;
                progressInOp += take;
                budget -= take / op.Speed;
                if (op.Kind == OpKind.Stroke) engine.ShowStrokeProgress(op, progressInOp);
                if (progressInOp >= op.Length - 0.0001f)
                {
                    if (op.Kind == OpKind.Stroke)
                    {
                        engine.CommitActiveStroke(op);
                    }
                    cursorOp++;
                    progressInOp = 0f;
                }
            }
            if (cursorOp >= program.Operations.Count) FinishRun();
        }

        private static PointF PointAtDistance(List<PointF> pts, float dist)
        {
            if (pts == null || pts.Count == 0) return new PointF(0f, 0f);
            if (dist <= 0f) return pts[0];
            float sum = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                float dx = pts[i].X - pts[i - 1].X, dy = pts[i].Y - pts[i - 1].Y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (sum + len >= dist && len > 0.00001f)
                {
                    float t = (dist - sum) / len;
                    return new PointF(pts[i - 1].X + dx * t, pts[i - 1].Y + dy * t);
                }
                sum += len;
            }
            return pts[pts.Count - 1];
        }

        private void UpdatePen()
        {
            if (program == null || program.Operations.Count == 0) return;
            canvas.ShowPen = true;
            if (cursorOp >= program.Operations.Count)
            {
                Operation last = program.Operations[program.Operations.Count - 1];
                if (last.Kind == OpKind.Stroke) canvas.PenX = last.Points[last.Points.Count - 1].X;
                else if (last.Kind == OpKind.Fill) { canvas.PenX = last.X; }
                else { canvas.PenX = last.Points[last.Points.Count - 1].X; }
                if (last.Kind == OpKind.Fill)
                {
                    // The fill pen stays where it was before the fill; find the previous positioned operation.
                    float px = 0f, py = 0f;
                    for (int i = program.Operations.Count - 1; i >= 0; i--)
                    {
                        Operation prev = program.Operations[i];
                        if (prev.Kind == OpKind.Stroke) { px = prev.Points[prev.Points.Count - 1].X; py = prev.Points[prev.Points.Count - 1].Y; break; }
                        if (prev.Kind == OpKind.Move) { px = prev.Points[prev.Points.Count - 1].X; py = prev.Points[prev.Points.Count - 1].Y; break; }
                    }
                    canvas.PenX = px;
                    canvas.PenY = canvas.Engine.CanvasHeight - py;
                    return;
                }
                canvas.PenY = canvas.Engine.CanvasHeight - (last.Kind == OpKind.Stroke ? last.Points[last.Points.Count - 1].Y : last.Points[last.Points.Count - 1].Y);
                return;
            }
            Operation op = program.Operations[cursorOp];
            if (op.Kind == OpKind.Move)
            {
                PointF p = PointAtDistance(op.Points, progressInOp);
                canvas.PenX = p.X;
                canvas.PenY = canvas.Engine.CanvasHeight - p.Y;
            }
            else if (op.Kind == OpKind.Stroke)
            {
                PointF p = PointAtDistance(op.Points, progressInOp);
                canvas.PenX = p.X;
                canvas.PenY = canvas.Engine.CanvasHeight - p.Y;
            }
            else
            {
                if (progressInOp <= 0f)
                {
                    // Position does not move for a fill command.
                }
            }
        }

        private void UpdateProgress()
        {
            if (program == null || program.Operations.Count == 0) return;
            float frac = cursorOp;
            if (cursorOp < program.Operations.Count)
            {
                Operation op = program.Operations[cursorOp];
                if (op.Kind == OpKind.Stroke && op.Length > 0.0001f) frac += progressInOp / op.Length;
                else if (op.Kind == OpKind.Move && op.Length > 0.0001f) frac += progressInOp / op.Length;
            }
            frac = Math.Max(0f, Math.Min(1f, frac / program.Operations.Count));
            progressBar.Fraction = frac;
            int pct = (int)Math.Round(frac * 100.0);
            string info = string.Format(CultureInfo.InvariantCulture, "进度 {0}%  ·  笔画 {1}/{2}  ·  笔宽 {3:0.#}  ·  笔尖 ({4:0.0}, {5:0.0})", pct, engine.RenderedStrokes.Count, totalStrokes, CurrentWidth(), canvas.PenX, canvas.Engine.CanvasHeight - canvas.PenY);
            lblProgress.Text = info;
            lblProgress.ForeColor = C_Sub;
        }

        private float CurrentWidth()
        {
            if (program == null) return 0f;
            if (cursorOp < program.Operations.Count) return program.Operations[cursorOp].Width;
            for (int i = program.Operations.Count - 1; i >= 0; i--)
                if (program.Operations[i].Kind == OpKind.Stroke) return program.Operations[i].Width;
            return program.Operations.Count > 0 ? program.Operations[0].Width : 0f;
        }

        private void FinishRun()
        {
            timer.Stop();
            watch.Stop();
            running = false; paused = false; finished = true;
            progressBar.Fraction = 1f;
            lblStatus.ForeColor = C_Accent;
            lblStatus.Text = string.Format(CultureInfo.InvariantCulture, "绘制完成 · {0} 段笔画 · {1} 次填充", engine.RenderedStrokes.Count, totalFills);
            int pct = 100;
            lblProgress.Text = string.Format(CultureInfo.InvariantCulture, "进度 {0}%  ·  笔画 {1}/{2}  ·  填充像素 {3:N0}", pct, engine.RenderedStrokes.Count, totalStrokes, filledPixels);
            lblProgress.ForeColor = C_Sub;
            UpdatePen();
            canvas.Invalidate();
            UpdateUi();
        }

        private void UpdateScriptInfo()
        {
            if (editor == null || lblScriptInfo == null) return;
            int lines = editor.Lines.Length;
            lblScriptInfo.Text = dirty ? string.Format("{0} 行 · 已修改，未运行", lines) : string.Format("{0} 行 · 指令已载入", lines);
        }

        private void UpdateUi()
        {
            if (btnPause == null) return;
            btnRun.Text = running && !paused ? "▶  运行中" : (running && paused ? "▶  继续" : (finished ? "↻  再画一遍" : "▶  运行"));
            btnPause.Text = paused ? "继续" : "暂停";
            btnPause.Enabled = running;
            btnPause.BackColor = paused ? Color.FromArgb(69, 54, 39) : Color.FromArgb(22, 42, 62);
            btnPause.ForeColor = paused ? Color.FromArgb(255, 205, 140) : C_Text;
            btnStep.Enabled = !(running && !paused);
            btnReset.Enabled = program != null || (engine != null && engine.RenderedStrokes.Count > 0);
            bool canSave = engine != null && (engine.RenderedStrokes.Count > 0 || engine.HasFilledPixels);
            btnSavePng.Enabled = canSave;
            btnSaveSvg.Enabled = canSave;
            btnSavePng.ForeColor = canSave ? C_Text : Color.FromArgb(79, 100, 119);
            btnSaveSvg.ForeColor = canSave ? C_Text : Color.FromArgb(79, 100, 119);
            UpdateScriptInfo();
        }

        private void OpenScriptFile()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "打开绘图指令";
                dlg.Filter = "画线台指令 (*.pscript;*.txt)|*.pscript;*.txt|所有文件 (*.*)|*.*";
                try { dlg.InitialDirectory = ExamplesDir; } catch { }
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StopAndClear();
                    suppressDirty = true;
                    editor.Text = NormalizeForEditor(File.ReadAllText(dlg.FileName, Encoding.UTF8));
                    editor.SelectionStart = 0; editor.SelectionLength = 0;
                    suppressDirty = false;
                    dirty = true;
                    progressBar.Fraction = 0f;
                    lblStatus.ForeColor = C_Text;
                    lblStatus.Text = "已打开 " + Path.GetFileName(dlg.FileName) + " · 点「运行」开始";
                    lblProgress.Text = "脚本尚未检查";
                    UpdateUi();
                }
                catch (Exception ex)
                {
                    suppressDirty = false;
                    MessageBox.Show("文件读取失败：" + ex.Message, "打开脚本", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void SavePng()
        {
            if (engine == null || (engine.RenderedStrokes.Count == 0 && !engine.HasFilledPixels))
            {
                MessageBox.Show("画布还是空的，先运行一遍再保存。", "保存 PNG", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "保存作品为 PNG";
                dlg.Filter = "PNG 图片 (*.png)|*.png";
                dlg.FileName = "画线台_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                try { dlg.InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)); } catch { }
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    engine.SaveCompositePng(dlg.FileName);
                    lblStatus.ForeColor = C_Accent;
                    lblStatus.Text = "已保存 PNG · " + Path.GetFileName(dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("保存失败：" + ex.Message, "保存 PNG", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void SaveSvg()
        {
            if (program == null || engine == null || (engine.RenderedStrokes.Count == 0 && !engine.HasFilledPixels))
            {
                MessageBox.Show("画布还是空的，先运行一遍再导出。", "导出 SVG", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出矢量 SVG";
                dlg.Filter = "SVG 矢量图 (*.svg)|*.svg";
                dlg.FileName = "画线台_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".svg";
                try { dlg.InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); } catch { }
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    SvgExporter.Export(dlg.FileName, program, engine, engine.RenderedStrokes);
                    lblStatus.ForeColor = C_Accent;
                    lblStatus.Text = "已导出 SVG · " + Path.GetFileName(dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("导出失败：" + ex.Message, "导出 SVG", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (timer != null) timer.Stop();
            base.OnFormClosed(e);
        }
    }
}
