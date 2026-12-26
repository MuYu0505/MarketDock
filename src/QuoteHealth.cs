using System;
using System.Collections.Generic;
using System.Globalization;

namespace MarketDock
{
    public sealed class AlertRule
    {
        public double? Above { get; set; }
        public double? Below { get; set; }
        public double? Rise { get; set; }
        public double? Fall { get; set; }

        public AlertRule Copy() { return (AlertRule)MemberwiseClone(); }
        public bool Any() { return Above.HasValue || Below.HasValue || Rise.HasValue || Fall.HasValue; }

        internal string Consume(Quote q)
        {
            var hit = new List<string>();
            if (Above > 0 && q.Price >= Above) { hit.Add("达到 " + Above); Above = null; }
            if (Below > 0 && q.Price <= Below) { hit.Add("跌至 " + Below); Below = null; }
            if (q.HasChange && Rise > 0 && q.ChangePct >= Rise) { hit.Add("涨幅达到 " + Rise + "%"); Rise = null; }
            if (q.HasChange && Fall > 0 && q.ChangePct <= -Fall) { hit.Add("跌幅达到 " + Fall + "%"); Fall = null; }
            return hit.Count == 0 ? null : string.Join("，", hit);
        }
    }

    internal static class QuoteHealth
    {
        public static string Problem(Quote q, string error, DateTime now)
        {
            if (!string.IsNullOrEmpty(error)) return "重试中";
            if (q == null) return null; // initial request in progress
            if (!Fmt.IsValidPrice(q.Price)) return "无效";
            bool swap = q.Source == Catalog.SrcOkx;
            if ((now - q.ReceivedAtUtc).TotalSeconds > (swap ? 12 : 25)) return "已过期";
            // A previous regular close is expected outside market hours. Gold providers
            // report a session timestamp, not the timestamp of an individual tick.
            if (swap || (q.Source == Catalog.SrcYahoo &&
                (q.MarketState == "交易中" || q.MarketState == "24/7 交易" || q.MarketState == "24/5 交易")))
            {
                if (q.QuoteTimeUtc == DateTime.MinValue) return "缺时间";
                double age = (now - q.QuoteTimeUtc).TotalSeconds;
                if (age > (swap ? 30 : 180) || age < -30) return "延迟";
            }
            return null;
        }

        public static bool CanAlert(Quote q, string error, DateTime now)
        {
            if (q == null || Problem(q, error, now) != null) return false;
            return q.MarketState != "已收盘" && q.MarketState != "盘前" && q.MarketState != "盘后";
        }

        public static string Summary(int count, int missing, int problems)
        {
            if (count == 0) return "暂无自选";
            if (problems == count) return "行情异常 · 重试中";
            if (problems > 0) return problems + " 项异常";
            if (missing > 0) return "连接中 " + (count - missing) + "/" + count;
            return "已连接";
        }
    }
}
