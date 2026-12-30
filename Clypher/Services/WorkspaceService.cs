using System.Globalization;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.Services;

/// <summary>Gère le workspace actif : validation au démarrage, bascule, suppression.
/// Appelé depuis le thread UI, où l'événement est levé.</summary>
public sealed class WorkspaceService
{
    private readonly IWorkspaceRepository _repository;
    private readonly AppSettingsService _settings;

    public WorkspaceService(IWorkspaceRepository repository, AppSettingsService settings)
    {
        _repository = repository;
        _settings = settings;
    }

    /// <summary>Levé après un changement effectif de workspace actif.</summary>
    public event EventHandler? ActiveWorkspaceChanged;

    /// <summary>Identifiant du workspace actif, lu dans les réglages.</summary>
    public int ActiveWorkspaceId => _settings.Current.ActiveWorkspaceId;

    /// <summary>Si l'actif persisté est inconnu ou supprimé, revient au défaut et
    /// sauvegarde les réglages, sans lever d'événement (appelé au démarrage).</summary>
    public async Task EnsureActiveIsValidAsync(CancellationToken ct = default)
    {
        var active = await _repository.GetByIdAsync(ActiveWorkspaceId, ct);
        if (active is { DeletedAt: null }) return;

        _settings.Current.ActiveWorkspaceId = Workspace.DefaultId;
        _settings.Save();
    }

    /// <summary>Bascule vers <paramref name="id"/>. Rend false, sans effet, si la cible
    /// est inconnue ou supprimée ; rend true sans événement si elle est déjà active.</summary>
    public async Task<bool> SwitchToAsync(int id, CancellationToken ct = default)
    {
        var target = await _repository.GetByIdAsync(id, ct);
        if (target is not { DeletedAt: null }) return false;
        if (id == ActiveWorkspaceId) return true;

        _settings.Current.ActiveWorkspaceId = id;
        _settings.Save();
        ActiveWorkspaceChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Met le workspace à la corbeille ; s'il était l'actif, bascule sur le défaut.</summary>
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await _repository.SoftDeleteAsync(id, ct);
        if (id == ActiveWorkspaceId)
        {
            await SwitchToAsync(Workspace.DefaultId, ct);
        }
    }

    /// <summary>Nom affiché : traduit pour le défaut (jamais lu en base), le nom stocké sinon.</summary>
    public static string DisplayName(Workspace workspace, CultureInfo? culture) =>
        workspace.IsDefault
            ? Strings.ResourceManager.GetString(nameof(Strings.Common_Workspace_Default), culture)!
            : workspace.Name!;
}
