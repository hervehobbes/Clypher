using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Services;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Services;

// Recopie d'un texte déjà présent plus loin dans l'historique, déclenchée de bout en
// bout : ClipboardService réel + ClipboardRepository réel sur la base in-memory
// (migrations incluses), sans mock.
public class ClipboardDedupEndToEndTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ClipboardService _sut;

    public ClipboardDedupEndToEndTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        var repository = new ClipboardRepository(_connection);
        _sut = new ClipboardService(repository, new TagRepository(_connection), new AppSettingsService(new AppSettings()));
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task ReCopyingTextAfterAnotherEntry_ShouldTouchOriginalInsteadOfInserting()
    {
        // Copie 1 : « aaa », puis copie 2 : « bbb », puis copie 3 : « aaa ».
        await _sut.AddEntryAsync(new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-10) });
        await _sut.AddEntryAsync(new ClipboardEntry { Content = "bbb", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-5) });
        await _sut.AddEntryAsync(new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text, CapturedAt = DateTime.Now });

        var history = (await _sut.GetByCriteriaAsync(EntryCriteria.Default)).ToList();

        // Résultat attendu : 2 entrées, « aaa » en tête avec sa captured_at rafraîchie.
        Assert.Equal(2, history.Count);
        Assert.Equal("aaa", history[0].Preview);
        Assert.Equal("bbb", history[1].Preview);
        Assert.True((DateTime.Now - history[0].CapturedAt).Duration() < TimeSpan.FromMinutes(1),
            $"captured_at de « aaa » = {history[0].CapturedAt:o}, DateTime.Now = {DateTime.Now:o}");
    }
}
