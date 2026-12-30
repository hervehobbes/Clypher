namespace Clypher.Models;

/// <summary>Type de transformation : règle de recherche/remplacement ou script
/// Jint. Commune aux items de la palette (Ctrl+Entrée) et aux rapports
/// d'échec (<see cref="TransformFailure"/>).</summary>
public enum TransformKind
{
    Rule,
    Script,
}
