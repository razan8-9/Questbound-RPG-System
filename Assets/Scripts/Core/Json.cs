using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Questbound.Core
{
    /// <summary>
    /// Minimal JSON value model, writer and parser.
    /// Unity's JsonUtility lives in the engine, which would break the core's
    /// noEngineReferences rule; System.Text.Json is not available in
    /// Unity 2022.3. This small implementation covers exactly what save data
    /// needs (objects, arrays, strings, numbers, booleans, null) and writes
    /// object keys in insertion order, so a save → load → save round-trip is
    /// byte-for-byte stable and unit-testable.
    /// </summary>
    public abstract class JsonValue
    {
        public abstract void WriteTo(StringBuilder builder);
        public string Serialize()
        {
            var builder = new StringBuilder();
            WriteTo(builder);
            return builder.ToString();
        }
    }

    public sealed class JsonObject : JsonValue
    {
        public readonly List<KeyValuePair<string, JsonValue>> Entries =
            new List<KeyValuePair<string, JsonValue>>();

        public JsonObject Set(string key, JsonValue value)
        {
            for (int i = 0; i < Entries.Count; i++)
                if (Entries[i].Key == key) { Entries[i] = new KeyValuePair<string, JsonValue>(key, value); return this; }
            Entries.Add(new KeyValuePair<string, JsonValue>(key, value));
            return this;
        }

        public JsonValue Get(string key)
        {
            foreach (KeyValuePair<string, JsonValue> entry in Entries)
                if (entry.Key == key) return entry.Value;
            return null;
        }

        public string GetString(string key, string fallback = null) =>
            Get(key) is JsonString s ? s.Value : fallback;

        public int GetInt(string key, int fallback = 0) =>
            Get(key) is JsonNumber n ? (int)n.Value : fallback;

        public double GetDouble(string key, double fallback = 0) =>
            Get(key) is JsonNumber n ? n.Value : fallback;

        public JsonArray GetArray(string key) => Get(key) as JsonArray ?? new JsonArray();
        public JsonObject GetObject(string key) => Get(key) as JsonObject ?? new JsonObject();

        public override void WriteTo(StringBuilder builder)
        {
            builder.Append('{');
            for (int i = 0; i < Entries.Count; i++)
            {
                if (i > 0) builder.Append(',');
                JsonString.WriteEscaped(builder, Entries[i].Key);
                builder.Append(':');
                Entries[i].Value.WriteTo(builder);
            }
            builder.Append('}');
        }
    }

    public sealed class JsonArray : JsonValue
    {
        public readonly List<JsonValue> Items = new List<JsonValue>();
        public JsonArray Add(JsonValue value) { Items.Add(value); return this; }

        public override void WriteTo(StringBuilder builder)
        {
            builder.Append('[');
            for (int i = 0; i < Items.Count; i++)
            {
                if (i > 0) builder.Append(',');
                Items[i].WriteTo(builder);
            }
            builder.Append(']');
        }
    }

    public sealed class JsonString : JsonValue
    {
        public string Value { get; }
        public JsonString(string value) { Value = value ?? ""; }

        public override void WriteTo(StringBuilder builder) => WriteEscaped(builder, Value);

        internal static void WriteEscaped(StringBuilder builder, string value)
        {
            builder.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 0x20) builder.Append("\\u").Append(((int)c).ToString("x4"));
                        else builder.Append(c);
                        break;
                }
            }
            builder.Append('"');
        }
    }

    public sealed class JsonNumber : JsonValue
    {
        public double Value { get; }
        public JsonNumber(double value) { Value = value; }

        public override void WriteTo(StringBuilder builder)
        {
            // Whole numbers stay whole ("25", not "25.0") for stable round-trips.
            if (Value == Math.Floor(Value) && Math.Abs(Value) < 1e15)
                builder.Append(((long)Value).ToString(CultureInfo.InvariantCulture));
            else
                builder.Append(Value.ToString("R", CultureInfo.InvariantCulture));
        }
    }

    public sealed class JsonBool : JsonValue
    {
        public bool Value { get; }
        public JsonBool(bool value) { Value = value; }
        public override void WriteTo(StringBuilder builder) => builder.Append(Value ? "true" : "false");
    }

    public sealed class JsonNull : JsonValue
    {
        public static readonly JsonNull Instance = new JsonNull();
        public override void WriteTo(StringBuilder builder) => builder.Append("null");
    }

    public static class JsonParser
    {
        public static JsonValue Parse(string text)
        {
            int pos = 0;
            JsonValue value = ParseValue(text, ref pos);
            SkipWhitespace(text, ref pos);
            if (pos != text.Length) throw new FormatException("Trailing characters at " + pos);
            return value;
        }

        private static void SkipWhitespace(string text, ref int pos)
        {
            while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
        }

        private static JsonValue ParseValue(string text, ref int pos)
        {
            SkipWhitespace(text, ref pos);
            if (pos >= text.Length) throw new FormatException("Unexpected end of JSON");
            char c = text[pos];
            switch (c)
            {
                case '{': return ParseObject(text, ref pos);
                case '[': return ParseArray(text, ref pos);
                case '"': return new JsonString(ParseString(text, ref pos));
                case 't': Expect(text, ref pos, "true"); return new JsonBool(true);
                case 'f': Expect(text, ref pos, "false"); return new JsonBool(false);
                case 'n': Expect(text, ref pos, "null"); return JsonNull.Instance;
                default: return ParseNumber(text, ref pos);
            }
        }

        private static void Expect(string text, ref int pos, string literal)
        {
            if (pos + literal.Length > text.Length ||
                text.Substring(pos, literal.Length) != literal)
                throw new FormatException("Expected '" + literal + "' at " + pos);
            pos += literal.Length;
        }

        private static JsonObject ParseObject(string text, ref int pos)
        {
            var obj = new JsonObject();
            pos++; // {
            SkipWhitespace(text, ref pos);
            if (pos < text.Length && text[pos] == '}') { pos++; return obj; }
            while (true)
            {
                SkipWhitespace(text, ref pos);
                string key = ParseString(text, ref pos);
                SkipWhitespace(text, ref pos);
                if (pos >= text.Length || text[pos] != ':') throw new FormatException("Expected ':' at " + pos);
                pos++;
                obj.Set(key, ParseValue(text, ref pos));
                SkipWhitespace(text, ref pos);
                if (pos < text.Length && text[pos] == ',') { pos++; continue; }
                if (pos < text.Length && text[pos] == '}') { pos++; return obj; }
                throw new FormatException("Expected ',' or '}' at " + pos);
            }
        }

        private static JsonArray ParseArray(string text, ref int pos)
        {
            var array = new JsonArray();
            pos++; // [
            SkipWhitespace(text, ref pos);
            if (pos < text.Length && text[pos] == ']') { pos++; return array; }
            while (true)
            {
                array.Add(ParseValue(text, ref pos));
                SkipWhitespace(text, ref pos);
                if (pos < text.Length && text[pos] == ',') { pos++; continue; }
                if (pos < text.Length && text[pos] == ']') { pos++; return array; }
                throw new FormatException("Expected ',' or ']' at " + pos);
            }
        }

        private static string ParseString(string text, ref int pos)
        {
            if (pos >= text.Length || text[pos] != '"') throw new FormatException("Expected string at " + pos);
            pos++;
            var builder = new StringBuilder();
            while (pos < text.Length)
            {
                char c = text[pos++];
                if (c == '"') return builder.ToString();
                if (c == '\\')
                {
                    if (pos >= text.Length) break;
                    char escape = text[pos++];
                    switch (escape)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'u':
                            if (pos + 4 > text.Length) throw new FormatException("Bad \\u escape");
                            builder.Append((char)int.Parse(text.Substring(pos, 4), NumberStyles.HexNumber));
                            pos += 4;
                            break;
                        default: throw new FormatException("Bad escape \\" + escape);
                    }
                }
                else builder.Append(c);
            }
            throw new FormatException("Unterminated string");
        }

        private static JsonNumber ParseNumber(string text, ref int pos)
        {
            int start = pos;
            while (pos < text.Length && "-+0123456789.eE".IndexOf(text[pos]) >= 0) pos++;
            if (start == pos) throw new FormatException("Expected a value at " + pos);
            return new JsonNumber(double.Parse(
                text.Substring(start, pos - start), CultureInfo.InvariantCulture));
        }
    }
}
