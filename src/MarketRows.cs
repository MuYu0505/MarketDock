using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MarketDock
{
    internal static class RowVisuals
    {
        public static string BadgeText(FavoriteItem f)
        {
            if (f.Source == Catalog.SrcGold) return "Au";
            string s = f.Symbol ?? "";
            if (f.Source == Catalog.SrcOkx)
            {
                s = s.Split('-')[0];
            }
            else
            {
                if (s.StartsWith("^", StringComparison.Ordinal)) s = s.Substring(1);
                if (s.EndsWith("-USD", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
                if (s.EndsWith("=F", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 2);
            }
            s = s.ToUpperInvariant();
            if (s.Length > 4) s = s.Substring(0, 4);
            return s.Length == 0 ? "MD" : s;
        }

        public static Brush BadgeForeground(FavoriteItem f)
        {
            switch (f.Kind)
            {
                case "swap": case "crypto": return Palette.B("#1D6555");
                case "index": return Palette.B("#594A74");
                case "etf": return Palette.B("#355870");
                case "commodity": case "futures": return Palette.B("#785922");
                case "currency": return Palette.B("#2B5F66");
                default: return Palette.B("#2D4960");
            }
        }

        public static Brush BadgeBackground(FavoriteItem f)
        {
            switch (f.Kind)
            {
                case "swap": case "crypto": return Palette.B("#E0ECE5");
                case "index": return Palette.B("#EBE4EF");
                case "etf": return Palette.B("#E3EAF0");
                case "commodity": case "futures": return Palette.B("#F2E7CD");
                case "currency": return Palette.B("#E0EEEC");
                default: return Palette.B("#E6ECEF");
            }
        }

        public static Border Badge(FavoriteItem f)
        {
            string txt = BadgeText(f);
            var tb = Ui.Txt(txt, txt.Length >= 4 ? 9.6 : 11.7, BadgeForeground(f), true, true);
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.TextTrimming = TextTrimming.None;
            return new Border
            {
                Width = 40, Height = 32, CornerRadius = new CornerRadius(5),
                Background = BadgeBackground(f), Child = tb, VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
        }
    }

    /// <summary>One row of the watchlist ledger. The card boundary belongs to the parent panel.</summary>
    internal sealed class FavoriteRow : Border
    {
        public readonly string FavoriteId;
        public int PinnedIndex = -1;
        public event Action<string> PinRequested;
        public event Action<string> RemoveRequested;
        public event Action<string, int> MoveRequested;

        private readonly FavoriteItem _fav;
        private readonly TextBlock _subtitle;
        private readonly TextBlock _price;
        private readonly TextBlock _change;
        private readonly ActionBorder _pinButton;
        private readonly StackPanel _pinContent;
        private readonly ActionBorder _removeButton;
        private readonly System.Windows.Shapes.Path _removeIconPath;
        private readonly StackPanel _orderPanel;
        private DispatcherTimer _flashTimer;
        private bool _pinned;
        private bool _hover;
        private bool _pinHover;
        private bool _flash;

        public FavoriteRow(FavoriteItem fav, Quote quote, string error, bool pinned, bool canMoveLeft, bool canMoveRight)
        {
            _fav = fav;
            FavoriteId = fav.Id;
            _pinned = pinned;
            Height = 58;
            Margin = new Thickness(0);
            CornerRadius = new CornerRadius(0);
            BorderThickness = new Thickness(0, 0, 0, 1);
            BorderBrush = Palette.LineSoft;
            Background = Brushes.Transparent;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(186) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(134) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });

            var badge = RowVisuals.Badge(fav);
            badge.Margin = new Thickness(12, 0, 8, 0);
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);

            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nameText = Ui.Txt(fav.Name, 14.3, Palette.Ink, true);
            nameText.TextTrimming = TextTrimming.CharacterEllipsis;
            names.Children.Add(nameText);
            _subtitle = Ui.Txt("", 10.4, Palette.Muted, false);
            _subtitle.Margin = new Thickness(0, 3.5, 8, 0);
            _subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
            names.Children.Add(_subtitle);
            Grid.SetColumn(names, 1);
            grid.Children.Add(names);

            var priceStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
            _price = Ui.Txt("…", 16.6, Palette.Ink, true, true);
            _price.TextAlignment = TextAlignment.Right;
            _price.HorizontalAlignment = HorizontalAlignment.Stretch;
            _price.TextTrimming = TextTrimming.CharacterEllipsis;
            priceStack.Children.Add(_price);
            _change = Ui.Txt("", 10.6, Palette.Flat, true, true);
            _change.TextAlignment = TextAlignment.Right;
            _change.Margin = new Thickness(0, 2.5, 0, 0);
            priceStack.Children.Add(_change);
            Grid.SetColumn(priceStack, 2);
            grid.Children.Add(priceStack);

            // Taskbar-order controls: only pinned rows show ‹ › and move within the pinned strip.
            _orderPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Width = 48, Visibility = pinned ? Visibility.Visible : Visibility.Collapsed };
            ActionBorder left = MakeOrderButton(IconData.ChevronLeft, canMoveLeft, "在任务栏左移 " + fav.Name, "在任务栏向左移动一位");
            left.Activated += () => { var h = MoveRequested; if (h != null) h(FavoriteId, -1); };
            ActionBorder right = MakeOrderButton(IconData.Chevron, canMoveRight, "在任务栏右移 " + fav.Name, "在任务栏向右移动一位");
            right.Activated += () => { var h = MoveRequested; if (h != null) h(FavoriteId, 1); };
            _orderPanel.Children.Add(left);
            _orderPanel.Children.Add(right);
            Grid.SetColumn(_orderPanel, 3);
            grid.Children.Add(_orderPanel);

            _pinContent = new StackPanel
            {
                Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _pinButton = new ActionBorder
            {
                Width = 132, Height = 30, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                Child = _pinContent, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "固定到任务栏：让该行情一直显示在任务栏"
            };
            AutomationProperties.SetName(_pinButton, "固定到任务栏 " + fav.Name);
            _pinButton.MouseEnter += (s, e) => { _pinHover = true; StylePin(); };
            _pinButton.MouseLeave += (s, e) => { _pinHover = false; StylePin(); };
            _pinButton.Activated += () => { var h = PinRequested; if (h != null) h(FavoriteId); };
            Grid.SetColumn(_pinButton, 4);
            grid.Children.Add(_pinButton);

            var removeIcon = Ui.Icon(IconData.Trash, 13.5, Palette.B("#857D6E"));
            _removeIconPath = (System.Windows.Shapes.Path)((Viewbox)removeIcon).Child;
            _removeButton = new ActionBorder
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent,
                Child = removeIcon, VerticalAlignment = VerticalAlignment.Center, ToolTip = "从自选移除",
                Opacity = 0.7, Margin = new Thickness(0, 0, 4, 0)
            };
            AutomationProperties.SetName(_removeButton, "从自选移除 " + fav.Name);
            _removeButton.MouseEnter += (s, e) => { _removeButton.Background = Palette.B("#F0DDD7"); _removeButton.Opacity = 1; _removeIconPath.Fill = Palette.Up; };
            _removeButton.MouseLeave += (s, e) => { _removeButton.Background = Brushes.Transparent; _removeButton.Opacity = 0.7; _removeIconPath.Fill = Palette.B("#857D6E"); };
            _removeButton.Activated += () => { var h = RemoveRequested; if (h != null) h(FavoriteId); };
            Grid.SetColumn(_removeButton, 5);
            grid.Children.Add(_removeButton);
            Child = grid;

            MouseEnter += (s, e) => { _hover = true; StyleSurface(); };
            MouseLeave += (s, e) => { _hover = false; StyleSurface(); };
            StyleSurface();
            StylePin();
            SetQuote(quote, error);
        }

        private static ActionBorder MakeOrderButton(string icon, bool enabled, string automationName, string tip)
        {
            var button = new ActionBorder
            {
                Width = 22, Height = 27, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent,
                Child = Ui.Icon(icon, 12, enabled ? Palette.InkSoft : Palette.Dim),
                IsEnabled = enabled, Opacity = enabled ? 1.0 : 0.28, ToolTip = tip
            };
            button.Cursor = enabled ? Cursors.Hand : Cursors.Arrow;
            AutomationProperties.SetName(button, automationName);
            button.MouseEnter += (s, e) => { if (enabled) button.Background = Palette.B("#EAE1D0"); };
            button.MouseLeave += (s, e) => { if (enabled) button.Background = Brushes.Transparent; };
            return button;
        }

        public void SetLast(bool last)
        {
            BorderThickness = last ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        }

        public void SetQuote(Quote q, string error)
        {
            string state = q == null ? "" : (q.MarketState ?? "");
            string tail = error != null ? " · 更新重试中" : (q == null ? " · 加载中…" : (state.Length > 0 ? " · " + state : ""));
            _subtitle.Text = _fav.Symbol + " · " + _fav.Market + tail;
            _subtitle.Foreground = error != null ? Palette.Warn : Palette.Muted;
            if (q == null)
            {
                _price.Text = "…";
                _price.Foreground = Palette.Muted;
                _change.Text = error != null ? "暂时无法获取" : "正在获取实时报价";
                _change.Foreground = error != null ? Palette.Warn : Palette.Flat;
                return;
            }
            _price.Text = Fmt.Price(q.Price, _fav);
            _price.Foreground = Palette.Ink;
            if (q.HasChange)
            {
                _change.Text = Fmt.Pct(q) + "    " + Fmt.AbsChange(q, _fav);
                _change.Foreground = Fmt.ChangeColor(q);
            }
            else
            {
                _change.Text = "涨跌 —";
                _change.Foreground = Palette.Flat;
            }
        }

        public void SetPinned(bool pinned)
        {
            _pinned = pinned;
            StylePin();
        }

        private void StyleSurface()
        {
            if (_flash)
            {
                Background = Palette.B("#EEE2C7");
                BorderBrush = Palette.B("#C4AD7D");
            }
            else if (_hover)
            {
                Background = Palette.B("#F1EADD");
                BorderBrush = Palette.B("#DED4C2");
            }
            else
            {
                Background = Brushes.Transparent;
                BorderBrush = Palette.LineSoft;
            }
        }

        public void FlashHighlight()
        {
            _flash = true;
            StyleSurface();
            if (_flashTimer != null) { _flashTimer.Stop(); _flashTimer = null; }
            _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _flashTimer.Tick += (s, e) =>
            {
                _flashTimer.Stop();
                _flash = false;
                StyleSurface();
            };
            _flashTimer.Start();
            BringIntoView();
        }

        private void StylePin()
        {
            _pinContent.Children.Clear();
            Brush fg, bg, border;
            string text;
            if (_pinned)
            {
                fg = Palette.OnInverse;
                bg = _pinHover ? Palette.B("#354940") : Palette.Inverse;
                border = bg;
                text = "已在任务栏 · 取消";
                _pinButton.ToolTip = "已固定到任务栏 · 点击取消，不再显示在任务栏";
                _pinContent.Children.Add(Ui.Icon(IconData.Check, 11, fg));
            }
            else
            {
                fg = Palette.B("#5F4927");
                bg = _pinHover ? Palette.B("#E8DAC0") : Palette.B("#F1E8D6");
                border = _pinHover ? Palette.B("#A88954") : Palette.B("#C8B28C");
                text = "固定到任务栏";
                _pinButton.ToolTip = "固定到任务栏 · 让该行情一直显示在任务栏";
                _pinContent.Children.Add(Ui.Icon(IconData.Pin, 11.5, Palette.AccentDeep));
            }
            var label = Ui.Txt(text, 11.0, fg, true);
            label.Margin = new Thickness(3.5, 0, 0, 0);
            _pinContent.Children.Add(label);
            _pinButton.Background = bg;
            _pinButton.BorderBrush = border;
            AutomationProperties.SetName(_pinButton, (_pinned ? "取消固定到任务栏 " : "固定到任务栏 ") + _fav.Name);
        }
    }

    /// <summary>A search result with an explicit add button (clicking anywhere on the row also adds).</summary>
    internal sealed class SearchResultRow : ActionBorder
    {
        private readonly ActionBorder _addButton;
        private readonly TextBlock _addText;
        private bool _added;
        private bool _hover;
        private bool _buttonHover;
        private readonly Action<SearchCandidate> _onClick;

        public SearchResultRow(SearchCandidate candidate, bool alreadyAdded, Action<SearchCandidate> onClick)
        {
            _onClick = onClick;
            _added = alreadyAdded;
            Height = 58; Margin = new Thickness(0); CornerRadius = new CornerRadius(0);
            BorderThickness = new Thickness(0, 0, 0, 1); BorderBrush = Palette.LineSoft;
            Background = Brushes.Transparent; UseLayoutRounding = true;
            var fav = candidate.Favorite;
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var badge = RowVisuals.Badge(fav);
            badge.Margin = new Thickness(12, 0, 8, 0);
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Ui.Txt(fav.Name, 13.8, Palette.Ink, true);
            names.Children.Add(name);
            var desc = Ui.Txt(candidate.Description, 10.4, Palette.Muted, false);
            desc.Margin = new Thickness(0, 3.5, 12, 0);
            desc.TextTrimming = TextTrimming.CharacterEllipsis;
            names.Children.Add(desc);
            Grid.SetColumn(names, 1);
            grid.Children.Add(names);
            _addText = Ui.Txt(alreadyAdded ? "✓ 已自选" : "＋ 添加", 11.1, Palette.OnInverse, true);
            _addButton = new ActionBorder
            {
                Width = 80, Height = 30, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                Child = _addText, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(_addButton, alreadyAdded ? "已自选 " + fav.Name : "添加 " + fav.Name);
            _addButton.MouseEnter += (s, e) => { _buttonHover = true; StyleButton(); };
            _addButton.MouseLeave += (s, e) => { _buttonHover = false; StyleButton(); };
            _addButton.Activated += () => onClick(candidate);
            Grid.SetColumn(_addButton, 2);
            grid.Children.Add(_addButton);
            Child = grid;
            StyleButton();
            StyleSurface();
            MouseEnter += (s, e) => { _hover = true; StyleSurface(); };
            MouseLeave += (s, e) => { _hover = false; StyleSurface(); };
            Activated += () => _onClick(candidate);
            AutomationProperties.SetName(this, alreadyAdded ? "已自选 " + fav.Name : "添加 " + fav.Name + "，" + candidate.Description);
        }

        public void SetLast(bool last)
        {
            BorderThickness = last ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        }

        private void StyleSurface()
        {
            if (_hover)
            {
                Background = Palette.B("#F2EBDE");
                BorderBrush = Palette.B("#DED3C1");
            }
            else
            {
                Background = Brushes.Transparent;
                BorderBrush = Palette.LineSoft;
            }
        }

        private void StyleButton()
        {
            if (_added)
            {
                _addButton.Background = _buttonHover ? Palette.B("#E7DFD1") : Palette.B("#EFE8DB");
                _addButton.BorderBrush = Palette.B("#D4C9B6");
                _addText.Foreground = Palette.Muted;
            }
            else
            {
                _addButton.Background = _buttonHover ? Palette.B("#354940") : Palette.Inverse;
                _addButton.BorderBrush = _buttonHover ? Palette.B("#354940") : Palette.Inverse;
                _addText.Foreground = Palette.OnInverse;
            }
        }
    }
}
