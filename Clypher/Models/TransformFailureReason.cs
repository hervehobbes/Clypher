namespace Clypher.Models;

/// <summary>Raison d'un échec de transformation (cf. <see cref="TransformFailure"/>).</summary>
public enum TransformFailureReason
{
    Timeout,
    InvalidPattern,
    ScriptError,
}
