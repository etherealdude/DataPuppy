using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace DataPuppy
{
    /// <summary>Finds and closes every running copy of an app, including the ones without a window.</summary>
    static class Closer
    {
        /// <summary>Services have their own switch, and closing parts of Windows could bring the PC down.</summary>
        public static bool Allowed(AppEntry a, string windowsFolder, string self)
        {
            if (a.Locked || a.Services.Length > 0) return false;
            string[] paths;
            lock (a.Paths) paths = a.Paths.ToArray();
            return paths.Length > 0 && paths.All(p =>
                !p.StartsWith(windowsFolder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(p, self, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>How many copies of each app are running, by app key.</summary>
        public static Dictionary<string, int> CountAll()
        {
            var count = new Dictionary<string, int>();
            foreach (Process p in Process.GetProcesses())
                using (p)
                {
                    string path = AppResolver.PathOf(p.Id);
                    if (path == null) continue;
                    string key = AppResolver.Family(path);
                    int n; count.TryGetValue(key, out n);
                    count[key] = n + 1;
                }
            return count;
        }

        static List<Process> Find(string key)
        {
            var found = new List<Process>();
            foreach (Process p in Process.GetProcesses())
            {
                string path = AppResolver.PathOf(p.Id);
                if (path != null && AppResolver.Family(path) == key) found.Add(p); else p.Dispose();
            }
            return found;
        }

        static bool HasWindow(Process p)
        {
            try { p.Refresh(); return !p.HasExited && p.MainWindowHandle != IntPtr.Zero; }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        /// <summary>
        /// Asks politely first. If a window is still open after that, it may be asking to save something,
        /// so mayForce decides. Returns how many copies are left. Run this off the window's thread.
        /// </summary>
        public static int CloseAll(string key, Func<bool> mayForce)
        {
            List<Process> all = Find(key);
            try
            {
                bool asked = false;
                foreach (Process p in all) if (HasWindow(p)) { p.CloseMainWindow(); asked = true; }
                for (int i = 0; asked && i < 20 && all.Any(HasWindow); i++) Thread.Sleep(250);
                if (all.Any(HasWindow) && !mayForce()) return all.Count(HasWindow);
            }
            finally { foreach (Process p in all) p.Dispose(); }

            // Look again: some apps start fresh helpers while they are closing.
            for (int round = 0; round < 3; round++)
            {
                List<Process> left = Find(key);
                if (left.Count == 0) return 0;
                foreach (Process p in left)
                    using (p)
                        try { p.Kill(); p.WaitForExit(2000); }
                        catch (InvalidOperationException) { }                       // already gone
                        catch (System.ComponentModel.Win32Exception) { }            // protected, like antivirus
                Thread.Sleep(300);
            }
            List<Process> rest = Find(key);
            foreach (Process p in rest) p.Dispose();
            return rest.Count;
        }
    }
}
