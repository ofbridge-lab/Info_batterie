using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using OfbridgeLab.Battery.Engine;
using OfbridgeLab.Battery.Engine.Sources;
using OfbridgeLab.Olds.Wpf;

namespace OfbridgeLab.BatteryMonitor.App
{
    public partial class MainWindow : Window
    {
        readonly MainViewModel _vm;
        FrameworkElement _popAnchor;

        public MainWindow()
        {
            InitializeComponent();
            _vm = new MainViewModel();
            DataContext = _vm;
            App.Theme.Changed += (s, e) => UpdateThemeIcon();
            UpdateThemeIcon();
            Loaded += OnLoaded;
            SizeChanged += (s, e) => KeepOnScreen();
            LocationChanged += (s, e) => AdaptToScreen();
            DpiChanged += (s, e) => AdaptToScreen();
            _vm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == "SoundOn") UpdateSoundIcon();
                if (e.PropertyName == "ChartOpen") OnChartOpenChanged();
            };
            SourceInitialized += (s, e) =>
            {
                if (App.DisplayNumber.HasValue) ScreenLayout.MoveToDisplay(this, App.DisplayNumber.Value);
                AdaptToScreen();
            };
            PreviewKeyDown += OnPreviewKeyDown;
            Closing += (s, e) => _vm.Stop();
            InfoPopup.Closed += (s, e) => { if (_popAnchor != null && _popAnchor.IsVisible) _popAnchor.Focus(); };
        }

        bool? _compact;

        /// <summary>
        /// Règle OLDS « petits écrans » : zone de travail de l'écran où est la fenêtre (pas l'écran principal).
        /// Densité compacte sous 900 DIP de haut. Les graphiques s'ouvrent dans la fenêtre centrale, quel que soit l'écran.
        /// </summary>
        void AdaptToScreen()
        {
            var area = ScreenLayout.WorkArea(this);
            bool compact = area.Height < ScreenLayout.CompactBelowHeight;
            if (_compact != compact) { ScreenLayout.ApplyDensity(compact); _compact = compact; }
            if (App.CapturePath == null) MaxHeight = area.Height;
        }

        // ── Fenêtre centrale des graphiques ─────────────────────────────────────────
        Button _chartOpener;

        void OpenChart_Click(object sender, RoutedEventArgs e)
        {
            _chartOpener = sender as Button;
            _vm.ChartView = (string)((FrameworkElement)sender).Tag;
        }

        void ChartClose_Click(object sender, RoutedEventArgs e) { _vm.CloseChart(); }

        void ChartBackdrop_MouseDown(object sender, MouseButtonEventArgs e) { _vm.CloseChart(); e.Handled = true; }

        /// <summary>À l'ouverture, le focus va sur Fermer ; à la fermeture, il revient au bouton qui a ouvert le graphique.</summary>
        void OnChartOpenChanged()
        {
            if (App.CapturePath != null) return;
            if (_vm.ChartOpen)
                Dispatcher.BeginInvoke(new Action(() => ChartClose.Focus()), System.Windows.Threading.DispatcherPriority.Input);
            else
            {
                var back = _chartOpener ?? (_vm.WearAvailable ? OpenWear : OpenTimeline);
                if (back.IsVisible && back.IsEnabled) back.Focus();
                _chartOpener = null;
            }
        }

        void UpdateSoundIcon()
        {
            SoundIcon.SetResourceReference(System.Windows.Shapes.Path.DataProperty, _vm.SoundOn ? "icon.SpeakerHigh" : "icon.SpeakerSlash");
        }

        async void OnLoaded(object sender, RoutedEventArgs e)
        {
            AdaptToScreen();
            // Premier plan au lancement (même raison que la 0.1.9 : sinon la fenêtre peut s'ouvrir derrière les autres)
            Topmost = true; Activate(); Topmost = false;
            try { await _vm.LoadAsync(); }
            catch (Exception ex)
            {
                if (App.CapturePath != null) { Console.Error.WriteLine(ex); Close(); return; }
                MessageBox.Show(this, "Lecture de la batterie impossible :\n" + ex.Message, "Battery Monitor", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            // Recette : --expand timeline|wear ouvre un graphique dès le démarrage
            if (App.CaptureExpand == MainViewModel.ChartTimeline || App.CaptureExpand == MainViewModel.ChartWear || App.CaptureExpand == MainViewModel.ViewAbout) _vm.ChartView = App.CaptureExpand;
            if (App.CapturePath != null) Capture(App.CapturePath);
        }

        /// <summary>Recette : rend la fenêtre telle qu'affichée (DPI réel) dans un PNG, puis ferme.</summary>
        void Capture(string path)
        {
            MaxHeight = double.PositiveInfinity;   // capture complète, même plus haute que l'écran
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var root = (FrameworkElement)Content;
                    root.UpdateLayout();
                    var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                    var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                        (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
                        dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
                    rtb.Render(root);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                    using (var fs = System.IO.File.Create(path)) enc.Save(fs);
                }
                finally { Close(); }
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        /// <summary>Quand un accordéon s'ouvre, la fenêtre grandit : elle reste dans la zone de travail de l'écran.</summary>
        void KeepOnScreen()
        {
            if (!IsLoaded || WindowState != WindowState.Normal || App.CapturePath != null) return;
            var area = ScreenLayout.WorkArea(this);
            if (Top + ActualHeight > area.Bottom) Top = Math.Max(area.Top, area.Bottom - ActualHeight);
            if (Left + ActualWidth > area.Right) Left = Math.Max(area.Left, area.Right - ActualWidth);
        }

        void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            if (InfoPopup.IsOpen) { InfoPopup.IsOpen = false; e.Handled = true; return; }
            if (ThemePopup.IsOpen) { ThemePopup.IsOpen = false; e.Handled = true; return; }
            if (_vm.ChartOpen) { _vm.CloseChart(); e.Handled = true; return; }
            Close();
        }

        // ── Popover ────────────────────────────────────────────────────────────────

        void Info_Click(object sender, RoutedEventArgs e)
        {
            var el = sender as FrameworkElement;
            var text = el == null ? null : Info.GetText(el);
            if (string.IsNullOrEmpty(text)) return;
            ShowPopover(el, text);
        }

        /// <summary>1re ligne = titre (« SANTÉ ESTIMÉE » → « Santé estimée »), le reste tel que rédigé par le moteur.</summary>
        void ShowPopover(FrameworkElement anchor, string text)
        {
            var lines = text.Replace("\r", "").Split('\n').ToList();
            PopTitle.Text = Fmt.Sentence(lines[0].Trim());
            var body = lines.Skip(1).SkipWhile(l => l.Trim().Length == 0);
            PopBody.Text = string.Join("\n", body);
            _popAnchor = anchor;
            InfoPopup.PlacementTarget = anchor;
            InfoPopup.IsOpen = true;
            PopClose.Focus();
        }

        void PopClose_Click(object sender, RoutedEventArgs e) { InfoPopup.IsOpen = false; }

        // ── À propos (fenêtre centrale) ─────────────────────────────────────────────
        void About_Click(object sender, RoutedEventArgs e)
        {
            _chartOpener = AboutButton;
            _vm.ChartView = MainViewModel.ViewAbout;
        }

        void Repo_Click(object sender, RoutedEventArgs e) { Open(MainViewModel.RepoUrl); }

        // ── Thème ─────────────────────────────────────────────────────────────────

        void UpdateThemeIcon()
        {
            // Soleil en sombre (passer au clair), lune en clair (passer au sombre)
            ThemeIcon.SetResourceReference(System.Windows.Shapes.Path.DataProperty, App.Theme.Effective == "Dark" ? "icon.Sun" : "icon.Moon");
        }

        void ThemeToggle_Click(object sender, RoutedEventArgs e)
        {
            ApplyTheme(App.Theme.Effective == "Dark" ? ThemeChoice.Light : ThemeChoice.Dark, ThemeToggle);
        }

        void ThemeOptions_Click(object sender, RoutedEventArgs e)
        {
            // Reconstruit la liste : le choix actif est marqué en toutes lettres, pas seulement par la couleur
            while (ThemeChoices.Children.Count > 1) ThemeChoices.Children.RemoveAt(1);
            Button selected = null;
            foreach (var opt in new[] { Tuple.Create(ThemeChoice.Light, "Clair"), Tuple.Create(ThemeChoice.Dark, "Sombre"), Tuple.Create(ThemeChoice.System, "Système") })
            {
                bool active = opt.Item1 == App.Theme.Choice;
                var b = new Button
                {
                    Content = opt.Item2 + (active ? " (actif)" : ""),
                    Style = (Style)FindResource(active ? "Button.Secondary" : "Button.Tertiary"),
                    Margin = new Thickness(0, 0, 0, 8),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Tag = opt.Item1,
                };
                b.Click += (s, a) => { ThemePopup.IsOpen = false; ApplyTheme((ThemeChoice)((Button)s).Tag, ThemeOptions); };
                ThemeChoices.Children.Add(b);
                if (active) selected = b;
            }
            var cancel = new Button { Content = "Annuler", Style = (Style)FindResource("Button.Tertiary"), HorizontalContentAlignment = HorizontalAlignment.Left };
            cancel.Click += (s, a) => ThemePopup.IsOpen = false;
            ThemeChoices.Children.Add(cancel);
            ThemePopup.IsOpen = true;
            if (selected != null) selected.Focus();
        }

        void ApplyTheme(ThemeChoice choice, FrameworkElement anchor)
        {
            // Aucun nouveau rapport, aucune remise à zéro du suivi de charge ni du bip
            var error = App.Theme.Apply(choice, true);
            if (error != null) ShowPopover(anchor, error);
        }

        // ── Barre de titre ────────────────────────────────────────────────────────

        void Minimize_Click(object sender, RoutedEventArgs e) { WindowState = WindowState.Minimized; }
        void Close_Click(object sender, RoutedEventArgs e) { Close(); }

        // ── Actions (identiques au moteur 2.7.000) ──────────────────────────────

        void Report_Click(object sender, RoutedEventArgs e)
        {
            if (PowerCfgReport.HtmlExists) Open(PowerCfgReport.HtmlPath);
            else MessageBox.Show(this, "Le rapport n'a pas pu être généré par powercfg.", "Rapport indisponible", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        void BatterySettings_Click(object sender, RoutedEventArgs e) { Open("ms-settings:batterysaver"); }
        void PowerOptions_Click(object sender, RoutedEventArgs e) { Open("powercfg.cpl"); }

        void PowerPlan_Click(object sender, RoutedEventArgs e)
        {
            var r = MessageBox.Show(this,
                "Activer le mode d'alimentation « Performances élevées » ?\n\nSi le schéma est masqué sur cet appareil, il sera d'abord créé depuis le modèle Windows, puis activé.\n\nContinuer ?",
                "Mode Performances élevées", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (r != MessageBoxResult.OK) return;
            try
            {
                var active = PowerPlan.ActivateHighPerformance();
                MessageBox.Show(this, "Mode « Performances élevées » activé.\n\n" + active, "powercfg", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Échec de l'activation :\n" + ex.Message, "Erreur powercfg", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, "Ouverture impossible :\n" + ex.Message, "Battery Monitor", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
