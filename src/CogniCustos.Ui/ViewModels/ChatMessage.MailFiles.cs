using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 61, R3 (T133): a material of the same name in the knowledge base; its link opens it in Close reading.</summary>
public sealed class ChatMailFileMaterial(AnswerSourceInfo material, Func<string, Task> open)
{
    public AnswerSourceInfo Material { get; } = material;

    public string Text => string.Format(Localizer.Get("MailFiles.Answer.Open"), Material.Name);

    public RelayCommand OpenCommand { get; } = new(() => _ = open(material.DocumentId));
}

/// <summary>
/// Design 61, R3: one mail's files under an answer. Its line heads a fold, open when the answer listed one mail and folded when it
/// listed more; the rows are the files the sentence named, the same control as the mail dialog's, and 「这封还有 N 个附件」 shows the rest.
/// </summary>
public sealed class ChatMailFilesGroup : ObservableObject
{
    private bool _open;
    private bool _all;

    public ChatMailFilesGroup(MailFileGroupInfo group, MailFilesViewModel files, bool open)
    {
        Group = group;
        Files = files;
        _open = open;
        ShowAllCommand = new RelayCommand(ShowAll);
    }

    public MailFileGroupInfo Group { get; }

    public string Line => Group.Line;

    public MailFilesViewModel Files { get; }

    public bool IsOpen
    {
        get => _open;
        set => Set(ref _open, value);
    }

    /// <summary>The mail has files the sentence did not name, and they are not shown yet.</summary>
    public bool HasMore => Group.More > 0 && !_all;

    public string MoreText => Group.More == 1 ? Localizer.Get("MailFiles.Answer.More.One") : string.Format(Localizer.Get("MailFiles.Answer.More"), Group.More);

    public RelayCommand ShowAllCommand { get; }

    private void ShowAll()
    {
        _all = true;
        Files.Only = null;
        Files.Reload();
        OnPropertyChanged(nameof(HasMore));
    }
}

public sealed partial class ChatMessage
{
    /// <summary>Design 61: the files from mail under this answer, one group a mail.</summary>
    public ObservableCollection<ChatMailFilesGroup> MailFileGroups { get; } = [];

    public bool HasMailFiles => MailFileGroups.Count > 0;

    public ObservableCollection<ChatMailFileMaterial> MailFileMaterials { get; } = [];

    public bool HasMailFileMaterials => MailFileMaterials.Count > 0;

    /// <summary>Design 61, R3 (T133): the links under the files, apart from the answer's sources.</summary>
    public void SetMailFileMaterials(IReadOnlyList<AnswerSourceInfo>? materials, Func<string, Task> open)
    {
        MailFileMaterials.Clear();
        foreach (var material in materials ?? []) MailFileMaterials.Add(new ChatMailFileMaterial(material, open));
        OnPropertyChanged(nameof(HasMailFileMaterials));
    }

    public void SetMailFiles(IReadOnlyList<MailFileGroupInfo>? groups, IShellDataSource source, IMailFileHost host)
    {
        MailFileGroups.Clear();
        var all = groups ?? [];
        foreach (var group in all)
        {
            var files = new MailFilesViewModel(source, host) { Only = group.FileIds.ToHashSet(), AddShown = group.AddShown };
            files.Load(group.MailKey);
            MailFileGroups.Add(new ChatMailFilesGroup(group, files, open: all.Count == 1));
        }

        OnPropertyChanged(nameof(HasMailFiles));
    }
}
