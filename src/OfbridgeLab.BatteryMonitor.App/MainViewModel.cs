using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Media;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using OfbridgeLab.Battery.Engine;
using OfbridgeLab.Battery.Engine.Sources;
using OfbridgeLab.Olds.Wpf;
using ChipSeverity = OfbridgeLab.Olds.Wpf.Controls.Severity;

namespace OfbridgeLab.BatteryMonitor.App
{
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            Raise(name);
            return true;
        }

        protected void Raise(string name)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }
    }

    public sealed class AccordionHeader
    {
        public string Title { get; set; }
        public string Detail { get; set; }
        /// <summary>Icône Phosphor (icon.* des ressources générées).</summary>
        public System.Windows.Media.Geometry Icon { get; set; }
    }

    /// <summary>
    /// Présentation uniquement : toutes les valeurs, seuils et textes viennent du moteur (OfbridgeLab.Battery.Engine).
    /// </summary>
    public sealed class MainViewModel : ObservableObject
    {
        /// <summary>Version au format Ofbridge MAJEUR.MINEUR.ITERATION (ex. 3.0.000), lue telle quelle dans VERSION via InformationalVersion.</summary>
        public static readonly string AppVersion = ReadAppVersion();
        static string ReadAppVersion()
        {
            var a = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                typeof(MainViewModel).Assembly, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
            var v = a == null ? null : a.InformationalVersion;
            if (!string.IsNullOrEmpty(v)) { int plus = v.IndexOf('+'); return plus > 0 ? v.Substring(0, plus) : v; }
            return typeof(MainViewModel).Assembly.GetName().Version.ToString(3);
        }

        readonly WmiReader _wmi = new WmiReader();
        readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        ChargeMonitor _monitor;
        bool _refreshing;

        public MainViewModel()
        {
            _timer.Tick += async (s, e) => await RefreshChargeAsync();
            App.Theme.Changed += (s, e) => RaiseThemeLabels();
        }

        // ── Chargement (powercfg ≈ 4 s : la fenêtre s'affiche tout de suite avec un état d'attente) ──
        bool _isLoading = true;
        public bool IsLoading { get { return _isLoading; } private set { Set(ref _isLoading, value); } }

        string _deviceModel = "Lecture du rapport batterie…";
        public string DeviceModel { get { return _deviceModel; } private set { Set(ref _deviceModel, value); } }

        BatteryAnalysis _analysis;
        public BatteryAnalysis Analysis { get { return _analysis; } private set { Set(ref _analysis, value); } }

        public async Task LoadAsync()
        {
            StartupSnapshot snap = null;
            var analysis = await Task.Run(() =>
            {
                var report = PowerCfgReport.Generate();
                snap = _wmi.ReadStartup();
                var paths = SharedHistoryReader.DefaultPaths(App.AppDirectory).ToList();
                return BatteryAnalyzer.Analyze(report, snap, key => SharedHistoryReader.Read(key, paths));
            });
            Analysis = analysis;
            DeviceModel = analysis.DisplayModel;
            _voltNowMv = analysis.InitialVoltNowMv;
            // Capacités pleines : ne varient pas en cours de session → lues une seule fois
            _monitor = new ChargeMonitor(snap.FullCharged, analysis.TypicalMw, analysis.TypicalInfo, analysis.InitialVoltNowMv) { SoundOn = _soundOn, Alerts = analysis.UsageAlerts };
            FillStatic(analysis);
            IsLoading = false;
            await RefreshChargeAsync();   // 1er affichage immédiat
            _timer.Start();
        }

        public void Stop() { _timer.Stop(); }

        // ── Santé ─────────────────────────────────────────────────────────────────
        public bool HealthAvailable { get; private set; }
        public string HealthValueText { get; private set; }
        public string HealthCaption { get; private set; }
        public double HealthGauge { get; private set; }
        public bool HealthUnreliable { get; private set; }
        public string HealthMissingMessage { get; private set; }
        public string HealthTip { get; private set; }
        public bool HasVerdict { get; private set; }
        public string VerdictText { get; private set; }
        public ChipSeverity VerdictSeverity { get; private set; }
        public string VerdictTip { get; private set; }
        /// <summary>Icône de la puce de verdict : point d'interrogation pour « À confirmer », sinon celle de la gravité.</summary>
        public System.Windows.Media.Geometry VerdictIcon { get; private set; }
        /// <summary>Infobulle courte de la puce de verdict (au survol).</summary>
        public string VerdictHoverTip { get; private set; }
        /// <summary>Un seul « i » par tuile : explication de la santé + critères du verdict, dans une même bulle.</summary>
        public string HealthInfoTip { get; private set; }

        // ── Cartes ────────────────────────────────────────────────────────────────
        public string FicheTitle { get; private set; }
        List<InfoRow> _ficheRows = new List<InfoRow>();
        public List<InfoRow> FicheRows { get { return _ficheRows; } private set { Set(ref _ficheRows, value); } }
        public List<InfoRow> CapRows { get; private set; }
        public string CyclesTip { get; private set; }

        // ── Graphiques ────────────────────────────────────────────────────────────
        public List<TimelineDay> Timeline { get; private set; }
        public AccordionHeader TimelineHeader { get; private set; }
        public bool WearAvailable { get; private set; }
        public AccordionHeader WearHeader { get; private set; }

        // ── Graphiques : fenêtre centrale (0.1.3, décision Ofbridge Lab du 01/12/2026) ──────
        // Le graphique s'ouvre dans une couche posée au centre de l'application, avec onglets, Fermer et Échap.
        // La fenêtre ne change plus de taille : plus de panneau latéral ni d'ouverture en dessous.
        public const string ChartTimeline = "timeline";
        public const string ChartWear = "wear";
        /// <summary>La fenêtre centrale sert aussi à l'« À propos » (même règle : Fermer, Échap, clic sur le fond).</summary>
        public const string ViewAbout = "about";

        string _chartView = "";
        /// <summary>Graphique affiché : "" (aucun), "timeline" ou "wear".</summary>
        public string ChartView
        {
            get { return _chartView; }
            set
            {
                var v = value ?? "";
                if (v == ChartWear && !WearAvailable) return;
                if (Set(ref _chartView, v)) foreach (var p in new[] { "ChartOpen", "ChartHeader", "ShowTimeline", "ShowWear", "ShowAbout", "ShowCharts" }) Raise(p);
            }
        }
        public bool ChartOpen { get { return _chartView.Length > 0; } }
        public bool ShowTimeline { get { return _chartView == ChartTimeline; } }
        public bool ShowWear { get { return _chartView == ChartWear; } }
        public bool ShowAbout { get { return _chartView == ViewAbout; } }
        /// <summary>Onglets et graphiques visibles (fenêtre centrale ouverte sur un graphique, pas sur l'« À propos »).</summary>
        public bool ShowCharts { get { return ShowTimeline || ShowWear; } }
        public AccordionHeader ChartHeader { get { return ShowAbout ? AboutHeader : _chartView == ChartWear ? WearHeader : TimelineHeader; } }

        public void CloseChart() { ChartView = ""; }

        static System.Windows.Media.Geometry Icon(string name)
        {
            return System.Windows.Application.Current.TryFindResource("icon." + name) as System.Windows.Media.Geometry;
        }

        /// <summary>Texte du survol de la puce de verdict. Reprend les seuils du moteur (80 / 60), sans en ajouter.</summary>
        static string VerdictHover(Verdict v, bool estimated)
        {
            string s;
            if (v.Severity == Severity.Info)
                s = "Capacité d'origine non fiable : une santé d'au moins 80 % ne peut pas être confirmée.";
            else if (v.Severity == Severity.Success) s = "Capacité actuelle d'au moins 80 % de la capacité d'origine.";
            else if (v.Severity == Severity.Warning) s = estimated ? "Capacité actuelle sous 80 % de la capacité d'origine, au minimum (origine non fiable)." : "Capacité actuelle entre 60 et 79 % de la capacité d'origine.";
            else s = "Capacité actuelle sous 60 % de la capacité d'origine.";
            return s + "\nCliquer pour le détail et les critères.";
        }

        /// <summary>Réunit deux explications du moteur dans une seule bulle ; la 2e garde son titre, remis en minuscules.</summary>
        static string CombineTips(string first, string second)
        {
            if (string.IsNullOrEmpty(first)) return second ?? "";
            if (string.IsNullOrEmpty(second)) return first;
            var lines = second.Replace("\r", "").Split('\n');
            lines[0] = Fmt.Sentence(lines[0].Trim());
            return first + "\n\n" + string.Join("\n", lines);
        }

        /// <summary>Survol de la puce de charge : explication du moteur quand elle existe, sinon une phrase courte.</summary>
        static string ChargeHover(ChargeKind k, string tip)
        {
            if (!string.IsNullOrEmpty(tip))
            {
                var lines = tip.Replace("\r", "").Split('\n');
                lines[0] = Fmt.Sentence(lines[0].Trim());
                return string.Join("\n", lines);
            }
            switch (k)
            {
                case ChargeKind.Charging: return "Chargeur branché : la batterie se charge.";
                case ChargeKind.Full: return "Chargeur branché : batterie pleine (97 % ou plus).";
                case ChargeKind.OnBattery: return "Chargeur débranché : le PC fonctionne sur sa batterie.";
                default: return "";
            }
        }

        /// <summary>Icône d'état de charge (décision Ofbridge Lab 01/12/2026 : prise/feuille pour le secteur, batterie pour le reste).
        /// Sur batterie, l'icône suit le niveau ; ce découpage est seulement visuel, il ne déclenche aucune alerte.</summary>
        static System.Windows.Media.Geometry ChargeIconOf(ChargeKind k, int? pct)
        {
            switch (k)
            {
                case ChargeKind.Charging: return Icon("PlugCharging");
                case ChargeKind.Full: return Icon("PlugsConnected");
                case ChargeKind.ChargeLimit: return Icon("Leaf");
                case ChargeKind.NotCharging: return Icon("BatteryWarning");
                case ChargeKind.ChargeStalled: return Icon("BatteryWarning");
                case ChargeKind.BatteryLost: return Icon("Prohibit");
                case ChargeKind.AcDischarge: return Icon("TrendDown");
                case ChargeKind.NoBattery: return Icon("Prohibit");
                case ChargeKind.Unavailable: return Icon("Question");
                default:
                    var p = pct ?? 0;
                    return Icon(p <= 10 ? "BatteryEmpty" : p <= 35 ? "BatteryLow" : p <= 65 ? "BatteryMedium" : p <= 90 ? "BatteryHigh" : "BatteryFull");
            }
        }

        long? _voltNowMv;

        void FillStatic(BatteryAnalysis a)
        {
            HealthAvailable = a.Health.HasValue;
            HealthValueText = a.HealthValueText;
            // Une seule ligne : « Borne estimée à l'ouverture · Capacité d'origine non fiable »
            HealthCaption = a.HealthCaption + (a.HealthEstimated && a.Health.HasValue ? " \u00B7 Capacité d'origine non fiable" : "");
            HealthGauge = Math.Max(0, Math.Min(100, a.Health ?? 0));
            HealthUnreliable = a.HealthEstimated && a.Health.HasValue;
            HealthMissingMessage = a.HealthMissingMessage;
            HealthTip = a.HealthTip();
            var v = a.GetVerdict();
            HasVerdict = v != null;
            if (v != null)
            {
                VerdictText = BatteryAnalysis.BadgeText(v.Text); VerdictSeverity = ToChip(v.Severity); VerdictTip = v.Tip;
                VerdictIcon = v.Severity == Severity.Info ? Icon("Question") : null;
                VerdictHoverTip = VerdictHover(v, a.HealthEstimated);
            }
            HealthInfoTip = CombineTips(HealthTip, v == null ? null : v.Tip);

            FicheTitle = a.FicheTitle;
            FicheRows = BatteryAnalysis.ToRows(a.FicheText(_voltNowMv));
            CapRows = BatteryAnalysis.ToRows(a.CapText());
            CyclesTip = a.CyclesTip();

            Timeline = a.Timeline;
            WearAvailable = a.WearOK;
            TimelineHeader = new AccordionHeader { Title = "Historique de charge", Detail = "3 derniers jours", Icon = Icon("ClockCounterClockwise") };
            WearHeader = new AccordionHeader { Title = "Courbe d'usure", Detail = a.WearDetail, Icon = Icon("ChartLine") };
            foreach (var p in new[] { "HealthAvailable", "HealthValueText", "HealthCaption", "HealthGauge", "HealthUnreliable", "HealthMissingMessage", "HealthTip",
                                      "HasVerdict", "VerdictText", "VerdictSeverity", "VerdictTip", "VerdictIcon", "VerdictHoverTip", "HealthInfoTip","FicheTitle", "CapRows", "CyclesTip", "Timeline",
                                      "WearAvailable", "WearHeader", "TimelineHeader", "ChartHeader" })
                Raise(p);
        }

        // ── Charge (toutes les 5 s, lecture WMI hors du fil d'interface) ───────────
        bool _chargeHasPercent;
        public bool ChargeHasPercent { get { return _chargeHasPercent; } private set { Set(ref _chargeHasPercent, value); } }
        string _chargePercentText = "…";
        public string ChargePercentText { get { return _chargePercentText; } private set { Set(ref _chargePercentText, value); } }
        bool _chargeAlertNoPercent;
        /// <summary>État sans pourcentage qui demande une action (« Batterie non détectée ») : affiché en puce, pas en texte neutre.</summary>
        public bool ChargeAlertNoPercent { get { return _chargeAlertNoPercent; } private set { Set(ref _chargeAlertNoPercent, value); } }
        string _chargeWideText = "";
        public string ChargeWideText { get { return _chargeWideText; } private set { Set(ref _chargeWideText, value); } }
        string _chargeStatusText = "";
        public string ChargeStatusText { get { return _chargeStatusText; } private set { Set(ref _chargeStatusText, value); } }
        ChipSeverity _chargeSeverity;
        public ChipSeverity ChargeSeverity { get { return _chargeSeverity; } private set { Set(ref _chargeSeverity, value); } }
        string _chargeTip = "";
        public string ChargeTip { get { return _chargeTip; } private set { Set(ref _chargeTip, value); } }
        System.Windows.Media.Geometry _chargeIcon;
        public System.Windows.Media.Geometry ChargeIcon { get { return _chargeIcon; } private set { Set(ref _chargeIcon, value); } }
        string _chargeHoverTip = "";
        public string ChargeHoverTip { get { return _chargeHoverTip; } private set { Set(ref _chargeHoverTip, value); } }
        double _chargeGauge;
        public double ChargeGauge { get { return _chargeGauge; } private set { Set(ref _chargeGauge, value); } }
        string _powerText = "";
        public string PowerText { get { return _powerText; } private set { Set(ref _powerText, value); } }
        string _powerTip = "";
        public string PowerTip { get { return _powerTip; } private set { Set(ref _powerTip, value); } }

        async Task RefreshChargeAsync()
        {
            if (_refreshing || _monitor == null) return;
            _refreshing = true;
            try
            {
                var u = await Task.Run(() => _monitor.Update(_wmi));
                Apply(u);
            }
            catch { /* lecture WMI impossible ce tour-ci : l'affichage précédent reste, nouvel essai dans 5 s */ }
            finally { _refreshing = false; }
        }

        void Apply(ChargeUpdate u)
        {
            if (u.NewVoltageMv.HasValue && Analysis != null) { _voltNowMv = u.NewVoltageMv; FicheRows = BatteryAnalysis.ToRows(Analysis.FicheText(_voltNowMv)); }
            ChargeHasPercent = u.Percent.HasValue;
            if (u.Percent.HasValue)
            {
                ChargePercentText = u.Percent.Value + " %";
                ChargeGauge = Math.Max(0, Math.Min(100, u.Percent.Value));
                ChargeStatusText = Fmt.Sentence(u.Status);
                ChargeWideText = "";
            }
            else if (!string.IsNullOrEmpty(u.Tip))
            {
                // 3.0.004 : état sans pourcentage mais avec une explication (batterie non détectée) → puce d'erreur cliquable
                ChargeWideText = "";
                ChargeStatusText = Fmt.Sentence(u.DisplayText);
            }
            else
            {
                ChargeWideText = Fmt.Sentence(u.DisplayText);
                ChargeStatusText = "";
            }
            ChargeAlertNoPercent = !u.Percent.HasValue && !string.IsNullOrEmpty(u.Tip);
            ChargeSeverity = SeverityOf(u.Kind);
            ChargeTip = u.Tip;
            ChargeIcon = ChargeIconOf(u.Kind, u.Percent);
            ChargeHoverTip = ChargeHover(u.Kind, u.Tip);
            PowerText = u.PowerText;
            PowerTip = u.PowerTip;
            if (u.Beep) SystemSounds.Exclamation.Play();
        }

        static ChipSeverity SeverityOf(ChargeKind k)
        {
            switch (k)
            {
                case ChargeKind.Charging: return ChipSeverity.Info;
                case ChargeKind.Full: return ChipSeverity.Success;
                // 0.1.2 (décision Ofbridge Lab) : limite de charge = mode de préservation sans gravité → neutre ;
                // branché sans charger → avertissement ; seule la décharge sur secteur reste en erreur.
                case ChargeKind.ChargeLimit: return ChipSeverity.Neutral;
                case ChargeKind.NotCharging: return ChipSeverity.Warning;
                case ChargeKind.AcDischarge: return ChipSeverity.Error;
                // 3.0.004 : charge figée et batterie disparue = panne probable → erreur
                case ChargeKind.ChargeStalled: return ChipSeverity.Error;
                case ChargeKind.BatteryLost: return ChipSeverity.Error;
                default: return ChipSeverity.Neutral;
            }
        }

        /// <summary>
        /// Gravité du moteur → gravité de la puce OLDS (bibliothèque OfbridgeLab.Olds.Wpf).
        /// Correspondance terme à terme : le moteur ne dépend pas de la bibliothèque WPF.
        /// </summary>
        static ChipSeverity ToChip(Severity s)
        {
            switch (s)
            {
                case Severity.Info: return ChipSeverity.Info;
                case Severity.Success: return ChipSeverity.Success;
                case Severity.Warning: return ChipSeverity.Warning;
                case Severity.Error: return ChipSeverity.Error;
                default: return ChipSeverity.Neutral;
            }
        }

        // ── Son (bip de fin de charge) ────────────────────────────────────────────
        // Coupé par défaut (décision Ofbridge Lab, 01/12/2026) : le bip ne surprend pas le client ; on l'active à la demande.
        bool _soundOn;
        public bool SoundOn
        {
            get { return _soundOn; }
            set
            {
                if (!Set(ref _soundOn, value)) return;
                if (_monitor != null) _monitor.SoundOn = value;
                Raise("SoundLabel"); Raise("SoundTip");
            }
        }
        public string SoundLabel { get { return _soundOn ? "Bip de fin de charge : activé" : "Bip de fin de charge : coupé"; } }
        public string SoundTip
        {
            get
            {
                return SoundLabel + "\n\nUn bip retentit une seule fois quand la batterie atteint " + ChargeMonitor.FullThreshold +
                       " % sur secteur :\non peut alors débrancher le chargeur sans surveiller l'écran.\n\n" +
                       (_soundOn ? "Cliquer pour couper le bip." : "Cliquer pour activer le bip.");
            }
        }

        // ── Pied de page ──────────────────────────────────────────────────────────
        // 0.1.4 (décision Ofbridge Lab) : « Performances élevées » actif par défaut ; une confirmation reste demandée avant toute modification.
        // La ligne de bas de page (« OLDS pilote .NET | … ») est retirée : ces informations passent dans l'« À propos ».

        // ── À propos (fenêtre centrale) ───────────────────────────────────────────
        public const string RepoUrl = "https://github.com/ofbridge-lab/Info_batterie";
        public AccordionHeader AboutHeader { get { return new AccordionHeader { Title = "À propos", Detail = "Santé et usage de la batterie, lus dans les rapports de Windows", Icon = Icon("Question") }; } }
        public List<InfoRow> AboutRows
        {
            get
            {
                return new List<InfoRow>
                {
                    // Allégé à la demande d'Ofbridge Lab : le nom est dans la barre de titre, l'apparence aussi ; le moteur, la charte
                    // et les polices ne concernent pas l'utilisateur. Une seule version : celle du logiciel.
                    new InfoRow { Label = "Version", Value = AppVersion },
                    new InfoRow { Label = "Plateforme", Value = ".NET Framework 4.8 · WPF" },
                    new InfoRow { Label = "Éditeur", Value = "Ofbridge Lab" },
                    new InfoRow { Label = "Licence", Value = "GPL v3 ou licence commerciale" },
                    new InfoRow { Label = "Composants tiers", Value = "Lexend (SIL OFL 1.1) · Phosphor (MIT)", Note = "Textes des licences dans le dossier licenses" },
                };
            }
        }

        // ── Thème ─────────────────────────────────────────────────────────────────
        /// <summary>Version OLDS de la bibliothèque commune (OfbridgeLab.Olds.Wpf : Themes\OLDS_VERSION.txt, écrit par wpf\tools\Synchroniser-OLDS.ps1).</summary>
        public static readonly string OldsVersion = ReadOldsVersion();
        static string ReadOldsVersion()
        {
            try
            {
                var s = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/" + OldsResources.AssemblyName + ";component/Themes/OLDS_VERSION.txt"));
                using (var r = new System.IO.StreamReader(s.Stream)) return r.ReadToEnd().Trim();
            }
            catch { return "?"; }
        }
        public bool IsDark { get { return App.Theme.Effective == "Dark"; } }
        public string ThemeToggleLabel { get { return IsDark ? "Passer au thème clair" : "Passer au thème sombre"; } }
        public string ThemeChoiceLabel
        {
            get
            {
                switch (App.Theme.Choice) { case ThemeChoice.Light: return "Clair"; case ThemeChoice.Dark: return "Sombre"; default: return "Système"; }
            }
        }

        void RaiseThemeLabels()
        {
            foreach (var p in new[] { "IsDark", "ThemeToggleLabel", "ThemeChoiceLabel" }) Raise(p);
        }
    }
}
