using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A small, strict JSON reader for feeds we read but don't control (the NBA scoreboard): objects become
    /// Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;, numbers double, plus string, bool and null. Anything malformed,
    /// too deep or too big gives null, never an exception. No dependencies, so the same code runs in the headless tests.
    /// </summary>
    public static class MiniJson
    {
        public const int MaxChars = 2_000_000, MaxDepth = 48;

        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > MaxChars) return null;
            try
            {
                var reader = new Reader(json);
                reader.SkipSpace();
                var value = reader.ReadValue(0);
                reader.SkipSpace();
                return reader.AtEnd ? value : null;
            }
            catch (FormatException) { return null; }
        }

        public static object Get(object node, string key) =>
            node is Dictionary<string, object> map && map.TryGetValue(key, out var value) ? value : null;

        public static List<object> Array(object node) => node as List<object>;

        /// <summary>The string at <paramref name="key"/> (a number is written out too), or the fallback.</summary>
        public static string Str(object node, string key, string fallback = "")
        {
            switch (Get(node, key))
            {
                case string s: return s;
                case double d: return d.ToString("0.###", CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                default: return fallback;
            }
        }

        public static double Num(object node, string key, double fallback = 0)
        {
            switch (Get(node, key))
            {
                case double d: return d;
                case string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed): return parsed;
                default: return fallback;
            }
        }

        private sealed class Reader
        {
            private readonly string _s; private int _i;
            public Reader(string s) { _s = s; }
            public bool AtEnd => _i >= _s.Length;

            public void SkipSpace() { while (_i < _s.Length && (_s[_i] == ' ' || _s[_i] == '\t' || _s[_i] == '\n' || _s[_i] == '\r')) _i++; }

            private char Peek() { if (_i >= _s.Length) throw new FormatException("end"); return _s[_i]; }
            private void Expect(char c) { if (Peek() != c) throw new FormatException("expected " + c); _i++; }

            public object ReadValue(int depth)
            {
                if (depth > MaxDepth) throw new FormatException("too deep");
                SkipSpace();
                char c = Peek();
                switch (c)
                {
                    case '{': return ReadObject(depth);
                    case '[': return ReadArray(depth);
                    case '"': return ReadString();
                    case 't': Literal("true"); return true;
                    case 'f': Literal("false"); return false;
                    case 'n': Literal("null"); return null;
                    default: return ReadNumber();
                }
            }

            private void Literal(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw new FormatException("bad literal");
                _i += word.Length;
            }

            private object ReadObject(int depth)
            {
                var map = new Dictionary<string, object>();
                Expect('{'); SkipSpace();
                if (Peek() == '}') { _i++; return map; }
                while (true)
                {
                    SkipSpace();
                    string key = ReadString();
                    SkipSpace(); Expect(':');
                    map[key] = ReadValue(depth + 1);
                    SkipSpace();
                    char c = Peek(); _i++;
                    if (c == '}') return map;
                    if (c != ',') throw new FormatException("expected , or }");
                }
            }

            private object ReadArray(int depth)
            {
                var list = new List<object>();
                Expect('['); SkipSpace();
                if (Peek() == ']') { _i++; return list; }
                while (true)
                {
                    list.Add(ReadValue(depth + 1));
                    SkipSpace();
                    char c = Peek(); _i++;
                    if (c == ']') return list;
                    if (c != ',') throw new FormatException("expected , or ]");
                }
            }

            private string ReadString()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (true)
                {
                    char c = Peek(); _i++;
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    char e = Peek(); _i++;
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_i + 4 > _s.Length || !int.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code)) throw new FormatException("bad escape");
                            sb.Append((char)code); _i += 4; break;
                        default: throw new FormatException("bad escape");
                    }
                }
            }

            private object ReadNumber()
            {
                int start = _i;
                while (_i < _s.Length && ("+-0123456789.eE".IndexOf(_s[_i]) >= 0)) _i++;
                if (_i == start || !double.TryParse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) throw new FormatException("bad number");
                return value;
            }
        }
    }
}
