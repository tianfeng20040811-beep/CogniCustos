using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-7 A: Settings › 存储与数据. The sizes are counted off the UI thread each time the section opens and after each clear.
/// The text read is cleared through 隐私设置's own dialog, the AI's records with AI 笔记's own call; the portal's folder opens in
/// Explorer; a downloaded model is deleted only when it is not the one in use (the source checks again).
/// </summary>
public sealed partial class ShellViewModel
{
    private int _storageCount;

    private void WireStorage()
    {
        var storage = Settings.Storage;
        storage.CountRequested += () => _ = CountStorageAsync();
        storage.Move.Attach(() => _source);
        storage.UseFolderRequested += UseDataFolder;
        storage.ReadTextClearRequested += AskClearReadText;
        Settings.Privacy.Copy = CopyNotice(always: true);
        PortalBin.Copy = CopyNotice();
        storage.OpenFolderRequested += folder => _source.OpenFolder(folder, null);
        storage.SectionRequested += () => OpenSettingsSection("Section.Storage");
        storage.ModelSectionRequested += () => OpenSettingsSection("Section.Model");
        storage.ClearRequested += kind =>
        {
            SetToast(kind switch
            {
                StorageKind.Process => ClearProcessRecords(),
                StorageKind.UpgradeCopy => DeleteUpgradeCopy(),
                _ => ClearReaderText(),
            });
            _ = CountStorageAsync();
        };
        storage.DeleteModelRequested += id =>
        {
            var model = storage.Models.FirstOrDefault(m => m.Id == id);
            string? failure;
            try
            {
                failure = _source.DeleteDownloadedModel(id);
            }
            catch (Exception)
            {
                failure = Localizer.Get("Storage.Models.Failed");
            }

            SetToast(failure ?? string.Format(Localizer.Get("Storage.Models.Deleted"), model?.Name ?? id, model?.SizeText ?? string.Empty));
            if (failure is null)
            {
                // the roles table and the model line no longer offer it
                Settings.Model.SetLocalStatus(_source.LocalModelStatus());
                Settings.Model.Roles.RequestRefresh(probe: false);
            }

            _ = CountStorageAsync();
        };
    }

    /// <summary>
    /// Design 49, 5-4 R5, R6: looks into the chosen data folder first. True: nothing is in it, and the data in use is copied there as
    /// before. False: it holds data, and the section asks, or says why that folder cannot be used.
    /// </summary>
    private async Task<bool> FolderTakesACopyAsync(string path)
    {
        var storage = Settings.Storage;
        storage.BeginLook();
        DataFolderLook look;
        try
        {
            look = await Task.Run(() => _source.LookAtDataFolder(path)).ConfigureAwait(true);
        }
        catch (Exception)
        {
            look = new DataFolderLook(DataFolderKind.Unreadable);
        }

        switch (look.Kind)
        {
            case DataFolderKind.Empty:
                storage.EndCopy(string.Empty);
                return true;
            case DataFolderKind.HasData:
                storage.AskToUse(path, look);
                return false;
            default:
                storage.EndCopy(Localizer.Get(look.Kind == DataFolderKind.Newer ? "DataFolder.Newer" : "DataFolder.Unreadable"));
                return false;
        }
    }

    /// <summary>R5: only the setting changes; the folder in use stays as it is, and the line says where it is.</summary>
    private void UseDataFolder(string path)
    {
        string? problem;
        try
        {
            problem = _source.UseDataFolder(path);
        }
        catch (Exception)
        {
            problem = "DataFolder.NotSaved";
        }

        Settings.Storage.ShowStatus(problem is { } key
            ? Localizer.Get(key)
            : string.Format(Localizer.Get("DataFolder.Used"), Settings.Storage.DataRootCurrent));
    }

    /// <summary>Counts in the background; a count started later wins over one that comes back late.</summary>
    private async Task CountStorageAsync()
    {
        var generation = ++_storageCount;
        Settings.Storage.BeginCount();
        IReadOnlyList<StorageFacts> facts;
        IReadOnlyList<DownloadedModel> models;
        try
        {
            (facts, models) = await Task.Run(() => (_source.StorageFacts(), _source.DownloadedModels())).ConfigureAwait(true);
        }
        catch (Exception)
        {
            (facts, models) = ([], []);
        }

        if (generation != _storageCount) return;
        Settings.Storage.SetKinds(facts, models);
    }

    /// <summary>The scenarios for pictures and the cut-off check: the sizes at once, so the picture has them.</summary>
    internal void CountStorageNow() => Settings.Storage.SetKinds(_source.StorageFacts(), _source.DownloadedModels());

    /// <summary>升级前的备份 › 现在删除 (12-19, pending line 1565). 清除读到的原文 counts it too, so that row is read again.</summary>
    private string DeleteUpgradeCopy() => FailedToDeleteCopy() ?? Localizer.Get("Storage.UpgradeCopy.Deleted");

    /// <summary>A notice for one page; its button deletes the copy, and the other pages stop speaking of it.</summary>
    private UpgradeCopyNotice CopyNotice(bool always = false)
    {
        var notice = new UpgradeCopyNotice(() => _source.UpgradeCopyDaysLeft(), always);
        notice.DeleteRequested += () =>
        {
            var gone = FailedToDeleteCopy() is null;
            _ = CountStorageAsync();
            return gone;
        };
        return notice;
    }

    private string? FailedToDeleteCopy()
    {
        string? failure;
        try
        {
            failure = _source.DeleteUpgradeCopy();
        }
        catch (Exception)
        {
            failure = Localizer.Get("Storage.Models.Failed");
        }

        Settings.Privacy.RefreshReadText();
        if (failure is null)
        {
            _sandbox?.Copy?.Hide();
            PortalBin.Copy?.Hide();
        }

        return failure;
    }

    private string ClearReaderText()
    {
        try
        {
            return _source.ClearReaderText() ?? Localizer.Get("Storage.ReaderText.Cleared");
        }
        catch (Exception)
        {
            return Localizer.Get("Storage.ReaderText.Failed");
        }
    }

    /// <summary>AI 笔记's own clear and its own words; the page shows the change the next time it opens.</summary>
    private string ClearProcessRecords()
    {
        (int Removed, string? Failure) result;
        try
        {
            result = _source.SandboxClearRequests();
        }
        catch (Exception)
        {
            // no English error text on screen (design 53, #5)
            result = (0, Localizer.Get("Portal.Error.Failed"));
        }

        if (result.Failure is { } failure) return failure;
        _sandbox?.Refresh();
        var cleared = string.Format(Localizer.Get("Sandbox.Cleared"), result.Removed);
        int? left = null;
        try
        {
            left = _source.UpgradeCopyDaysLeft();
        }
        catch (Exception) { /* nothing is said that was not seen */ }

        return left is null ? cleared : StudyPlanText.Sentences([cleared, UpgradeCopyNotice.Still(left)]);
    }
}
