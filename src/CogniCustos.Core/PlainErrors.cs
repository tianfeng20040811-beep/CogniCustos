using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Review item 32 (12-23): why something failed, in the student's words. .NET speaks English whatever the interface language is,
/// Windows speaks its own display language, and a server answers in JSON; none of that is for the student. The text is a clause
/// with no full stop, so it fits behind a colon or in brackets. It follows the answer's language inside an answer and the
/// interface's elsewhere (<see cref="PromptLanguage.A"/>). The exception itself goes to the log of the place that caught it.
/// </summary>
public static partial class PlainErrors
{
    private const int Sharing = unchecked((int)0x80070020), Locked = unchecked((int)0x80070021);
    private const int DiskFull = unchecked((int)0x80070070), HandleDiskFull = unchecked((int)0x80070027);

    public static string Say(Exception ex) => Known(ex) ?? (Ours(ex) ? Own(ex.Message) : null) ?? (ex.InnerException is { } inner ? Known(inner) : null)
        ?? PromptLanguage.A("没有成功，原因不清楚，可以再试一次", "it did not work and the reason is not known; try again");

    private static string? Known(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } code } => Status((int)code),
        HttpRequestException { InnerException: AuthenticationException } or AuthenticationException
            => PromptLanguage.A("建立不了安全连接（电脑的时间不对，或者网络要先登录，都会这样）", "a secure connection could not be made (a wrong clock or a network that wants a sign-in can cause this)"),
        HttpRequestException { InnerException: SocketException socket } => Of(socket),
        SocketException socket => Of(socket),
        IOException { InnerException: SocketException socket } => Of(socket),
        HttpRequestException => PromptLanguage.A("连接断了，请看看网络", "the connection was lost; check the network"),
        TimeoutException own => Own(own.Message) ?? TooLong,
        OperationCanceledException => TooLong,
        OutOfMemoryException => NoMemory,
        FileNotFoundException or DirectoryNotFoundException => Own(ex.Message) ?? PromptLanguage.A("文件或文件夹不在了", "the file or folder is not there any more"),
        UnauthorizedAccessException => PromptLanguage.A("没有权限读写那个文件或文件夹", "the file or folder may not be read or written"),
        IOException { HResult: Sharing or Locked } => PromptLanguage.A("文件正被别的程序占着", "another program is using the file"),
        IOException { HResult: DiskFull or HandleDiskFull } => PromptLanguage.A("磁盘空间不够", "there is not enough disk space"),
        InvalidDataException => Own(ex.Message) ?? PromptLanguage.A("文件的内容坏了", "the content of the file is damaged"),
        IOException => PromptLanguage.A("读写文件的时候出错了", "a file could not be read or written"),
        JsonException => PromptLanguage.A("收到的内容读不懂", "what came back could not be understood"),
        Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 5 or 6 } => PromptLanguage.A("数据正在被用，过一会儿再试", "the data is in use; try again in a moment"),
        Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 13 } => PromptLanguage.A("磁盘空间不够", "there is not enough disk space"),
        Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 11 or 26 } => PromptLanguage.A("数据文件坏了", "the data file is damaged"),
        Microsoft.Data.Sqlite.SqliteException => PromptLanguage.A("读写数据的时候出错了", "the data could not be read or written"),
        _ => null,
    };

    private static string TooLong => PromptLanguage.A("等了太久没有回应", "there was no answer for too long");

    private static string NoMemory => PromptLanguage.A("内存不够", "there is not enough memory");

    private static string Of(SocketException ex) => ex.SocketErrorCode switch
    {
        SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain or SocketError.NetworkDown or SocketError.NetworkUnreachable or SocketError.HostUnreachable
            => PromptLanguage.A("找不到这个地址：没有网络，或者地址不对", "the address was not found: there is no network, or the address is wrong"),
        SocketError.ConnectionRefused => PromptLanguage.A("那边没有应答，可能没有开着", "nothing answers there; it may not be running"),
        SocketError.TimedOut => TooLong,
        _ => PromptLanguage.A("连接断了，请看看网络", "the connection was lost; check the network"),
    };

    /// <summary>What an HTTP answer that is not the content means.</summary>
    public static string Status(int code) => code switch
    {
        401 or 403 => PromptLanguage.A($"对方不让读，可能要先登录（{code}）", $"access was refused; a sign-in may be needed ({code})",
            $"akses ditolak; log masuk mungkin diperlukan ({code})"),
        404 or 410 => PromptLanguage.A($"没有这一页（{code}）", $"there is no such page ({code})",
            $"tiada halaman seperti itu ({code})"),
        429 => PromptLanguage.A("读得太勤了，过一会儿再试（429）", "too many requests; try again in a while (429)"),
        >= 500 => PromptLanguage.A($"对方的服务器出错了（{code}），过一会儿再试", $"the server has a problem ({code}); try again in a while",
            $"pelayan menghadapi masalah ({code}); cuba lagi sebentar nanti"),
        _ => PromptLanguage.A($"对方没有给出内容（{code}）", $"the server did not give the content ({code})",
            $"pelayan tidak memberikan kandungan ({code})"),
    };

    /// <summary>This app throws its sentences in these; a NullReferenceException or a library's own type never holds one.</summary>
    private static bool Ours(Exception ex) => ex is InvalidOperationException or ArgumentException or NotSupportedException
        || ex.GetType().Assembly.GetName().Name?.StartsWith("CogniCustos", StringComparison.Ordinal) == true;

    /// <summary>
    /// A sentence this app wrote and threw: it is in the interface's (or the answer's) language and holds no JSON. Anything
    /// after the last colon that starts a JSON body is cut off.
    /// </summary>
    private static string? Own(string? message)
    {
        var text = Body().Replace(message ?? string.Empty, string.Empty).Trim().TrimEnd('。', '.', ':', '：', ' ');
        if (text.Length == 0 || text.Contains("Exception", StringComparison.Ordinal)) return null;
        var chinese = PromptLanguage.LooksChinese(text);
        if (chinese) return PromptLanguage.Code == "zh" || PromptLanguage.AnswerCode == "zh" ? text : null;
        return PromptLanguage.AnswerCode == "en" ? text : null;
    }

    [GeneratedRegex(@"\s*[:：]?\s*[\{\[<].*$", RegexOptions.Singleline)]
    private static partial Regex Body();

    /// <summary>Ollama answered with an error: what the student can do about it. The body stays in the inner exception, for the log.</summary>
    public static InvalidOperationException Ollama(int status, string body)
    {
        var said = body.Contains("memory", StringComparison.OrdinalIgnoreCase)
            ? PromptLanguage.A("内存不够，这个模型装不下", "there is not enough memory for this model")
            : status == 404 || body.Contains("not found", StringComparison.OrdinalIgnoreCase)
                ? PromptLanguage.A("Ollama 里没有这个模型", "Ollama does not have this model")
                : PromptLanguage.A("Ollama 出错了", "Ollama reported an error") + (status > 0 ? PromptLanguage.A($"（{status}）", $" ({status})") : string.Empty);
        return new InvalidOperationException(said, new InvalidOperationException($"Ollama HTTP {status}: {body}"));
    }

    /// <summary>For a log line: the message, and the raw text behind it when there is one.</summary>
    public static string Raw(Exception ex) => ex.InnerException is { } inner ? ex.Message + " <- " + inner.Message : ex.Message;

    /// <summary>
    /// A model by the name the student knows, not by its id in the code ("builtin:qwen2.5-…", "ollama:qwen2.5:3b"). A Chinese
    /// name that ends in Latin letters brings the space that follows it.
    /// </summary>
    public static string Model(string id)
    {
        var at = id.IndexOf(':');
        var (kind, name) = at < 0 ? (string.Empty, id) : (id[..at], id[(at + 1)..]);
        return kind switch
        {
            "builtin" => PromptLanguage.A("内置模型", "the built-in model"),
            "cloud" => PromptLanguage.A($"云端模型 {name} ", $"the cloud model {name}",
                $"model awan {name}"),
            _ => PromptLanguage.A($"本机模型 {name} ", $"the local model {name}",
                $"model tempatan {name}"),
        };
    }
}
