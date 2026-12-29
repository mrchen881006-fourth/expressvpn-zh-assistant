using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace HanhuaInstaller
{
    /// <summary>
    /// Tiny JSON facade: JavaScriptSerializer (part of .NET Framework 4.8, no extra
    /// dependency) for parsing, and a deterministic pretty-printer for the state,
    /// baseline manifest and CLI result files.
    /// </summary>
    internal static class Json
    {
        public static object Parse(string text)
        {
            if (text == null) throw new FormatException("JSON 文本为空。");
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            serializer.RecursionLimit = 200;
            return serializer.DeserializeObject(text);
        }

        public static Dictionary<string, object> ParseObject(string text)
        {
            Dictionary<string, object> obj = Parse(text) as Dictionary<string, object>;
            if (obj == null) throw new FormatException("JSON 顶层不是对象。");
            return obj;
        }

        public static Dictionary<string, object> AsObject(object value)
        {
            return value as Dictionary<string, object>;
        }

        public static List<object> AsList(object value)
        {
            return value as List<object>;
        }

        public static object Get(object obj, string key)
        {
            Dictionary<string, object> dict = obj as Dictionary<string, object>;
            if (dict == null) return null;
            object value;
            return dict.TryGetValue(key, out value) ? value : null;
        }

        public static object Get(object obj, string key, object fallback)
        {
            object value = Get(obj, key);
            return value ?? fallback;
        }

        public static string GetString(object obj, string key, string fallback)
        {
            object value = Get(obj, key);
            if (value == null) return fallback;
            return value as string ?? Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public static bool GetBool(object obj, string key, bool fallback)
        {
            object value = Get(obj, key);
            if (value is bool) return (bool)value;
            bool parsed;
            if (value != null && bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed)) return parsed;
            return fallback;
        }

        public static string Pretty(object value)
        {
            StringBuilder sb = new StringBuilder();
            WritePretty(sb, value, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        private static void WritePretty(StringBuilder sb, object value, int indent)
        {
            if (value == null) { sb.Append("null"); return; }
            string text = value as string;
            if (text != null) { sb.Append(EscapeString(text)); return; }
            if (value is bool) { sb.Append(((bool)value) ? "true" : "false"); return; }

            IDictionary<string, object> dict = value as IDictionary<string, object>;
            if (dict != null)
            {
                if (dict.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\n");
                int i = 0;
                foreach (KeyValuePair<string, object> pair in dict)
                {
                    sb.Append(' ', indent + 2);
                    sb.Append(EscapeString(pair.Key));
                    sb.Append(": ");
                    WritePretty(sb, pair.Value, indent + 2);
                    i++;
                    if (i < dict.Count) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', indent);
                sb.Append('}');
                return;
            }

            IEnumerable enumerable = value as IEnumerable;
            if (enumerable != null)
            {
                List<object> items = new List<object>();
                foreach (object item in enumerable) items.Add(item);
                if (items.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\n");
                for (int i = 0; i < items.Count; i++)
                {
                    sb.Append(' ', indent + 2);
                    WritePretty(sb, items[i], indent + 2);
                    if (i < items.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', indent);
                sb.Append(']');
                return;
            }

            if (value is double || value is float)
            {
                double d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) { sb.Append("null"); return; }
                sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (value is int || value is long || value is short || value is byte || value is uint || value is ulong
                || value is decimal || value is sbyte || value is ushort)
            {
                sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }
            sb.Append(EscapeString(Convert.ToString(value, CultureInfo.InvariantCulture)));
        }

        public static string EscapeString(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
