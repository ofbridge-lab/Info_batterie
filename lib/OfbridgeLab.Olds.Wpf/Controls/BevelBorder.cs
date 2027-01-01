using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OfbridgeLab.Olds.Wpf.Controls
{
    [Flags]
    public enum BevelCorners { None = 0, TopLeft = 1, TopRight = 2, BottomRight = 4, BottomLeft = 8 }

    /// <summary>
    /// Surface OLDS 1.3 : coin biseauté dessiné par géométrie (pas de rayon), contour, liseré d'accent à gauche.
    /// Coins (décision du 01/12/2026) : boutons en haut à droite et en bas à gauche ; cartes et puces en haut à droite.
    /// Source : Battery Monitor .NET 3.0.001.
    /// </summary>
    public class BevelBorder : Decorator
    {
        public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(nameof(Background), typeof(Brush), typeof(BevelBorder),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.SubPropertiesDoNotAffectRender));
        public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(nameof(BorderBrush), typeof(Brush), typeof(BevelBorder),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.SubPropertiesDoNotAffectRender));
        public static readonly DependencyProperty BorderThicknessProperty = DependencyProperty.Register(nameof(BorderThickness), typeof(double), typeof(BevelBorder),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty BevelProperty = DependencyProperty.Register(nameof(Bevel), typeof(double), typeof(BevelBorder),
            new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty CornersProperty = DependencyProperty.Register(nameof(Corners), typeof(BevelCorners), typeof(BevelBorder),
            new FrameworkPropertyMetadata(BevelCorners.TopRight, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty StripeBrushProperty = DependencyProperty.Register(nameof(StripeBrush), typeof(Brush), typeof(BevelBorder),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.SubPropertiesDoNotAffectRender));
        public static readonly DependencyProperty StripeWidthProperty = DependencyProperty.Register(nameof(StripeWidth), typeof(double), typeof(BevelBorder),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(nameof(Padding), typeof(Thickness), typeof(BevelBorder),
            new FrameworkPropertyMetadata(new Thickness(0), FrameworkPropertyMetadataOptions.AffectsMeasure));

        public Brush Background { get { return (Brush)GetValue(BackgroundProperty); } set { SetValue(BackgroundProperty, value); } }
        public Brush BorderBrush { get { return (Brush)GetValue(BorderBrushProperty); } set { SetValue(BorderBrushProperty, value); } }
        public double BorderThickness { get { return (double)GetValue(BorderThicknessProperty); } set { SetValue(BorderThicknessProperty, value); } }
        public double Bevel { get { return (double)GetValue(BevelProperty); } set { SetValue(BevelProperty, value); } }
        public BevelCorners Corners { get { return (BevelCorners)GetValue(CornersProperty); } set { SetValue(CornersProperty, value); } }
        public Brush StripeBrush { get { return (Brush)GetValue(StripeBrushProperty); } set { SetValue(StripeBrushProperty, value); } }
        public double StripeWidth { get { return (double)GetValue(StripeWidthProperty); } set { SetValue(StripeWidthProperty, value); } }
        public Thickness Padding { get { return (Thickness)GetValue(PaddingProperty); } set { SetValue(PaddingProperty, value); } }

        Thickness Inner
        {
            get
            {
                var b = BorderThickness; var p = Padding;
                return new Thickness(b + p.Left + StripeWidth, b + p.Top, b + p.Right, b + p.Bottom);
            }
        }

        protected override Size MeasureOverride(Size constraint)
        {
            var i = Inner;
            var h = i.Left + i.Right; var v = i.Top + i.Bottom;
            if (Child == null) return new Size(h, v);
            Child.Measure(new Size(Math.Max(0, constraint.Width - h), Math.Max(0, constraint.Height - v)));
            return new Size(Child.DesiredSize.Width + h, Child.DesiredSize.Height + v);
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            if (Child != null)
            {
                var i = Inner;
                Child.Arrange(new Rect(i.Left, i.Top, Math.Max(0, arrangeSize.Width - i.Left - i.Right), Math.Max(0, arrangeSize.Height - i.Top - i.Bottom)));
            }
            return arrangeSize;
        }

        /// <summary>Polygone biseauté dans le rectangle donné.</summary>
        public static StreamGeometry Shape(Rect r, double bevel, BevelCorners corners)
        {
            var c = Math.Max(0, Math.Min(bevel, Math.Min(r.Width, r.Height) / 2));
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                bool tl = (corners & BevelCorners.TopLeft) != 0, tr = (corners & BevelCorners.TopRight) != 0;
                bool br = (corners & BevelCorners.BottomRight) != 0, bl = (corners & BevelCorners.BottomLeft) != 0;
                ctx.BeginFigure(new Point(r.Left + (tl ? c : 0), r.Top), true, true);
                ctx.LineTo(new Point(r.Right - (tr ? c : 0), r.Top), true, false);
                if (tr) ctx.LineTo(new Point(r.Right, r.Top + c), true, false);
                ctx.LineTo(new Point(r.Right, r.Bottom - (br ? c : 0)), true, false);
                if (br) ctx.LineTo(new Point(r.Right - c, r.Bottom), true, false);
                ctx.LineTo(new Point(r.Left + (bl ? c : 0), r.Bottom), true, false);
                if (bl) ctx.LineTo(new Point(r.Left, r.Bottom - c), true, false);
                ctx.LineTo(new Point(r.Left, r.Top + (tl ? c : 0)), true, false);
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth; var h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            var full = new Rect(0, 0, w, h);
            var outer = Shape(full, Bevel, Corners);
            if (Background != null) dc.DrawGeometry(Background, null, outer);
            if (StripeBrush != null && StripeWidth > 0)
            {
                dc.PushClip(outer);
                dc.DrawRectangle(StripeBrush, null, new Rect(0, 0, StripeWidth, h));
                dc.Pop();
            }
            var t = BorderThickness;
            if (BorderBrush != null && t > 0)
            {
                var inset = new Rect(t / 2, t / 2, Math.Max(0, w - t), Math.Max(0, h - t));
                var pen = new Pen(BorderBrush, t) { LineJoin = PenLineJoin.Miter };
                dc.DrawGeometry(null, pen, Shape(inset, Math.Max(0, Bevel - t / 2), Corners));
            }
        }
    }
}
