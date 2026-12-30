namespace Clypher.Models;

/// <summary>Nature du secret reconnu dans un texte copié par <c>SensitiveContentDetector</c>.</summary>
public enum SensitiveContentKind
{
    SonarQubeToken,
    GitHubToken,
    GitLabToken,
    AwsAccessKey,
    PrivateKey,
    Iban,
    PaymentCard,
}
