using System.Text.RegularExpressions;
using Clypher.Models;

namespace Clypher.Services;

/// <summary>
/// Reconnaît dans un texte copié les secrets qu'il ne faut pas historiser : jetons
/// d'accès, clés privées, IBAN, numéros de carte. Les IBAN et les cartes sont confirmés
/// par leur clé de contrôle pour limiter les faux positifs.
/// </summary>
public static partial class SensitiveContentDetector
{
    /// <summary>Nature du premier secret reconnu dans <paramref name="text"/>, ou null s'il n'en
    /// contient aucun.</summary>
    public static SensitiveContentKind? Detect(string text)
    {
        if (SonarQubeRegex().IsMatch(text)) return SensitiveContentKind.SonarQubeToken;
        if (GitHubRegex().IsMatch(text)) return SensitiveContentKind.GitHubToken;
        if (GitLabRegex().IsMatch(text)) return SensitiveContentKind.GitLabToken;
        if (AwsRegex().IsMatch(text)) return SensitiveContentKind.AwsAccessKey;
        if (PrivateKeyRegex().IsMatch(text)) return SensitiveContentKind.PrivateKey;

        foreach (Match candidate in IbanCandidateRegex().Matches(text))
        {
            if (IsValidIban(candidate.Value)) return SensitiveContentKind.Iban;
        }

        foreach (Match candidate in CardCandidateRegex().Matches(text))
        {
            if (IsValidCard(candidate.Value)) return SensitiveContentKind.PaymentCard;
        }

        return null;
    }

    /// <summary>Clé de contrôle IBAN : les 4 premiers caractères (pays + clé) passent à
    /// la fin, chaque lettre vaut 10 à 35 (deux chiffres décimaux), et le reste modulo
    /// 97, calculé de proche en proche, doit valoir 1.</summary>
    private static bool IsValidIban(string candidate)
    {
        var compact = candidate.Replace(" ", "", StringComparison.Ordinal);
        if (compact.Length is < 15 or > 34) return false;

        var remainder = 0;
        foreach (var c in compact[4..] + compact[..4])
        {
            if (c is >= '0' and <= '9')
            {
                remainder = (remainder * 10 + (c - '0')) % 97;
            }
            else if (c is >= 'A' and <= 'Z')
            {
                var value = c - 'A' + 10;
                remainder = (remainder * 10 + value / 10) % 97;
                remainder = (remainder * 10 + value % 10) % 97;
            }
            else
            {
                return false;
            }
        }
        return remainder == 1;
    }

    /// <summary>Carte bancaire : 15 chiffres préfixés 34 ou 37 (American Express), ou
    /// 16 chiffres préfixés 4, 51 à 55 ou 2221 à 2720 (Visa, Mastercard), clé de
    /// Luhn comprise.</summary>
    private static bool IsValidCard(string candidate)
    {
        var digits = candidate.Replace(" ", "", StringComparison.Ordinal)
            .Replace("-", "", StringComparison.Ordinal);

        if (digits.Length == 15)
        {
            return (digits.StartsWith("34", StringComparison.Ordinal)
                    || digits.StartsWith("37", StringComparison.Ordinal))
                && PassesLuhn(digits);
        }

        if (digits.Length == 16)
        {
            var prefix = (digits[0] - '0') * 1000 + (digits[1] - '0') * 100
                + (digits[2] - '0') * 10 + (digits[3] - '0');
            return (digits[0] == '4'
                    || (digits[0] == '5' && digits[1] is >= '1' and <= '5')
                    || prefix is >= 2221 and <= 2720)
                && PassesLuhn(digits);
        }

        return false;
    }

    /// <summary>Contrôle de Luhn : un chiffre sur deux doublé en partant de la droite
    /// (9 retranché au-delà de 9), la somme doit être multiple de 10.</summary>
    private static bool PassesLuhn(string digits)
    {
        var sum = 0;
        var doubleIt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var digit = digits[i] - '0';
            if (doubleIt)
            {
                digit *= 2;
                if (digit > 9) digit -= 9;
            }
            sum += digit;
            doubleIt = !doubleIt;
        }
        return sum % 10 == 0;
    }

    [GeneratedRegex(@"\bsq[upa]_[0-9a-f]{40}\b")]
    private static partial Regex SonarQubeRegex();

    [GeneratedRegex(@"\b(?:gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{22,})")]
    private static partial Regex GitHubRegex();

    [GeneratedRegex(@"\bgl(?:pat|dt|rt|ptt|ft|oas|soat|cbt|imt|agent)-[A-Za-z0-9_\-]{20,}")]
    private static partial Regex GitLabRegex();

    [GeneratedRegex(@"\b(?:AKIA|ASIA)[A-Z0-9]{16}\b")]
    private static partial Regex AwsRegex();

    [GeneratedRegex(@"-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY(?: BLOCK)?-----")]
    private static partial Regex PrivateKeyRegex();

    [GeneratedRegex(@"\b[A-Z]{2}[0-9]{2}(?:[A-Z0-9]{11,30}|(?: [A-Z0-9]{4}){2,7}(?: [A-Z0-9]{1,3})?)\b")]
    private static partial Regex IbanCandidateRegex();

    [GeneratedRegex(@"(?<![0-9][ -]?)[0-9](?:[ -]?[0-9]){14,15}(?![ -]?[0-9])")]
    private static partial Regex CardCandidateRegex();
}
