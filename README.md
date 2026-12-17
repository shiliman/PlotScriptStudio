# 画线台 · PlotScript Studio

一个不用装 Python、不用 Node、不用浏览器的 Windows 原生小工具：左边写绘图指令，右边像真的有一支笔，按指令顺序把图画出来。绿色免安装，运行只需要 `build\PlotScriptStudio.exe` 和同目录的 `examples`。

源码仓库：<https://github.com/shiliman/PlotScriptStudio>

![画线台按脚本重绘蓝发女孩，真实窗口截屏](docs/ui-final.png)

默认示例《小肥鱼 · 平滑轮廓重绘》是把参考图压成 18 级色阶后，用平滑矢量轮廓重绘的 Q 版头像。脚本共 **193 段沿轮廓走的笔画 + 193 次色块落色**：先让笔尖沿外轮廓走一圈，走完的瞬间把该色块填进画布。它不是原图的逐像素位图放大，而是保留蓝发、白褶边头饰、半睁蓝眼、腮红和领结的矢量色块重绘。

## 直接开始

双击 `build\PlotScriptStudio.exe`。建议把整个 `build` 文件夹放在一起，因为三份内置示例在 `build\examples`，成品预览在 `build\previews`。

首次运行如果 Windows SmartScreen 提示“未知发布者”，这是 exe 未做代码签名的提示：点“更多信息 → 仍要运行”，或在文件属性里勾选“解除锁定”。程序不联网、不需要管理员权限。

- 左侧是脚本编辑器，可以直接改；改动后标题处显示“已修改，未运行”，重新运行才会采用新稿。
- 右侧是画布，笔尖是带十字的小圆圈；成品图与画布网格分开，网格不会写入导出文件。
- 下方按钮：`运行`、`暂停/继续`、`单步`、`重置`。`Ctrl+Enter` 等同运行或继续；`1×–2×` 的时长来自指令里的 `SPEED`，界面上的“速度”只是播放倍率（0.25×–2.00×），不会改变最终图像。
- `打开脚本…` 读取 UTF-8 的 `.pscript` / `.txt`。`保存 PNG` 存当前成品；`导出 SVG` 保存矢量文件。动画跑到一半时保存按钮会等成品可用后再启用。
- 内置示例下拉框可切换：小肥鱼 · 平滑轮廓重绘、线切割风格 · 零件剖面、闭合曲线与填充。对应源文件在 `examples`，随程序运行的一份在 `build\examples`。

三张成品预览在 `build\previews\fish.png`、`part.png`、`planet.png`；当前实际界面截图在 `docs/ui-final.png`，绘制到中段的截图在 `docs/ui-progress.png`。

## 脚本长什么样

坐标原点在**左下角**，x 向右、y 向上。一行一条指令，指令名不区分大小写，参数可用空格或逗号隔开。`#` 开头整行注释；`;` 或 `//` 后面是行内注释。

```text
CANVAS 800 600

# 1. 常规画线：先围轮廓，再在轮廓里面用 FILL 上色
COLOR #6ff0d2
WIDTH 6
SPEED 320
PEN DOWN
CIRCLE 400 300 120
PEN UP
COLOR #1c5db8
FILL 400 300

# 2. 平滑轮廓重绘：一笔走完一条折线，随后把同一组顶点作为抗锯齿实色色块落下
COLOR #5a70ab
WIDTH 1
PEN UP
MOVE 500 450
PEN DOWN
PLINE 560 470 600 430 570 390 520 400 500 450
PEN UP
POLY 500 450 560 470 600 430 570 390 520 400
```

保存为任意 `.pscript`，在软件里点“打开脚本…”就能运行；也可以先在项目根目录打开 PowerShell，再直接命令行出图：

```powershell
.\build\PlotScriptStudio.exe --render .\examples\01-小肥鱼.pscript .\fish.png --svg .\fish.svg
.\build\PlotScriptStudio.exe --render .\examples\02-线切割风格零件.pscript .\part.png --transparent
```

`--render 输入.pscript 输出.png [--svg 输出.svg] [--transparent]` 不开窗口，直接生成图片。`--transparent` 输出透明底 PNG，不加时是带深色背景的成品。退出码：`0` 成功；`64` 命令行参数不对；`2` 脚本有错（附行号）；`1` 渲染或读写失败。

## 指令表

| 指令 | 写法 | 作用 |
|---|---|---|
| 画布 | `CANVAS 宽 高` | 可省略，默认 1000×700；宽高各 200–4000，且宽×高不能超过 4,000,000 像素（如 2000×2000、4000×1000；4000×4000 会报错），只能写一次并放在绘图指令前。 |
| 颜色 | `COLOR #RRGGBB` | 之后的笔画、FILL、POLY、PAINT 都用它，默认 `#67b7ff`。 |
| 线宽 | `WIDTH n` | 笔画粗细 0.5–80，默认 6。 |
| 笔速 | `SPEED n` | 每一笔的运笔速度，逻辑单位/秒，5–5000，默认 180。 |
| 抬笔 / 落笔 | `PEN UP` / `PEN DOWN` | 默认抬笔；落笔后连续的线才会画出来。`PLINE` 必须处于落笔状态。 |
| 移动 | `MOVE x y` | 抬笔移到目标点；首次落笔前从原点 (0,0) 出发。 |
| 直线段 | `LINE x y` | 从当前笔尖画到 (x,y)。多个 `LINE` 会分成多笔，每行完成后提交。 |
| 整条折线 | `PLINE x1 y1 x2 y2 …` | 至少两个顶点，坐标成对且都在画布内；整行折线算**一笔**，适合平滑轮廓或多段曲线，动画中按总长度匀速行走。 |
| 圆弧 | `ARC 圆心x 圆心y 半径 角度` | 从当前点沿半径画圆弧，当前点须在圆上；正角度逆时针，负角度顺时针，绝对值 ≤360。 |
| 圆 | `CIRCLE 圆心x 圆心y 半径` | 需要先落笔，画完整圆。 |
| 椭圆 | `ELLIPSE 圆心x 圆心y 横半径 纵半径` | 需要先落笔，画完整椭圆。 |
| 矩形 | `RECT x1 y1 x2 y2` | 需要先落笔，画轴对齐矩形（两对角任意顺序）。 |
| 区域填充 | `FILL x y` | 用当前颜色替换与 (x,y) 所在连通区域颜色足够接近的像素，带已有笔画保护；推荐先围好闭合轮廓再填。 |
| 精确同色填充 | `PAINT x y` | 与 FILL 相同，但只替换与种子点**完全同色**的连通区域，适合先铺色块后上色的矢量描摹脚本。 |
| 多边形色块 | `POLY x1 y1 x2 y2 x3 y3 …` | 至少三个顶点，偶数个坐标；按当前 `COLOR` 立即把闭合多边形画成抗锯齿实色块并封边，不需要先 FILL。顶点顺序决定覆盖范围，配合父区域先铺、细节后铺可做分层矢量重绘。 |

约定与边界：

- `FILL` 只改底色，不覆盖已有笔画。若目标区域的颜色与将要上的颜色已十分接近，会跳过而不会来回覆盖；`PAINT` 用于明确的平面色块覆盖，同样不会无限循环。
- 单脚本最多 20000 条绘制操作；语法或参数错误会指出第几行与原因。
- `SPEED` 只改变动画耗时，最终像素与直接渲染一致。`PLAY` 播放时暂停停在当前笔中间；继续会接着走完整笔；动画中暂停→单步→继续不会丢掉前半笔或重复叠色。
- 生成的示例脚本有 1935 行，是正常的长脚本；`PLINE` 可以一次带很多顶点，编辑器里的长行可横向滚动。

## 引擎与导出

- Windows WinForms + GDI+ 双倍超采样（逻辑画布 1 个单位 → 2 个导出像素）。`CANVAS 1300 1030` 的成品 PNG 是 2601×2061（含上下左右各 1 像素抗锯齿边）。
- 普通笔画在动画中先画到临时层，整笔结束才原子提交到成品层，所以暂停、倍速不会让线变粗或留下半透明重影。`FILL` 利用已落笔画的透明保护区域做区域生长；`POLY` 用 `GraphicsPath` 一次填好抗锯齿多边形并封边。
- PNG 为完整成品。SVG 分两种：只用笔画和 `POLY`、不含光栅 `FILL`/`PAINT` 的脚本（包括当前的《小肥鱼》）导出为真矢量 `<polyline>`/`<polygon>`，不嵌位图；用到经典光栅 `FILL`/`PAINT` 的脚本（如《小星球》）则是矢量笔画 + 嵌入透明位图色块。

## 目录

```text
PlotScriptStudio\
├─ build\PlotScriptStudio.exe       最终程序，单 exe，无安装包
├─ build\examples\*.pscript         程序运行时加载的三份内置示例
├─ build\previews\                  示例成品（fish/part/planet，fish 另含 svg）
├─ docs\ui-final.png                本轮真实窗口验收截图
├─ docs\ui-progress.png             重绘示例播放到中段的截图
├─ examples\                        三份示例脚本源
├─ reference\xiaofeiyu.png          小肥鱼重绘参考图（260×206）
├─ src\PlotScript.Core.cs           词法/语法、GDI+ 引擎、SVG 导出
├─ src\Program.cs                   WinForms 界面与命令行入口
├─ tools\trace_potrace.py           参考图→色阶→平滑轮廓→PlotScript（开发工具）
├─ tools\trace_reference.py         色阶清理与早期描线实验（供上面脚本复用 clean_labels）
├─ tools\_vendor\                   可选的本机开发依赖缓存（不入库；成品运行不需要）
├─ tools\make_examples.mjs          第二、三份手写程序化示例的生成器
├─ build.ps1                        一键编译并跑自动测试（-NoTests 只编译）
├─ .github\workflows\ci.yml         GitHub Actions 构建与测试
├─ LICENSE                          MIT
├─ tests\PlotScript.Tests.cs        自动测试源码
├─ tests\last-report.txt            最近一次完整测试报告
├─ tests\PlotScript.Tests.exe       已编译的测试驱动
├─ tests\ui-acceptance.ps1          真实窗口冒烟验收脚本
└─ tests\ui-acceptance-report.txt   最近一次 UI 验收报告
```

### 重新编译

程序由 Windows 自带的 C# 编译器（.NET Framework 4 csc）直接构建。先在项目根目录打开 PowerShell，并关掉正在运行的画线台，否则 exe 被占用。一键编译并跑全部测试：

```powershell
.\build.ps1
```

脚本从 `$env:WINDIR` 取 csc 路径，不依赖某台机器的固定盘符；可加 `-NoTests` 只编译不跑测试。GitHub Actions 的 `windows-latest` runner 执行同一份 `.github\workflows\ci.yml`。

等价的纯手工命令（路径也按 `$env:WINDIR` 取）：

```powershell
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /optimize+ /target:winexe /out:build\PlotScriptStudio.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll .\src\PlotScript.Core.cs .\src\Program.cs
& $csc /nologo /optimize+ /target:exe /out:tests\PlotScript.Tests.exe /r:System.Drawing.dll /r:System.Xml.dll .\src\PlotScript.Core.cs .\tests\PlotScript.Tests.cs
.\tests\PlotScript.Tests.exe .
```

当前自动测试结果见 `tests\last-report.txt`：**passed=77 failed=0 total=77**。覆盖解析与错误行号、画布面积上限、全部笔形边界、FILL/PAINT 闭包与防近色重填、POLY/PLINE 几何与 SVG 真矢量断言、动画临时层隔离、静态/动画最终逐像素一致，以及三个示例的整图验收。

还要重新生成小肥鱼：按 `tools\requirements.txt` 安装 Pillow、numpy、OpenCV、potracer 后运行 `python tools\trace_potrace.py --out examples\01-小肥鱼.pscript`；再把输出复制到 `build\examples` 并用 `--render` 重出预览。生成过程只是开发期工具，跟最终 exe 的运行无关；仓库不带 126 MB 的 `_vendor` 二进制缓存，公开仓库里只需要按需安装这几个包。

### 真实窗口验收

自动冒烟验收：`powershell -ExecutionPolicy Bypass -File .\tests\ui-acceptance.ps1`，结果见 `tests\ui-acceptance-report.txt`。脚本用 800×400 两段笔画脚本走 运行 → 暂停 → 单步 → 继续 → 完成，并断言暂停期间进度不变；PowerShell 5.1 与 7 都能运行。报告里带当前 exe 的 SHA-256。

更早的 2× 完整重绘（193 段笔画、193 次填充、约半分钟）是人工验收记录：截图 `docs/ui-final.png` 与 `docs/ui-progress.png` 来自真实窗口，不是离屏 HTML 模拟；该长流程尚未纳入自动脚本。另实测过 `保存 PNG` 弹窗落盘、`导出 SVG`、`重置`、倍速滑块；CLI 的 `--render`、`--svg`、`--transparent` 和错误退出码均有独立执行记录。

## 发布包

- `release\PlotScriptStudio-v1.0.0-portable-win64.zip`：给日常使用/转交的干净绿色包，解压后保留目录，直接运行 `PlotScriptStudio.exe`。包内包含主程序、三份示例、成品预览、两张真实截图、面向使用者的 `使用说明.md`、`LICENSE` 和 `SHA256SUMS.txt`；源码、测试驱动、参考原图及 126 MB 的开发期描摹依赖不在绿色包里。
- exe 未做代码签名，首次运行可能触发 SmartScreen“未知发布者”提示；包内《使用说明》写了“更多信息 → 仍要运行 / 属性 → 解除锁定”的处理方式。
- 归档 SHA-256：`351f5a20b30ec2524f04228df0a0347b2ce50765f6226df478ddbd3eb6317b63`。
- `release\使用说明.md` 是包内说明的可读副本；归档已解压到全新临时目录复验：12 个文件校验值全匹配（包内共 13 个文件，含 `SHA256SUMS.txt`），包内 exe 直接渲染第一条示例退出码 0，2601×2061 输出与预览逐像素一致，文本与二进制未命中本机用户名或用户目录路径。

## 当前边界

- 只有 Windows 桌面版，只提供绿色目录，不做安装器；程序不联网、不需要管理员权限。
- 一个窗口只编辑一个脚本，没有多文档标签、版本历史或撤销栈。改坏了可在未运行前切示例重新载入，或重新打开源文件。
- 内置第一份示例是自动矢量描摹后再由 PlotScript 执行的回放，颜色简化为 18 级并合并了小噪点，因此眼睛高光与发丝比原图更概括；它展示的是“能用指令一笔一笔重画”的完整流程，不是照片级转换器。想手工改线条可直接编辑或另写脚本。
- GDI+ 负责抗锯齿与直线/多边形/折线/圆；不做字体排版、模糊滤镜或通用贝塞尔编辑。圆弧按小线段细分近似。
- 文本渲染与旧示例假定简要的深色界面；在当前开发机 150% 缩放下已用真实窗口截图核对。
