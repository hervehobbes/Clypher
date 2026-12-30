using System.Globalization;
using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Services;

public class WorkspaceServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly WorkspaceRepository _repository;
    private readonly AppSettings _settings = new();
    private readonly WorkspaceService _sut;
    private int _events;

    public WorkspaceServiceTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _repository = new WorkspaceRepository(_connection);
        _sut = new WorkspaceService(_repository, new AppSettingsService(_settings));
        _sut.ActiveWorkspaceChanged += (_, _) => _events++;
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task<int> AddAsync(string name)
    {
        var workspace = new Workspace { Name = name };
        await _repository.AddAsync(workspace);
        return workspace.Id;
    }

    [Fact]
    public async Task EnsureActiveIsValid_KeepsExistingActive()
    {
        var id = await AddAsync("Work");
        _settings.ActiveWorkspaceId = id;

        await _sut.EnsureActiveIsValidAsync();

        Assert.Equal(id, _sut.ActiveWorkspaceId);
        Assert.Equal(0, _events);
    }

    [Fact]
    public async Task EnsureActiveIsValid_FallsBackToDefaultWhenUnknown()
    {
        _settings.ActiveWorkspaceId = 999;

        await _sut.EnsureActiveIsValidAsync();

        Assert.Equal(Workspace.DefaultId, _sut.ActiveWorkspaceId);
        Assert.Equal(0, _events);
    }

    [Fact]
    public async Task EnsureActiveIsValid_FallsBackToDefaultWhenDeleted()
    {
        var id = await AddAsync("Work");
        await _repository.SoftDeleteAsync(id);
        _settings.ActiveWorkspaceId = id;

        await _sut.EnsureActiveIsValidAsync();

        Assert.Equal(Workspace.DefaultId, _sut.ActiveWorkspaceId);
        Assert.Equal(0, _events);
    }

    [Fact]
    public async Task SwitchTo_ChangesActiveAndRaisesEvent()
    {
        var id = await AddAsync("Work");

        var result = await _sut.SwitchToAsync(id);

        Assert.True(result);
        Assert.Equal(id, _sut.ActiveWorkspaceId);
        Assert.Equal(1, _events);
    }

    [Fact]
    public async Task SwitchTo_SameId_NoEvent()
    {
        await _sut.SwitchToAsync(Workspace.DefaultId);

        Assert.Equal(Workspace.DefaultId, _sut.ActiveWorkspaceId);
        Assert.Equal(0, _events);
    }

    [Fact]
    public async Task SwitchTo_DeletedTarget_ReturnsFalseNoEvent()
    {
        var id = await AddAsync("Work");
        await _repository.SoftDeleteAsync(id);

        var result = await _sut.SwitchToAsync(id);

        Assert.False(result);
        Assert.Equal(Workspace.DefaultId, _sut.ActiveWorkspaceId);
        Assert.Equal(0, _events);
    }

    [Fact]
    public async Task Delete_ActiveWorkspace_FallsBackToDefaultWithEvent()
    {
        var id = await AddAsync("Work");
        await _sut.SwitchToAsync(id);
        _events = 0;

        await _sut.DeleteAsync(id);

        Assert.Equal(Workspace.DefaultId, _sut.ActiveWorkspaceId);
        Assert.Equal(1, _events);
        Assert.NotNull((await _repository.GetByIdAsync(id))!.DeletedAt);
    }

    [Fact]
    public async Task Delete_OtherWorkspace_KeepsActive()
    {
        var active = await AddAsync("Work");
        var other = await AddAsync("Play");
        await _sut.SwitchToAsync(active);
        _events = 0;

        await _sut.DeleteAsync(other);

        Assert.Equal(active, _sut.ActiveWorkspaceId);
        Assert.Equal(0, _events);
        Assert.NotNull((await _repository.GetByIdAsync(other))!.DeletedAt);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    public void DisplayName_Default_ComesFromResources(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var expected = Strings.ResourceManager.GetString("Common_Workspace_Default", culture);

        var actual = WorkspaceService.DisplayName(new Workspace { Id = Workspace.DefaultId }, culture);

        Assert.NotNull(expected);
        Assert.NotEmpty(expected);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void DisplayName_Other_IsStoredName()
    {
        var actual = WorkspaceService.DisplayName(new Workspace { Id = 2, Name = "Work" }, CultureInfo.GetCultureInfo("fr"));

        Assert.Equal("Work", actual);
    }
}
