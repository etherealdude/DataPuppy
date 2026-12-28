using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace DataPuppy
{
    /// <summary>
    /// A scheduled task starts DataPuppy at sign-in without a permission prompt. Because that copy runs as
    /// administrator, it is kept in Program Files, where other programs can't swap it for something else.
    /// </summary>
    static class Autostart
    {
        const string TaskName = "Wilderness Digital DataPuppy";
        static string Installed
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Wilderness Digital", "DataPuppy", "DataPuppy.exe"); }
        }

        static int Tasks(string args)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; }
        }

        public static bool Enabled { get { return Tasks("/query /tn \"" + TaskName + "\"") == 0; } }

        public static void Disable()
        {
            if (Tasks("/delete /f /tn \"" + TaskName + "\"") != 0) throw new InvalidOperationException("Windows couldn't remove the startup task.");
        }

        public static void Enable()
        {
            if (!string.Equals(Application.ExecutablePath, Installed, StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Installed));
                File.Copy(Application.ExecutablePath, Installed, true);
            }
            string sid = SecurityElement.Escape(WindowsIdentity.GetCurrent().User.Value);
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + sid + "</UserId></LogonTrigger></Triggers>" +
                "<Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId><LogonType>InteractiveToken</LogonType>" +
                "<RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>" +
                "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Enabled>true</Enabled></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(Installed) + "</Command>" +
                "<Arguments>--tray</Arguments></Exec></Actions></Task>";
            string tmp = Path.Combine(Path.GetDirectoryName(Installed), "task.xml");
            File.WriteAllText(tmp, xml, Encoding.Unicode);
            try
            {
                if (Tasks("/create /f /tn \"" + TaskName + "\" /xml \"" + tmp + "\"") != 0)
                    throw new InvalidOperationException("Windows couldn't create the startup task.");
            }
            finally { File.Delete(tmp); }
        }
    }
}
