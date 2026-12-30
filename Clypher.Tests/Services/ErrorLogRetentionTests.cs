using Clypher.Models;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class ErrorLogRetentionTests
{
    private static ErrorLogEntry Entry(string category, DateTime timestamp) =>
        new(category, timestamp, null,
            $"{category}-error-{timestamp:yyyyMMdd-HHmmss-fff}.log",
            $"{category}-error-{timestamp:yyyyMMdd-HHmmss-fff}.log");

    [Fact]
    public void SelectForDeletion_UnderCap_ReturnsEmpty()
    {
        var entries = new List<ErrorLogEntry>
        {
            Entry("script", new DateTime(2026, 1, 15, 9, 0, 0)),
            Entry("thumbnail", new DateTime(2026, 1, 15, 9, 30, 0)),
            Entry("transform", new DateTime(2026, 1, 15, 10, 0, 0)),
        };

        var excess = ErrorLogRetention.SelectForDeletion(entries, maxFiles: 10);

        Assert.Empty(excess);
    }

    [Fact]
    public void SelectForDeletion_AboveCap_ReturnsOldestOnly()
    {
        var entries = new List<ErrorLogEntry>
        {
            Entry("script", new DateTime(2026, 5, 1, 12, 0, 0)),
            Entry("script", new DateTime(2026, 1, 1, 12, 0, 0)),
            Entry("script", new DateTime(2026, 3, 1, 12, 0, 0)),
            Entry("script", new DateTime(2026, 2, 1, 12, 0, 0)),
            Entry("script", new DateTime(2026, 4, 1, 12, 0, 0)),
        };

        var excess = ErrorLogRetention.SelectForDeletion(entries, maxFiles: 2);

        Assert.Equal(3, excess.Count);
        Assert.All(excess, e => Assert.True(e.Timestamp < new DateTime(2026, 4, 1)));
        Assert.Contains(excess, e => e.Timestamp == new DateTime(2026, 1, 1, 12, 0, 0));
        Assert.Contains(excess, e => e.Timestamp == new DateTime(2026, 2, 1, 12, 0, 0));
        Assert.Contains(excess, e => e.Timestamp == new DateTime(2026, 3, 1, 12, 0, 0));
    }

    [Fact]
    public void SelectForDeletion_ZeroMaxFiles_ReturnsEmpty()
    {
        var entries = new List<ErrorLogEntry>
        {
            Entry("script", new DateTime(2026, 1, 1, 12, 0, 0)),
            Entry("script", new DateTime(2026, 2, 1, 12, 0, 0)),
        };

        var excess = ErrorLogRetention.SelectForDeletion(entries, maxFiles: 0);

        Assert.Empty(excess);
    }

    [Fact]
    public void SelectForDeletion_MixedCategories_SortsByDateNotByName()
    {
        // Le tri alphabétique des noms (alpha < beta < zeta) contredit ici l'ordre
        // chronologique : zeta est la plus ancienne, alpha la plus récente. Le plafond
        // doit supprimer zeta et beta, et épargner alpha — un tri sur le nom ferait
        // exactement l'inverse.
        var entries = new List<ErrorLogEntry>
        {
            Entry("zeta", new DateTime(2026, 1, 1, 12, 0, 0)),
            Entry("alpha", new DateTime(2026, 6, 1, 12, 0, 0)),
            Entry("beta", new DateTime(2026, 3, 1, 12, 0, 0)),
        };

        var excess = ErrorLogRetention.SelectForDeletion(entries, maxFiles: 1);

        Assert.Equal(2, excess.Count);
        Assert.Contains(excess, e => e.Category == "zeta");
        Assert.Contains(excess, e => e.Category == "beta");
        Assert.DoesNotContain(excess, e => e.Category == "alpha");
    }
}
