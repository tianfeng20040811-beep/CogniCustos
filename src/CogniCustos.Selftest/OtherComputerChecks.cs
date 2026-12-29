using System.Globalization;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-24: what differs on somebody else's computer, as far as it can be tried without one.</summary>
internal static partial class Program
{
    private static async Task OtherComputerChecks()
    {
        await Check("other computers: whatever region Windows has, dates, times and numbers are written and read as the same text", () =>
        {
            var was = CultureInfo.CurrentCulture;
            var wrong = new List<string>();
            var bare = 0;
            var all = CultureInfo.GetCultures(CultureTypes.SpecificCultures);
            string Said(CultureInfo culture)
            {
                CultureInfo.CurrentCulture = culture;
                var at = new DateTime(2026, 12, 24, 9, 5, 0);
                var back = DateTime.TryParse("2026-12-24 09:05", out var read) && read == at;
                var number = double.TryParse("1.5", out var n) && Math.Abs(n - 1.5) < 0.001;
                return $"{at.ToString("yyyy-MM-dd HH:mm")} {at:HH:mm} {at:dd/MM} {1.5} {-2} {"TITLE".ToLower()} {back} {number}";
            }

            try
            {
                const string want = "2026-12-24 09:05 09:05 24/12 1.5 -2 title True True";
                foreach (var culture in all)
                {
                    if (Said(culture) != want) bare++;
                    if (Said(SteadyCulture.Of(culture)) is var got && got != want) wrong.Add(culture.Name + " -> " + got);
                }

                // the names of the days stay the computer's own
                var names = SteadyCulture.Of(CultureInfo.GetCultureInfo("id-ID")).DateTimeFormat.GetDayName(DayOfWeek.Friday) == CultureInfo.GetCultureInfo("id-ID").DateTimeFormat.GetDayName(DayOfWeek.Friday);
                Console.WriteLine($"      {all.Length} regions, {bare} of them write or read it another way by themselves; after SteadyCulture {wrong.Count}; own day names {names}");
                foreach (var line in wrong.Take(8)) Console.WriteLine("      " + line);
                return Task.FromResult(wrong.Count == 0 && bare > 0 && names);
            }
            finally
            {
                CultureInfo.CurrentCulture = was;
            }
        });

        await Check("other computers: a Word or PowerPoint file that cannot be opened stops only itself, and each reason is said in the student's words", async () =>
        {
            var folder = Path.Combine(Scratch.Root, "office 课件 " + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                // plays PowerShell: "good" becomes a PDF, "slow" waits, the others say what the script says when Office fails.
                // It gets the script's own arguments, so -Source is the 8th and -Target and -Result come after two shifts
                var shell = Path.Combine(folder, "shell.cmd");
                await File.WriteAllTextAsync(shell, """
                    @echo off
                    set "src=%~8"
                    shift & shift
                    set "out=%~8"
                    shift & shift
                    set "res=%~8"
                    findstr /c:"slow" "%src%" >nul && ping -n 30 127.0.0.1 >nul
                    findstr /c:"locked" "%src%" >nul && (echo ERR open: 0x80CB4000 C:\\somewhere> "%res%" & exit /b 1)
                    findstr /c:"none" "%src%" >nul && (echo ERR start: 80040154 class not registered> "%res%" & exit /b 1)
                    findstr /c:"half" "%src%" >nul && (>"%out%" echo part& >"%res%" echo ERR save: disk& exit /b 1)
                    rem the redirection stands first: "echo OK 9> file" would send stream 9 there, not the words
                    >"%out%" echo made
                    >"%res%" echo OK 9
                    """.Replace("\r", "").Replace("\n", "\r\n"));
                var reader = Path.Combine(folder, "reader");
                string? Turn(string name, string words, double seconds = 20)
                {
                    var source = Path.Combine(folder, name);
                    File.WriteAllText(source, words);
                    return CogniCustos.Documents.OfficePdfConverter.TryConvert(source, Path.Combine(reader, name + ".pdf"), TimeSpan.FromSeconds(seconds), null, shell);
                }

                var probe = Path.Combine(reader, CogniCustos.Documents.OfficePdfConverter.ProbeName);
                string Verdict() => File.Exists(probe) ? File.ReadAllText(probe) : "(none)";
                var locked = Turn("a.pptx", "locked");
                var afterLocked = Verdict();
                var good = Turn("b.docx", "good");       // the same day, right after it
                var afterGood = Verdict();
                var none = Turn("c.pptx", "none");
                var afterNone = Verdict();
                var half = Turn("d.pptx", "half");
                var slow = Turn("e.docx", "slow", 1);
                var again = Turn("f.pptx", "good");      // after a time-out too
                var left = Directory.EnumerateFiles(reader).Select(f => Path.GetFileName(f)!).Where(n => n.StartsWith("conv-", StringComparison.Ordinal) && !n.EndsWith(".txt", StringComparison.Ordinal)).ToList();
                foreach (var line in new[] { locked, none, half, slow }) Console.WriteLine("      " + line?.Replace("\n", " / "));
                Console.WriteLine($"      after a locked file {afterLocked}, a good one {afterGood}, no PowerPoint {afterNone}; good {good ?? "opened"}, after the time-out {again ?? "opened"}; left over {string.Join(", ", left)}");
                PromptLanguage.Set("en");
                var english = new[] { "ERR open: x", "ERR save: x", "ERR start: x", "" }.Select(r => CogniCustos.Documents.OfficePdfConverter.Reason(r, "Word")).Append(CogniCustos.Documents.OfficePdfConverter.NoAnswer("Word", 60)).ToList();
                foreach (var line in english) Console.WriteLine("      " + line.Replace("\n", " / "));
                return good is null && again is null && afterLocked == "(none)" && afterGood.StartsWith("OK", StringComparison.Ordinal) && afterNone.StartsWith("FAIL", StringComparison.Ordinal)
                       && locked!.Contains("PowerPoint 打不开这个文件", StringComparison.Ordinal) && none!.Contains("没有安装", StringComparison.Ordinal)
                       && half!.Contains("没有存成 PDF", StringComparison.Ordinal) && slow!.Contains("等了 1 秒", StringComparison.Ordinal) && slow.Contains("Word", StringComparison.Ordinal)
                       && !File.Exists(Path.Combine(reader, "d.pptx.pdf")) && left.Count == 0
                       && new[] { locked, none, half, slow }.Concat(english).All(s => !s.Contains("ERR", StringComparison.Ordinal) && !s.Contains("0x8", StringComparison.Ordinal) && !s.Contains('\\'))
                       && english.All(s => s.All(c => c < 0x4E00));
            }
            finally
            {
                PromptLanguage.Set(was);
                try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        });

        // Word and PowerPoint themselves: only when asked, they open (hidden) on this computer
        if (Environment.GetEnvironmentVariable("CC_SELFTEST_OFFICE") is not { Length: > 0 } files)
            Console.WriteLine("      (Word and PowerPoint skipped: set CC_SELFTEST_OFFICE to a folder with doc.docx, slides.pptx, locked.docx, locked.pptx)");
        else
            await Check("other computers: the script turns Word and PowerPoint files into PDFs in this Windows' own PowerShell", () =>
            {
                var folder = Path.Combine(Scratch.Root, "office real " + Guid.NewGuid().ToString("N")[..6]);
                try
                {
                    var ok = true;
                    // the old kinds are not known by their first bytes, so Office itself has to refuse the password
                    Directory.CreateDirectory(folder);
                    foreach (var (from, to) in new[] { ("locked.pptx", "locked.ppt"), ("locked.docx", "locked.doc"), ("slides.pptx", "slides.pptx"), ("doc.docx", "doc.docx"), ("locked.docx", "locked.docx") })
                        File.Copy(Path.Combine(files, from), Path.Combine(folder, to));
                    foreach (var (name, opens) in new[] { ("locked.ppt", false), ("slides.pptx", true), ("locked.doc", false), ("doc.docx", true), ("locked.docx", false) })
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        var before = CogniCustos.Documents.DocumentOpener.ConvertsWith(Path.Combine(folder, name), folder);
                        var said = CogniCustos.Documents.DocumentOpener.Convert(Path.Combine(folder, name), folder, line => Console.WriteLine("      log: " + line));
                        var opened = CogniCustos.Documents.DocumentOpener.ConvertsWith(Path.Combine(folder, name), folder) is null
                            ? CogniCustos.Documents.DocumentOpener.TryOpen(Path.Combine(folder, name), folder, out _) : null;
                        Console.WriteLine($"      {name} with {before}: {said ?? "converted"}, pages {opened?.Book.PageCount}, {clock.ElapsedMilliseconds} ms");
                        ok &= before is not null && (said is null) == opens && (opened?.Book.PageCount >= 1) == opens
                              && (name == "locked.docx") == (said == CogniCustos.Documents.OfficePdfConverter.ProtectedText);
                        opened?.Book.Dispose();
                    }

                    return Task.FromResult(ok);
                }
                finally
                {
                    try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            });

        await Check("other computers: a built-in model file that is cut short or damaged is named in the student's words, without the path", async () =>
        {
            // this check tells a bundled model from one the student downloaded: a folder inside the
            // program folder would count as bundled, so when Scratch falls back to the output folder
            // (no writable temp on this machine) use its parent, which is still writable and outside
            var scratch = Path.GetFullPath(Scratch.Root);
            var outside = Path.GetFullPath(AppContext.BaseDirectory);
            var root = scratch.StartsWith(outside, StringComparison.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(outside.TrimEnd(Path.DirectorySeparatorChar)) ?? scratch
                : scratch;
            var folder = Path.Combine(root, "damaged-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            var was = PromptLanguage.Code;
            try
            {
                var file = Path.Combine(folder, "cut-short.gguf");
                await File.WriteAllBytesAsync(file, [.. "GGUF"u8, 3, 0, 0, 0, .. Enumerable.Range(0, 4096).Select(i => (byte)(i * 37 + 11))]);
                var said = new List<string>();
                var shown = true;
                foreach (var code in new[] { "zh", "en" })
                {
                    PromptLanguage.Set(code);
                    try
                    {
                        using var model = new LlamaModelProvider(file);
                        await model.CompleteAsync("s", "u");
                        said.Add("(answered)");
                    }
                    catch (Exception ex)
                    {
                        said.Add(ex.Message);
                        shown &= PlainErrors.Say(ex) == ex.Message.TrimEnd('。', '.');
                    }
                }

                // a Chinese question in the English interface: the reason comes in Chinese, not as "the reason is not known"
                using (PromptLanguage.AnswerIn("zh"))
                    shown &= PlainErrors.Say(new InvalidOperationException(LlamaModelProvider.NotOpenedWords("a.gguf", true, false, false))).Contains("重新解压", StringComparison.Ordinal);
                Console.WriteLine($"      what the student is shown is that sentence: {shown}");
                // each reason has its own sentence, and what to do is there to be done: the button is on that page, the zip's own file is unzipped again
                PromptLanguage.Set("zh");
                string Words(bool bundled, bool onGpu, bool memory) => LlamaModelProvider.NotOpenedWords("cut-short.gguf", bundled, onGpu, memory);
                said.AddRange([Words(true, false, false), Words(false, true, false), Words(false, false, true), Words(false, true, true)]);
                PromptLanguage.Set("en");
                said.AddRange([Words(true, false, false), Words(false, true, false), Words(false, false, true)]);
                foreach (var line in said) Console.WriteLine("      " + line);
                var free = LlamaModelProvider.FreeCommitBytes();
                Console.WriteLine($"      free for programs now: {free / 1024 / 1024} MB");
                return said[0] == LlamaWords("zh") && said[1] == LlamaWords("en") && said[0].Contains("「存储与数据」里删掉它", StringComparison.Ordinal)
                       && said[2].Contains("重新解压", StringComparison.Ordinal) && !said[2].Contains("下载", StringComparison.Ordinal)
                       && said[3].Contains("硬件加速", StringComparison.Ordinal) && said[4].Contains("内存不够", StringComparison.Ordinal) && said[5] == said[3]
                       && said[6].Contains("Extract the whole zip", StringComparison.Ordinal) && said[7].Contains("hardware acceleration", StringComparison.Ordinal)
                       && said[8].Contains("not enough memory", StringComparison.Ordinal)
                       && shown && free is > 0 && said.All(s => !s.Contains('\\'));

                static string LlamaWords(string code)
                {
                    PromptLanguage.Set(code);
                    return LlamaModelProvider.NotOpenedWords("cut-short.gguf", bundled: false, onGpu: false, shortOfMemory: false);
                }
            }
            finally
            {
                PromptLanguage.Set(was);
                try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        });
    }
}
