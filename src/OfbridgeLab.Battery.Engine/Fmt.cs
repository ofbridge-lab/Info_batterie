using System;
using System.Globalization;

namespace OfbridgeLab.Battery.Engine
{
    /// <summary>
    /// Formats et conversions repris à l'identique du moteur PowerShell 2.7.000
    /// (Get-XmlText, Get-XmlInt, Format-Volt, Format-OldsPercent, Format-Duration).
    /// </summary>
    public static class Fmt
    {
        public static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public const string Dash = "—";      // « — » : valeur non communiquée
        public const string Le = "≤";        // « ≤ »
        public const string Ge = "≥";        // « ≥ »
        public const string Approx = "≈";    // « ≈ »
        public const string Up = "▲";        // « ▲ »
        public const string Down = "▼";      // « ▼ »
        public const string Sep = "  ·  ";  // «  ·  »

        /// <summary>Get-XmlText : vide ou « - » → « — ».</summary>
        public static string XmlText(string v)
        {
            var t = (v ?? "").Trim();
            return (t.Length == 0 || t == "-") ? Dash : t;
        }

        /// <summary>Get-XmlInt : entier strictement positif, sinon 0 (0 = non communiqué, jamais une mesure).</summary>
        public static long XmlInt(string v)
        {
            long n;
            if (long.TryParse((v ?? "").Trim(), NumberStyles.Integer, Inv, out n) && n > 0) return n;
            return 0;
        }

        /// <summary>Format-Volt : toujours 2 décimales.</summary>
        public static string Volt(long? mv)
        {
            if (mv.HasValue && mv.Value > 0) return (mv.Value / 1000.0).ToString("0.00", Fr) + " V";
            return Dash;
        }

        /// <summary>Format-OldsPercent : « N/D » si absent.</summary>
        public static string Percent(double? value)
        {
            if (!value.HasValue) return "N/D";
            return value.Value.ToString("0.#", Fr) + " %";
        }

        public static string N0(double v) { return v.ToString("N0", Fr); }

        public static string MWh(double v) { return N0(v) + " mWh"; }

        public static string Date(DateTime d) { return d.ToString("dd'/'MM'/'yyyy", Inv); }

        /// <summary>Format-Duration : « 3 h 05 », null si ≤ 0 ou &gt; 24 h.</summary>
        public static string Duration(double hours)
        {
            if (hours <= 0 || hours > 24 || double.IsNaN(hours)) return null;
            int m = (int)Math.Round(hours * 60);
            return string.Format(Inv, "{0} h {1:00}", m / 60, m % 60);
        }

        /// <summary>[datetime]::Parse(x, InvariantCulture) ; null si illisible.</summary>
        public static DateTime? ParseDate(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            DateTime d;
            if (DateTime.TryParse(s, Inv, DateTimeStyles.None, out d)) return d;
            return null;
        }

        /// <summary>« 0 » ou vide = non ; toute autre valeur = oui (BatteryChanged).</summary>
        public static bool IsFlagSet(string v)
        {
            var t = (v ?? "").Trim();
            return t.Length > 0 && t != "0";
        }

        public static bool EqI(string a, string b)
        {
            return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>« SE DÉCHARGE SUR SECTEUR » → « Se décharge sur secteur » (présentation uniquement).</summary>
        public static string Sentence(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var lower = s.ToLower(Fr);
            return char.ToUpper(lower[0], Fr) + lower.Substring(1);
        }
    }
}
