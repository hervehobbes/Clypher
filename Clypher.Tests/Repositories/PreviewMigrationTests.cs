using Clypher.Data;
using Clypher.Data.Repositories;
using Clypher.Models;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

// Migration 0014 : reconstruction de clipboard_entry avec preview rangé avant
// content. Chaque test amène une base à la version 13, sème en SQL brut au
// schéma de cette version (content en 2ᵉ colonne), puis joue la 0014.
public class PreviewMigrationTests
{
    // 1 000 caractères exactement, avec un token FTS isolé au début.
    private static readonly string LongContent = "motunique " + new string('a', 990);

    [Fact]
    public void Migration14_PreservesEntriesAndTheirTags()
    {
        // Le test du piège central : DROP TABLE clipboard_entry déclenche les
        // ON DELETE CASCADE de entry_tag si les clés étrangères restent actives.
        // Le marqueur de la 0014 fait les couper par MigrationRunner.
        using var connection = CreateVersion13Database();
        SeedBaseData(connection);
        var before = ReadVersion13Columns(connection);

        MigrationRunner.RunMigrations(connection);

        var after = ReadVersion13Columns(connection);
        Assert.Equal(before, after);
        Assert.Equal(2L, Convert.ToInt64(Scalar(connection, "SELECT COUNT(*) FROM entry_tag")));
        Assert.Equal(1L, Convert.ToInt64(Scalar(connection, "SELECT COUNT(*) FROM entry_tag WHERE entry_id = 1 AND tag_id = 1")));
        Assert.Equal(1L, Convert.ToInt64(Scalar(connection, "SELECT COUNT(*) FROM entry_tag WHERE entry_id = 2 AND tag_id = 1")));
    }

    [Fact]
    public void Migration14_FillsPreviewFromContent()
    {
        using var connection = CreateVersion13Database();
        SeedBaseData(connection);

        MigrationRunner.RunMigrations(connection);

        Assert.Equal(LongContent[..300], Convert.ToString(Scalar(connection, "SELECT preview FROM clipboard_entry WHERE id = 1")));
        Assert.Equal("texte court", Convert.ToString(Scalar(connection, "SELECT preview FROM clipboard_entry WHERE id = 2")));
    }

    [Fact]
    public async Task Migration14_KeepsFullTextSearch()
    {
        using var connection = CreateVersion13Database();
        SeedBaseData(connection);

        MigrationRunner.RunMigrations(connection);

        // L'index FTS (contenu externe) survit à la reconstruction : il désigne
        // la table par son nom et les id sont conservés.
        Assert.Equal(1L, Convert.ToInt64(Scalar(connection, "SELECT rowid FROM clipboard_fts WHERE clipboard_fts MATCH 'motunique'")));

        // Le trigger clipboard_entry_ai recréé indexe les nouvelles entrées.
        var repository = new ClipboardRepository(connection);
        var entry = new ClipboardEntry { Content = "motnouveau après migration", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await repository.AddAsync(entry, CancellationToken.None);
        Assert.Equal(entry.Id, Convert.ToInt32(Scalar(connection, $"SELECT rowid FROM clipboard_fts WHERE clipboard_fts MATCH 'motnouveau'")));
    }

    [Fact]
    public async Task Migration14_KeepsAutoincrementSequence()
    {
        using var connection = CreateVersion13Database();
        Execute(connection, "INSERT INTO clipboard_entry (content) VALUES ('e1'), ('e2'), ('e3');");
        Execute(connection, "DELETE FROM clipboard_entry WHERE id = 3;");

        MigrationRunner.RunMigrations(connection);

        // sqlite_sequence est restauré depuis l'ancienne table : jamais de
        // réattribution de l'id d'une entrée supprimée.
        var repository = new ClipboardRepository(connection);
        var entry = new ClipboardEntry { Content = "quatrième", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await repository.AddAsync(entry, CancellationToken.None);
        Assert.Equal(4, entry.Id);
    }

    [Fact]
    public void Migration14_PlacesPreviewBeforeContent()
    {
        using var connection = CreateVersion13Database();
        SeedBaseData(connection);

        MigrationRunner.RunMigrations(connection);

        var columns = ColumnNames(connection);
        // Les 0016 et 0017 ajoutent workspace_id puis html_data en fin de table : l'ordre se lit avant eux.
        Assert.Equal("preview", columns[^5]);
        Assert.Equal("content", columns[^4]);
        Assert.Equal("image_data", columns[^3]);
    }

    [Fact]
    public void Migration14_RecreatesIndexes()
    {
        using var connection = CreateVersion13Database();
        SeedBaseData(connection);

        MigrationRunner.RunMigrations(connection);

        Assert.Equal(3L, Convert.ToInt64(Scalar(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name IN ('ix_clipboard_entry_deleted_at', 'ix_clipboard_entry_source_app', 'ix_clipboard_entry_sort')")));
    }

    [Fact]
    public void Migration14_RestoresForeignKeys()
    {
        using var connection = CreateVersion13Database();
        SeedBaseData(connection);

        MigrationRunner.RunMigrations(connection);

        Assert.Equal(1L, Convert.ToInt64(Scalar(connection, "PRAGMA foreign_keys;")));
    }

    [Fact]
    public void Migration14_RemovesOrphanTagLinks()
    {
        using var connection = CreateVersion13Database();
        SeedBaseData(connection);
        Execute(connection, "PRAGMA foreign_keys = OFF;");
        Execute(connection, "INSERT INTO entry_tag (entry_id, tag_id) VALUES (999, 1);");
        Execute(connection, "PRAGMA foreign_keys = ON;");

        // La migration nettoie l'orphelin avant foreign_key_check : elle passe.
        MigrationRunner.RunMigrations(connection);

        Assert.Equal(2L, Convert.ToInt64(Scalar(connection, "SELECT COUNT(*) FROM entry_tag")));
        Assert.Equal(0L, Convert.ToInt64(Scalar(connection, "SELECT COUNT(*) FROM entry_tag WHERE entry_id = 999")));
    }

    // --- Semis et lectures -------------------------------------------------------

    private static SqliteConnection CreateVersion13Database()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        // Comme DbTestHelper : sans ce PRAGMA, les ON DELETE CASCADE (entry_tag)
        // ne s'appliquent pas — et la cascade est précisément ce qu'on éprouve ici.
        Execute(connection, "PRAGMA foreign_keys = ON;");
        MigrationRunner.RunMigrations(connection, 13);
        return connection;
    }

    private static void SeedBaseData(SqliteConnection connection)
    {
        Execute(connection, "INSERT INTO clip_group (id, name, is_deletable) VALUES (1, 'GroupeSonde', 1);");
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT INTO clipboard_entry
                    (id, content, content_type, source_app, captured_at, is_pinned, group_id, thumbnail_data, image_data, deleted_at, paste_count, last_pasted_at)
                VALUES
                    (1, @longContent, 'Text', 'AppAlpha', '2026-01-02 03:04:05', 1, 1, x'89504E47', NULL, NULL, 5, '2026-01-03 04:05:06'),
                    (2, 'texte court', 'Text', 'AppBeta', '2026-01-04 05:06:07', 0, NULL, NULL, x'FFD8FFE0', '2026-01-05 06:07:08', 0, NULL)
                """;
            command.Parameters.AddWithValue("@longContent", LongContent);
            command.ExecuteNonQuery();
        }
        Execute(connection, "INSERT INTO tag (id, name) VALUES (1, 'Important');");
        Execute(connection, "INSERT INTO entry_tag (entry_id, tag_id) VALUES (1, 1), (2, 1);");
    }

    // Toutes les colonnes du schéma 13, dans l'ordre des id : la base de la
    // comparaison avant/après migration (la table reconstruite gagne preview).
    private static List<Dictionary<string, string>> ReadVersion13Columns(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, content, content_type, source_app, captured_at, is_pinned, group_id, thumbnail_data, image_data, deleted_at, paste_count, last_pasted_at FROM clipboard_entry ORDER BY id";
        using var reader = command.ExecuteReader();
        var rows = new List<Dictionary<string, string>>();
        while (reader.Read())
        {
            var row = new Dictionary<string, string>();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                var value = reader.GetValue(i);
                row[reader.GetName(i)] = value is byte[] bytes ? Convert.ToHexString(bytes) : value?.ToString() ?? string.Empty;
            }
            rows.Add(row);
        }
        return rows;
    }

    private static List<string> ColumnNames(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(clipboard_entry)";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read()) names.Add(reader.GetString(1));
        return names;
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
