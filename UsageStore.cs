using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DataPuppy
{
    /// <summary>All known apps plus per-day totals, kept in one plain tab-separated file.</summary>
    sealed class UsageStore
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Wilderness Digital", "DataPuppy");
        const int KeepDays = 62;

        readonly object gate = new object();
        readonly Dictionary<string, AppEntry> apps = new Dictionary<string, AppEntry>();
        readonly Dictionary<string, Dictionary<string, long[]>> days = new Dictionary<string, Dictionary<string, long[]>>();
        readonly string file;

        public int AlertMegabytes = 100;
        public double BundlePrice, BundleGb, PowerPrice = 3;     // rand, GB, rand per kWh
        public bool HasCost { get { return BundlePrice > 0 && BundleGb > 0; } }

        public UsageStore(string path)
        {
            file = path;
            if (file != null && !File.Exists(file))
            {
                string old = file.Replace("DataPuppy", "DataHound");   // carry over history from the app's first name
                if (old != file && File.Exists(old)) { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.Copy(old, file); }
            }
            Load();
        }

        public static string Day(DateTime d) { return d.ToString("yyyyMMdd", CultureInfo.InvariantCulture); }

        public AppEntry GetOrAdd(string key, Func<AppEntry> make)
        {
            lock (gate)
            {
                AppEntry a;
                if (!apps.TryGetValue(key, out a)) apps[key] = a = make();
                return a;
            }
        }

        public AppEntry[] All() { lock (gate) return apps.Values.ToArray(); }

        public void AddToDay(string day, string key, long down, long up)
        {
            if (down == 0 && up == 0) return;
            lock (gate)
            {
                Dictionary<string, long[]> d; long[] t;
                if (!days.TryGetValue(day, out d)) days[day] = d = new Dictionary<string, long[]>();
                if (!d.TryGetValue(key, out t)) d[key] = t = new long[2];
                t[0] += down; t[1] += up;
            }
        }

        /// <summary>Totals per app for today and the days before it.</summary>
        public Dictionary<string, long[]> Totals(int dayCount, DateTime today)
        {
            var r = new Dictionary<string, long[]>();
            lock (gate)
                for (int i = 0; i < dayCount; i++)
                {
                    Dictionary<string, long[]> d;
                    if (!days.TryGetValue(Day(today.AddDays(-i)), out d)) continue;
                    foreach (var kv in d)
                    {
                        long[] t;
                        if (!r.TryGetValue(kv.Key, out t)) r[kv.Key] = t = new long[2];
                        t[0] += kv.Value[0]; t[1] += kv.Value[1];
                    }
                }
            return r;
        }

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        void Load()
        {
            if (file == null || !File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] f = line.Split('\t');
                long a, b;
                if (f[0] == "S" && f.Length == 3 && f[1] == "alert") int.TryParse(f[2], out AlertMegabytes);
                else if (f[0] == "S" && f.Length == 3)
                {
                    double v;
                    if (!Cost.TryRead(f[2], out v)) continue;
                    if (f[1] == "price") BundlePrice = v; else if (f[1] == "gb") BundleGb = v; else if (f[1] == "kwh") PowerPrice = v;
                }
                else if (f[0] == "A" && f.Length >= 7)
                {
                    var app = new AppEntry { Key = f[1], Name = f[2], Info = f[3], Locked = f[4] == "1", Unwanted = f.Length > 7 && f[7] == "1",
                        SwitchedOff = f.Length > 8 && f[8] != "" ? f[8] == "1" : (bool?)null };
                    foreach (string p in f[5].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) app.Paths.Add(p);
                    app.Services = f[6].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    apps[app.Key] = app;
                }
                else if (f[0] == "D" && f.Length == 5 && f[1].Length == 8
                    && long.TryParse(f[3], out a) && long.TryParse(f[4], out b)) AddToDay(f[1], f[2], a, b);
            }
        }

        public void Save()
        {
            if (file == null) return;
            var sb = new StringBuilder();
            sb.Append("S\talert\t").Append(AlertMegabytes).Append('\n');
            sb.Append("S\tprice\t").Append(BundlePrice.ToString("0.####", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("S\tgb\t").Append(BundleGb.ToString("0.####", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("S\tkwh\t").Append(PowerPrice.ToString("0.####", CultureInfo.InvariantCulture)).Append('\n');
            lock (gate)
            {
                string oldest = Day(DateTime.Today.AddDays(-KeepDays));
                foreach (string d in days.Keys.Where(k => string.CompareOrdinal(k, oldest) < 0).ToArray()) days.Remove(d);
                foreach (AppEntry a in apps.Values)
                {
                    string[] paths;
                    lock (a.Paths) paths = a.Paths.ToArray();
                    sb.Append(string.Join("\t", new[] { "A", a.Key, Clean(a.Name), Clean(a.Info), a.Locked ? "1" : "0",
                        string.Join("|", paths), string.Join(",", a.Services), a.Unwanted ? "1" : "0",
                        a.SwitchedOff.HasValue ? (a.SwitchedOff.Value ? "1" : "0") : "" })).Append('\n');
                }
                foreach (var d in days) foreach (var t in d.Value)
                    sb.Append("D\t").Append(d.Key).Append('\t').Append(t.Key).Append('\t')
                      .Append(t.Value[0]).Append('\t').Append(t.Value[1]).Append('\n');
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + ".new";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(tmp, file, file + ".bak"); else File.Move(tmp, file);
        }
    }
}
