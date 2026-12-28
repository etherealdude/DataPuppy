using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace DataPuppy
{
    /// <summary>
    /// BITS downloads on behalf of other accounts, so a firewall rule for the service can miss its traffic.
    /// Switching it off therefore also stops the service and keeps Windows from starting it. The original
    /// start setting is kept in the registry, so switching it on again puts everything back.
    /// </summary>
    static class ServiceHold
    {
        const string Saved = @"SOFTWARE\Wilderness Digital\DataPuppy\HeldServices";
        static readonly HashSet<string> Needed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "BITS" };

        public static bool Applies(AppEntry a) { return a.Services.Length == 1 && Needed.Contains(a.Services[0]); }

        static int Sc(string args)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; }
        }

        /// <summary>Turns the registry's start number into the word sc.exe wants.</summary>
        internal static string StartWord(int start, bool delayed)
        {
            return start == 2 ? (delayed ? "delayed-auto" : "auto") : start == 4 ? "disabled" : "demand";
        }

        static string CurrentStart(string service)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service))
            {
                if (k == null) return null;
                return StartWord(Convert.ToInt32(k.GetValue("Start", 3)), Convert.ToInt32(k.GetValue("DelayedAutostart", 0)) != 0);
            }
        }

        public static bool IsHeld(string service)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Saved))
                return k != null && k.GetValue(service) != null && CurrentStart(service) == "disabled";
        }

        public static void Hold(string service)
        {
            string now = CurrentStart(service);
            if (now == null) return;
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(Saved))
                // Already disabled by hand: go back to Windows' usual on-demand start later.
                if (now != "disabled" || k.GetValue(service) == null) k.SetValue(service, now == "disabled" ? "demand" : now);
            if (Sc("config " + service + " start= disabled") != 0) throw new InvalidOperationException("Windows wouldn't switch off the " + service + " service.");
            int rc = Sc("stop " + service);
            if (rc != 0 && rc != 1062 && rc != 1061) throw new InvalidOperationException("Windows wouldn't stop the " + service + " service (code " + rc + ").");
        }

        public static void Release(string service)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Saved, true))
            {
                string was = k == null ? null : k.GetValue(service) as string;
                if (was == null) return;
                if (Sc("config " + service + " start= " + was) != 0) throw new InvalidOperationException("Windows wouldn't switch the " + service + " service back on.");
                k.DeleteValue(service, false);
            }
        }

        public static void ReleaseAll()
        {
            string[] names;
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Saved)) names = k == null ? new string[0] : k.GetValueNames();
            foreach (string s in names) Release(s);
        }
    }
}
