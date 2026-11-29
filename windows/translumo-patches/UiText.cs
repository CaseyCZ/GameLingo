using System.Globalization;
namespace Translumo.GameLingo;
internal static class UiText
{
    internal static string T(string en,string cs)=>CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="cs"?cs:en;
}
