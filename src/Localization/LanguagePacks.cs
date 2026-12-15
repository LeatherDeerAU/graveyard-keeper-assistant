using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace KeeperAssistantMod.Localization
{
    public static partial class ModText
    {
        static readonly Dictionary<string, Dictionary<string, string>> catalogs =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> qualitySuffixes = new HashSet<string>(StringComparer.Ordinal);
        internal static IEnumerable<string> QualitySuffixes { get { return qualitySuffixes; } }
        static void ResetQualitySuffixes()
        {
            qualitySuffixes.Clear();
            qualitySuffixes.Add(" · " + English["item.anyQuality"]);
            qualitySuffixes.Add(" · " + Russian["item.anyQuality"]);
        }

        static readonly Regex localeName = new Regex(@"^[a-zA-Z]{2,3}(-[a-zA-Z0-9]{2,8})*$");
        static readonly Regex formatToken = new Regex(@"\{\{|\}\}|\{([0-9]+)\}|[{}]");

        internal static SortedDictionary<string, string> EnglishTemplate()
        {
            return new SortedDictionary<string, string>(English, StringComparer.Ordinal);
        }

        static HashSet<string> Arguments(string value)
        {
            var args = new HashSet<string>();
            foreach (Match token in formatToken.Matches(value))
            {
                if (token.Length == 1) throw new FormatException("Unpaired brace");
                if (token.Groups[1].Success) args.Add(token.Groups[1].Value);
            }
            return args;
        }

        internal static Dictionary<string, string> ReadPack(string file, Action<string> warn)
        {
            var rows = new Dictionary<string, string>();
            var seen = new HashSet<string>();
            using (var stream = File.OpenText(file))
            using (var json = new JsonTextReader(stream))
            {
                json.DateParseHandling = DateParseHandling.None;
                if (!json.Read() || json.TokenType != JsonToken.StartObject) throw new FormatException("Expected a JSON object");
                while (json.Read() && json.TokenType == JsonToken.PropertyName)
                {
                    string key = (string)json.Value;
                    if (!seen.Add(key)) throw new FormatException("Duplicate key: " + key);
                    if (!json.Read() || json.TokenType != JsonToken.String || string.IsNullOrWhiteSpace((string)json.Value))
                        throw new FormatException("Expected nonempty text: " + key);
                    if (!English.ContainsKey(key))
                    {
                        if (warn != null) warn("Language pack " + Path.GetFileName(file) + ": skipping unknown key " + key);
                        continue;
                    }
                    string value = (string)json.Value;
                    try
                    {
                        if (!Arguments(English[key]).SetEquals(Arguments(value))) throw new FormatException("Placeholders differ");
                    }
                    catch (FormatException e) { throw new FormatException(key + ": " + e.Message, e); }
                    rows.Add(key, value);
                }
                if (json.TokenType != JsonToken.EndObject || json.Read()) throw new FormatException("Unexpected end or trailing content");
            }
            return rows;
        }

        internal static void LoadPacks(string directory, Action<string> log)
        {
            var packs = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            catalogs.Clear();
            ResetQualitySuffixes();
            if (!Directory.Exists(directory)) return;
            try
            {
                foreach (string file in Directory.GetFiles(directory, "*.json"))
                {
                    string code = Path.GetFileNameWithoutExtension(file).Replace('_', '-');
                    try
                    {
                        if (!localeName.IsMatch(code)) throw new FormatException("Invalid language code");
                        packs.Add(code, ReadPack(file, log));
                    }
                    catch (Exception e) { log("Language pack " + Path.GetFileName(file) + ": " + e.Message); }
                }
            }
            catch (IOException e) { log("Language directory: " + e.Message); }
            catch (UnauthorizedAccessException e) { log("Language directory: " + e.Message); }
            // Sorting guarantees that the base language is available before its regional variants.
            foreach (var pack in packs)
            {
                var merged = new Dictionary<string, string>(Catalog(pack.Key));
                foreach (var row in pack.Value) merged[row.Key] = row.Value;
                catalogs.Add(pack.Key, merged);
                qualitySuffixes.Add(" · " + merged["item.anyQuality"]);
            }
        }

        static Dictionary<string, string> Catalog(string language)
        {
            if (string.IsNullOrEmpty(language)) return English;
            Dictionary<string, string> result;
            string code = language.IndexOf('_') < 0 ? language : language.Replace('_', '-');
            // Pack names are short. A malformed locale must not recurse through thousands of segments.
            if (code.Length > 128) return IsRussian(code) ? Russian : English;
            while (!catalogs.TryGetValue(code, out result))
            {
                int split = code.LastIndexOf('-');
                if (split <= 0) break;
                code = code.Substring(0, split);
            }
            if (result != null) return result;
            return IsRussian(code) ? Russian : English;
        }

        internal static bool HasPack(string language)
        {
            var catalog = Catalog(language);
            return catalog != English && catalog != Russian;
        }
    }
}
