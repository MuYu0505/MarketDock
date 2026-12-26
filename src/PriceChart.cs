using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MarketDock
{
    // Draw at the final WPF device-independent size, sharing the same OHLC series
    // between overview and detail. Time gaps are left empty, not interpolated.
    internal sealed class PriceChart : FrameworkElement
    {
        private Candle[] _bars;
        private readonly FavoriteItem _item;
        private readonly bool _detail;
        private bool _dim;
        private int _cursor = -1;
        private double _step;
        private double _first;

        public PriceChart(FavoriteItem item, bool detail)
        {
            _item = item;
            _detail = detail;
            Height = detail ? 164 : 34;
            ClipToBounds = true;
            if (detail)
            {
                Cursor = Cursors.Cross;
                MouseMove += (s,e) => {
                    if (_bars == null || _bars.Length == 0 || _step <= 0) return;
                    int closest = 0;
                    double position = e.GetPosition(this).X;
                    for (int i=1; i<_bars.Length; i++)
                        if (Math.Abs(X(i)-position) < Math.Abs(X(closest)-position)) closest=i;
                    if (_cursor != closest) { _cursor = closest; InvalidateVisual(); }
                };
                MouseLeave += (s,e) => { _cursor=-1; InvalidateVisual(); };
            }
        }

        public void Set(Candle[] bars, bool dim)
        {
            if (ReferenceEquals(_bars, bars) && dim == _dim) return;
            _bars = bars;
            _dim = dim;
            InvalidateVisual();
        }

        private FormattedText Label(string s, Brush fill, double size)
        {
            return new FormattedText(s, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                new Typeface(Fonts.Ui, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, fill, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        private double X(int i)
        {
            return _first + (_bars[i].Time - _bars[0].Time).TotalMinutes * _step;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth, height = ActualHeight;
            if (width < 10 || height < 8) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0,0,width,height));
            if (_bars == null || _bars.Length < 2)
            {
                var msg = Label(_detail ? "等待分钟数据…" : "采集中", Palette.Dim, 11.5);
                dc.DrawText(msg, new Point((width-msg.Width)/2, (height-msg.Height)/2));
                return;
            }

            int end = _bars.Length - 1;
            double top = _detail ? 30 : 4;
            double bottom = height - (_detail ? 23 : 4);
            double right = width - (_detail ? 94 : 5);
            double left = 4;
            if (right <= left) return;
            double hi = _bars.Max(b => _detail ? b.High : b.Close);
            double lo = _bars.Min(b => _detail ? b.Low : b.Close);
            double span = (_bars[end].Time - _bars[0].Time).TotalMinutes;
            _step = (right-left)/(span+1);
            _first = left + _step/2;
            Func<double,double> y = v => hi > lo ? top + (hi-v)/(hi-lo)*(bottom-top) : (top+bottom)/2;
            if (!_detail)
            {
                Brush color = _dim || _bars[end].Close == _bars[0].Close ? Palette.Muted :
                    (_bars[end].Close > _bars[0].Close ? Palette.Up : Palette.Down);
                var stroke = new Pen(color,1.55) { LineJoin=PenLineJoin.Round, EndLineCap=PenLineCap.Round };
                for (int start=0; start<=end;)
                {
                    int stop = start;
                    while (stop < end && (_bars[stop+1].Time - _bars[stop].Time).TotalSeconds <= 90) stop++;
                    var line = new StreamGeometry();
                    using (var g = line.Open())
                    {
                        g.BeginFigure(new Point(X(start),bottom+3),true,false);
                        for (int i=start; i<=stop; i++) g.LineTo(new Point(X(i),y(_bars[i].Close)),i>start,false);
                        g.LineTo(new Point(X(stop),bottom+3),false,false);
                    }
                    Color c = ((SolidColorBrush)color).Color;
                    var shade = new LinearGradientBrush(Color.FromArgb(52,c.R,c.G,c.B),Color.FromArgb(0,c.R,c.G,c.B),90);
                    dc.DrawGeometry(shade,stroke,line);
                    start=stop+1;
                }
                dc.DrawEllipse(color,null,new Point(X(end),y(_bars[end].Close)),2.4,2.4);
                return;
            }
            var grid = new Pen(Palette.Line,1);
            for (int i=0;i<=3;i++)
            {
                var n = hi-(hi-lo)*i/3;
                double level = y(n);
                dc.DrawLine(grid,new Point(left,level),new Point(right,level));
                dc.DrawText(Label(Fmt.Price(n,_item),Palette.Muted,11),new Point(right+8,level-8));
                if (hi==lo) break;
            }
            double body = Math.Min(12,Math.Max(1,_step*0.64));
            for (int i=0;i<=end;i++)
            {
                var b = _bars[i];
                double x = X(i);
                var ink = _dim || b.Close == b.Open ? Palette.Dim : b.Close > b.Open ? Palette.Up : Palette.Down;
                dc.DrawLine(new Pen(ink,1),new Point(x,y(b.High)),new Point(x,y(b.Low)));
                dc.DrawRectangle(ink,null,new Rect(x-body/2,Math.Min(y(b.Open),y(b.Close)),body,
                    Math.Max(1, Math.Abs(y(b.Close)-y(b.Open)))));
            }
            int k = _cursor < 0 || _cursor > end ? end : _cursor;
            if (_cursor>=0) dc.DrawLine(new Pen(Palette.Muted,1) { DashStyle = DashStyles.Dash },
                new Point(X(k),top),new Point(X(k),bottom));
            var current = _bars[k];
            string title = current.Time.ToLocalTime().ToString("MM-dd HH:mm") +
                "     开 " + Fmt.Price(current.Open,_item) + "     高 " + Fmt.Price(current.High,_item) +
                "     低 " + Fmt.Price(current.Low,_item) + "     收 " + Fmt.Price(current.Close,_item);
            dc.DrawText(Label(title,Palette.InkSoft,11.5),new Point(left,0));
            dc.DrawText(Label(Fmt.TimeLocal(_bars[0].Time).Substring(0,5),Palette.Muted,11),new Point(left,bottom+5));
            dc.DrawText(Label(Fmt.TimeLocal(_bars[end].Time).Substring(0,5),Palette.Muted,11),new Point(right-32,bottom+5));
        }
    }
}
