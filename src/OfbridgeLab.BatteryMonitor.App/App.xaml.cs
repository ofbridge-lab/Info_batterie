using System;
using System.Linq;
using System.Windows;
using OfbridgeLab.Olds.Wpf;

namespace OfbridgeLab.BatteryMonitor.App
{
    /// <summary>
    /// Options (comme les lanceurs de la 0.1.9) :
    ///   --theme Light|Dark|System       thème pour cette session, sans écrire la préférence
    ///   --enable-power-plan-actions     autorise « Activer performances élevées » (désactivé par défaut)
    /// </summary>
    public partial class App : Application
    {
        public static string AppDirectory { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static ThemeManager Theme { get; private set; }
        public static bool PowerPlanActions { get; private set; }
        public static string CapturePath { get; private set; }
        public static string CaptureExpand { get; private set; }
        public static int? DisplayNumber { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var args = e.Args.Select(a => a.Trim()).ToList();
            PowerPlanActions = args.Any(a => string.Equals(a, "--enable-power-plan-actions", StringComparison.OrdinalIgnoreCase));
            ThemeChoice? forced = null;
            int ti = args.FindIndex(a => string.Equals(a, "--theme", StringComparison.OrdinalIgnoreCase));
            ThemeChoice parsed;
            if (ti >= 0 && ti + 1 < args.Count && Enum.TryParse(args[ti + 1], true, out parsed)) forced = parsed;
            // Recette : --capture fichier.png [--expand timeline|wear] rend la fenêtre dans une image puis ferme l'application.
            int ci = args.FindIndex(a => string.Equals(a, "--capture", StringComparison.OrdinalIgnoreCase));
            if (ci >= 0 && ci + 1 < args.Count) CapturePath = args[ci + 1];
            int ei = args.FindIndex(a => string.Equals(a, "--expand", StringComparison.OrdinalIgnoreCase));
            if (ei >= 0 && ei + 1 < args.Count) CaptureExpand = args[ei + 1].ToLowerInvariant();

            // Recette : --display n place la fenêtre sur l'écran \\.\DISPLAYn
            int di = args.FindIndex(a => string.Equals(a, "--display", StringComparison.OrdinalIgnoreCase));
            int dn;
            if (di >= 0 && di + 1 < args.Count && int.TryParse(args[di + 1], out dn)) DisplayNumber = dn;

            // Bibliothèque commune OLDS : jetons, icônes, thème, styles, densité standard (recalculée selon l'écran de la fenêtre), Lexend.
            OldsResources.Install(this);
            // Styles propres à Battery Monitor, après les styles communs (ils en dérivent).
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Themes/BatteryMonitor.xaml", UriKind.Absolute) });
            // Sans préférence enregistrée, Battery Monitor suit le thème de Windows (« Système »), comme la 0.1.9.
            Theme = new ThemeManager(AppDirectory, ThemeChoice.System);
            Theme.Apply(forced ?? Theme.ReadPreference(), false);

            var w = new MainWindow();
            MainWindow = w;
            w.Show();
        }
    }
}
