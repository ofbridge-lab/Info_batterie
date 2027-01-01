using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace OfbridgeLab.Olds.Wpf
{
    /// <summary>
    /// Adaptation à l'écran où se trouve la fenêtre (docs\PETITS_ECRANS.md) : zone de travail de CET écran (pas de l'écran principal),
    /// densité compacte sous semantic.breakpoint.compactHeight. Source : Battery Monitor .NET 3.0.001.
    /// </summary>
    public static class ScreenLayout
    {
        /// <summary>Hauteur de zone de travail (DIP) sous laquelle la densité compacte s'applique : jeton OLDS 1.3.1.</summary>
        public static double CompactBelowHeight
        {
            get
            {
                var v = Application.Current == null ? null : Application.Current.TryFindResource("semantic.breakpoint.compactHeight");
                return v is double ? (double)v : 900;   // repli = valeur du jeton, si les ressources générées manquent
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX
        {
            public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnum cb, IntPtr data);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        delegate bool MonitorEnum(IntPtr hMonitor, IntPtr hdc, ref RECT rc, IntPtr data);

        /// <summary>Zone de travail de l'écran de la fenêtre, en DIP de cette fenêtre.</summary>
        public static Rect WorkArea(Window w)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return SystemParameters.WorkArea;
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(MONITORINFOEX)) };
            if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */), ref info)) return SystemParameters.WorkArea;
            var dpi = VisualTreeHelper.GetDpi(w);
            var r = info.rcWork;
            return new Rect(r.Left / dpi.DpiScaleX, r.Top / dpi.DpiScaleY, (r.Right - r.Left) / dpi.DpiScaleX, (r.Bottom - r.Top) / dpi.DpiScaleY);
        }

        /// <summary>Recette : place la fenêtre sur l'écran « \\.\DISPLAYn » (n à partir de 1). Faux si l'écran n'existe pas.</summary>
        public static bool MoveToDisplay(Window w, int n)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            RECT target = default(RECT); bool found = false;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT rc, IntPtr d) =>
            {
                var info = new MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                if (GetMonitorInfo(h, ref info) && info.szDevice != null && info.szDevice.EndsWith("DISPLAY" + n, StringComparison.OrdinalIgnoreCase))
                { target = info.rcWork; found = true; return false; }
                return true;
            }, IntPtr.Zero);
            if (!found || hwnd == IntPtr.Zero) return false;
            SetWindowPos(hwnd, IntPtr.Zero, target.Left + 40, target.Top + 8, 0, 0, 0x0001 | 0x0004 /* NOSIZE | NOZORDER */);
            return true;
        }

        /// <summary>Densité : valeurs prises dans les jetons (layout, layout.compact, spacing, component.button.size). Aucune valeur saisie ici.</summary>
        public static void ApplyDensity(bool compact)
        {
            var r = Application.Current.Resources;
            Func<string, double> t = k => Convert.ToDouble(r[k]);
            double gap = compact ? t("semantic.layout.compact.betweenCards") : t("semantic.layout.betweenCards");
            double pad = compact ? t("semantic.layout.compact.card") : t("semantic.layout.card");
            double inner = compact ? t("semantic.layout.compact.inner") : t("semantic.spacing.s12");
            double row = compact ? t("semantic.layout.compact.row") : t("semantic.spacing.s8");
            double page = compact ? t("semantic.spacing.s8") : t("semantic.spacing.s12");
            r["density.compact"] = compact;
            r["density.gap"] = gap;
            r["density.gapColumn"] = new GridLength(gap);
            r["density.gapRow"] = new GridLength(inner);
            r["density.sectionTop"] = new Thickness(0, gap, 0, 0);
            r["density.innerTop"] = new Thickness(0, inner, 0, 0);
            // Écran principal aéré (WinMedic 0.1.2) : espace entre deux blocs d'une même carte (semantic.layout.largeSection)
            // et marge intérieure confortable (semantic.layout.comfortableCard) ; en compact, valeurs compactes.
            r["density.blockTop"] = new Thickness(0, compact ? gap : t("semantic.layout.largeSection"), 0, 0);
            r["density.cardPaddingComfortable"] = new Thickness(compact ? pad : t("semantic.layout.comfortableCard"));
            r["density.titleBottom"] = new Thickness(0, 0, 0, inner);
            r["density.rowBottom"] = new Thickness(0, 0, 0, row);
            r["density.cardPadding"] = new Thickness(pad);
            r["density.page"] = new Thickness(t("semantic.layout.card"), page, t("semantic.layout.card"), gap);
            r["density.controlHeight"] = compact ? t("component.button.size.compact.height") : t("component.button.size.standard.height");
            double px = compact ? t("component.button.size.compact.paddingX") : t("component.button.size.standard.paddingX");
            double py = compact ? t("semantic.spacing.s4") : t("semantic.spacing.s8");
            r["density.buttonPadding"] = new Thickness(px, py, px, py);
        }
    }
}
