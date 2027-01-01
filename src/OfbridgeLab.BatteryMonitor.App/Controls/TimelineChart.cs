using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using OfbridgeLab.Battery.Engine;

namespace OfbridgeLab.BatteryMonitor.App.Controls
{
    /// <summary>
    /// Historique de charge des 3 derniers jours (tableau « Recent usage » du rapport).
    /// Chaque source a un motif distinct en plus de sa couleur (lisible sans la couleur) et une légende.
    /// </summary>
    public class TimelineChart : ChartBase
    {
        // Taille minimale ; quand la place est plus haute (fenêtre centrale alignée sur la courbe d'usure),
        // les lignes s'espacent, les barres s'épaississent (jusqu'à MaxBarH) et la légende descend en bas.
        const double RowH = 54, BarH = 22, MaxBarH = 40, LegendH = 58, BarL = 84, RightMargin = 32, Top = 12;

        public static readonly DependencyProperty DaysProperty = DependencyProperty.Register(nameof(Days), typeof(IList<TimelineDay>), typeof(TimelineChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty AcBrushProperty = DependencyProperty.Register(nameof(AcBrush), typeof(Brush), typeof(TimelineChart), Render());
        public static readonly DependencyProperty BatteryBrushProperty = DependencyProperty.Register(nameof(BatteryBrush), typeof(Brush), typeof(TimelineChart), Render());
        public static readonly DependencyProperty SuspendedBrushProperty = DependencyProperty.Register(nameof(SuspendedBrush), typeof(Brush), typeof(TimelineChart), Render());
        public static readonly DependencyProperty UnknownBrushProperty = DependencyProperty.Register(nameof(UnknownBrush), typeof(Brush), typeof(TimelineChart), Render());
        public static readonly DependencyProperty EmptyBrushProperty = DependencyProperty.Register(nameof(EmptyBrush), typeof(Brush), typeof(TimelineChart), Render());

        public IList<TimelineDay> Days { get { return (IList<TimelineDay>)GetValue(DaysProperty); } set { SetValue(DaysProperty, value); } }
        /// <summary>Secteur : aplat semantic.color.chart.primary.</summary>
        public Brush AcBrush { get { return (Brush)GetValue(AcBrushProperty); } set { SetValue(AcBrushProperty, value); } }
        /// <summary>Sur batterie : chart.secondary hachuré en diagonale.</summary>
        public Brush BatteryBrush { get { return (Brush)GetValue(BatteryBrushProperty); } set { SetValue(BatteryBrushProperty, value); } }
        /// <summary>Veille : surface.disabled rayé horizontalement.</summary>
        public Brush SuspendedBrush { get { return (Brush)GetValue(SuspendedBrushProperty); } set { SetValue(SuspendedBrushProperty, value); } }
        /// <summary>Source inconnue : surface.selected pointillé.</summary>
        public Brush UnknownBrush { get { return (Brush)GetValue(UnknownBrushProperty); } set { SetValue(UnknownBrushProperty, value); } }
        /// <summary>Sans données : surface.panel.</summary>
        public Brush EmptyBrush { get { return (Brush)GetValue(EmptyBrushProperty); } set { SetValue(EmptyBrushProperty, value); } }

        readonly List<Tuple<Rect, string>> _hits = new List<Tuple<Rect, string>>();

        protected override Size MeasureOverride(Size constraint)
        {
            var n = Days == null ? 0 : Days.Count;
            var w = double.IsInfinity(constraint.Width) ? 576 : constraint.Width;
            return new Size(w, n == 0 ? 64 : Top + n * RowH + LegendH);
        }

        enum Pattern { Solid, Diagonal, Horizontal, Dots }

        static Brush Hatch(Brush back, Brush fore, Pattern p)
        {
            if (p == Pattern.Solid || back == null) return back;
            const double s = 6;
            var dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(back, null, new RectangleGeometry(new Rect(0, 0, s, s))));
            var pen = new Pen(fore, 1);
            switch (p)
            {
                case Pattern.Diagonal:
                    dg.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(-1, s + 1), new Point(s + 1, -1))));
                    dg.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(-1, 1), new Point(1, -1))));
                    dg.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(s - 1, s + 1), new Point(s + 1, s - 1))));
                    break;
                case Pattern.Horizontal:
                    dg.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, s / 2), new Point(s, s / 2))));
                    break;
                case Pattern.Dots:
                    dg.Children.Add(new GeometryDrawing(fore, null, new RectangleGeometry(new Rect(2, 2, 1.5, 1.5))));
                    break;
            }
            var b = new DrawingBrush(dg)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, s, s), ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, s, s), ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.None,
            };
            b.Freeze();
            return b;
        }

        Brush BrushFor(SegmentKind? k)
        {
            switch (k)
            {
                case SegmentKind.AC: return AcBrush;
                case SegmentKind.Battery: return Hatch(BatteryBrush, Foreground, Pattern.Diagonal);
                case SegmentKind.Suspended: return Hatch(SuspendedBrush, LineBrush, Pattern.Horizontal);
                case SegmentKind.Unknown: return Hatch(UnknownBrush, Foreground, Pattern.Dots);
                default: return EmptyBrush;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            _hits.Clear();
            var w = ActualWidth;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));   // zone de survol
            var days = Days;
            if (days == null || days.Count == 0)
            {
                dc.DrawText(Text("Aucun historique exploitable.", FontSize, MutedBrush, FontWeights.Normal), new Point(0, 20));
                return;
            }
            double barR = w - RightMargin, barW = barR - BarL;
            // Remplissage de la hauteur disponible (jamais moins que la taille minimale)
            double rowH = Math.Max(RowH, (ActualHeight - Top - LegendH) / days.Count);
            double barH = Math.Min(MaxBarH, BarH + (rowH - RowH) * 0.5);
            var outline = PenOf(LineBrush, 1);
            var mark = PenOf(GridBrush, 1);
            var brushes = new Dictionary<SegmentKind, Brush>();
            foreach (SegmentKind k in Enum.GetValues(typeof(SegmentKind))) brushes[k] = BrushFor(k);

            for (int row = 0; row < days.Count; row++)
            {
                var day = days[row];
                double y = row * rowH + Top;
                dc.DrawText(Text(day.Date.ToString("dd'/'MM"), FontSize, AccentBrush, FontWeights.SemiBold), new Point(0, y - 2));
                dc.DrawText(Text(day.Date.ToString("yyyy"), CaptionSize, MutedBrush, FontWeights.Normal), new Point(0, y + 17));

                var track = new Rect(BarL, y, barW, barH);
                dc.DrawRectangle(EmptyBrush, null, track);
                dc.PushClip(new RectangleGeometry(track));
                foreach (var seg in day.Segments)
                {
                    double x = BarL + Math.Round(seg.StartFraction * barW);
                    double sw = Math.Max(3, Math.Round(seg.WidthFraction * barW));
                    sw = Math.Min(sw, barR - x);
                    if (sw <= 0) continue;
                    var r = new Rect(x, y, sw, barH);
                    dc.DrawRectangle(brushes[seg.Kind], null, r);
                    _hits.Add(Tuple.Create(r, seg.Tip));
                }
                dc.Pop();
                foreach (var h in new[] { 6, 12, 18 })
                {
                    double xm = BarL + Math.Round(h / 24.0 * barW);
                    dc.DrawLine(h == 12 ? outline : mark, new Point(xm, y - 1), new Point(xm, y + barH));
                }
                dc.DrawRectangle(null, outline, new Rect(BarL + 0.5, y + 0.5, barW - 1, barH - 1));

                double ly = y + barH + 2;
                for (int i = 0; i <= 4; i++)
                {
                    var t = Text((i * 6) + "h", CaptionSize, MutedBrush, FontWeights.Normal);
                    double x = BarL + barW * i / 4.0 - (i == 0 ? 0 : i == 4 ? t.Width : t.Width / 2);
                    dc.DrawText(t, new Point(x, ly));
                }
            }

            // Légende : motif + mot, 3 par ligne
            double legY = days.Count * rowH + Top + 4;
            var items = new[]
            {
                Tuple.Create((SegmentKind?)SegmentKind.AC, "Secteur (AC)"),
                Tuple.Create((SegmentKind?)SegmentKind.Battery, "Sur batterie"),
                Tuple.Create((SegmentKind?)SegmentKind.Suspended, "Veille"),
                Tuple.Create((SegmentKind?)SegmentKind.Unknown, "Source inconnue"),
                Tuple.Create((SegmentKind?)null, "Sans données"),
            };
            double colW = (w - 4) / 3;
            for (int j = 0; j < items.Length; j++)
            {
                double lx = (j % 3) * colW, lyy = legY + (j / 3) * 22;
                var box = new Rect(lx + 0.5, lyy + 3.5, 14, 14);
                dc.DrawRectangle(items[j].Item1.HasValue ? brushes[items[j].Item1.Value] : EmptyBrush, outline, box);
                dc.DrawText(Text(items[j].Item2, CaptionSize, MutedBrush, FontWeights.Normal, colW - 24), new Point(lx + 22, lyy));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.GetPosition(this);
            var hit = _hits.FirstOrDefault(h => h.Item1.Contains(p));
            SetTip(hit == null ? null : hit.Item2);
        }
    }
}
