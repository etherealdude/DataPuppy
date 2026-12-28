using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DataPuppy
{
    /// <summary>Wilderness Digital look: the logo, colours, blue rain and green sweep, and the drawn app icon.</summary>
    static class Brand
    {
        public static readonly Color Green = Color.FromArgb(0, 255, 0), Sweep = Color.FromArgb(0, 240, 70),
            Yellow = Color.FromArgb(255, 255, 40), Blue = Color.FromArgb(2, 20, 155), Royal = Color.FromArgb(38, 38, 255),
            Night = Color.FromArgb(4, 8, 48), Row = Color.FromArgb(9, 16, 74), RowHot = Color.FromArgb(16, 28, 110),
            Text = Color.White, Soft = Color.FromArgb(172, 186, 240), Off = Color.FromArgb(255, 112, 96),
            Out = Color.FromArgb(255, 45, 45);

        /// <summary>Paste the page's full address here, starting with https://. While it's empty, the links stay hidden.</summary>
        public static readonly string FacebookPage = "https://www.facebook.com/WildernessDigital";
        public static bool HasPage { get { return FacebookPage.StartsWith("https://", StringComparison.OrdinalIgnoreCase); } }

        /// <summary>Opens web pages through Explorer, so the browser doesn't inherit DataPuppy's administrator rights.</summary>
        public static void OpenPage() { if (HasPage) Open(FacebookPage); }

        public static void Open(string url)
        {
            string explorer = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            try { System.Diagnostics.Process.Start(explorer, "\"" + url + "\""); }
            catch (System.ComponentModel.Win32Exception) { }
        }

        static FontFamily Pick(params string[] names)
        {
            foreach (string n in names)
                try { var f = new FontFamily(n); if (f.Name == n) return f; } catch (ArgumentException) { }
            return FontFamily.GenericSansSerif;
        }
        public static readonly FontFamily Mono = Pick("Consolas", "DejaVu Sans Mono");
        public static readonly FontFamily Sans = Pick("Segoe UI", "DejaVu Sans");

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static Bitmap Backdrop(int w, int h, float k, bool sweep)
        {
            var bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h));
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Blue);
                Smooth(g);
                var rnd = new Random(7);
                int n = (int)(w * h / (90 * k * k));
                for (int i = 0; i < n; i++)
                {
                    float x = rnd.Next(-10, w + 10), y = rnd.Next(-40, h), len = (12 + rnd.Next(40)) * k;
                    Color c = rnd.Next(2) == 0 ? Color.FromArgb(70, 0, 0, 60) : Color.FromArgb(60, 30, 60, 255);
                    using (var p = new Pen(c, k)) g.DrawLine(p, x, y, x - len * 0.12f, y + len);
                }
                for (int i = 0; i < w / (70 * k); i++)
                {
                    float x = rnd.Next(w), y = rnd.Next(-20, h), len = (20 + rnd.Next(50)) * k;
                    using (var p = new Pen(Color.FromArgb(70, 200, 215, 255), k)) g.DrawLine(p, x, y, x - len * 0.12f, y + len);
                }
                for (int band = 0; sweep && band < 2; band++)
                {
                    float o = band * 40 * k;
                    for (int i = 9; i >= 0; i--)
                        using (var p = new Pen(Color.FromArgb(i == 0 ? 190 : 26, Sweep), (7 + i * 2.2f) * k))
                            g.DrawBezier(p, w * 0.30f, h + 34 * k + o, w * 0.58f, h - 4 * k + o, w * 0.72f, h * 0.62f + o, w + 20 * k, h * 0.42f + o);
                }
            }
            return bmp;
        }

        static void Letter(Graphics g, string s, RectangleF box, Color left, Color right)
        {
            using (var path = new GraphicsPath())
            {
                path.AddString(s, Sans, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF b = path.GetBounds();
                using (var m = new Matrix())
                {
                    m.Translate(box.X, box.Y);
                    m.Scale(box.Width / b.Width, box.Height / b.Height);
                    m.Translate(-b.X, -b.Y);
                    path.Transform(m);
                }
                RectangleF area = box; area.Inflate(1, 1);
                using (var br = new LinearGradientBrush(area, left, right, 0f)) g.FillPath(br, path);
            }
        }

        public static void Candle(Graphics g, float cx, float top, float h)
        {
            float fw = h * 0.30f, flame = h * 0.62f;
            for (int i = 6; i > 0; i--)
            {
                float r = fw * (0.55f + i * 0.17f);
                using (var b = new SolidBrush(Color.FromArgb(24, 255, 255, 215)))
                    g.FillEllipse(b, cx - r, top + flame * 0.66f - r, r * 2, r * 2);
            }
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, cx - h * 0.03f, top + flame * 0.7f, h * 0.06f, h * 0.36f);
            using (var b = new SolidBrush(Color.FromArgb(70, 74, 90))) g.FillEllipse(b, cx - h * 0.25f, top + h * 0.89f, h * 0.5f, h * 0.11f);
            using (var b = new SolidBrush(Color.FromArgb(215, 220, 235))) g.FillEllipse(b, cx - h * 0.23f, top + h * 0.87f, h * 0.46f, h * 0.09f);
            using (var p = new GraphicsPath())
            {
                float y0 = top, y1 = top + flame;
                p.AddBezier(cx, y0, cx + fw * 0.15f, y0 + flame * 0.4f, cx + fw * 0.62f, y0 + flame * 0.5f, cx + fw * 0.5f, y0 + flame * 0.78f);
                p.AddBezier(cx + fw * 0.5f, y0 + flame * 0.78f, cx + fw * 0.35f, y1, cx - fw * 0.35f, y1, cx - fw * 0.5f, y0 + flame * 0.78f);
                p.AddBezier(cx - fw * 0.5f, y0 + flame * 0.78f, cx - fw * 0.62f, y0 + flame * 0.5f, cx - fw * 0.15f, y0 + flame * 0.4f, cx, y0);
                using (var b = new LinearGradientBrush(new RectangleF(cx - fw, y0 - 1, fw * 2, flame + 2), Color.FromArgb(235, 215, 40), Color.White, 90f))
                    g.FillPath(b, p);
            }
        }

        /// <summary>Reads one of the logo pictures built into the exe.</summary>
        public static Image Picture(string name)
        {
            using (System.IO.Stream st = typeof(Brand).Assembly.GetManifestResourceStream(name))
            using (Image im = Image.FromStream(st)) return new Bitmap(im);
        }

        public static Bitmap AppIcon(int size)
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                Smooth(g);
                using (GraphicsPath p = Round(new RectangleF(0, 0, size - 0.5f, size - 0.5f), size * 0.2f))
                {
                    using (var b = new SolidBrush(Blue)) g.FillPath(b, p);
                    g.SetClip(p);
                    using (var pen = new Pen(Sweep, size * 0.09f)) g.DrawBezier(pen, -size * 0.1f, size * 1.02f, size * 0.4f, size * 0.98f, size * 0.7f, size * 0.85f, size * 1.1f, size * 0.62f);
                    g.ResetClip();
                }
                if (size >= 48)
                {
                    Letter(g, "W", new RectangleF(size * 0.06f, size * 0.36f, size * 0.32f, size * 0.30f), Color.FromArgb(110, 120, 255), Yellow);
                    Letter(g, "D", new RectangleF(size * 0.66f, size * 0.36f, size * 0.26f, size * 0.30f), Yellow, Color.FromArgb(110, 120, 255));
                    Candle(g, size * 0.52f, size * 0.16f, size * 0.62f);
                }
                else Candle(g, size * 0.5f, size * 0.03f, size * 0.92f);
            }
            return bmp;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, RectangleF r, float rad, Color c)
        {
            if (r.Width < 1 || r.Height < 1) return;
            using (GraphicsPath p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }
    }
}
