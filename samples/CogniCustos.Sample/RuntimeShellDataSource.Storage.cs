using CogniCustos.Adapters;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-7 A: Settings › 存储与数据 on the real data folder (<see cref="CogniCustosRuntime.Root"/>). Sizes are what is on disk
/// now; the page calls these off the UI thread. The text read is sized by the store itself, so its row is exactly what one
/// 「清除读到的原文」 deletes. A model is "in use" when it answers now or would answer next: the built-in file the router keeps (it is
/// always in the chain, as the answer of last resort) and the speech file the voice input loads.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    private string ModelsRoot => Path.GetDirectoryName(_rt.LocalModels.Installer.Folder) ?? Path.Combine(_rt.Root, "models");

    public IReadOnlyList<StorageFacts> StorageFacts()
    {
        var state = Path.Combine(_rt.Root, "state");
        var facts = new List<StorageFacts>();

        // 日程、任务和知识库: one data file (and its journal), never cleared here
        long? data;
        try
        {
            data = Directory.Exists(state) ? Directory.EnumerateFiles(state, "cognicustos.db*").Sum(f => new FileInfo(f).Length) : 0;
        }
        catch (Exception)
        {
            data = null;
        }

        facts.Add(Facts(StorageKind.Data, data, state));

        // 升级前的备份 (12-19, pending line 1565): listed only while an upgrade's copy is there
        if (_rt.UpgradeCopies() is { Count: > 0 } copies)
            facts.Add(Facts(StorageKind.UpgradeCopy, copies.Sum(c => c.Bytes), state, copies[0].DaysLeft) with { Day = copies[0].Day });

        if (_rt.Raw is SqliteRawStore raw)
        {
            long? bytes;
            int count;
            try
            {
                bytes = raw.ReadTextBytes();
                count = _rt.ReadTextStored().Total;
            }
            catch (Exception)
            {
                (bytes, count) = (null, 0);
            }

            facts.Add(Facts(StorageKind.Raw, bytes, raw.Root, count));
        }

        // the folder the portal's files go to: the default under the data folder, or the one the student chose
        string? portalRoot;
        try
        {
            portalRoot = _rt.PortalFolders().Root;
        }
        catch (Exception)
        {
            portalRoot = null;
        }

        facts.Add(portalRoot is { Length: > 0 }
            ? Facts(StorageKind.PortalFiles, SizeOf(portalRoot), portalRoot) with { Folder = portalRoot }
            : new StorageFacts(StorageKind.PortalFiles, null, StorageBase.Data, ["portal-files"]));

        var ocr = ReaderOcrStore.Folder(_rt.Root);
        int ocrFiles;
        try
        {
            ocrFiles = Directory.Exists(ocr) ? Directory.EnumerateFiles(ocr, "*.json").Count() : 0;
        }
        catch (Exception)
        {
            ocrFiles = 0;
        }

        facts.Add(Facts(StorageKind.ReaderText, SizeOf(ocr, "*.json"), ocr, ocrFiles));

        // the AI's records are rows of the data file: how many, not how big (clearing them does not make the file smaller)
        facts.Add(Facts(StorageKind.Process, null, state, SandboxRequestCount()));

        var models = DownloadedModels();
        facts.Add(Facts(StorageKind.Models, SizeOf(ModelsRoot), ModelsRoot, models.Count));
        return facts;
    }

    public IReadOnlyList<DownloadedModel> DownloadedModels()
    {
        var inUse = ModelsInUse();
        var found = new List<DownloadedModel>();
        foreach (var folder in new[] { "builtin", SpeechModelCatalog.FolderName })
        {
            var dir = Path.Combine(ModelsRoot, folder);
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var file in new DirectoryInfo(dir).EnumerateFiles())
                {
                    // model.json says what the last download was; a .downloading file is one still coming (or left by a stop)
                    if (file.Name.Equals("model.json", StringComparison.OrdinalIgnoreCase)
                        || file.Name.EndsWith(".downloading", StringComparison.OrdinalIgnoreCase)) continue;
                    var name = LocalModelCatalog.ByFileName(file.Name)?.Name
                               ?? new[] { SpeechModelCatalog.Small, SpeechModelCatalog.Turbo }.FirstOrDefault(c => c.FileName == file.Name)?.Name
                               ?? file.Name;
                    found.Add(new DownloadedModel(folder + "/" + file.Name, name, file.Length, inUse.Contains(file.FullName)));
                }
            }
            catch (Exception)
            {
                // a folder that cannot be read lists nothing
            }
        }

        return found;
    }

    public int? UpgradeCopyDaysLeft() => _rt.UpgradeCopies() is { Count: > 0 } copies ? copies.Max(c => c.DaysLeft) : null;

    public string? DeleteUpgradeCopy() => _rt.DeleteUpgradeCopies().Left == 0 ? null : Localizer.Get("Storage.Models.Failed");

    public string? ClearReaderText()
    {
        var folder = ReaderOcrStore.Folder(_rt.Root);
        var failed = 0;
        try
        {
            if (!Directory.Exists(folder)) return null;
            foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failed++;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed++;
        }

        return failed == 0 ? null : Localizer.Get("Storage.ReaderText.Failed");
    }

    public string? DeleteDownloadedModel(string id)
    {
        // listed again now: the id must be one of ours, and whether it is in use is decided at this moment
        var model = DownloadedModels().FirstOrDefault(m => m.Id == id);
        if (model is null) return Localizer.Get("Storage.Models.Gone");
        if (model.InUse) return Localizer.Get("Storage.Models.InUseRefused");
        var path = Path.Combine(ModelsRoot, id.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Localizer.Get("Storage.Models.Failed");
        }

        // model.json names the last download of its folder: it goes with the file it names. The model is gone either way, so a
        // model.json that cannot go does not turn the answer into "it is still there"; at worst the model page shows that name.
        try
        {
            var json = Path.Combine(Path.GetDirectoryName(path)!, "model.json");
            if (File.Exists(json) && File.ReadAllText(json).Contains("\"name\":\"" + Path.GetFileName(path) + "\"", StringComparison.Ordinal))
                File.Delete(json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    /// <summary>The built-in file the router answers with (or falls back to), and the speech file the voice input loads.</summary>
    private HashSet<string> ModelsInUse()
    {
        var inUse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (_rt.LocalModels.FindBuiltIn() is { Bundled: false } builtIn) inUse.Add(Path.GetFullPath(builtIn.Path));
        }
        catch (Exception)
        {
            // nothing found is nothing in use
        }

        try
        {
            if (Voice is { WantsModel: true, Model: WhisperSpeechRecognizer whisper })
            {
                var file = whisper.Choice == SpeechModelCatalog.Turbo ? whisper.TurboPath : whisper.ModelPath;
                if (file is { Length: > 0 }) inUse.Add(Path.GetFullPath(file));
            }
        }
        catch (Exception)
        {
            // no voice input: no speech file in use
        }

        return inUse;
    }

    /// <summary>A kind's place: its folders under the data folder, or a folder the student chose.</summary>
    private StorageFacts Facts(StorageKind kind, long? bytes, string folder, int count = 0)
    {
        var data = Path.GetFullPath(_rt.Root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (full.Equals(data, StringComparison.OrdinalIgnoreCase)) return new StorageFacts(kind, bytes, StorageBase.Data, [], count);
        if (full.StartsWith(data + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return new StorageFacts(kind, bytes, StorageBase.Data,
                full[(data.Length + 1)..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries), count);
        return new StorageFacts(kind, bytes, StorageBase.Chosen, [], count);
    }

    /// <summary>All files under a folder; a folder that is not there takes nothing. Junctions are not followed.</summary>
    private static long? SizeOf(string folder, string pattern = "*")
    {
        try
        {
            if (!Directory.Exists(folder)) return 0;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };
            return new DirectoryInfo(folder).EnumerateFiles(pattern, options).Sum(f => f.Length);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
