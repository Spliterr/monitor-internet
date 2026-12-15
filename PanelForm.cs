using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonitorInternet
{
    /// <summary>
    /// Painel flutuante desenhado com transparência por pixel (UpdateLayeredWindow):
    /// o fundo tem opacidade configurável e o texto continua 100% visível.
    /// Travado, os cliques atravessam o painel. Nunca rouba o foco e não aparece no Alt+Tab.
    /// </summary>
    class PanelForm : Form
    {
        static readonly Color Verde = Color.FromArgb(60, 210, 110);
        static readonly Color Vermelho = Color.FromArgb(240, 70, 70);
        static readonly Color Cinza = Color.FromArgb(160, 160, 160);
        static readonly Color FundoCor = Color.FromArgb(28, 28, 32);

        const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;

        readonly NetMonitor mon;
        readonly Settings cfg;

        Font font, fontBold;
        float scale = 1f;
        Point? dragFrom;

        struct Row { public string Name; public Color Color; public string Text; public int X, XStatus, Y; }
        List<Row> rows = new List<Row>();
        int rowH, padTop;

        static readonly StringFormat Fmt = CreateFormat();
        static StringFormat CreateFormat()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.NoWrap;
            f.LineAlignment = StringAlignment.Center;
            return f;
        }

        public PanelForm(NetMonitor mon, Settings cfg, ContextMenuStrip menu)
        {
            this.mon = mon;
            this.cfg = cfg;
            Text = "Monitor de Internet";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ContextMenuStrip = menu;
            Size = new Size(200, 40);
            Cursor = Cursors.SizeAll;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                // o construtor do Form lê isto antes de "cfg" existir
                if (cfg != null && cfg.Locked) cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        // o conteúdo vem do UpdateLayeredWindow; o WinForms não desenha nada
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EnsureFonts();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) Push();
        }

        float CurrentDpi()
        {
            // o app é "system DPI aware" (manifest), então o DPI do sistema é o que vale
            try { using (var g = CreateGraphics()) return g.DpiX; }
            catch { return 96f; }
        }

        void EnsureFonts()
        {
            float s = CurrentDpi() / 96f * cfg.Zoom;
            if (s <= 0) s = 1f;
            if (font != null && Math.Abs(s - scale) < 0.01f) return;
            scale = s;
            font?.Dispose();
            fontBold?.Dispose();
            font = new Font("Segoe UI", 13.3f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            fontBold = new Font("Segoe UI", 13.3f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        int S(float v) => (int)Math.Round(v * scale);

        // ---------- conteúdo ----------

        /// <summary>Recalcula linhas e tamanho e redesenha. Chamado a cada tick e quando muda opção.</summary>
        public void UpdateView()
        {
            if (!IsHandleCreated) return;
            EnsureFonts();

            var list = new List<Row>();
            foreach (var s in mon.States.Values.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Color c; string t;
                if (s.NoLink) { c = Vermelho; t = "DESCONECTADO"; }
                else if (!s.Ok) { c = Vermelho; t = "CAIU"; }
                else if (s.Ms == null) { c = Cinza; t = "..."; }
                else { c = Verde; t = s.Ms + " ms"; }
                list.Add(new Row { Name = s.Name, Color = c, Text = t });
            }
            if (list.Count == 0) list.Add(new Row { Name = "Nenhuma conexão", Color = Cinza, Text = "" });
            rows = list;

            int pad = S(12), dot = S(12), gap = S(8);
            rowH = S(24);
            padTop = S(8);
            var nameW = new float[rows.Count];
            var statW = new float[rows.Count];
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int i = 0; i < rows.Count; i++)
                {
                    nameW[i] = g.MeasureString(rows[i].Name, font, 10000, Fmt).Width;
                    statW[i] = Math.Max(S(40), g.MeasureString(rows[i].Text, fontBold, 10000, Fmt).Width);
                }
            }
            Size size;
            if (cfg.Horizontal)
            {
                // cada conexão vira um bloco "● nome  status" lado a lado, numa linha só
                int x = pad;
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    r.X = x; r.Y = padTop;
                    r.XStatus = x + dot + gap + (int)Math.Ceiling(nameW[i]) + S(8);
                    rows[i] = r;
                    x = r.XStatus + (int)Math.Ceiling(statW[i]) + S(20);
                }
                size = new Size(x - S(20) + pad, padTop * 2 + rowH);
            }
            else
            {
                int xStatus = pad + dot + gap + (int)Math.Ceiling(nameW.Max()) + S(12);
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    r.X = pad; r.XStatus = xStatus; r.Y = padTop + rowH * i;
                    rows[i] = r;
                }
                size = new Size(xStatus + (int)Math.Ceiling(statW.Max()) + pad, padTop * 2 + rowH * rows.Count);
            }

            if (Size != size)
            {
                // cresce "para dentro" da tela: se está na metade direita, mantém a borda direita
                var wa = Screen.FromRectangle(Bounds).WorkingArea;
                bool anchorRight = Left + Width / 2 > wa.Left + wa.Width / 2;
                int right = Right;
                Size = size;
                if (anchorRight) Left = right - Width;
                ClampToScreen();
            }
            Push();
        }

        /// <summary>Desenha o painel num bitmap com transparência (também usado no teste de imagem).</summary>
        public Bitmap RenderBitmap()
        {
            var bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // fundo: destravado nunca fica 100% invisível, senão não dá para pegar o painel com o mouse
                int alpha = (int)Math.Round(cfg.Background * 2.55);
                if (!cfg.Locked) alpha = Math.Max(alpha, 1);
                var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = RoundRect(rect, S(8)))
                {
                    if (alpha > 0)
                        using (var b = new SolidBrush(Color.FromArgb(alpha, FundoCor))) g.FillPath(b, path);
                    if (!cfg.Locked)
                        using (var p = new Pen(Color.FromArgb(170, 255, 255, 255), Math.Max(1f, scale)) { DashStyle = DashStyle.Dash })
                            g.DrawPath(p, path);
                }

                bool shadow = alpha < 170; // sem fundo forte, o texto ganha contorno para ler em cima do jogo
                int dot = S(12), gap = S(8);
                foreach (var r in rows)
                {
                    var dotRect = new Rectangle(r.X, r.Y + (rowH - dot) / 2, dot, dot);
                    if (shadow)
                        using (var b = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
                            g.FillEllipse(b, Rectangle.Inflate(dotRect, Math.Max(1, S(1.5f)), Math.Max(1, S(1.5f))));
                    using (var b = new SolidBrush(r.Color)) g.FillEllipse(b, dotRect);

                    var nameRect = new RectangleF(r.X + dot + gap, r.Y, r.XStatus - (r.X + dot + gap), rowH);
                    var statRect = new RectangleF(r.XStatus, r.Y, Width - r.XStatus, rowH);
                    DrawText(g, r.Name, font, Color.White, nameRect, shadow);
                    DrawText(g, r.Text, fontBold, r.Color, statRect, shadow);
                }
            }
            return bmp;
        }

        void DrawText(Graphics g, string text, Font f, Color color, RectangleF rect, bool outline)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (outline)
            {
                float o = Math.Max(1f, scale);
                using (var b = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            if (dx != 0 || dy != 0)
                            {
                                var rr = rect; rr.Offset(dx * o, dy * o);
                                g.DrawString(text, f, b, rr, Fmt);
                            }
            }
            using (var b = new SolidBrush(color)) g.DrawString(text, f, b, rect, Fmt);
        }

        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = Math.Max(1, radius * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------- janela com transparência por pixel ----------

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int CX, CY; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);

        void Push()
        {
            if (!IsHandleCreated) return;
            try
            {
                using (var bmp = RenderBitmap())
                {
                    IntPtr screenDc = GetDC(IntPtr.Zero);
                    IntPtr memDc = CreateCompatibleDC(screenDc);
                    IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0)); // DIB com alfa pré-multiplicado
                    IntPtr old = SelectObject(memDc, hBmp);
                    try
                    {
                        var size = new SIZE { CX = bmp.Width, CY = bmp.Height };
                        var src = new POINT();
                        var dst = new POINT { X = Left, Y = Top };
                        var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                        UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
                    }
                    finally
                    {
                        SelectObject(memDc, old);
                        DeleteObject(hBmp);
                        DeleteDC(memDc);
                        ReleaseDC(IntPtr.Zero, screenDc);
                    }
                }
            }
            catch { /* fora do Windows (testes) não existe UpdateLayeredWindow */ }
        }

        // ---------- travar (cliques atravessam) ----------

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(IntPtr h, int i, int v);

        public void SetLocked(bool locked)
        {
            cfg.Locked = locked;
            cfg.Save();
            dragFrom = null;
            if (IsHandleCreated)
            {
                try
                {
                    const int GWL_EXSTYLE = -20;
                    int ex = GetWindowLong(Handle, GWL_EXSTYLE);
                    ex = locked ? (ex | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
                    SetWindowLong(Handle, GWL_EXSTYLE, ex);
                }
                catch { }
            }
            UpdateView();
        }

        // ---------- posição ----------

        public void PlaceInitial()
        {
            if (cfg.X.HasValue && cfg.Y.HasValue) Location = new Point(cfg.X.Value, cfg.Y.Value);
            else PlaceDefault();
            ClampToScreen();
        }

        public void PlaceDefault()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - S(20), wa.Top + S(12));
            Push();
        }

        /// <summary>Garante que o painel inteiro fique dentro de algum monitor (pode ficar por cima da barra de tarefas).</summary>
        public void ClampToScreen()
        {
            var wa = Screen.FromRectangle(Bounds).Bounds;
            int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - Width));
            int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height));
            if (x != Left || y != Top) Location = new Point(x, y);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !cfg.Locked) dragFrom = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragFrom.HasValue)
                Location = new Point(Left + e.X - dragFrom.Value.X, Top + e.Y - dragFrom.Value.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragFrom.HasValue) return;
            dragFrom = null;
            ClampToScreen();
            cfg.X = Left;
            cfg.Y = Top;
            cfg.Save();
        }

        // ---------- sempre no topo ----------

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        /// <summary>Reafirma o "sempre no topo" (outras janelas topmost ou jogos podem cobrir o painel).</summary>
        public void KeepOnTop()
        {
            if (!Visible || !IsHandleCreated || dragFrom.HasValue) return;
            const uint NOSIZE = 0x1, NOMOVE = 0x2, NOACTIVATE = 0x10;
            try { SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, NOSIZE | NOMOVE | NOACTIVATE); }
            catch { TopMost = true; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 só esconde; para sair use o menu
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { font?.Dispose(); fontBold?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
