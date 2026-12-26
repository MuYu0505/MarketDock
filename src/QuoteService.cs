using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MarketDock
{
    /// <summary>
    /// Live quote engine. OKX perpetual swaps come from OKX's public ticker endpoint,
    /// US securities and indices from Yahoo Finance's chart endpoint, and spot gold
    /// from TradingView's OANDA feed with Gold-API as a price-only fallback.
    /// No credentials or trading permissions are needed and no orders are placed.
    /// </summary>
    public sealed partial class QuoteService : IDisposable
    {
        public const string OkxBase = "https://www.okx.com";
        private const string YahooBase = "https://query1.finance.yahoo.com";
        private const string GoldApiUrl = "https://api.gold-api.com/price/XAU";
        private const string GoldTvUrl = "https://scanner.tradingview.com/symbol?symbol=OANDA%3AXAUUSD&fields=close,change,change_abs,high,low,open,volume,time,currency,description&no_404=true";

        private readonly StateStore _state;
        private readonly HttpClient _http;
        private readonly object _sync = new object();
        private readonly Dictionary<string, Quote> _quotes = new Dictionary<string, Quote>();
        private readonly Dictionary<string, FeedHealth> _health = new Dictionary<string, FeedHealth>();
        private readonly ConcurrentDictionary<string, string> _itemErrors = new ConcurrentDictionary<string, string>();
        private readonly object _instSync = new object();
        private List<OkxInstrument> _okx = new List<OkxInstrument>();
        private CancellationTokenSource _cts;
        private Task[] _loops;
        private bool _disposed;

        public event Action<Quote> QuoteUpdated;
        public event Action HealthChanged;
        public event Action InstrumentsChanged;

        public QuoteService(StateStore state, HttpMessageHandler transport = null)
        {
            _state = state;
            var handler = transport ?? new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false
            };
            _http = new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(10);
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json,text/plain,*/*");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.8");
            foreach (string s in new[] { Catalog.SrcOkx, Catalog.SrcYahoo, Catalog.SrcGold })
            {
                _health[s] = new FeedHealth { Source = s };
            }
            LoadInstrumentCache();
        }

        public bool IsRunning { get { return _cts != null && !_cts.IsCancellationRequested; } }

        public void Start()
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loops = new[]
            {
                Task.Run(() => OkxLoopAsync(token)),
                Task.Run(() => YahooLoopAsync(token)),
                Task.Run(() => GoldLoopAsync(token)),
                Task.Run(() => InstrumentRefreshLoopAsync(token)),
                Task.Run(() => HistoryLoopAsync(token))
            };
        }

        public void Stop()
        {
            if (_cts == null) return;
            try { _cts.Cancel(); } catch { }
            _cts = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            try { _http.Dispose(); } catch { }
        }

        private async Task OkxLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try { await OkxCycleAsync(ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { if (ct.IsCancellationRequested) break; }
                catch (Exception ex) { MarkCycleFailed(Catalog.SrcOkx, ex); }
                if (!await DelayAsync(1500, ct).ConfigureAwait(false)) break;
            }
        }

        private async Task YahooLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try { await YahooCycleAsync(ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { if (ct.IsCancellationRequested) break; }
                catch (Exception ex) { MarkCycleFailed(Catalog.SrcYahoo, ex); }
                if (!await DelayAsync(6000, ct).ConfigureAwait(false)) break;
            }
        }

        private async Task GoldLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try { await GoldCycleAsync(ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { if (ct.IsCancellationRequested) break; }
                catch (Exception ex) { MarkCycleFailed(Catalog.SrcGold, ex); }
                if (!await DelayAsync(6000, ct).ConfigureAwait(false)) break;
            }
        }

        private static async Task<bool> DelayAsync(int milliseconds, CancellationToken ct)
        {
            try { await Task.Delay(milliseconds, ct).ConfigureAwait(false); return true; }
            catch (OperationCanceledException) { return false; }
        }

        /// <summary>Fetch all three feeds immediately (manual refresh / opening the panel).</summary>
        public async Task RefreshAllAsync()
        {
            var token = _cts != null ? _cts.Token : CancellationToken.None;
            var tasks = new[]
            {
                OkxCycleAsync(token), YahooCycleAsync(token), GoldCycleAsync(token)
            };
            try { await Task.WhenAll(tasks).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }

        private DateTime BeginCycle(string source)
        {
            DateTime now = DateTime.UtcNow;
            lock (_sync)
            {
                var h = _health[source];
                h.LastAttemptUtc = now;
            }
            return now;
        }

        private void CompleteCycle(string source, int total, List<string> errors)
        {
            DateTime now = DateTime.UtcNow;
            lock (_sync)
            {
                var h = _health[source];
                if (errors.Count == 0)
                {
                    h.Succeeded = true;
                    h.LastSuccessUtc = now;
                    h.LastError = null;
                }
                else if (errors.Count < total)
                {
                    h.Succeeded = false;
                    h.LastError = "部分行情暂时不可用：" + string.Join("；", errors.Take(2).ToArray());
                }
                else
                {
                    h.Succeeded = false;
                    h.LastError = string.Join("；", errors.Take(2).ToArray());
                }
            }
            RaiseHealthChanged();
        }

        private void MarkCycleFailed(string source, Exception ex)
        {
            DateTime now = DateTime.UtcNow;
            lock (_sync)
            {
                var h = _health[source];
                h.LastAttemptUtc = now;
                h.Succeeded = false;
                h.LastError = FriendlyError(ex);
            }
            RaiseHealthChanged();
        }

        private void RaiseHealthChanged()
        {
            var h = HealthChanged;
            if (h != null) h();
        }

        private void Publish(Quote quote)
        {
            lock (_sync)
            {
                Quote previous;
                if (_quotes.TryGetValue(quote.Id, out previous) &&
                    quote.QuoteTimeUtc < previous.QuoteTimeUtc && previous.QuoteTimeUtc<=DateTime.UtcNow.AddSeconds(30)
                    && quote.Source != Catalog.SrcGold)
                {
                    _itemErrors[quote.Id] = "数据源返回了更早的报价";
                    return;
                }
                string ignored;
                _itemErrors.TryRemove(quote.Id, out ignored);
                _quotes[quote.Id] = quote;
                UpdateHistory(quote);
            }
            var handler = QuoteUpdated;
            if (handler != null) handler(quote);
        }

        private static string FriendlyError(Exception ex)
        {
            if (ex is TaskCanceledException) return "网络超时";
            if (ex is HttpRequestException) return "无法连接行情源";
            if (ex is IOException) return "网络连接中断";
            string s = ex.Message ?? ex.GetType().Name;
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length > 160 ? s.Substring(0, 160) : s;
        }

        // ------------------------------------------------------------------ OKX
        private readonly SemaphoreSlim _okxGate = new SemaphoreSlim(1);
        private readonly SemaphoreSlim _stockGate = new SemaphoreSlim(1);
        private readonly SemaphoreSlim _goldGate = new SemaphoreSlim(1);
        private readonly SemaphoreSlim _requests = new SemaphoreSlim(6);
        private Task OkxCycleAsync(CancellationToken ct) { return CycleAsync(Catalog.SrcOkx, _okxGate, FetchOkxOneAsync, ct); }
        private Task YahooCycleAsync(CancellationToken ct) { return CycleAsync(Catalog.SrcYahoo, _stockGate, FetchYahooOneAsync, ct); }
        private Task GoldCycleAsync(CancellationToken ct) { return CycleAsync(Catalog.SrcGold, _goldGate, FetchGoldOneAsync, ct); }

        private async Task CycleAsync(string source, SemaphoreSlim gate,
            Func<FavoriteItem, CancellationToken, Task<Quote>> fetch, CancellationToken ct)
        {
            if (!gate.Wait(0)) return;
            try
            {
                var favs = _state.SnapshotFavorites().Where(f => f.Source == source).ToArray();
                if (favs.Length == 0) return;
                BeginCycle(source);
                var errors = new ConcurrentBag<string>();
                await Task.WhenAll(favs.Select(async f =>
                {
                    await _requests.WaitAsync(ct).ConfigureAwait(false);
                    try
                    {
                        var q = await fetch(f, ct).ConfigureAwait(false);
                        ct.ThrowIfCancellationRequested();
                        if (!_state.ContainsFavorite(f.Id)) return;
                        if (!Fmt.IsValidPrice(q.Price)) throw new InvalidOperationException("无效报价");
                        Publish(q);
                        var issue = QuoteHealth.Problem(GetQuote(f.Id), GetItemError(f.Id), DateTime.UtcNow);
                        if (issue != null) errors.Add(f.Name + " " + issue);
                    }
                    catch (Exception ex)
                    {
                        if (ct.IsCancellationRequested) throw;
                        var msg = ex is OperationCanceledException ? "网络超时" : FriendlyError(ex);
                        _itemErrors[f.Id] = msg;
                        errors.Add(f.Name + " " + msg);
                    }
                    finally { _requests.Release(); }
                })).ConfigureAwait(false);
                CompleteCycle(source, favs.Length, errors.ToList());
            }
            finally { gate.Release(); }
        }

        private async Task<Quote> FetchOkxOneAsync(FavoriteItem f, CancellationToken ct)
        {
            string url = OkxBase + "/api/v5/market/ticker?instId=" + Uri.EscapeDataString(f.Symbol);
            string body;
            using (var response = await _http.GetAsync(url, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            var root = Json.Obj(Json.Parse(body));
            string code = Json.Str(root, "code", "");
            if (code != "0") throw new InvalidOperationException("OKX 返回错误 " + code + " " + Json.Str(root, "msg", ""));
            var data = Json.Arr(root == null ? null : GetOrNull(root, "data"));
            if (data == null || data.Length == 0) throw new InvalidOperationException("OKX 没有返回该合约报价");
            var d = Json.Obj(data[0]);
            double price = Json.Num(d, "last");
            double open = Json.Num(d, "open24h");
            double high = Json.Num(d, "high24h");
            double low = Json.Num(d, "low24h");
            double bid = Json.Num(d, "bidPx");
            double ask = Json.Num(d, "askPx");
            double volume = Json.Num(d, "volCcy24h", 0);
            double ts = Json.Num(d, "ts", 0);
            if (Json.Str(d, "instId", f.Symbol) != f.Symbol) throw new InvalidOperationException("合约代码不匹配");
            if (double.IsNaN(price) || price <= 0) throw new InvalidOperationException("OKX 报价无效");
            DateTime now = DateTime.UtcNow;
            DateTime quoteTime = ts > 1000000000000 ? FromUnixMs((long)ts) : DateTime.MinValue;
            var q = new Quote
            {
                Id = f.Id, Source = Catalog.SrcOkx, Price = price,
                Open = open, High = high, Low = low, Bid = bid, Ask = ask, Volume = volume,
                Currency = f.Symbol.Split('-')[1], MarketState = "交易中",
                QuoteTimeUtc = quoteTime, ReceivedAtUtc = now
            };
            if (!double.IsNaN(open) && open > 0)
            {
                q.PrevClose = open;
                q.ChangeAbs = price - open;
                q.ChangePct = q.ChangeAbs / open * 100.0;
                q.HasChange = true;
            }
            return q;
        }

        private static object GetOrNull(Dictionary<string, object> obj, string key)
        {
            object v;
            return obj != null && obj.TryGetValue(key, out v) ? v : null;
        }

        // --------------------------------------------------------------- Yahoo
        private async Task<Quote> FetchYahooOneAsync(FavoriteItem f, CancellationToken ct)
        {
            string url = YahooBase + "/v8/finance/chart/" + Uri.EscapeDataString(f.Symbol) + "?interval=1m&range=1d&includePrePost=false";
            string body;
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("Referer", "https://finance.yahoo.com/");
                using (var response = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("Yahoo HTTP " + (int)response.StatusCode);
                    body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }
            var root = Json.Obj(Json.Parse(body));
            var chart = Json.Sub(root, "chart");
            var apiError = Json.Sub(chart, "error");
            if (apiError != null && apiError.Count > 0)
                throw new InvalidOperationException("Yahoo：" + Json.Str(apiError, "description", Json.Str(apiError, "code", "查询失败")));
            var results = Json.Arr(chart == null ? null : GetOrNull(chart, "result"));
            if (results == null || results.Length == 0) throw new InvalidOperationException("Yahoo 没有返回该代码的行情");
            var result = Json.Obj(results[0]);
            var meta = Json.Sub(result, "meta");
            if (!string.Equals(Json.Str(meta,"symbol",f.Symbol),f.Symbol,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("行情代码不匹配");
            double price = Json.Num(meta, "regularMarketPrice");
            if (double.IsNaN(price) || price <= 0) throw new InvalidOperationException("Yahoo 报价无效");
            double prev = Json.Num(meta, "chartPreviousClose", Json.Num(meta, "previousClose"));
            double changePct = Json.Num(meta, "regularMarketChangePercent");
            double changeAbs = Json.Num(meta, "regularMarketChange");
            bool hasChange = !double.IsNaN(changePct);
            if (double.IsNaN(changePct) && !double.IsNaN(prev) && prev > 0)
            {
                changePct = (price - prev) / prev * 100.0;
                hasChange = true;
            }
            if (double.IsNaN(changeAbs))
            {
                if (!double.IsNaN(prev)) changeAbs = price - prev;
                else if (!double.IsNaN(changePct)) changeAbs = price - price / (1.0 + changePct / 100.0);
            }
            if (double.IsNaN(prev))
            {
                prev = double.IsNaN(changeAbs) ? double.NaN : price - changeAbs;
            }
            double ts = Json.Num(meta, "regularMarketTime", 0);
            DateTime now = DateTime.UtcNow;
            DateTime quoteTime = ts > 1000000000 ? FromUnixSeconds((long)ts) : DateTime.MinValue;
            return new Quote
            {
                Id = f.Id, Source = Catalog.SrcYahoo, Price = price,
                HasChange = hasChange, PrevClose = prev, ChangeAbs = changeAbs, ChangePct = changePct,
                Open = Json.Num(meta, "regularMarketOpen"),
                High = Json.Num(meta, "regularMarketDayHigh"), Low = Json.Num(meta, "regularMarketDayLow"),
                Bid = Json.Num(meta, "bid"), Ask = Json.Num(meta, "ask"),
                Volume = Json.Num(meta, "regularMarketVolume", 0),
                Currency = Json.Str(meta, "currency", "USD"),
                MarketState = ComputeYahooMarketState(meta, f), History = ParseYahoo(result),
                QuoteTimeUtc = quoteTime, ReceivedAtUtc = now
            };
        }

        private static string ComputeYahooMarketState(Dictionary<string, object> meta, FavoriteItem f)
        {
            string kind = f.Kind ?? "";
            if (kind == "crypto") return "24/7 交易";

            long now = NowUnix();
            var ctp = Json.Sub(meta, "currentTradingPeriod");
            if (ctp != null)
            {
                long rs = (long)Json.Num(Json.Sub(ctp, "regular"), "start", 0);
                long re = (long)Json.Num(Json.Sub(ctp, "regular"), "end", 0);
                long ps = (long)Json.Num(Json.Sub(ctp, "pre"), "start", 0);
                long pe = (long)Json.Num(Json.Sub(ctp, "pre"), "end", 0);
                long os = (long)Json.Num(Json.Sub(ctp, "post"), "start", 0);
                long oe = (long)Json.Num(Json.Sub(ctp, "post"), "end", 0);
                if (re > rs && rs > 0)
                {
                    if (now >= rs && now < re) return "交易中";
                    if (oe > os && now >= os && now < oe) return "盘后";
                    if (pe > ps && now >= ps && now < pe) return "盘前";
                    return "已收盘";
                }
            }
            long t = (long)Json.Num(meta, "regularMarketTime", 0);
            if (t > 0 && now - t >= 0 && now - t <= 900) return "交易中";
            return "已收盘";
        }

        // ---------------------------------------------------------------- Gold
        private async Task<Quote> FetchGoldOneAsync(FavoriteItem f, CancellationToken ct)
        {
            Exception primaryError = null;
            try
            {
                string body;
                using (var response = await _http.GetAsync(GoldTvUrl, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                var root = Json.Obj(Json.Parse(body));
                double price = Json.Num(root, "close");
                if (!double.IsNaN(price) && price > 0)
                {
                    DateTime now = DateTime.UtcNow;
                    var q = new Quote
                    {
                        Id = f.Id, Source = Catalog.SrcGold, Price = price, Currency = "USD", MarketState = "",
                        Open = Json.Num(root, "open"), High = Json.Num(root, "high"), Low = Json.Num(root, "low"),
                        Volume = Json.Num(root, "volume", 0),
                        QuoteTimeUtc = now, ReceivedAtUtc = now
                    };
                    double pct = Json.Num(root, "change");
                    double abs = Json.Num(root, "change_abs");
                    if (!double.IsNaN(pct))
                    {
                        q.HasChange = true;
                        q.ChangePct = pct;
                        q.ChangeAbs = abs;
                        if (!double.IsNaN(abs)) q.PrevClose = price - abs;
                    }
                    return q;
                }
            }
            catch (OperationCanceledException) { if (ct.IsCancellationRequested) throw; }
            catch (Exception ex) { primaryError = ex; }

            // Price-only public fallback. Keeps gold visible even if the primary feed is blocked.
            string fallbackBody;
            using (var response = await _http.GetAsync(GoldApiUrl, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                fallbackBody = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            var fb = Json.Obj(Json.Parse(fallbackBody));
            double fbPrice = Json.Num(fb, "price");
            if (double.IsNaN(fbPrice) || fbPrice <= 0)
                throw new InvalidOperationException("黄金行情暂时无法获取" + (primaryError == null ? "" : "：" + FriendlyError(primaryError)));
            DateTime t = DateTime.UtcNow;
            return new Quote
            {
                Id = f.Id, Source = Catalog.SrcGold, Price = fbPrice, Currency = Json.Str(fb, "currency", "USD"),
                MarketState = "备用源", HasChange = false, QuoteTimeUtc = t, ReceivedAtUtc = t
            };
        }

        // -------------------------------------------------- OKX instrument catalog
        private string CachePath { get { return Path.Combine(_state.DataDir, "okx-instruments.json"); } }

        private sealed class InstrumentCache
        {
            public long UpdatedUnix { get; set; }
            public List<OkxInstrument> Items { get; set; }
        }

        private void LoadInstrumentCache()
        {
            try
            {
                if (!File.Exists(CachePath)) return;
                var cache = StateStore.NewSerializer().Deserialize<InstrumentCache>(File.ReadAllText(CachePath, Encoding.UTF8));
                if (cache == null || cache.Items == null || cache.Items.Count == 0) return;
                lock (_instSync)
                {
                    _okx = cache.Items.Where(i => i != null && !string.IsNullOrEmpty(i.InstId)).GroupBy(i => i.InstId).Select(g => g.First()).ToList();
                }
            }
            catch { }
        }

        private async Task InstrumentRefreshLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                bool ok = false;
                try { ok = await RefreshOkxInstrumentsAsync(ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { if (ct.IsCancellationRequested) break; }
                catch { }
                int waitMs = ok ? 6 * 60 * 60 * 1000 : 60000;
                if (!await DelayAsync(waitMs, ct).ConfigureAwait(false)) break;
            }
        }

        private async Task<bool> RefreshOkxInstrumentsAsync(CancellationToken ct)
        {
            string url = OkxBase + "/api/v5/public/instruments?instType=SWAP";
            string body;
            using (var response = await _http.GetAsync(url, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            var root = Json.Obj(Json.Parse(body));
            var data = Json.Arr(root == null ? null : GetOrNull(root, "data"));
            if (data == null || data.Length < 20) return false;
            var parsed = new List<OkxInstrument>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var o in data)
            {
                var d = Json.Obj(o);
                var inst = Catalog.ParseOkxInstrument(d);
                if (inst == null || !seen.Add(inst.InstId)) continue;
                parsed.Add(inst);
            }
            if (parsed.Count == 0) return false;
            lock (_instSync) { _okx = parsed; }
            try
            {
                var cache = new InstrumentCache { UpdatedUnix = NowUnix(), Items = parsed };
                string tmp = CachePath + ".tmp";
                File.WriteAllText(tmp, StateStore.NewSerializer().Serialize(cache), new UTF8Encoding(false));
                if (File.Exists(CachePath)) File.Copy(tmp, CachePath, true);
                else File.Move(tmp, CachePath);
                if (File.Exists(tmp)) File.Delete(tmp);
            }
            catch { }
            var handler = InstrumentsChanged;
            if (handler != null) handler();
            return true;
        }

        public OkxInstrument[] SnapshotOkx()
        {
            lock (_instSync) return _okx.ToArray();
        }

        // ------------------------------------------------------------ Yahoo search
        private static readonly HashSet<string> SupportedQuoteTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "EQUITY", "ETF", "INDEX", "FUTURE", "CRYPTOCURRENCY", "CURRENCY"
        };

        public async Task<List<SearchCandidate>> SearchYahooAsync(string query, CancellationToken ct)
        {
            var output = new List<SearchCandidate>();
            if (string.IsNullOrWhiteSpace(query)) return output;
            string url = YahooBase + "/v1/finance/search?q=" + Uri.EscapeDataString(query.Trim()) +
                         "&quotesCount=12&newsCount=0&enableFuzzyQuery=false&enableEnhancedTrivialQuery=true";
            string body;
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("Referer", "https://finance.yahoo.com/");
                using (var response = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }
            var root = Json.Obj(Json.Parse(body));
            var quotes = Json.Arr(root == null ? null : GetOrNull(root, "quotes"));
            if (quotes == null) return output;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int index = 0;
            foreach (var qobj in quotes)
            {
                var q = Json.Obj(qobj);
                string symbol = Json.Str(q, "symbol", "");
                string quoteType = Json.Str(q, "quoteType", "").ToUpperInvariant();
                if (string.IsNullOrEmpty(symbol) || !SupportedQuoteTypes.Contains(quoteType)) continue;
                string exchangeNameForFilter = Json.Str(q, "exchDisp", Json.Str(q, "exchange", ""));
                string exchangeCodeForFilter = Json.Str(q, "exchange", "");
                if ((quoteType == "EQUITY" || quoteType == "ETF") &&
                    !Catalog.IsMajorUsListing(exchangeCodeForFilter, exchangeNameForFilter)) continue;
                string id = "yahoo:" + symbol;
                if (!seen.Add(id)) continue;
                string name = Json.Str(q, "shortname", Json.Str(q, "shortName", Json.Str(q, "longname", Json.Str(q, "longName", symbol))));
                name = CleanRemoteName(name);
                string exchangeName = Json.Str(q, "exchDisp", Json.Str(q, "exchange", ""));
                string exchangeCode = Json.Str(q, "exchange", "");
                string market = Catalog.FriendlyYahooMarket(exchangeName, exchangeCode, quoteType);
                CatalogEntry known = Catalog.FindEntry(id);
                FavoriteItem fav;
                if (known != null) fav = known.Item.Clone();
                else
                {
                    string kind = Catalog.KindForYahoo(quoteType);
                    fav = new FavoriteItem
                    {
                        Id = id, Source = Catalog.SrcYahoo, Symbol = symbol, Name = name, Market = market,
                        Kind = kind, BandCode = "", Decimals = 2
                    };
                    fav.BandCode = Catalog.DeriveBandCode(fav);
                }
                output.Add(new SearchCandidate
                {
                    Favorite = fav, Description = symbol + " · " + fav.Market,
                    Score = Math.Max(100, 420 - index * 12), AlreadyAdded = false
                });
                index++;
                if (output.Count >= 10) break;
            }
            return output;
        }

        private static string CleanRemoteName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            string s = name.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Trim();
        }

        // ------------------------------------------------------------ UI read access
        public Quote GetQuote(string id)
        {
            lock (_sync)
            {
                Quote q;
                return _quotes.TryGetValue(id, out q) ? q : null;
            }
        }

        public string GetItemError(string id)
        {
            string e;
            return _itemErrors.TryGetValue(id, out e) ? e : null;
        }

        public FeedHealth[] SnapshotHealth()
        {
            lock (_sync) return _health.Values.Select(CloneHealth).ToArray();
        }

        private static FeedHealth CloneHealth(FeedHealth h)
        {
            return new FeedHealth
            {
                Source = h.Source, LastAttemptUtc = h.LastAttemptUtc, LastSuccessUtc = h.LastSuccessUtc,
                LastError = h.LastError, Succeeded = h.Succeeded
            };
        }

        public DateTime LastSuccessUtc
        {
            get
            {
                lock (_sync)
                {
                    DateTime max = DateTime.MinValue;
                    foreach (var h in _health.Values) if (h.LastSuccessUtc > max) max = h.LastSuccessUtc;
                    return max;
                }
            }
        }

        // ------------------------------------------------------------- time helpers
        private static DateTime FromUnixMs(long ms)
        {
            try { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms); }
            catch { return DateTime.MinValue; }
        }

        private static DateTime FromUnixSeconds(long seconds)
        {
            try { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds); }
            catch { return DateTime.MinValue; }
        }

        private static long NowUnix()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }
    }
}
