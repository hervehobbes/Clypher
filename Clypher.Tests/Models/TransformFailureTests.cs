using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.Tests.Models;

public class TransformFailureTests
{
    private static string Expected(string resourceKey, string name, string reasonKey) =>
        string.Format(AppCulture.Formatting,
            Strings.ResourceManager.GetString(resourceKey, Strings.Culture)!,
            name, Strings.ResourceManager.GetString(reasonKey, Strings.Culture));

    [Fact]
    public void BuildPaletteLines_RuleAndScriptFailures_AreWordedPerKind()
    {
        var lines = TransformFailure.BuildPaletteLines(
        [
            new TransformFailure(TransformKind.Rule, "Trim", TransformFailureReason.InvalidPattern),
            new TransformFailure(TransformKind.Script, "Boom", TransformFailureReason.ScriptError),
        ]);

        Assert.Equal(
        [
            Expected("QuickSearch_Palette_Failure_Rule", "Trim", "QuickSearch_Palette_Reason_InvalidPattern"),
            Expected("QuickSearch_Palette_Failure_Script", "Boom", "QuickSearch_Palette_Reason_ScriptError"),
        ], lines);
    }

    [Fact]
    public void BuildPaletteLines_DuplicateFailures_AreMergedKeepingFirstAppearanceOrder()
    {
        // Même transformation échouant sur plusieurs entrées collées : une
        // seule ligne, à sa première position.
        var lines = TransformFailure.BuildPaletteLines(
        [
            new TransformFailure(TransformKind.Rule, "A", TransformFailureReason.InvalidPattern),
            new TransformFailure(TransformKind.Script, "S", TransformFailureReason.ScriptError),
            new TransformFailure(TransformKind.Rule, "A", TransformFailureReason.InvalidPattern),
        ]);

        Assert.Equal(
        [
            Expected("QuickSearch_Palette_Failure_Rule", "A", "QuickSearch_Palette_Reason_InvalidPattern"),
            Expected("QuickSearch_Palette_Failure_Script", "S", "QuickSearch_Palette_Reason_ScriptError"),
        ], lines);
    }

    [Fact]
    public void BuildPaletteLines_NoFailures_ReturnsEmpty()
    {
        Assert.Empty(TransformFailure.BuildPaletteLines([]));
    }
}
