using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OfbridgeLab.Battery.Engine
{
    /// <summary>Tout ce que le moteur 2.7.000 calcule à l'ouverture (avant le rafraîchissement de la charge).</summary>
    public sealed class BatteryAnalysis
    {
        public string SystemModel, DisplayModel;
        public List<BatteryInfo> Batteries = new List<BatteryInfo>();
        public int NbBatt { get { return Batteries.Count; } }

        public long DesignCap, FullCap, RefCap;
        public bool HealthEstimated;
        public DateTime? HealthRefDate;
        public double? Health;
        public bool NoBattery;

        public string Cycles;
        public bool CyclesEstimated, CyclesBattChanged;
        public int CyclesEst;
        public DateTime? CyclesFrom;
        public long CyclesEnergy;

        public long HistMax;
        public DateTime? HistMaxDate;
        public bool DesignVaries;

        public long? NominalMv;
        public long? InitialVoltNowMv;

        public double TypicalMw;
        public string TypicalInfo = "";
        /// <summary>3.0.004 : charge figée sur secteur et déconnexions de la batterie, lues dans « Recent usage ».</summary>
        public UsageAlerts UsageAlerts = new UsageAlerts();

        public List<TimelineDay> Timeline = new List<TimelineDay>();
        public List<WearPoint> Wear = new List<WearPoint>();
        public List<WearDrop> WearDrops = new List<WearDrop>();
        public double WearRef;
        public bool WearOK { get { return Wear.Count(p => !p.Partial) >= 2 && WearRef > 0; } }
        /// <summary>Nombre de relevés partiels de l'historique (écartés des calculs, gardés sur la courbe).</summary>
        public int PartialCount;

        // ── Textes (identiques au moteur PowerShell) ──────────────────────────────

        /// <summary>Get-FicheText : reconstruite à chaque nouvelle tension lue.</summary>
        public string FicheText(long? voltNowMv)
        {
            if (NbBatt <= 1)
            {
                var b = Batteries[0];
                var t = "• Fabricant : " + b.Mfg + "\n• Modèle : " + b.Name + "\n• Chimie : " + b.Chemistry;
                if (NominalMv.HasValue) t += "\n• Tension nominale : " + Fmt.Volt(NominalMv);
                return t + "\n• Tension actuelle : " + Fmt.Volt(voltNowMv);
            }
            var sb = new StringBuilder();
            sb.Append("• Batteries : ").Append(NbBatt).Append("   ·   ").Append(Fmt.Volt(voltNowMv)).Append('\n');
            int i = 1;
            foreach (var b in Batteries) { sb.Append("• B").Append(i).Append(" : ").Append(b.Mfg).Append(" · ").Append(b.Chemistry).Append('\n'); i++; }
            return sb.ToString().TrimEnd('\n');
        }

        public string FicheTitle { get { return NbBatt <= 1 ? "Fiche technique" : "Fiche technique · " + NbBatt + " batt."; } }

        public string CapText()
        {
            if (NbBatt <= 1)
            {
                Func<long, string> fmtCap = v => v > 0 ? Fmt.MWh(v) : "non communiquée";
                if (HealthEstimated)
                {
                    var usine = DesignCap > 0 ? "inconnue (firmware)" : "non communiquée";
                    return string.Format("• Usine : {0}\n• Référence : {1}\n• Actuelle : {2}\n• Cycles : {3}",
                        usine, fmtCap(RefCap), fmtCap(FullCap), Cycles);
                }
                return string.Format("• Usine : {0}\n• Actuelle : {1}\n• Cycles : {2}", fmtCap(DesignCap), fmtCap(FullCap), Cycles);
            }
            // Valeur manquante → « ? » dans le détail, total marqué incomplet (jamais une somme partielle muette)
            Func<long, string> fmtDet = v => v > 0 ? Fmt.N0(v) : "?";
            var totD = Batteries.Any(b => b.DesignCap <= 0) ? "incomplet" : Fmt.MWh(DesignCap);
            var totF = Batteries.Any(b => b.FullCap <= 0) ? "incomplet" : Fmt.MWh(FullCap);
            var detD = string.Join(" / ", Batteries.Select(b => fmtDet(b.DesignCap)));
            var detF = string.Join(" / ", Batteries.Select(b => fmtDet(b.FullCap)));
            return string.Format("• Usine (tot.) : {0}\n• Actuelle (tot.) : {1}\n• Détail usine : {2}\n• Détail act. : {3}\n• Cycles : {4}",
                totD, totF, detD, detF, Cycles);
        }

        /// <summary>Get-OldsInfoRows : présentation en paires libellé / valeur, sans perdre de valeur ni de qualificatif.</summary>
        public static List<InfoRow> ToRows(string text)
        {
            var rows = new List<InfoRow>();
            foreach (var line in (text ?? "").Split('\n'))
            {
                var clean = line.Trim().TrimStart('•').Trim();
                if (clean.Length == 0) continue;
                var pair = Regex.Split(clean, @"\s*:\s*");
                if (pair.Length >= 2)
                {
                    var idx = Regex.Match(clean, @"\s*:\s*");
                    var label = clean.Substring(0, idx.Index);
                    var value = clean.Substring(idx.Index + idx.Length);
                    var note = "";
                    if (label == "Cycles")
                    {
                        var m = Regex.Match(value, @"^(.+?)\s+(depuis le\s+.+)$");
                        if (m.Success) { value = m.Groups[1].Value; note = m.Groups[2].Value; }
                    }
                    rows.Add(new InfoRow { Label = label, Value = value, Note = note });
                }
                else rows.Add(new InfoRow { Label = "", Value = clean, Note = "" });
            }
            return rows;
        }

        public string HealthValueText
        {
            get
            {
                if (!Health.HasValue) return "N/D";
                return HealthEstimated ? Fmt.Le + " " + Fmt.Percent(Health) : Fmt.Percent(Health);
            }
        }

        public string HealthCaption { get { return HealthEstimated ? "Borne estimée à l'ouverture" : "Santé mesurée à l'ouverture"; } }

        public string HealthMissingMessage
        {
            get { return NoBattery ? "Aucune batterie détectée par Windows." : "Capacité nominale ou actuelle non fournie.\nSanté non calculable : voir le rapport détaillé."; }
        }

        /// <summary>Bulle « i » du bloc Santé (null si la santé n'est pas estimée).</summary>
        public string HealthTip()
        {
            if (!HealthEstimated) return null;
            var refWhen = HealthRefDate.HasValue ? "plus haut relevé connu, le " + Fmt.Date(HealthRefDate.Value) : "plus haut relevé connu";
            var lines = new List<string> { "SANTÉ ESTIMÉE", "" };
            if (DesignCap > 0)
            {
                lines.Add("La capacité d'origine déclarée par le firmware");
                lines.Add(string.Format("({0} mWh) est égale à la capacité actuelle :", Fmt.N0(DesignCap)));
                lines.Add("elle n'est pas fiable.");
            }
            else
            {
                lines.Add("Le firmware ne communique pas la capacité");
                lines.Add("d'origine de la batterie.");
            }
            lines.Add("");
            lines.Add(string.Format("Référence : {0} mWh", Fmt.N0(RefCap)));
            lines.Add(refWhen);
            lines.Add(string.Format("Capacité actuelle : {0} mWh", Fmt.N0(FullCap)));
            lines.Add("");
            lines.Add("Usure : au moins " + Fmt.Percent(Math.Round(100 - (Health ?? 0), 1)));
            lines.Add("Santé réelle : au plus " + Fmt.Percent(Health));
            return string.Join("\n", lines);
        }

        /// <summary>Bulle « i » de la carte Capacités (null si les cycles viennent du firmware).</summary>
        public string CyclesTip()
        {
            if (!CyclesEstimated || !CyclesFrom.HasValue) return null;
            return string.Join("\n", new[]
            {
                "CYCLES ESTIMÉS",
                "",
                "Le firmware ne communique pas le nombre de cycles.",
                "Estimation : énergie consommée sur batterie",
                "÷ capacité pleine (1 cycle = 1 batterie pleine",
                "consommée, même en plusieurs fois).",
                "",
                string.Format("Énergie consommée sur batterie : {0} mWh", Fmt.N0(CyclesEnergy)),
                CyclesEst < 1 ? "Cycles : moins de 1" : string.Format("Cycles : au moins {0}", CyclesEst),
                "",
                "Historique Windows à partir du " + Fmt.Date(CyclesFrom.Value) + (CyclesBattChanged ? " (batterie changée ou reconnectée)" : "") + " :",
                "les cycles d'avant ne sont pas connus.",
                "Valeur indicative, pas au cycle près."
            });
        }

        /// <summary>
        /// Verdict atelier. Seuils (brief 21/11) : ≥ 80 % BONNE, 60–79 % USÉE, &lt; 60 % À REMPLACER.
        /// Santé estimée = un MAXIMUM : on ne conclut que ce qui est prouvé.
        /// </summary>
        public Verdict GetVerdict()
        {
            if (!Health.HasValue) return null;
            var h = Health.Value;
            var rules = new List<string> { "Seuils (capacité actuelle ÷ capacité d'origine) :", "  Bonne : 80 % et plus", "  Usée : 60 à 79 %", "  À remplacer : moins de 60 %", "" };
            Verdict v;
            List<string> tip;
            if (!HealthEstimated)
            {
                if (h >= 80) v = new Verdict { Text = "BONNE", Severity = Severity.Success };
                else if (h >= 60) v = new Verdict { Text = "USÉE", Severity = Severity.Warning };
                else v = new Verdict { Text = "À REMPLACER", Severity = Severity.Error };
                tip = new List<string> { "VERDICT : " + v.Text, "" };
                tip.AddRange(rules);
                tip.Add("Santé réelle : " + Fmt.Percent(h));
            }
            else
            {
                if (h < 60) v = new Verdict { Text = "À REMPLACER", Severity = Severity.Error };
                else if (h < 80) v = new Verdict { Text = "USÉE", Severity = Severity.Warning };
                else v = new Verdict { Text = "À CONFIRMER", Severity = Severity.Info };
                tip = new List<string> { "VERDICT : " + v.Text, "" };
                tip.AddRange(rules);
                tip.Add("Santé réelle : au plus " + Fmt.Percent(h));
                if (h >= 80)
                    tip.AddRange(new[] { "", "La capacité d'origine n'est pas fiable : une santé", "d'au moins 80 % ne peut pas être confirmée.", "Tester l'autonomie réelle (décharge complète)." });
                else if (h >= 60)
                    tip.AddRange(new[] { "", "Usée au minimum : la santé réelle peut être", "plus basse (capacité d'origine non fiable)." });
            }
            v.Tip = string.Join("\n", tip);
            return v;
        }

        /// <summary>« À REMPLACER » → « À remplacer » (badge).</summary>
        public static string BadgeText(string verdict) { return Fmt.Sentence(verdict); }

        // ── Courbe d'usure : libellés ─────────────────────────────────────────────

        public string WearDetail
        {
            get { return WearOK ? string.Format("{0} relevés depuis le {1}", Wear.Count, Fmt.Date(Wear.First(p => !p.Partial).Date)) : ""; }
        }

        public string WearReferenceText
        {
            get
            {
                var refFmt = Fmt.N0(WearRef);
                var refTxt = HealthEstimated ? "Réf. " + refFmt + " mWh (plus haut relevé)" : "Réf. " + refFmt + " mWh (capacité d'origine)";
                return refTxt + " · " + Wear.Count + " relevés" + (PartialCount > 0 ? " (dont " + PartialCount + " partiel" + (PartialCount > 1 ? "s" : "") + ")" : "");
            }
        }

        public string WearDropText
        {
            get
            {
                if (WearDrops.Count == 0) return "Aucune chute brutale (≥ 10 points perdus en moins d'un mois)";
                var dd = WearDrops[WearDrops.Count - 1];
                var what = WearDrops.Count == 1 ? "Chute brutale" : WearDrops.Count + " chutes brutales, dernière";
                return string.Format("{0} {1} : {2} → {3} (-{4} pts)", Fmt.Down, what, Fmt.Date(dd.From.Date), Fmt.Date(dd.To.Date),
                    (dd.From.Percent - dd.To.Percent).ToString("0", Fmt.Inv));
            }
        }

        public static string WearPointTip(WearPoint p)
        {
            if (p.Partial)
                return "RELEVÉ PARTIEL DU " + Fmt.Date(p.Date) + "\n\n" +
                       string.Format("Capacité à pleine charge : {0} mWh\n\n", Fmt.N0(p.Capacity)) +
                       "La batterie n'était présente qu'une partie de la journée : Windows a moyenné ses capacités. " +
                       "Ce relevé est écarté de la référence, de la santé, des cycles et des chutes.";
            return "RELEVÉ DU " + Fmt.Date(p.Date) + "\n\n" +
                   string.Format("Capacité à pleine charge : {0} mWh\nSoit {1} % de la référence", Fmt.N0(p.Capacity), p.Percent.ToString("0.0", Fmt.Fr)) +
                   (p.Drop ? "\n\nChute brutale depuis le relevé précédent" : "");
        }
    }

    /// <summary>Portage des calculs d'ouverture du moteur 2.7.000. Fonctions pures : toutes les entrées sont fournies.</summary>
    public static class BatteryAnalyzer
    {
        /// <summary>Version du moteur PowerShell dont ce code est le portage (règles et textes identiques).</summary>
        /// <summary>Version du logiciel (3.0.000 : passage en .NET, décision Ofbridge Lab 01/12/2026). Règles, seuils et textes identiques à la 2.7.000 PowerShell.</summary>
        public const string EngineVersion = "3.0.005";

        static readonly string[] BadSerials = { "TO BE FILLED BY O.E.M.", "DEFAULT STRING", "0", "SYSTEM SERIAL NUMBER", "NONE", "N/A" };

        /// <param name="report">Rapports powercfg lus.</param>
        /// <param name="wmi">Données WMI lues au démarrage.</param>
        /// <param name="sharedReference">Lecture du fichier partagé pour une clé (null = aucune référence). Peut être null.</param>
        public static BatteryAnalysis Analyze(ReportData report, StartupSnapshot wmi, Func<string, SharedReference> sharedReference)
        {
            report = report ?? new ReportData();
            wmi = wmi ?? new StartupSnapshot();
            var a = new BatteryAnalysis();
            a.SystemModel = ReportParser.SystemModel(report.Html);
            a.DisplayModel = ReportParser.DisplayModel(a.SystemModel);

            // ── Extraction : une entrée par nœud <Battery> ─────────────────────────
            int k = 1;
            foreach (var xb in report.Batteries)
            {
                long cyc = Fmt.XmlInt(xb.CycleCount);   // 0 = non communiqué (HP : 0 dans tout l'historique), jamais « 0 cycle »
                var id = (xb.Id ?? "").Trim();
                a.Batteries.Add(new BatteryInfo
                {
                    Name = id.Length > 0 ? id : "Batterie " + k,
                    Mfg = Fmt.XmlText(xb.Manufacturer),
                    Chemistry = Fmt.XmlText(xb.Chemistry),
                    DesignCap = Fmt.XmlInt(xb.DesignCapacity),
                    FullCap = Fmt.XmlInt(xb.FullChargeCapacity),
                    Cycles = cyc > 0 ? cyc.ToString(Fmt.Inv) : "n.c.",
                    RawId = xb.Id ?? "", RawMfg = xb.Manufacturer ?? "", RawSerial = xb.SerialNumber ?? "",
                });
                k++;
            }
            // Rapport XML indisponible : une batterie générique par batterie vue par Windows (min. 1 pour l'affichage)
            if (a.Batteries.Count == 0)
            {
                int nbWin = Math.Max(1, wmi.Win32BatteryCount);
                for (int i = 1; i <= nbWin; i++)
                    a.Batteries.Add(new BatteryInfo { Name = "Batterie " + i, Mfg = Fmt.Dash, Chemistry = Fmt.Dash, Cycles = "n.c." });
            }
            int nbBatt = a.Batteries.Count;

            // ── Repli WMI : appariement par NOM, la position seulement si les listes ont la même taille ──
            bool sameCount = wmi.StaticData.Count == nbBatt;
            for (int i = 0; i < nbBatt; i++)
            {
                var b = a.Batteries[i];
                if (b.DesignCap > 0 && b.FullCap > 0) continue;
                var s = wmi.StaticData.FirstOrDefault(x => Fmt.EqI((x.DeviceName ?? "").Trim(), b.Name));
                if (s == null && sameCount) s = wmi.StaticData[i];
                if (b.DesignCap <= 0 && s != null && s.DesignedCapacity > 0) b.DesignCap = s.DesignedCapacity;
                if (b.FullCap <= 0)
                {
                    FullChargedRow f = s != null ? wmi.FullCharged.FirstOrDefault(x => Fmt.EqI(x.InstanceName, s.InstanceName)) : null;
                    if (f == null && wmi.FullCharged.Count == nbBatt) f = wmi.FullCharged[i];
                    if (f != null && f.FullChargedCapacity > 0) b.FullCap = f.FullChargedCapacity;
                }
            }

            // ── Garde-fou firmware : capacité d'origine non fiable ─────────────────
            // HP Spectre x360 (24/11/2026) : le firmware recopie la capacité actuelle dans DesignCapacity. Une vraie capacité
            // d'origine ne varie jamais : si elle vaut la capacité actuelle ET varie dans l'historique, elle est rejetée et la
            // référence devient le PLUS HAUT relevé connu (historique + fichier partagé). L'usure est alors un MINIMUM.
            var hist = report.History;
            // Relevés partiels (batterie présente une partie du jour : capacités moyennées) : écartés des calculs, gardés sur la courbe
            var partial = FindPartial(hist);
            a.PartialCount = partial.Count(x => x);
            a.DesignVaries = hist.Where((h, i) => !partial[i]).Select(h => Fmt.XmlInt(h.DesignCapacity)).Where(v => v > 0).Distinct().Count() > 1;
            for (int hx = 0; hx < hist.Count; hx++)
            {
                if (partial[hx]) continue;
                var h = hist[hx];
                foreach (var v in new[] { Fmt.XmlInt(h.DesignCapacity), Fmt.XmlInt(h.FullChargeCapacity) })
                {
                    if (v > a.HistMax) { a.HistMax = v; a.HistMaxDate = Fmt.ParseDate(h.StartDate); }
                }
            }

            foreach (var b in a.Batteries)
            {
                if (b.FullCap <= 0) continue;
                bool unreliable = (b.DesignCap <= 0) || (b.DesignCap == b.FullCap && a.DesignVaries);
                if (!unreliable) { b.RefCap = b.DesignCap; continue; }
                long refCap = b.FullCap; DateTime? refDate = null;
                var shared = sharedReference == null ? null : sharedReference(HistoryKey(wmi.Identity, b));
                if (shared != null && shared.MWh > refCap) { refCap = shared.MWh; refDate = shared.Date; }
                if (nbBatt == 1 && a.HistMax > refCap) { refCap = a.HistMax; refDate = a.HistMaxDate; }
                if (refCap > b.FullCap || b.DesignCap > 0) { b.RefCap = refCap; b.Estimated = true; b.RefDate = refDate; }
            }

            foreach (var b in a.Batteries)
                b.Health = (b.RefCap > 0 && b.FullCap > 0) ? Math.Min(100.0, Math.Round((double)b.FullCap / b.RefCap * 100, 1)) : (double?)null;

            // ── Agrégats pack ─────────────────────────────────────────────────────
            a.DesignCap = a.Batteries.Sum(b => b.DesignCap);
            a.FullCap = a.Batteries.Sum(b => b.FullCap);
            a.RefCap = a.Batteries.Sum(b => b.RefCap);
            a.HealthEstimated = a.Batteries.Any(b => b.Estimated);
            a.HealthRefDate = a.Batteries.Where(b => b.RefDate.HasValue).Select(b => b.RefDate).FirstOrDefault();
            // Plusieurs batteries : l'historique du rapport est celui du PACK — son plus haut relevé borne la référence totale
            if (nbBatt > 1 && a.HealthEstimated && a.HistMax > a.RefCap) { a.RefCap = a.HistMax; a.HealthRefDate = a.HistMaxDate; }
            var cyclesList = a.Batteries.Select(b => b.Cycles).ToList();
            a.Cycles = cyclesList.All(c => c == "n.c.") ? "non communiqué (firmware)" : string.Join(" / ", cyclesList);

            // ── Cycles estimés (firmware muet) : Σ énergie sur batterie ÷ capacité pleine de la période. MINIMUM. ──
            if (a.Cycles == "non communiqué (firmware)" && hist.Count > 0)
            {
                double sumCyc = 0; long sumE = 0; DateTime? from = null;
                for (int hi = 0; hi < hist.Count; hi++)
                {
                    if (partial[hi]) continue;   // capacités moyennées sur un jour incomplet : cycles = énergie ÷ capacité faussés
                    var h = hist[hi];
                    // Le drapeau BatteryChanged signale aussi une simple déconnexion : remise à zéro seulement s'il est confirmé
                    if (Fmt.IsFlagSet(h.BatteryChanged) && IsChangeConfirmed(hist, hi, partial)) { sumCyc = 0; sumE = 0; from = null; a.CyclesBattChanged = true; }
                    if (!from.HasValue) from = Fmt.ParseDate(h.LocalStartDate);
                    long e = Fmt.XmlInt(h.ActiveDcEnergy) + Fmt.XmlInt(h.CsDcEnergy);
                    long f = Fmt.XmlInt(h.FullChargeCapacity);
                    if (e > 0 && f > 0) { sumCyc += (double)e / f; sumE += e; }
                }
                if (sumE > 0 && from.HasValue)
                {
                    a.CyclesEstimated = true;
                    a.CyclesEst = (int)Math.Floor(sumCyc);
                    a.CyclesFrom = from;
                    a.CyclesEnergy = sumE;
                    a.Cycles = a.CyclesEst < 1
                        ? "< 1 depuis le " + Fmt.Date(from.Value)
                        : Fmt.Ge + " " + a.CyclesEst + " depuis le " + Fmt.Date(from.Value);
                }
            }

            // Santé pack : uniquement si TOUTES les batteries ont des capacités exploitables
            bool capsOK = a.Batteries.All(b => b.Health.HasValue);
            a.Health = (capsOK && a.RefCap > 0) ? Math.Min(100.0, Math.Round((double)a.FullCap / a.RefCap * 100, 1)) : (double?)null;
            a.NoBattery = wmi.Win32BatteryCount == 0;

            // ── Tension : nominale (BatteryStaticData admin, sinon Win32_PortableBattery), actuelle (Win32_Battery) ──
            var nom = wmi.StaticData.Where(x => x.DesignVoltage > 0).Select(x => x.DesignVoltage).ToList();
            if (nom.Count == 0) nom = wmi.PortableDesignVoltages.Where(x => x > 0).ToList();
            a.NominalMv = nom.Count > 0 ? nom[0] : (long?)null;
            var now = wmi.Win32DesignVoltages.Where(x => x > 0).ToList();
            a.InitialVoltNowMv = now.Count > 0 ? now[0] : (long?)null;

            BuildTimeline(a, ReportParser.TimelineEvents(report.Html));
            BuildWear(a, hist, partial);
            BuildTypical(a, report.RecentUsage);
            a.UsageAlerts = UsageAlerts.FromRecentUsage(report.RecentUsage);
            return a;
        }

        /// <summary>
        /// Clé du contrat ofbridge.battery-history/1 : SHA-256 de « FABRICANT_PC|MODELE_PC|SERIE_PC|ID|FABRICANT|SERIE »
        /// normalisés (majuscules, espaces réduits). Jamais de numéro de série en clair. null si l'identité est inutilisable.
        /// </summary>
        public static string HistoryKey(SystemIdentity id, BatteryInfo b)
        {
            if (id == null || b == null) return null;
            var serN = Norm(id.BiosSerial);
            if (serN.Length == 0 || BadSerials.Contains(serN)) return null;
            var raw = string.Join("|", new[] { id.Manufacturer, id.Model, id.BiosSerial, b.RawId, b.RawMfg, b.RawSerial }.Select(Norm));
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                var sb = new StringBuilder(64);
                foreach (var x in hash) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }

        static string Norm(string s)
        {
            return Regex.Replace(s ?? "", @"\s+", " ").Trim().ToUpperInvariant();
        }

        // ── Timeline : 3 derniers jours du tableau « Recent usage » ──────────────────
        static void BuildTimeline(BatteryAnalysis a, List<TimelineEvent> events)
        {
            var byDate = new Dictionary<string, List<TimelineEvent>>();
            foreach (var ev in events)
            {
                List<TimelineEvent> l;
                if (!byDate.TryGetValue(ev.Date, out l)) { l = new List<TimelineEvent>(); byDate[ev.Date] = l; }
                l.Add(ev);
            }
            var dates = byDate.Keys.OrderBy(d => d, StringComparer.Ordinal).ToList();
            if (dates.Count > 3) dates = dates.Skip(dates.Count - 3).ToList();
            foreach (var date in dates)
            {
                var evs = byDate[date].OrderBy(e => e.DateTime).ToList();   // OrderBy est stable, comme Sort-Object
                var day = new TimelineDay { Date = DateTime.ParseExact(date, "yyyy-MM-dd", Fmt.Inv) };
                const double span = 86400.0;
                for (int i = 0; i < evs.Count; i++)
                {
                    var ev = evs[i];
                    var tStart = ev.DateTime;
                    bool last = i + 1 >= evs.Count;
                    var tEnd = last ? tStart.AddMinutes(15) : evs[i + 1].DateTime;
                    if (tEnd > day.Date.AddDays(1)) tEnd = day.Date.AddDays(1);
                    SegmentKind kind;
                    if (Fmt.EqI(ev.State, "Suspended")) kind = SegmentKind.Suspended;
                    else if (Fmt.EqI(ev.Source, "Battery")) kind = SegmentKind.Battery;
                    else if (Fmt.EqI(ev.Source, "AC")) kind = SegmentKind.AC;
                    else kind = SegmentKind.Unknown;
                    int durMin = Math.Max(1, (int)Math.Round((tEnd - tStart).TotalMinutes));
                    var durStr = durMin >= 60 ? (durMin / 60) + "h " + (durMin % 60) + "min" : durMin + "min";
                    day.Segments.Add(new TimelineSegment
                    {
                        Kind = kind,
                        StartFraction = (tStart - day.Date).TotalSeconds / span,
                        WidthFraction = (tEnd - tStart).TotalSeconds / span,
                        Tip = tStart.ToString("HH:mm:ss", Fmt.Inv) + " - " + tEnd.ToString("HH:mm:ss", Fmt.Inv) + "\n" +
                              "État : " + ev.State + " · Source : " + ev.Source + "\n" +
                              "Durée : " + durStr + (last ? " (fin estimée)" : "") + "\n" +
                              "Capacité : " + ev.Capacity,
                    });
                }
                a.Timeline.Add(day);
            }
        }

        // ── Courbe d'usure : capacité pleine de chaque relevé en % de la référence de la santé ──
        /// <summary>
        /// Drapeau BatteryChanged confirmé = changement réel de batterie : par rapport au relevé précédent, la capacité à pleine
        /// charge remonte d'au moins 10 % (une batterie neuve récupère de la capacité) ou la capacité d'origine change d'au moins 10 %.
        /// Une baisse seule ne confirme pas (relevé partiel possible). Sans relevé précédent exploitable : non confirmé.
        /// Les cycles estimés sont un minimum : ne pas remettre à zéro dans le doute reste du bon côté.
        /// </summary>
        internal static bool IsChangeConfirmed(List<RawHistoryEntry> hist, int index, bool[] partial)
        {
            const double jump = 0.10;
            var cur = hist[index];
            if (partial[index]) return false;
            for (int i = index - 1; i >= 0; i--)
            {
                if (partial[i]) continue;
                long pf = Fmt.XmlInt(hist[i].FullChargeCapacity), pd = Fmt.XmlInt(hist[i].DesignCapacity);
                if (pf <= 0 && pd <= 0) continue;
                long cf = Fmt.XmlInt(cur.FullChargeCapacity), cd = Fmt.XmlInt(cur.DesignCapacity);
                bool fullUp = pf > 0 && cf > 0 && cf >= pf * (1 + jump);
                bool designMoved = pd > 0 && cd > 0 && Math.Abs(cd - pd) >= pd * jump;
                return fullUp || designMoved;
            }
            return false;
        }

        /// <summary>
        /// Relevés partiels : la capacité d'origine d'un relevé est inférieure à la moitié de la médiane de l'historique
        /// (batterie présente une partie de la journée seulement, Windows moyenne : ZenBook UX325EA, 20 405 au lieu de 67 292 mWh).
        /// Il faut au moins 3 relevés avec capacité d'origine pour parler de médiane ; sinon aucun relevé n'est écarté.
        /// </summary>
        internal static bool[] FindPartial(List<RawHistoryEntry> hist)
        {
            var flags = new bool[hist.Count];
            var d = hist.Select(h => Fmt.XmlInt(h.DesignCapacity)).Where(v => v > 0).OrderBy(v => v).ToList();
            if (d.Count < 3) return flags;
            double median = d.Count % 2 == 1 ? d[d.Count / 2] : (d[d.Count / 2 - 1] + d[d.Count / 2]) / 2.0;
            for (int i = 0; i < hist.Count; i++)
            {
                long v = Fmt.XmlInt(hist[i].DesignCapacity);
                flags[i] = v > 0 && v < median * 0.5;
            }
            return flags;
        }

        static void BuildWear(BatteryAnalysis a, List<RawHistoryEntry> hist, bool[] partial)
        {
            for (int hx = 0; hx < hist.Count; hx++)
            {
                var h = hist[hx];
                long cap = Fmt.XmlInt(h.FullChargeCapacity);
                var d = Fmt.ParseDate(h.LocalStartDate);
                if (cap > 0 && d.HasValue) a.Wear.Add(new WearPoint { Date = d.Value, Capacity = cap, Changed = Fmt.IsFlagSet(h.BatteryChanged), Partial = partial[hx] });
            }
            var valid = a.Wear.Where(p => !p.Partial).ToList();   // relevés partiels : visibles sur la courbe, jamais comparés
            a.WearRef = a.RefCap > 0 ? a.RefCap : (valid.Count > 0 ? valid.Max(p => p.Capacity) : 0);
            if (a.WearRef <= 0) return;
            foreach (var p in a.Wear) p.Percent = Math.Round(p.Capacity / a.WearRef * 100, 1);
            // Chute CONFIRMÉE : ≥ 10 points en ≤ 31 jours, et les 2 relevés suivants restent ≥ 7 points sous le relevé d'avant.
            for (int i = 1; i < valid.Count; i++)
            {
                var pa = valid[i - 1]; var pb = valid[i];
                if (!pb.Changed && (pa.Percent - pb.Percent) >= 10 && (pb.Date - pa.Date).TotalDays <= 31)
                {
                    var next = valid.Skip(i + 1).Take(2).ToList();
                    bool kept = next.Count == 0 || !next.Any(n => (pa.Percent - n.Percent) < 7 || n.Changed);
                    if (kept) { pb.Drop = true; a.WearDrops.Add(new WearDrop { From = pa, To = pb }); }
                }
            }
        }

        // ── Consommation habituelle sur batterie (repli de l'autonomie) : sessions ACTIVES sur batterie ──
        static void BuildTypical(BatteryAnalysis a, List<RawUsageEntry> usage)
        {
            double eSum = 0, hSum = 0;
            foreach (var u in usage)
            {
                if (!Fmt.EqI(u.Ac, "0") || !Fmt.EqI(u.EntryType, "Active")) continue;
                long d, e;
                if (long.TryParse(u.Duration, out d) && long.TryParse(u.Discharge, out e) && d > 0 && e > 0)
                {
                    eSum += e; hSum += d / 36e9;   // Duration en unités de 100 ns
                }
            }
            if (hSum >= 0.5)
            {
                a.TypicalMw = eSum / hSum;
                a.TypicalInfo = string.Format(Fmt.Fr, "{0:N0} mWh sur {1:N1} h de batterie", eSum, hSum);
            }
        }
    }
}
