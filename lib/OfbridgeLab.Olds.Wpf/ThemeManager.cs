using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace OfbridgeLab.Olds.Wpf
{
    public enum ThemeChoice { Light, Dark, System }

    /// <summary>
    /// Apparence Clair / Sombre / Système (DESIGN_SYSTEM.md §2). Remplace à chaud le dictionnaire de couleurs et suit le thème de Windows.
    /// Préférence portable : config\appearance.json à côté de l'exe ({"theme":"Light|Dark|System"}), copie .bak de secours ;
    /// jamais d'écriture dans le profil Windows. Source : Battery Monitor .NET 3.0.001.
    /// </summary>
    public sealed class ThemeManager
    {
        static readonly string[] Valid = { "Light", "Dark", "System" };

        readonly DispatcherTimer _systemTimer;
        public string PreferencePath { get; private set; }
        public ThemeChoice Choice { get; private set; }
        /// <summary>Choix appliqué quand aucune préférence n'est enregistrée. OLDS : sombre par défaut.</summary>
        public ThemeChoice DefaultChoice { get; private set; }
        /// <summary>« Dark » ou « Light ».</summary>
        public string Effective { get; private set; }
        public event EventHandler Changed;

        public ThemeManager(string applicationDirectory, ThemeChoice defaultChoice = ThemeChoice.Dark)
        {
            PreferencePath = Path.Combine(applicationDirectory, "config", "appearance.json");
            DefaultChoice = defaultChoice;
            // Timer d'interface séparé : ne consulte que le thème de Windows.
            _systemTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _systemTimer.Tick += (s, e) =>
            {
                if (Choice == ThemeChoice.System && Resolve(ThemeChoice.System) != Effective) Apply(ThemeChoice.System, false);
            };
            _systemTimer.Start();
        }

        public static string Resolve(ThemeChoice choice)
        {
            if (choice == ThemeChoice.Light) return "Light";
            if (choice == ThemeChoice.Dark) return "Dark";
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    if (v is int && (int)v == 0) return "Dark";
                }
            }
            catch { }
            return "Light";
        }

        /// <summary>Libellé français du choix (sélecteur d'apparence).</summary>
        public static string Label(ThemeChoice choice)
        {
            return choice == ThemeChoice.Light ? "Clair" : choice == ThemeChoice.Dark ? "Sombre" : "Système";
        }

        /// <summary>Applique le thème. Retourne un message si la préférence n'a pas pu être mémorisée.</summary>
        public string Apply(ThemeChoice choice, bool remember)
        {
            var effective = Resolve(choice);
            if (effective != Effective)
            {
                var dicts = Application.Current.Resources.MergedDictionaries;
                var old = dicts.FirstOrDefault(d => d.Source != null && OldsResources.IsThemeDictionary(d.Source));
                var next = new ResourceDictionary { Source = OldsResources.ThemeUri(effective) };
                if (old != null) dicts[dicts.IndexOf(old)] = next; else dicts.Add(next);
                Effective = effective;
            }
            Choice = choice;
            string error = null;
            if (remember)
            {
                try { WritePreference(PreferencePath, choice); }
                catch (Exception ex)
                {
                    error = "Préférence non enregistrée\n\nLe thème est appliqué pour cette session. Impossible d'enregistrer la préférence dans le dossier config du logiciel sur la clé. Vérifier que le support est accessible en écriture. Aucun enregistrement de secours sur le PC.\n\n(" + ex.Message + ")";
                }
            }
            var h = Changed; if (h != null) h(this, EventArgs.Empty);
            return error;
        }

        // ── Fichier de préférence ─────────────────────────────────────────────────

        [DataContract]
        #pragma warning disable 0649 // rempli par le désérialiseur
        sealed class PrefDto { [DataMember(Name = "theme")] public string Theme; }
        #pragma warning restore 0649

        static string ReadFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var bytes = Encoding.UTF8.GetBytes(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
                using (var ms = new MemoryStream(bytes))
                {
                    var o = (PrefDto)new DataContractJsonSerializer(typeof(PrefDto)).ReadObject(ms);
                    if (o != null && o.Theme != null && Valid.Contains(o.Theme, StringComparer.Ordinal)) return o.Theme;
                }
            }
            catch { }
            return null;
        }

        /// <summary>Préférence enregistrée, ou le choix par défaut si elle est absente ou illisible (lecture tolérante).</summary>
        public ThemeChoice ReadPreference()
        {
            var saved = ReadFile(PreferencePath) ?? ReadFile(PreferencePath + ".bak");
            return saved == null ? DefaultChoice : (ThemeChoice)Enum.Parse(typeof(ThemeChoice), saved);
        }

        /// <summary>Écriture sans File.Replace (non atomique sur FAT/exFAT) : la dernière préférence valide est gardée jusqu'au déplacement.</summary>
        public static void WritePreference(string path, ThemeChoice choice)
        {
            var folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            var tmp = Path.Combine(folder, "appearance." + Guid.NewGuid().ToString("N") + ".tmp");
            var backup = path + ".bak";
            try
            {
                File.WriteAllText(tmp, "{\"theme\":\"" + choice + "\"}", new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    if (File.Exists(backup))
                    {
                        if (ReadFile(path) != null) { File.Delete(backup); File.Move(path, backup); }
                        else File.Delete(path);
                    }
                    else File.Move(path, backup);
                }
                File.Move(tmp, path);
                if (File.Exists(backup)) { try { File.Delete(backup); } catch { } }
            }
            catch
            {
                if (!File.Exists(path) && File.Exists(backup)) { try { File.Move(backup, path); } catch { } }
                throw;
            }
            finally
            {
                if (File.Exists(tmp)) { try { File.Delete(tmp); } catch { } }
            }
        }
    }
}
