using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace OfbridgeLab.Olds.Wpf
{
    /// <summary>
    /// Branchement de la bibliothèque dans une application WPF :
    ///   OldsResources.Install(app) au démarrage, avant la création de la première fenêtre.
    /// Charge les jetons communs, les icônes, le thème (remplacé ensuite par ThemeManager), les styles, la densité standard
    /// et les polices (Lexend embarquée dans cette bibliothèque, repli sur la famille de secours des jetons).
    /// </summary>
    public static class OldsResources
    {
        public const string AssemblyName = "OfbridgeLab.Olds.Wpf";
        static readonly string Root = "pack://application:,,,/" + AssemblyName + ";component/";

        public static Uri ThemeUri(string effective) { return new Uri(Root + "Themes/" + effective + ".Generated.xaml", UriKind.Absolute); }

        public static bool IsThemeDictionary(Uri source)
        {
            var s = source.OriginalString;
            return s.EndsWith(".Generated.xaml", StringComparison.OrdinalIgnoreCase) && (s.Contains("/Dark.") || s.Contains("/Light."));
        }

        /// <summary>Diagnostic typographique (polices réellement chargées).</summary>
        public static string FontReport { get; private set; }

        public static void Install(Application app)
        {
            var dicts = app.Resources.MergedDictionaries;
            dicts.Add(new ResourceDictionary { Source = new Uri(Root + "Themes/Tokens.Generated.xaml", UriKind.Absolute) });
            dicts.Add(new ResourceDictionary { Source = new Uri(Root + "Themes/Icons.Generated.xaml", UriKind.Absolute) });
            dicts.Add(new ResourceDictionary { Source = ThemeUri("Dark") });
            dicts.Add(new ResourceDictionary { Source = new Uri(Root + "Themes/Controls.xaml", UriKind.Absolute) });
            ScreenLayout.ApplyDensity(false);
            LoadFonts(app);
        }

        /// <summary>Familles depuis les jetons (semantic.font.family.*) : Lexend embarquée, repli Segoe UI. Aucune installation dans Windows.</summary>
        static void LoadFonts(Application app)
        {
            var r = app.Resources;
            var body = (string)r["semantic.font.family.body"];
            var fallback = (string)r["semantic.font.family.fallback"];
            var mono = (string)r["semantic.font.family.mono"];
            var baseUri = new Uri(Root);
            FontFamily bodyFamily;
            try
            {
                var lexend = Fonts.GetFontFamilies(baseUri, "./Fonts/").FirstOrDefault(f => f.FamilyNames.Values.Contains(body));
                if (lexend != null)
                {
                    bodyFamily = new FontFamily(baseUri, "./Fonts/#" + body + ", " + fallback);
                    var weights = string.Join(", ", lexend.GetTypefaces().Where(t => t.Style == FontStyles.Normal).Select(t => t.Weight.ToOpenTypeWeight().ToString()).Distinct());
                    FontReport = body + " embarquée : graisses " + weights + ". Repli : " + fallback + ".";
                }
                else
                {
                    bodyFamily = new FontFamily(fallback);
                    FontReport = body + " introuvable dans la bibliothèque : repli " + fallback + ". Polices à vérifier.";
                }
            }
            catch (Exception ex)
            {
                bodyFamily = new FontFamily(fallback);
                FontReport = "Chargement de " + body + " impossible (" + ex.Message + ") : repli " + fallback + ".";
            }
            r["font.body"] = bodyFamily;
            // Mono : jeton « à finaliser » dans OLDS 1.3 ; repli Consolas (Windows 10).
            r["font.mono"] = new FontFamily(mono + ", Consolas");
        }
    }
}
