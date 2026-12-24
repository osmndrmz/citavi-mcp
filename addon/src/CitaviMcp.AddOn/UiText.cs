using System.Globalization;

namespace CitaviMcp.AddOn
{
    /// <summary>Turkish or English text for the search screen. Citavi itself has no Turkish interface, so Windows decides.</summary>
    internal static class UiText
    {
        private static readonly bool Turkish = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "tr"
                                               || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";

        public static string T(string english, string turkish) => Turkish ? turkish : english;
    }
}
