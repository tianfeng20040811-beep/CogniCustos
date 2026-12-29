using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-7 A: the kinds Settings › 存储与数据 lists, in its order.</summary>
public enum StorageKind
{
    /// <summary>日程、任务和知识库: the data file. Its size only.</summary>
    Data,

    /// <summary>升级前的备份 (12-19, pending line 1565): the copy an upgrade kept; listed only while there is one, deleted with two presses.</summary>
    UpgradeCopy,

    /// <summary>读到的邮件和网页原文: cleared with 隐私设置's own 「清除读到的原文」 and its dialog.</summary>
    Raw,

    /// <summary>门户下载的文件: the student's own files; 打开文件夹, no clear.</summary>
    PortalFiles,

    /// <summary>扫描页认出的字: cleared with two presses; the next time such a file opens it is read again.</summary>
    ReaderText,

    /// <summary>The AI's request records and work log: cleared with AI 笔记's own two presses and words. Rows of the data file, so a count.</summary>
    Process,

    /// <summary>下载的模型: deleted one by one, never the one in use.</summary>
    Models,
}

/// <summary>What a kind's folders are counted from.</summary>
public enum StorageBase
{
    /// <summary>The data folder (数据目录与更新 shows where it is). Everything the program keeps is under it.</summary>
    Data,

    /// <summary>A folder the student chose (the portal's files).</summary>
    Chosen,
}

/// <summary>One kind on Settings › 存储与数据.</summary>
/// <param name="Bytes">The space it takes; null when it could not be counted. The AI's records show <paramref name="Count"/> instead.</param>
/// <param name="Base">What <paramref name="Folders"/> start from.</param>
/// <param name="Folders">The folders under the base, outermost first; the screen writes them as 「数据文件夹 › state › raw」.</param>
/// <param name="Count">How many there are: mail and pages (Raw), scanned files (ReaderText), records (Process).</param>
/// <param name="Folder">The folder 打开文件夹 opens (the portal's files only).</param>
/// <param name="Day">The day the copy from before an upgrade was kept (UpgradeCopy only; its <paramref name="Count"/> is the days left).</param>
public sealed record StorageFacts(StorageKind Kind, long? Bytes, StorageBase Base, IReadOnlyList<string> Folders, int Count = 0, string? Folder = null,
    DateTime? Day = null);

/// <summary>One model file this program downloaded into the data folder.</summary>
/// <param name="Id">What <see cref="IShellDataSource.DeleteDownloadedModel"/> takes.</param>
/// <param name="InUse">It answers now, or would at the next question: it cannot be deleted.</param>
public sealed record DownloadedModel(string Id, string Name, long Bytes, bool InUse);

public partial interface IShellDataSource
{
    /// <summary>Design 45, 1-7 A: each kind's size. It walks folders, so the page calls it off the UI thread.</summary>
    IReadOnlyList<StorageFacts> StorageFacts() => [];

    /// <summary>The model files this program downloaded (off the UI thread too).</summary>
    IReadOnlyList<DownloadedModel> DownloadedModels() => [];

    /// <summary>Deletes the text read from every scanned file. Null when done, else the sentence why not.</summary>
    string? ClearReaderText() => Localizer.Get("Storage.Unsupported");

    /// <summary>In how many days the copy from before an upgrade is deleted by itself (0: at the next start); null when there is none.</summary>
    int? UpgradeCopyDaysLeft() => null;

    /// <summary>Deletes the copy from before an upgrade. Null when done, else the sentence why not.</summary>
    string? DeleteUpgradeCopy() => Localizer.Get("Storage.Unsupported");

    /// <summary>Deletes one downloaded model; the one in use is refused. Null when done, else the sentence why not.</summary>
    string? DeleteDownloadedModel(string id) => Localizer.Get("Storage.Unsupported");
}
