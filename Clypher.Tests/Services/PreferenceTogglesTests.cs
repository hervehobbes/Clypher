using System.Reflection;
using Clypher.Models;
using Clypher.Services;
using Moq;

namespace Clypher.Tests.Services;

/// <summary>
/// Bascules des préférences depuis la palette de commandes : six réglés dans
/// settings.json (via le constructeur interne de test d'AppSettingsService, qui
/// n'écrit rien), le démarrage avec Windows par le registre seul (IWindowsStartup).
/// </summary>
public class PreferenceTogglesTests
{
    private static readonly string[] ProprietesSettings =
    [
        nameof(AppSettings.CaptureText),
        nameof(AppSettings.CaptureImages),
        nameof(AppSettings.CaptureFiles),
        nameof(AppSettings.RespectClipboardExclusionFormats),
        nameof(AppSettings.CompactEntryDisplay),
        nameof(AppSettings.ImageHoverPreview),
    ];

    private static bool LirePropriete(AppSettings settings, string nom) =>
        (bool)typeof(AppSettings).GetProperty(nom, BindingFlags.Public | BindingFlags.Instance)!.GetValue(settings)!;

    private static Dictionary<string, bool> LireProprietes(AppSettings settings) =>
        ProprietesSettings.ToDictionary(nom => nom, nom => LirePropriete(settings, nom));

    [Theory]
    [InlineData(PreferenceToggle.CaptureText, nameof(AppSettings.CaptureText))]
    [InlineData(PreferenceToggle.CaptureImages, nameof(AppSettings.CaptureImages))]
    [InlineData(PreferenceToggle.CaptureFiles, nameof(AppSettings.CaptureFiles))]
    [InlineData(PreferenceToggle.RespectClipboardExclusion, nameof(AppSettings.RespectClipboardExclusionFormats))]
    [InlineData(PreferenceToggle.CompactDisplay, nameof(AppSettings.CompactEntryDisplay))]
    [InlineData(PreferenceToggle.ImageHoverPreview, nameof(AppSettings.ImageHoverPreview))]
    public void Toggle_ReglageDeSettingsJson_InverseLaProprieteCorrespondante(PreferenceToggle toggle, string nomPropriete)
    {
        var settings = new AppSettings();
        var startup = new Mock<IWindowsStartup>();
        var sut = new PreferenceToggles(new AppSettingsService(settings), startup.Object);
        var avant = LireProprietes(settings);

        sut.Toggle(toggle);

        Assert.Equal(!avant[nomPropriete], LirePropriete(settings, nomPropriete));
        Assert.Equal(!avant[nomPropriete], sut.IsOn(toggle));
        foreach (var (nom, valeur) in avant)
        {
            if (nom != nomPropriete) Assert.Equal(valeur, LirePropriete(settings, nom));
        }
        startup.VerifyNoOtherCalls();
    }

    [Fact]
    public void Toggle_DemarrageAvecWindows_PasseParLeRegistre()
    {
        var settings = new AppSettings();
        var startup = new Mock<IWindowsStartup>();
        startup.Setup(s => s.IsEnabled()).Returns(false);
        var sut = new PreferenceToggles(new AppSettingsService(settings), startup.Object);
        var avant = LireProprietes(settings);

        sut.Toggle(PreferenceToggle.StartWithWindows);

        startup.Verify(s => s.SetEnabled(true), Times.Once);
        Assert.Equal(avant, LireProprietes(settings));
    }

    [Fact]
    public void IsOn_DemarrageAvecWindows_LitLeRegistre()
    {
        var startup = new Mock<IWindowsStartup>();
        startup.Setup(s => s.IsEnabled()).Returns(true);
        var sut = new PreferenceToggles(new AppSettingsService(new AppSettings()), startup.Object);

        Assert.True(sut.IsOn(PreferenceToggle.StartWithWindows));
    }

    [Fact]
    public void SetTheme_EnregistreLaPreferenceSansToucherAuxBascules()
    {
        var settings = new AppSettings();
        var sut = new PreferenceToggles(new AppSettingsService(settings), new Mock<IWindowsStartup>().Object);
        var avant = LireProprietes(settings);

        sut.SetTheme("Nord");

        Assert.Equal("Nord", settings.ThemePreference);
        Assert.Equal("Nord", sut.ThemePreference);
        Assert.Equal(avant, LireProprietes(settings));
    }

    [Fact]
    public void SetTagSearchMode_EnregistreLeModeSansToucherAuxBascules()
    {
        var settings = new AppSettings();
        var sut = new PreferenceToggles(new AppSettingsService(settings), new Mock<IWindowsStartup>().Object);
        var avant = LireProprietes(settings);

        sut.SetTagSearchMode("Or");

        Assert.Equal("Or", settings.TagSearchMode);
        Assert.Equal("Or", sut.TagSearchMode);
        Assert.Equal(avant, LireProprietes(settings));
    }
}
