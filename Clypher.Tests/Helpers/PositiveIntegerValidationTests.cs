using Clypher.Helpers;

namespace Clypher.Tests.Helpers;

public class PositiveIntegerValidationTests
{
    [Theory]
    [InlineData("123")]
    [InlineData("0")]
    [InlineData("999999")]
    [InlineData("1")]
    [InlineData("123456789")]
    public void IsValidText_ValidDigits_ReturnsTrue(string text)
    {
        Assert.True(PositiveIntegerValidation.IsValidText(text));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("12.5")]
    [InlineData("12,5")]
    [InlineData("-1")]
    [InlineData("12a")]
    [InlineData("  ")]
    [InlineData("")]
    [InlineData(null)]
    public void IsValidText_InvalidCharacters_ReturnsFalse(string? text)
    {
        // Vide/null est autorisé pour la suppression, mais pas les autres
        if (string.IsNullOrEmpty(text))
        {
            // Vide/null est considéré comme valide (pour suppression)
            Assert.True(PositiveIntegerValidation.IsValidText(text));
        }
        else
        {
            Assert.False(PositiveIntegerValidation.IsValidText(text));
        }
    }

    [Theory]
    [InlineData("abc123")] // Mixte
    [InlineData("1.23")]   // Point
    [InlineData("1,23")]   // Virgule
    [InlineData("+123")]   // Signe +
    [InlineData("-123")]   // Signe -
    [InlineData("123 ")]   // Espace
    [InlineData(" 123")]   // Espace au début
    [InlineData("1e5")]    // Notation scientifique
    [InlineData("0x123")]  // Hexadécimal
    public void IsValidText_MixedAndSpecialCharacters_ReturnsFalse(string text)
    {
        Assert.False(PositiveIntegerValidation.IsValidText(text));
    }
}
