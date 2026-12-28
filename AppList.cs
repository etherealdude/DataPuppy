using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DataPuppy
{
    sealed class RowData { public AppEntry App; public long Down, Up; public long Total { get { return Down + Up; } } }

    /// <summary>The scrolling list. Drawn by hand so it can carry sparklines and switches.</summary>
    sealed class AppList : Control
    {
        readonly float k;
        readonly VScrollBar bar = new VScrollBar();
        readonly Font name, small, tiny, number;
        List<RowData> rows = new List<RowData>();
        int hot = -1;
        string selected;
        public string EmptyText = "";
        public double Price, Gb, PerKwh;      // cost column, shown once Price and Gb are set
        public event Action<AppEntry> Toggle, CloseApp, Mark;
        public bool MouseInside { get { return hot >= 0; } }

        public AppList(float scale)
        {
            k = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Brand.Night;
            name = new Font(Brand.Sans, 15 * k, FontStyle.Bold, GraphicsUnit.Pixel);
            small = new Font(Brand.Sans, 12 * k, GraphicsUnit.Pixel);
            tiny = new Font(Brand.Sans, 11 * k, GraphicsUnit.Pixel);
            number = new Font(Brand.Mono, 14 * k, FontStyle.Bold, GraphicsUnit.Pixel);
            bar.Dock = DockStyle.Right;
            bar.ValueChanged += delegate { Invalidate(); };
            bar.TabStop = false;
            Controls.Add(bar);
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Apps using data. Arrow keys to move, Space to switch internet on or off, Delete to close the app, U to mark it wanted or unwanted.";
        }

        int RowH { get { return (int)(62 * k); } }
        int Wide { get { return ClientSize.Width - (bar.Visible ? bar.Width : 0); } }
        Rectangle SwitchAt(int i) { return new Rectangle(Wide - (int)(76 * k), i * RowH - bar.Value + (int)(8 * k), (int)(58 * k), (int)(23 * k)); }
        Rectangle CloseAt(int i) { return new Rectangle(Wide - (int)(82 * k), i * RowH - bar.Value + (int)(35 * k), (int)(70 * k), (int)(19 * k)); }
        Rectangle MarkAt(int i) { return new Rectangle((int)(58 * k), i * RowH - bar.Value + (int)(34 * k), (int)(72 * k), (int)(18 * k)); }
        static bool ShowClose(AppEntry a) { return a.CanClose && a.Running > 0 && !a.Closing; }

        public void Select(string key) { selected = key; int i = rows.FindIndex(r => r.App.Key == key); if (i >= 0) ShowRow(i); Invalidate(); }

        public void SetRows(List<RowData> r) { rows = r; FixBar(); Invalidate(); }

        void FixBar()
        {
            int all = rows.Count * RowH, view = Math.Max(1, ClientSize.Height);
            bar.Visible = all > view;
            if (!bar.Visible) { bar.Value = 0; return; }
            bar.LargeChange = 1; bar.Maximum = all;           // avoids a clash while both change
            bar.SmallChange = RowH; bar.LargeChange = view;
            if (bar.Value > all - view) bar.Value = all - view;
        }

        void Scroll(int v) { if (bar.Visible) bar.Value = Math.Max(0, Math.Min(rows.Count * RowH - ClientSize.Height, v)); }
        void ShowRow(int i)
        {
            if (i * RowH < bar.Value) Scroll(i * RowH);
            else if ((i + 1) * RowH > bar.Value + ClientSize.Height) Scroll((i + 1) * RowH - ClientSize.Height);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); FixBar(); }
        protected override void OnMouseWheel(MouseEventArgs e) { Scroll(bar.Value - e.Delta * RowH / 120); base.OnMouseWheel(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = (e.Y + bar.Value) / RowH;
            if (i >= rows.Count) i = -1;
            if (i != hot) { hot = i; Invalidate(); }
            Cursor = i >= 0 && (MarkAt(i).Contains(e.Location) || !rows[i].App.Locked && SwitchAt(i).Contains(e.Location) || ShowClose(rows[i].App) && CloseAt(i).Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int i = (e.Y + bar.Value) / RowH;
            if (e.Button == MouseButtons.Left && i >= 0 && i < rows.Count)
            {
                selected = rows[i].App.Key; Invalidate();
                Rectangle s = SwitchAt(i); s.Inflate((int)(6 * k), (int)(2 * k));
                if (MarkAt(i).Contains(e.Location)) { if (Mark != null) Mark(rows[i].App); }
                else if (CloseAt(i).Contains(e.Location)) Shut(rows[i].App);
                else if (s.Contains(e.Location)) Flip(rows[i].App);
            }
            base.OnMouseDown(e);
        }
        void Flip(AppEntry a) { if (!a.Locked && !a.Busy && a.Online != null && Toggle != null) Toggle(a); }

        void Shut(AppEntry a) { if (ShowClose(a) && CloseApp != null) CloseApp(a); }

        protected override bool IsInputKey(Keys d) { return d == Keys.Up || d == Keys.Down || base.IsInputKey(d); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int i = rows.FindIndex(r => r.App.Key == selected);
            if ((e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) && rows.Count > 0)
            {
                i = Math.Max(0, Math.Min(rows.Count - 1, i + (e.KeyCode == Keys.Down ? 1 : -1)));
                selected = rows[i].App.Key; ShowRow(i); Invalidate(); e.Handled = true;
            }
            else if (e.KeyCode == Keys.Space && i >= 0) { Flip(rows[i].App); e.Handled = true; }
            else if (e.KeyCode == Keys.U && i >= 0) { if (Mark != null) Mark(rows[i].App); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete && i >= 0) { Shut(rows[i].App); e.Handled = true; }
            base.OnKeyDown(e);
        }

        public static string Bytes(long b)
        {
            if (b < 1000) return b + " B";
            if (b < 1000000) return (b / 1000.0).ToString("0") + " KB";
            if (b < 1000000000) return (b / 1e6).ToString(b < 10000000 ? "0.0" : "0") + " MB";
            return (b / 1e9).ToString("0.00") + " GB";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Brand.Smooth(g);
            using (var soft = new SolidBrush(Brand.Soft)) using (var white = new SolidBrush(Brand.Text))
            using (var green = new SolidBrush(Brand.Green)) using (var yellow = new SolidBrush(Brand.Yellow)) using (var red = new SolidBrush(Brand.Off)) using (var outgoing = new SolidBrush(Brand.Out))
            using (var line = new StringFormat(StringFormatFlags.NoWrap)) using (var right = new StringFormat(StringFormatFlags.NoWrap))
            using (var mid = new StringFormat())
            {
                line.Trimming = StringTrimming.EllipsisCharacter; right.Alignment = StringAlignment.Far;
                mid.Alignment = StringAlignment.Center; mid.LineAlignment = StringAlignment.Center;
                if (rows.Count == 0) { g.DrawString(EmptyText, name, soft, new RectangleF(0, 0, Wide, ClientSize.Height), mid); return; }

                bool cost = Price > 0 && Gb > 0;
                long top = Math.Max(1, rows.Max(r => r.Total));
                for (int i = Math.Max(0, bar.Value / RowH); i < rows.Count && i * RowH - bar.Value < ClientSize.Height; i++)
                {
                    AppEntry a = rows[i].App;
                    float y = i * RowH - bar.Value, w = Wide;
                    var box = new RectangleF(6 * k, y + 3 * k, w - 12 * k, RowH - 6 * k);
                    Brand.Fill(g, box, 8 * k, i == hot || a.Key == selected ? Brand.RowHot : Brand.Row);
                    bool leak = a.Leaking(DateTime.Now);
                    if (leak) using (var p = new Pen(Brand.Off, 2 * k)) using (var path = Brand.Round(box, 8 * k)) g.DrawPath(p, path);
                    else if (a.Key == selected && Focused)
                        using (var p = new Pen(Brand.Green, k)) using (var path = Brand.Round(box, 8 * k)) g.DrawPath(p, path);

                    DrawIcon(g, a, new RectangleF(16 * k, y + 15 * k, 32 * k, 32 * k), white, mid);

                    float sw = w - 76 * k, tot = sw - 118 * k, paid = tot - (cost ? 142 : 0) * k, rate = paid - 118 * k, spark = rate - 132 * k;
                    bool wide = spark > 320 * k;
                    float textW = (wide ? spark : rate) - 70 * k;
                    g.DrawString(a.Name, name, a.Online == false ? soft : white, new RectangleF(58 * k, y + 10 * k, textW, 21 * k), line);
                    string sub = a.Online == false && a.BlockedBy != null ? "Blocked by another firewall rule: " + a.BlockedBy : a.Info;
                    if (leak) sub = "Switched off, but still using data! The block isn't holding.";
                    g.DrawString(sub, small, leak ? red : soft, new RectangleF(136 * k, y + 33 * k, textW - 78 * k, 18 * k), line);
                    Rectangle m = MarkAt(i);
                    if (a.Unwanted) Brand.Fill(g, m, 5 * k, Color.FromArgb(170, 30, 34));
                    else using (var p = new Pen(Color.FromArgb(80, 100, 200), k)) using (var path = Brand.Round(m, 5 * k)) g.DrawPath(p, path);
                    g.DrawString(a.Unwanted ? "unwanted" : "wanted", tiny, a.Unwanted ? white : soft, m, mid);

                    if (wide) Pulse(g, a, new RectangleF(spark, y + 9 * k, 120 * k, 44 * k));

                    g.DrawString("\u2193 " + Bytes(a.RateDown) + "/s", small, a.RateDown > 0 ? green : soft, new RectangleF(rate, y + 13 * k, 112 * k, 18 * k), right);
                    g.DrawString("\u2191 " + Bytes(a.RateUp) + "/s", small, a.RateUp > 0 ? outgoing : soft, new RectangleF(rate, y + 32 * k, 112 * k, 18 * k), right);

                    g.DrawString(Bytes(rows[i].Total), number, white, new RectangleF(tot, y + 13 * k, 100 * k, 20 * k), right);
                    var track = new RectangleF(tot + 14 * k, y + 39 * k, 84 * k, 6 * k);
                    Brand.Fill(g, track, 3 * k, Brand.Night);
                    if (rows[i].Total > 0)
                        Brand.Fill(g, new RectangleF(track.X, track.Y, Math.Max(6 * k, track.Width * rows[i].Total / top), track.Height), 3 * k, Brand.Yellow);

                    if (cost)
                    {
                        double kwh = Cost.Kwh(rows[i].Total);
                        g.DrawString(Cost.Rand(Cost.Paid(rows[i].Total, Price, Gb)) + " paid", number, yellow, new RectangleF(paid, y + 13 * k, 136 * k, 20 * k), right);
                        g.DrawString(Cost.Energy(kwh) + " = " + Cost.Small(kwh * PerKwh), small, soft, new RectangleF(paid, y + 34 * k, 136 * k, 18 * k), right);
                    }

                    Rectangle s = SwitchAt(i);
                    Rectangle c = CloseAt(i);
                    if (ShowClose(a))
                    {
                        using (var p = new Pen(Color.FromArgb(110, 130, 230), k)) using (var path = Brand.Round(c, 5 * k)) g.DrawPath(p, path);
                        g.DrawString("Close all", tiny, white, c, mid);
                    }
                    else if (a.Closing) g.DrawString("closing...", tiny, soft, c, mid);
                    else if (a.CanClose) g.DrawString("not running", tiny, soft, c, mid);

                    if (a.Locked) g.DrawString("always on", small, soft, new RectangleF(s.X - 8 * k, y, s.Width + 16 * k, RowH), mid);
                    else if (a.Online == null || a.Busy) g.DrawString("...", name, soft, s, mid);
                    else
                    {
                        bool on = a.Online.Value;
                        Brand.Fill(g, s, s.Height / 2f, on ? Color.FromArgb(0, 135, 40) : Color.FromArgb(120, 28, 30));
                        float d = s.Height - 6 * k;
                        using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, on ? s.Right - d - 3 * k : s.X + 3 * k, s.Y + 3 * k, d, d);
                        g.DrawString(on ? "ON" : "OFF", small, white, new RectangleF(on ? s.X + 2 * k : s.X + d, s.Y, s.Width - d - 2 * k, s.Height), mid);
                    }
                }
            }
        }

        void DrawIcon(Graphics g, AppEntry a, RectangleF r, Brush white, StringFormat mid)
        {
            if (!a.IconTried)
            {
                a.IconTried = true;
                string p;
                lock (a.Paths) p = a.Paths.LastOrDefault();
                if (p != null && a.Services.Length == 0 && Program.OnWindows)
                    try { using (Icon ic = Icon.ExtractAssociatedIcon(p)) a.Icon = ic.ToBitmap(); } catch { }
            }
            if (a.Icon != null) { g.DrawImage(a.Icon, r); return; }
            Brand.Fill(g, r, 7 * k, a.Services.Length > 0 || a.Locked ? Color.FromArgb(38, 60, 190) : Color.FromArgb(0, 110, 60));
            g.DrawString(a.Name.Substring(0, 1).ToUpperInvariant(), name, white, r, mid);
        }

        /// <summary>
        /// A mirrored pulse: incoming in green above the line, outgoing in red below it. Each half is scaled to
        /// its own peak, because uploads are usually so small that they would vanish next to downloads.
        /// </summary>
        static void Pulse(Graphics g, AppEntry a, RectangleF r)
        {
            float mid = r.Y + r.Height / 2;
            using (var p = new Pen(Color.FromArgb(70, Brand.Soft), 1f)) g.DrawLine(p, r.X, mid, r.Right, mid);
            Half(g, a.HistoryUp, r, mid + 1, r.Height / 2 - 1, Brand.Out);
            Half(g, a.History, r, mid - 1, -(r.Height / 2 - 1), Brand.Sweep);
        }

        static void Half(Graphics g, long[] data, RectangleF r, float zero, float reach, Color c)
        {
            long peak = data.Max();
            if (peak == 0) return;
            long max = Math.Max(5000, peak);
            int n = data.Length;
            var pts = new PointF[n + 2];
            for (int i = 0; i < n; i++) pts[i] = new PointF(r.X + r.Width * i / (n - 1), zero + reach * data[i] / max);
            pts[n] = new PointF(r.Right, zero); pts[n + 1] = new PointF(r.X, zero);
            using (var b = new SolidBrush(Color.FromArgb(80, c))) g.FillPolygon(b, pts);
            using (var p = new Pen(c, 1.4f)) g.DrawLines(p, pts.Take(n).ToArray());
        }
    }
}
