using PaperClaw.Core.Services;

namespace PaperClaw.Core.Tests;

public sealed class CategoryNameSanitizerTests
{
    [Theory]
    [InlineData("Stromrechnung", "stromrechnung")]
    [InlineData("Steuerbescheid", "steuerbescheid")]
    [InlineData("Gehaltsabrechnung 2024", "gehaltsabrechnung-2024")]
    [InlineData("Ärztliche Bescheinigung", "aerztliche-bescheinigung")]
    [InlineData("Versicherung: KFZ", "versicherung-kfz")]
    [InlineData("  Mehrfache   Leerzeichen  ", "mehrfache-leerzeichen")]
    [InlineData("Straße & Verkehr", "strasse-verkehr")]
    [InlineData("Über-/Unterlagen", "ueber-unterlagen")]
    [InlineData("Café-Rechnung", "cafe-rechnung")]
    public void Sanitize_ProducesExpectedSlug(string input, string expected)
    {
        Assert.Equal(expected, CategoryNameSanitizer.Sanitize(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("---")]
    public void Sanitize_FallsBackToUnbekannt_ForEmptyOrPunctuationOnly(string input)
    {
        Assert.Equal("unbekannt", CategoryNameSanitizer.Sanitize(input));
    }
}
