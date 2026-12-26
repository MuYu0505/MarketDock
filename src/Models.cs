using System;
using System.Collections.Generic;

namespace MarketDock
{
    public sealed class FavoriteItem
    {
        public string Id { get; set; }
        public string Source { get; set; }
        public string Symbol { get; set; }
        public string Name { get; set; }
        public string Market { get; set; }
        public string Kind { get; set; }
        public string BandCode { get; set; }
        public int Decimals { get; set; }
        public string Group { get; set; }
        public AlertRule Alerts { get; set; }

        public FavoriteItem Clone()
        {
            return new FavoriteItem
            {
                Id = Id, Source = Source, Symbol = Symbol, Name = Name,
                Group = Group, Alerts = Alerts == null ? null : Alerts.Copy(),
                Market = Market, Kind = Kind, BandCode = BandCode, Decimals = Decimals
            };
        }
    }

    public sealed class AppState
    {
        public int Version { get; set; }
        public List<FavoriteItem> Favorites { get; set; }
        public List<string> PinnedIds { get; set; }
        public bool ShowBand { get; set; }
        public bool AutoStart { get; set; }
        public bool PinPanel { get; set; }
        public bool LightTheme { get; set; }
        public bool Compact { get; set; }
        public bool Floating { get; set; }
        public double? FloatX { get; set; }
        public double? FloatY { get; set; }
    }

    public sealed class Quote
    {
        public string Id;
        public string Source;
        public double Price;
        public bool HasChange;
        public double PrevClose;
        public double ChangeAbs;
        public double ChangePct;
        public double Open;
        public double High;
        public double Low;
        public double Bid;
        public double Ask;
        public double Volume;
        public string Currency;
        public string MarketState;
        public DateTime QuoteTimeUtc;
        public DateTime ReceivedAtUtc;
        public Candle[] History;
    }

    public sealed class SearchCandidate
    {
        public FavoriteItem Favorite;
        public string Description;
        public double Score;
        public bool AlreadyAdded;
    }

    public sealed class OkxInstrument
    {
        public string InstId;
        public string Base;
        public string Quote;
        public double TickSize;
        public int Decimals;
        public string ChineseName;
        public string AliasText;
        public bool IsUsdt;
        public bool IsUsdc;
    }

    public sealed class FeedHealth
    {
        public string Source;
        public DateTime LastAttemptUtc;
        public DateTime LastSuccessUtc;
        public string LastError;
        public bool Succeeded;
    }
}
