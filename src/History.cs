using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MarketDock
{
    public sealed class Candle
    {
        public readonly DateTime Time;
        public readonly double Open, High, Low, Close;
        public Candle(DateTime t, double o, double h, double l, double c)
        {
            Time = t; Open = o; High = h; Low = l; Close = c;
        }
        internal bool Valid()
        {
            return Time.Year >= 2000 && Fmt.IsValidPrice(Low) && Fmt.IsValidPrice(High)
                && Low <= Math.Min(Open, Close) && High >= Math.Max(Open, Close);
        }
    }

    public sealed partial class QuoteService
    {
        private readonly Dictionary<string, Candle[]> _history = new Dictionary<string, Candle[]>();
        private static readonly Candle[] Empty = new Candle[0];

        internal Candle[] Bars(string id)
        {
            lock (_sync)
            {
                Candle[] bars;
                return _history.TryGetValue(id, out bars) ? bars : Empty;
            }
        }

        private static double Number(object value)
        {
            if (value == null) return double.NaN;
            double n;
            return double.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : double.NaN;
        }

        internal static Candle[] ParseOkxBars(string body)
        {
            var raw = Json.Obj(Json.Parse(body));
            var bars = new List<Candle>();
            if (Json.Str(raw, "code") != "0") return Empty;
            foreach (var item in Json.Arr(GetOrNull(raw, "data")) ?? Empty)
            {
                var v = Json.Arr(item);
                if (v == null || v.Length < 5) continue;
                var bar = new Candle(FromUnixMs((long)Number(v[0])), Number(v[1]), Number(v[2]), Number(v[3]), Number(v[4]));
                if (bar.Valid()) bars.Add(bar);
            }
            return bars.OrderBy(b => b.Time).ToArray();
        }

        internal static Candle[] ParseYahoo(Dictionary<string,object> result)
        {
            var ts = Json.Arr(GetOrNull(result, "timestamp"));
            var records = Json.Arr(GetOrNull(Json.Sub(result, "indicators"), "quote"));
            if (ts == null || records == null || records.Length == 0) return Empty;
            var prices = Json.Obj(records[0]);
            var cols = new[] { "open", "high", "low", "close" }.Select(k => Json.Arr(GetOrNull(prices, k))).ToArray();
            if (cols.Any(c => c == null)) return Empty;
            var bars = new SortedDictionary<DateTime,Candle>();
            for (int i = Math.Max(0, ts.Length - 61); i < ts.Length; i++)
            {
                if (cols.Any(c => c.Length <= i)) continue;
                var time = Minute(FromUnixSeconds((long)Number(ts[i])));
                var bar = new Candle(time, Number(cols[0][i]), Number(cols[1][i]), Number(cols[2][i]), Number(cols[3][i]));
                if (bar.Valid()) bars[time] = bar;
            }
            return bars.Values.Skip(Math.Max(0, bars.Count - 60)).ToArray();
        }

        private static DateTime Minute(DateTime t)
        {
            return new DateTime(t.Ticks - t.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);
        }

        // Snapshots are immutable once exposed to the UI. Local observations never
        // fabricate missed minutes. The latest OKX tick extends its current candle.
        private void UpdateHistory(Quote q)
        {
            if (q.History != null && q.History.Length > 0)
            {
                _history[q.Id] = q.History;
                return;
            }
            if (q.QuoteTimeUtc.Year < 2000 || QuoteHealth.Problem(q, null, DateTime.UtcNow) != null) return;
            var t = Minute(q.QuoteTimeUtc);
            var points = Bars(q.Id).ToList();
            var last = points.LastOrDefault();
            if (last != null && t < last.Time) return;
            if (last != null && t == last.Time)
            {
                if (last.Close == q.Price) return;
                points[points.Count-1] = new Candle(t, last.Open, Math.Max(q.Price,last.High), Math.Min(q.Price,last.Low), q.Price);
            }
            else points.Add(new Candle(t, q.Price, q.Price, q.Price, q.Price));
            _history[q.Id] = points.Skip(Math.Max(0, points.Count - 60)).ToArray();
        }

        private async Task HistoryLoopAsync(CancellationToken ct)
        {
            var next = new Dictionary<string,DateTime>();
            while (!ct.IsCancellationRequested)
            {
                var favorites = _state.SnapshotFavorites();
                foreach (var item in favorites.Where(f => f.Source == Catalog.SrcOkx))
                {
                    DateTime due;
                    if (next.TryGetValue(item.Id, out due) && due > DateTime.UtcNow) continue;
                    bool success = false;
                    try
                    {
                        string url = OkxBase + "/api/v5/market/candles?instId=" +
                            Uri.EscapeDataString(item.Symbol) + "&bar=1m&limit=60";
                        using (var response = await _http.GetAsync(url, ct).ConfigureAwait(false))
                        {
                            response.EnsureSuccessStatusCode();
                            var bars = ParseOkxBars(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                            if (bars.Length > 1 && _state.ContainsFavorite(item.Id))
                            {
                                lock (_sync)
                                {
                                    // Keep observations made while the history request was in flight.
                                    var tail = Bars(item.Id).Where(b => b.Time > bars.Last().Time);
                                    var merged = bars.Concat(tail).ToArray();
                                    _history[item.Id] = merged.Skip(Math.Max(0, merged.Length - 60)).ToArray();
                                    Quote q;
                                    if (_quotes.TryGetValue(item.Id, out q)) UpdateHistory(q);
                                }
                                success = true;
                            }
                        }
                    }
                    catch (Exception) { if (ct.IsCancellationRequested) return; }
                    next[item.Id] = DateTime.UtcNow.AddSeconds(success ? 60 : 20);
                    if (!await DelayAsync(150, ct).ConfigureAwait(false)) return;
                }
                if (!await DelayAsync(3000, ct).ConfigureAwait(false)) return;
            }
        }
    }
}
