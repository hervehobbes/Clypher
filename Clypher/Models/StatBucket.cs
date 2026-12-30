namespace Clypher.Models;

/// <summary>Un seau d'agrégation statistique : un libellé (mois, type ou application)
/// et le nombre d'entrées du presse-papiers qui s'y rattachent.</summary>
public sealed record StatBucket(string Label, int Count);
