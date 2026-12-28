using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("DataPuppy")]
[assembly: AssemblyDescription("Shows which apps use your internet data, and lets you switch them off")]
[assembly: AssemblyCompany("Wilderness Digital")]
[assembly: AssemblyProduct("DataPuppy")]
[assembly: AssemblyVersion("1.4.1.0")]
[assembly: AssemblyFileVersion("1.4.1.0")]

namespace DataPuppy
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        public static bool Demo;
        public static bool OnWindows { get { return Environment.OSVersion.Platform == PlatformID.Win32NT; } }

        static bool IsAdmin()
        {
            using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
                return new System.Security.Principal.WindowsPrincipal(id)
                    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }

        [STAThread]
        static void Main(string[] args)
        {
            Demo = Array.IndexOf(args, "--demo") >= 0;
            bool tray = Array.IndexOf(args, "--tray") >= 0;

            // Reading per-app traffic and changing the firewall both need administrator rights.
            if (!Demo && !IsAdmin())
            {
                try
                {
                    var psi = new ProcessStartInfo(Application.ExecutablePath, string.Join(" ", args));
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    Process.Start(psi);
                }
                catch (System.ComponentModel.Win32Exception) { /* user said no */ }
                return;
            }

            if (OnWindows) SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (Demo) { Application.Run(new MainForm(false, null)); return; }

            bool first;
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "WildernessDigital.DataPuppy.Show", out first))
            {
                if (!first) { show.Set(); return; }   // already running: bring that window up
                Application.Run(new MainForm(tray, show));
            }
        }
    }
}
