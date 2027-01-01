using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OfbridgeLab.Battery.Engine
{
    /// <summary>Un nœud &lt;Battery&gt; du rapport XML, valeurs brutes (texte).</summary>
    public sealed class RawBattery
    {
        public string Id, Manufacturer, Chemistry, DesignCapacity, FullChargeCapacity, CycleCount, SerialNumber;
    }

    /// <summary>Un relevé &lt;HistoryEntry&gt; (historique de capacité du PACK).</summary>
    public sealed class RawHistoryEntry
    {
        public string StartDate, LocalStartDate, DesignCapacity, FullChargeCapacity, ActiveDcEnergy, CsDcEnergy, BatteryChanged;
    }

    /// <summary>Un &lt;UsageEntry&gt; de RecentUsage.</summary>
    public sealed class RawUsageEntry
    {
        public string Ac, EntryType, Duration, Discharge;
        /// <summary>3.0.004 : horodatage local et capacités (charge figée, batterie qui disparaît).</summary>
        public string LocalTimestamp, ChargeCapacity, FullChargeCapacity;
    }

    /// <summary>Une ligne du tableau « Recent usage » du rapport HTML.</summary>
    public sealed class TimelineEvent
    {
        public DateTime DateTime;
        public string Date, Time, State, Source, Capacity;
    }

    /// <summary>Contenu des deux rapports powercfg (HTML + XML).</summary>
    public sealed class ReportData
    {
        public string Html = "";
        public bool HasXml;
        public List<RawBattery> Batteries = new List<RawBattery>();
        public List<RawHistoryEntry> History = new List<RawHistoryEntry>();
        public List<RawUsageEntry> RecentUsage = new List<RawUsageEntry>();
    }

    public static class ReportParser
    {
        /// <summary>
        /// Lecture tolérante : HTML absent = chaîne vide, XML absent ou invalide = aucun nœud.
        /// Chaque champ est lu dans son propre nœud (attribut ou élément enfant, comme l'adaptateur XML de PowerShell).
        /// </summary>
        public static ReportData Parse(string html, string xml)
        {
            var r = new ReportData { Html = html ?? "" };
            if (string.IsNullOrWhiteSpace(xml)) return r;
            XDocument doc;
            try { doc = XDocument.Parse(xml); }
            catch { return r; }
            var root = doc.Root;
            if (root == null || root.Name.LocalName != "BatteryReport") return r;
            r.HasXml = true;

            foreach (var b in Children(Child(root, "Batteries"), "Battery"))
            {
                r.Batteries.Add(new RawBattery
                {
                    Id = Field(b, "Id"),
                    Manufacturer = Field(b, "Manufacturer"),
                    Chemistry = Field(b, "Chemistry"),
                    DesignCapacity = Field(b, "DesignCapacity"),
                    FullChargeCapacity = Field(b, "FullChargeCapacity"),
                    CycleCount = Field(b, "CycleCount"),
                    SerialNumber = Field(b, "SerialNumber"),
                });
            }
            foreach (var h in Children(Child(root, "History"), "HistoryEntry"))
            {
                r.History.Add(new RawHistoryEntry
                {
                    StartDate = Field(h, "StartDate"),
                    LocalStartDate = Field(h, "LocalStartDate"),
                    DesignCapacity = Field(h, "DesignCapacity"),
                    FullChargeCapacity = Field(h, "FullChargeCapacity"),
                    ActiveDcEnergy = Field(h, "ActiveDcEnergy"),
                    CsDcEnergy = Field(h, "CsDcEnergy"),
                    BatteryChanged = Field(h, "BatteryChanged"),
                });
            }
            foreach (var u in Children(Child(root, "RecentUsage"), "UsageEntry"))
            {
                r.RecentUsage.Add(new RawUsageEntry
                {
                    Ac = Field(u, "Ac"),
                    EntryType = Field(u, "EntryType"),
                    Duration = Field(u, "Duration"),
                    Discharge = Field(u, "Discharge"),
                    LocalTimestamp = Field(u, "LocalTimestamp"),
                    ChargeCapacity = Field(u, "ChargeCapacity"),
                    FullChargeCapacity = Field(u, "FullChargeCapacity"),
                });
            }
            return r;
        }

        static XElement Child(XElement e, string name)
        {
            return e == null ? null : e.Elements().FirstOrDefault(x => x.Name.LocalName == name);
        }

        static IEnumerable<XElement> Children(XElement e, string name)
        {
            return e == null ? Enumerable.Empty<XElement>() : e.Elements().Where(x => x.Name.LocalName == name);
        }

        static string Field(XElement e, string name)
        {
            var a = e.Attributes().FirstOrDefault(x => x.Name.LocalName == name);
            if (a != null) return a.Value;
            var c = e.Elements().FirstOrDefault(x => x.Name.LocalName == name);
            return c == null ? null : c.Value;
        }

        /// <summary>Get-SystemModel.</summary>
        public static string SystemModel(string html)
        {
            var m = Regex.Match(html ?? "", @"SYSTEM PRODUCT NAME\s*</td><td>(.*?)</td>", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "Unknown Device";
        }

        /// <summary>Correction d'affichage « HP HP … » → « HP … » (le modèle source n'est pas modifié).</summary>
        public static string DisplayModel(string model)
        {
            return Regex.Replace(model ?? "", @"^HP\s+HP(?=\s|$)", "HP", RegexOptions.IgnoreCase);
        }

        // 3e cellule class="acdc" obligatoire : seul le tableau « Recent usage » l'a (le tableau « Battery usage » a une
        // DURÉE à cette place). [^<]* et non (.*?) : évite le retour arrière catastrophique mesuré sur le moteur PowerShell.
        static readonly Regex TimelineRow = new Regex(
            "<tr[^>]*>\\s*<td[^>]*class=\"dateTime\"[^>]*><span[^>]*class=\"date\"[^>]*>([^<]*)</span>\\s*<span[^>]*class=\"time\"[^>]*>([^<]*)</span></td>\\s*<td[^>]*class=\"state\"[^>]*>([^<]*)</td>\\s*<td[^>]*class=\"acdc\"[^>]*>([^<]*)</td>\\s*<td[^>]*>([^<]*)</td>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        static readonly Regex Tags = new Regex("<[^>]+>", RegexOptions.Compiled);
        static readonly Regex IsoDate = new Regex(@"\d{4}-\d{2}-\d{2}", RegexOptions.Compiled);

        /// <summary>Get-TimelineEvents : la date n'est écrite que sur la 1re ligne de chaque jour.</summary>
        public static List<TimelineEvent> TimelineEvents(string html)
        {
            var events = new List<TimelineEvent>();
            var currentDate = "";
            foreach (Match row in TimelineRow.Matches(html ?? ""))
            {
                var rawDate = row.Groups[1].Value.Trim();
                var time = row.Groups[2].Value.Trim();
                var state = Tags.Replace(row.Groups[3].Value, "").Trim();
                var source = Tags.Replace(row.Groups[4].Value, "").Trim();
                var cap = Tags.Replace(row.Groups[5].Value, "").Trim();
                if (IsoDate.IsMatch(rawDate)) currentDate = rawDate.Trim();
                if (currentDate.Length == 0 || time.Length == 0) continue;
                DateTime dt;
                if (!DateTime.TryParseExact(currentDate + " " + time, "yyyy-MM-dd HH:mm:ss", Fmt.Inv, DateTimeStyles.None, out dt)) continue;
                events.Add(new TimelineEvent { DateTime = dt, Date = currentDate, Time = time, State = state, Source = source, Capacity = cap });
            }
            return events;
        }
    }
}
