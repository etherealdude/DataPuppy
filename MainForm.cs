using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace DataPuppy
{
    sealed class MainForm : Form
    {
        readonly float k;
        readonly UsageStore store;
        readonly NetTrace trace = new NetTrace();
        readonly Firewall firewall;
        readonly AppList list;
        readonly Panel header, tools;
        readonly TextBox search;
        readonly Label status;
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly ToolStripMenuItem startup, alerts;
        readonly List<Button> tabs = new List<Button>();
        static readonly string[] Periods = { "Right now", "Today", "7 days", "30 days" };
        static readonly int[] PeriodDays = { 0, 1, 7, 30 };

        int period = 1, seconds;
        long totalPeriod, unwantedPeriod, rateDown, rateUp;
        bool exiting, hiddenOnce, startHidden;
        string problem, fwWarning;
        Bitmap backdrop, logo;
        List<string> order = new List<string>();
        string alertKey;
        Random demo = new Random(3);

        public MainForm(bool toTray, EventWaitHandle show)
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = Math.Max(1f, g.DpiX / 96f);
            startHidden = toTray;
            Text = "DataPuppy - Wilderness Digital";
            BackColor = Brand.Night; ForeColor = Brand.Text;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min((int)(1000 * k), work.Width - 40), Math.Min((int)(720 * k), work.Height - 80));
            MinimumSize = new Size((int)(720 * k), (int)(480 * k));
            Icon = Icon.FromHandle(Brand.AppIcon(32).GetHicon());
            KeyPreview = true;

            string loadError = null;
            try { store = new UsageStore(Program.Demo ? null : Path.Combine(UsageStore.Folder, "usage.tsv")); }
            catch (Exception ex) { store = new UsageStore(null); loadError = "Couldn't read past usage, so nothing will be saved: " + ex.Message; }

            list = new AppList(k) { Dock = DockStyle.Fill, TabIndex = 0 };
            list.EmptyText = "Listening... apps appear here as soon as they use the internet.";
            list.Toggle += OnToggle;
            list.CloseApp += OnCloseApp;
            list.Mark += delegate(AppEntry a) { a.Unwanted = !a.Unwanted; Save(); Render(); };

            tools = new Panel { Dock = DockStyle.Top, Height = (int)(48 * k), BackColor = Brand.Night };
            int x = (int)(8 * k);
            var font = new Font(Brand.Sans, 13 * k, FontStyle.Bold, GraphicsUnit.Pixel);
            for (int i = 0; i < Periods.Length; i++)
            {
                int n = i;
                Button b = Flat(Periods[i], font, x, (int)(90 * k));
                b.Click += delegate { period = n; StyleTabs(); order.Clear(); Render(); };
                tabs.Add(b); tools.Controls.Add(b);
                x += b.Width + (int)(4 * k);
            }
            var menuButton = Flat("Menu", font, 0, (int)(70 * k));
            menuButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            search = new TextBox { Width = (int)(190 * k), Font = new Font(Brand.Sans, 14 * k, GraphicsUnit.Pixel),
                BackColor = Brand.Row, ForeColor = Brand.Text, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Find an app" };
            var find = new Label { Text = "Find:", AutoSize = true, Font = font, ForeColor = Brand.Soft };
            search.TextChanged += delegate { order.Clear(); Render(); };
            tools.Controls.Add(search); tools.Controls.Add(find); tools.Controls.Add(menuButton);
            tools.Resize += delegate {
                menuButton.Left = tools.Width - menuButton.Width - (int)(8 * k);
                search.Left = menuButton.Left - search.Width - (int)(12 * k); search.Top = (tools.Height - search.Height) / 2;
                find.Left = search.Left - find.Width - (int)(4 * k); find.Top = (tools.Height - find.Height) / 2;
            };

            header = new BufferedPanel { Dock = DockStyle.Top, Height = (int)(168 * k) };
            header.Paint += PaintHeader;
            header.Resize += delegate { if (backdrop != null) backdrop.Dispose(); backdrop = null; header.Invalidate(); };

            status = new Label { Dock = DockStyle.Bottom, Height = (int)(30 * k), Padding = new Padding((int)(10 * k), 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft, Font = new Font(Brand.Sans, 12 * k, GraphicsUnit.Pixel), ForeColor = Brand.Soft, AutoEllipsis = true };

            Controls.Add(list); Controls.Add(tools); Controls.Add(header); Controls.Add(status);

            var menu = new ContextMenuStrip();
            menu.Items.Add("Open DataPuppy", null, delegate { ShowUp(); });
            menu.Items.Add(new ToolStripSeparator());
            startup = new ToolStripMenuItem("Start with Windows", null, OnStartup);
            menu.Items.Add(startup);
            alerts = new ToolStripMenuItem("Tell me when an app gets greedy");
            foreach (int mb in new[] { 0, 25, 50, 100, 250, 500 })
            {
                int v = mb;
                var item = new ToolStripMenuItem(mb == 0 ? "Never" : "Over " + mb + " MB in 10 minutes", null, delegate { store.AlertMegabytes = v; Save(); });
                item.Tag = mb;
                alerts.DropDownItems.Add(item);
            }
            menu.Items.Add(alerts);
            menu.Items.Add("What does my data cost?", null, delegate {
                using (var f = new CostForm(k, store))
                    if (f.ShowDialog(this) == DialogResult.OK)
                    { store.BundlePrice = f.Price; store.BundleGb = f.Gb; store.PowerPrice = f.PerKwh; Save(); Render(); }
            });
            menu.Items.Add("Undo all my switches", null, delegate {
                if (MessageBox.Show(this, "Remove every rule DataPuppy has made?", "DataPuppy", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes && firewall != null)
                {
                    foreach (AppEntry a in store.All()) a.SwitchedOff = false;
                    Save();
                    firewall.RemoveAll();
                }
            });
            if (Brand.HasPage) menu.Items.Add("WildernessDigital on Facebook", null, delegate { Brand.OpenPage(); });
            menu.Items.Add("About DataPuppy", null, delegate { using (var about = new AboutForm(k)) about.ShowDialog(this); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit (stops watching, keeps switches)", null, delegate { exiting = true; Close(); });
            menu.Opening += delegate {
                if (!Program.Demo) try { startup.Checked = Autostart.Enabled; } catch { }
                foreach (ToolStripMenuItem m in alerts.DropDownItems) m.Checked = (int)m.Tag == store.AlertMegabytes;
            };
            menuButton.Click += delegate { menu.Show(menuButton, new Point(0, menuButton.Height)); };

            tray = new NotifyIcon { Icon = Icon.FromHandle(Brand.AppIcon(16).GetHicon()), Text = "DataPuppy", ContextMenuStrip = menu };
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowUp(); };
            tray.BalloonTipClicked += delegate { ShowUp(); if (alertKey != null) { search.Text = ""; period = 1; StyleTabs(); order.Clear(); Render(); list.Select(alertKey); } };

            IntPtr force = Handle;   // so BeginInvoke works while the window is still hidden
            problem = loadError;
            if (Program.Demo) DemoData();
            else
            {
                tray.Visible = true;
                var resolver = new AppResolver(store);
                trace.Traffic = delegate(int pid, long bytes, bool received) {
                    AppEntry a = resolver.Resolve(pid);
                    if (received) Interlocked.Add(ref a.PendingDown, bytes); else Interlocked.Add(ref a.PendingUp, bytes);
                };
                trace.Started = resolver.Started;
                trace.Stopped = delegate(string m) { Ui(delegate { problem = m; }); };
                try { trace.Start(); }
                catch (Exception ex) { problem = "Can't read network traffic: " + ex.Message; }

                firewall = new Firewall();
                firewall.Read = delegate(Firewall.Snapshot s) { Ui(delegate { Apply(s); }); };
                firewall.Failed = delegate(string m) { Ui(delegate {
                    fwWarning = "Firewall problem: " + m; Render(); }); };
                firewall.Refresh();

                var waiter = new Thread(delegate() { while (show.WaitOne()) Ui(ShowUp); });
                waiter.IsBackground = true; waiter.Start();
            }

            StyleTabs();
            timer.Interval = 1000;
            timer.Tick += delegate { Tick(); };
            timer.Start();
            Render();
        }

        sealed class BufferedPanel : Panel { public BufferedPanel() { DoubleBuffered = true; } }

        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }

        Button Flat(string text, Font f, int x, int w)
        {
            var b = new Button { Text = text, Font = f, FlatStyle = FlatStyle.Flat, Location = new Point(x, (int)(8 * k)),
                Size = new Size(w, (int)(32 * k)), BackColor = Brand.Row, ForeColor = Brand.Text };
            b.FlatAppearance.BorderColor = Color.FromArgb(50, 70, 170);
            b.FlatAppearance.MouseOverBackColor = Brand.RowHot;
            return b;
        }

        void StyleTabs()
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                tabs[i].BackColor = i == period ? Color.FromArgb(0, 120, 40) : Brand.Row;
                tabs[i].FlatAppearance.BorderColor = i == period ? Brand.Green : Color.FromArgb(50, 70, 170);
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden && value) { startHidden = false; base.SetVisibleCore(false); return; }
            base.SetVisibleCore(value);
        }

        void ShowUp()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate(); Render();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
#if DEBUG
            exiting = true;   // while developing, X really closes, so Visual Studio can replace the exe
#endif
            if (!exiting && !Program.Demo && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
                if (!hiddenOnce) { hiddenOnce = true; alertKey = null; tray.ShowBalloonTip(5000, "Still watching", "DataPuppy is down here by the clock. Right-click it to exit.", ToolTipIcon.Info); }
                return;
            }
            timer.Stop(); trace.Dispose();
            Drain(); Save();
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        void Save() { try { store.Save(); } catch (Exception ex) { problem = "Couldn't save usage: " + ex.Message; } }

        AppEntry[] Drain()
        {
            AppEntry[] all = store.All();
            string day = UsageStore.Day(DateTime.Today);
            int bucket = seconds / 10 % 60; bool fresh = seconds % 10 == 0;
            rateDown = rateUp = 0;
            foreach (AppEntry a in all)
            {
                a.Second(bucket, fresh);
                store.AddToDay(day, a.Key, a.RateDown, a.RateUp);
                rateDown += a.RateDown; rateUp += a.RateUp;
            }
            return all;
        }

        void Tick()
        {
            seconds++;
            if (Program.Demo) DemoTraffic();
            foreach (AppEntry a in Drain()) { CheckGreedy(a); CheckLeak(a); }
            if (!Program.Demo && seconds % 3 == 1) CountRunning();
            if (seconds % 60 == 0) Save();
            if (firewall != null && seconds % 20 == 0) firewall.Refresh();
            if (Visible && WindowState != FormWindowState.Minimized) Render();
        }

        void CheckLeak(AppEntry a)
        {
            DateTime now = DateTime.Now;
            if (!a.Leaking(now) || (now - a.LastLeak).TotalMinutes < 10) return;
            a.LastLeak = now; alertKey = a.Key;
            if (tray.Visible) tray.ShowBalloonTip(10000, a.Name + " got past the block", "It's switched off but still using data. Click to see it.", ToolTipIcon.Warning);
        }

        void CheckGreedy(AppEntry a)
        {
            long limit = store.AlertMegabytes * 1000000L;
            if (limit == 0 || a.IsBrowser || a.RateDown + a.RateUp == 0) return;
            long used = a.Window.Sum();
            if (used < limit || (DateTime.Now - a.LastAlert).TotalMinutes < 30) return;
            a.LastAlert = DateTime.Now;
            alertKey = a.Key;
            if (tray.Visible)
                tray.ShowBalloonTip(10000, a.Name + " is gobbling data",
                    AppList.Bytes(used) + " in the last 10 minutes. Click to see it and switch it off.", ToolTipIcon.Warning);
        }

        void Render()
        {
            AppEntry[] all = store.All();
            var rows = new List<RowData>();
            Dictionary<string, long[]> totals = period == 0 ? null : store.Totals(PeriodDays[period], DateTime.Today);
            string q = search.Text.Trim();
            totalPeriod = unwantedPeriod = 0;
            foreach (AppEntry a in all)
            {
                long d = a.SessionDown, u = a.SessionUp;
                if (totals != null) { long[] t; if (totals.TryGetValue(a.Key, out t)) { d = t[0]; u = t[1]; } else d = u = 0; }
                totalPeriod += d + u;
                if (a.Unwanted) unwantedPeriod += d + u;
                // Apps that are switched off stay listed, so they can always be switched back on.
                bool relevant = period == 0 ? a.Recent(60) > 0 : d + u > 0;
                if (!relevant && a.Online != false) continue;
                if (q != "" && (a.Name + " " + a.Info + " " + string.Join(" ", a.Services)).IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                rows.Add(new RowData { App = a, Down = d, Up = u });
            }
            // Hold the order while the mouse is over the list, so a switch never moves out from under a click.
            var place = new Dictionary<string, int>();
            for (int i = 0; i < order.Count; i++) place[order[i]] = i;
            bool hold = list.MouseInside && order.Count > 0;
            rows = rows.OrderBy(r => { int p; return !hold ? 0 : place.TryGetValue(r.App.Key, out p) ? p : int.MaxValue; })
                .ThenByDescending(r => period == 0 ? r.App.Recent(10) : r.Total).ThenByDescending(r => r.Total)
                .ThenBy(r => r.App.Name, StringComparer.OrdinalIgnoreCase).ToList();
            order = rows.Select(r => r.App.Key).ToList();
            list.EmptyText = q != "" ? "Nothing here matches \"" + q + "\"."
                : period == 0 ? "Nothing has used the internet in the last minute." : "Listening... apps appear here as soon as they use the internet.";
            list.Price = store.BundlePrice; list.Gb = store.BundleGb; list.PerKwh = store.PowerPrice;
            list.SetRows(rows);

            AppEntry leak = all.FirstOrDefault(a => a.Leaking(DateTime.Now));
            string warn = problem ?? fwWarning ?? (leak == null ? null : leak.Name + " is switched off but still using data, so the block isn't holding.");
            status.ForeColor = warn != null ? Brand.Off : Brand.Soft;
            status.Text = warn ?? (Program.Demo ? "DEMO: made-up numbers. " : "") + (store.HasCost
                ? "Electricity is an estimate: 0.15 kWh per GB, the 2023 average for mobile networks. Networks have other costs too."
                : "Counts internet data only, not traffic inside your home network. Switching an app off lasts until you switch it on again.");
            string tip = "DataPuppy  \u2193 " + AppList.Bytes(rateDown) + "/s  \u2191 " + AppList.Bytes(rateUp) + "/s";
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            header.Invalidate();
        }

        void PaintHeader(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = header.Width, h = header.Height;
            if (backdrop == null) backdrop = Brand.Backdrop(w, h, k, true);
            if (logo == null)
            {
                using (Image art = Brand.Picture("Logo.png"))
                {
                    int lh = (int)(156 * k);
                    logo = new Bitmap(lh * art.Width / art.Height, lh);
                    using (Graphics lg = Graphics.FromImage(logo)) { Brand.Smooth(lg); lg.DrawImage(art, 0, 0, logo.Width, logo.Height); }
                }
            }
            g.DrawImageUnscaled(backdrop, 0, 0);
            g.DrawImageUnscaled(logo, (int)(12 * k), (int)(6 * k));
            Brand.Smooth(g);
            using (var big = new Font(Brand.Mono, 38 * k, GraphicsUnit.Pixel))
            using (var total = new Font(Brand.Mono, 32 * k, FontStyle.Bold, GraphicsUnit.Pixel)) using (var label = new Font(Brand.Sans, 13 * k, GraphicsUnit.Pixel))
            using (var green = new SolidBrush(Brand.Green)) using (var white = new SolidBrush(Color.White)) using (var far = new StringFormat { Alignment = StringAlignment.Far })
            {
                g.DrawString("DataPuppy", big, green, 268 * k, 60 * k);
                float top = (store.HasCost ? 21 : 34) * k, cw = (store.HasCost ? 262 : 230) * k, cx = w - cw - 14 * k;
                Brand.Fill(g, new RectangleF(cx, top - 10 * k, cw, (store.HasCost ? 146 : 112) * k), 10 * k, Color.FromArgb(205, Brand.Night));
                float ix = cx + 14 * k, iw = cw - 28 * k;
                g.DrawString(period == 0 ? "Since DataPuppy started" : period == 1 ? "Used today" : "Used in " + Periods[period], label, white, new RectangleF(ix, top, iw, 20 * k), far);
                g.DrawString(AppList.Bytes(totalPeriod), total, white, new RectangleF(ix, top + 18 * k, iw, 42 * k), far);
                bool real = store.HasCost && unwantedPeriod > 0;
                double? perGb = real ? Cost.RealPerGb(totalPeriod, unwantedPeriod, store.BundlePrice, store.BundleGb) : null;
                string realText = perGb.HasValue ? Cost.Rand(perGb.Value) + "/GB" : "No wanted data";
                string labelText = "Label price " + Cost.Rand(real ? store.BundlePrice / store.BundleGb : 0) + "/GB";
                float cw2 = 226 * k, cx2 = cx - cw2 - 10 * k;
                bool roomy = cx2 > 474 * k;      // clear of the name
                if (real && roomy)
                {
                    Brand.Fill(g, new RectangleF(cx2, top - 10 * k, cw2, 146 * k), 10 * k, Color.FromArgb(205, Brand.Night));
                    float jx = cx2 + 12 * k, jw = cw2 - 24 * k;
                    using (var price = new Font(Brand.Mono, (perGb.HasValue ? 26 : 19) * k, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var bold = new Font(Brand.Sans, 13 * k, FontStyle.Bold, GraphicsUnit.Pixel)) using (var red = new SolidBrush(Brand.Off))
                    {
                        g.DrawString("Real price of your data", label, white, new RectangleF(jx, top, jw, 20 * k), far);
                        g.DrawString(realText, price, red, new RectangleF(jx, top + 23 * k, jw, 36 * k), far);
                        g.DrawString(labelText, label, white, new RectangleF(jx, top + 62 * k, jw, 20 * k), far);
                        g.DrawString(AppList.Bytes(unwantedPeriod) + " unwanted", bold, red, new RectangleF(jx, top + 85 * k, jw, 20 * k), far);
                        g.DrawString(Cost.Rand(Cost.Paid(unwantedPeriod, store.BundlePrice, store.BundleGb)) + " lost to it", bold, red, new RectangleF(jx, top + 106 * k, jw, 20 * k), far);
                    }
                }
                string upText = "\u2191 " + AppList.Bytes(rateUp) + "/s";
                float ry = top + (store.HasCost ? 106 : 70) * k, upW = g.MeasureString(upText, label).Width + 8 * k;
                g.DrawString("\u2193 " + AppList.Bytes(rateDown) + "/s", label, green, new RectangleF(ix, ry, iw - upW, 20 * k), far);
                using (var outgoing = new SolidBrush(Brand.Out)) g.DrawString(upText, label, outgoing, new RectangleF(ix, ry, iw, 20 * k), far);
                if (store.HasCost)
                    using (var yellow = new SolidBrush(Brand.Yellow)) using (var bold = new Font(Brand.Sans, 14 * k, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        double kwh = Cost.Kwh(totalPeriod);
                        g.DrawString("You paid " + Cost.Rand(Cost.Paid(totalPeriod, store.BundlePrice, store.BundleGb)), bold, yellow, new RectangleF(ix, top + 62 * k, iw, 20 * k), far);
                        bool squeeze = real && !roomy;    // no space for the second box: show the real price here instead
                        g.DrawString(squeeze ? "Real price: " + realText : "Electricity: " + Cost.Energy(kwh) + ", worth " + Cost.Small(kwh * store.PowerPrice), label, white, new RectangleF(ix, top + 83 * k, iw, 20 * k), far);
                    }
            }
        }

        void Apply(Firewall.Snapshot s)
        {
            fwWarning = s.FirewallOn ? null : "Windows Firewall is turned off, so the switches can't block anything until it's back on.";
            var restored = new List<string>();
            foreach (AppEntry a in store.All())
            {
                if (a.Paths.Count == 0) continue;
                string foreign;
                a.Online = Firewall.IsOnline(s, a, out foreign);
                a.BlockedBy = foreign;

                List<Firewall.Rule> own = s.Rules.Where(r => r.OwnKey == a.Key).ToList();
                bool ownBlock = own.Any(r => r.IsBlock);
                if (a.SwitchedOff == null && ownBlock) a.SwitchedOff = true;     // switched off in an earlier version
                if (a.NeedsRestore(s.FirewallOn, ownBlock, DateTime.Now))
                {
                    a.LastSwitch = DateTime.Now; a.Busy = true;
                    firewall.SetOnline(a, false);
                    restored.Add(a.Name);
                    continue;
                }
                if (!a.Busy && ownBlock && ServiceHold.Applies(a)) firewall.EnsureHeld(a.Services[0]);
                if (own.Count > 0 && (DateTime.Now - a.LastFollow).TotalMinutes > 1 && Firewall.TargetsOf(a).Any(t => !own.Any(r =>
                        string.Equals(r.Path, t.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(r.Service, t.Service, StringComparison.OrdinalIgnoreCase))))
                {
                    a.LastFollow = DateTime.Now;
                    firewall.FollowUpdate(a, own[0].IsBlock);
                }
            }
            if (restored.Count > 0 && tray.Visible)
            {
                alertKey = null;
                tray.ShowBalloonTip(8000, "Switched off again", string.Join(", ", restored.Take(4).ToArray()) + (restored.Count > 4 ? " and more" : "") +
                    ": something had removed the block, so DataPuppy put it back.", ToolTipIcon.Info);
            }
            Render();
        }

        void OnToggle(AppEntry a)
        {
            bool on = !(a.Online ?? true);
            if (on && a.BlockedBy != null)
            {
                MessageBox.Show(this, "Another firewall rule is blocking this app: " + a.BlockedBy + "\n\nDataPuppy only changes its own rules. To remove that one, open \"Windows Defender Firewall with Advanced Security\" and look under Outbound Rules.",
                    "DataPuppy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!on && (Known.Security.Contains(a.ExeName) || a.Services.Any(s => Known.Security.Contains(s)))
                && MessageBox.Show(this, a.Name + " brings in security fixes. With it off, this PC slowly becomes easier to attack, so switch it back on now and then.\n\nSwitch it off?",
                    "DataPuppy", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            a.SwitchedOff = !on; a.LastSwitch = DateTime.Now;
            Save();
            if (Program.Demo) { a.Online = on; Render(); return; }
            a.Busy = true;
            firewall.SetOnline(a, on);
            Render();
        }

        static readonly string WindowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        int counting;
        void CountRunning()
        {
            if (Interlocked.Exchange(ref counting, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    Dictionary<string, int> n = Closer.CountAll();
                    Ui(delegate { foreach (AppEntry a in store.All()) { int c; n.TryGetValue(a.Key, out c); a.Running = c; a.CanClose = Closer.Allowed(a, WindowsFolder, Application.ExecutablePath); } });
                }
                catch (Exception) { /* a program closed while being counted: try again in a moment */ }
                finally { counting = 0; }
            });
        }

        void OnCloseApp(AppEntry a)
        {
            if (MessageBox.Show(this, "Close " + a.Name + " completely?\n\n" + (a.Running == 1 ? "1 copy is" : a.Running + " copies are") +
                    " running, including any without a window. Save your work in it first.\n\nThis doesn't switch off its internet, so it can go online again when it's next opened.",
                    "DataPuppy", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (Program.Demo) { a.Running = 0; Render(); return; }
            a.Closing = true; Render();
            ThreadPool.QueueUserWorkItem(delegate {
                int left = -1; string error = null;
                try
                {
                    left = Closer.CloseAll(a.Key, delegate {
                        return (bool)Invoke(new Func<bool>(delegate {
                            return MessageBox.Show(this, a.Name + " still has a window open. It may be asking whether to save something.\n\nForce it to close? Anything unsaved in it will be lost.",
                                "DataPuppy", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                        }));
                    });
                }
                catch (Exception ex) { error = ex.Message; }
                Ui(delegate {
                    a.Closing = false; if (left >= 0) a.Running = left;
                    Render();
                    if (error != null || left > 0)
                        MessageBox.Show(this, error ?? a.Name + " is still running. It may be protected, or something may be starting it again. You can switch off its internet instead.",
                            "DataPuppy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        void OnStartup(object sender, EventArgs e)
        {
            if (Program.Demo) return;
            try { if (Autostart.Enabled) Autostart.Disable(); else Autostart.Enable(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "DataPuppy", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // ---- demo mode: made-up traffic, no firewall changes ----
        AppEntry[] fake;
        void DemoData()
        {
            store.BundlePrice = 80; store.BundleGb = 1;
            string[,] d = {
                { "Google Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", "", "812" },
                { "Delivery Optimization", "", "DoSvc", "1430" }, { "Windows Update", "", "wuauserv", "655" },
                { "Microsoft OneDrive", @"C:\Program Files\Microsoft OneDrive\OneDrive.exe", "", "388" },
                { "Connected User Experiences and Telemetry", "", "DiagTrack", "74" },
                { "Claude", @"C:\Demo\claude.exe", "", "41" }, { "DNS Client", "", "Dnscache", "3" },
                { "Microsoft Edge WebView2", @"C:\Demo\msedgewebview2.exe", "", "22" }, { "Demo Game Launcher", @"C:\Demo\launcher.exe", "", "118" } };
            var l = new List<AppEntry>();
            for (int i = 0; i < d.GetLength(0); i++)
            {
                string info, id = d[i, 2] != "" ? d[i, 2] : d[i, 1].Substring(d[i, 1].LastIndexOf('\\') + 1);
                var a = new AppEntry { Key = id, Name = d[i, 0], Info = Known.Info.TryGetValue(id, out info) ? info : d[i, 1], Online = true, Locked = Known.Essential.Contains(id) };
                if (d[i, 2] != "") a.Services = new[] { d[i, 2] }; else { a.Paths.Add(d[i, 1]); a.CanClose = true; a.Running = i % 4 == 0 ? 0 : i + 2; }
                if (i == 0) a.Running = 9;
                a.Unwanted = id == "DoSvc";
                store.GetOrAdd(a.Key, delegate { return a; });
                long mb = long.Parse(d[i, 3]) * 1000000;
                for (int n = 0; n < 5; n++) store.AddToDay(UsageStore.Day(DateTime.Today.AddDays(-n * 3)), a.Key, mb / (n + 1), mb / 12);
                l.Add(a);
            }
            fake = l.ToArray();
            for (int i = 0; i < 60; i++) { DemoTraffic(); seconds++; Drain(); }
        }
        void DemoTraffic()
        {
            for (int i = 0; i < fake.Length; i++)
                if ((fake[i].Online == true || fake[i].Key == "DoSvc") && demo.Next(10) < 7 - i / 2) { fake[i].PendingDown += demo.Next(900000 / (i + 1)); fake[i].PendingUp += demo.Next(60000 / (i + 1)); }
        }
    }
}
