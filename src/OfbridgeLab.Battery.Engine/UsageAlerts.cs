using System;
using System.Collections.Generic;
using System.Linq;

namespace OfbridgeLab.Battery.Engine
{
    /// <summary>
    /// 3.0.004 (décision Ofbridge Lab du 06/12/2026, cas d'un Asus ZenBook UX325EA à batterie hors service) : ce que le tableau
    /// « Recent usage » du rapport révèle et qu'une lecture instantanée ne voit pas.
    /// - Charge figée : sur secteur, la capacité restante n'a pas bougé d'un mWh pendant des heures (ZenBook : 45 %,
    ///   7 654 mWh, du 24/11 au 01/12/2026), alors que Windows peut continuer à dire « en charge ».
    /// - Déconnexions : événements « Battery changed » (la batterie disparaît puis réapparaît : 4 en 7 jours sur le ZenBook).
    /// - Dernière présence : quand Windows ne voit plus de batterie, date et niveau du dernier relevé où elle était là.
    /// Fonctions pures : seules les entrées du rapport sont lues.
    /// </summary>
    public sealed class UsageAlerts
    {
        /// <summary>Durée minimale d'une charge figée dans l'historique pour l'annoncer dès l'ouverture.</summary>
        public const double StallHistoryHours = 3;
        /// <summary>Durée sans aucune variation de la capacité restante, en direct, avant « CHARGE BLOQUÉE ».</summary>
        public const double StallLiveMinutes = 10;
        public const int DisconnectWindowDays = 7;
        public const int DisconnectThreshold = 2;

        /// <summary>Charge figée sur secteur à la fin de l'historique (null si aucune).</summary>
        public int? StallPercent;
        public DateTime? StallSince;
        public long StallMWh;

        /// <summary>Événements « Battery changed » des 7 derniers jours de l'historique.</summary>
        public int Disconnects;
        public DateTime? LastDisconnect;

        /// <summary>Dernier relevé où une batterie était présente (capacités valides).</summary>
        public DateTime? LastSeen;
        public int? LastSeenPercent;

        public bool HasDisconnects { get { return Disconnects >= DisconnectThreshold; } }

        /// <summary>« Windows a vu la batterie se déconnecter 4 fois en 7 jours. » ou vide.</summary>
        public string DisconnectSentence
        {
            get
            {
                return HasDisconnects
                    ? "Windows a vu la batterie se déconnecter " + Disconnects + " fois en " + DisconnectWindowDays + " jours" +
                      (LastDisconnect.HasValue ? " (dernière fois le " + Fmt.Date(LastDisconnect.Value) + " à " + LastDisconnect.Value.ToString("HH:mm", Fmt.Inv) + ")." : ".")
                    : "";
            }
        }

        static string Norm(string s) { return (s ?? "").Replace(" ", "").Trim().ToLowerInvariant(); }

        public static UsageAlerts FromRecentUsage(List<RawUsageEntry> usage)
        {
            var r = new UsageAlerts();
            if (usage == null || usage.Count == 0) return r;
            var rows = usage
                .Select(u => new
                {
                    T = Fmt.ParseDate(u.LocalTimestamp),
                    Type = Norm(u.EntryType),
                    Ac = Fmt.EqI((u.Ac ?? "").Trim(), "1"),
                    C = Fmt.XmlInt(u.ChargeCapacity),
                    F = Fmt.XmlInt(u.FullChargeCapacity),
                })
                .Where(x => x.T.HasValue)
                .OrderBy(x => x.T.Value)   // OrderBy est stable : l'ordre du rapport est gardé à heure égale
                .ToList();
            if (rows.Count == 0) return r;
            var end = rows[rows.Count - 1].T.Value;   // en pratique : « Report generated »

            // Déconnexions sur les 7 derniers jours
            var changes = rows.Where(x => x.Type == "batterychanged" && x.T.Value >= end.AddDays(-DisconnectWindowDays)).ToList();
            r.Disconnects = changes.Count;
            if (changes.Count > 0) r.LastDisconnect = changes[changes.Count - 1].T;

            // Relevé valide : capacités présentes et cohérentes (le ZenBook a renvoyé 255 % : 43 421 / 17 030 mWh)
            Func<long, long, bool> valid = (c, f) => c > 0 && f > 0 && c <= f;
            var seen = rows.LastOrDefault(x => valid(x.C, x.F));
            if (seen != null) { r.LastSeen = seen.T; r.LastSeenPercent = (int)Math.Round(100.0 * seen.C / seen.F); }

            // Charge figée : en remontant depuis la fin, même capacité restante, toujours sur secteur.
            // Les relevés sans batterie ou incohérents ne coupent pas la série ; une mise en veille ne dit rien du secteur.
            // ChargeCapacity est la capacité au DÉBUT de chaque relevé : la durée d'un relevé seul ne prouve rien. La série
            // doit compter au moins deux relevés égaux, espacés de 3 h. « Report generated » porte la capacité au moment
            // du rapport : il compte (HP, 06/12/2026 : 74 % à 11:46 puis 100 % au rapport → pas de charge figée).
            bool started = false; long runC = 0, runF = 0; DateTime start = end, runEnd = end;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                var x = rows[i];
                if (x.Type == "batterychanged") continue;
                if (!valid(x.C, x.F)) continue;
                bool suspend = x.Type == "suspend" || x.Type == "suspended";
                if (!started)
                {
                    if (suspend) continue;
                    if (!x.Ac) break;
                    started = true; runC = x.C; runF = x.F; start = x.T.Value; runEnd = x.T.Value;
                    continue;
                }
                if (x.C != runC) break;
                if (!x.Ac && !suspend) break;
                start = x.T.Value;
            }
            if (started && (runEnd - start).TotalHours >= StallHistoryHours)
            {
                int pct = (int)Math.Round(100.0 * runC / runF);
                if (pct < ChargeMonitor.FullThreshold && !ChargeMonitor.InLimitZone(pct))
                {
                    r.StallPercent = pct; r.StallSince = start; r.StallMWh = runC;
                }
            }
            return r;
        }
    }
}
