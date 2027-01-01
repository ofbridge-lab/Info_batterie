using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OfbridgeLab.BatteryMonitor.App.Controls
{
    /// <summary>Base des graphiques dessinés : texte avec la police de la charte, pinceaux redessinés au changement de thème.</summary>
    public abstract class ChartBase : Control
    {
        protected static FrameworkPropertyMetadata Render(object def = null)
        {
            return new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender);
        }

        public static readonly DependencyProperty MutedBrushProperty = DependencyProperty.Register(nameof(MutedBrush), typeof(Brush), typeof(ChartBase), Render());
        public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(ChartBase), Render());
        public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(ChartBase), Render());
        public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(nameof(GridBrush), typeof(Brush), typeof(ChartBase), Render());
        public static readonly DependencyProperty CaptionSizeProperty = DependencyProperty.Register(nameof(CaptionSize), typeof(double), typeof(ChartBase), Render(13.0));

        /// <summary>Texte secondaire (semantic.color.text.secondary).</summary>
        public Brush MutedBrush { get { return (Brush)GetValue(MutedBrushProperty); } set { SetValue(MutedBrushProperty, value); } }
        /// <summary>Accent (semantic.color.text.link).</summary>
        public Brush AccentBrush { get { return (Brush)GetValue(AccentBrushProperty); } set { SetValue(AccentBrushProperty, value); } }
        /// <summary>Contours (semantic.color.border.interactive, contraste ≥ 3:1).</summary>
        public Brush LineBrush { get { return (Brush)GetValue(LineBrushProperty); } set { SetValue(LineBrushProperty, value); } }
        /// <summary>Grille (semantic.color.border.decorative).</summary>
        public Brush GridBrush { get { return (Brush)GetValue(GridBrushProperty); } set { SetValue(GridBrushProperty, value); } }
        /// <summary>Taille des légendes (semantic.typography.caption.size, ≥ 13 px).</summary>
        public double CaptionSize { get { return (double)GetValue(CaptionSizeProperty); } set { SetValue(CaptionSizeProperty, value); } }

        static ChartBase()
        {
            FontFamilyProperty.OverrideMetadata(typeof(ChartBase), new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
            ForegroundProperty.OverrideMetadata(typeof(ChartBase), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
        }

        protected FormattedText Text(string s, double size, Brush brush, FontWeight weight, double maxWidth = 0)
        {
            var ft = new FormattedText(s ?? "", CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight,
                new Typeface(FontFamily, FontStyles.Normal, weight, FontStretches.Normal), size, brush ?? Foreground,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (maxWidth > 0) { ft.MaxTextWidth = maxWidth; ft.MaxLineCount = 1; ft.Trimming = TextTrimming.CharacterEllipsis; }
            return ft;
        }

        protected static Pen PenOf(Brush b, double t, DashStyle dash = null)
        {
            var p = new Pen(b, t);
            if (dash != null) p.DashStyle = dash;
            return p;
        }

        /// <summary>Met à jour l'infobulle sans la recréer à chaque mouvement.</summary>
        protected void SetTip(string tip)
        {
            var current = ToolTip as string;
            if (tip == current) return;
            ToolTip = string.IsNullOrEmpty(tip) ? null : tip;
        }

        protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            ToolTip = null;
        }
    }
}
