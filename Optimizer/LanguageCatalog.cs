using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;

namespace Optimizer {
    internal sealed class LanguageOption {
        internal LanguageCode Code { get; private set; }
        internal string NativeName { get; private set; }
        internal string EnglishName { get; private set; }
        internal Image Flag { get; private set; }

        internal LanguageOption(LanguageCode code, string nativeName, string englishName, Image flag)
        {
            Code = code;
            NativeName = nativeName;
            EnglishName = englishName;
            Flag = flag;
        }

        internal bool Matches(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;

            return NativeName.IndexOf(query, System.StringComparison.CurrentCultureIgnoreCase) >= 0
                || EnglishName.IndexOf(query, System.StringComparison.CurrentCultureIgnoreCase) >= 0
                || Code.ToString().IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    internal static class LanguageCatalog {
        static readonly ReadOnlyCollection<LanguageOption> _all = new List<LanguageOption>
        {
            // Keep English first as the predictable fallback, then list the remaining languages alphabetically.
            new LanguageOption(LanguageCode.EN, Constants.ENGLISH, "English", Properties.Resources.united_kingdom),
            new LanguageOption(LanguageCode.AR, Constants.ARABIC, "Arabic", Properties.Resources.egypt),
            new LanguageOption(LanguageCode.BS, Constants.BOSNIAN, "Bosnian", Properties.Resources.bosnia),
            new LanguageOption(LanguageCode.BG, Constants.BULGARIAN, "Bulgarian", Properties.Resources.bulgaria),
            new LanguageOption(LanguageCode.CN, Constants.CHINESE, "Chinese (Simplified)", Properties.Resources.china),
            new LanguageOption(LanguageCode.TW, Constants.TAIWANESE, "Chinese (Traditional)", Properties.Resources.taiwan),
            new LanguageOption(LanguageCode.HR, Constants.CROATIAN, "Croatian", Properties.Resources.croatia),
            new LanguageOption(LanguageCode.CZ, Constants.CZECH, "Czech", Properties.Resources.czech),
            new LanguageOption(LanguageCode.NL, Constants.DUTCH, "Dutch", Properties.Resources.dutch),
            new LanguageOption(LanguageCode.FR, Constants.FRENCH, "French", Properties.Resources.france),
            new LanguageOption(LanguageCode.DE, Constants.GERMAN, "German", Properties.Resources.germany),
            new LanguageOption(LanguageCode.EL, Constants.HELLENIC, "Greek", Properties.Resources.greece),
            new LanguageOption(LanguageCode.HU, Constants.HUNGARIAN, "Hungarian", Properties.Resources.hungary),
            new LanguageOption(LanguageCode.ID, Constants.INDONESIAN, "Indonesian", Properties.Resources.indonesia),
            new LanguageOption(LanguageCode.IT, Constants.ITALIAN, "Italian", Properties.Resources.italy),
            new LanguageOption(LanguageCode.JA, Constants.JAPANESE, "Japanese", Properties.Resources.japan),
            new LanguageOption(LanguageCode.KO, Constants.KOREAN, "Korean", Properties.Resources.korea),
            new LanguageOption(LanguageCode.KU, Constants.KURDISH, "Kurdish", Properties.Resources.kurdish),
            new LanguageOption(LanguageCode.NE, Constants.NEPALI, "Nepali", Properties.Resources.nepal),
            new LanguageOption(LanguageCode.FA, Constants.PERSIAN, "Persian", Properties.Resources.iran),
            new LanguageOption(LanguageCode.PL, Constants.POLISH, "Polish", Properties.Resources.poland),
            new LanguageOption(LanguageCode.PT, Constants.PORTUGUESE, "Portuguese", Properties.Resources.brazil),
            new LanguageOption(LanguageCode.RO, Constants.ROMANIAN, "Romanian", Properties.Resources.romania),
            new LanguageOption(LanguageCode.RU, Constants.RUSSIAN, "Russian", Properties.Resources.russia),
            new LanguageOption(LanguageCode.SR, Constants.SERBIAN, "Serbian", Properties.Resources.serbia),
            new LanguageOption(LanguageCode.SL, Constants.SLOVENIAN, "Slovenian", Properties.Resources.slovenia),
            new LanguageOption(LanguageCode.ES, Constants.SPANISH, "Spanish", Properties.Resources.spain),
            new LanguageOption(LanguageCode.TR, Constants.TURKISH, "Turkish", Properties.Resources.turkey),
            new LanguageOption(LanguageCode.UA, Constants.UKRAINIAN, "Ukrainian", Properties.Resources.ukraine),
            new LanguageOption(LanguageCode.UR, Constants.URDU, "Urdu", Properties.Resources.pakistan),
            new LanguageOption(LanguageCode.VN, Constants.VIETNAMESE, "Vietnamese", Properties.Resources.vietnam)
        }.AsReadOnly();

        static readonly Dictionary<LanguageCode, LanguageOption> _byCode = CreateIndex();

        internal static IList<LanguageOption> All { get { return _all; } }

        internal static LanguageOption Get(LanguageCode code)
        {
            LanguageOption option;
            return _byCode.TryGetValue(code, out option) ? option : _all[0];
        }

        static Dictionary<LanguageCode, LanguageOption> CreateIndex()
        {
            Dictionary<LanguageCode, LanguageOption> result = new Dictionary<LanguageCode, LanguageOption>(_all.Count);
            foreach (LanguageOption option in _all) result.Add(option.Code, option);
            return result;
        }
    }
}
