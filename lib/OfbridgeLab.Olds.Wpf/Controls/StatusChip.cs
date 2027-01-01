using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OfbridgeLab.Olds.Wpf.Controls
{
    /// <summary>Gravité d'un état OLDS. La couleur est réservée aux anomalies : un état normal reste « Neutral » ou « Success ».</summary>
    public enum Severity { Neutral, Info, Success, Warning, Error }

    /// <summary>
    /// Puce d'état OLDS 1.3.1 (sobre) : toujours icône + mot ; l'icône porte la couleur, le mot reste en texte courant, sans fond.
    /// Cliquable quand une explication détaillée existe. Source : Battery Monitor .NET 3.0.001.
    /// </summary>
    public class StatusChip : Button
    {
        public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(nameof(Severity), typeof(Severity), typeof(StatusChip),
            new FrameworkPropertyMetadata(Severity.Neutral));

        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(StatusChip),
            new FrameworkPropertyMetadata(""));

        /// <summary>Icône propre à l'état ; à défaut, l'icône de la gravité.</summary>
        public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(StatusChip),
            new FrameworkPropertyMetadata(null));

        public Geometry Icon { get { return (Geometry)GetValue(IconProperty); } set { SetValue(IconProperty, value); } }
        public Severity Severity { get { return (Severity)GetValue(SeverityProperty); } set { SetValue(SeverityProperty, value); } }
        public string Text { get { return (string)GetValue(TextProperty); } set { SetValue(TextProperty, value); } }
    }
}
