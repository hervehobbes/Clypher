using System.Globalization;

namespace Clypher.Tests.Resources;

// Exception assumée à la règle « aucun test n'asserte un libellé affichable » :
// ici la valeur de ressource EST le contrat — garde de la résolution du satellite
// fr et du repli neutre EN de la clé i18n.
// Culture passée explicitement à ResourceManager : la propriété Culture de la
// classe générée est un état statique, instable en exécution parallèle.
public class StringsTests
{
    [Theory]
    [InlineData("fr", "Raccourcis clavier")]
    [InlineData("en", "Keyboard shortcuts")]
    [InlineData("ja", "Keyboard shortcuts")]
    public void GetString_QuickSearch_Help_Title_ResolvesWithNeutralFallback(string cultureName, string expected)
    {
        var actual = Clypher.Resources.Strings.ResourceManager.GetString(
            "QuickSearch_Help_Title", CultureInfo.GetCultureInfo(cultureName));

        Assert.Equal(expected, actual);
    }
}
