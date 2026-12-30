using System.Windows.Media;
using Clypher.Interop;

namespace Clypher.Tests.Interop;

public class WindowCaptionTests
{
    [Fact]
    public void VersColorRef_ShouldOrderBytesAsBgr()
    {
        // #123456 = R:0x12, G:0x34, B:0x56. Un COLORREF est 0x00BBGGRR : une couleur
        // asymétrique comme celle-ci fait échouer le test si les octets R et B sont
        // permutés (inversion BGR/RGB, cf. WindowCaption.VersColorRef).
        var couleur = Color.FromRgb(0x12, 0x34, 0x56);

        var colorRef = WindowCaption.VersColorRef(couleur);

        Assert.Equal(0x00563412, colorRef);
    }
}
