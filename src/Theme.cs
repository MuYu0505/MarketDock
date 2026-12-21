using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MarketDock
{
    internal static class Palette
    {
        // Declared first: the brush fields below call B() during static initialization.
        private static readonly Dictionary<string, SolidColorBrush> Cache = new Dictionary<string, SolidColorBrush>();
        // Editorial desk theme: warm paper, dark ink, muted brass. No neon, no glossy gradients.
        public static readonly Brush Ink = B("#232820");
        public static readonly Brush InkSoft = B("#41453B");
        public static readonly Brush Muted = B("#6E695B");
        public static readonly Brush Dim = B("#8E8676");
        public static readonly Brush Accent = B("#9A7A43");
        public static readonly Brush AccentDeep = B("#7D6131");
        public static readonly Brush AccentText = B("#FBF7EE");
        public static readonly Brush Blue = B("#3F6178");
        public static readonly Brush Up = B("#B34347");
        public static readonly Brush Down = B("#1C735E");
        public static readonly Brush Flat = B("#817B6D");
        public static readonly Brush Warn = B("#956124");
        public static readonly Brush Paper = B("#F2EDE2");
        public static readonly Brush PaperBright = B("#FBF7EF");
        public static readonly Brush Panel = B("#FBF8F1");
        public static readonly Brush PanelRaised = B("#F5F0E6");
        public static readonly Brush PanelHover = B("#F0E9DB");
        public static readonly Brush PanelDeep = B("#EAE3D5");
        public static readonly Brush Line = B("#D9CEBC");
        public static readonly Brush LineSoft = B("#E9E1D3");
        public static readonly Brush Inverse = B("#25332E");
        public static readonly Brush InverseHover = B("#354940");
        public static readonly Brush OnInverse = B("#F8F2E5");
        public static SolidColorBrush B(string hex)
        {
            SolidColorBrush cached;
            lock (Cache) { if (Cache.TryGetValue(hex, out cached)) return cached; }
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var b = new SolidColorBrush(c);
            b.Freeze();
            lock (Cache) Cache[hex] = b;
            return b;
        }

        public static LinearGradientBrush Gradient(string a, string b, double angle)
        {
            var g = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a), (Color)ColorConverter.ConvertFromString(b), angle);
            g.Freeze();
            return g;
        }
    }

    internal static class Fonts
    {
        public static readonly FontFamily Ui = new FontFamily("Microsoft YaHei UI, Segoe UI");
        public static readonly FontFamily Numeric = new FontFamily("Consolas, Microsoft YaHei UI, Segoe UI");
        public static readonly FontFamily Latin = new FontFamily("Segoe UI, Microsoft YaHei UI");
        public static readonly FontFamily Serif = new FontFamily("Georgia, Times New Roman");
    }

    internal static class IconData
    {
        public const string Search = "M9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.44,13.73L14.71,14H15.5L20.5,19L19,20.5L14,15.5V14.71L13.73,14.44C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3M9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5Z";
        public const string Plus = "M19,13H13V19H11V13H5V11H11V5H13V11H19V13Z";
        public const string Close = "M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z";
        public const string Pin = "M16,12V4H17V2H7V4H8V12L6,14V16H11.2V22H12.8V16H18V14L16,12M14,14H10V4H14V14Z";
        public const string PinFilled = "M16,12V4H17V2H7V4H8V12L6,14V16H11.2V22H12.8V16H18V14L16,12Z";
        public const string Refresh = "M17.65,6.35C16.2,4.9 14.21,4 12,4A8,8 0 0,0 4,12A8,8 0 0,0 12,20C15.73,20 18.84,17.45 19.73,14H17.65C16.83,16.33 14.61,18 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6C13.66,6 15.14,6.69 16.22,7.78L13,11H20V4L17.65,6.35Z";
        public const string Trash = "M19,4H15.5L14.5,3H9.5L8.5,4H5V6H19M6,19A2,2 0 0,0 8,21H16A2,2 0 0,0 18,19V7H6V19M8,9H10V19H8V9M14,9H16V19H14V9Z";
        public const string Check = "M21,7L9,19L3.5,13.5L4.91,12.09L9,16.17L19.59,5.59L21,7Z";
        public const string Chart = "M3,3V21H21V19H5V3H3M7,13L10,10L13,13L18,8L19.5,9.5L13,16L10,13L8,15L7,13Z";
        public const string Trend = "M3.5,18.5L9.5,12.5L13.5,16.5L20.5,8.5L16,8.5V6.5H24V14.5H22V10L14,19L10,15L5,21L3.5,18.5Z";
        public const string Chevron = "M8.59,16.59L13.17,12L8.59,7.41L10,6L16,12L10,18L8.59,16.59Z";
        public const string ChevronLeft = "M15.41,7.41L14,6L8,12L14,18L15.41,16.59L10.83,12L15.41,7.41Z";
        public const string ChevronUp = "M7.41,15.41L12,10.83L16.59,15.41L18,14L12,8L6,14L7.41,15.41Z";
        public const string Globe = "M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M11,19.93C8.83,19.69 7.12,17.99 6.75,16H9V14H6.07C6.03,13.67 6,13.34 6,13V11H9V9H6.37C6.55,8.39 6.83,7.81 7.2,7.3L8.7,8.8L10.1,7.4L8.6,5.9C9.6,5.34 10.75,5.03 12,5.03C13.25,5.03 14.4,5.34 15.4,5.9L13.9,7.4L15.3,8.8L16.8,7.3C17.17,7.81 17.45,8.39 17.63,9H15V11H18V13C18,13.34 17.97,13.67 17.93,14H15V16H17.25C16.88,17.99 15.17,19.69 13,19.93V16H11V19.93Z";
    }

    internal static class Ui
    {
        public static TextBlock Txt(string text, double size, Brush fg, bool semi = false, bool numeric = false)
        {
            var t = new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = fg,
                FontFamily = numeric ? Fonts.Numeric : Fonts.Ui,
                FontWeight = semi ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            TextOptions.SetTextFormattingMode(t, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(t, TextRenderingMode.Grayscale);
            return t;
        }

        public static Border Box(UIElement child, Brush bg, double radius, Thickness padding)
        {
            return new Border
            {
                Background = bg, CornerRadius = new CornerRadius(radius), Padding = padding,
                Child = child, SnapsToDevicePixels = true,
                UseLayoutRounding = true
            };
        }

        public static FrameworkElement Icon(string data, double size, Brush fill)
        {
            var path = new Path
            {
                Data = Geometry.Parse(data), Fill = fill, Width = 24, Height = 24,
                Stretch = Stretch.Uniform, SnapsToDevicePixels = true
            };
            return new Viewbox
            {
                Width = size, Height = size, Child = path, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
        }

        public static void Clickable(FrameworkElement element, Action onClick)
        {
            var actionBorder = element as ActionBorder;
            if (actionBorder != null)
            {
                actionBorder.Activated += onClick;
                return;
            }
            element.Cursor = Cursors.Hand;
            element.MouseLeftButtonUp += (s, e) => { onClick(); e.Handled = true; };
            element.Focusable = true;
            KeyboardNavigation.SetIsTabStop(element, true);
            element.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter || e.Key == Key.Space) { onClick(); e.Handled = true; }
            };
        }

        public static void Hover(FrameworkElement element, Action<bool> changed)
        {
            element.MouseEnter += (s, e) => changed(true);
            element.MouseLeave += (s, e) => changed(false);
        }

        public static ScaleTransform Scale(UIElement element, double initial)
        {
            var scale = new ScaleTransform(initial, initial);
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = scale;
            return scale;
        }

        public static System.Windows.Media.Effects.DropShadowEffect Shadow(double blur, double opacity, double depth, double direction = 270)
        {
            return new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = blur, Opacity = opacity, ShadowDepth = depth, Direction = direction,
                Color = Colors.Black, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
            };
        }

        public static System.Windows.Media.Effects.DropShadowEffect WarmShadow(double blur, double opacity, double depth)
        {
            return new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = blur, Opacity = opacity, ShadowDepth = depth, Direction = 270,
                Color = (Color)ColorConverter.ConvertFromString("#2A2014"), RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
            };
        }

        public static string KindName(string kind)
        {
            switch (kind)
            {
                case "stock": return "股票";
                case "swap": return "永续合约";
                case "etf": return "ETF";
                case "index": return "指数";
                case "futures": return "期货";
                case "crypto": return "加密现货";
                case "commodity": return "黄金现货";
                case "currency": return "外汇";
                default: return "行情";
            }
        }
    }

    internal static class Fmt
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Price(double price, FavoriteItem f)
        {
            if (double.IsNaN(price) || double.IsInfinity(price)) return "—";
            int d = f.Decimals < 0 || f.Decimals > 8 ? 2 : f.Decimals;
            string n = price.ToString("N" + d, Inv);
            if (Prefixed(f)) return "$" + n;
            return n;
        }

        private static bool Prefixed(FavoriteItem f)
        {
            if (f == null) return false;
            if (f.Source == Catalog.SrcGold) return true;
            if (f.Source == Catalog.SrcYahoo)
                return f.Kind == "stock" || f.Kind == "etf" || f.Kind == "futures" || f.Kind == "crypto" || f.Kind == "commodity";
            return false;
        }

        public static string BandChange(Quote q)
        {
            if (q == null || !q.HasChange || double.IsNaN(q.ChangePct)) return "—";
            if (Math.Abs(q.ChangePct) < 0.0005) return "0.00%";
            return (q.ChangePct > 0 ? "+" : "−") + Math.Abs(q.ChangePct).ToString("0.00", Inv) + "%";
        }

        public static string Pct(Quote q)
        {
            if (q == null || !q.HasChange || double.IsNaN(q.ChangePct)) return "涨跌 —";
            if (Math.Abs(q.ChangePct) < 0.0005) return "0.00%";
            return (q.ChangePct > 0 ? "+" : "−") + Math.Abs(q.ChangePct).ToString("0.00", Inv) + "%";
        }

        public static string AbsChange(Quote q, FavoriteItem f)
        {
            if (q == null || !q.HasChange || double.IsNaN(q.ChangeAbs)) return "";
            if (Math.Abs(q.ChangeAbs) < 0.000005) return "0.00";
            int d = f.Decimals < 0 || f.Decimals > 6 ? 2 : f.Decimals;
            string sign = q.ChangeAbs > 0 ? "+" : "−";
            string n = Math.Abs(q.ChangeAbs).ToString("N" + d, Inv);
            return sign + (Prefixed(f) ? "$" : "") + n;
        }

        public static Brush ChangeColor(Quote q)
        {
            if (q == null || !q.HasChange || double.IsNaN(q.ChangePct) || Math.Abs(q.ChangePct) < 0.0005) return Palette.Flat;
            return q.ChangePct > 0 ? Palette.Up : Palette.Down;
        }

        public static string TimeLocal(DateTime utc)
        {
            if (utc.Year < 2000) return "—";
            return utc.ToLocalTime().ToString("HH:mm:ss", Inv);
        }

        public static string VolumeShort(double v)
        {
            if (double.IsNaN(v) || v <= 0) return "—";
            if (v >= 1e12) return (v / 1e12).ToString("0.00", Inv) + "万亿";
            if (v >= 1e8) return (v / 1e8).ToString("0.00", Inv) + "亿";
            if (v >= 1e4) return (v / 1e4).ToString("0.00", Inv) + "万";
            return v.ToString("N0", Inv);
        }

        public static bool IsValidPrice(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v) && v > 0;
        }
    }
}
