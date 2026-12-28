using System;
using System.Drawing;
using System.Windows.Forms;

namespace DataPuppy
{
    /// <summary>The double-oval logo: code on the outside, plain words on the inside.</summary>
    sealed class AboutForm : Form
    {
        readonly float k;
        readonly Bitmap back;
        readonly Image art = Brand.Picture("LogoAbout.png");

        public AboutForm(float scale)
        {
            k = scale;
            Text = "About DataPuppy";
            AutoScaleMode = AutoScaleMode.None;   // sizes are already scaled by k
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            DoubleBuffered = true; KeyPreview = true;
            ClientSize = new Size((int)(840 * k), (int)(600 * k));
            back = Brand.Backdrop(ClientSize.Width, ClientSize.Height, k, false);   // the green sweep would hide the green code
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) Close(); };
            Click += delegate { Close(); };
            if (Brand.HasPage)
            {
                var link = new LinkLabel { Text = "Find us on Facebook", AutoSize = true, BackColor = Color.Transparent,
                    LinkColor = Brand.Yellow, ActiveLinkColor = Color.White, VisitedLinkColor = Brand.Yellow,
                    Font = new Font(Brand.Sans, 16 * k, FontStyle.Bold, GraphicsUnit.Pixel) };
                link.LinkClicked += delegate { Brand.OpenPage(); };
                Controls.Add(link);
                link.Location = new Point((ClientSize.Width - link.PreferredWidth) / 2, (int)(552 * k));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = ClientSize.Width;
            g.DrawImageUnscaled(back, 0, 0);
            Brand.Smooth(g);
            g.DrawImage(art, new RectangleF((w - 777 * k) / 2, 16 * k, 777 * k, 430 * k));
            using (var big = new Font(Brand.Mono, 40 * k, GraphicsUnit.Pixel)) using (var small = new Font(Brand.Mono, 16 * k, GraphicsUnit.Pixel))
            using (var green = new SolidBrush(Brand.Green)) using (var white = new SolidBrush(Color.White))
            using (var mid = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.DrawString("DataPuppy", big, green, new RectangleF(0, 460 * k, w, 52 * k), mid);
                g.DrawString("Version " + Application.ProductVersion + "  by  WildernessDigital", small, white, new RectangleF(0, 520 * k, w, 26 * k), mid);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { back.Dispose(); art.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
