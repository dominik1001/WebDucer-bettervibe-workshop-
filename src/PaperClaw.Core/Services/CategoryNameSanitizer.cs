using System.Globalization;
using System.Text;

namespace PaperClaw.Core.Services;

public static class CategoryNameSanitizer
{
    private const string Fallback = "unbekannt";

    public static string Sanitize(string categoryName)
    {
        if (string.IsNullOrWhiteSpace(categoryName))
        {
            return Fallback;
        }

        var lowered = categoryName.Trim().ToLowerInvariant();
        var expanded = ExpandGermanLetters(lowered);
        var ascii = StripDiacritics(expanded);

        var builder = new StringBuilder(ascii.Length);
        var lastWasDash = false;
        foreach (var ch in ascii)
        {
            if (ch is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                builder.Append(ch);
                lastWasDash = false;
            }
            else if (!lastWasDash && builder.Length > 0)
            {
                builder.Append('-');
                lastWasDash = true;
            }
        }

        if (builder.Length > 0 && builder[^1] == '-')
        {
            builder.Length--;
        }

        return builder.Length == 0 ? Fallback : builder.ToString();
    }

    private static string ExpandGermanLetters(string input)
    {
        var builder = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            switch (ch)
            {
                case 'ä': builder.Append("ae"); break;
                case 'ö': builder.Append("oe"); break;
                case 'ü': builder.Append("ue"); break;
                case 'ß': builder.Append("ss"); break;
                default: builder.Append(ch); break;
            }
        }
        return builder.ToString();
    }

    private static string StripDiacritics(string input)
    {
        var normalized = input.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(ch);
            }
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
