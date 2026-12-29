using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace Optimizer {
    /// <summary>
    /// Translations for compatibility explanations that must remain available even when
    /// the main language JSON is incomplete or a specific key is not present.
    /// </summary>
    internal static class TweakCompatibilityText {
        const string ResourceName = "Optimizer.Resources.i18n.TweakCompatibilityTranslations.json";
        static readonly Lazy<JObject> _translations = new Lazy<JObject>(LoadTranslations, true);

        internal static string Get(LanguageCode language, string key, string fallback)
        {
            if (string.IsNullOrWhiteSpace(key)) return fallback ?? string.Empty;

            JObject root = _translations.Value;
            string languageKey = language.ToString();
            JObject languageTranslations = root[languageKey] as JObject;
            string value = GetValue(languageTranslations, key);
            if (string.IsNullOrWhiteSpace(value)) value = GetValue(root[LanguageCode.EN.ToString()] as JObject, key);
            return string.IsNullOrWhiteSpace(value) ? fallback ?? string.Empty : value;
        }

        static string GetValue(JObject translations, string key)
        {
            if (translations == null) return null;
            JToken token = translations[key];
            return token != null && token.Type == JTokenType.String ? token.Value<string>() : null;
        }

        static JObject LoadTranslations()
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                using (Stream stream = assembly.GetManifestResourceStream(ResourceName))
                {
                    if (stream == null) throw new InvalidOperationException("Embedded compatibility translation resource was not found: " + ResourceName);
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        return JObject.Parse(reader.ReadToEnd());
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("TweakCompatibilityText.LoadTranslations", ex.Message);
                return new JObject();
            }
        }
    }
}
