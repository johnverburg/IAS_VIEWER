using System;
using System.Collections.Generic;
using System.Globalization;

namespace JohnnyBravo.IasViewer.Core
{
    /// <summary>Dutch, English and German UI text (same set as the other Johnny Bravo apps).</summary>
    public static partial class I18n
    {
        public static string Lang = "nl";
        public static event Action Changed;

        public static void Set(string lang)
        {
            Lang = (lang == "en" || lang == "de") ? lang : "nl";
            Changed?.Invoke();
        }

        public static string DefaultLang()
        {
            var two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return two == "en" || two == "de" || two == "nl" ? two : "en";
        }

        public static bool Has(string key) => Tables["en"].ContainsKey(key);

        public static string T(string key)
        {
            Dictionary<string, string> t; string s;
            if (Tables.TryGetValue(Lang, out t) && t.TryGetValue(key, out s)) return s;
            if (Tables["en"].TryGetValue(key, out s)) return s;
            return key;
        }

        public static string F(string key, params object[] args) => string.Format(T(key), args);

        static readonly Dictionary<string, Dictionary<string, string>> Tables = new Dictionary<string, Dictionary<string, string>>
        {
            ["nl"] = Nl(), ["en"] = En(), ["de"] = De(),
        };
    }
}
