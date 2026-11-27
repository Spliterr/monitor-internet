using System;
using System.Threading;
using System.Windows.Forms;

namespace MonitorInternet
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--render-test") { RenderTest(args[1]); return; }

            using (var mutex = new Mutex(true, "MonitorInternet_InstanciaUnica", out bool criado))
            {
                if (!criado)
                {
                    MessageBox.Show(
                        "O Monitor de Internet já está aberto.\nProcure o ícone na bandeja, perto do relógio.",
                        "Monitor de Internet", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
                GC.KeepAlive(mutex);
            }
        }

        /// <summary>Gera PNGs do painel em várias configurações (só para conferir o visual).</summary>
        static void RenderTest(string dir)
        {
            var cfg = new Settings();
            var mon = new NetMonitor(cfg);
            mon.States["Ethernet"] = new ConnState { Name = "Ethernet", Ok = true, Ms = 12 };
            mon.States["Wi-Fi"] = new ConnState { Name = "Wi-Fi", Ok = false };
            mon.States["Celular"] = new ConnState { Name = "Celular", NoLink = true, Ok = false };
            var panel = new PanelForm(mon, cfg, new ContextMenuStrip());
            panel.CreateControl();
            var _ = panel.Handle;

            foreach (var c in new[] { (100, 90, false), (100, 90, true), (125, 25, true), (100, 0, true), (150, 0, true) })
            {
                cfg.Zoom = c.Item1 / 100f; cfg.Background = c.Item2; cfg.Locked = c.Item3;
                panel.UpdateView();
                using (var bmp = panel.RenderBitmap())
                    bmp.Save(System.IO.Path.Combine(dir, $"z{c.Item1}_bg{c.Item2}_{(c.Item3 ? "travado" : "solto")}.png"));
            }
        }
    }
}
