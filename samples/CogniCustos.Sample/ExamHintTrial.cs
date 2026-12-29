using System.Diagnostics;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 47, 3-2, first step: <c>--exam-hints [--model name]</c> gives the model three made-up handouts with six exam hints and
/// six sentences that only look like one. A size passes with at least five hints and at most one of the others, counted twice:
/// the model's own numbers, and what the program would then show. <c>--exam-hints &lt;file&gt;</c> lists what the page would show.
/// </summary>
public static class ExamHintTrial
{
    internal static readonly (string Name, string[] Pages, string[] Hints, string[] Others)[] Handouts =
    [
        ("ABC123 Stacks and queues",
        [
            "Stacks\nA stack gives back the newest item first. You must know how to trace push and pop on paper; this is likely to be tested.\nTest the function with an empty stack and print the final value.",
            "Queues\nA queue gives back the oldest item first. Students lose marks on the wrap-around in every final, so practise it until you can draw it from memory.\nThe final exam is on 12 January at 9:00 am in the main hall.",
        ],
        ["You must know how to trace push and pop on paper; this is likely to be tested.", "Students lose marks on the wrap-around in every final, so practise it until you can draw it from memory."],
        ["Test the function with an empty stack and print the final value.", "The final exam is on 12 January at 9:00 am in the main hall."]),
        ("DEF204 描述统计",
        [
            "四分位数\n把数据从小到大排好，分成四份。★ 四分位距的算法必须掌握，历年都考。\n期末考试占总成绩的 40%，时长两小时。",
            "方差\n方差是每个数和平均数的差的平方的平均。这个公式请大家背下来，小测里每次都有一道类似的。\n抽样的时候，重点大学的学生单独算一组，样本才有代表性。",
        ],
        ["★ 四分位距的算法必须掌握，历年都考。", "这个公式请大家背下来，小测里每次都有一道类似的。"],
        ["期末考试占总成绩的 40%，时长两小时。", "抽样的时候，重点大学的学生单独算一组，样本才有代表性。"]),
        ("GHI110 Sejarah pelabuhan",
        [
            "Asal usul\nPelabuhan ini dibuka pada abad ke-18. Bahagian ini penting dan akan keluar dalam peperiksaan akhir.\nThree important people in history shaped this policy.",
            "Causes\nTrade grew for three reasons, listed in the table. Remember the three causes in this table; the midterm asked for them last year.\nIt is likely that the harbour was built before 1800.",
        ],
        ["Bahagian ini penting dan akan keluar dalam peperiksaan akhir.", "Remember the three causes in this table; the midterm asked for them last year."],
        ["Three important people in history shaped this policy.", "It is likely that the harbour was built before 1800."]),
    ];

    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var file = args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal) ? args[1] : null;
        if (file is not null && !File.Exists(file))
        {
            Console.WriteLine("usage: --exam-hints [file] [--model name]");
            return 1;
        }

        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home(), borrowLocalModel: false);
        var model = runtime.Models.Resolve(ModelRole.Reasoning);
        if (CogniCustos.Adapters.NamedModel.Of(args) is { } named)
        {
            if (ReaderEvidenceCheck.UseNamed(runtime, named) is not { } used) return 1;
            model = used;
        }

        Console.WriteLine($"model: {model?.Id ?? "none"}, passed before: {ExamHints.Judge(model) is not null}");
        if (file is not null) return ShowFile(runtime, vision, file);

        var asked = model is FallbackModelProvider chain ? chain.Primary : model;
        if (asked is not IConstrainedModelProvider held || !OnDevice.Is(asked))
        {
            Console.WriteLine("no model on this computer that can be held to a list of numbers");
            return 2;
        }

        var lecture = new DocLecture(runtime.Models);
        int modelHints = 0, modelOthers = 0, shownHints = 0, shownOthers = 0, unread = 0;
        foreach (var (name, pages, hints, others) in Handouts)
        {
            // the model also sees the sentences the program would leave out by itself (an exam's date and marks): it is the model that is measured
            var candidates = ExamHints.Candidates(pages.Select((text, i) => (i + 1, text)));
            var list = pages.SelectMany((text, i) => EvidencePick.Sentences(text).Select(s => (Page: i + 1, Quote: s)))
                .Select(s => candidates.FirstOrDefault(c => c.Quote == s.Quote) ?? (others.Contains(s.Quote) ? new ExamCandidate(s.Page, s.Quote, ExamHintKind.None) : null))
                .OfType<ExamCandidate>().ToList();
            var watch = Stopwatch.StartNew();
            var picked = lecture.PickHintsAsync(list, held).GetAwaiter().GetResult();
            watch.Stop();
            Console.WriteLine($"{name}: {list.Count} sentences, {watch.ElapsedMilliseconds} ms, picked {(picked is null ? "nothing usable" : string.Join(", ", picked.Order()))}");
            if (picked is null) unread++;
            for (var k = 0; k < list.Count; k++)
            {
                var chosen = picked?.Contains(k + 1) == true;
                var shown = list[k].Kind != ExamHintKind.None && picked is not null && (chosen || list[k].Kind == ExamHintKind.Plain);
                var hint = hints.Contains(list[k].Quote);
                if (hint) { if (chosen) modelHints++; if (shown) shownHints++; }
                else { if (chosen) modelOthers++; if (shown) shownOthers++; }
                Console.WriteLine($"  [{(hint ? "hint" : "    ")}] {(chosen ? "picked" : "      ")} {(shown ? "shown" : "     ")} {list[k].Kind,-7} {list[k].Quote.Replace('\n', ' ')}");
            }
        }

        var passes = unread == 0 && modelHints >= 5 && modelOthers <= 1 && shownHints >= 5 && shownOthers <= 1;
        Console.WriteLine($"model alone: {modelHints}/6 hints, {modelOthers}/6 others; shown: {shownHints}/6 hints, {shownOthers}/6 others; passes {passes}");
        return 0;
    }

    private static int ShowFile(CogniCustosRuntime runtime, IVisionModel? vision, string file)
    {
        var reader = new RuntimeReaderService(runtime, vision, message => Console.WriteLine("  log: " + message));
        if (reader.Open(file) is { } failure)
        {
            Console.WriteLine("OPEN FAILED: " + failure);
            return 1;
        }

        try
        {
            var watch = Stopwatch.StartNew();
            var found = reader.FileHintsAsync(null).GetAwaiter().GetResult()!;
            Console.WriteLine($"{found.PagesLooked} pages read, {found.PagesWithoutText} without text, {found.PagesLeft} past the limit, {watch.ElapsedMilliseconds} ms");
            foreach (var hint in found.Hints) Console.WriteLine($"  {(hint.Sure ? "says so " : "look at ")} p{hint.Page}: {hint.Quote.Replace('\n', ' ')}");
            return 0;
        }
        finally
        {
            reader.Close();
        }
    }
}
