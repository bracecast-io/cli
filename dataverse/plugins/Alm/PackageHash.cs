#nullable disable // compiled into the net462 plug-ins and the nullable-enabled CLI alike
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Bracecast.Packaging
{
    /// <summary>
    /// Hashes a template package the same way on every side. The plug-ins (brc_Gallery, brc_Export, brc_Import) and the
    /// bracecast CLI compile this one file, so a version's contentHash can't drift between them. Nothing here touches
    /// Dataverse. The rule is contracts/template-package.schema.json 1.4, versions[].contentHash; 1.6 adds the frame, hashed only when set.
    /// </summary>
    public static class PackageHash
    {
        /// <summary>The version properties whose files are hashed, in order; schema joins them for unbound templates only.</summary>
        public static readonly string[] HashedFiles = { "body", "subject", "layout", "query", "sampleData" };

        /// <summary>The JSON-valued files, hashed in canonical form so the editor's compact text and the CLI's indented file agree.</summary>
        public static readonly string[] JsonFiles = { "layout", "query", "sampleData", "schema" };

        /// <summary>Lowercase hex SHA-256 of the bytes.</summary>
        public static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
            }
        }

        /// <summary>Lowercase hex SHA-256 of the text as UTF-8 with LF line endings: layout.bodyHash's rule.</summary>
        public static string Sha256Text(string text) => Sha256(Encoding.UTF8.GetBytes(Lf(text ?? string.Empty)));

        /// <summary>CRLF and lone CR become LF, as the editor normalises a body before hashing it.</summary>
        public static string Lf(string text) => text?.Replace("\r\n", "\n").Replace('\r', '\n');

        /// <summary>
        /// A version's contentHash from its manifest entry and its files (textOf maps a file path the entry names to its
        /// text, or null). A bound template's schema is regenerated from its query, so it isn't hashed.
        /// </summary>
        public static string ContentHash(JObject version, Func<string, string> textOf, bool bound)
        {
            var sb = new StringBuilder();
            foreach (var name in HashedFiles) AppendFile(sb, name, version, textOf);
            if (!bound) AppendFile(sb, "schema", version, textOf);
            sb.Append((string)version["batchLayout"] ?? string.Empty).Append('\n');
            sb.Append((string)version["labelStock"] ?? string.Empty).Append('\n');
            sb.Append(SourceText(version["locale"] as JObject)).Append('\n');
            sb.Append(SourceText(version["timeZone"] as JObject)).Append('\n');
            sb.Append((string)version["engine"]?["typst"] ?? string.Empty).Append('\n');
            sb.Append((string)version["engine"]?["brc"] ?? string.Empty).Append('\n');
            // 1.6: an email's layout, only when it has one, so every version without one hashes as it did before.
            if ((string)version["frame"] is string frame && frame.Length > 0) sb.Append("frame:").Append(frame).Append('\n');
            return Sha256(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        /// <summary>A manifest source ({kind, value}) as one line: fixed:fr-CA, field:language or caller; empty when absent.</summary>
        public static string SourceText(JObject source) =>
            source == null ? string.Empty : (string)source["kind"] == "caller" ? "caller" : $"{source["kind"]}:{source["value"]}";

        /// <summary>
        /// Canonical JSON, the contentHash rule (contracts/template-package 1.4): no whitespace between tokens, object keys
        /// sorted by UTF-16 code unit at every level (the last of duplicate keys kept), strings escaping only the quote, the
        /// backslash and control characters, numbers and literals exactly as written. Numbers are never reparsed, so no
        /// runtime's number formatting can change the result. Text that isn't strict RFC 8259 JSON comes back as it is.
        /// </summary>
        public static string CanonicalJson(string text) => Write(text, indent: false) ?? text;

        /// <summary>The same canonical JSON indented by two spaces, as the CLI writes it to disk; null when text isn't JSON.</summary>
        public static string IndentedJson(string text) => Write(text, indent: true);

        private static string Write(string text, bool indent)
        {
            if (text == null) return null;
            object value;
            try
            {
                var reader = new StrictReader(text);
                value = reader.ReadDocument();
            }
            catch (FormatException)
            {
                return null;
            }
            var sb = new StringBuilder(text.Length);
            WriteValue(sb, value, indent, 0);
            return sb.ToString();
        }

        private sealed class Number
        {
            public string Text;
        }

        private sealed class Literal
        {
            public string Text;
        }

        private static void WriteValue(StringBuilder sb, object value, bool indent, int depth)
        {
            switch (value)
            {
                case SortedDictionary<string, object> obj:
                    if (obj.Count == 0) { sb.Append("{}"); return; }
                    sb.Append('{');
                    var first = true;
                    foreach (var p in obj)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        NewLine(sb, indent, depth + 1);
                        WriteString(sb, p.Key);
                        sb.Append(indent ? ": " : ":");
                        WriteValue(sb, p.Value, indent, depth + 1);
                    }
                    NewLine(sb, indent, depth);
                    sb.Append('}');
                    return;
                case List<object> list:
                    if (list.Count == 0) { sb.Append("[]"); return; }
                    sb.Append('[');
                    for (var i = 0; i < list.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        NewLine(sb, indent, depth + 1);
                        WriteValue(sb, list[i], indent, depth + 1);
                    }
                    NewLine(sb, indent, depth);
                    sb.Append(']');
                    return;
                case string str:
                    WriteString(sb, str);
                    return;
                case Number n:
                    sb.Append(n.Text);
                    return;
                case Literal l:
                    sb.Append(l.Text);
                    return;
            }
        }

        private static void NewLine(StringBuilder sb, bool indent, int depth)
        {
            if (!indent) return;
            sb.Append('\n').Append(' ', depth * 2);
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (var c in s)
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
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        /// <summary>A strict RFC 8259 reader: no comments, single quotes, trailing commas, NaN or anything after the value.</summary>
        private sealed class StrictReader
        {
            private readonly string _s;
            private int _i;
            private int _depth;

            public StrictReader(string s) { _s = s; }

            public object ReadDocument()
            {
                Skip();
                var value = ReadValue();
                Skip();
                if (_i != _s.Length) throw new FormatException("text after the value");
                return value;
            }

            private void Skip()
            {
                while (_i < _s.Length && (_s[_i] == ' ' || _s[_i] == '\t' || _s[_i] == '\n' || _s[_i] == '\r')) _i++;
            }

            private char Peek() => _i < _s.Length ? _s[_i] : throw new FormatException("unexpected end");

            private void Expect(char c)
            {
                if (Peek() != c) throw new FormatException("expected " + c);
                _i++;
            }

            private object ReadValue()
            {
                switch (Peek())
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': return ReadLiteral("true");
                    case 'f': return ReadLiteral("false");
                    case 'n': return ReadLiteral("null");
                    default: return ReadNumber();
                }
            }

            private object ReadObject()
            {
                if (++_depth > 256) throw new FormatException("too deep");
                Expect('{');
                var obj = new SortedDictionary<string, object>(StringComparer.Ordinal);
                Skip();
                if (Peek() == '}') { _i++; _depth--; return obj; }
                while (true)
                {
                    Skip();
                    var key = ReadString();
                    Skip();
                    Expect(':');
                    Skip();
                    obj[key] = ReadValue(); // the last of duplicate keys wins
                    Skip();
                    if (Peek() == ',') { _i++; continue; }
                    Expect('}');
                    _depth--;
                    return obj;
                }
            }

            private object ReadArray()
            {
                if (++_depth > 256) throw new FormatException("too deep");
                Expect('[');
                var list = new List<object>();
                Skip();
                if (Peek() == ']') { _i++; _depth--; return list; }
                while (true)
                {
                    Skip();
                    list.Add(ReadValue());
                    Skip();
                    if (Peek() == ',') { _i++; continue; }
                    Expect(']');
                    _depth--;
                    return list;
                }
            }

            private string ReadString()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (true)
                {
                    var c = Peek();
                    _i++;
                    if (c == '"') return sb.ToString();
                    if (c < 0x20) throw new FormatException("control character in a string");
                    if (c != '\\') { sb.Append(c); continue; }
                    var e = Peek();
                    _i++;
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
                            if (_i + 4 > _s.Length) throw new FormatException("short \\u escape");
                            int code;
                            if (!int.TryParse(_s.Substring(_i, 4), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out code)) throw new FormatException("bad \\u escape");
                            sb.Append((char)code);
                            _i += 4;
                            break;
                        default: throw new FormatException("bad escape");
                    }
                }
            }

            private object ReadLiteral(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw new FormatException("bad literal");
                _i += word.Length;
                return new Literal { Text = word };
            }

            /// <summary>-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?, kept as written.</summary>
            private object ReadNumber()
            {
                var start = _i;
                if (_i < _s.Length && _s[_i] == '-') _i++;
                if (_i < _s.Length && _s[_i] == '0') _i++;
                else if (_i < _s.Length && _s[_i] >= '1' && _s[_i] <= '9') Digits();
                else throw new FormatException("bad number");
                if (_i < _s.Length && _s[_i] == '.')
                {
                    _i++;
                    if (Digits() == 0) throw new FormatException("bad fraction");
                }
                if (_i < _s.Length && (_s[_i] == 'e' || _s[_i] == 'E'))
                {
                    _i++;
                    if (_i < _s.Length && (_s[_i] == '+' || _s[_i] == '-')) _i++;
                    if (Digits() == 0) throw new FormatException("bad exponent");
                }
                return new Number { Text = _s.Substring(start, _i - start) };
            }

            private int Digits()
            {
                var start = _i;
                while (_i < _s.Length && _s[_i] >= '0' && _s[_i] <= '9') _i++;
                return _i - start;
            }
        }

        private static void AppendFile(StringBuilder sb, string name, JObject version, Func<string, string> textOf)
        {
            var path = version[name] is JValue v && v.Type == JTokenType.String ? (string)v : null;
            var text = Lf(path == null ? null : textOf(path)) ?? string.Empty;
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1); // a byte order mark isn't content
            if (text.Length > 0 && Array.IndexOf(JsonFiles, name) >= 0) text = CanonicalJson(text);
            sb.Append(name).Append('\n').Append(text).Append('\0');
        }
    }
}
