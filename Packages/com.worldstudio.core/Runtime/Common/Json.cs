using System;
using System.Globalization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace WorldStudio.Core
{
    /// <summary>The single JSON configuration of the studio: snake_case, no nulls, compact numeric arrays, invariant culture.</summary>
    public static class Json
    {
        private static JsonSerializerSettings Make(bool strict)
        {
            var s = new JsonSerializerSettings
            {
                ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy { ProcessDictionaryKeys = false } },
                NullValueHandling = NullValueHandling.Ignore,
                Formatting = Formatting.Indented,
                Culture = CultureInfo.InvariantCulture,
                DateParseHandling = DateParseHandling.None,
                MissingMemberHandling = strict ? MissingMemberHandling.Error : MissingMemberHandling.Ignore,
                ObjectCreationHandling = ObjectCreationHandling.Replace
            };
            s.Converters.Add(new CompactArrayConverter());
            s.Converters.Add(new DoubleConverter());
            s.Converters.Add(new Vec3Converter());
            s.Converters.Add(new RectIConverter());
            s.Converters.Add(new StringEnumConverter(new SnakeCaseNamingStrategy()));
            return s;
        }

        public static readonly JsonSerializerSettings Settings = Make(false);
        public static readonly JsonSerializerSettings Strict = Make(true);

        public static string Write(object o) { return JsonConvert.SerializeObject(o, Settings).Replace("\r\n", "\n"); }
        public static string WriteCompact(object o) { return JsonConvert.SerializeObject(o, Formatting.None, Settings); }
        public static T Read<T>(string json) { return JsonConvert.DeserializeObject<T>(json, Settings); }
        /// <summary>Rejects unknown members. Used for human or agent written input so that typos are not silently ignored.</summary>
        public static T ReadStrict<T>(string json) { return JsonConvert.DeserializeObject<T>(json, Strict); }
        public static JObject Parse(string json)
        {
            using (var r = new JsonTextReader(new System.IO.StringReader(json)) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(r);
        }
    }

    internal sealed class CompactArrayConverter : JsonConverter
    {
        public override bool CanConvert(Type t) { return t == typeof(int[]) || t == typeof(double[]); }
        public override object ReadJson(JsonReader reader, Type t, object existing, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null) return null;
            if (t == typeof(int[]))
            {
                var l = new System.Collections.Generic.List<int>();
                while (reader.Read() && reader.TokenType != JsonToken.EndArray) l.Add(Convert.ToInt32(reader.Value, CultureInfo.InvariantCulture));
                return l.ToArray();
            }
            var d = new System.Collections.Generic.List<double>();
            while (reader.Read() && reader.TokenType != JsonToken.EndArray) d.Add(Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture));
            return d.ToArray();
        }
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            var sb = new StringBuilder("[");
            if (value is int[] ints)
                for (int i = 0; i < ints.Length; i++) { if (i > 0) sb.Append(','); sb.Append(ints[i].ToString(CultureInfo.InvariantCulture)); }
            else
            {
                var ds = (double[])value;
                for (int i = 0; i < ds.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Fmt.D(ds[i])); }
            }
            writer.WriteRawValue(sb.Append(']').ToString());
        }
    }

    public static class Fmt
    {
        /// <summary>
        /// At most 6 decimals, formatted through scaled integers. double.ToString differs between Mono and CoreCLR even for
        /// rounded values, integer formatting does not.
        /// </summary>
        public static string D(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) throw new JsonSerializationException("NaN or infinity cannot be stored in studio JSON.");
            bool neg = v < 0; double a = Math.Abs(v);
            if (a >= 9e11) return v.ToString("R", CultureInfo.InvariantCulture);
            long n = (long)Math.Floor(a * 1000000.0 + 0.5);
            if (n == 0) return "0";
            long whole = n / 1000000, frac = n % 1000000;
            string s = (neg ? "-" : "") + whole.ToString(CultureInfo.InvariantCulture);
            return frac == 0 ? s : s + "." + frac.ToString("000000", CultureInfo.InvariantCulture).TrimEnd('0');
        }
    }

    internal sealed class DoubleConverter : JsonConverter<double>
    {
        public override double ReadJson(JsonReader reader, Type t, double existing, bool has, JsonSerializer s)
        {
            if (reader.TokenType != JsonToken.Float && reader.TokenType != JsonToken.Integer)
                throw new JsonSerializationException("Expected a number at '" + reader.Path + "' but found " + reader.TokenType + ".");
            return Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture);
        }
        public override void WriteJson(JsonWriter w, double v, JsonSerializer s) { w.WriteRawValue(Fmt.D(v)); }
    }

    internal sealed class Vec3Converter : JsonConverter
    {
        // JsonConverter<Vec3> would not be asked for Vec3?, so optional positions could be written but not read back
        public override bool CanConvert(Type t) { return t == typeof(Vec3) || t == typeof(Vec3?); }
        public override object ReadJson(JsonReader reader, Type t, object existing, JsonSerializer s)
        {
            if (reader.TokenType == JsonToken.Null) return t == typeof(Vec3?) ? (object)null : default(Vec3);
            var a = JArray.Load(reader);
            return new Vec3((double)a[0], (double)a[1], (double)a[2]);
        }
        public override void WriteJson(JsonWriter w, object o, JsonSerializer s) { var v = (Vec3)o; w.WriteRawValue("[" + Fmt.D(v.X) + "," + Fmt.D(v.Y) + "," + Fmt.D(v.Z) + "]"); }
    }

    internal sealed class RectIConverter : JsonConverter<RectI>
    {
        public override RectI ReadJson(JsonReader reader, Type t, RectI existing, bool has, JsonSerializer s)
        {
            var a = JArray.Load(reader);
            return new RectI((int)a[0], (int)a[1], (int)a[2], (int)a[3]);
        }
        public override void WriteJson(JsonWriter w, RectI v, JsonSerializer s) { w.WriteRawValue("[" + v.X + "," + v.Y + "," + v.W + "," + v.H + "]"); }
    }
}
