using Clypher.Services;

namespace Clypher.Tests.Services;

// Seule BuildCommandLine est couverte : elle est pure, tout le reste de
// WindowsStartup écrit dans HKCU et le registre de la machine n'est pas
// un banc d'essai.
public class WindowsStartupTests
{
    [Fact]
    public void BuildCommandLine_SansDataDir_EntoureLeCheminDeGuillemets()
    {
        // Act
        var ligne = WindowsStartup.BuildCommandLine(@"C:\app\Clypher.exe", null);

        // Assert — guillemets compris : le chemin peut contenir des espaces
        Assert.Equal("\"C:\\app\\Clypher.exe\"", ligne);
    }

    [Fact]
    public void BuildCommandLine_AvecDataDir_AjouteLArgumentEntreGuillemets()
    {
        // Act
        var ligne = WindowsStartup.BuildCommandLine(@"C:\app\Clypher.exe", @"D:\mes données");

        // Assert — dataDir lui aussi entre guillemets (espaces possibles)
        Assert.Equal("\"C:\\app\\Clypher.exe\" --data-dir \"D:\\mes données\"", ligne);
    }

    [Fact]
    public void BuildCommandLine_AvecDataDirVide_EquivautAAucunDataDir()
    {
        // Act
        var ligne = WindowsStartup.BuildCommandLine(@"C:\app\Clypher.exe", "   ");

        // Assert
        Assert.Equal("\"C:\\app\\Clypher.exe\"", ligne);
    }
}
