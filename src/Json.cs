using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace MarketDock
{
    internal static class Json
    {
        public static object Parse(string json)
        {
            var serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            serializer.RecursionLimit = 200;
            return serializer.DeserializeObject(json);
        }

        public static string Stringify(object value)
        {
            var serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            serializer.RecursionLimit = 200;
            return serializer.Serialize(value);
        }

        public static Dictionary<string, object> Obj(object value)
        {
            return value as Dictionary<string, object>;
        }

        public static object[] Arr(object value)
        {
            return value as object[];
        }

        public static string Str(Dictionary<string, object> obj, string key, string fallback = null)
        {
            if (obj == null) return fallback;
            object value;
            if (!obj.TryGetValue(key, out value) || value == null) return fallback;
            return value as string ?? Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public static double Num(Dictionary<string, object> obj, string key, double fallback = double.NaN)
        {
            if (obj == null) return fallback;
            object value;
            if (!obj.TryGetValue(key, out value) || value == null) return fallback;
            if (value is double) return (double)value;
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            if (value is decimal) return (double)(decimal)value;
            double parsed;
            if (double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }

        public static bool Bool(Dictionary<string, object> obj, string key, bool fallback = false)
        {
            if (obj == null) return fallback;
            object value;
            if (!obj.TryGetValue(key, out value) || value == null) return fallback;
            if (value is bool) return (bool)value;
            bool parsed;
            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) ? parsed : fallback;
        }

        public static Dictionary<string, object> Sub(Dictionary<string, object> obj, string key)
        {
            if (obj == null) return null;
            object value;
            if (!obj.TryGetValue(key, out value)) return null;
            return value as Dictionary<string, object>;
        }
    }
}
