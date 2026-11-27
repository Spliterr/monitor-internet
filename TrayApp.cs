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

        readonly ToolStripMenuItem miPanel, miStartup, miNotify, miLock, miSize, miBg;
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

            menu.Items.Add(miPanel);
            menu.Items.Add(miLock);
            menu.Items.Add(miSize);
            menu.Items.Add(miBg);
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
                int zoom = (int)Math.Round(cfg.Zoom * 100);
                foreach (ToolStripMenuItem it in miSize.DropDownItems) it.Checked = (int)it.Tag == zoom;
                foreach (ToolStripMenuItem it in miBg.DropDownItems) it.Checked = (int)it.Tag == cfg.Background;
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
