using Clypher.Models;

namespace Clypher.Tests.Models;

public class ClypherScriptTests
{
    // Le Clone est le véhicule d'édition des onglets Paramètres : sans report de
    // LastUsedAt, chaque passage dans Paramètres effacerait la récence.
    [Fact]
    public void Clone_CarriesLastUsedAt_ValueAndNull()
    {
        var used = new DateTime(2026, 8, 21, 12, 0, 0);
        var script = new ClypherScript { Name = "Slugify", LastUsedAt = used };

        Assert.Equal(used, script.Clone().LastUsedAt);
        Assert.Null(new ClypherScript { Name = "Vide" }.Clone().LastUsedAt);
    }
}
