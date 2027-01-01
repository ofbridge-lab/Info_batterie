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
    /// Courbe d'usure (moteur 2.7.000) : capacité pleine de chaque relevé en % de la référence de la santé.
    /// Repères 80 % (tirets) et 60 % (pointillés) = seuils du verdict ; chutes brutales confirmées en rouge ;
    /// remplacement de batterie = trait vertical et courbe interrompue. Aucune extrapolation.
    /// </summary>
    public class WearChart : ChartBase
    {
        const double PlotL = 52, PlotT = 56, PlotB = 188, RightMargin = 18, ChartH = 280;

        public static readonly DependencyProperty AnalysisProperty = DependencyProperty.Register(nameof(Analysis), typeof(BatteryAnalysis), typeof(WearChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty CurveBrushProperty = DependencyProperty.Register(nameof(CurveBrush), typeof(Brush), typeof(WearChart), Render());
        public static readonly DependencyProperty WarningBrushProperty = DependencyProperty.Register(nameof(WarningBrush), typeof(Brush), typeof(WearChart), Render());
        public static readonly DependencyProperty ErrorBrushProperty = DependencyProperty.Register(nameof(ErrorBrush), typeof(Brush), typeof(WearChart), Render());
        public static readonly DependencyProperty SurfaceBrushProperty = DependencyProperty.Register(nameof(SurfaceBrush), typeof(Brush), typeof(WearChart), Render());

        public BatteryAnalysis Analysis { get { return (BatteryAnalysis)GetValue(AnalysisProperty); } set { SetValue(AnalysisProperty, value); } }
        /// <summary>semantic.color.chart.primary.</summary>
        public Brush CurveBrush { get { return (Brush)GetValue(CurveBrushProperty); } set { SetValue(CurveBrushProperty, value); } }
        /// <summary>semantic.color.status.warning.foreground (seuil 80 %).</summary>
        public Brush WarningBrush { get { return (Brush)GetValue(WarningBrushProperty); } set { SetValue(WarningBrushProperty, value); } }
        /// <summary>semantic.color.status.error.foreground (seuil 60 %, chutes).</summary>
        public Brush ErrorBrush { get { return (Brush)GetValue(ErrorBrushProperty); } set { SetValue(ErrorBrushProperty, value); } }
        /// <summary>Fond de la carte (anneau du dernier point).</summary>
        public Brush SurfaceBrush { get { return (Brush)GetValue(SurfaceBrushProperty); } set { SetValue(SurfaceBrushProperty, value); } }

        readonly List<Tuple<double, WearPoint>> _hits = new List<Tuple<double, WearPoint>>();

        protected override Size MeasureOverride(Size constraint)
        {
            return new Size(double.IsInfinity(constraint.Width) ? 576 : constraint.Width, ChartH);
        }

        protected override void OnRender(DrawingContext dc)
        {
            _hits.Clear();
            var a = Analysis;
            var w = ActualWidth;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
            if (a == null || !a.WearOK) return;
            var pts = a.Wear;
            var valid = pts.Where(p => !p.Partial).ToList();   // relevés partiels : marqués sur la courbe, hors échelle et hors calculs
            double plotR = w - RightMargin;

            // Échelle : de 100 % (ou plus haut) jusqu'au plus bas relevé, arrondie à 10, jamais au-dessus de 60 %
            double minP = valid.Min(p => p.Percent), maxP = valid.Max(p => p.Percent);
            double yLo = Math.Min(60, Math.Floor((minP - 5) / 10) * 10), yHi = Math.Max(100, Math.Ceiling(maxP / 10) * 10);
            // Étiquettes de remplacement en haut du tracé : garder une bande libre au-dessus de la courbe pour ne pas l'écrire dessus
            if (pts.Any(p => p.Changed)) yHi = Math.Max(yHi, Math.Ceiling((maxP + 6) / 10) * 10);
            DateTime t0 = pts[0].Date, t1 = pts[pts.Count - 1].Date;
            double span = Math.Max(1, (t1 - t0).TotalSeconds);
            Func<DateTime, double> toX = d => PlotL + (plotR - PlotL) * ((d - t0).TotalSeconds / span);
            Func<double, double> toY = pct => PlotB - (PlotB - PlotT) * ((pct - yLo) / (yHi - yLo));

            // Deux valeurs distinctes : santé calculée à l'ouverture et dernier relevé de l'historique
            var last = valid[valid.Count - 1];
            var left = Text("À l'ouverture : " + a.HealthValueText, FontSize, Foreground, FontWeights.SemiBold, w / 2 - 8);
            dc.DrawText(left, new Point(0, 0));
            var right = Text("Dernier relevé (" + Fmt.Date(last.Date) + ") : " + Fmt.Percent(last.Percent), FontSize, AccentBrush, FontWeights.SemiBold, w / 2 - 8);
            dc.DrawText(right, new Point(w - right.WidthIncludingTrailingWhitespace, 0));
            dc.DrawText(Text("Historique relatif à sa référence, pas une mesure en direct.", CaptionSize, MutedBrush, FontWeights.Normal, w), new Point(0, 24));

            var grid = PenOf(GridBrush, 1);
            for (double v = yLo; v <= yHi; v += 10)
            {
                double y = toY(v);
                dc.DrawLine(grid, new Point(PlotL, y), new Point(plotR, y));
                var t = Text(v.ToString("0") + " %", CaptionSize, MutedBrush, FontWeights.Normal);
                dc.DrawText(t, new Point(PlotL - 6 - t.Width, y - t.Height / 2));
            }
            var dash80 = new DashStyle(new double[] { 4, 3 }, 0);
            var dot60 = new DashStyle(new double[] { 1, 2 }, 0);
            if (80 >= yLo && 80 <= yHi) dc.DrawLine(PenOf(WarningBrush, 1.5, dash80), new Point(PlotL, toY(80)), new Point(plotR, toY(80)));
            if (60 >= yLo && 60 <= yHi) dc.DrawLine(PenOf(ErrorBrush, 1.5, dot60), new Point(PlotL, toY(60)), new Point(plotR, toY(60)));

            // Dates : début, MILIEU DE LA PÉRIODE, fin
            foreach (var tk in new[] { Tuple.Create(t0, 0), Tuple.Create(t0.AddSeconds(span / 2), 1), Tuple.Create(t1, 2) })
            {
                double x = toX(tk.Item1);
                dc.DrawLine(grid, new Point(x, PlotB), new Point(x, PlotB + 3));
                var t = Text(Fmt.Date(tk.Item1), CaptionSize, MutedBrush, FontWeights.Normal);
                double tx = tk.Item2 == 0 ? x : tk.Item2 == 2 ? x - t.Width : x - t.Width / 2;
                dc.DrawText(t, new Point(tx, PlotB + 4));
            }

            // Courbe (interrompue au remplacement de batterie) + points ; chutes brutales en rouge
            var curve = PenOf(CurveBrush, 2);
            var drop = PenOf(ErrorBrush, 2);
            // Remplacements : un trait par relevé signalé, mais une seule étiquette par groupe de traits trop proches
            // (4 changements en un mois se chevauchaient : « batterie remplacée » ×4 illisible).
            var changedX = pts.Where(p => p.Changed).Select(p => toX(p.Date)).ToList();
            var accentPen = PenOf(AccentBrush, 1);
            foreach (var x in changedX) dc.DrawLine(accentPen, new Point(x, PlotT), new Point(x, PlotB));
            const string singleLabel = "batterie changée ou reconnectée";
            double groupW = Math.Max(
                Text("99 changements de batterie", CaptionSize, AccentBrush, FontWeights.Normal).WidthIncludingTrailingWhitespace,
                Text(singleLabel, CaptionSize, AccentBrush, FontWeights.Normal).WidthIncludingTrailingWhitespace) + 6;
            for (int i = 0; i < changedX.Count; )
            {
                int j = i + 1;
                while (j < changedX.Count && changedX[j] - changedX[i] < groupW) j++;
                int n = j - i;
                var label = Text(n == 1 ? singleLabel : n + " changements de batterie", CaptionSize, AccentBrush, FontWeights.Normal);
                double lx = Math.Min(changedX[i] + 3, plotR - label.WidthIncludingTrailingWhitespace);
                dc.DrawText(label, new Point(Math.Max(PlotL, lx), PlotT));
                i = j;
            }

            Point? prev = null;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var pt = new Point(toX(p.Date), toY(Math.Max(yLo, p.Percent)));
                if (p.Partial)
                {
                    // Relevé partiel : cercle creux, jamais relié à la courbe (qui saute par-dessus)
                    dc.DrawEllipse(null, PenOf(MutedBrush, 1.5), pt, 3.5, 3.5);
                    _hits.Add(Tuple.Create(pt.X, p));
                    continue;
                }
                if (p.Changed) prev = null;
                if (prev.HasValue) dc.DrawLine(p.Drop ? drop : curve, prev.Value, pt);
                var fill = p.Drop ? ErrorBrush : CurveBrush;
                // Relevé isolé entre deux remplacements : aucun trait ne le relie, un point de 3 px passait inaperçu
                bool isolated = !prev.HasValue && (i == pts.Count - 1 || pts[i + 1].Changed);
                if (isolated) dc.DrawEllipse(fill, null, pt, 3.5, 3.5);
                else dc.DrawRectangle(fill, null, new Rect(pt.X - 1.5, pt.Y - 1.5, 3, 3));
                _hits.Add(Tuple.Create(pt.X, p));
                prev = pt;
            }
            if (prev.HasValue)
            {
                dc.DrawEllipse(last.Drop ? ErrorBrush : CurveBrush, PenOf(SurfaceBrush, 1.5), prev.Value, 4.5, 4.5);
            }

            // Légende (trait + mot) et référence
            double legY = PlotB + 30;
            dc.DrawLine(curve, new Point(0, legY + 9), new Point(18, legY + 9));
            dc.DrawText(Text("Capacité relative", CaptionSize, MutedBrush, FontWeights.Normal), new Point(23, legY));
            double colW = w / 3;
            dc.DrawLine(PenOf(WarningBrush, 1.5, dash80), new Point(colW, legY + 9), new Point(colW + 18, legY + 9));
            dc.DrawText(Text("Seuil 80 %", CaptionSize, MutedBrush, FontWeights.Normal), new Point(colW + 23, legY));
            dc.DrawLine(PenOf(ErrorBrush, 1.5, dot60), new Point(2 * colW, legY + 9), new Point(2 * colW + 18, legY + 9));
            dc.DrawText(Text("Seuil 60 %", CaptionSize, MutedBrush, FontWeights.Normal), new Point(2 * colW + 23, legY));

            var start = Text("Départ : " + Fmt.Percent(valid[0].Percent), CaptionSize, MutedBrush, FontWeights.Normal);
            dc.DrawText(Text(a.WearReferenceText, CaptionSize, Foreground, FontWeights.Normal, w - start.Width - 12), new Point(0, legY + 22));
            dc.DrawText(start, new Point(w - start.Width, legY + 22));
            dc.DrawText(Text(a.WearDropText, CaptionSize, a.WearDrops.Count > 0 ? ErrorBrush : MutedBrush, FontWeights.Normal, w), new Point(0, legY + 44));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.GetPosition(this);
            Tuple<double, WearPoint> best = null; double bd = 1e9;
            foreach (var h in _hits) { var dx = Math.Abs(h.Item1 - p.X); if (dx < bd) { bd = dx; best = h; } }
            string tip = null;
            if (best != null && bd <= 8 && p.Y >= PlotT && p.Y <= PlotB + 4)
            {
                tip = BatteryAnalysis.WearPointTip(best.Item2);
                if (best.Item2.Changed)
                    tip += "\n\nWindows signale un changement de batterie à ce relevé : remplacement, " +
                           "ou batterie déconnectée puis reconnectée (connecteur, protection de la batterie).";
            }
            SetTip(tip);
        }
    }
}
