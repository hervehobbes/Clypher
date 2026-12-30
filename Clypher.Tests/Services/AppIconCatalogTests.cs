using System.Windows;
using Clypher.Models;
using Clypher.Services;
using Clypher.Tests.Themes;

namespace Clypher.Tests.Services;

/// <summary>
/// Le catalogue du sélecteur d'icône de Paramètres → Général : identifiants persistés,
/// repli sur l'icône d'origine, et présence réelle des ressources embarquées (.ico et
/// aperçus 64 px). Les ressources sont déclarées par des globs du .csproj : un fichier
/// renommé ou mal orthographié ne manquerait autrement qu'au chargement de l'application.
/// </summary>
[Collection(WpfApplicationCollection.Name)]
public class AppIconCatalogTests(WpfApplicationFixture wpf)
{
    public static TheoryData<string> Identifiants()
    {
        var data = new TheoryData<string>();
        foreach (var option in AppIconCatalog.Options) data.Add(option.Id);
        return data;
    }

    [Fact]
    public void Options_ProposeQuatreIdentifiantsDistinctsDontLIconeDOrigine()
    {
        var options = AppIconCatalog.Options;

        Assert.Equal(4, options.Count);
        Assert.Equal(4, options.Select(o => o.Id).Distinct().Count());
        Assert.Contains(options, o => o.Id == AppIconCatalog.DefaultId);

        // Le littéral de AppSettings.AppIcon doit désigner l'icône d'origine : Models ne
        // dépend pas de Services, rien d'autre que ce test ne garantit l'égalité.
        Assert.Equal(AppIconCatalog.DefaultId, new AppSettings().AppIcon);
    }

    [Fact]
    public void EstUneOption_IdentifiantInconnuOuNull_EstFaux()
    {
        Assert.False(AppIconCatalog.EstUneOption("Disparue"));
        Assert.False(AppIconCatalog.EstUneOption(null));
        Assert.True(AppIconCatalog.EstUneOption(AppIconCatalog.DefaultId));
    }

    [Fact]
    public void IcoUri_IdentifiantInconnu_RetombeSurLIconeDeLExecutable()
    {
        Assert.Equal(AppIconCatalog.IcoUri(AppIconCatalog.DefaultId), AppIconCatalog.IcoUri("Disparue"));

        var uri = AppIconCatalog.IcoUri(AppIconCatalog.DefaultId);
        Assert.Equal("/Assets/clypher.ico", uri.AbsolutePath);
    }

    /// <summary>
    /// L'URI <c>pack://application:</c> désigne l'assembly d'entrée, qui en test est
    /// l'hôte de test : d'où le passage par « /Clypher;component » pour joindre les
    /// ressources embarquées du projet principal.
    /// </summary>
    [Theory]
    [MemberData(nameof(Identifiants))]
    public void RessourcesEmbarquees_IcoEtApercuExistent(string id)
    {
        var option = AppIconCatalog.Options.Single(o => o.Id == id);

        foreach (var uri in new[] { AppIconCatalog.IcoUri(id), option.Apercu })
        {
            var relatif = new Uri("/Clypher;component" + uri.AbsolutePath, UriKind.Relative);
            wpf.Invoke(() =>
            {
                using var flux = Application.GetResourceStream(relatif)?.Stream;
                Assert.NotNull(flux);
                return true;
            });
        }
    }
}
