using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MarketDock
{
    public sealed class CatalogEntry
    {
        public FavoriteItem Item;
        public string[] Aliases;
    }

    /// <summary>
    /// Built-in, human-friendly names for common US stocks, ETFs, indices and coins.
    /// Yahoo Finance search supplies the long tail of symbols at runtime.
    /// </summary>
    public static class Catalog
    {
        public const string SrcOkx = "okx";
        public const string SrcYahoo = "yahoo";
        public const string SrcGold = "gold";

        public static readonly List<CatalogEntry> Builtins = Build();
        private static readonly Dictionary<string, CatalogEntry> ById =
            Builtins.GroupBy(e => e.Item.Id).ToDictionary(g => g.Key, g => g.First());

        private static readonly Dictionary<string, string> CoinNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"BTC", "比特币"}, {"ETH", "以太坊"}, {"SOL", "Solana"}, {"DOGE", "狗狗币"}, {"XRP", "瑞波币"},
            {"BNB", "币安币"}, {"ADA", "艾达币"}, {"AVAX", "雪崩"}, {"LINK", "Chainlink"}, {"LTC", "莱特币"},
            {"DOT", "波卡"}, {"BCH", "比特币现金"}, {"TRX", "波场"}, {"SUI", "Sui"}, {"TON", "Toncoin"},
            {"SHIB", "柴犬币"}, {"PEPE", "佩佩币"}, {"NEAR", "NEAR Protocol"}, {"APT", "Aptos"}, {"ARB", "Arbitrum"},
            {"OP", "Optimism"}, {"FIL", "Filecoin"}, {"AAVE", "Aave"}, {"UNI", "Uniswap"}, {"ATOM", "Cosmos"},
            {"ETC", "以太坊经典"}, {"XLM", "恒星币"}, {"ICP", "Internet Computer"}, {"WLD", "Worldcoin"},
            {"HYPE", "Hyperliquid"}, {"OKB", "OKB"}, {"CRV", "Curve DAO"}, {"TIA", "Celestia"}, {"SEI", "Sei"},
            {"INJ", "Injective"}, {"ENA", "Ethena"}, {"JUP", "Jupiter"}, {"RENDER", "Render"}, {"WIF", "dogwifhat"},
            {"BONK", "Bonk"}, {"XAU", "黄金"}, {"XAUT", "黄金代币"}, {"ZEC", "Zcash"}, {"DASH", "Dash"},
            {"ORDI", "ORDI"}, {"WOO", "WOO Network"}, {"LDO", "Lido DAO"}, {"MKR", "Maker"}, {"PENDLE", "Pendle"},
            {"TAO", "Bittensor"}, {"KAS", "Kaspa"}, {"ALGO", "Algorand"}, {"VET", "VeChain"}, {"STX", "Stacks"},
            {"HBAR", "Hedera"}, {"EGLD", "MultiversX"}, {"FLOW", "Flow"}, {"GALA", "Gala"}, {"SAND", "The Sandbox"},
            {"MANA", "Decentraland"}, {"AXS", "Axie Infinity"}, {"EOS", "EOS"}, {"CRO", "Cronos"}, {"KCS", "KuCoin"},
            {"COMP", "Compound"}, {"SNX", "Synthetix"}, {"YFI", "yearn.finance"}, {"GRT", "The Graph"}
        };

        private static readonly Dictionary<string, string> BaseAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"BTC", "比特币 Bitcoin"}, {"ETH", "以太坊 Ethereum"}, {"SOL", "Solana"}, {"DOGE", "狗狗币 Dogecoin"},
            {"XRP", "瑞波币 Ripple"}, {"BNB", "币安币 BNB"}, {"ADA", "艾达币 Cardano"}, {"AVAX", "雪崩 Avalanche"},
            {"LINK", "Chainlink"}, {"LTC", "莱特币 Litecoin"}, {"DOT", "波卡 Polkadot"}, {"BCH", "比特币现金 Bitcoin Cash"},
            {"TRX", "波场 TRON"}, {"SUI", "Sui"}, {"TON", "Toncoin"}, {"SHIB", "柴犬币 Shiba Inu"}, {"PEPE", "佩佩币 Pepe"},
            {"NEAR", "NEAR Protocol"}, {"APT", "Aptos"}, {"ARB", "Arbitrum"}, {"OP", "Optimism"}, {"FIL", "Filecoin"},
            {"AAVE", "Aave"}, {"UNI", "Uniswap"}, {"ATOM", "Cosmos"}, {"ETC", "以太坊经典 Ethereum Classic"}, {"XLM", "恒星币 Stellar"},
            {"ICP", "Internet Computer"}, {"WLD", "Worldcoin"}, {"HYPE", "Hyperliquid"}, {"CRV", "Curve DAO"}, {"TIA", "Celestia"},
            {"SEI", "Sei"}, {"INJ", "Injective"}, {"ENA", "Ethena"}, {"JUP", "Jupiter"}, {"RENDER", "Render"}, {"WIF", "dogwifhat"},
            {"BONK", "Bonk"}, {"XAU", "黄金 Gold"}, {"ZEC", "Zcash"}, {"ORDI", "ORDI"}, {"TAO", "Bittensor"}, {"KAS", "Kaspa"},
            {"LDO", "Lido DAO"}, {"MKR", "Maker"}, {"PENDLE", "Pendle"}, {"DOOD", "Doodle"}, {"VIRTUAL", "Virtuals Protocol"},
            {"PI", "Pi Network"}, {"IP", "Story"}, {"KAITO", "Kaito"}, {"LAYER", "Solayer"}, {"BERA", "Berachain"}
        };

        private static List<CatalogEntry> Build()
        {
            var list = new List<CatalogEntry>();
            // Equities
            AddYahoo(list, "NVDA", "英伟达", "stock", "NASDAQ · 美股", 2, "NVDA", "英伟达", "英伟达公司", "NVIDIA", "Nvidia Corporation", "老黄");
            AddYahoo(list, "MU", "美光科技", "stock", "NASDAQ · 美股", 2, "MU", "美光", "美光科技", "美光半导体", "Micron", "Micron Technology");
            AddYahoo(list, "SNDK", "闪迪", "stock", "NASDAQ · 美股", 2, "SNDK", "闪迪", "闪迪公司", "SanDisk", "Sandisk", "Sandisk Corporation");
            AddYahoo(list, "AAPL", "苹果", "stock", "NASDAQ · 美股", 2, "AAPL", "苹果", "苹果公司", "Apple", "Apple Inc");
            AddYahoo(list, "MSFT", "微软", "stock", "NASDAQ · 美股", 2, "MSFT", "微软", "微软公司", "Microsoft", "Microsoft Corporation");
            AddYahoo(list, "GOOGL", "谷歌", "stock", "NASDAQ · 美股", 2, "GOOGL", "谷歌", "Alphabet", "Google", "谷歌A");
            AddYahoo(list, "AMZN", "亚马逊", "stock", "NASDAQ · 美股", 2, "AMZN", "亚马逊", "Amazon", "Amazon.com");
            AddYahoo(list, "META", "Meta", "stock", "NASDAQ · 美股", 2, "META", "Meta", "脸书", "Facebook", "Meta Platforms");
            AddYahoo(list, "TSLA", "特斯拉", "stock", "NASDAQ · 美股", 2, "TSLA", "特斯拉", "Tesla", "Tesla Inc");
            AddYahoo(list, "AVGO", "博通", "stock", "NASDAQ · 美股", 2, "AVGO", "博通", "博通公司", "Broadcom");
            AddYahoo(list, "AMD", "超微半导体", "stock", "NASDAQ · 美股", 2, "AMD", "AMD", "超微", "超威半导体", "超微半导体");
            AddYahoo(list, "TSM", "台积电", "stock", "NYSE · 美股", 2, "TSM", "台积电", "TSMC", "Taiwan Semiconductor");
            AddYahoo(list, "ORCL", "甲骨文", "stock", "NYSE · 美股", 2, "ORCL", "甲骨文", "Oracle");
            AddYahoo(list, "WDC", "西部数据", "stock", "NASDAQ · 美股", 2, "WDC", "西部数据", "西数", "Western Digital");
            AddYahoo(list, "INTC", "英特尔", "stock", "NASDAQ · 美股", 2, "INTC", "英特尔", "Intel");
            AddYahoo(list, "QCOM", "高通", "stock", "NASDAQ · 美股", 2, "QCOM", "高通", "Qualcomm");
            AddYahoo(list, "MRVL", "迈威尔科技", "stock", "NASDAQ · 美股", 2, "MRVL", "迈威尔", "迈威尔科技", "Marvell");
            AddYahoo(list, "ARM", "Arm 控股", "stock", "NASDAQ · 美股", 2, "ARM", "Arm", "安谋", "Arm控股", "Arm Holdings");
            AddYahoo(list, "SMCI", "超微电脑", "stock", "NASDAQ · 美股", 2, "SMCI", "超微电脑", "Super Micro", "Super Micro Computer");
            AddYahoo(list, "DELL", "戴尔", "stock", "NYSE · 美股", 2, "DELL", "戴尔", "戴尔科技", "Dell");
            AddYahoo(list, "PLTR", "Palantir", "stock", "NASDAQ · 美股", 2, "PLTR", "Palantir", "帕兰提尔");
            AddYahoo(list, "MSTR", "Strategy", "stock", "NASDAQ · 美股", 2, "MSTR", "Strategy", "MicroStrategy", "微策略");
            AddYahoo(list, "COIN", "Coinbase", "stock", "NASDAQ · 美股", 2, "COIN", "Coinbase", "可信币");
            AddYahoo(list, "CRWV", "CoreWeave", "stock", "NASDAQ · 美股", 2, "CRWV", "CoreWeave");
            AddYahoo(list, "HOOD", "Robinhood", "stock", "NASDAQ · 美股", 2, "HOOD", "Robinhood", "罗宾汉");
            AddYahoo(list, "NFLX", "奈飞", "stock", "NASDAQ · 美股", 2, "NFLX", "奈飞", "网飞", "Netflix");
            AddYahoo(list, "JPM", "摩根大通", "stock", "NYSE · 美股", 2, "JPM", "摩根大通", "JPMorgan");
            AddYahoo(list, "BABA", "阿里巴巴", "stock", "NYSE · 美股", 2, "BABA", "阿里巴巴", "阿里", "Alibaba");
            AddYahoo(list, "PDD", "拼多多", "stock", "NASDAQ · 美股", 2, "PDD", "拼多多", "PDD Holdings");
            AddYahoo(list, "NIO", "蔚来", "stock", "NYSE · 美股", 2, "NIO", "蔚来", "蔚来汽车", "NIO");
            AddYahoo(list, "XPEV", "小鹏汽车", "stock", "NYSE · 美股", 2, "XPEV", "小鹏", "小鹏汽车", "XPeng");
            AddYahoo(list, "FUTU", "富途控股", "stock", "NASDAQ · 美股", 2, "FUTU", "富途", "富途控股", "Futu");
            AddYahoo(list, "TIGR", "老虎证券", "stock", "NASDAQ · 美股", 2, "TIGR", "老虎证券", "UP Fintech");
            // ETFs
            AddYahoo(list, "QQQ", "纳指100 ETF", "etf", "NASDAQ · ETF", 2, "QQQ", "纳指ETF", "纳指100ETF", "QQQ", "Invesco QQQ", "纳指100");
            AddYahoo(list, "TQQQ", "纳指三倍做多 ETF", "etf", "NASDAQ · ETF", 2, "TQQQ", "三倍做多纳指", "TQQQ");
            AddYahoo(list, "SPY", "标普500 ETF", "etf", "NYSE Arca · ETF", 2, "SPY", "标普500ETF", "SPY", "标普ETF");
            AddYahoo(list, "VOO", "先锋标普500 ETF", "etf", "NYSE Arca · ETF", 2, "VOO", "VOO", "先锋标普500");
            AddYahoo(list, "SOXL", "半导体三倍做多 ETF", "etf", "NYSE Arca · ETF", 2, "SOXL", "半导体三倍做多", "SOXL");
            AddYahoo(list, "SOXS", "半导体三倍做空 ETF", "etf", "NYSE Arca · ETF", 2, "SOXS", "半导体三倍做空", "SOXS");
            AddYahoo(list, "IWM", "罗素2000 ETF", "etf", "NYSE Arca · ETF", 2, "IWM", "罗素2000ETF", "IWM");
            AddYahoo(list, "ARKK", "ARK 创新 ETF", "etf", "NYSE Arca · ETF", 2, "ARKK", "ARKK", "木头姐ETF");
            // Indices
            AddYahoo(list, "^IXIC", "纳斯达克综合指数", "index", "NASDAQ · 指数", 2, "IXIC", "纳斯达克", "纳斯达克指数", "纳指", "纳斯达克综合", "Nasdaq", "Nasdaq Composite", "COMP");
            AddYahoo(list, "^NDX", "纳斯达克100指数", "index", "NASDAQ · 指数", 2, "NDX", "纳斯达克100", "纳指100", "Nasdaq 100", "NDX");
            AddYahoo(list, "^GSPC", "标普500指数", "index", "S&P · 指数", 2, "SPX", "标普500", "标普指数", "S&P 500", "S&P500");
            AddYahoo(list, "^DJI", "道琼斯工业指数", "index", "NYSE · 指数", 2, "DJI", "道琼斯", "道指", "Dow Jones");
            AddYahoo(list, "^RUT", "罗素2000指数", "index", "CBOE · 指数", 2, "RUT", "罗素2000", "Russell 2000");
            AddYahoo(list, "^VIX", "恐慌指数 VIX", "index", "CBOE · 指数", 2, "VIX", "恐慌指数", "VIX", "波动率");
            AddYahoo(list, "^SOX", "费城半导体指数", "index", "NASDAQ · 指数", 2, "SOX", "费城半导体", "半导体指数", "SOX");
            // Futures (handy alternatives; the default gold quote is spot XAU/USD)
            AddYahoo(list, "GC=F", "COMEX 黄金期货", "futures", "COMEX · 期货", 2, "GC黄金", "黄金期货", "COMEX黄金", "Gold Futures", "GC=F");
            AddYahoo(list, "SI=F", "COMEX 白银期货", "futures", "COMEX · 期货", 3, "SI白银", "白银期货", "Silver Futures", "SI=F");
            AddYahoo(list, "CL=F", "WTI 原油期货", "futures", "NYMEX · 期货", 2, "WTI原油", "原油", "原油期货", "Crude Oil", "CL=F");
            AddYahoo(list, "NQ=F", "纳斯达克100期货", "futures", "CME · 期货", 2, "NQ期货", "纳指期货", "Nasdaq 100 Futures", "NQ=F");
            // Spot crypto (OKX perpetual swaps are added dynamically from the exchange)
            AddYahoo(list, "BTC-USD", "比特币现货", "crypto", "加密现货 · USD · 24/7", 2, "BTC现货", "比特币", "Bitcoin", "BTC", "BTCUSD");
            AddYahoo(list, "ETH-USD", "以太坊现货", "crypto", "加密现货 · USD · 24/7", 2, "ETH现货", "以太坊", "Ethereum", "ETH", "ETHUSD");
            AddYahoo(list, "SOL-USD", "Solana 现货", "crypto", "加密现货 · USD · 24/7", 2, "SOL现货", "Solana", "SOL", "SOLUSD");
            AddYahoo(list, "DOGE-USD", "狗狗币现货", "crypto", "加密现货 · USD · 24/7", 4, "DOGE现货", "狗狗币", "Dogecoin", "DOGE", "DOGEUSD");
            AddYahoo(list, "XRP-USD", "瑞波币现货", "crypto", "加密现货 · USD · 24/7", 4, "XRP现货", "瑞波币", "XRP", "Ripple", "XRPUSD");
            AddYahoo(list, "BNB-USD", "币安币现货", "crypto", "加密现货 · USD · 24/7", 2, "BNB现货", "币安币", "BNB", "BNBUSD");
            AddYahoo(list, "ADA-USD", "艾达币现货", "crypto", "加密现货 · USD · 24/7", 4, "ADA现货", "艾达币", "Cardano", "ADA", "ADAUSD");
            list.Add(new CatalogEntry
            {
                Item = new FavoriteItem
                {
                    Id = "gold:XAU", Source = SrcGold, Symbol = "XAU", Name = "现货黄金",
                    Market = "黄金现货 · XAU/USD", Kind = "commodity", BandCode = "XAU黄金", Decimals = 2
                },
                Aliases = new[] { "黄金", "金价", "现货黄金", "黄金现货", "伦敦金", "XAUUSD", "XAU/USD", "XAU", "Gold", "贵金属", "现货金" }
            });
            return list;
        }

        private static void AddYahoo(List<CatalogEntry> list, string idSymbol, string name, string kind, string market,
            int decimals, string bandCode, params string[] aliases)
        {
            list.Add(new CatalogEntry
            {
                Item = new FavoriteItem
                {
                    Id = "yahoo:" + idSymbol, Source = SrcYahoo, Symbol = idSymbol, Name = name,
                    Market = market, Kind = kind, BandCode = bandCode, Decimals = decimals
                },
                Aliases = aliases
            });
        }

        public static CatalogEntry FindEntry(string id)
        {
            CatalogEntry e;
            return ById.TryGetValue(id ?? "", out e) ? e : null;
        }

        public static FavoriteItem MakeOkxFavorite(OkxInstrument inst)
        {
            return new FavoriteItem
            {
                Id = "okx:" + inst.InstId, Source = SrcOkx, Symbol = inst.InstId, Name = inst.ChineseName,
                Market = "OKX 永续 · " + inst.Quote, Kind = "swap", BandCode = inst.Base + "永续", Decimals = inst.Decimals
            };
        }

        public static List<FavoriteItem> CreateDefaults()
        {
            var result = new List<FavoriteItem>();
            string[] ids = { "okx:BTC-USDT-SWAP", "okx:ETH-USDT-SWAP", "yahoo:MU", "yahoo:SNDK", "yahoo:^IXIC", "yahoo:NVDA", "gold:XAU" };
            foreach (string id in ids)
            {
                if (id == "okx:BTC-USDT-SWAP" || id == "okx:ETH-USDT-SWAP")
                {
                    string baseCcy = id.StartsWith("okx:BTC", StringComparison.Ordinal) ? "BTC" : "ETH";
                    var inst = new OkxInstrument
                    {
                        InstId = id.Substring(4), Base = baseCcy, Quote = "USDT", IsUsdt = true,
                        ChineseName = baseCcy == "BTC" ? "比特币" : "以太坊", Decimals = baseCcy == "BTC" ? 1 : 2
                    };
                    result.Add(MakeOkxFavorite(inst));
                }
                else
                {
                    CatalogEntry entry = FindEntry(id);
                    if (entry != null) result.Add(entry.Item.Clone());
                }
            }
            return result;
        }

        public static string[] DefaultPinnedIds()
        {
            return new[] { "okx:BTC-USDT-SWAP", "yahoo:MU", "yahoo:NVDA", "gold:XAU" };
        }

        public static int DecimalsFromTick(string tick)
        {
            double t;
            if (!double.TryParse(tick, NumberStyles.Float, CultureInfo.InvariantCulture, out t) || t <= 0) return 2;
            int d = 0;
            double n = t;
            while (d < 10 && Math.Abs(n - Math.Round(n)) > 1e-9) { n *= 10; d++; }
            return d;
        }

        public static string CoinName(string baseCcy)
        {
            string n;
            return CoinNames.TryGetValue(baseCcy ?? "", out n) ? n : (baseCcy ?? "").ToUpperInvariant();
        }

        public static string CoinAliasText(string baseCcy)
        {
            string s;
            if (BaseAliases.TryGetValue(baseCcy ?? "", out s)) return s;
            CatalogEntry e = Builtins.FirstOrDefault(x => x.Item.Symbol.Equals(baseCcy, StringComparison.OrdinalIgnoreCase));
            return e == null ? baseCcy : string.Join(" ", e.Aliases);
        }

        public static OkxInstrument ParseOkxInstrument(Dictionary<string, object> obj)
        {
            string instId = Json.Str(obj, "instId");
            if (string.IsNullOrEmpty(instId) || Json.Str(obj, "state", "live") != "live") return null;
            string[] parts = instId.Split('-');
            if (parts.Length < 3 || parts[2] != "SWAP") return null;
            string baseCcy = parts[0].ToUpperInvariant();
            string quote = parts[1].ToUpperInvariant();
            string tick = Json.Str(obj, "tickSz", "0.01");
            string coinName = CoinName(baseCcy);
            string alias = CoinAliasText(baseCcy);
            // Equity underlyings (e.g. MU-USDT-SWAP) share the friendly Chinese stock name.
            CatalogEntry eq = Builtins.FirstOrDefault(x => x.Item.Source == SrcYahoo && x.Item.Symbol.Equals(baseCcy, StringComparison.OrdinalIgnoreCase));
            if (eq != null)
            {
                coinName = eq.Item.Name;
                alias = string.Join(" ", eq.Aliases) + " " + baseCcy;
            }
            return new OkxInstrument
            {
                InstId = instId, Base = baseCcy, Quote = quote,
                TickSize = ParseDouble(tick, 0.01), Decimals = DecimalsFromTick(tick),
                ChineseName = coinName, AliasText = alias, IsUsdt = quote == "USDT", IsUsdc = quote == "USDC"
            };
        }

        private static double ParseDouble(string s, double fallback)
        {
            double d;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : fallback;
        }

        public static string DeriveBandCode(FavoriteItem f)
        {
            if (!string.IsNullOrEmpty(f.BandCode)) return f.BandCode;
            if (f.Source == SrcGold) return "XAU黄金";
            if (f.Source == SrcOkx)
            {
                string[] p = f.Symbol.Split('-');
                return (p.Length > 0 ? p[0] : f.Symbol) + "永续";
            }
            string s = f.Symbol ?? "";
            if (s.StartsWith("^", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.EndsWith("-USD", StringComparison.OrdinalIgnoreCase)) return s.Substring(0, s.Length - 4) + "现货";
            if (s.EndsWith("=F", StringComparison.OrdinalIgnoreCase)) return s.Substring(0, s.Length - 2) + "期货";
            return s;
        }

        public static string FriendlyYahooMarket(string exchangeName, string exchange, string quoteType)
        {
            string ex = (exchange ?? "").ToUpperInvariant();
            string marketEx;
            switch (ex)
            {
                case "NMS": case "NGM": case "NCM": case "NAS": marketEx = "NASDAQ"; break;
                case "NYQ": case "NYS": marketEx = "NYSE"; break;
                case "PCX": case "ARCX": case "ARCA": marketEx = "NYSE Arca"; break;
                case "ASE": marketEx = "NYSE American"; break;
                case "BTS": marketEx = "BATS"; break;
                case "CBO": case "CBOE": marketEx = "CBOE"; break;
                case "CMX": case "CME": case "NYM": case "CBOT": marketEx = exchangeName ?? ex; break;
                case "TOR": marketEx = "TSX"; break;
                case "LSE": marketEx = "LSE"; break;
                case "HKG": marketEx = "HKEX"; break;
                default: marketEx = string.IsNullOrEmpty(exchangeName) ? ex : exchangeName; break;
            }
            string qt = (quoteType ?? "").ToUpperInvariant();
            bool isUs = IsUsExchange(ex);
            switch (qt)
            {
                case "EQUITY": return marketEx + (isUs ? " · 美股" : " · 股票");
                case "ETF": return marketEx + " · ETF";
                case "INDEX": return marketEx + " · 指数";
                case "FUTURE": return marketEx + " · 期货";
                case "CRYPTOCURRENCY": return "加密资产 · 24/7";
                case "CURRENCY": return "外汇 · 24/5";
                default: return marketEx + " · " + (string.IsNullOrEmpty(qt) ? "证券" : qt);
            }
        }

        public static string KindForYahoo(string quoteType)
        {
            string qt = (quoteType ?? "").ToUpperInvariant();
            switch (qt)
            {
                case "EQUITY": return "stock";
                case "ETF": return "etf";
                case "INDEX": return "index";
                case "FUTURE": return "futures";
                case "CRYPTOCURRENCY": return "crypto";
                case "CURRENCY": return "currency";
                default: return "stock";
            }
        }

        public static bool IsUsExchange(string exchange)
        {
            string ex = (exchange ?? "").ToUpperInvariant();
            return ex == "NMS" || ex == "NGM" || ex == "NCM" || ex == "NAS" || ex == "NYQ" || ex == "NYS" ||
                   ex == "PCX" || ex == "ASE" || ex == "ARCX" || ex == "BTS" || ex == "PNK" || ex == "OQB" ||
                   ex == "OQX" || ex == "OTC";
        }

        /// <summary>
        /// Yahoo's search returns listings from many countries. For stock/ETF searches we keep
        /// the primary NASDAQ / NYSE / NYSE Arca feed so "input a US ticker" finds the right share class.
        /// </summary>
        public static bool IsMajorUsListing(string exchangeCode, string exchangeName)
        {
            string ex = (exchangeCode ?? "").ToUpperInvariant();
            if (ex == "NMS" || ex == "NGM" || ex == "NCM" || ex == "NAS" || ex == "NYQ" || ex == "NYS" ||
                ex == "PCX" || ex == "ASE" || ex == "ARCX" || ex == "BTS") return true;
            string name = (exchangeName ?? "").ToUpperInvariant();
            return name.Contains("NASDAQ") || name.Contains("NYSE");
        }
    }
}
