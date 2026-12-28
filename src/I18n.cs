// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
namespace OtpBridge
{
internal static class I18n
{
    internal static string T(string de, string en)
    {
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? de : en;
    }
}
}
