using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MonitorInternet
{
    /// <summary>"Iniciar com o Windows" pela chave Run do usuário (não precisa de administrador).</summary>
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "MonitorInternet";

        static string Command => "\"" + Application.ExecutablePath + "\"";

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    var v = k?.GetValue(ValueName) as string;
                    return v != null && string.Equals(v.Trim(), Command, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        public static void Set(bool enabled)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) k.SetValue(ValueName, Command);
                else k.DeleteValue(ValueName, false);
            }
        }
    }
}
