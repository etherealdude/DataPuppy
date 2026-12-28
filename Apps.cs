using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DataPuppy
{
    /// <summary>One line in the list: a program, or a Windows service hosted by svchost.</summary>
    sealed class AppEntry
    {
        public string Key, Name, Info;
        public HashSet<string> Paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string[] Services = new string[0];
        public bool Locked;                 // cannot be switched off without breaking the connection

        // written by the trace thread, drained once a second
        public long PendingDown, PendingUp;

        public long RateDown, RateUp, SessionDown, SessionUp;
        public readonly long[] History = new long[60], HistoryUp = new long[60];   // bytes per second in and out, oldest first
        public readonly long[] Window = new long[60];       // 10-second buckets, for the greedy alert
        public DateTime LastAlert = DateTime.MinValue, LastFollow = DateTime.MinValue;

        public bool? Online;                // null until the firewall has been read
        public string BlockedBy;            // name of somebody else's blocking rule
        public bool Unwanted;               // the user says: I didn't ask for this
        public bool? SwitchedOff;           // what the user chose; null if they never touched the switch
        public DateTime LastSwitch = DateTime.MinValue;

        /// <summary>The user switched this off, but its rule has gone: a firewall reset, a restore, another program.</summary>
        public bool NeedsRestore(bool firewallOn, bool hasOwnBlock, DateTime now)
        {
            return SwitchedOff == true && firewallOn && !hasOwnBlock && Online == true && !Busy && !Locked
                && (now - LastSwitch).TotalSeconds > 60;      // no tug of war if something keeps removing it
        }

        public bool Busy;
        public int Running;                 // copies open right now
        public bool CanClose, Closing;
        public DateTime OffSince = DateTime.MaxValue, LastLeak = DateTime.MinValue;

        /// <summary>Switched off for a while, yet still using data: the block isn't holding.</summary>
        public bool Leaking(DateTime now) { return Online == false && !Busy && (now - OffSince).TotalSeconds > 20 && Recent(10) > 20000; }
        public Image Icon; public bool IconTried;

        public string ExeName { get { lock (Paths) return Paths.Count == 0 ? "" : Path.GetFileName(Paths.First()).ToLowerInvariant(); } }
        public bool IsBrowser { get { return Known.Browsers.Contains(ExeName); } }

        public void Second(int bucket, bool newBucket)
        {
            long d = System.Threading.Interlocked.Exchange(ref PendingDown, 0);
            long u = System.Threading.Interlocked.Exchange(ref PendingUp, 0);
            RateDown = d; RateUp = u; SessionDown += d; SessionUp += u;
            Array.Copy(History, 1, History, 0, History.Length - 1);
            History[History.Length - 1] = d;
            Array.Copy(HistoryUp, 1, HistoryUp, 0, HistoryUp.Length - 1);
            HistoryUp[HistoryUp.Length - 1] = u;
            if (Online != false) OffSince = DateTime.MaxValue; else if (OffSince == DateTime.MaxValue) OffSince = DateTime.Now;
            if (newBucket) Window[bucket] = 0;
            Window[bucket] += d + u;
        }

        public long Recent(int seconds)
        {
            long t = 0;
            for (int i = History.Length - seconds; i < History.Length; i++) t += History[i] + HistoryUp[i];
            return t;
        }
    }

    static class Known
    {
        public static readonly HashSet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe",
            "duckduckgo.exe", "tor.exe", "iexplore.exe", "chromium.exe", "waterfox.exe", "librewolf.exe" };

        // Without these the PC cannot get an address or look up site names.
        public static readonly HashSet<string> Essential = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Dnscache", "Dhcp", "nsi", "NlaSvc", "netprofm", "WlanSvc", "BFE", "mpssvc", "WwanSvc" };

        // Switching these off stops security fixes, so DataPuppy asks first.
        public static readonly HashSet<string> Security = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "wuauserv", "UsoSvc", "BITS", "WinDefend", "msmpeng.exe", "mpcmdrun.exe", "CryptSvc" };

        public static readonly Dictionary<string, string> Info = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "wuauserv", "Windows Update: finds and downloads updates" },
            { "UsoSvc", "Schedules Windows updates" },
            { "BITS", "Background downloads, mostly for updates" },
            { "DoSvc", "Delivery Optimization: downloads updates, and can upload them to other PCs" },
            { "DiagTrack", "Windows telemetry sent to Microsoft" },
            { "Dnscache", "Looks up website addresses. Needed to get online" },
            { "Dhcp", "Gets your network address. Needed to get online" },
            { "CryptSvc", "Checks security certificates" },
            { "W32Time", "Keeps the clock right" },
            { "WpnService", "Push notifications" },
            { "InstallService", "Microsoft Store installs and updates" },
            { "ClipSVC", "Microsoft Store licences" },
            { "LicenseManager", "Microsoft Store licences" },
            { "iphlpsvc", "IPv6 helper" },
            { "SSDPSRV", "Looks for devices on your network" },
            { "lfsvc", "Location" },
            { "wlidsvc", "Microsoft account sign-in" },
            { "onedrive.exe", "Syncs your files to Microsoft's cloud" },
            { "onedrivestandaloneupdater.exe", "OneDrive updates" },
            { "msmpeng.exe", "Windows Defender antivirus" },
            { "msedgewebview2.exe", "Web pages shown inside other apps" },
            { "microsoftedgeupdate.exe", "Microsoft Edge updates" },
            { "googleupdate.exe", "Google Chrome updates" },
            { "updater.exe", "Downloads updates for another program" },
            { "compattelrunner.exe", "Windows compatibility telemetry" },
            { "backgroundtaskhost.exe", "Store apps working in the background" },
            { "backgroundtransferhost.exe", "Store apps downloading in the background" },
            { "searchapp.exe", "Start menu web search" },
            { "searchhost.exe", "Start menu web search" },
            { "claude.exe", "Claude desktop app" } };
    }

    /// <summary>Turns a process id into an AppEntry. Used only from the trace thread.</summary>
    sealed class AppResolver
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder name, ref int size);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenSCManagerW(string machine, string db, uint access);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool EnumServicesStatusExW(IntPtr scm, int level, uint type, uint state, IntPtr buf,
            int size, out int needed, out int count, ref int resume, string group);

        sealed class Cached { public AppEntry App; public DateTime At; }
        sealed class Svc { public string Name, Display; }

        readonly Dictionary<int, Cached> pids = new Dictionary<int, Cached>();
        Dictionary<int, List<Svc>> services = new Dictionary<int, List<Svc>>();
        DateTime servicesAt = DateTime.MinValue;
        readonly UsageStore store;

        public AppResolver(UsageStore s) { store = s; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern int QueryDosDeviceW(string drive, StringBuilder target, int size);

        readonly Dictionary<int, string> started = new Dictionary<int, string>();
        Dictionary<string, string> drives;

        /// <summary>Remembers a program's path as it starts, for when it has closed before its traffic is counted.</summary>
        public void Started(int pid, string devicePath)
        {
            pids.Remove(pid);                       // the id may have belonged to another program before
            if (started.Count > 5000) started.Clear();
            string path = ToDrivePath(devicePath, drives ?? (drives = ReadDrives()));
            if (path == null) path = ToDrivePath(devicePath, drives = ReadDrives());   // a drive was plugged in
            if (path != null) started[pid] = path; else started.Remove(pid);
        }

        internal static string ToDrivePath(string devicePath, Dictionary<string, string> map)
        {
            const string net = @"\Device\Mup\";
            if (devicePath.StartsWith(net, StringComparison.OrdinalIgnoreCase)) return @"\\" + devicePath.Substring(net.Length);
            foreach (var d in map)
                if (devicePath.StartsWith(d.Key + "\\", StringComparison.OrdinalIgnoreCase)) return d.Value + devicePath.Substring(d.Key.Length);
            return null;
        }

        static Dictionary<string, string> ReadDrives()
        {
            var map = new Dictionary<string, string>();
            foreach (string d in Environment.GetLogicalDrives())
            {
                var sb = new StringBuilder(1024);
                string letter = d.Substring(0, 2);
                if (QueryDosDeviceW(letter, sb, sb.Capacity) != 0) map[sb.ToString()] = letter;
            }
            return map;
        }

        public AppEntry Resolve(int pid)
        {
            Cached c;
            DateTime now = DateTime.UtcNow;
            if (pids.TryGetValue(pid, out c) && (now - c.At).TotalSeconds < 10) return c.App;   // ids get reused
            AppEntry app = Lookup(pid);
            if (app == null)
                app = c != null ? c.App : store.GetOrAdd("unknown", delegate {
                    return new AppEntry { Key = "unknown", Name = "Already closed", Info = "Programs that closed before they could be identified", Locked = true };
                });
            if (pids.Count > 2000) pids.Clear();
            pids[pid] = new Cached { App = app, At = now };
            return app;
        }

        AppEntry Lookup(int pid)
        {
            if (pid == 0 || pid == 4)
                return store.GetOrAdd("system", delegate {
                    return new AppEntry { Key = "system", Name = "Windows core", Info = "The system itself: drivers and file sharing", Locked = true };
                });
            string path = PathOf(pid);
            if (path == null && !started.TryGetValue(pid, out path)) return null;

            if (string.Equals(Path.GetFileName(path), "svchost.exe", StringComparison.OrdinalIgnoreCase))
            {
                List<Svc> list = ServicesOf(pid);
                if (list != null)
                {
                    string[] names = list.Select(s => s.Name).OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray();
                    // Per-user services get a new suffix at each sign-in (WpnUserService_3f2a1), so leave it out of the key.
                    string[] plain = names.Select(n => Regex.Replace(n, "_[0-9a-f]{4,}$", "")).ToArray();
                    string key = "svc;" + string.Join(",", plain).ToLowerInvariant();
                    AppEntry entry = store.GetOrAdd(key, delegate {
                        var a = new AppEntry { Key = key, Services = names };
                        a.Paths.Add(path);
                        a.Name = list.Count == 1 ? list[0].Display : string.Join(" + ", list.Select(s => s.Display).Take(3).ToArray());
                        string info;
                        a.Info = Known.Info.TryGetValue(plain[0], out info) && plain.Length == 1
                            ? info : "Windows service: " + string.Join(", ", plain);
                        a.Locked = plain.Any(n => Known.Essential.Contains(n));
                        return a;
                    });
                    entry.Services = names;
                    return entry;
                }
            }
            return FromPath(store, path);
        }

        internal static AppEntry FromPath(UsageStore store, string path)
        {
            string key = Family(path);
            AppEntry app = store.GetOrAdd(key, delegate {
                string exe = Path.GetFileName(path), desc = null, info;
                try { desc = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
                var a = new AppEntry { Key = key };
                a.Name = string.IsNullOrWhiteSpace(desc) ? Path.GetFileNameWithoutExtension(path) : desc.Trim();
                a.Info = Known.Info.TryGetValue(exe, out info) ? exe + "  -  " + info : path;
                a.Locked = exe.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase);
                return a;
            });
            lock (app.Paths) app.Paths.Add(path);
            return app;
        }

        /// <summary>Same key for every version of an app, so history and switches survive updates.</summary>
        internal static string Family(string path)
        {
            return Regex.Replace(path.ToLowerInvariant(), @"\d+(\.\d+)+", "*").Replace('|', '_').Replace('\t', ' ');
        }

        internal static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(2048);
                int n = sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        List<Svc> ServicesOf(int pid)
        {
            if ((DateTime.UtcNow - servicesAt).TotalSeconds > 5) { services = ReadServices(); servicesAt = DateTime.UtcNow; }
            List<Svc> l;
            return services.TryGetValue(pid, out l) ? l : null;
        }

        static Dictionary<int, List<Svc>> ReadServices()
        {
            var map = new Dictionary<int, List<Svc>>();
            IntPtr scm = OpenSCManagerW(null, null, 4);   // SC_MANAGER_ENUMERATE_SERVICE
            if (scm == IntPtr.Zero) return map;
            IntPtr buf = Marshal.AllocHGlobal(262144);
            try
            {
                int needed, count, resume = 0;
                bool done;
                do
                {
                    done = EnumServicesStatusExW(scm, 0, 0x30, 1, buf, 262144, out needed, out count, ref resume, null);
                    if (!done && Marshal.GetLastWin32Error() != 234) break;   // ERROR_MORE_DATA
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr e = new IntPtr(buf.ToInt64() + i * 56L);       // sizeof ENUM_SERVICE_STATUS_PROCESSW, x64
                        int pid = Marshal.ReadInt32(e, 44);
                        List<Svc> l;
                        if (!map.TryGetValue(pid, out l)) map[pid] = l = new List<Svc>();
                        l.Add(new Svc {
                            Name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, 0)),
                            Display = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, 8)) });
                    }
                } while (!done);
            }
            finally { Marshal.FreeHGlobal(buf); CloseServiceHandle(scm); }
            return map;
        }
    }
}
