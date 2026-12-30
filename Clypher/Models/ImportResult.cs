namespace Clypher.Models;

public sealed record ImportResult(
    int Imported,
    int Skipped,
    int Failed,
    int ImportedRules,
    int ImportedScripts
);
