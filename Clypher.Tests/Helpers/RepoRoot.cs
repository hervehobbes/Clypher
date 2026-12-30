namespace Clypher.Tests.Helpers;

public static class RepoRoot
{
    /// <summary>Remonte depuis le dossier de sortie des tests jusqu'au dépôt
    /// (repéré par Clypher.slnx), pour lire des fichiers versionnés hors des
    /// projets (ex. Clypher.Tests/Fixtures/transforms.json).</summary>
    public static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Clypher.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Clypher.slnx introuvable depuis AppContext.BaseDirectory.");
    }
}
