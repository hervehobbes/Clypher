using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.Tests.Helpers;
using Clypher.ViewModels;
using Microsoft.Data.Sqlite;
using Moq;

namespace Clypher.Tests.ViewModels;

public class StatisticsViewModelTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly WorkspaceRepository _workspaceRepository;
    private readonly Mock<IStatisticsRepository> _statsRepoMock = new();

    public StatisticsViewModelTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _workspaceRepository = new WorkspaceRepository(_connection);
        _statsRepoMock
            .Setup(r => r.GetCountByMonthAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<StatBucket>());
        _statsRepoMock
            .Setup(r => r.GetCountByTypeAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<StatBucket>());
        _statsRepoMock
            .Setup(r => r.GetCountByAppAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<StatBucket>());
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private StatisticsViewModel CreateSut() =>
        new(_statsRepoMock.Object, _workspaceRepository);

    private async Task<int> CreateWorkspaceAsync(string name = "Tests")
    {
        var workspace = new Workspace { Name = name };
        await _workspaceRepository.AddAsync(workspace);
        return workspace.Id;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Load_DefaultOnly_HidesChoice()
    {
        // Arrange : seule la ligne du défaut existe en base.
        var sut = CreateSut();

        // Act
        await sut.LoadAsync();

        // Assert : pas de choix proposé ; la sentinelle « Tous » puis le défaut seul.
        Assert.False(sut.HasWorkspaceChoice);
        Assert.Equal([null, 1], sut.WorkspaceOptions.Select(o => o.Id).ToList());
        Assert.Equal(sut.WorkspaceOptions[0], sut.SelectedWorkspaceOption);
    }

    [Fact]
    public async Task Load_WithAnotherWorkspace_OffersAllThenEach()
    {
        // Arrange : un workspace en plus du défaut ; GetActiveAsync rend le défaut
        // (id 1) puis les autres par nom.
        await CreateWorkspaceAsync();
        var sut = CreateSut();

        // Act
        await sut.LoadAsync();

        // Assert : « Tous » (null) puis le défaut (1) puis « Tests » (2) ; choix visible.
        Assert.True(sut.HasWorkspaceChoice);
        Assert.Equal([null, 1, 2], sut.WorkspaceOptions.Select(o => o.Id).ToList());
        Assert.Null(sut.SelectedWorkspaceOption.Id);
    }

    [Fact]
    public async Task SelectWorkspace_ReloadsCountsWithItsId()
    {
        // Arrange : le sélecteur est chargé, « Tests » est l'option d'id 2. Le
        // FireAndForget du setter est attendu via un drapeau posé par le mock.
        await CreateWorkspaceAsync();
        var sut = CreateSut();
        await sut.LoadAsync();
        var reloaded = new TaskCompletionSource();
        _statsRepoMock
            .Setup(r => r.GetCountByMonthAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<StatBucket>())
            .Callback(() => reloaded.TrySetResult());

        // Act
        sut.SelectedWorkspaceOption = sut.WorkspaceOptions.Single(o => o.Id == 2);
        await WaitUntilAsync(() => reloaded.Task.IsCompleted);

        // Assert : les trois ventilations repartent avec l'id du workspace choisi.
        _statsRepoMock.Verify(r => r.GetCountByMonthAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _statsRepoMock.Verify(r => r.GetCountByTypeAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _statsRepoMock.Verify(r => r.GetCountByAppAsync(2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Load_KeepsSelectionAcrossReload()
    {
        // Arrange : « Tests » sélectionné, puis un troisième workspace créé avant
        // un rechargement (reconstruction des options).
        await CreateWorkspaceAsync();
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedWorkspaceOption = sut.WorkspaceOptions.Single(o => o.Id == 2);
        await CreateWorkspaceAsync("Autre");

        // Act
        await sut.LoadAsync();

        // Assert : la sélection est conservée par id à travers la reconstruction,
        // et le nouveau workspace figure dans les options (tri par nom : « Autre »
        // avant « Tests »).
        Assert.Equal(2, sut.SelectedWorkspaceOption.Id);
        Assert.Equal([null, 1, 3, 2], sut.WorkspaceOptions.Select(o => o.Id).ToList());
    }

    [Fact]
    public async Task Load_SelectedOptionRemovedByRebuild_KeepsSelectionWithoutStrayReload()
    {
        // Arrange : « Tests » sélectionné. Comme la ComboBox liée (SelectedItem TwoWay),
        // on réécrit null dans la source dès que l'option sélectionnée quitte la collection.
        await CreateWorkspaceAsync();
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedWorkspaceOption = sut.WorkspaceOptions.Single(o => o.Id == 2);
        sut.WorkspaceOptions.CollectionChanged += (_, e) =>
        {
            if (e.OldItems?.Contains(sut.SelectedWorkspaceOption) == true)
            {
                sut.SelectedWorkspaceOption = null!;
            }
        };
        _statsRepoMock.Invocations.Clear();

        // Act : « Actualiser ».
        await sut.LoadAsync();

        // Assert : sélection conservée par id, et un seul rechargement, avec cet id.
        Assert.Equal(2, sut.SelectedWorkspaceOption.Id);
        _statsRepoMock.Verify(r => r.GetCountByMonthAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _statsRepoMock.Verify(r => r.GetCountByMonthAsync(It.Is<int?>(id => id != 2), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Load_UnknownAppBucket_TakesTranslatedLabel()
    {
        _statsRepoMock
            .Setup(r => r.GetCountByAppAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StatBucket("", 2), new StatBucket("chrome", 1)]);
        var sut = CreateSut();

        await sut.LoadAsync();

        Assert.Equal(Strings.ResourceManager.GetString("Statistics_UnknownApp", Strings.Culture), sut.ByApp[0].Label);
        Assert.Equal("chrome", sut.ByApp[1].Label);
    }

    [Fact]
    public async Task Load_TypeBuckets_TakeTranslatedLabels()
    {
        _statsRepoMock
            .Setup(r => r.GetCountByTypeAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StatBucket("Text", 3), new StatBucket("Image", 2), new StatBucket("Files", 1), new StatBucket("Html", 1)]);
        var sut = CreateSut();

        await sut.LoadAsync();

        Assert.Equal(Strings.ResourceManager.GetString("QuickSearch_TypeFilter_Text", Strings.Culture), sut.ByType[0].Label);
        Assert.Equal(Strings.ResourceManager.GetString("QuickSearch_TypeFilter_Image", Strings.Culture), sut.ByType[1].Label);
        Assert.Equal(Strings.ResourceManager.GetString("QuickSearch_TypeFilter_Files", Strings.Culture), sut.ByType[2].Label);
        Assert.Equal("Html", sut.ByType[3].Label);
    }
}
