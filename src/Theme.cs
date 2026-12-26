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
        private static readonly List<Action<bool>> Changes = new List<Action<bool>>();
        private static Brush Tone(string dark, string light)
        {
            var a = (Color)ColorConverter.ConvertFromString("#" + dark);
            var b = (Color)ColorConverter.ConvertFromString("#" + light);
            var brush = new SolidColorBrush(a);
            Changes.Add(isLight => brush.Color = isLight ? b : a);
            return brush;
        }
        public static void SetLight(bool light)
        {
            foreach (var change in Changes) change(light);
        }
        public static readonly Brush Ink = Tone("EDF3FC", "172134");
        public static readonly Brush InkSoft = Tone("C3CDDE", "35445E");
        public static readonly Brush Muted = Tone("9BAAC2", "566781");
        public static readonly Brush Dim = Tone("8697B1", "657590");
        public static readonly Brush Accent = Tone("709EFF", "345FE0");
        public static readonly Brush AccentDeep = Tone("92B4FF", "2E56CD");
        public static readonly Brush Up = Tone("FF7886", "C12C46");
        public static readonly Brush Down = Tone("32D6AE", "008568");
        public static readonly Brush UpSoft = Tone("392532", "FFECEF");
        public static readonly Brush DownSoft = Tone("103930", "DDF7EF");
        public static readonly Brush Flat = Tone("9EAFC8", "697A94");
        public static readonly Brush Warn = Tone("F3BB65", "AC6501");
        public static readonly Brush Paper = Tone("121925", "FFFFFF");
        public static readonly Brush PaperBright = Tone("1C2636", "F4F7FB");
        public static readonly Brush Panel = Tone("121925", "FFFFFF");
        public static readonly Brush PanelRaised = Tone("182232", "F5F8FC");
        public static readonly Brush PanelHover = Tone("202D42", "EEF4FF");
        public static readonly Brush PanelDeep = Tone("202F4F", "E6EFFE");
        public static readonly Brush Line = Tone("2D3B50", "D7E0ED");
        public static readonly Brush LineSoft = Tone("232F41", "E7EDF5");
        public static readonly Brush Inverse = Tone("3967EB", "325FDE");
        public static readonly Brush InverseHover = Tone("507FF8", "244DC3");
        public static readonly Brush OnInverse = Tone("FFFFFF", "FFFFFF");
        public static readonly Brush Violet = Tone("C0A4FF", "7342BE");
        public static readonly Brush VioletSoft = Tone("302944", "F1EBFF");
    }

    internal static class Fonts
    {
        public static readonly FontFamily Ui = new FontFamily("Microsoft YaHei UI, Segoe UI");
        public static readonly FontFamily Numeric = new FontFamily("Segoe UI, Microsoft YaHei UI");
    }

    internal static class IconData
    {
        public const string Bell = "M12 1 A2 2 0 0 0 10 3 C6 4 5 7 5 10 L5 14 3 17 3 19 21 19 21 17 19 14 19 10 C19 7 18 4 14 3 A2 2 0 0 0 12 1 Z M12 5 C16 5 17 8 17 10 L17 15 18.4 17 5.6 17 7 15 7 10 C7 8 8 5 12 5 Z M9 20 A3 3 0 0 0 15 20 Z";
        public const string Star = "M12,1 L15.3,8 23,9 17.4,14.6 18.8,22.3 12,18.6 5.2,22.3 6.6,14.6 1,9 8.7,8 Z";
        public const string OutlineStar = Star + " M12,5.6 L14,9.8 18.8,10.5 15.2,14 16.1,18.6 12,16.4 7.9,18.6 8.8,14 5.2,10.5 10,9.8 Z";
        public const string Moon = "M10 2 A10 10 0 1 0 22 14 A9 9 0 0 1 10 2 Z";
        public const string Sun = "M12,6 A6,6 0 1 1 11.99,6Z M11,0h2v4h-2Z M11,20h2v4h-2Z M0,11h4v2h-4Z M20,11h4v2h-4Z M3,4L4,3 7,6 6,7Z M17,18L18,17 21,20 20,21Z M3,20L6,17 7,18 4,21Z M17,6L20,3 21,4 18,7Z";
        public const string More = "M2 12 A2 2 0 1 1 6 12 A2 2 0 1 1 2 12 Z M10 12 A2 2 0 1 1 14 12 A2 2 0 1 1 10 12 Z M18 12 A2 2 0 1 1 22 12 A2 2 0 1 1 18 12 Z";
        public const string ChevronDown = "M7 9L12 14 17 9 18.5 10.5 12 17 5.5 10.5Z";
        public const string Search = "M9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.44,13.73L14.71,14H15.5L20.5,19L19,20.5L14,15.5V14.71L13.73,14.44C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3M9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5Z";
        public const string Close = "M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z";
        public const string Pin = "M16,12V4H17V2H7V4H8V12L6,14V16H11.2V22H12.8V16H18V14L16,12M14,14H10V4H14V14Z";
        public const string PinFilled = "M16,12V4H17V2H7V4H8V12L6,14V16H11.2V22H12.8V16H18V14L16,12Z";
        public const string Refresh = "M17.65,6.35C16.2,4.9 14.21,4 12,4A8,8 0 0,0 4,12A8,8 0 0,0 12,20C15.73,20 18.84,17.45 19.73,14H17.65C16.83,16.33 14.61,18 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6C13.66,6 15.14,6.69 16.22,7.78L13,11H20V4L17.65,6.35Z";
        public const string Trend = "M3.5,18.5L9.5,12.5L13.5,16.5L20.5,8.5L16,8.5V6.5H24V14.5H22V10L14,19L10,15L5,21L3.5,18.5Z";
        public const string ChevronUp = "M7.41,15.41L12,10.83L16.59,15.41L18,14L12,8L6,14L7.41,15.41Z";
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
            if (numeric) System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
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

        public static ActionBorder Button(UIElement child, string tip, Action click, bool primary = false)
        {
            var b = new ActionBorder {
                CornerRadius = new CornerRadius(7), Height = 32, Background = primary ? Palette.Inverse : Brushes.Transparent,
                Child = child, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(8,0,8,0)
            };
            AutomationProperties.SetName(b, tip);
            b.Activated += click;
            Hover(b, h => b.Background = primary ? (h ? Palette.InverseHover : Palette.Inverse)
                                                : (h ? Palette.PanelHover : Brushes.Transparent));
            return b;
        }
        public static ActionBorder Tool(string icon, string tip, Action click, Brush fg = null, double size = 16)
        {
            var b = Button(Icon(icon, size, fg ?? Palette.Muted), tip, click);
            b.Width = 32;
            b.Padding = new Thickness(0);
            return b;
        }
        public static ActionBorder LabelButton(string text, Action click, bool primary = false)
        {
            var t = Txt(text, 12.5, primary ? Palette.OnInverse : Palette.InkSoft, true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return Button(t, text, click, primary);
        }
        public static StackPanel Line(params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var item in items) sp.Children.Add(item);
            return sp;
        }
        public static Grid Columns(double[] widths, params UIElement[] items)
        {
            var grid = new Grid();
            foreach (double w in widths)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? GridLength.Auto :
                    (w < 0 ? new GridLength(-w, GridUnitType.Star) : new GridLength(w)) });
            for (int i = 0; i < items.Length; i++) { Grid.SetColumn(items[i], i); grid.Children.Add(items[i]); }
            return grid;
        }
        public static TextBox Input(string name, string value)
        {
            var field = new TextBox {
                FontFamily = Fonts.Ui, FontSize = 13, Foreground = Palette.Ink, CaretBrush = Palette.Ink,
                VerticalContentAlignment = VerticalAlignment.Center, Text = value ?? "", Padding = new Thickness(6,0,6,0),
                BorderThickness = new Thickness(1), Background = Palette.PaperBright, BorderBrush = Palette.Line,
                Height = 32, MaxLength = 24
            };
            AutomationProperties.SetName(field, name);
            SpellCheck.SetIsEnabled(field, false);
            return field;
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

        public static System.Windows.Media.Effects.DropShadowEffect Shadow(double blur, double opacity, double depth, double direction = 270)
        {
            return new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = blur, Opacity = opacity, ShadowDepth = depth, Direction = direction,
                Color = Colors.Black, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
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
            int d = f.Decimals < 0 || f.Decimals > 10 ? 2 : f.Decimals;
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
            if (Math.Abs(q.ChangePct) < 0.005) return "0.00%";
            return (q.ChangePct > 0 ? "+" : "−") + Math.Abs(q.ChangePct).ToString("0.00", Inv) + "%";
        }

        public static string Pct(Quote q)
        {
            if (q == null || !q.HasChange || double.IsNaN(q.ChangePct)) return "涨跌 —";
            if (Math.Abs(q.ChangePct) < 0.005) return "0.00%";
            return (q.ChangePct > 0 ? "+" : "−") + Math.Abs(q.ChangePct).ToString("0.00", Inv) + "%";
        }

        public static string AbsChange(Quote q, FavoriteItem f)
        {
            if (q == null || !q.HasChange || double.IsNaN(q.ChangeAbs)) return "";
            if (q.ChangeAbs == 0) return "0.00";
            int d = f.Decimals < 0 || f.Decimals > 10 ? 2 : f.Decimals;
            string sign = q.ChangeAbs > 0 ? "+" : "−";
            string n = Math.Abs(q.ChangeAbs).ToString("N" + d, Inv);
            return sign + (Prefixed(f) ? "$" : "") + n;
        }

        public static Brush ChangeColor(Quote q)
        {
            if (q == null || !q.HasChange || double.IsNaN(q.ChangePct) || Math.Abs(q.ChangePct) < 0.005) return Palette.Flat;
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
