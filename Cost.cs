using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace DataPuppy
{
    /// <summary>What the data cost you, next to an estimate of the electricity it took to deliver it.</summary>
    static class Cost
    {
        // GSMA Intelligence Telco Energy Benchmark: average for mobile networks worldwide, 2023.
        public const double KwhPerGb = 0.15;
        public const string Source = "https://www.gsma.com/get-involved/gsma-foundry/wp-content/uploads/2024/12/131224-True-North-Green-Network.pdf";

        public static double Paid(long bytes, double price, double gb) { return gb <= 0 ? 0 : bytes / 1e9 * price / gb; }
        /// <summary>
        /// What each GB you wanted really cost, once the unwanted data is counted as money lost.
        /// Null when none of the data was wanted.
        /// </summary>
        public static double? RealPerGb(long total, long unwanted, double price, double gb)
        {
            long wanted = total - unwanted;
            return wanted <= 0 || gb <= 0 ? (double?)null : price / gb * total / wanted;
        }

        public static double Kwh(long bytes) { return bytes / 1e9 * KwhPerGb; }

        public static string Rand(double r)
        {
            if (r <= 0) return "R0.00";
            return r < 0.01 ? "under 1c" : "R" + r.ToString("#,0.00");
        }

        /// <summary>For the tiny electricity amounts: cents until it reaches a rand.</summary>
        public static string Small(double r)
        {
            if (r >= 1) return Rand(r);
            double c = r * 100;
            return c <= 0 ? "0c" : c < 0.01 ? "under 0.01c" : c.ToString(c < 1 ? "0.00" : c < 10 ? "0.0" : "0") + "c";
        }

        public static string Energy(double kwh)
        {
            double mwh = kwh * 1e6;
            if (mwh < 10000) return mwh.ToString(mwh > 0 && mwh < 10 ? "0.0" : "#,0") + " mWh";
            return mwh < 1e6 ? (mwh / 1000).ToString("0.0") + " Wh" : kwh.ToString("0.00") + " kWh";
        }

        /// <summary>Accepts "R80", "80,50" and "80.50".</summary>
        public static bool TryRead(string s, out double v)
        {
            s = (s ?? "").Trim().TrimStart('R', 'r').Replace(" ", "").Replace(',', '.');
            return double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) && v >= 0 && v < 1e6;
        }
    }

    sealed class CostForm : Form
    {
        readonly TextBox price, size, power;
        readonly Label problem;
        public double Price, Gb, PerKwh;

        public CostForm(float k, UsageStore s)
        {
            Text = "What does your data cost?";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Brand.Night; ForeColor = Brand.Text;
            ClientSize = new Size((int)(480 * k), (int)(372 * k));
            Font = new Font(Brand.Sans, 14 * k, GraphicsUnit.Pixel);

            price = Field(k, 20, "What you paid for your bundle (rand)", s.BundlePrice > 0 ? s.BundlePrice : (double?)null);
            size = Field(k, 62, "How big it was (GB, so 500 MB is 0.5)", s.BundleGb > 0 ? s.BundleGb : (double?)null);
            power = Field(k, 104, "Electricity price per kWh (rand)", s.PowerPrice);

            var note = new Label { Location = P(k, 20, 148), Size = new Size((int)(440 * k), (int)(104 * k)), ForeColor = Brand.Soft,
                Text = "The electricity figure is an estimate. It uses 0.15 kWh per GB, the 2023 average for mobile networks worldwide, so your network may differ. " +
                       "Networks also pay for towers, spectrum, backup power and staff. Electricity is only one of their costs." };
            var src = new LinkLabel { Text = "Where the 0.15 comes from (GSMA, PDF)", AutoSize = true, Location = P(k, 20, 256),
                LinkColor = Brand.Yellow, ActiveLinkColor = Color.White, VisitedLinkColor = Brand.Yellow };
            src.LinkClicked += delegate { Brand.Open(Cost.Source); };
            problem = new Label { Location = P(k, 20, 286), Size = new Size((int)(440 * k), (int)(22 * k)), ForeColor = Brand.Off };

            Button save = Btn(k, 354, "Save"), hide = Btn(k, 20, "Hide costs"), cancel = Btn(k, 238, "Cancel");
            hide.Width = (int)(120 * k);
            save.Click += delegate {
                if (!Cost.TryRead(price.Text, out Price) || Price <= 0 || !Cost.TryRead(size.Text, out Gb) || Gb <= 0 || !Cost.TryRead(power.Text, out PerKwh))
                { problem.Text = "Please fill in all three with numbers, like 80 or 80.50."; return; }
                DialogResult = DialogResult.OK;
            };
            hide.Click += delegate { Price = 0; Gb = 0; PerKwh = s.PowerPrice; DialogResult = DialogResult.OK; };
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = save; CancelButton = cancel;
            Controls.AddRange(new Control[] { note, src, problem, hide, cancel, save });
        }

        static Point P(float k, int x, int y) { return new Point((int)(x * k), (int)(y * k)); }

        TextBox Field(float k, int y, string text, double? value)
        {
            Controls.Add(new Label { Text = text, Location = P(k, 20, y + 4), Size = new Size((int)(310 * k), (int)(24 * k)) });
            var t = new TextBox { Location = P(k, 340, y), Width = (int)(120 * k), BackColor = Brand.Row, ForeColor = Brand.Text,
                BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Right, AccessibleName = text,
                Text = value.HasValue ? value.Value.ToString("0.###", CultureInfo.InvariantCulture) : "" };
            Controls.Add(t);
            return t;
        }

        static Button Btn(float k, int x, string text)
        {
            var b = new Button { Text = text, Location = P(k, x, 322), Size = new Size((int)(106 * k), (int)(34 * k)), FlatStyle = FlatStyle.Flat,
                BackColor = text == "Save" ? Color.FromArgb(0, 120, 40) : Brand.Row, ForeColor = Brand.Text };
            b.FlatAppearance.BorderColor = text == "Save" ? Brand.Green : Color.FromArgb(50, 70, 170);
            return b;
        }
    }
}
