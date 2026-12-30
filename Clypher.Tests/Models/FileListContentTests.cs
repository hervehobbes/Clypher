using Clypher.Models;

namespace Clypher.Tests.Models;

public class FileListContentTests
{
    [Fact]
    public void Join_PlusieursChemins_SepareParLfSeul()
    {
        var joint = FileListContent.Join([@"C:\a", @"D:\b c\d.txt"]);

        Assert.Equal("C:\\a\nD:\\b c\\d.txt", joint);
    }

    [Fact]
    public void Split_ContenuLf_RetourneLesChemins()
    {
        var chemins = FileListContent.Split("C:\\a\nD:\\b c\\d.txt");

        Assert.Equal([@"C:\a", @"D:\b c\d.txt"], chemins);
    }

    [Fact]
    public void Split_ContenuCrLf_RetireLeCr()
    {
        var chemins = FileListContent.Split("C:\\a\r\nC:\\b");

        Assert.Equal([@"C:\a", @"C:\b"], chemins);
    }

    [Fact]
    public void Split_LignesVides_SontEcartees()
    {
        var chemins = FileListContent.Split("\nC:\\a\n\n");

        Assert.Equal([@"C:\a"], chemins);
    }

    [Fact]
    public void Split_Join_AllerRetour()
    {
        string[] chemins = [@"C:\a", @"D:\b c\d.txt", @"E:\trois.doc"];

        Assert.Equal(chemins, FileListContent.Split(FileListContent.Join(chemins)));
    }
}
