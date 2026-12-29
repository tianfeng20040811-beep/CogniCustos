using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>User test 12-06 (#12): a reply with an index but no summary still gives the index, and the summary is empty, not made up.</summary>
internal static partial class Program
{
    private static async Task OutlineSummaryChecksAsync()
    {
        await OutlineAsListAsync().ConfigureAwait(false);
        await Check("outline: a summary is in the language of the interface, and may name the terms of the lecture in theirs", () =>
        {
            var was = (PromptLanguage.Code, PromptLanguage.Malay);
            const string malay = "Bahan ini mengulas rajah kes guna (用例图) sebagai alat untuk menggambarkan interaksi antara pengguna dan sistem. Ia juga menerangkan 参与者 dan 用例.";
            const string chinese = "这份材料是第 7 讲关于用例图的讲义，共三页。它先解释用例图的基本概念。", english = "This lecture introduces use case diagrams and how they are drawn.";
            try
            {
                PromptLanguage.Set("ms");
                var ms = (DocLecture.SummaryInOtherLanguage(malay, chinese), DocLecture.SummaryInOtherLanguage(chinese, chinese), DocLecture.SummaryInOtherLanguage(english, chinese));
                PromptLanguage.Set("en");
                var en = (DocLecture.SummaryInOtherLanguage(english, chinese), DocLecture.SummaryInOtherLanguage(chinese, chinese));
                PromptLanguage.Set("zh");
                var zh = (DocLecture.SummaryInOtherLanguage(chinese, english), DocLecture.SummaryInOtherLanguage(english, english));
                Console.WriteLine($"      Malay window {ms}; English window {en}; Chinese window {zh}");
                return Task.FromResult(ms == (false, true, true) && en == (false, true) && zh == (false, true));
            }
            finally
            {
                PromptLanguage.Set(was.Malay ? "ms" : was.Code);
            }
        }).ConfigureAwait(false);
    }

    private static Task OutlineAsListAsync() =>
        Check("outline (#12): only an index and no summary keeps the index with an empty summary; a summary as a list or under another name is read", () =>
        {
            var onlyIndex = DocLecture.ParseOutline("""{"sections":[{"page":1,"title":"题目一"},{"page":2,"title":"题目二"}]}""", 12);
            var asList = DocLecture.ParseOutline("""{"summary":["第一句。","第二句。"],"sections":[{"page":1,"title":"a"}]}""", 12);
            var other = DocLecture.ParseOutline("""{"overview":"A short exam paper.","sections":[]}""", 12);
            Console.WriteLine($"      only index: {onlyIndex?.Sections.Count} sections, summary '{onlyIndex?.Summary}'; list '{asList?.Summary}'; other '{other?.Summary}'");
            return Task.FromResult(onlyIndex is { Sections.Count: 2, Summary: "" } && asList?.Summary == "第一句。 第二句。" && other?.Summary == "A short exam paper.");
        });
}
