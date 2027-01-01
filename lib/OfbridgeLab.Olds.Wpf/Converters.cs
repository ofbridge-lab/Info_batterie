using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace OfbridgeLab.Olds.Wpf
{
    /// <summary>bool → Visible / Collapsed (Invert pour l'inverse ; KeepSpace : Hidden, la place reste réservée).</summary>
    public sealed class VisibleIf : IValueConverter
    {
        public bool Invert { get; set; }
        public bool KeepSpace { get; set; }
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool b = value is bool && (bool)value;
            return (b ^ Invert) ? Visibility.Visible : (KeepSpace ? Visibility.Hidden : Visibility.Collapsed);
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) { throw new NotSupportedException(); }
    }

    /// <summary>Texte non vide → Visible (ou true si la cible est un bool).</summary>
    public sealed class HasText : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool has = !string.IsNullOrEmpty(value as string);
            if (targetType == typeof(bool) || targetType == typeof(bool?)) return has;
            return has ? Visibility.Visible : Visibility.Collapsed;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) { throw new NotSupportedException(); }
    }

    /// <summary>
    /// Onglets (RadioButton) : coché si la valeur vaut le paramètre ; cocher renvoie le paramètre,
    /// décocher ne renvoie rien (sinon le groupe fermerait la vue un instant en passant d'un onglet à l'autre).
    /// </summary>
    public sealed class IsValue : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return string.Equals(value as string, parameter as string, StringComparison.Ordinal);
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool && (bool)value ? parameter : Binding.DoNothing;
        }
    }

    /// <summary>Clé de ressource (ex. « icon.Wrench ») → ressource de l'application (géométrie, pinceau…).</summary>
    public sealed class ResourceKey : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var key = value as string;
            return string.IsNullOrEmpty(key) || Application.Current == null ? null : Application.Current.TryFindResource(key);
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) { throw new NotSupportedException(); }
    }

    /// <summary>Texte d'explication détaillée porté par un bouton « i », une puce ou un libellé (ouvre le popover).</summary>
    public static class Info
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Info), new PropertyMetadata(null));
        public static string GetText(DependencyObject o) { return (string)o.GetValue(TextProperty); }
        public static void SetText(DependencyObject o, string v) { o.SetValue(TextProperty, v); }
    }
}
