using Clypher.Models;

namespace Clypher.Tests.Models;

public class TransformRuleTests
{
    // Le Clone est le véhicule d'édition des onglets Paramètres : sans report de
    // LastUsedAt, chaque passage dans Paramètres effacerait la récence.
    [Fact]
    public void Clone_CarriesLastUsedAt_ValueAndNull()
    {
        var used = new DateTime(2026, 8, 21, 12, 0, 0);
        var rule = new TransformRule { Name = "Trim", LastUsedAt = used };

        Assert.Equal(used, rule.Clone().LastUsedAt);
        Assert.Null(new TransformRule { Name = "Vide" }.Clone().LastUsedAt);
    }
}
