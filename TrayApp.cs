using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MonitorInternet
{
    /// <summary>Ícone da bandeja + menu. É ele que mantém o app vivo, com ou sem painel visível.</summary>
    class TrayApp : ApplicationContext
    {
        readonly Settings cfg;
        readonly NetMonitor mon;
        readonly NotifyIcon tray;
        readonly PanelForm panel;
        readonly Timer timer;
        readonly Icon iconOk, iconDown, iconNone;

        readonly ToolStripMenuItem miPanel, miStartup, miNotify, miLock, miHoriz, miSize, miBg, miTargets, miSpeed, miCustom;
        int ticks;

        public TrayApp()
        {
            cfg = Settings.Load();
            mon = new NetMonitor(cfg);
            mon.Changed += OnChanged;

            iconOk = MakeIcon(Color.FromArgb(60, 210, 110));
            iconDown = MakeIcon(Color.FromArgb(240, 70, 70));
            iconNone = MakeIcon(Color.FromArgb(150, 150, 150));

            var menu = new ContextMenuStrip();
            miPanel = new ToolStripMenuItem("Mostrar painel", null, (s, e) => SetPanelVisible(!panel.Visible));
            miStartup = new ToolStripMenuItem("Iniciar com o Windows", null, (s, e) => ToggleStartup());
            miNotify = new ToolStripMenuItem("Notificações de queda", null, (s, e) =>
            {
                cfg.Notify = !cfg.Notify;
                cfg.Save();
            });
            miLock = new ToolStripMenuItem("Travar painel (cliques atravessam)", null, (s, e) => panel.SetLocked(!cfg.Locked));

            miHoriz = new ToolStripMenuItem("Lista horizontal", null, (s, e) =>
            {
                cfg.Horizontal = !cfg.Horizontal;
                cfg.Save();
                panel.UpdateView();
            });

            miSize = new ToolStripMenuItem("Tamanho");
            foreach (int pct in new[] { 75, 100, 125, 150, 175, 200 })
            {
                int p = pct;
                var it = new ToolStripMenuItem(p + "%", null, (s, e) => { cfg.Zoom = p / 100f; cfg.Save(); panel.UpdateView(); }) { Tag = p };
                miSize.DropDownItems.Add(it);
            }

            miBg = new ToolStripMenuItem("Opacidade do fundo");
            foreach (int pct in new[] { 0, 25, 50, 75, 90, 100 })
            {
                int p = pct;
                string label = p == 0 ? "0% (só o texto)" : p + "%";
                var it = new ToolStripMenuItem(label, null, (s, e) => { cfg.Background = p; cfg.Save(); panel.UpdateView(); }) { Tag = p };
                miBg.DropDownItems.Add(it);
            }

            miTargets = new ToolStripMenuItem("Endereço testado");
            foreach (var (label, targets) in new[]
            {
                ("Cloudflare + Google (padrão)", "1.1.1.1,8.8.8.8"),
                ("Cloudflare", "1.1.1.1"),
                ("Google", "8.8.8.8"),
                ("Quad9", "9.9.9.9"),
                ("OpenDNS (Cisco)", "208.67.222.222"),
                ("AdGuard", "94.140.14.14"),
            })
            {
                var t = targets.Split(',');
                miTargets.DropDownItems.Add(new ToolStripMenuItem(label + "  —  " + targets.Replace(",", ", "), null,
                    (s, e) => SetTargets(t)) { Tag = targets });
            }
            miCustom = new ToolStripMenuItem("Outro endereço...", null, (s, e) => AskCustomTarget());
            miTargets.DropDownItems.Add(new ToolStripSeparator());
            miTargets.DropDownItems.Add(miCustom);

            miSpeed = new ToolStripMenuItem("Velocidade do ping");
            foreach (int sec in new[] { 1, 2, 3, 5, 10, 30 })
            {
                int n = sec;
                string label = "A cada " + n + (n == 1 ? " segundo" : " segundos") + (n == 3 ? " (padrão)" : "");
                miSpeed.DropDownItems.Add(new ToolStripMenuItem(label, null, (s, e) =>
                {
                    cfg.IntervalSeconds = n;
                    cfg.Save();
                    PingNow();
                }) { Tag = n });
            }

            menu.Items.Add(miPanel);
            menu.Items.Add(miLock);
            menu.Items.Add(miHoriz);
            menu.Items.Add(miSize);
            menu.Items.Add(miBg);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miTargets);
            menu.Items.Add(miSpeed);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miStartup);
            menu.Items.Add(miNotify);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Voltar painel para o canto", null, (s, e) =>
            {
                panel.PlaceDefault();
                cfg.X = cfg.Y = null;
                cfg.Save();
                SetPanelVisible(true);
            });
            menu.Items.Add("Esquecer conexões desconectadas", null, (s, e) => { mon.ForgetDisconnected(); Refresh(); });
            menu.Items.Add("Abrir configurações", null, (s, e) => OpenConfig());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Sair", null, (s, e) => Quit());
            menu.Opening += (s, e) =>
            {
                miPanel.Checked = panel.Visible;
                miStartup.Checked = Startup.IsEnabled();
                miNotify.Checked = cfg.Notify;
                miLock.Checked = cfg.Locked;
                miHoriz.Checked = cfg.Horizontal;
                int zoom = (int)Math.Round(cfg.Zoom * 100);
                foreach (ToolStripMenuItem it in miSize.DropDownItems) it.Checked = (int)it.Tag == zoom;
                foreach (ToolStripMenuItem it in miBg.DropDownItems) it.Checked = (int)it.Tag == cfg.Background;
                foreach (ToolStripMenuItem it in miSpeed.DropDownItems) it.Checked = (int)it.Tag == cfg.IntervalSeconds;
                string current = string.Join(",", cfg.Targets);
                bool preset = false;
                foreach (var it in miTargets.DropDownItems.OfType<ToolStripMenuItem>().Where(x => x.Tag is string))
                    preset |= it.Checked = (string)it.Tag == current;
                miCustom.Checked = !preset;
                miCustom.Text = preset ? "Outro endereço..." : "Outro endereço: " + string.Join(", ", cfg.Targets);
            };

            tray = new NotifyIcon
            {
                Icon = iconNone,
                Text = "Monitor de Internet",
                ContextMenuStrip = menu,
                Visible = true,
            };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) SetPanelVisible(!panel.Visible); };

            panel = new PanelForm(mon, cfg, menu);
            panel.CreateControl();
            var _ = panel.Handle; // cria a janela já, antes de medir e posicionar

            mon.Tick();
            Refresh();
            panel.PlaceInitial();
            if (cfg.ShowPanel) { panel.Show(); panel.KeepOnTop(); }

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

            timer = new Timer { Interval = 1000 };
            timer.Tick += (s, e) =>
            {
                mon.Tick();
                Refresh();
                if (++ticks % 3 == 0) panel.KeepOnTop();
            };
            timer.Start();

            if (cfg.FirstRun)
            {
                cfg.Save();
                tray.ShowBalloonTip(8000, "Monitor de Internet",
                    "Arraste o painel para onde quiser. Depois, no botão direito do ícone, use \"Travar painel\" para os cliques atravessarem ele.",
                    ToolTipIcon.Info);
            }
        }

        void Refresh()
        {
            panel.UpdateView();

            var states = mon.States.Values.ToList();
            if (states.Count == 0) tray.Icon = iconNone;
            else if (states.Any(s => !s.Ok)) tray.Icon = iconDown;
            else tray.Icon = iconOk;

            string text = states.Count == 0
                ? "Monitor de Internet: nenhuma conexão"
                : string.Join(" | ", states.OrderBy(s => s.Name).Select(s =>
                    s.Name + " " + (s.Ok ? (s.Ms.HasValue ? s.Ms + "ms" : "OK") : "CAIU")));
            if (text.Length > 63) text = text.Substring(0, 63);
            tray.Text = text;
        }

        void OnChanged(string name, bool ok, string message)
        {
            if (!cfg.Notify) return;
            tray.ShowBalloonTip(10000, ok ? "Internet voltou" : "Internet caiu", message,
                ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            // pode vir de outra thread
            if (panel.IsHandleCreated) panel.BeginInvoke((Action)(() => { panel.ClampToScreen(); panel.KeepOnTop(); }));
        }

        void SetPanelVisible(bool visible)
        {
            cfg.ShowPanel = visible;
            cfg.Save();
            if (visible)
            {
                panel.UpdateView();
                panel.ClampToScreen();
                panel.Show();
                panel.KeepOnTop();
            }
            else panel.Hide();
        }

        void ToggleStartup()
        {
            try
            {
                bool on = !Startup.IsEnabled();
                Startup.Set(on);
                tray.ShowBalloonTip(4000, "Monitor de Internet",
                    on ? "Vai abrir junto com o Windows." : "Não vai mais abrir junto com o Windows.",
                    ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Não consegui alterar a inicialização:\n" + ex.Message, "Monitor de Internet",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void SetTargets(string[] targets)
        {
            cfg.Targets = targets;
            cfg.Save();
            PingNow();
        }

        /// <summary>Descarta o ping em andamento e testa de novo já, para a troca aparecer na hora.</summary>
        void PingNow()
        {
            foreach (var s in mon.States.Values) { s.Pending = null; s.Next = DateTime.MinValue; }
            mon.Tick();
            Refresh();
        }

        void AskCustomTarget()
        {
            using (var f = new Form
            {
                Text = "Endereço testado",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                TopMost = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(12),
            })
            {
                var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
                var label = new Label
                {
                    Text = "IP ou site para o ping (ex.: 1.1.1.1 ou google.com).\nPara mais de um, separe por vírgula: a conexão só cai se nenhum responder.",
                    AutoSize = true,
                };
                var box = new TextBox { Text = string.Join(", ", cfg.Targets), Width = 360 };
                var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Width = 360 };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel };
                buttons.Controls.AddRange(new Control[] { cancel, ok });
                layout.Controls.AddRange(new Control[] { label, box, buttons });
                f.Controls.Add(layout);
                f.AcceptButton = ok;
                f.CancelButton = cancel;

                while (f.ShowDialog() == DialogResult.OK)
                {
                    var t = Settings.ParseTargets(box.Text);
                    if (t != null) { SetTargets(t); return; }
                    MessageBox.Show(f, "Endereço inválido. Use só IPs ou nomes de site, como 1.1.1.1 ou google.com.",
                        "Monitor de Internet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void OpenConfig()
        {
            cfg.Save();
            try { Process.Start("notepad.exe", "\"" + System.IO.Path.Combine(Settings.Folder, "config.ini") + "\""); }
            catch { }
            MessageBox.Show("Depois de salvar o arquivo, feche e abra o Monitor de Internet para aplicar.",
                "Monitor de Internet", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void Quit()
        {
            timer.Stop();
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            tray.Visible = false;
            tray.Dispose();
            panel.Dispose();
            ExitThread();
        }

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);

        static Icon MakeIcon(Color color)
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var b = new SolidBrush(color)) g.FillEllipse(b, 4, 4, 24, 24);
                    using (var p = new Pen(Color.FromArgb(220, 255, 255, 255), 2.5f)) g.DrawEllipse(p, 4, 4, 24, 24);
                }
                IntPtr h = bmp.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                try { DestroyIcon(h); } catch { }
                return icon;
            }
        }
    }
}
