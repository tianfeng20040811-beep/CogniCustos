using System.Net;
using System.Net.Sockets;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-23, course version review, items 29, 30 and 32: what the student reads when something was not read or did not answer (line Q).</summary>
internal static partial class Program
{
    private static async Task PlainErrorChecksAsync()
    {
        await Check("plain errors: no .NET or Windows sentence, no JSON and no model id reaches the student, in either language", () =>
        {
            Exception[] Thrown() => new Exception[]
            {
                new HttpRequestException("No such host is known. (made-up.example:443)", new SocketException((int)SocketError.HostNotFound)),
                new HttpRequestException("No connection could be made because the target machine actively refused it. (127.0.0.1:11434)", new SocketException((int)SocketError.ConnectionRefused)),
                new HttpRequestException("Response status code does not indicate success", null, HttpStatusCode.Forbidden),
                new HttpRequestException("The SSL connection could not be established", new System.Security.Authentication.AuthenticationException("Authentication failed")),
                new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"),
                new UnauthorizedAccessException(@"Access to the path 'D:\made-up' is denied."),
                new IOException("The process cannot access the file because it is being used by another process.", unchecked((int)0x80070020)),
                new OutOfMemoryException(), new System.Text.Json.JsonException("'<' is an invalid start of a value."),
                new NullReferenceException("Object reference not set to an instance of an object."),
                PlainErrors.Ollama(500, """{"error":"model requires more system memory (5.5 GiB) than is available (3.1 GiB)"}"""),
                PlainErrors.Ollama(404, """{"error":"model 'made-up:3b' not found"}"""), PlainErrors.Ollama(500, """{"error":"unexpected"}"""),
            };
            var ok = true;
            foreach (var code in new[] { "zh", "en" })
            {
                PromptLanguage.Set(code);
                try
                {
                    var system = Thrown(); // made in the language of the moment, as the app does
                    var said = system.Select(PlainErrors.Say).ToList();
                    foreach (var line in said) Console.WriteLine("      " + line);
                    ok &= said.Take(9).Append(said[10]).Append(said[11]).Append(said[12]).Distinct().Count() == 12
                          && said.All(s => s.Length > 3 && PromptLanguage.LooksChinese(s) == (code == "zh") && !s.Contains('{') && !s.Contains("Exception")
                                           && !system.Any(e => e.Message.Length > 20 && !e.Message.StartsWith("Ollama", StringComparison.Ordinal) && e is not InvalidOperationException && s.Contains(e.Message)));
                    // the app's own sentence stays as it is; the JSON a server added to it goes
                    var own = PromptLanguage.L("云端 HTTP 401（made-up.example）：", "Cloud HTTP 401 (made-up.example): ") + """{"error":{"message":"bad key"}}""";
                    ok &= PlainErrors.Say(new InvalidOperationException(own)) == PromptLanguage.L("云端 HTTP 401（made-up.example）", "Cloud HTTP 401 (made-up.example)");
                    // a sentence in the other language is not the app's own in this one
                    ok &= PlainErrors.Say(new InvalidOperationException(PromptLanguage.L("Sequence contains no elements", "没有元素"))) == PlainErrors.Say(new NullReferenceException());
                    var names = PlainErrors.Model("builtin:qwen2.5-1.5b-instruct-q4_k_m") + "|" + PlainErrors.Model("ollama:qwen2.5:3b") + "|" + PlainErrors.Model("cloud:made-up");
                    Console.WriteLine("      " + names);
                    ok &= !names.Contains("builtin") && !names.Contains("ollama:") && names.Contains("qwen2.5:3b") && names.Contains("made-up");
                }
                finally { PromptLanguage.Set("zh"); }
            }

            return Task.FromResult(ok);
        });

        await Check("web: one press says which page was not read and why, and never counts it as read (review item 29)", async () =>
        {
            var ok = true;
            foreach (var code in new[] { "zh", "en" })
            {
                var root = Path.Combine(AppContext.BaseDirectory, "webmiss-" + Guid.NewGuid().ToString("N")[..6]);
                PromptLanguage.Set(code);
                try
                {
                    var rt = CogniCustosRuntime.Create(root);
                    var added = rt.WebSources.Add("https://test.example/notices");
                    rt.WebFetcher = new StubPageFetcher("<html><title>Notices</title><body>期末考试安排：deadline 2026-12-10，地点 A301。</body></html>");
                    var refused = (await rt.RunWebFetchAsync())!.WebSummary;
                    rt.WebSources.Allow("test.example");
                    rt.WebSources.Add("https://other.example/a");
                    var mixed = (await rt.RunWebFetchAsync())!.WebSummary;
                    var again = await rt.RunWebFetchAsync();
                    rt.WebSources.Remove("https://other.example/a");
                    var nothing = (await rt.RunWebFetchAsync())!.WebSummary;
                    foreach (var line in new[] { added.Message, refused, mixed, again!.WebSummary, nothing }) Console.WriteLine("      " + line);
                    ok &= added.Ok && added.Message.Contains(PromptLanguage.L("「允许此域名」", "\"Allow domain\""))
                          && refused.Contains("test.example") && refused.Contains(PromptLanguage.L("允许", "allow")) && !refused.Contains('0')
                          && mixed.Contains(PromptLanguage.L("待确认", "To confirm")) && mixed.Contains("other.example") && again.Missed.Count == 1
                          && nothing == PromptLanguage.L("网页没有新内容。", "There is nothing new on the pages.");
                }
                finally
                {
                    PromptLanguage.Set("zh");
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(root, true); } catch { }
                }
            }

            return ok;
        });
    }
}
