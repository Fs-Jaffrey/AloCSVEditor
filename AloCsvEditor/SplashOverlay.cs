// 启动遮罩（v1.8.5 B）：WebView2 初始化 + 首屏渲染期间盖在窗口上的自绘等待页。
// 为什么用 WinForms 自绘而不是网页：窗口 0.26 秒就显示了，而网页要 2.2 秒才绘出，
// 这段时间就是一个"死白窗口"。遮罩用 GDI+ 直接画，不依赖 WebView2，才能真正覆盖住它。
// 主题跟随 settings.json 的 theme（暗 #1e1e1e / 亮 #ffffff），与 app.css 的 --bg 一致。

using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace AloCsvEditor;

internal sealed class SplashOverlay : Control
{
    // 转圈动画：40ms 一步，每步 12°（约 1.2 秒一圈）
    private readonly System.Windows.Forms.Timer _spin = new() { Interval = 40 };
    private float _angle;

    private readonly Color _bg;
    private readonly Color _fg;
    private readonly Color _dim;
    private readonly Color _accent;

    // 只重绘转圈那一小块，避免整窗闪烁（InvalideWhole 会白闪）
    private Rectangle _spinRect = Rectangle.Empty;

    public SplashOverlay(bool dark)
    {
        // 双缓冲 + 自绘：避免 Timer 刷新时闪
        SetStyle(ControlStyles.AllPaintingInWmPaint
               | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
        TabStop = false;

        // 与 wwwroot/css/app.css 的 :root 主题变量取值一一对应
        _bg = dark ? Color.FromArgb(0x1E, 0x1E, 0x1E) : Color.White;
        _fg = dark ? Color.FromArgb(0xE8, 0xE8, 0xE8) : Color.FromArgb(0x1E, 0x1E, 0x1E);
        _dim = dark ? Color.FromArgb(0x9D, 0x9D, 0x9D) : Color.FromArgb(0x61, 0x61, 0x61);
        _accent = dark ? Color.FromArgb(0x2F, 0x81, 0xF7) : Color.FromArgb(0x09, 0x69, 0xDA);

        _spin.Tick += (_, _) =>
        {
            _angle = (_angle + 12f) % 360f;
            if (_spinRect.IsEmpty) return;
            Invalidate(_spinRect);
        };
    }

    public Color BackgroundColor => _bg;

    public void StartSpin() => _spin.Start();

    // 撤掉遮罩时务必停表，否则隐藏后还在后台重绘（白烧 CPU）
    public void StopSpin()
    {
        _spin.Stop();
    }

    // 视觉尺寸随 DPI 缩放；字号按 pt 给，GDI+ 用 Graphics.DpiY 自动换算，不能再乘一次
    private float DpiScale => DeviceDpi / 96f;

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (var bgBrush = new SolidBrush(_bg))
            g.FillRectangle(bgBrush, ClientRectangle);

        float s = DpiScale;
        float icon = 64f * s;          // 图标方框
        float gapIcon = 20f * s;       // 图标 → 标题
        float titleH = 30f * s;
        float gapSub = 6f * s;         // 标题 → 副标题
        float subH = 20f * s;
        float gapSpin = 26f * s;       // 副标题 → 转圈
        float spin = 30f * s;          // 转圈直径

        float blockH = icon + gapIcon + titleH + gapSub + subH + gapSpin + spin;
        float cx = ClientSize.Width / 2f;
        float top = Math.Max(0f, (ClientSize.Height - blockH) / 2f);

        DrawGridIcon(g, cx - icon / 2f, top, icon, _accent, s);

        float y = top + icon + gapIcon;
        using (var fTitle = new Font("Microsoft YaHei UI", 17f, FontStyle.Regular, GraphicsUnit.Point))
        using (var bTitle = new SolidBrush(_fg))
        {
            string name = "AloCsvEditor";
            SizeF sz = g.MeasureString(name, fTitle);
            g.DrawString(name, fTitle, bTitle, cx - sz.Width / 2f, y - sz.Height * 0.15f);
        }

        y += titleH + gapSub;
        using (var fSub = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point))
        using (var bSub = new SolidBrush(_dim))
        {
            const string sub = "正在启动…";
            SizeF sz = g.MeasureString(sub, fSub);
            g.DrawString(sub, fSub, bSub, cx - sz.Width / 2f, y);
        }

        y += subH + gapSpin;
        var spinRect = new RectangleF(cx - spin / 2f, y, spin, spin);
        DrawSpinner(g, spinRect, 3.2f * s);
        _spinRect = Rectangle.Round(spinRect);
        _spinRect.Inflate(4, 4); // 连笔宽一起算进去，避免残影
    }

    // 转圈：淡色轨道 + 高亮圆弧，起点随时间旋转
    private void DrawSpinner(Graphics g, RectangleF rect, float thickness)
    {
        if (rect.Width < 4f) return;
        float inset = thickness / 2f + 0.5f;
        rect = RectangleF.Inflate(rect, -inset, -inset);

        using (var track = new Pen(Color.FromArgb(60, _accent), thickness))
            g.DrawEllipse(track, rect);

        using var arc = new Pen(_accent, thickness)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        g.DrawArc(arc, rect, _angle, 100f);
    }

    // 图标：与 index.html 里 #tb-icon 的矢量图同形（圆角矩形 + 三条分隔线）
    // 内部用 24×24 的设计坐标系，再按 size 缩放，保证任意 DPI 下比例一致
    private static void DrawGridIcon(Graphics g, float left, float top, float size, Color color, float s)
    {
        float u = size / 24f;
        float x = left + 3f * u;
        float y = top + 4f * u;
        float w = 18f * u;
        float h = 16f * u;
        float r = 2f * u;

        using var pen = new Pen(color, Math.Max(1.6f, 1.7f * u))
        {
            LineJoin = LineJoin.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        using (var path = new GraphicsPath())
        {
            path.AddArc(x, y, r * 2, r * 2, 180, 90);
            path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
            path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            g.DrawPath(pen, path);
        }

        // 横线（表头分隔）+ 两条竖线（列分隔）
        g.DrawLine(pen, x, y + 6f * u, x + w, y + 6f * u);
        g.DrawLine(pen, x + 6f * u, y + 6f * u, x + 6f * u, y + h);
        g.DrawLine(pen, x + 12f * u, y + 6f * u, x + 12f * u, y + h);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _spin.Stop();
            _spin.Dispose();
        }
        base.Dispose(disposing);
    }
}
