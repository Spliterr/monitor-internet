using System;
using System.IO;

namespace MonitorInternet
{
    /// <summary>Configurações salvas em %APPDATA%\MonitorInternet\config.ini (editável à mão).</summary>
    class Settings
    {
        public int? X;
        public int? Y;
        public bool ShowPanel = true;
        public bool Notify = true;
        public string[] Targets = { "1.1.1.1", "8.8.8.8" };
        public int IntervalSeconds = 3;
        public int FailuresToDown = 2;
        public float Zoom = 1f;
        public int Background = 90;     // opacidade do fundo do painel, 0 a 100
        public bool Locked = false;     // travado = cliques atravessam o painel
        public bool Horizontal = false; // conexões lado a lado em vez de uma embaixo da outra
        public bool FirstRun = true;

        public const float MinZoom = 0.5f, MaxZoom = 3f;

        /// <summary>
        /// Lista de IPs ou nomes separada por vírgula, espaço ou ";". Null se vazia ou com algo inválido.
        /// O texto vai para a linha de comando do ping.exe: só letras, números, "." e "-", e sem "-" no início
        /// (senão viraria uma opção do ping, como "-t").
        /// </summary>
        public static string[] ParseTargets(string text)
        {
            var t = (text ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 0) return null;
            foreach (var a in t)
                if (a.StartsWith("-") || a.Length > 253 || !System.Text.RegularExpressions.Regex.IsMatch(a, @"^[A-Za-z0-9.\-]+$"))
                    return null;
            return t;
        }

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MonitorInternet");

        static string FilePath => Path.Combine(Folder, "config.ini");

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                s.FirstRun = false;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0 || line.TrimStart().StartsWith("#")) continue;
                    string k = line.Substring(0, i).Trim();
                    string v = line.Substring(i + 1).Trim();
                    switch (k)
                    {
                        case "X": if (int.TryParse(v, out int x)) s.X = x; break;
                        case "Y": if (int.TryParse(v, out int y)) s.Y = y; break;
                        case "MostrarPainel": s.ShowPanel = v == "1"; break;
                        case "Notificacoes": s.Notify = v == "1"; break;
                        case "Alvos":
                            var t = ParseTargets(v);
                            if (t != null) s.Targets = t;
                            break;
                        case "IntervaloSegundos":
                            if (int.TryParse(v, out int n) && n >= 1 && n <= 60) s.IntervalSeconds = n;
                            break;
                        case "Tamanho":
                            if (int.TryParse(v.TrimEnd('%'), out int z))
                                s.Zoom = Math.Max(MinZoom, Math.Min(MaxZoom, z / 100f));
                            break;
                        case "FundoOpacidade":
                            if (int.TryParse(v.TrimEnd('%'), out int b)) s.Background = Math.Max(0, Math.Min(100, b));
                            break;
                        case "Travado": s.Locked = v == "1"; break;
                        case "Horizontal": s.Horizontal = v == "1"; break;
                        case "FalhasParaCair":
                            if (int.TryParse(v, out int f) && f >= 1 && f <= 10) s.FailuresToDown = f;
                            break;
                    }
                }
            }
            catch { /* config corrompida: usa o padrão */ }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(FilePath, new[]
                {
                    "# Monitor de Internet - configuracoes",
                    "# Alvos: IPs testados por ping (a conexao so cai se nenhum responder)",
                    "Alvos=" + string.Join(",", Targets),
                    "IntervaloSegundos=" + IntervalSeconds,
                    "FalhasParaCair=" + FailuresToDown,
                    "# Tamanho do painel em %, de 50 a 300",
                    "Tamanho=" + (int)Math.Round(Zoom * 100),
                    "# Opacidade do fundo do painel em %, de 0 (so o texto) a 100",
                    "FundoOpacidade=" + Background,
                    "# 1 = cliques atravessam o painel (destrave pelo menu do icone para mover)",
                    "Travado=" + (Locked ? "1" : "0"),
                    "# 1 = conexoes lado a lado, 0 = uma embaixo da outra",
                    "Horizontal=" + (Horizontal ? "1" : "0"),
                    "MostrarPainel=" + (ShowPanel ? "1" : "0"),
                    "Notificacoes=" + (Notify ? "1" : "0"),
                    "X=" + X,
                    "Y=" + Y,
                });
            }
            catch { }
        }
    }
}
