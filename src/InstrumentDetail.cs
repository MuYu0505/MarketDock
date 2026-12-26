using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace MarketDock
{
    internal sealed class InstrumentDetail : Border
    {
        private readonly FavoriteItem _item;
        private readonly StateStore _state;
        private readonly Action<string> _saved;
        private readonly TextBlock _timestamp;
        private readonly PriceChart _chart;
        private readonly TextBlock[] _metrics = new TextBlock[6];
        private readonly TextBox[] _inputs = new TextBox[4];
        private TextBox _group;
        private TextBlock _hint;
        private StackPanel _form;
        private bool _dirty;

        public InstrumentDetail(StateStore state, FavoriteItem item, bool edit, Action toggle, Action close, Action<string> saved)
        {
            _item=item; _state=state; _saved=saved;
            Background=Palette.PanelRaised;
            CornerRadius=new CornerRadius(8);
            Padding=new Thickness(14,8,14,10);
            var body=new StackPanel();
            bool swap=item.Source==Catalog.SrcOkx;
            bool gold=item.Source==Catalog.SrcGold;
            string period=swap?"24h":gold?"当日":"常规时段";
            var title=Ui.Txt(edit ? "提醒与分组" : "1 分钟 K 线",13,Palette.Ink,true);
            var source=Ui.Txt("    "+(gold ? "黄金现货 · 本机采样" : (swap ? "OKX" : "Yahoo Finance")+" · "+item.Symbol),11.5,Palette.Muted);
            source.MaxWidth=250;
            body.Children.Add(Ui.Columns(new double[]{-1,0,0},Ui.Line(title,source),
                Ui.LabelButton(edit?"行情详情":"提醒与分组",toggle), Ui.Tool(IconData.ChevronUp,"收起详情",close,Palette.Muted,13)));
            _timestamp=Ui.Txt("",11.5,Palette.Muted);
            if (edit)
            {
                BuildForm(body,period);
            }
            else
            {
                _chart=new PriceChart(item,true) { Margin=new Thickness(0,6,0,6) };
                body.Children.Add(_chart);
                var labels = new[]{period+"高",period+"低",swap?"24h 开盘":"开盘",swap?"24h 量":"成交量","买一","卖一"};
                var grid=new System.Windows.Controls.Primitives.UniformGrid { Columns=6 };
                for (int i=0;i<labels.Length;i++)
                {
                    var cell=new StackPanel();
                    cell.Children.Add(Ui.Txt(labels[i],11.5,Palette.Muted));
                    _metrics[i]=Ui.Txt("—",13,Palette.Ink,true,true);
                    cell.Children.Add(_metrics[i]);
                    grid.Children.Add(cell);
                }
                body.Children.Add(grid);
                _timestamp.Margin=new Thickness(0,8,0,0);
                body.Children.Add(_timestamp);
            }
            Child=body;
        }

        private void BuildForm(StackPanel body,string period)
        {
            _form=body;
            var rule=_item.Alerts ?? new AlertRule();
            var values=new[]{rule.Above,rule.Below,rule.Rise,rule.Fall};
            var names=new[]{"价格 ≥","价格 ≤","涨幅 ≥ (%)","跌幅 ≥ (%)"};
            var grid=new System.Windows.Controls.Primitives.UniformGrid { Columns=4,Margin=new Thickness(0,6,0,12) };
            for (int i=0; i<4; i++)
            {
                var col=new StackPanel { Margin=new Thickness(0,0,8,0) };
                var t=Ui.Txt(names[i],12,Palette.InkSoft);
                t.Margin=new Thickness(0,0,0,5);
                col.Children.Add(t);
                _inputs[i]=Ui.Input(names[i],values[i].HasValue ? values[i].Value.ToString("0.##########",CultureInfo.InvariantCulture) : "");
                _inputs[i].TextChanged+=(s,e)=>_dirty=true;
                col.Children.Add(_inputs[i]);
                grid.Children.Add(col);
            }
            body.Children.Add(grid);
            _group=Ui.Input("分组名称",_item.Group);
            _group.MaxLength=16;
            _group.Margin=new Thickness(10,0,6,0);
            _group.TextChanged+=(s,e)=>_dirty=true;
            var select=Ui.Tool(IconData.ChevronDown,"选择已有分组",()=>ChooseGroup(),Palette.Muted,12);
            var clear=Ui.LabelButton("清空提醒",()=>{foreach(var box in _inputs) box.Text="";});
            var save=Ui.LabelButton("保存",Save,true);
            save.Width=74;
            body.Children.Add(Ui.Columns(new double[]{0,-1,0,0,0}, Ui.Txt("分组名称",12,Palette.Muted),_group,select,clear,save));
            string basis = _item.Source == Catalog.SrcOkx ? "24h 涨跌幅" :
                _item.Source == Catalog.SrcGold ? "主源涨跌幅，备用源仅支持价格" : "常规时段涨跌幅";
            _hint=Ui.Txt("填正数，留空停用。按"+basis+"判断，满足即通知一次。",11.5,Palette.Muted);
            _hint.Margin=new Thickness(0,10,0,0);
            _hint.TextWrapping=TextWrapping.Wrap;
            body.Children.Add(_hint);
            _form.KeyDown+=(s,e)=>{ if (e.Key==System.Windows.Input.Key.Enter && e.OriginalSource is TextBox) { Save(); e.Handled=true; } };
            _dirty=false;
        }

        internal void SyncRules(AlertRule current)
        {
            // Do not re-arm a rule just because the editor was open as it fired.
            var before=_item.Alerts;
            _item.Alerts=current;
            if (before==null || _form==null) return;
            var after=current??new AlertRule();
            var old=new[]{before.Above,before.Below,before.Rise,before.Fall};
            var next=new[]{after.Above,after.Below,after.Rise,after.Fall};
            bool dirty=_dirty;
            for (int i=0;i<4;i++)
                if (old[i].HasValue && !next[i].HasValue &&
                    _inputs[i].Text==old[i].Value.ToString("0.##########",CultureInfo.InvariantCulture)) _inputs[i].Text="";
            _dirty=dirty;
        }

        private void ChooseGroup()
        {
            var groups = _state.SnapshotFavorites().Select(x=>x.Group).Where(x=>!string.IsNullOrEmpty(x)).Distinct().ToList();
            groups.Insert(0,"清除分组");
            RowVisuals.Menu(_group,groups.ToArray(),i=>_group.Text=i==0?"":groups[i]);
        }

        private void Save()
        {
            var values=new double?[4];
            for (int i=0;i<4;i++)
            {
                string value=_inputs[i].Text.Trim();
                if (value=="") continue;
                double n;
                if (!double.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)
                    || !Fmt.IsValidPrice(n) || n < 0.0000000001 || n > 1e14)
                {
                    _hint.Text="请输入有效正数，小数点使用英文句点。";
                    _hint.Foreground=Palette.Warn;
                    _inputs[i].Focus();
                    return;
                }
                values[i]=n;
            }
            if (values[1]>=values[0])
            {
                _hint.Text="价格上限需要高于下限。"; _hint.Foreground=Palette.Warn; return;
            }
            _dirty=false;
            _state.SetPreferences(_item.Id,_group.Text,new AlertRule { Above=values[0], Below=values[1], Rise=values[2], Fall=values[3] });
            _saved(_state.SaveFailed ? "设置写入失败，重启后可能丢失" : "已保存提醒与分组");
        }

        internal bool HasEdits { get { return _dirty; } }
        internal void Refresh(Quote q,string error,Candle[] bars,DateTime now)
        {
            if (_chart==null) return;
            string problem=QuoteHealth.Problem(q,error,now);
            _chart.Set(bars,problem!=null);
            if (q==null)
            {
                _timestamp.Text=error??"等待报价";
                return;
            }
            double[] data={q.High,q.Low,q.Open,q.Volume,q.Bid,q.Ask};
            for (int i=0;i<data.Length;i++)
            {
                _metrics[i].Text=i==3?Fmt.VolumeShort(q.Volume):Fmt.IsValidPrice(data[i])?Fmt.Price(data[i],_item):"—";
                _metrics[i].ToolTip=_metrics[i].Text;
            }
            _timestamp.Foreground=problem!=null ? Palette.Warn : Palette.Muted;
            _timestamp.Text=(problem!=null ? problem+" · " : "")+_item.Market+
                (_item.Source==Catalog.SrcGold ? " · 本机接收 " : " · 报价 ")+
                (q.QuoteTimeUtc.Year<2000 ? "时间未知" : q.QuoteTimeUtc.ToLocalTime().ToString("MM-dd HH:mm:ss"))+
                "  ·  "+(q.MarketState=="备用源" ? "备用源  ·  " : "")+"本地时间，末根可能未收线";
        }
    }
}
