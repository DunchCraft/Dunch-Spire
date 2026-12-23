using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;

namespace Spire.Engine
{
    /// <summary>
    /// Runs, commands and network messages as JSON, exactly: every field, private ones too, in name order, and every map
    /// in its own order. Two copies of a run that are the same give the same text. Reading fills a type named by the
    /// caller, so text from outside can never choose what gets built. Fields marked NonSerialized are left out.
    /// </summary>
    public static class SpireJson
    {
        private const int MaxDepth = 32;

        public static string Write(object value)
        {
            var text = new StringBuilder(4096);
            Write(text, value, value?.GetType(), 0, new Dictionary<Type, FieldInfo[]>());
            return text.ToString();
        }

        /// <summary>Throws FormatException on anything that is not this shape.</summary>
        public static T Read<T>(string text)
        {
            var reader = new Reader(text);
            var value = reader.Value(typeof(T), 0);
            reader.End();
            return (T)value;
        }

        /// <summary>A short fingerprint of a whole run (FNV-1a over its text), for checking that two copies agree.</summary>
        public static string Fingerprint(SpireState st)
        {
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                foreach (char c in Write(st)) { hash ^= c; hash *= 1099511628211UL; }
                return hash.ToString("x16", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>known: what has been looked up already in this one pass (nothing is kept between passes).</summary>
        private static FieldInfo[] Fields(Type type, Dictionary<Type, FieldInfo[]> known)
        {
            if (known.TryGetValue(type, out var found)) return found;
            var list = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.IsNotSerialized) list.Add(f);
            list.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return known[type] = list.ToArray();
        }

        private static void Write(StringBuilder o, object value, Type declared, int depth, Dictionary<Type, FieldInfo[]> known)
        {
            if (depth > MaxDepth) throw new InvalidOperationException("SpireJson: nested too deep, or in a loop.");
            if (value == null) { o.Append("null"); return; }
            var type = value.GetType();
            var wanted = Nullable.GetUnderlyingType(declared) ?? declared;
            if (type != wanted) throw new InvalidOperationException($"SpireJson: a {type.Name} where a {wanted.Name} is declared cannot be read back.");

            switch (value)
            {
                case bool b: o.Append(b ? "true" : "false"); return;
                case string s: Text(o, s); return;
                case int i: o.Append(i.ToString(CultureInfo.InvariantCulture)); return;
                case uint u: o.Append(u.ToString(CultureInfo.InvariantCulture)); return;
                case long l: o.Append(l.ToString(CultureInfo.InvariantCulture)); return;
                case double d: o.Append(d.ToString("R", CultureInfo.InvariantCulture)); return;
                case float f: o.Append(f.ToString("R", CultureInfo.InvariantCulture)); return;
            }
            if (type.IsEnum) { Text(o, value.ToString()); return; }

            if (value is IOrderedMap map)
            {
                o.Append('{');
                for (int i = 0; i < map.Count; i++)
                {
                    if (i > 0) o.Append(',');
                    Text(o, map.KeyAt(i));
                    o.Append(':');
                    Write(o, map.ValueObject(i), map.ValueType, depth + 1, known);
                }
                o.Append('}');
                return;
            }
            if (value is HashSet<string> set) // a set has no order of its own
            {
                var sorted = new List<string>(set);
                sorted.Sort(StringComparer.Ordinal);
                Write(o, sorted, typeof(List<string>), depth, known);
                return;
            }
            if (value is IList list)
            {
                var item = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
                o.Append('[');
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) o.Append(',');
                    Write(o, list[i], item, depth + 1, known);
                }
                o.Append(']');
                return;
            }
            if (type.Namespace == null || !type.Namespace.StartsWith("Spire", StringComparison.Ordinal))
                throw new InvalidOperationException("SpireJson: no format for " + type.Name);

            o.Append('{');
            bool first = true;
            foreach (var field in Fields(type, known))
            {
                if (!first) o.Append(',');
                first = false;
                Text(o, field.Name);
                o.Append(':');
                Write(o, field.GetValue(value), field.FieldType, depth + 1, known);
            }
            o.Append('}');
        }

        private static void Text(StringBuilder o, string s)
        {
            o.Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') o.Append('\\').Append(c);
                else if (c == '\n') o.Append("\\n");
                else if (c < ' ') o.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else o.Append(c);
            }
            o.Append('"');
        }

        private struct Reader
        {
            private readonly string _text;
            private readonly Dictionary<Type, FieldInfo[]> _known;
            private int _at;

            public Reader(string text) { _text = text ?? ""; _known = new Dictionary<Type, FieldInfo[]>(); _at = 0; }

            private static FormatException Bad(string what) => new FormatException("SpireJson: " + what);

            private char Peek()
            {
                while (_at < _text.Length && _text[_at] <= ' ') _at++;
                return _at < _text.Length ? _text[_at] : '\0';
            }

            private bool Take(char c)
            {
                if (Peek() != c) return false;
                _at++;
                return true;
            }

            private void Need(char c)
            {
                if (!Take(c)) throw Bad($"'{c}' expected at {_at}");
            }

            public void End()
            {
                if (Peek() != '\0') throw Bad("text after the value");
            }

            private string Word()
            {
                Peek();
                int from = _at;
                while (_at < _text.Length && (char.IsLetterOrDigit(_text[_at]) || _text[_at] == '-' || _text[_at] == '+' || _text[_at] == '.')) _at++;
                if (from == _at) throw Bad("a value expected at " + from);
                return _text.Substring(from, _at - from);
            }

            private string String()
            {
                Need('"');
                var o = new StringBuilder();
                while (true)
                {
                    if (_at >= _text.Length) throw Bad("unfinished text");
                    char c = _text[_at++];
                    if (c == '"') return o.ToString();
                    if (c != '\\') { o.Append(c); continue; }
                    if (_at >= _text.Length) throw Bad("unfinished text");
                    char e = _text[_at++];
                    if (e == 'n') o.Append('\n');
                    else if (e == 'u')
                    {
                        if (_at + 4 > _text.Length) throw Bad("unfinished text");
                        o.Append((char)int.Parse(_text.Substring(_at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        _at += 4;
                    }
                    else o.Append(e);
                }
            }

            public object Value(Type type, int depth)
            {
                if (depth > MaxDepth) throw Bad("nested too deep");
                var inner = Nullable.GetUnderlyingType(type);
                if (Peek() == 'n')
                {
                    if (Word() != "null" || (type.IsValueType && inner == null)) throw Bad("a value expected");
                    return null;
                }
                if (inner != null) type = inner;

                if (type == typeof(string)) return String();
                if (type.IsEnum)
                {
                    var name = String();
                    if (name.Length == 0 || !char.IsLetter(name[0]) || !Enum.IsDefined(type, name)) throw Bad($"no {type.Name} called {name}");
                    return Enum.Parse(type, name);
                }
                if (type == typeof(bool)) { var w = Word(); return w == "true" ? true : w == "false" ? (object)false : throw Bad("true or false expected"); }
                if (type == typeof(int)) return int.Parse(Word(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                if (type == typeof(uint)) return uint.Parse(Word(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                if (type == typeof(long)) return long.Parse(Word(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                if (type == typeof(double)) return double.Parse(Word(), NumberStyles.Float, CultureInfo.InvariantCulture);
                if (type == typeof(float)) return float.Parse(Word(), NumberStyles.Float, CultureInfo.InvariantCulture);

                if (type.IsArray || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)))
                {
                    var item = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
                    var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(item));
                    Need('[');
                    if (!Take(']'))
                    {
                        do list.Add(Value(item, depth + 1)); while (Take(','));
                        Need(']');
                    }
                    if (!type.IsArray) return list;
                    var array = Array.CreateInstance(item, list.Count);
                    list.CopyTo(array, 0);
                    return array;
                }
                if (type == typeof(HashSet<string>))
                {
                    var set = new HashSet<string>();
                    foreach (var s in (List<string>)Value(typeof(List<string>), depth)) set.Add(s);
                    return set;
                }
                if (typeof(IOrderedMap).IsAssignableFrom(type))
                {
                    var map = (IOrderedMap)Activator.CreateInstance(type);
                    Need('{');
                    if (!Take('}'))
                    {
                        do
                        {
                            var key = String();
                            Need(':');
                            map.PutObject(key, Value(map.ValueType, depth + 1));
                        } while (Take(','));
                        Need('}');
                    }
                    return map;
                }
                if (type.Namespace == null || !type.Namespace.StartsWith("Spire", StringComparison.Ordinal) || type.IsAbstract) throw Bad("no format for " + type.Name);

                bool plain = type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null) != null;
                var made = plain ? Activator.CreateInstance(type, true) : FormatterServices.GetUninitializedObject(type);
                var fields = Fields(type, _known);
                var seen = 0;
                Need('{');
                if (!Take('}'))
                {
                    do
                    {
                        var name = String();
                        Need(':');
                        var field = Array.Find(fields, f => f.Name == name) ?? throw Bad($"{type.Name} has no {name}");
                        field.SetValue(made, Value(field.FieldType, depth + 1));
                        seen++;
                    } while (Take(','));
                    Need('}');
                }
                if (!plain && seen != fields.Length) throw Bad($"{type.Name} is incomplete"); // it has no defaults of its own to fall back on
                return made;
            }
        }
    }
}
