using Clypher.Models;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class SensitiveContentDetectorTests
{
    [Theory]
    [InlineData("squ_0123456789abcdef0123456789abcdef01234567", SensitiveContentKind.SonarQubeToken)]
    [InlineData("sqp_0123456789abcdef0123456789abcdef01234567", SensitiveContentKind.SonarQubeToken)]
    [InlineData("sqa_0123456789abcdef0123456789abcdef01234567", SensitiveContentKind.SonarQubeToken)]
    [InlineData("ghp_aBcDeFgHiJkLmNoPqRsTuVwXyZ0123456789", SensitiveContentKind.GitHubToken)]
    [InlineData("github_pat_11ABCDEFG0123456789_abcdefghijklmnopqrstuvwxyz", SensitiveContentKind.GitHubToken)]
    [InlineData("glpat-xYz0123456789AbCdEfGh", SensitiveContentKind.GitLabToken)]
    [InlineData("AKIAIOSFODNN7EXAMPLE", SensitiveContentKind.AwsAccessKey)]
    [InlineData("-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBg", SensitiveContentKind.PrivateKey)]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY-----", SensitiveContentKind.PrivateKey)]
    [InlineData("-----BEGIN PGP PRIVATE KEY BLOCK-----", SensitiveContentKind.PrivateKey)]
    [InlineData("FR76 3000 6000 0112 3456 7890 189", SensitiveContentKind.Iban)]
    [InlineData("DE89370400440532013000", SensitiveContentKind.Iban)]
    [InlineData("GB82 WEST 1234 5698 7654 32", SensitiveContentKind.Iban)]
    [InlineData("4111 1111 1111 1111", SensitiveContentKind.PaymentCard)]
    [InlineData("5500-0000-0000-0004", SensitiveContentKind.PaymentCard)]
    [InlineData("378282246310005", SensitiveContentKind.PaymentCard)]
    [InlineData("2223003122003222", SensitiveContentKind.PaymentCard)]
    [InlineData("export SONAR_TOKEN=squ_0123456789abcdef0123456789abcdef01234567 && mvn sonar:sonar", SensitiveContentKind.SonarQubeToken)]
    public void Detect_TexteAvecSecret_RendSaNature(string text, SensitiveContentKind expected)
    {
        Assert.Equal(expected, SensitiveContentDetector.Detect(text));
    }

    [Theory]
    [InlineData("Bonjour, voici le compte rendu de la réunion.")]
    [InlineData("squ_0123456789abcdef0123456789abcdef0123456")]
    [InlineData("e83c5163316f89bfbde7d9ab23ca2e25604af290")]
    [InlineData("3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    [InlineData("12345678-1234-1234-1234-123456789012")]
    [InlineData("-----BEGIN PUBLIC KEY-----")]
    [InlineData("-----BEGIN CERTIFICATE-----")]
    [InlineData("FR76 3000 6000 0112 3456 7890 188")]
    [InlineData("4111 1111 1111 1112")]
    [InlineData("1111111111111117")]
    [InlineData("Commande n° 20261010143022 du 10/10/2026")]
    public void Detect_TexteSansSecret_RendNull(string text)
    {
        Assert.Null(SensitiveContentDetector.Detect(text));
    }
}
