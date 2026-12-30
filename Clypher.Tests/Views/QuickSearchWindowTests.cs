using System.Windows.Input;
using Clypher.Interop;
using Clypher.Views;

namespace Clypher.Tests.Views;

public class QuickSearchWindowTests
{
    [Theory]
    [InlineData(Key.D1, 0)]
    [InlineData(Key.D5, 4)]
    [InlineData(Key.D9, 8)]
    [InlineData(Key.NumPad1, 0)]
    [InlineData(Key.NumPad9, 8)]
    public void PasteIndexFromKey_ReturnsZeroBasedIndex_ForDigitKeys(Key key, int expected)
    {
        Assert.Equal(expected, QuickSearchWindow.PasteIndexFromKey(key));
    }

    [Theory]
    [InlineData(Key.D0)]
    [InlineData(Key.NumPad0)]
    public void PasteIndexFromKey_ReturnsNine_ForZeroKeys(Key key)
    {
        // Ctrl+0 vise la 10e entrée (indice 0-based 9).
        Assert.Equal(9, QuickSearchWindow.PasteIndexFromKey(key));
    }

    [Theory]
    [InlineData(Key.A)]
    [InlineData(Key.Enter)]
    [InlineData(Key.F3)]
    public void PasteIndexFromKey_ReturnsNull_ForNonDigitKeys(Key key)
    {
        Assert.Null(QuickSearchWindow.PasteIndexFromKey(key));
    }

    [Fact]
    public void ModifiersToRelease_ReturnsNothing_WhenNoModifierDown()
    {
        Assert.Empty(QuickSearchWindow.ModifiersToRelease(_ => false));
    }

    [Fact]
    public void ModifiersToRelease_ReturnsAltOnly_WhenAltDown()
    {
        Assert.Equal(
            new ushort[] { NativeMethods.VK_MENU },
            QuickSearchWindow.ModifiersToRelease(vk => vk == NativeMethods.VK_MENU));
    }

    [Fact]
    public void ModifiersToRelease_PreservesDeclaredOrder_AltAndShift()
    {
        Assert.Equal(
            new ushort[] { NativeMethods.VK_MENU, NativeMethods.VK_SHIFT },
            QuickSearchWindow.ModifiersToRelease(
                vk => vk is NativeMethods.VK_MENU or NativeMethods.VK_SHIFT));
    }

    [Fact]
    public void ModifiersToRelease_ReturnsAllFive_InDeclaredOrder_WhenAllDown()
    {
        Assert.Equal(
            new ushort[]
            {
                NativeMethods.VK_MENU,
                NativeMethods.VK_SHIFT,
                NativeMethods.VK_CONTROL,
                NativeMethods.VK_LWIN,
                NativeMethods.VK_RWIN,
            },
            QuickSearchWindow.ModifiersToRelease(_ => true));
    }
}
