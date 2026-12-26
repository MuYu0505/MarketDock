using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MarketDock
{
    public sealed class MarketPopupWindow : Window
    {
        private const double Shadow = 18;
        private readonly StateStore _state;
        private readonly QuoteService _service;
        private readonly Dictionary<string,FavoriteRow> _rows = new Dictionary<string,FavoriteRow>();
        private readonly DispatcherTimer _toastTimer = new DispatcherTimer { Interval=TimeSpan.FromSeconds(3) };
        private readonly DispatcherTimer _clockTimer = new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        private readonly DispatcherTimer _searchDebounce = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(260) };
        private TextBox _searchBox;
        private TextBlock _placeholder, _sectionHint, _updatedText, _statusText, _toastText, _up, _down, _neutral, _keys;
        private Border _watchCard, _searchCard, _statusPill, _toast, _searchBorder, _panel;
        private StackPanel _watchPanel, _searchPanel, _tabs;
        private Grid _columns;
        private readonly List<string> _notifications=new List<string>();
        private ActionBorder _recent, _addButton, _theme, _pinPanelButton, _groupButton;
        private ScrollViewer _scroll;
        private TickerBarWindow _anchor;
        private string _filter="all", _filterName="分组筛选", _detailId;
        private InstrumentDetail _detail;
        private bool _editing, _allowClose, _narrow;
        private DateTime _lastHiddenUtc=DateTime.MinValue, _openingUntilUtc=DateTime.MinValue;
        private CancellationTokenSource _searchCts;
        private int _searchVersion;
        private bool _searching, _remoteFailed;
        private List<SearchCandidate> _localResults = new List<SearchCandidate>();
        private List<SearchCandidate> _currentResults = new List<SearchCandidate>();
        private string _listDragCandidateId, _listDragId;
        private int _listDragOriginalRowIndex = -1, _listDragOriginalPinnedIndex = -1;
        private bool _listDragActive;
        private Point _listDragOrigin;
        public event Action RefreshRequested;
        public string Hotkey { get; set; }

        public MarketPopupWindow(StateStore state, QuoteService service)
        {
            _state=state; _service=service;
            Palette.SetLight(state.State.LightTheme);
            Title="MarketDock · 自选行情";
            WindowStyle=WindowStyle.None;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            ResizeMode=ResizeMode.NoResize;
            ShowInTaskbar=RuntimeConfig.ShowInTaskbar;
            Topmost=true;
            WindowStartupLocation=WindowStartupLocation.Manual;
            UseLayoutRounding=true;
            SnapsToDevicePixels=true;
            BuildUi();
            _toastTimer.Tick+=(s,e)=>{ _toastTimer.Stop(); _toast.Visibility=Visibility.Collapsed; };
            _clockTimer.Tick+=(s,e)=>RefreshHealthUi();
            _searchDebounce.Tick+=(s,e)=>{ _searchDebounce.Stop(); StartRemoteSearch(); };
            PreviewKeyDown+=OnPreviewKeyDown;
            PreviewMouseLeftButtonDown+=OnListPreviewMouseLeftButtonDown;
            PreviewMouseMove+=OnListPreviewMouseMove;
            PreviewMouseLeftButtonUp+=OnListPreviewMouseLeftButtonUp;
            LostMouseCapture+=OnListLostMouseCapture;
            Deactivated+=(s,e)=>{
                if (!_state.State.PinPanel && DateTime.UtcNow>_openingUntilUtc && !HasEdits) HidePanel();
            };
            Closing+=(s,e)=>{ if (!_allowClose) { e.Cancel=true; HidePanel(); } };
            HandleQueryChanged();
        }

        private bool HasEdits { get { return _detail!=null && _detail.HasEdits; } }
        private bool Searching { get { return !string.IsNullOrWhiteSpace(_searchBox.Text); } }

        private void BuildUi()
        {
            var host=new Grid();
            _panel=new Border {
                Margin=new Thickness(Shadow), Background=Palette.Paper, BorderBrush=Palette.Line,
                BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(16),
                Padding=new Thickness(20,16,20,12)
            };
            // Keep the shadow off the text layer for crisp rendering and cheap tick updates.
            host.Children.Add(new Border { Margin=new Thickness(Shadow), CornerRadius=new CornerRadius(16),
                Background=Palette.Paper, Effect=Ui.Shadow(22,0.34,5),IsHitTestVisible=false });
            host.Children.Add(_panel);
            var main=new Grid();
            foreach (int h in new[]{38,56,48,0,-1,36})
                main.RowDefinitions.Add(new RowDefinition { Height=h<0?new GridLength(1,GridUnitType.Star):
                    h==0?GridLength.Auto:new GridLength(h) });
            _panel.Child=main;
            var mark=Ui.Box(Ui.Icon(IconData.Trend,20,Palette.OnInverse),Palette.Inverse,9,new Thickness(0));
            mark.Width=mark.Height=32;
            var logo=Ui.Txt("MarketDock",20,Palette.Ink,true,true);
            logo.Margin=new Thickness(10,0,15,1);
            _statusText=Ui.Txt("连接中",11.5,Palette.Muted,true);
            _statusPill=Ui.Box(_statusText,Palette.PanelRaised,10,new Thickness(9,3,9,3));
            _statusPill.VerticalAlignment=VerticalAlignment.Center;
            _pinPanelButton=Ui.LabelButton("保持展开",()=>{
                _state.SetPinPanel(!_state.State.PinPanel); UpdateHeader();
                ShowToast(_state.State.PinPanel ? "面板将保持展开" : "点击其他窗口时自动收起");
            });
            _theme=Ui.Tool(IconData.Sun,"切换浅色和深色",()=>{
                var prefs=_state.State;
                Palette.SetLight(!prefs.LightTheme);
                _state.SetDisplay(!prefs.LightTheme,prefs.Compact,prefs.Floating);
                UpdateHeader();
            });
            var right=Ui.Line(_pinPanelButton,_theme,Ui.Tool(IconData.Refresh,"立即刷新 (F5)",ManualRefresh),
                Ui.Tool(IconData.Close,"收起面板 (Esc)",HidePanel,Palette.Muted,14));
            main.Children.Add(Ui.Columns(new double[]{-1,0},Ui.Line(mark,logo,_statusPill),right));
            UpdateHeader();

            _searchBox=Ui.Input("搜索股票、ETF、指数、现货或永续合约","");
            _searchBox.Padding=new Thickness(0);
            _searchBox.MaxLength=90;
            _searchBox.Background=Brushes.Transparent;
            _searchBox.BorderThickness=new Thickness(0);
            _searchBox.FocusVisualStyle=null;
            _searchBox.FontSize=13.5;
            _searchBox.TextChanged+=(s,e)=>HandleQueryChanged();
            _searchBox.GotKeyboardFocus+=(s,e)=>_searchBorder.BorderBrush=Palette.Accent;
            _searchBox.LostKeyboardFocus+=(s,e)=>_searchBorder.BorderBrush=Palette.Line;
            _placeholder=Ui.Txt("搜索名称、代码或合约，例如 美光、NVDA、BTC-USDT-SWAP",13,Palette.Muted);
            _placeholder.IsHitTestVisible=false;
            var field=new Grid();
            field.Children.Add(_searchBox);
            field.Children.Add(_placeholder);
            _addButton=Ui.LabelButton("添加",AddBest,true);
            _addButton.Height=28;
            _addButton.Margin=new Thickness(0,0,6,0);
            _keys=Ui.Txt("Ctrl + F",12,Palette.Dim,true,true);
            _keys.Margin=new Thickness(8,0,14,0);
            var search=Ui.Columns(new double[]{41,-1,0,0},Ui.Icon(IconData.Search,16,Palette.Muted),field,_keys,_addButton);
            _searchBorder=Ui.Box(search,Palette.PaperBright,9,new Thickness(0));
            _searchBorder.BorderBrush=Palette.Line;
            _searchBorder.BorderThickness=new Thickness(1);
            _searchBorder.Height=42;
            _searchBorder.VerticalAlignment=VerticalAlignment.Bottom;
            Grid.SetRow(_searchBorder,1); main.Children.Add(_searchBorder);

            _tabs=Ui.Line();
            _groupButton=Ui.LabelButton("分组筛选",ChooseFilter);
            _sectionHint=Ui.Txt("",12,Palette.Muted);
            _sectionHint.HorizontalAlignment=HorizontalAlignment.Right;
            _recent=Ui.LabelButton("最近提醒",()=>{
                var messages=_notifications.ToArray();
                RowVisuals.Menu(_recent,messages,i=>ShowToast(messages[i]));
            });
            _recent.Visibility=Visibility.Collapsed;
            _recent.Margin=new Thickness(0,0,6,0);
            var filters=Ui.Columns(new double[]{0,-1,0,0},_tabs,_sectionHint,_recent,_groupButton);
            Grid.SetRow(filters,2); main.Children.Add(filters);
            _columns=new Grid { Background=Palette.PanelRaised };
            Grid.SetRow(_columns,3); main.Children.Add(_columns);
            _watchPanel=new StackPanel();
            _searchPanel=new StackPanel();
            _watchCard=new Border { Child=_watchPanel };
            _searchCard=new Border { Child=_searchPanel };
            var list=new Grid();
            list.Children.Add(_watchCard);
            list.Children.Add(_searchCard);
            _scroll=new ScrollViewer { HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false,Content=list };
            Grid.SetRow(_scroll,4); main.Children.Add(_scroll);

            _up=Ui.Txt("",12,Palette.Up,true);
            _down=Ui.Txt("",12,Palette.Down,true);
            _neutral=Ui.Txt("",11.5,Palette.Muted);
            _down.Margin=new Thickness(14,0,14,0);
            _updatedText=Ui.Txt("",11.5,Palette.Muted);
            _updatedText.HorizontalAlignment=HorizontalAlignment.Right;
            _scroll.ScrollChanged+=(s,e)=>_columns.Margin=new Thickness(0,0,_scroll.ComputedVerticalScrollBarVisibility==Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0,0);
            var footer=Ui.Columns(new double[]{0,-1},Ui.Line(_up,_down,_neutral),_updatedText);
            footer.Margin=new Thickness(4,6,4,0);
            Grid.SetRow(footer,5); main.Children.Add(footer);
            _toastText=Ui.Txt("",12.5,Palette.OnInverse,true);
            _toast=Ui.Box(_toastText,Palette.Inverse,8,new Thickness(14,9,14,9));
            _toast.Visibility=Visibility.Collapsed;
            _toast.HorizontalAlignment=HorizontalAlignment.Center;
            _toast.VerticalAlignment=VerticalAlignment.Bottom;
            _toast.Margin=new Thickness(36,0,36,34);
            _toast.IsHitTestVisible=false;
            host.Children.Add(_toast);
            Content=host;
        }

        private void UpdateHeader()
        {
            bool pin=_state.State.PinPanel;
            var ink=pin?Palette.AccentDeep:Palette.Muted;
            var glyph=Ui.Icon(pin?IconData.PinFilled:IconData.Pin,13,ink);
            glyph.Margin=new Thickness(0,0,6,0);
            _pinPanelButton.Child=Ui.Line(glyph,Ui.Txt(pin?"已保持展开":"保持展开",12,ink,true));
            _pinPanelButton.ToolTip=pin?"恢复自动收起":"保持面板展开";
            _theme.Child=Ui.Icon(_state.State.LightTheme?IconData.Moon:IconData.Sun,16,Palette.Muted);
        }

        private void PositionAbove()
        {
            Rect work=SystemParameters.WorkArea;
            double clientWidth=Math.Min(814,work.Width-20);
            bool narrow=clientWidth<700;
            if (narrow!=_narrow || _columns.Children.Count==0)
            {
                _narrow=narrow;
                _columns.Children.Clear();
                _columns.Children.Add(RowVisuals.Header(_narrow));
            }
            double scale=Math.Min(1,Math.Min(clientWidth/590, (work.Height-24)/390));
            _panel.LayoutTransform=scale<1 ? new ScaleTransform(scale,scale) : Transform.Identity;
            Width=clientWidth+2*Shadow;
            bool docked=_anchor!=null && _anchor.IsVisible && _anchor.Opacity>0 && _anchor.Top>work.Top;
            double right=docked?_anchor.Left+_anchor.Width:work.Right-12;
            double bottom=docked?_anchor.Top-6:work.Bottom-10;
            int n=Searching?_currentResults.Count:_rows.Count;
            double detail=_detailId==null || Searching ? 0 : _editing?199:290;
            // Keep the field still while local and remote matches arrive.
            double rows=Searching ? Math.Max(348,Math.Min(522,_rows.Count*62+30)) : (n==0 ? 132 : n*62)+30+detail;
            double wanted=(210+rows)*scale;
            double room=Math.Min(work.Height-20, bottom-work.Top-10);
            if (room<Math.Min(395,wanted)) { bottom=work.Bottom-10; room=work.Height-20; }
            Height=Math.Min(wanted,Math.Min(room,840))+2*Shadow;
            Left=Math.Max(work.Left+10, Math.Min(right-clientWidth,work.Right-clientWidth-10))-Shadow;
            Top=bottom-Height+Shadow;
        }

        public void ShowPanel(TickerBarWindow bar,string focusId=null)
        {
            _anchor=bar;
            if (IsVisible)
            {
                Activate();
                if (!string.IsNullOrEmpty(focusId)) OpenInstrument(focusId);
                return;
            }
            _searchBox.Text="";
            if (!string.IsNullOrEmpty(focusId) && !HasEdits) ResetFilter();
            PositionAbove();
            HandleQueryChanged();
            RefreshFavorites();
            _openingUntilUtc=DateTime.UtcNow.AddMilliseconds(400);
            Show();
            Activate();
            _clockTimer.Start();
            RefreshHealthUi();
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                if (!IsVisible) return;
                if (!string.IsNullOrEmpty(focusId)) OpenInstrument(focusId);
                else { _searchBox.Focus(); Keyboard.Focus(_searchBox); }
            }));
            if (RefreshRequested!=null) RefreshRequested();
        }

        private void OpenInstrument(string id)
        {
            if (HasEdits) { ShowToast("请先保存或收起正在编辑的提醒"); return; }
            FocusFavoriteRow(id);
            if (_detailId!=id || _editing) Expand(id,false);
        }
        private void FocusFavoriteRow(string id)
        {
            _searchBox.Text="";
            if (!_rows.ContainsKey(id)) { ResetFilter(); RefreshFavorites(); }
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                FavoriteRow row;
                if (IsVisible && _rows.TryGetValue(id,out row)) row.FlashHighlight();
            }));
        }
        public bool IsRecentlyHidden(int milliseconds)
        {
            return !IsVisible && (DateTime.UtcNow-_lastHiddenUtc).TotalMilliseconds<milliseconds;
        }
        public void HidePanel()
        {
            if (!IsVisible) return;
            _clockTimer.Stop(); _toastTimer.Stop(); _searchDebounce.Stop(); CancelSearch();
            _toast.Visibility=Visibility.Collapsed;
            _lastHiddenUtc=DateTime.UtcNow;
            if (!HasEdits) { _detailId=null; _detail=null; }
            Hide();
        }
        public void ForceClose()
        {
            _allowClose=true;
            HidePanel();
            Close();
        }

        private void UpdatePlaceholder()
        {
            _placeholder.Visibility=_searchBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            _keys.Visibility=Searching?Visibility.Collapsed:Visibility.Visible;
        }
        private void StyleAddButton() { _addButton.Visibility=Searching?Visibility.Visible:Visibility.Collapsed; }

        private void AddBest()
        {
            if (_currentResults.Count == 0)
            {
                ShowToast(_searching ? "正在远程搜索，请稍候…" : "请先输入并选择要添加的股票或合约");
                _searchBox.Focus();
                return;
            }
            AddCandidate(_currentResults[0]);
        }

        private static bool HasAsciiQuery(string s)
        {
            foreach (char c in s ?? "")
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return true;
            return false;
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (char.IsWhiteSpace(ch)) continue;
                if (ch == '^' || ch == '/' || ch == '\\' || ch == '_' || ch == '·' || ch == '•' || ch == '（' || ch == '）' || ch == '(' || ch == ')') continue;
                sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }

        private static double ScoreOne(string field, string q, double bonus)
        {
            string n = Norm(field);
            if (n.Length == 0 || q.Length == 0) return 0;
            if (n == q) return 1400 + bonus;
            if (n.StartsWith(q, StringComparison.Ordinal))
                return 1060 + bonus - Math.Min(120, (n.Length - q.Length) * 6);
            int idx = n.IndexOf(q, StringComparison.Ordinal);
            if (idx >= 0) return 800 + bonus - Math.Min(120, idx * 10);
            return 0;
        }

        private static double ScoreEntry(CatalogEntry e, string q)
        {
            double best = 0;
            best = Math.Max(best, ScoreOne(e.Item.Symbol, q, 50));
            best = Math.Max(best, ScoreOne(e.Item.Name, q, 35));
            best = Math.Max(best, ScoreOne(e.Item.BandCode, q, 20));
            foreach (string alias in e.Aliases) best = Math.Max(best, ScoreOne(alias, q, 0));
            return best;
        }

        private static double ScoreGeneric(FavoriteItem f, string q)
        {
            double best = Math.Max(ScoreOne(f.Symbol, q, 50), ScoreOne(f.Name, q, 35));
            best = Math.Max(best, ScoreOne(f.BandCode, q, 20));
            return best;
        }

        private static double ScoreOkx(OkxInstrument inst, string q)
        {
            double quoteBonus = inst.IsUsdt ? 45 : (inst.IsUsdc ? 20 : 0);
            string instId = Norm(inst.InstId), baseN = Norm(inst.Base), nameN = Norm(inst.ChineseName), aliasN = Norm(inst.AliasText);
            if (instId == q) return 1830;
            if (baseN == q) return 1370 + quoteBonus;
            if (instId.StartsWith(q, StringComparison.Ordinal))
                return 1190 + quoteBonus - Math.Min(110, (instId.Length - q.Length) * 4);
            if (nameN == q) return 1385 + quoteBonus;
            if (aliasN == q) return 1350 + quoteBonus;
            if (aliasN.StartsWith(q, StringComparison.Ordinal))
                return 1060 + quoteBonus - Math.Min(100, (aliasN.Length - q.Length) * 4);
            if (baseN.StartsWith(q, StringComparison.Ordinal))
                return 905 + quoteBonus - Math.Min(100, (baseN.Length - q.Length) * 10);
            if (nameN.StartsWith(q, StringComparison.Ordinal) || nameN.IndexOf(q, StringComparison.Ordinal) >= 0)
                return 920 + quoteBonus;
            if (aliasN.IndexOf(q, StringComparison.Ordinal) >= 0 || instId.IndexOf(q, StringComparison.Ordinal) >= 0)
                return 710 + quoteBonus;
            return 0;
        }

        private List<SearchCandidate> BuildLocalCandidates(string query)
        {
            string q = Norm(query);
            if (q.Length == 0) return new List<SearchCandidate>();
            var favorites = _state.SnapshotFavorites();
            var favIds = new HashSet<string>(favorites.Select(f => f.Id), StringComparer.Ordinal);
            var list = new List<SearchCandidate>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in Catalog.Builtins)
            {
                double score = ScoreEntry(entry, q);
                if (score <= 0) continue;
                seen.Add(entry.Item.Id);
                list.Add(new SearchCandidate
                {
                    Favorite = entry.Item.Clone(), Score = score, AlreadyAdded = favIds.Contains(entry.Item.Id),
                    Description = entry.Item.Symbol + " · " + entry.Item.Market
                });
            }
            foreach (var f in favorites)
            {
                if (seen.Contains(f.Id)) continue;
                double score = ScoreGeneric(f, q);
                if (score <= 0) continue;
                seen.Add(f.Id);
                list.Add(new SearchCandidate
                {
                    Favorite = f.Clone(), Score = score, AlreadyAdded = true,
                    Description = f.Symbol + " · " + f.Market
                });
            }
            foreach (var inst in _service.SnapshotOkx())
            {
                string id = "okx:" + inst.InstId;
                if (seen.Contains(id)) continue;
                double score = ScoreOkx(inst, q);
                if (score <= 0) continue;
                seen.Add(id);
                list.Add(new SearchCandidate
                {
                    Favorite = Catalog.MakeOkxFavorite(inst), Score = score, AlreadyAdded = favIds.Contains(id),
                    Description = inst.InstId + " · OKX 永续 · " + inst.Quote
                });
            }
            return list.OrderByDescending(c => c.Score).ThenBy(c => c.AlreadyAdded ? 1 : 0).Take(6).ToList();
        }

        private void HandleQueryChanged()
        {
            UpdatePlaceholder();
            StyleAddButton();
            _searchDebounce.Stop();
            CancelSearch();
            _searchVersion++;
            string query = (_searchBox.Text ?? "").Trim();
            if (query.Length == 0)
            {
                _searching = false;
                _remoteFailed = false;
                _localResults = new List<SearchCandidate>();
                _currentResults = new List<SearchCandidate>();
                _watchCard.Visibility = Visibility.Visible;
                _searchCard.Visibility = Visibility.Collapsed;
                _searchPanel.Children.Clear();
                UpdateSectionHeader();
                _scroll.ScrollToTop();
                return;
            }
            _watchCard.Visibility = Visibility.Collapsed;
            _searchCard.Visibility = Visibility.Visible;
            _localResults = BuildLocalCandidates(query);
            _currentResults = _localResults.Select(CloneCandidate).OrderByDescending(c => c.Score).ToList();
            _searching = HasAsciiQuery(query);
            _remoteFailed = false;
            RenderSearchResults();
            UpdateSectionHeader();
            _scroll.ScrollToTop();
            if (_searching) _searchDebounce.Start();
        }

        private static SearchCandidate CloneCandidate(SearchCandidate c)
        {
            return new SearchCandidate { Favorite = c.Favorite, Description = c.Description, Score = c.Score, AlreadyAdded = c.AlreadyAdded };
        }

        private void CancelSearch()
        {
            if (_searchCts != null)
            {
                try { _searchCts.Cancel(); } catch { }
                _searchCts.Dispose();
                _searchCts = null;
            }
        }

        private async void StartRemoteSearch()
        {
            if (!_searching || string.IsNullOrWhiteSpace(_searchBox.Text)) return;
            string query = _searchBox.Text.Trim();
            int version = _searchVersion;
            CancelSearch();
            _searchCts = new CancellationTokenSource();
            var token = _searchCts.Token;
            try
            {
                var remote = await _service.SearchYahooAsync(query, token);
                if (version != _searchVersion || token.IsCancellationRequested || _searchBox.Text.Trim() != query) return;
                var byId = new HashSet<string>(_localResults.Select(c => c.Favorite.Id), StringComparer.Ordinal);
                var merged = _localResults.Select(CloneCandidate).ToList();
                string exactSymbol = query.Trim();
                foreach (var r in remote)
                {
                    // A plain ticker such as ASML should put the US stock first. The matching OKX
                    // perpetual contract remains available directly below it.
                    if ((r.Favorite.Kind == "stock" || r.Favorite.Kind == "etf") &&
                        string.Equals(r.Favorite.Symbol, exactSymbol, StringComparison.OrdinalIgnoreCase))
                        r.Score = Math.Max(r.Score, 1520);
                    if (byId.Add(r.Favorite.Id)) merged.Add(r);
                }
                _currentResults = merged.OrderByDescending(c => c.Score).Take(9).ToList();
                _searching = false;
                _remoteFailed = false;
                RenderSearchResults();
                UpdateSectionHeader();
            }
            catch (OperationCanceledException)
            {
                if (version==_searchVersion && !token.IsCancellationRequested)
                {
                    _searching=false;
                    _remoteFailed=true;
                    RenderSearchResults();
                    UpdateSectionHeader();
                }
            }
            catch
            {
                if (version == _searchVersion && !token.IsCancellationRequested)
                {
                    _searching = false;
                    _remoteFailed = true;
                    RenderSearchResults();
                    UpdateSectionHeader();
                }
            }
        }

        /// <summary>Called by the app when the OKX contract catalog finishes loading.</summary>
        public void OnInstrumentsUpdated()
        {
            if (IsVisible && Searching) HandleQueryChanged();
        }

        private void RenderSearchResults()
        {
            _searchPanel.Children.Clear();
            if (_currentResults.Count == 0)
            {
                var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                var heading = Ui.Txt(_searching ? "正在搜索远程行情…" : "没有找到匹配的行情", 14, Palette.InkSoft, true);
                heading.HorizontalAlignment = HorizontalAlignment.Center;
                stack.Children.Add(heading);
                var hint = Ui.Txt(_searching ? "正在匹配股票、ETF、指数、期货与 OKX 永续合约" : "试试完整代码、公司英文名，或合约代码（如 MU-USDT-SWAP）", 11.2, Palette.Muted, false);
                hint.HorizontalAlignment = HorizontalAlignment.Center;
                hint.TextAlignment = TextAlignment.Center;
                hint.TextTrimming = TextTrimming.None;
                hint.TextWrapping = TextWrapping.Wrap;
                hint.Margin = new Thickness(0, 7, 0, 0);
                hint.MaxWidth = 540;
                stack.Children.Add(hint);
                var box = new Border { Height = 172, Child = stack };
                _searchPanel.Children.Add(box);
                return;
            }
            int shown = 0;
            var visible = _currentResults.Take(9).ToList();
            foreach (var candidate in visible)
            {
                bool added = _state.ContainsFavorite(candidate.Favorite.Id);
                var row = new SearchResultRow(candidate, added, AddCandidate);
                row.SetLast(shown == visible.Count - 1);
                _searchPanel.Children.Add(row);
                shown++;
            }
        }

        private void AddCandidate(SearchCandidate candidate)
        {
            if (candidate==null || candidate.Favorite==null) return;
            ResetFilter();
            bool added=_state.AddFavorite(candidate.Favorite);
            if (added && RefreshRequested!=null) RefreshRequested();
            RefreshFavorites();
            FocusFavoriteRow(candidate.Favorite.Id);
            ShowToast(added?"已加入自选，点星标固定到任务栏":"已在自选中");
        }

        private void ResetFilter() { _filter="all"; _filterName="分组筛选"; }
        private void SetFilter(string key,string label)
        {
            if (HasEdits) { ShowToast("请先保存或收起正在编辑的提醒"); return; }
            _filter=key;
            _filterName=label;
            _detailId=null; _detail=null;
            RefreshFavorites();
            _scroll.ScrollToTop();
        }

        private void ChooseFilter()
        {
            var favs=_state.SnapshotFavorites();
            var options=new List<KeyValuePair<string,string>>();
            options.Add(new KeyValuePair<string,string>("all","全部自选"));
            foreach (var market in favs.Select(RowVisuals.Market).Distinct())
                options.Add(new KeyValuePair<string,string>("market:"+market,market));
            foreach (var group in favs.Select(f=>f.Group).Where(g=>!string.IsNullOrEmpty(g)).Distinct())
                options.Add(new KeyValuePair<string,string>("group:"+group,"分组 · "+group));
            options.Add(new KeyValuePair<string,string>("none","未分组"));
            options.Add(new KeyValuePair<string,string>("edit","管理分组与提醒…"));
            RowVisuals.Menu(_groupButton,options.Select(pair=>pair.Value).ToArray(),i=>{
                var choice=options[i];
                if (choice.Key=="edit")
                {
                    if (favs.Length==0) { ShowToast("请先添加自选"); return; }
                    string id=_detailId ?? _rows.Keys.FirstOrDefault() ?? favs[0].Id;
                    if (!_rows.ContainsKey(id)) ResetFilter();
                    Expand(id,true);
                }
                else SetFilter(choice.Key,choice.Key=="all"?"分组筛选":choice.Value);
            });
        }

        private bool Matches(FavoriteItem f,string[] pinned)
        {
            switch (_filter)
            {
                case "all": return true;
                case "pinned": return pinned.Contains(f.Id);
                case "alerts": return f.Alerts!=null && f.Alerts.Any();
                case "none": return string.IsNullOrEmpty(f.Group);
                default: return _filter=="market:"+RowVisuals.Market(f) || _filter=="group:"+f.Group;
            }
        }

        private void AddTab(string key,string label,int n)
        {
            bool on=_filter==key;
            var text=Ui.Txt(label+"  "+n,13,on?Palette.AccentDeep:Palette.Muted,true);
            var button=Ui.Button(text,label,()=>SetFilter(key,"分组筛选"));
            button.Margin=new Thickness(0,0,5,0);
            if (on)
            {
                button.Background=Palette.PanelDeep;
                button.MouseLeave+=(s,e)=>button.Background=Palette.PanelDeep;
            }
            _tabs.Children.Add(button);
        }
        private void UpdateSectionHeader()
        {
            _tabs.Children.Clear();
            _recent.Visibility=!Searching && _notifications.Count>0 ? Visibility.Visible : Visibility.Collapsed;
            _columns.Visibility=Searching?Visibility.Collapsed:Visibility.Visible;
            _groupButton.Visibility=Searching?Visibility.Collapsed:Visibility.Visible;
            if (Searching)
            {
                _tabs.Children.Add(Ui.Txt("搜索结果  "+_currentResults.Count,13,Palette.Ink,true));
                _sectionHint.Text=_searching?"正在匹配更多结果…":_remoteFailed?"远程搜索不可用，已显示本地匹配":"Enter 添加首项    Esc 返回自选";
                _sectionHint.Foreground=_remoteFailed?Palette.Warn:Palette.Muted;
            }
            else
            {
                var favs=_state.SnapshotFavorites();
                AddTab("all","全部",favs.Length);
                AddTab("pinned","已固定",_state.SnapshotPinnedIds().Length);
                AddTab("alerts","有提醒",favs.Count(f=>f.Alerts!=null && f.Alerts.Any()));
                var label=Ui.Txt(_filterName,12.5,_filterName=="分组筛选"?Palette.Muted:Palette.AccentDeep,true);
                label.MaxWidth=145; label.Margin=new Thickness(0,0,6,0);
                _groupButton.Child=Ui.Line(label,Ui.Icon(IconData.ChevronDown,11,Palette.Muted));
                _sectionHint.Text="";
            }
            PositionAbove();
        }

        public void RefreshFavorites()
        {
            var all=_state.SnapshotFavorites();
            var pinned=_state.SnapshotPinnedIds();
            var favs=all.Where(f=>Matches(f,pinned)).ToArray();
            if (HasEdits && !favs.Any(f=>f.Id==_detailId) && all.Any(f=>f.Id==_detailId))
            {
                ResetFilter(); favs=all;
            }
            if (_detailId!=null && !favs.Any(f=>f.Id==_detailId)) { _detail=null; _detailId=null; }
            _watchPanel.Children.Clear();
            _rows.Clear();
            foreach (var f in favs)
            {
                var row=new FavoriteRow(f,Array.IndexOf(pinned,f.Id),pinned.Length,_narrow);
                row.PinRequested+=TogglePin;
                row.RemoveRequested+=RemoveFavorite;
                row.MoveRequested+=MovePinned;
                row.ExpandRequested+=Expand;
                _rows[f.Id]=row;
                _watchPanel.Children.Add(row);
                if (_detailId==f.Id)
                {
                    if (_detail!=null && _editing) _detail.SyncRules(f.Alerts);
                    if (_detail==null) _detail=new InstrumentDetail(_state,f,_editing,
                        ()=>Expand(f.Id,!_editing),CloseDetail,txt=>{CloseDetail();ShowToast(txt);});
                    _watchPanel.Children.Add(_detail);
                }
            }
            if (favs.Length==0)
            {
                var empty=Ui.Txt(all.Length==0?"搜索名称或代码，添加第一个自选":
                    _filter=="alerts"?"还没有提醒。点自选行的铃铛即可设置。":
                    _filter=="pinned"?"还没有固定行情。点星标固定到任务栏。":"当前分组暂无行情",13,Palette.Muted);
                empty.HorizontalAlignment=HorizontalAlignment.Center;
                _watchPanel.Children.Add(new Border { Height=130,Child=empty });
            }
            MarkListDragVisual();
            UpdateSectionHeader();
            RefreshHealthUi();
        }

        private void CloseDetail()
        {
            _detailId=null; _detail=null;
            RefreshFavorites();
        }
        private void Expand(string id,bool edit)
        {
            if (_detailId==id && _editing==edit) { CloseDetail(); return; }
            if (HasEdits) { ShowToast("请先保存或收起正在编辑的提醒"); return; }
            _detail=null; _detailId=id; _editing=edit;
            RefreshFavorites();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                if (_detail!=null) _detail.BringIntoView();
            }));
        }

        private void TogglePin(string id)
        {
            string result=_state.TogglePinned(id);
            if (result=="limit") ShowToast("任务栏最多固定 "+StateStore.MaxPinned+" 个行情");
            else if (result=="pinned") ShowToast("已固定到任务栏");
            else if (result=="unpinned") ShowToast("已取消固定");
        }
        private void RemoveFavorite(string id)
        {
            if (_state.RemoveFavorite(id)) ShowToast("已从自选移除");
        }
        private void MovePinned(string id,int delta)
        {
            if (_state.MovePinned(id,delta)) ShowToast("已调整任务栏顺序");
        }
        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            int guard = 0;
            while (source != null && guard++ < 100)
            {
                var typed = source as T;
                if (typed != null) return typed;
                try { source = VisualTreeHelper.GetParent(source); }
                catch { return null; }
            }
            return null;
        }

        private static bool HasActionAncestor(DependencyObject source, DependencyObject stopAt)
        {
            int guard = 0;
            while (source != null && guard++ < 100 && !ReferenceEquals(source, stopAt))
            {
                if (source is ActionBorder) return true;
                try { source = VisualTreeHelper.GetParent(source); }
                catch { return false; }
            }
            return false;
        }

        private void OnListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || _listDragActive) return;
            if (_watchCard.Visibility != Visibility.Visible) return;
            var source = e.OriginalSource as DependencyObject;
            if (source == null) return;
            FavoriteRow row = FindAncestor<FavoriteRow>(source);
            if (row == null || !_rows.ContainsKey(row.FavoriteId)) return;
            // Leave pin / cancel / remove / arrow buttons to perform their own click action.
            if (HasActionAncestor(source, row)) return;
            _listDragCandidateId = row.FavoriteId;
            _listDragOrigin = e.GetPosition(this);
        }

        private void OnListPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_listDragCandidateId == null && !_listDragActive) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                if (_listDragActive) CompleteListDrag(); else _listDragCandidateId = null;
                return;
            }
            if (!_listDragActive)
            {
                if (_listDragCandidateId == null) return;
                Point p0 = e.GetPosition(this);
                if (Math.Abs(p0.X - _listDragOrigin.X) <= 4 && Math.Abs(p0.Y - _listDragOrigin.Y) <= 4) return;
                FavoriteRow candidate;
                if (!_rows.TryGetValue(_listDragCandidateId, out candidate))
                {
                    _listDragCandidateId = null;
                    return;
                }
                _listDragActive = true;
                _listDragId = _listDragCandidateId;
                _listDragCandidateId = null;
                _listDragOriginalRowIndex = Array.FindIndex(_state.SnapshotFavorites(), f => f.Id == _listDragId);
                _listDragOriginalPinnedIndex = candidate.PinnedIndex;
                try { if (!IsMouseCaptured) CaptureMouse(); } catch { }
                Cursor = Cursors.SizeNS;
                MarkListDragVisual();
                AppLog.Write("ListDragStart " + _listDragId + " row=" + _listDragOriginalRowIndex + " taskbar=" + _listDragOriginalPinnedIndex);
            }
            if (_listDragActive)
            {
                Point p = e.GetPosition(this);
                UpdateListDragPreview(p.Y);
                e.Handled = true;
            }
        }

        private void OnListPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (_listDragActive)
            {
                e.Handled = true;
                CompleteListDrag();
            }
            else
            {
                string id=_listDragCandidateId;
                _listDragCandidateId=null;
                var src=e.OriginalSource as DependencyObject;
                var row=FindAncestor<FavoriteRow>(src);
                if (id!=null && row!=null && row.FavoriteId==id && !HasActionAncestor(src,row))
                {
                    e.Handled=true;
                    Expand(id,false);
                }
            }
        }

        private void OnListLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_listDragActive) CompleteListDrag();
        }

        private void UpdateListDragPreview(double pointerY)
        {
            var favorites = _state.SnapshotFavorites().Where(f=>_rows.ContainsKey(f.Id)).ToArray();
            int current = -1;
            for (int i = 0; i < favorites.Length; i++) if (favorites[i].Id == _listDragId) { current = i; break; }
            if (current < 0) return;
            int target = current;
            while (target > 0)
            {
                FavoriteRow previous;
                if (!_rows.TryGetValue(favorites[target - 1].Id, out previous)) break;
                Point c = previous.TranslatePoint(new Point(0, previous.ActualHeight / 2.0), this);
                if (pointerY < c.Y) target--; else break;
            }
            while (target < favorites.Length - 1)
            {
                FavoriteRow next;
                if (!_rows.TryGetValue(favorites[target + 1].Id, out next)) break;
                Point c = next.TranslatePoint(new Point(0, next.ActualHeight / 2.0), this);
                if (pointerY > c.Y) target++; else break;
            }
            if (target == current) return;
            AppLog.Write("ListDragPreview " + _listDragId + " row " + current + " -> " + target);
            _state.MoveFavoriteTo(_listDragId, Array.FindIndex(_state.SnapshotFavorites(),f=>f.Id==favorites[target].Id));
        }

        private void MarkListDragVisual()
        {
            foreach (var row in _rows.Values)
            {
                bool dragging = _listDragActive && row.FavoriteId == _listDragId;
                row.Opacity = dragging ? 0.55 : 1.0;
                Panel.SetZIndex(row, dragging ? 20 : 0);
            }
        }

        private void CompleteListDrag()
        {
            if (!_listDragActive) return;
            string id = _listDragId;
            int originalRow = _listDragOriginalRowIndex;
            int originalPinned = _listDragOriginalPinnedIndex;
            int finalRow = Array.FindIndex(_state.SnapshotFavorites(), f => f.Id == id);
            int finalPinned = Array.IndexOf(_state.SnapshotPinnedIds(), id);
            _listDragActive = false;
            _listDragId = null;
            _listDragCandidateId = null;
            _listDragOriginalRowIndex = -1;
            _listDragOriginalPinnedIndex = -1;
            Cursor = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            MarkListDragVisual();
            bool movedRow = finalRow >= 0 && finalRow != originalRow;
            bool movedTaskbar = originalPinned >= 0 && finalPinned >= 0 && finalPinned != originalPinned;
            if (movedRow || movedTaskbar)
            {
                AppLog.Write("ListDragReorder " + id + " row=" + originalRow + "->" + finalRow + " taskbar=" + originalPinned + "->" + finalPinned);
                FavoriteItem f = _state.SnapshotFavorites().FirstOrDefault(x => x.Id == id);
                string name = f == null ? "该行情" : f.Name;
                if (movedTaskbar) ShowToast("已把「" + name + "」移到任务栏第 " + (finalPinned + 1) + " 位");
                else ShowToast("已把「" + name + "」移到自选第 " + (finalRow + 1) + " 项");
            }
        }

        public void UpdateQuote(Quote q)
        {
            if (q==null || !IsVisible) return;
            UpdateRow(q.Id,q,DateTime.UtcNow);
        }
        private void UpdateRow(string id,Quote q,DateTime now)
        {
            FavoriteRow row;
            if (!_rows.TryGetValue(id,out row)) return;
            string error=_service.GetItemError(id);
            var bars=_service.Bars(id);
            row.Refresh(q,error,bars,now);
            if (_detail!=null && id==_detailId) _detail.Refresh(q,error,bars,now);
        }

        public void RefreshHealthUi()
        {
            if (!IsVisible) return;
            var all=_state.SnapshotFavorites();
            var now=DateTime.UtcNow;
            int missing=0, problems=0, up=0, down=0, other=0;
            DateTime last=DateTime.MinValue;
            var errors=new List<string>();
            foreach (var f in all)
            {
                var q=_service.GetQuote(f.Id);
                var error=_service.GetItemError(f.Id);
                var problem=QuoteHealth.Problem(q,error,now);
                if (problem!=null) { problems++; errors.Add(f.Symbol+"  "+(error??problem)); }
                else if (q==null) missing++;
                if (q!=null && q.ReceivedAtUtc>last) last=q.ReceivedAtUtc;
                if (_rows.ContainsKey(f.Id))
                {
                    if (problem!=null || q==null || !q.HasChange || Math.Abs(q.ChangePct)<0.005) other++;
                    else if (q.ChangePct>0) up++; else down++;
                    UpdateRow(f.Id,q,now);
                }
            }
            _statusText.Text="●  "+QuoteHealth.Summary(all.Length,missing,problems);
            _statusText.Foreground=problems>0?Palette.Warn:missing>0||all.Length==0?Palette.Muted:Palette.Down;
            _statusPill.Background=problems==0 && missing==0 && all.Length>0?Palette.DownSoft:Palette.PanelRaised;
            _statusPill.ToolTip="连接状态覆盖全部自选。公开行情可能延迟，仅供参考。"+
                (errors.Count==0?"":"\n"+string.Join("\n",errors));
            _up.Text="涨 "+up; _down.Text="跌 "+down;
            _neutral.Text=(other==0?"":"其他 "+other+"     ")+
                (all.Length>0 && all.All(f=>f.Source==Catalog.SrcOkx)?"OKX 永续 · 24h":"永续按 24h，其余按来源");
            _updatedText.Text=(string.IsNullOrEmpty(Hotkey)?"":Hotkey+"    ·    ")+
                (last.Year<2000?"等待接收":"最近接收  "+Fmt.TimeLocal(last));
        }

        public void RecordAlert(string text)
        {
            _notifications.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"   "+text);
            if (_notifications.Count>20) _notifications.RemoveAt(_notifications.Count-1);
            _recent.Child=Ui.Txt("最近提醒  "+_notifications.Count,12,Palette.Warn,true);
            if (!Searching) _recent.Visibility=Visibility.Visible;
            ShowToast(text);
        }

        public void ShowToast(string text)
        {
            if (!IsVisible) return;
            _toastText.Text=text;
            _toast.Visibility=Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }
        private void ManualRefresh()
        {
            ShowToast("正在刷新行情…");
            if (RefreshRequested!=null) RefreshRequested();
        }
        private void OnPreviewKeyDown(object sender,KeyEventArgs e)
        {
            if (e.Key==Key.Escape)
            {
                if (_searchBox.Text.Length>0) _searchBox.Text="";
                else if (_detailId!=null) CloseDetail();
                else HidePanel();
            }
            else if (e.Key==Key.Enter && _searchBox.IsKeyboardFocused) AddBest();
            else if (e.Key==Key.F5) ManualRefresh();
            else if (e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control) { _searchBox.Focus(); _searchBox.SelectAll(); }
            else return;
            e.Handled=true;
        }
    }
}