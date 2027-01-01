using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace OfbridgeLab.Battery.Engine.Sources
{
    /// <summary>
    /// Génère les rapports powercfg (HTML + XML) dans %TEMP%, comme le moteur 2.7.000.
    /// Suppression préalable : si powercfg échoue, on ne relit JAMAIS le rapport d'un lancement précédent.
    /// </summary>
    public static class PowerCfgReport
    {
        static string TempDir
        {
            get
            {
                var t = Environment.GetEnvironmentVariable("TEMP");
                return string.IsNullOrEmpty(t) ? Path.GetTempPath() : t;
            }
        }

        public static string HtmlPath { get { return Path.Combine(TempDir, "battery-report.html"); } }
        public static string XmlPath { get { return Path.Combine(TempDir, "battery-report.xml"); } }

        public static ReportData Generate()
        {
            TryDelete(HtmlPath);
            TryDelete(XmlPath);
            string html = "", xml = null;
            Run("/batteryreport /output \"" + HtmlPath + "\"");
            try { if (File.Exists(HtmlPath)) html = File.ReadAllText(HtmlPath, Encoding.UTF8); } catch { html = ""; }
            try
            {
                Run("/batteryreport /xml /output \"" + XmlPath + "\"");
                if (File.Exists(XmlPath)) xml = File.ReadAllText(XmlPath, Encoding.UTF8);
            }
            catch { xml = null; }
            return ReportParser.Parse(html, xml);
        }

        public static bool HtmlExists { get { return File.Exists(HtmlPath); } }

        static void TryDelete(string p)
        {
            try { if (File.Exists(p)) File.Delete(p); } catch { }
        }

        /// <summary>Exécute powercfg sans fenêtre. Retourne la sortie (stdout + stderr).</summary>
        public static string Run(string args, int timeoutMs = 60000)
        {
            var psi = new ProcessStartInfo("powercfg.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            using (var p = Process.Start(psi))
            {
                if (p == null) return "";
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } }
                return ((outTask.Result ?? "") + (errTask.Result ?? "")).Trim();
            }
        }
    }
}
