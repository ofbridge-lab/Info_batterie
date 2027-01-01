using System;
using System.Windows;
using System.Windows.Media;

namespace OfbridgeLab.Olds.Wpf.Controls
{
    /// <summary>
    /// Barre de progression OLDS : pleine et continue, sans segments ni dégradé (la légende est portée à côté).
    /// Value = NaN : aucune valeur communiquée, seule la piste est dessinée (jamais de progression inventée).
    /// Source : Battery Monitor .NET 3.0.001.
    /// </summary>
    public class GaugeBar : FrameworkElement
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(GaugeBar),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(nameof(TrackBrush), typeof(Brush), typeof(GaugeBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty FillBrushProperty = DependencyProperty.Register(nameof(FillBrush), typeof(Brush), typeof(GaugeBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>0 à 100 ; NaN = non communiqué.</summary>
        public double Value { get { return (double)GetValue(ValueProperty); } set { SetValue(ValueProperty, value); } }
        public Brush TrackBrush { get { return (Brush)GetValue(TrackBrushProperty); } set { SetValue(TrackBrushProperty, value); } }
        public Brush FillBrush { get { return (Brush)GetValue(FillBrushProperty); } set { SetValue(FillBrushProperty, value); } }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth; var h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            dc.DrawRectangle(TrackBrush, null, new Rect(0, 0, w, h));
            if (double.IsNaN(Value)) return;
            var fill = w * Math.Max(0, Math.Min(100, Value)) / 100;
            if (fill > 0) dc.DrawRectangle(FillBrush, null, new Rect(0, 0, fill, h));
        }
    }
}
