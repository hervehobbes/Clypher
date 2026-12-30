using System.Diagnostics;
using System.IO;
using Clypher.Data;
using Clypher.Interop;
using Clypher.Data.Repositories;
using Clypher.Models;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;

namespace Clypher.UiTests;

public sealed class ClypherUiFixture : IAsyncLifetime
{
    private static readonly uint ActivationMessageId = NativeMethods.RegisterWindowMessage("Clypher_ShowQuickSearch");

    private string _tempDataDir = string.Empty;
    private Process? _process;
    private UIA3Automation? _automation;
    private FlaUI.Core.Application? _app;

    public Window MainWindow { get; private set; } = null!;
    public List<ClipboardEntry> SeededEntries { get; } = [];
    public UIA3Automation Automation => _automation ?? throw new InvalidOperationException("Automation non initialisé.");

    public async Task InitializeAsync()
    {
        _tempDataDir = Path.Combine(Path.GetTempPath(), $"clypher-uitest-{Guid.NewGuid()}");
        Directory.CreateDirectory(_tempDataDir);
        Environment.SetEnvironmentVariable("CLYPHER_DATA_DIR", _tempDataDir);

        var connectionFactory = new DbConnectionFactory();
        using (var connection = connectionFactory.CreateOpenConnection())
        {
            MigrationRunner.RunMigrations(connection);
        }

        var repository = new ClipboardRepository(connectionFactory);
        var baseTime = DateTime.Now.AddMinutes(-10);
        for (var i = 1; i <= 5; i++)
        {
            var entry = new ClipboardEntry
            {
                Content = $"uitest-{i}",
                ContentType = ContentType.Text,
                SourceApp = "Clypher.UiTests",
                CapturedAt = baseTime.AddSeconds(i),
            };
            await repository.AddAsync(entry);
            SeededEntries.Add(entry);
        }
        // Affichage trié is_pinned DESC, captured_at DESC : le plus récent (uitest-5) en premier.
        SeededEntries.Reverse();

        var psi = new ProcessStartInfo
        {
            FileName = FindClypherExePath(),
            UseShellExecute = false,
        };
        psi.EnvironmentVariables["CLYPHER_DATA_DIR"] = _tempDataDir;
        _process = Process.Start(psi) ?? throw new InvalidOperationException("Impossible de lancer Clypher.exe");

        var listenerHandle = await WaitForListenerWindowAsync(TimeSpan.FromSeconds(15));

        _automation = new UIA3Automation();
        _app = FlaUI.Core.Application.Attach(_process);

        NativeMethods.PostMessage(listenerHandle, ActivationMessageId, IntPtr.Zero, IntPtr.Zero);

        // Pas Application.GetMainWindow ici : il s'appuie sur Process.MainWindowHandle,
        // qui est un instantané .NET mis en cache et que QuickSearchWindow
        // (ShowInTaskbar="False") ne met jamais à jour de façon fiable. On
        // interroge directement l'arbre UI Automation par titre de fenêtre,
        // qui reflète l'état réel du bureau à chaque sondage.
        MainWindow = await WaitForMainWindowAsync(TimeSpan.FromSeconds(15));
    }

    private async Task<Window> WaitForMainWindowAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var window = _automation!.GetDesktop()
                .FindFirstChild(cf => cf.ByName("Clypher").And(cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window)))
                ?.AsWindow();
            if (window is not null) return window;
            await Task.Delay(200);
        }
        throw new TimeoutException("QuickSearchWindow introuvable après activation (recherche par titre \"Clypher\" sur le bureau).");
    }

    private static async Task<IntPtr> WaitForListenerWindowAsync(TimeSpan timeout)
    {
        // InstanceNames.ListenerWindow lit CLYPHER_DATA_DIR (déjà positionnée
        // dans CE process par InitializeAsync) : même valeur que celle lue par
        // le process enfant, donc même nom isolé des deux côtés.
        var windowName = InstanceNames.ListenerWindow;
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var handle = NativeMethods.FindWindow(null, windowName);
            if (handle != IntPtr.Zero) return handle;
            await Task.Delay(100);
        }
        throw new TimeoutException($"La fenêtre {windowName} n'est jamais apparue.");
    }

    private static string FindClypherExePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Clypher.slnx")))
        {
            dir = dir.Parent;
        }
        if (dir is null)
        {
            throw new InvalidOperationException("Racine de la solution (Clypher.slnx) introuvable.");
        }

        var exePath = Path.Combine(dir.FullName, "Clypher", "bin", "Debug", "net10.0-windows", "win-x64", "Clypher.exe");
        if (!File.Exists(exePath))
        {
            throw new FileNotFoundException($"Clypher.exe introuvable : {exePath}. Builder la solution avant de lancer ces tests.", exePath);
        }
        return exePath;
    }

    public Task DisposeAsync()
    {
        // Détacher le client UI Automation pendant que le process est encore
        // vivant, plutôt qu'après l'avoir tué : éviter de faire dialoguer le
        // proxy COM d'automation avec un process qui vient de disparaître.
        _automation?.Dispose();

        try
        {
            if (_process is { HasExited: false })
            {
                _process.Kill();
                _process.WaitForExit(5000);
            }
        }
        catch
        {
            // Best-effort : ne doit pas faire échouer le nettoyage.
        }
        finally
        {
            _process?.Dispose();
        }

        // Microsoft.Data.Sqlite pool les connexions par chaîne de connexion :
        // InitializeAsync (migrations + seed) en a ouvert dans CE process, et
        // les disposer ne libère pas le handle natif sqlite3 sous-jacent, qui
        // reste dans le pool et verrouille encore clypher.db — process tué ou
        // pas côté Clypher.exe, le verrou venait de là (confirmé par mesure :
        // Directory.Delete échouait systématiquement malgré WaitForExit()).
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        try
        {
            Directory.Delete(_tempDataDir, recursive: true);
        }
        catch
        {
            // Best-effort.
        }

        Environment.SetEnvironmentVariable("CLYPHER_DATA_DIR", null);

        return Task.CompletedTask;
    }
}
