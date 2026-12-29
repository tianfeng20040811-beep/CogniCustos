using System.Net.Sockets;

namespace CogniCustos.Core;

/// <summary>
/// Design 60, section 7 item 6: a download that fails says why in the student's words, never in .NET's English. The built-in
/// model, the picture-text reader and the speech models use it; the exception itself goes to download-errors.log in the
/// models folder.
/// </summary>
public static class DownloadTrouble
{
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);

    private static string Failed => PromptLanguage.L("下载失败：", "Download failed: ");

    /// <summary>The site answered, but not with the file.</summary>
    public static string Status(int code) => Failed + Code(code);

    /// <summary>"Download failed: " and what went wrong, for anything but the student cancelling.</summary>
    public static string Say(Exception ex) => Failed + Reason(ex);

    private static string Reason(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } code } => Code((int)code),
        HttpRequestException or SocketException or IOException { InnerException: SocketException }
            => PromptLanguage.L("连不上下载的网站，请看看网络", "The download site cannot be reached; check the network"),
        TaskCanceledException or TimeoutException => PromptLanguage.L("等了太久没有回应", "No answer for too long"),
        IOException { HResult: DiskFull or HandleDiskFull } => PromptLanguage.L("磁盘空间不够", "Not enough disk space"),
        UnauthorizedAccessException => PromptLanguage.L("写不进数据文件夹", "The data folder cannot be written"),
        InvalidDataException => PromptLanguage.L("下载的文件是坏的，已经删掉，可以再下一次", "The downloaded file is damaged and was deleted; try again"),
        _ => PromptLanguage.L("没有下载成功", "The download did not finish"),
    };

    private static string Code(int code) => PromptLanguage.L($"下载的网站没有给出文件（{code}）", $"The download site did not give the file ({code})", $"Laman muat turun tidak memberikan fail itu ({code})");

    /// <summary>The exception as it was, one line in download-errors.log in <paramref name="folder"/>; best effort, never throws.</summary>
    public static void Note(string? folder, string what, Exception ex)
    {
        if (string.IsNullOrEmpty(folder)) return;
        try
        {
            Directory.CreateDirectory(folder);
            var log = Path.Combine(folder, "download-errors.log");
            if (File.Exists(log) && new FileInfo(log).Length > 256 * 1024) File.Delete(log); // a few failures a year; never grows without end
            File.AppendAllText(log,
                $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}\t{what}\t{ex.GetType().FullName}: {ex.Message.ReplaceLineEndings(" ")}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // the log helps; the download's own words are what the student sees
        }
    }
}
