using System;
using System.Collections.Generic;
using System.Linq;

namespace OfbridgeLab.Battery.Engine
{
    /// <summary>Une instance root\wmi\BatteryStatus (déjà filtrée : Active ≠ false).</summary>
    public sealed class StatusReading
    {
        public string InstanceName;
        public long RemainingCapacity;
        public long Voltage;
        public bool PowerOnline, Charging, Discharging;
        /// <summary>Valeurs brutes (null si absentes). -2147483648 = « inconnu » sous Windows.</summary>
        public long? ChargeRate, DischargeRate;
    }

    /// <summary>Une instance Win32_Battery (repli).</summary>
    public sealed class Win32BatteryReading
    {
        public int EstimatedChargeRemaining;
        public int BatteryStatus;
        public long DesignVoltage;
    }

    /// <summary>Lectures en direct. Isolées pour que les tests simulent sur batterie, décharge sur secteur, limite de charge.</summary>
    public interface ILiveBatterySource
    {
        List<StatusReading> ReadStatus();
        List<Win32BatteryReading> ReadWin32();
    }

    /// <summary>3.0.004 : ChargeStalled (charge figée sur secteur) et BatteryLost (batterie présente récemment, plus vue).</summary>
    public enum ChargeKind { NoBattery, Unavailable, Charging, AcDischarge, Full, ChargeLimit, NotCharging, OnBattery, ChargeStalled, BatteryLost }

    public enum ChargeTone { Text, Muted, Accent, Success, Warning, Error }

    /// <summary>Résultat d'un rafraîchissement (toutes les 5 s).</summary>
    public sealed class ChargeUpdate
    {
        /// <summary>Texte exact du moteur 2.7.000, ex. « 82 %   EN CHARGE  ·  2 batt. ».</summary>
        public string DisplayText;
        public ChargeKind Kind;
        public ChargeTone Tone;
        /// <summary>Pourcentage (null pour « AUCUNE BATTERIE DÉTECTÉE » et « NIVEAU DE CHARGE INDISPONIBLE »).</summary>
        public int? Percent;
        /// <summary>État sans le pourcentage, ex. « EN CHARGE  ·  2 batt. ».</summary>
        public string Status = "";
        /// <summary>Explication détaillée de l'état (vide si aucune).</summary>
        public string Tip = "";
        /// <summary>« ▲ 45,2 W  ·  pleine dans ≈ 0 h 42 » ou vide.</summary>
        public string PowerText = "";
        /// <summary>firmware | mesure | habituel | null.</summary>
        public string PowerSource;
        public string PowerTip = "";
        /// <summary>Vrai une seule fois à l'arrivée en « CHARGÉE · SECTEUR » (si le son est activé).</summary>
        public bool Beep;
        /// <summary>Nouvelle tension actuelle lue (null si inchangée) : la fiche technique est alors reconstruite.</summary>
        public long? NewVoltageMv;
    }

    /// <summary>Portage de Update-Charge (moteur 2.7.000). Garde l'état entre deux lectures (lissage, paliers, bip).</summary>
    public sealed class ChargeMonitor
    {
        public const int FullThreshold = 97;   // beaucoup de firmwares plafonnent à 97–99 % en fin de charge

        readonly List<FullChargedRow> _fcCache;
        readonly double _typicalMw;
        readonly string _typicalInfo;
        readonly Func<DateTime> _now;

        readonly List<double> _rateHist = new List<double>();
        readonly List<Tuple<DateTime, double>> _stepLog = new List<Tuple<DateTime, double>>();
        bool? _lastOnAC;
        int _acDischargeHits;
        bool _hasBeeped;
        long? _voltNowMv;

        public bool SoundOn { get; set; }

        /// <summary>Résumé de « Recent usage » (charge figée, déconnexions, dernière présence). Vide par défaut.</summary>
        public UsageAlerts Alerts { get; set; }

        /// <summary>Zones des modes de préservation constructeur (≈ 60 % et ≈ 80 %) : une charge immobile y est normale.</summary>
        public static bool InLimitZone(int charge)
        {
            return (charge >= 55 && charge <= 61) || (charge >= 77 && charge <= 81);
        }

        // Charge bloquée en direct : dernière valeur de la capacité restante et heure de son dernier changement
        double? _remRef;
        DateTime _remRefTime;
        // Charge figée lue dans l'historique : valable tant que la capacité n'a pas bougé depuis la 1re lecture
        double? _firstRem;
        bool _histStallOff;

        /// <param name="fullChargedCache">BatteryFullChargedCapacity, lue une seule fois (ne varie pas en cours de session).</param>
        public ChargeMonitor(List<FullChargedRow> fullChargedCache, double typicalMw, string typicalInfo, long? initialVoltNowMv, Func<DateTime> now = null)
        {
            _fcCache = fullChargedCache ?? new List<FullChargedRow>();
            _typicalMw = typicalMw;
            _typicalInfo = typicalInfo ?? "";
            _voltNowMv = initialVoltNowMv;
            _now = now ?? (() => DateTime.Now);
            SoundOn = true;
        }

        /// <summary>Get-ValidRate : puissance en mW, ou null si inconnue (0x80000000, 0x7FFFFFFF, négatif).</summary>
        public static long? ValidRate(long? v)
        {
            if (v.HasValue && v.Value >= 0 && v.Value < 2147483647) return v.Value;
            return null;
        }

        public ChargeUpdate Update(ILiveBatterySource source)
        {
            var u = new ChargeUpdate();
            var st = source.ReadStatus() ?? new List<StatusReading>();
            // Charge pondérée par capacité sur les MÊMES batteries (appariées par InstanceName)
            var ids = st.Select(s => s.InstanceName ?? "").ToList();
            double remSum = st.Sum(s => (double)s.RemainingCapacity);
            double fullSum = _fcCache.Where(f => ids.Any(i => Fmt.EqI(i, f.InstanceName))).Sum(f => (double)f.FullChargedCapacity);
            // Win32_Battery en repli dès que le calcul pondéré est impossible
            var wmi = !(remSum > 0 && fullSum > 0) ? (source.ReadWin32() ?? new List<Win32BatteryReading>()) : new List<Win32BatteryReading>();

            // Tension EN DIRECT (BatteryStatus.Voltage, sinon Win32_Battery.DesignVoltage = tension actuelle)
            long? mv = st.Where(s => s.Voltage > 0).Select(s => (long?)s.Voltage).FirstOrDefault();
            if (!mv.HasValue) mv = wmi.Where(w => w.DesignVoltage > 0).Select(w => (long?)w.DesignVoltage).FirstOrDefault();
            if (mv.HasValue && mv != _voltNowMv) { _voltNowMv = mv; u.NewVoltageMv = mv; }

            var al = Alerts ?? new UsageAlerts();
            if (st.Count == 0 && wmi.Count == 0)
            {
                // Batterie vue dans les 7 derniers jours de l'historique : ce n'est pas un PC sans batterie, elle a disparu
                if (al.LastSeen.HasValue && al.LastSeen.Value >= _now().AddDays(-UsageAlerts.DisconnectWindowDays))
                {
                    var lines = new List<string>
                    {
                        "BATTERIE NON DÉTECTÉE", "",
                        "Windows ne voit plus la batterie, alors qu'elle était",
                        "présente le " + Fmt.Date(al.LastSeen.Value) + " à " + al.LastSeen.Value.ToString("HH:mm", Fmt.Inv) +
                            (al.LastSeenPercent.HasValue ? " (" + al.LastSeenPercent.Value + " %)." : "."), "",
                        "Causes possibles : batterie hors service coupée par sa",
                        "protection interne, connecteur ou nappe débranchés.",
                    };
                    if (al.HasDisconnects) { lines.Add(""); lines.Add(al.DisconnectSentence); }
                    return Set(u, "BATTERIE NON DÉTECTÉE", ChargeKind.BatteryLost, ChargeTone.Error, null, "", string.Join("\n", lines));
                }
                return Set(u, "AUCUNE BATTERIE DÉTECTÉE", ChargeKind.NoBattery, ChargeTone.Muted, null, "", "");
            }
            int nb = Math.Max(st.Count, wmi.Count);
            var suffix = nb > 1 ? Fmt.Sep + nb + " batt." : "";

            int charge;
            if (remSum > 0 && fullSum > 0) charge = (int)Math.Min(100.0, Math.Round(remSum / fullSum * 100));
            else if (wmi.Count > 0) charge = (int)Math.Round(wmi.Average(w => (double)w.EstimatedChargeRemaining));
            else return Set(u, "NIVEAU DE CHARGE INDISPONIBLE", ChargeKind.Unavailable, ChargeTone.Muted, null, "", "");

            // Secteur et charge réelle : deux informations distinctes
            long? chgRate = null, disRate = null;
            bool onAC, isCharging, isDischarging = false;
            if (st.Count > 0)
            {
                onAC = st.Any(s => s.PowerOnline);
                isCharging = st.Any(s => s.Charging || (ValidRate(s.ChargeRate) ?? 0) > 0);
                var cr = st.Select(s => ValidRate(s.ChargeRate)).Where(x => x.HasValue).ToList();
                var dr = st.Select(s => ValidRate(s.DischargeRate)).Where(x => x.HasValue).ToList();
                if (cr.Count > 0) chgRate = cr.Sum(x => x.Value);
                if (dr.Count > 0) disRate = dr.Sum(x => x.Value);
                isDischarging = st.Any(s => s.Discharging) || (disRate.HasValue && disRate.Value >= 1000);
                // Fin de charge : « Charging » reste vrai avec 0 W une fois plein (HP à 99 %) → sinon jamais de bip
                if (isCharging && charge >= FullThreshold && chgRate.HasValue && chgRate.Value == 0) isCharging = false;
            }
            else
            {
                // Repli Win32_Battery : 2 = secteur (charge NON garantie), 3 = pleine, 6–9 = en charge, 1 = décharge
                var codes = wmi.Select(w => w.BatteryStatus).ToList();
                isCharging = codes.Any(c => c >= 6 && c <= 9);
                onAC = isCharging || codes.Any(c => c == 2 || c == 3);
            }

            // Lissage sur les 3 dernières mesures ; remis à zéro quand on branche / débranche
            if (_lastOnAC != onAC) { _rateHist.Clear(); _stepLog.Clear(); _acDischargeHits = 0; _lastOnAC = onAC; _remRef = null; }

            // ── Charge bloquée (3.0.004) ──
            // Historique : charge figée depuis des heures au même niveau → annoncée dès l'ouverture, tant que rien ne bouge.
            // Direct : sur secteur, Windows dit « en charge » sans puissance mesurée, et la capacité restante ne varie pas
            // d'un mWh pendant 10 min. La zone 60 / 80 % (préservation constructeur) n'est jamais signalée.
            DateTime nowT = _now();
            if (!_firstRem.HasValue) _firstRem = remSum;
            if (remSum != _firstRem.Value || !onAC) _histStallOff = true;
            if (!_remRef.HasValue || remSum != _remRef.Value) { _remRef = remSum; _remRefTime = nowT; }
            double frozenMin = (nowT - _remRefTime).TotalMinutes;
            bool firmwarePower = chgRate.HasValue && chgRate.Value > 0;
            bool histStall = !_histStallOff && al.StallPercent.HasValue && Math.Abs(charge - al.StallPercent.Value) <= 1;
            bool liveStall = remSum > 0 && isCharging && !firmwarePower && frozenMin >= UsageAlerts.StallLiveMinutes;
            bool stalled = onAC && !isDischarging && charge < FullThreshold && !InLimitZone(charge) && (histStall || liveStall);
            double? signed = null;
            if (isCharging && chgRate.HasValue && chgRate.Value > 0) signed = chgRate.Value;
            else if (!isCharging && disRate.HasValue && disRate.Value > 0) signed = -(double)disRate.Value;
            if (signed.HasValue) { _rateHist.Add(signed.Value); while (_rateHist.Count > 3) _rateHist.RemoveAt(0); }
            else _rateHist.Clear();
            double? avg = _rateHist.Count > 0 ? _rateHist.Average() : (double?)null;
            string src = avg.HasValue ? "firmware" : null;

            // Repli 1 — puissance MESURÉE : variation de la capacité restante entre deux paliers de jauge (≥ 2 min)
            if (remSum > 0 && (_stepLog.Count == 0 || _stepLog[_stepLog.Count - 1].Item2 != remSum))
            {
                _stepLog.Add(Tuple.Create(_now(), remSum));
                while (_stepLog.Count > 12) _stepLog.RemoveAt(0);
            }
            if (!avg.HasValue && _stepLog.Count >= 3)
            {
                var first = _stepLog[1]; var last = _stepLog[_stepLog.Count - 1];   // 1re entrée = 1re lecture, pas un changement
                double hrs = (last.Item1 - first.Item1).TotalHours;
                if (hrs >= 2.0 / 60)
                {
                    double p = (last.Item2 - first.Item2) / hrs;   // mW, + charge / − décharge
                    if ((isCharging && p > 0) || (!isCharging && p < 0)) { avg = p; src = "mesure"; }
                }
            }
            // Repli 2 — sur batterie, avant toute mesure : consommation HABITUELLE tirée du rapport
            if (!avg.HasValue && !onAC && !isCharging && _typicalMw > 0) { avg = -_typicalMw; src = "habituel"; }

            var pTxt = "";
            var approx = src == "firmware" ? "" : Fmt.Approx + " ";
            if (avg.HasValue && avg.Value > 0 && isCharging)
            {
                var w = (avg.Value / 1000).ToString("0.0", Fmt.Fr);
                var left = Fmt.Duration((fullSum - remSum) / avg.Value);
                pTxt = Fmt.Up + " " + approx + w + " W" + (fullSum > 0 && left != null ? Fmt.Sep + "pleine dans " + Fmt.Approx + " " + left : "");
            }
            else if (avg.HasValue && avg.Value < 0)
            {
                var w = (-avg.Value / 1000).ToString("0.0", Fmt.Fr);
                var left = Fmt.Duration(remSum / -avg.Value);
                var tag = src == "habituel" ? " habituels" : "";
                pTxt = Fmt.Down + " " + approx + w + " W" + tag + (remSum > 0 && left != null && !onAC ? Fmt.Sep + "autonomie " + Fmt.Approx + " " + left : "");
            }
            u.PowerText = pTxt;
            u.PowerSource = pTxt.Length > 0 ? src : null;
            u.PowerTip = PowerTip(u.PowerSource);
            // Déconnexions répétées : affichées sur la ligne de puissance quand elle est libre, sinon dans sa bulle
            if (al.HasDisconnects)
            {
                var dTip = "DÉCONNEXIONS DE LA BATTERIE\n\n" + al.DisconnectSentence +
                           "\n\nCauses possibles : connecteur ou nappe de la batterie,\nprotection interne qui coupe une batterie en fin de vie.";
                if (pTxt.Length == 0) { u.PowerText = "⚠ Batterie déconnectée " + al.Disconnects + " fois en " + UsageAlerts.DisconnectWindowDays + " jours"; u.PowerTip = dTip; }
                else u.PowerTip = (u.PowerTip ?? "") + (string.IsNullOrEmpty(u.PowerTip) ? "" : "\n\n") + dTip;
            }

            // Secteur + décharge 3 lectures de suite (≈ 15 s) : chargeur sous-dimensionné, câble USB-C trop faible
            if (onAC && isDischarging && !isCharging) _acDischargeHits++; else _acDischargeHits = 0;

            if (stalled && _acDischargeHits < 3)
            {
                var lines = new List<string> { "CHARGE BLOQUÉE", "" };
                if (histStall && al.StallSince.HasValue)
                {
                    lines.Add("La charge reste à " + al.StallPercent.Value + " % sur secteur depuis le " + Fmt.Date(al.StallSince.Value));
                    lines.Add("à " + al.StallSince.Value.ToString("HH:mm", Fmt.Inv) + " (historique de Windows), sans varier d'un mWh.");
                }
                else
                {
                    lines.Add("La charge n'a pas bougé depuis " + (int)Math.Floor(frozenMin) + " min sur secteur,");
                    lines.Add("alors que Windows indique « en charge ».");
                }
                lines.AddRange(new[]
                {
                    "",
                    "Causes possibles : batterie hors service (cellules ou",
                    "protection interne), circuit de charge défaillant.", "",
                    "À vérifier : santé de la batterie, chargeur d'origine,",
                    "et si la batterie a gonflé (coque ou pavé tactile bombés).",
                    "Si une limite de charge est réglée sur cette valeur,",
                    "ce n'est pas une panne.",
                });
                if (al.HasDisconnects) { lines.Add(""); lines.Add(al.DisconnectSentence); }
                Set(u, charge + " %   BRANCHÉ · CHARGE BLOQUÉE" + suffix, ChargeKind.ChargeStalled, ChargeTone.Error, charge, "BRANCHÉ · CHARGE BLOQUÉE" + suffix, string.Join("\n", lines));
                _hasBeeped = false;
            }
            else if (isCharging)
            {
                Set(u, charge + " %   EN CHARGE" + suffix, ChargeKind.Charging, ChargeTone.Accent, charge, "EN CHARGE" + suffix, "");
                _hasBeeped = false;
            }
            else if (_acDischargeHits >= 3)
            {
                Set(u, charge + " %   SE DÉCHARGE SUR SECTEUR" + suffix, ChargeKind.AcDischarge, ChargeTone.Error, charge, "SE DÉCHARGE SUR SECTEUR" + suffix, string.Join("\n", new[]
                {
                    "SE DÉCHARGE SUR SECTEUR", "",
                    "Le chargeur est branché mais la batterie se vide :",
                    "il ne fournit pas assez de puissance pour le PC.", "",
                    "À vérifier :",
                    "  - chargeur d'origine (puissance en W suffisante)",
                    "  - câble USB-C compatible charge rapide (PD)",
                    "  - connecteur de charge du PC"
                }));
                _hasBeeped = false;
            }
            else if (onAC && charge >= FullThreshold)
            {
                Set(u, charge + " %   CHARGÉE · SECTEUR" + suffix, ChargeKind.Full, ChargeTone.Success, charge, "CHARGÉE · SECTEUR" + suffix, "");
                if (!_hasBeeped)
                {
                    // hasBeeped passe à vrai même en muet : réactiver le son ne déclenche pas un bip tardif
                    u.Beep = SoundOn;
                    _hasBeeped = true;
                }
            }
            else if (onAC && ((charge >= 55 && charge <= 61) || (charge >= 77 && charge <= 81)))
            {
                // Mode « conservation » constructeur (≈ 60 % ou 80 %) : fréquent et sans gravité → ambre
                Set(u, charge + " %   BRANCHÉ · LIMITE DE CHARGE ?" + suffix, ChargeKind.ChargeLimit, ChargeTone.Warning, charge, "BRANCHÉ · LIMITE DE CHARGE ?" + suffix, string.Join("\n", new[]
                {
                    "LIMITE DE CHARGE PROBABLE", "",
                    "Branché, la batterie ne charge pas et reste vers",
                    "60 % ou 80 % : c'est en général un mode de",
                    "préservation du constructeur (ex. HP Battery Care,",
                    "Lenovo Conservation, Asus Battery Health Charging).", "",
                    "Sans gravité. Si aucun mode n'est activé : vérifier",
                    "le chargeur et la batterie."
                }));
                _hasBeeped = false;
            }
            else if (onAC)
            {
                Set(u, charge + " %   BRANCHÉ · NE CHARGE PAS" + suffix, ChargeKind.NotCharging, ChargeTone.Error, charge, "BRANCHÉ · NE CHARGE PAS" + suffix, string.Join("\n", new[]
                {
                    "BRANCHÉ · NE CHARGE PAS", "",
                    "Le chargeur est branché, la batterie ne se vide pas",
                    "mais ne charge pas non plus.", "",
                    "Causes possibles : chargeur trop faible, limite de",
                    "charge du constructeur réglée sur une autre valeur,",
                    "batterie ou circuit de charge défaillant."
                }));
                _hasBeeped = false;
            }
            else
            {
                Set(u, charge + " %   SUR BATTERIE" + suffix, ChargeKind.OnBattery, ChargeTone.Warning, charge, "SUR BATTERIE" + suffix, "");
                _hasBeeped = false;
            }
            return u;
        }

        static ChargeUpdate Set(ChargeUpdate u, string text, ChargeKind kind, ChargeTone tone, int? pct, string status, string tip)
        {
            u.DisplayText = text; u.Kind = kind; u.Tone = tone; u.Percent = pct; u.Status = status; u.Tip = tip ?? "";
            if (!pct.HasValue) { u.PowerText = ""; u.PowerSource = null; u.PowerTip = ""; }
            return u;
        }

        string PowerTip(string src)
        {
            switch (src)
            {
                case "firmware": return "PUISSANCE\n\nDonnée par la batterie (firmware), moyenne des 3 dernières lectures (15 s).";
                case "mesure": return "PUISSANCE MESURÉE\n\nLe firmware ne donne pas la puissance : elle est calculée à partir\nde la baisse (ou de la hausse) de la charge restante,\nentre deux paliers de la jauge. Valeur approchée.";
                case "habituel": return "CONSOMMATION HABITUELLE\n\nLe firmware ne donne pas la puissance. En attendant une mesure\n(2 à 5 min sur batterie), l'autonomie est calculée avec la\nconsommation moyenne de ce PC sur batterie, tirée du rapport\nWindows (" + _typicalInfo + ").\n\nElle dépend de l'usage : valeur indicative.";
                default: return "";
            }
        }
    }
}
