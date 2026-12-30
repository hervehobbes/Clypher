using Clypher.Data;
using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class WorkspaceRepositoryTests : IDisposable
{
    private const string AlreadyTrashed = "2026-01-01 10:00:00";

    private readonly SqliteConnection _connection;
    private readonly WorkspaceRepository _sut;
    private readonly ClipboardRepository _entries;

    public WorkspaceRepositoryTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new WorkspaceRepository(_connection);
        _entries = new ClipboardRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Migration16_SeedsDefaultWorkspaceWithoutName()
    {
        Assert.Equal(1L, Convert.ToInt64(Scalar(_connection, "SELECT COUNT(*) FROM workspace")));
        Assert.Equal(1L, Convert.ToInt64(Scalar(_connection, "SELECT COUNT(*) FROM workspace WHERE id = 1 AND name IS NULL AND deleted_at IS NULL")));
    }

    [Fact]
    public void Migration16_MovesExistingEntriesToDefault()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        Execute(connection, "PRAGMA foreign_keys = ON;");
        MigrationRunner.RunMigrations(connection, 15);
        Execute(connection, "INSERT INTO clipboard_entry (content, preview) VALUES ('a', 'a'), ('b', 'b');");

        MigrationRunner.RunMigrations(connection);

        Assert.Equal(2L, Convert.ToInt64(Scalar(connection, "SELECT COUNT(*) FROM clipboard_entry WHERE workspace_id = 1")));
        Assert.Equal(1L, Convert.ToInt64(Scalar(connection, "PRAGMA foreign_keys;")));
    }

    [Fact]
    public async Task Migration16_RejectsUnknownWorkspaceId()
    {
        var id = await AddEntryAsync("x");

        Assert.Throws<SqliteException>(() => Execute(_connection, $"UPDATE clipboard_entry SET workspace_id = 999 WHERE id = {id}"));
    }

    [Fact]
    public async Task AddAsync_RejectsNameDifferingOnlyByCase()
    {
        await _sut.AddAsync(new Workspace { Name = "Travail" });

        await Assert.ThrowsAsync<SqliteException>(() => _sut.AddAsync(new Workspace { Name = "TRAVAIL" }));
    }

    [Fact]
    public async Task AddAsync_RejectsNameOfDeletedWorkspace()
    {
        var ws = new Workspace { Name = "Travail" };
        await _sut.AddAsync(ws);
        await _sut.SoftDeleteAsync(ws.Id);

        await Assert.ThrowsAsync<SqliteException>(() => _sut.AddAsync(new Workspace { Name = "travail" }));
    }

    [Fact]
    public async Task GetActiveAsync_ListsDefaultFirstThenByNameWithoutDeleted()
    {
        var zebra = new Workspace { Name = "zebra" };
        var alpha = new Workspace { Name = "Alpha" };
        var gone = new Workspace { Name = "Beta" };
        await _sut.AddAsync(zebra);
        await _sut.AddAsync(alpha);
        await _sut.AddAsync(gone);
        await _sut.SoftDeleteAsync(gone.Id);

        var result = await _sut.GetActiveAsync();

        Assert.Equal([Workspace.DefaultId, alpha.Id, zebra.Id], result.Select(w => w.Id));
    }

    [Fact]
    public async Task GetDeletedAsync_ListsOnlyDeleted()
    {
        var older = new Workspace { Name = "Old" };
        var newer = new Workspace { Name = "New" };
        var active = new Workspace { Name = "Active" };
        await _sut.AddAsync(older);
        await _sut.AddAsync(newer);
        await _sut.AddAsync(active);
        Execute(_connection, $"UPDATE workspace SET deleted_at = '2026-01-01 10:00:00' WHERE id = {older.Id}");
        Execute(_connection, $"UPDATE workspace SET deleted_at = '2026-02-01 10:00:00' WHERE id = {newer.Id}");

        var result = await _sut.GetDeletedAsync();

        Assert.Equal([newer.Id, older.Id], result.Select(w => w.Id));
        Assert.All(result, w => Assert.NotNull(w.DeletedAt));
    }

    [Fact]
    public async Task UpdateAsync_RenamesAndRecolors()
    {
        var ws = new Workspace { Name = "Avant" };
        await _sut.AddAsync(ws);

        ws.Name = "Après";
        ws.Color = "#112233";
        await _sut.UpdateAsync(ws);

        var reloaded = await _sut.GetByIdAsync(ws.Id);
        Assert.Equal("Après", reloaded!.Name);
        Assert.Equal("#112233", reloaded.Color);
    }

    [Fact]
    public async Task UpdateAsync_IgnoresDefault()
    {
        await _sut.UpdateAsync(new Workspace { Id = Workspace.DefaultId, Name = "Renommé", Color = "#FFFFFF" });

        var reloaded = await _sut.GetByIdAsync(Workspace.DefaultId);
        Assert.Null(reloaded!.Name);
        Assert.Null(reloaded.Color);
    }

    [Fact]
    public async Task CountActiveEntriesAsync_IgnoresTrashedAndOtherWorkspaces()
    {
        var ws = await AddWorkspaceAsync("A");
        var other = await AddWorkspaceAsync("B");
        MoveEntry(await AddEntryAsync("1"), ws.Id);
        MoveEntry(await AddEntryAsync("2"), ws.Id);
        var trashed = await AddEntryAsync("3");
        MoveEntry(trashed, ws.Id);
        Execute(_connection, $"UPDATE clipboard_entry SET deleted_at = '{AlreadyTrashed}' WHERE id = {trashed}");
        MoveEntry(await AddEntryAsync("4"), other.Id);
        await AddEntryAsync("5");

        Assert.Equal(2, await _sut.CountActiveEntriesAsync(ws.Id));
    }

    [Fact]
    public async Task SoftDeleteAsync_TrashesEntriesAndWorkspaceWithSameTimestamp()
    {
        var ws = await AddWorkspaceAsync("A");
        var e1 = await AddEntryAsync("1");
        var e2 = await AddEntryAsync("2");
        MoveEntry(e1, ws.Id);
        MoveEntry(e2, ws.Id);

        await _sut.SoftDeleteAsync(ws.Id);

        var workspaceStamp = Convert.ToString(Scalar(_connection, $"SELECT deleted_at FROM workspace WHERE id = {ws.Id}"));
        Assert.NotNull(workspaceStamp);
        Assert.Equal(workspaceStamp, Convert.ToString(Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {e1}")));
        Assert.Equal(workspaceStamp, Convert.ToString(Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {e2}")));
    }

    [Fact]
    public async Task SoftDeleteAsync_MovesProtectedEntriesToDefaultUntrashed()
    {
        var ws = await AddWorkspaceAsync("A");
        Execute(_connection, "INSERT INTO clip_group (id, name, is_deletable) VALUES (50, 'Protégé', 0);");
        var protectedEntry = await AddEntryAsync("p");
        var normal = await AddEntryAsync("n");
        MoveEntry(protectedEntry, ws.Id);
        MoveEntry(normal, ws.Id);
        Execute(_connection, $"UPDATE clipboard_entry SET group_id = 50 WHERE id = {protectedEntry}");

        await _sut.SoftDeleteAsync(ws.Id);

        Assert.Equal(1L, Convert.ToInt64(Scalar(_connection, $"SELECT workspace_id FROM clipboard_entry WHERE id = {protectedEntry}")));
        Assert.Equal(DBNull.Value, Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {protectedEntry}"));
        Assert.Equal(ws.Id, Convert.ToInt32(Scalar(_connection, $"SELECT workspace_id FROM clipboard_entry WHERE id = {normal}")));
        Assert.NotEqual(DBNull.Value, Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {normal}"));
    }

    [Fact]
    public async Task SoftDeleteAsync_MovesSharedGroupEntriesToDefaultUntrashed()
    {
        var ws = await AddWorkspaceAsync("A");
        Execute(_connection, "INSERT INTO clip_group (id, name, is_shared) VALUES (51, 'Signatures', 1);");
        var shared = await AddEntryAsync("s");
        MoveEntry(shared, ws.Id);
        Execute(_connection, $"UPDATE clipboard_entry SET group_id = 51 WHERE id = {shared}");

        await _sut.SoftDeleteAsync(ws.Id);

        Assert.Equal(1L, Convert.ToInt64(Scalar(_connection, $"SELECT workspace_id FROM clipboard_entry WHERE id = {shared}")));
        Assert.Equal(DBNull.Value, Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {shared}"));
    }

    [Fact]
    public async Task SoftDeleteAsync_MovesSharedTagEntriesToDefaultUntrashed()
    {
        var ws = await AddWorkspaceAsync("A");
        Execute(_connection, "INSERT INTO tag (id, name, is_shared) VALUES (60, 'adresse', 1);");
        var shared = await AddEntryAsync("s");
        MoveEntry(shared, ws.Id);
        Execute(_connection, $"INSERT INTO entry_tag (entry_id, tag_id) VALUES ({shared}, 60)");

        await _sut.SoftDeleteAsync(ws.Id);

        Assert.Equal(1L, Convert.ToInt64(Scalar(_connection, $"SELECT workspace_id FROM clipboard_entry WHERE id = {shared}")));
        Assert.Equal(DBNull.Value, Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {shared}"));
    }

    [Fact]
    public async Task SoftDeleteAsync_KeepsDeletedAtOfAlreadyTrashedEntries()
    {
        var ws = await AddWorkspaceAsync("A");
        var trashed = await AddEntryAsync("t");
        MoveEntry(trashed, ws.Id);
        Execute(_connection, $"UPDATE clipboard_entry SET deleted_at = '{AlreadyTrashed}' WHERE id = {trashed}");

        await _sut.SoftDeleteAsync(ws.Id);

        Assert.Equal(AlreadyTrashed, Convert.ToString(Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {trashed}")));
    }

    [Fact]
    public async Task SoftDeleteAsync_IgnoresDefault()
    {
        var entry = await AddEntryAsync("d");

        await _sut.SoftDeleteAsync(Workspace.DefaultId);

        Assert.Equal(DBNull.Value, Scalar(_connection, "SELECT deleted_at FROM workspace WHERE id = 1"));
        Assert.Equal(DBNull.Value, Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {entry}"));
    }

    [Fact]
    public async Task RestoreAsync_RestoresOnlyEntriesTrashedWithWorkspace()
    {
        var ws = await AddWorkspaceAsync("A");
        var before = await AddEntryAsync("avant");
        var withWorkspace = await AddEntryAsync("avec");
        MoveEntry(before, ws.Id);
        MoveEntry(withWorkspace, ws.Id);
        Execute(_connection, $"UPDATE clipboard_entry SET deleted_at = '{AlreadyTrashed}' WHERE id = {before}");
        await _sut.SoftDeleteAsync(ws.Id);

        await _sut.RestoreAsync(ws.Id);

        Assert.Equal(DBNull.Value, Scalar(_connection, $"SELECT deleted_at FROM workspace WHERE id = {ws.Id}"));
        Assert.Equal(DBNull.Value, Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {withWorkspace}"));
        Assert.Equal(AlreadyTrashed, Convert.ToString(Scalar(_connection, $"SELECT deleted_at FROM clipboard_entry WHERE id = {before}")));
    }

    private async Task<Workspace> AddWorkspaceAsync(string name)
    {
        var ws = new Workspace { Name = name };
        await _sut.AddAsync(ws);
        return ws;
    }

    private async Task<int> AddEntryAsync(string content)
    {
        var entry = new ClipboardEntry { Content = content, ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _entries.AddAsync(entry, CancellationToken.None);
        return entry.Id;
    }

    private void MoveEntry(int entryId, int workspaceId)
    {
        Execute(_connection, $"UPDATE clipboard_entry SET workspace_id = {workspaceId} WHERE id = {entryId}");
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // sql ne vient que de littéraux et d'identifiants entiers du test
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // sql ne vient que de littéraux et d'identifiants entiers du test
        command.CommandText = sql;
#pragma warning restore CA2100
        return command.ExecuteScalar();
    }
}
