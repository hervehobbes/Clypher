using System.Runtime.InteropServices;
using Clypher.Interop;

namespace Clypher.Tests.Interop;

public class NativeMethodsTests
{
    [Fact]
    public void INPUT_Size_ShouldMatchWin32Layout()
    {
        Assert.Equal(40, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    [Fact]
    public void RegisterClipboardFormat_SameNameTwice_ReturnsSameNonZeroId()
    {
        var name = $"Clypher.Tests.{Guid.NewGuid():N}";

        var first = NativeMethods.RegisterClipboardFormat(name);
        var second = NativeMethods.RegisterClipboardFormat(name);

        Assert.NotEqual(0u, first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void IsClipboardFormatAvailable_FormatNeverPublished_ReturnsFalse()
    {
        // Registering a name never publishes it, so this fresh id cannot be on the clipboard.
        var formatId = NativeMethods.RegisterClipboardFormat($"Clypher.Tests.{Guid.NewGuid():N}");

        Assert.NotEqual(0u, formatId);
        Assert.False(NativeMethods.IsClipboardFormatAvailable(formatId));
    }
}
