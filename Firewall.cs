using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace DataPuppy
{
    /// <summary>
    /// Switches apps on and off with ordinary Windows Firewall rules, all in the group "DataPuppy".
    /// The rules stay in force when DataPuppy is closed. Everything runs on one worker thread.
    /// </summary>
    sealed class Firewall
    {
        const string Group = "DataPuppy", OldGroup = "DataHound";   // the app's first name
        const int In = 1, Out = 2, Block = 0, Allow = 1, AnyProtocol = 256;

        internal sealed class Rule
        {
            public string Name, Path, Service, OwnKey;
            public bool IsBlock;
        }

        internal sealed class Snapshot
        {
            public bool FirewallOn = true, DefaultBlock;
            public List<Rule> Rules = new List<Rule>();
        }

        readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
        /// <summary>Raised on the worker thread after every read.</summary>
        public Action<Snapshot> Read;
        public Action<string> Failed;

        public Firewall()
        {
            var t = new Thread(delegate() {
                foreach (Action a in work.GetConsumingEnumerable())
                    try { a(); }
                    catch (Exception ex)
                    {
                        var tie = ex as TargetInvocationException;
                        if (Failed != null) Failed((tie != null && tie.InnerException != null ? tie.InnerException : ex).Message);
                    }
            });
            t.IsBackground = true;
            t.Start();
        }

        static object Get(object o, string name, params object[] args)
        { return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, args); }
        static void Set(object o, string name, object value)
        { o.GetType().InvokeMember(name, BindingFlags.SetProperty, null, o, new[] { value }); }
        static void Call(object o, string name, params object[] args)
        { o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, args); }
        static object Create(string id) { return Activator.CreateInstance(Type.GetTypeFromProgID(id, true)); }

        static bool Any(object v) { string s = v as string; return string.IsNullOrEmpty(s) || s == "*"; }

        static bool Ours(object rule) { string g = Get(rule, "Grouping") as string; return g == Group || g == OldGroup; }

        static Snapshot ReadNow()
        {
            object policy = Create("HNetCfg.FwPolicy2");
            int current = Convert.ToInt32(Get(policy, "CurrentProfileTypes"));
            var snap = new Snapshot { FirewallOn = false };
            foreach (int p in new[] { 1, 2, 4 })
            {
                if ((current & p) == 0) continue;
                if (Convert.ToBoolean(Get(policy, "FirewallEnabled", p))) snap.FirewallOn = true;
                if (Convert.ToInt32(Get(policy, "DefaultOutboundAction", p)) == Block) snap.DefaultBlock = true;
            }
            foreach (object r in (IEnumerable)Get(policy, "Rules"))
            {
                if (Convert.ToInt32(Get(r, "Direction")) != Out || !Convert.ToBoolean(Get(r, "Enabled"))) continue;
                string app = Get(r, "ApplicationName") as string;
                if (string.IsNullOrEmpty(app)) continue;
                if ((Convert.ToInt32(Get(r, "Profiles")) & current) == 0) continue;
                // Only rules that cover all of an app's traffic say whether the app is on or off.
                if (Convert.ToInt32(Get(r, "Protocol")) != AnyProtocol || !Any(Get(r, "RemoteAddresses"))) continue;
                string svc = Get(r, "serviceName") as string, desc = Get(r, "Description") as string;
                bool own = Ours(r);
                snap.Rules.Add(new Rule {
                    Name = Get(r, "Name") as string,
                    Path = Environment.ExpandEnvironmentVariables(app),
                    Service = Any(svc) ? "" : svc,
                    IsBlock = Convert.ToInt32(Get(r, "Action")) == Block,
                    OwnKey = own && desc != null && desc.StartsWith("key=") ? desc.Substring(4) : null
                });
            }
            return snap;
        }

        public void Refresh() { work.Add(delegate { Publish(ReadNow()); }); }
        void Publish(Snapshot s) { if (Read != null) Read(s); }

        internal struct Target { public string Path, Service; }

        internal static List<Target> TargetsOf(AppEntry app)
        {
            string[] paths;
            lock (app.Paths) paths = app.Paths.ToArray();
            string[] live = paths.Where(File.Exists).ToArray();    // drop folders of old versions
            if (live.Length == 0) live = paths;
            var list = new List<Target>();
            foreach (string p in live)
                if (app.Services.Length == 0) list.Add(new Target { Path = p, Service = "" });
                else foreach (string s in app.Services) list.Add(new Target { Path = p, Service = s });
            return list;
        }

        static bool Matches(Rule r, Target t)
        {
            return string.Equals(r.Path, t.Path, StringComparison.OrdinalIgnoreCase)
                && (r.Service == "" || string.Equals(r.Service, t.Service, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Works out what the firewall currently does with an app. A block always beats an allow.</summary>
        internal static bool IsOnline(Snapshot s, AppEntry app, out string foreignBlock)
        {
            foreignBlock = null;
            if (!s.FirewallOn) return true;
            bool anyOnline = false;
            foreach (Target t in TargetsOf(app))
            {
                Rule block = s.Rules.FirstOrDefault(r => r.IsBlock && Matches(r, t));
                if (block != null) { if (block.OwnKey == null) foreignBlock = block.Name; continue; }
                if (!s.DefaultBlock || s.Rules.Any(r => !r.IsBlock && Matches(r, t))) anyOnline = true;
            }
            return anyOnline;
        }

        static string RuleName(AppEntry app, Target t, int dir)
        {
            uint h = 2166136261;                                  // FNV-1a keeps names unique per path and service
            foreach (char c in (t.Path + ";" + t.Service).ToLowerInvariant()) h = unchecked((h ^ c) * 16777619);
            string what = t.Service != "" ? t.Service : Path.GetFileName(t.Path);
            return "DataPuppy - " + what + (dir == Out ? " out " : " in ") + h.ToString("x8");
        }

        static void RemoveOwn(object rules, AppEntry app)
        {
            foreach (string name in OwnNames(rules, app.Key)) Call(rules, "Remove", name);
        }

        static List<string> OwnNames(object rules, string key)
        {
            var names = new List<string>();
            foreach (object r in (IEnumerable)rules)
                if (Ours(r) && (key == null || Get(r, "Description") as string == "key=" + key))
                    names.Add((string)Get(r, "Name"));
            return names;
        }

        static void Add(object rules, AppEntry app, Target t, int dir, int action)
        {
            object r = Create("HNetCfg.FWRule");
            Set(r, "Name", RuleName(app, t, dir));
            Set(r, "Description", "key=" + app.Key);
            Set(r, "ApplicationName", t.Path);
            if (t.Service != "") Set(r, "serviceName", t.Service);
            Set(r, "Direction", dir);
            Set(r, "Action", action);
            Set(r, "Profiles", 0x7FFFFFFF);
            Set(r, "Grouping", Group);
            Set(r, "Enabled", true);
            Call(rules, "Add", r);
        }

        public void SetOnline(AppEntry app, bool online)
        {
            work.Add(delegate
            {
                try
                {
                    object rules = Get(Create("HNetCfg.FwPolicy2"), "Rules");
                    RemoveOwn(rules, app);
                    if (online && ServiceHold.Applies(app)) ServiceHold.Release(app.Services[0]);
                    if (!online)
                        foreach (Target t in TargetsOf(app)) { Add(rules, app, t, Out, Block); Add(rules, app, t, In, Block); }
                    else if (ReadNow().DefaultBlock)      // e.g. the browsers-only script is on
                        foreach (Target t in TargetsOf(app)) Add(rules, app, t, Out, Allow);
                    if (!online && ServiceHold.Applies(app)) ServiceHold.Hold(app.Services[0]);
                }
                finally { app.Busy = false; Publish(ReadNow()); }
            });
        }

        /// <summary>An app updated into a new folder: give the new copy the same rule as the old one.</summary>
        public void FollowUpdate(AppEntry app, bool block)
        {
            work.Add(delegate
            {
                object rules = Get(Create("HNetCfg.FwPolicy2"), "Rules");
                RemoveOwn(rules, app);
                foreach (Target t in TargetsOf(app))
                {
                    Add(rules, app, t, Out, block ? Block : Allow);
                    if (block) Add(rules, app, t, In, Block);
                }
                Publish(ReadNow());
            });
        }

        /// <summary>Makes sure a service that is switched off really is stopped, also after an update to DataPuppy.</summary>
        public void EnsureHeld(string service) { work.Add(delegate { if (!ServiceHold.IsHeld(service)) ServiceHold.Hold(service); }); }

        public void RemoveAll()
        {
            work.Add(delegate
            {
                object rules = Get(Create("HNetCfg.FwPolicy2"), "Rules");
                foreach (string name in OwnNames(rules, null)) Call(rules, "Remove", name);
                ServiceHold.ReleaseAll();
                Publish(ReadNow());
            });
        }
    }
}
