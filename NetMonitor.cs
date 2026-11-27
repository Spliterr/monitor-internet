using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MonitorInternet
{
    struct PingResult
    {
        public bool Ok;
        public int? Ms;
    }

    class ConnState
    {
        public string Name;
        public string SourceIp;
        public bool Ok = true;        // começa otimista: só avisa queda depois de confirmar
        public bool NoLink;           // cabo fora / Wi-Fi desconectado
        public int Failures;
        public int? Ms;
        public DateTime Next = DateTime.MinValue;
        public Task<PingResult> Pending;
    }

    /// <summary>
    /// Descobre as conexões ativas (com gateway IPv4) e testa cada uma separadamente,
    /// fazendo ping a partir do IP daquela placa. Roda no tick do timer da interface,
    /// os pings rodam em segundo plano e o resultado é lido no tick seguinte.
    /// </summary>
    class NetMonitor
    {
        readonly Settings cfg;
        public readonly Dictionary<string, ConnState> States =
            new Dictionary<string, ConnState>(StringComparer.OrdinalIgnoreCase);

        /// <summary>nome da conexão, está ok agora, mensagem</summary>
        public event Action<string, bool, string> Changed;

        public NetMonitor(Settings cfg) { this.cfg = cfg; }

        public void Tick()
        {
            var active = GetActive();

            foreach (var kv in active)
            {
                if (!States.TryGetValue(kv.Key, out var st))
                {
                    st = new ConnState { Name = kv.Key };
                    States[kv.Key] = st;
                }
                if (st.SourceIp != kv.Value)
                {
                    // IP mudou (DHCP renovou, trocou de rede): descarta o ping em andamento
                    st.SourceIp = kv.Value;
                    st.Pending = null;
                    st.Next = DateTime.MinValue;
                }
            }

            foreach (var s in States.Values.ToList())
            {
                if (!active.ContainsKey(s.Name))
                {
                    s.Pending = null;
                    s.Next = DateTime.MinValue;
                    s.Ms = null;
                    if (!s.NoLink)
                    {
                        s.NoLink = true;
                        s.Failures = cfg.FailuresToDown;
                        if (s.Ok)
                        {
                            s.Ok = false;
                            Changed?.Invoke(s.Name, false, s.Name + " foi desconectado.");
                        }
                    }
                    continue;
                }

                s.NoLink = false;

                if (s.Pending != null)
                {
                    if (!s.Pending.IsCompleted) continue;
                    var r = s.Pending.Status == TaskStatus.RanToCompletion ? s.Pending.Result : default(PingResult);
                    s.Pending = null;
                    Apply(s, r);
                    if (!r.Ok) s.Next = DateTime.MinValue; // falhou: confirma logo no próximo tick
                }

                if (s.Pending == null && DateTime.Now >= s.Next)
                {
                    string ip = s.SourceIp;
                    string[] targets = cfg.Targets;
                    s.Pending = Task.Run(() => PingAny(ip, targets));
                    s.Next = DateTime.Now.AddSeconds(cfg.IntervalSeconds);
                }
            }
        }

        void Apply(ConnState s, PingResult r)
        {
            if (r.Ok)
            {
                s.Failures = 0;
                s.Ms = r.Ms;
                if (!s.Ok)
                {
                    s.Ok = true;
                    Changed?.Invoke(s.Name, true, s.Name + " está funcionando de novo.");
                }
            }
            else
            {
                s.Failures++;
                if (s.Ok && s.Failures >= cfg.FailuresToDown)
                {
                    s.Ok = false;
                    Changed?.Invoke(s.Name, false, s.Name + " está sem internet.");
                }
            }
        }

        public void ForgetDisconnected()
        {
            foreach (var k in States.Where(x => x.Value.NoLink).Select(x => x.Key).ToList())
                States.Remove(k);
        }

        static Dictionary<string, string> GetActive()
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            NetworkInterface[] nics;
            try { nics = NetworkInterface.GetAllNetworkInterfaces(); }
            catch { return r; }

            foreach (var ni in nics)
            {
                try
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    var props = ni.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses.Any(g =>
                        g.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !g.Address.Equals(IPAddress.Any));
                    var ip = props.UnicastAddresses.FirstOrDefault(u =>
                        u.Address.AddressFamily == AddressFamily.InterNetwork);

                    if (hasGateway && ip != null) r[ni.Name] = ip.Address.ToString();
                }
                catch { /* placa sumiu no meio da leitura */ }
            }
            return r;
        }

        static PingResult PingAny(string sourceIp, string[] targets)
        {
            var tasks = targets.Select(t => Task.Run(() => PingOnce(sourceIp, t))).ToArray();
            Task.WaitAll(tasks);
            var best = default(PingResult);
            foreach (var t in tasks)
            {
                var r = t.Result;
                if (!r.Ok) continue;
                if (!best.Ok || (r.Ms ?? int.MaxValue) < (best.Ms ?? int.MaxValue)) best = r;
            }
            return best;
        }

        static readonly Regex MsRegex = new Regex(@"[=<](\d+)\s*ms", RegexOptions.Compiled);

        /// <summary>
        /// Usa o ping.exe do Windows porque ele permite escolher a placa de origem (-S),
        /// o que testa cada conexão separadamente mesmo com cabo e Wi-Fi ligados juntos.
        /// </summary>
        static PingResult PingOnce(string sourceIp, string target)
        {
            try
            {
                var psi = new ProcessStartInfo("ping.exe", $"-n 1 -w 1000 -S {sourceIp} {target}")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                };
                using (var p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    if (output.Contains("TTL="))
                    {
                        var m = MsRegex.Match(output);
                        return new PingResult { Ok = true, Ms = m.Success ? int.Parse(m.Groups[1].Value) : (int?)null };
                    }
                }
            }
            catch { }
            return default(PingResult);
        }
    }
}
