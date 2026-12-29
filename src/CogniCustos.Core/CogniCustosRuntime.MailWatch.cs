namespace CogniCustos.Core;

/// <summary>Design 48, 4-6 a: mail is read when it arrives. Off until the student turns it on; only mail files on this computer, no account.</summary>
public sealed partial class CogniCustosRuntime
{
    private readonly MailWatch _mailWatch = new();

    public bool MailWatchOn => SettingsStore.Load(SettingsPath).WatchMail;

    public void SetMailWatch(bool on) => SettingsStore.Save(SettingsPath, SettingsStore.Load(SettingsPath) with { WatchMail = on });

    /// <summary>
    /// Called from a timer: once a minute it looks at the size and time of the ticked mail files, nothing more. True: something was
    /// written since the last read, and nothing since the look before; <see cref="RunArrivedMailReadAsync"/> then reads it.
    /// </summary>
    public bool MailArrived(DateTime now)
    {
        if (!_mailWatch.IsTime(now) || MailBusy) return false;
        var settings = SettingsStore.Load(SettingsPath);
        return settings.WatchMail && _mailWatch.Look(now, WatchedMailFiles(settings), Mail.LastGoodAt()?.UtcDateTime);
    }

    /// <summary>
    /// Reads the mail files on this computer. A read that found nothing leaves no row, so the last one that did stays the one shown.
    /// </summary>
    public Task<MailReadOutcome> RunArrivedMailReadAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default) =>
        ReadMailSourcesAsync("watch", progress, ct);

    private List<WatchedFile> WatchedMailFiles(AppSettings settings)
    {
        var paths = new List<string>();
        if (settings.UseThunderbird)
        {
            var muted = settings.MutedMailFolders ?? [];
            paths.AddRange(MailFolders.Where(f => !muted.Contains($"{f.Account}/{f.Folder}")).Select(f => f.Path));
        }

        try
        {
            if (settings.InboxPath?.Trim() is { Length: > 0 } inbox && Directory.Exists(inbox))
                paths.AddRange(Directory.EnumerateFiles(inbox, "*.*", SearchOption.TopDirectoryOnly).Where(InboxInfoSource.IsMailFile).Take(5000));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the folder cannot be listed now; the next look tries again
        }

        var files = new List<WatchedFile>();
        foreach (var path in paths)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Exists) files.Add(new WatchedFile(path, info.Length, info.LastWriteTimeUtc));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // a file that cannot be looked at is not read either
            }
        }

        return files;
    }
}
