namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-7 A: made-up sizes for 存储与数据; the clears change them, so a test sees a row go to zero.</summary>
public sealed partial class DemoShellDataSource
{
    private int _readerTextFiles = 2;

    private readonly List<DownloadedModel> _downloaded =
    [
        new("builtin/Qwen3.5-2B-Q4_K_M.gguf", "Qwen3.5 2B", 1_280_835_840, InUse: true),
        new("speech/ggml-large-v3-turbo-q5_0.bin", "Whisper large-v3-turbo", 574_041_195, InUse: false),
    ];

    /// <summary>A test holds the count here to see 「正在算…」; it runs off the UI thread, so waiting does not hold the window.</summary>
    public ManualResetEventSlim? StorageHold { get; set; }

    /// <summary>How many times the sizes were counted (tests read it).</summary>
    public int StorageCounted { get; private set; }

    /// <summary>12-19 (pending line 1565): the copy from before an upgrade; none in the demo until a test or a picture sets one.</summary>
    public (long Bytes, DateTime Day, int DaysLeft)? UpgradeCopy { get; set; }

    /// <summary>A test holds the copy as a file in use: neither its own button nor 清除读到的原文 can delete it.</summary>
    public bool UpgradeCopyInUse { get; set; }

    public int? UpgradeCopyDaysLeft() => UpgradeCopy?.DaysLeft;

    public string? DeleteUpgradeCopy()
    {
        if (UpgradeCopyInUse) return CogniCustos.Ui.Localization.Localizer.Get("Storage.Models.Failed");
        UpgradeCopy = null;
        return null;
    }

    public IReadOnlyList<StorageFacts> StorageFacts()
    {
        StorageHold?.Wait(TimeSpan.FromSeconds(20));
        StorageCounted++;
        var portal = PortalFiles();
        IEnumerable<StorageFacts> copy = UpgradeCopy is { } kept
            ? [new(StorageKind.UpgradeCopy, kept.Bytes, StorageBase.Data, ["state"], kept.DaysLeft, Day: kept.Day)] : [];
        return
        [
            .. copy,
            new(StorageKind.Data, 12_582_912, StorageBase.Data, ["state"]),
            new(StorageKind.Raw, _readText.Total == 0 ? 0 : 245_760, StorageBase.Data, ["state", "raw"], _readText.Total),
            new(StorageKind.PortalFiles, 50_331_648, portal.IsDefault ? StorageBase.Data : StorageBase.Chosen,
                portal.IsDefault ? ["portal-files"] : [], Folder: portal.Root),
            new(StorageKind.ReaderText, _readerTextFiles == 0 ? 0 : 36_864, StorageBase.Data, ["state", "reader-ocr"], _readerTextFiles),
            new(StorageKind.Process, null, StorageBase.Data, ["state"], SandboxRequestCount()),
            new(StorageKind.Models, _downloaded.Sum(m => m.Bytes), StorageBase.Data, ["models"], _downloaded.Count),
        ];
    }

    public IReadOnlyList<DownloadedModel> DownloadedModels() => _downloaded.ToList();

    /// <summary>Tests and pictures: nothing downloaded, or many models with a long file name (design 53, #4 and #23).</summary>
    public void SetDownloadedModels(IEnumerable<DownloadedModel> models)
    {
        var list = models.ToList();
        _downloaded.Clear();
        _downloaded.AddRange(list);
    }

    /// <summary>Five files: two in use, one a file copied in by hand whose long name is all there is to show.</summary>
    public static IReadOnlyList<DownloadedModel> ManyModels { get; } =
    [
        new("builtin/Qwen3.5-2B-Q4_K_M.gguf", "Qwen3.5 2B", 1_280_835_840, InUse: true),
        new("builtin/qwen2.5-3b-instruct-q4_k_m.gguf", "Qwen2.5 3B", 2_104_932_768, InUse: false),
        new("builtin/qwen2.5-7b-instruct-q4_k_m-merged-from-two-parts-copied-in-by-hand.gguf",
            "qwen2.5-7b-instruct-q4_k_m-merged-from-two-parts-copied-in-by-hand.gguf", 4_683_073_536, InUse: false),
        new("speech/ggml-small-q5_1.bin", "Whisper small", 190_085_487, InUse: true),
        new("speech/ggml-large-v3-turbo-q5_0.bin", "Whisper large-v3-turbo", 574_041_195, InUse: false),
    ];

    public string? ClearReaderText()
    {
        _readerTextFiles = 0;
        return null;
    }

    public string? DeleteDownloadedModel(string id)
    {
        var model = _downloaded.FirstOrDefault(m => m.Id == id);
        if (model is null) return CogniCustos.Ui.Localization.Localizer.Get("Storage.Models.Gone");
        if (model.InUse) return CogniCustos.Ui.Localization.Localizer.Get("Storage.Models.InUseRefused");
        _downloaded.Remove(model);
        return null;
    }
}
