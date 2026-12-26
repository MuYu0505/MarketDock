using System;
using System.Linq;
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
        public static string Code(FavoriteItem f)
        {
            return f.Source == Catalog.SrcOkx ? f.Symbol.Split('-')[0] :
                (f.Source == Catalog.SrcGold ? "XAU/USD" : f.Symbol);
        }

        public static string Market(FavoriteItem f)
        {
            return f.Source == Catalog.SrcOkx ? "永续" : f.Kind == "stock" ? "美股" :
                f.Source == Catalog.SrcGold ? "现货" : Ui.KindName(f.Kind);
        }

        public static Border Tag(FavoriteItem f)
        {
            bool swap = f.Source == Catalog.SrcOkx;
            bool stock = f.Kind == "stock" || f.Kind == "etf";
            var label = Ui.Txt(Market(f),11,swap ? Palette.AccentDeep : stock ? Palette.Violet : Palette.InkSoft,true);
            var box = Ui.Box(label,swap ? Palette.PanelDeep : stock ? Palette.VioletSoft : Palette.LineSoft,
                4,new Thickness(5,1,5,1));
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Margin = new Thickness(7,1,0,0);
            box.ToolTip = f.Symbol + "  " + f.Market;
            return box;
        }

        public static Grid Table(bool narrow, UIElement name, UIElement chart, UIElement price, UIElement change, UIElement tools)
        {
            var grid = Ui.Columns(narrow ? new double[]{-1,0.1,122,92,96} :
                new double[]{-1.48,-1,142,122,108},name,chart,price,change,tools);
            if (narrow) chart.Visibility=Visibility.Collapsed;
            grid.Margin = new Thickness(12,0,4,0);
            return grid;
        }

        public static Grid Header(bool narrow)
        {
            var trend = Ui.Txt("分钟走势",11.5,Palette.Muted);
            trend.HorizontalAlignment = HorizontalAlignment.Center;
            var price = Ui.Txt("最新价 / 涨跌额",11.5,Palette.Muted);
            price.HorizontalAlignment = HorizontalAlignment.Right;
            var change = Ui.Txt("涨跌幅",11.5,Palette.Muted);
            change.HorizontalAlignment = HorizontalAlignment.Center;
            var tools = Ui.Txt("提醒 / 固定",11.5,Palette.Muted);
            tools.HorizontalAlignment = HorizontalAlignment.Center;
            var grid = Table(narrow,Ui.Txt("名称 / 市场",11.5,Palette.Muted),trend,price,change,tools);
            grid.Height=30;
            return grid;
        }

        public static void Menu(FrameworkElement anchor, string[] names, Action<int> action)
        {
            var menu = new ContextMenu { FontFamily = Fonts.Ui, FontSize = 13, PlacementTarget=anchor,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
                Background = Palette.Panel, Foreground = Palette.Ink, BorderBrush = Palette.Line };
            for (int i=0;i<names.Length;i++)
            {
                int selected = i;
                var item = new MenuItem { Header=names[i], Padding=new Thickness(10,6,10,6), Foreground=Palette.Ink };
                item.Click += (s,e) => action(selected);
                item.MouseEnter += (s,e) => item.Foreground=Brushes.Black;
                item.MouseLeave += (s,e) => item.Foreground=Palette.Ink;
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }
    }

    internal sealed class FavoriteRow : Border
    {
        public readonly string FavoriteId;
        public int PinnedIndex;
        public event Action<string> PinRequested, RemoveRequested;
        public event Action<string, int> MoveRequested;
        public event Action<string, bool> ExpandRequested;

        private readonly FavoriteItem _fav;
        private readonly TextBlock _subtitle, _price, _amount, _change;
        private readonly Border _pill;
        private readonly PriceChart _spark;
        private readonly string _description;
        private bool _flash;
        private readonly ActionBorder _more;
        private readonly bool _left, _right;

        public FavoriteRow(FavoriteItem fav, int pin, int pinCount, bool narrow)
        {
            _fav = fav;
            FavoriteId = fav.Id;
            PinnedIndex = pin;
            _left = pin > 0;
            _right = pin >= 0 && pin < pinCount-1;
            Height = 62;
            BorderBrush=Palette.LineSoft;
            BorderThickness=new Thickness(0,0,0,1);
            CornerRadius=new CornerRadius(6);
            Cursor=Cursors.Hand;
            Focusable=true;
            KeyboardNavigation.SetIsTabStop(this,true);
            AutomationProperties.SetName(this, "查看 " + fav.Symbol + " 详情");
            KeyDown += (s,e) => {
                if (IsKeyboardFocused && (e.Key==Key.Enter || e.Key==Key.Space)) { ExpandRequested(FavoriteId,false); e.Handled=true; }
            };
            var name = Ui.Txt(RowVisuals.Code(fav),15,Palette.Ink,true,true);
            name.MaxWidth = narrow ? 92 : 142;
            var labels = new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,6,0) };
            labels.Children.Add(Ui.Line(name,RowVisuals.Tag(fav)));
            string unit = fav.Source==Catalog.SrcOkx ? " · " + fav.Symbol.Split('-').ElementAtOrDefault(1) : "";
            _description = (fav.Name == RowVisuals.Code(fav) ? (fav.Source == Catalog.SrcOkx ? "OKX" : fav.Market) : fav.Name) + unit;
            _subtitle=Ui.Txt(_description,12,Palette.Muted);
            _subtitle.Margin=new Thickness(0,2,0,0);
            labels.Children.Add(_subtitle);

            _spark = new PriceChart(fav,false) { Margin = new Thickness(8,0,8,0), VerticalAlignment=VerticalAlignment.Center };
            _spark.ToolTip = "最近最多 60 根分钟线的收盘价 · 颜色按首尾价变化";
            var stack=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            _price=Ui.Txt("—",16.5,Palette.Ink,true,true);
            _price.TextAlignment=TextAlignment.Right;
            _amount=Ui.Txt("",12.5,Palette.Muted,false,true);
            _amount.TextAlignment=TextAlignment.Right;
            stack.Children.Add(_price);
            stack.Children.Add(_amount);
            _change=Ui.Txt("—",13.5,Palette.Flat,true,true);
            _change.HorizontalAlignment=HorizontalAlignment.Center;
            _pill=Ui.Box(_change,Palette.PanelRaised,6,new Thickness(3,0,3,0));
            _pill.Width=narrow ? 80 : 86;
            _pill.Height=30;
            _pill.VerticalAlignment=VerticalAlignment.Center;
            bool armed=fav.Alerts!=null && fav.Alerts.Any();
            var bell=Ui.Tool(IconData.Bell,(armed?"修改":"设置")+"提醒和分组 "+fav.Name,
                ()=>ExpandRequested(FavoriteId,true),armed ? Palette.Warn : Palette.Dim,15);
            var star=Ui.Tool(pin>=0?IconData.Star:IconData.OutlineStar,
                (pin>=0?"取消固定到任务栏 ":"固定到任务栏 ")+fav.Name,
                ()=>PinRequested(FavoriteId),pin>=0?Palette.Warn:Palette.Dim,17);
            _more=Ui.Tool(IconData.More,"更多操作 "+fav.Name,ShowOptions,Palette.Dim,16);
            var tools=Ui.Line(bell,star,_more);
            tools.HorizontalAlignment=HorizontalAlignment.Center;
            Child = RowVisuals.Table(narrow,labels,_spark,stack,_pill,tools);
            MouseEnter += (s,e)=>StyleSurface();
            MouseLeave += (s,e)=>StyleSurface();
            IsKeyboardFocusWithinChanged += (s,e)=>StyleSurface();
            StyleSurface();
        }

        private void ShowOptions()
        {
            var commands = new System.Collections.Generic.List<string> { "查看行情详情", "提醒与分组" };
            if (_left) commands.Add("任务栏左移");
            if (_right) commands.Add("任务栏右移");
            commands.Add("从自选移除");
            RowVisuals.Menu(_more, commands.ToArray(), i => {
                switch(commands[i])
                {
                    case "任务栏左移": MoveRequested(FavoriteId,-1); break;
                    case "任务栏右移": MoveRequested(FavoriteId,1); break;
                    case "从自选移除": RemoveRequested(FavoriteId); break;
                    default: ExpandRequested(FavoriteId,i==1); break;
                }
            });
        }

        public void Refresh(Quote q, string error, Candle[] bars, DateTime now)
        {
            string issue = QuoteHealth.Problem(q,error,now);
            bool stale=issue!=null;
            string state=q==null?"连接中":q.MarketState;
            string note=issue ?? (state=="交易中" || state=="24/7 交易" ? "" : state);
            _subtitle.Text=stale ? issue+" · "+_description : _description + (string.IsNullOrEmpty(note)?"":" · "+note);
            _subtitle.Foreground=stale ? Palette.Warn : Palette.Muted;
            _price.Text=q==null?"—":Fmt.Price(q.Price,_fav);
            _price.FontSize=_price.Text.Length>12 ? 13 : 16.5;
            _price.Foreground=stale?Palette.Muted:Palette.Ink;
            _amount.Text=stale ? (q==null?"暂无报价":Fmt.TimeLocal(q.ReceivedAtUtc)+" 接收") :
                (q==null || !q.HasChange ? "" : Fmt.AbsChange(q,_fav));
            _amount.Foreground=stale?Palette.Warn:Fmt.ChangeColor(q);
            _change.Text=issue ?? Fmt.BandChange(q);
            _change.FontSize=_change.Text.Length>8 ? 11.5 : 13.5;
            _change.Foreground=stale ? Palette.Warn : Fmt.ChangeColor(q);
            _pill.Background = _change.Foreground==Palette.Up ? Palette.UpSoft :
                _change.Foreground==Palette.Down ? Palette.DownSoft : Palette.PanelRaised;
            _spark.Set(bars,stale);
            ToolTip = _fav.Symbol + " · " + _fav.Market + (string.IsNullOrEmpty(_fav.Group)?"":" · "+_fav.Group)
                + (error==null?"":"\n"+error) + "\n点击查看详情 · 上下拖动排序";
        }

        private void StyleSurface()
        {
            Background = _flash ? Palette.PanelDeep : IsMouseOver || IsKeyboardFocusWithin ? Palette.PanelHover : Brushes.Transparent;
        }

        public void FlashHighlight()
        {
            _flash=true; StyleSurface(); BringIntoView();
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(1100) };
            timer.Tick += (s,e)=>{ timer.Stop(); _flash=false; StyleSurface(); };
            timer.Start();
        }
    }

    internal sealed class SearchResultRow : ActionBorder
    {
        public SearchResultRow(SearchCandidate c, bool added, Action<SearchCandidate> choose)
        {
            Height=58;
            BorderBrush=Palette.LineSoft;
            BorderThickness=new Thickness(0,0,0,1);
            Background=Brushes.Transparent;
            var f=c.Favorite;
            var title=Ui.Txt(RowVisuals.Code(f),14.5,Palette.Ink,true,true);
            title.MaxWidth=160;
            var label = Ui.Txt(f.Name,13,Palette.InkSoft);
            label.Margin=new Thickness(10,0,0,0);
            label.MaxWidth=270;
            var names=new StackPanel { VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,8,0) };
            names.Children.Add(Ui.Line(title,RowVisuals.Tag(f),label));
            names.Children.Add(Ui.Txt(c.Description,12,Palette.Muted));
            var btn=Ui.Txt(added?"已自选":"＋ 添加",12,added?Palette.Muted:Palette.AccentDeep,true);
            btn.Margin=new Thickness(12,0,18,0);
            Child=Ui.Columns(new double[]{-1,0}, names,btn);
            Activated+=()=>choose(c);
            Ui.Hover(this,h=>Background=h?Palette.PanelHover:Brushes.Transparent);
            AutomationProperties.SetName(this,(added?"已自选 ":"添加 ")+c.Description);
        }
        public void SetLast(bool last) { if (last) BorderThickness=new Thickness(0); }
    }
}
