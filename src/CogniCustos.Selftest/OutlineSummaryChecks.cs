using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>User test 12-06 (#12): a reply with an index but no summary still gives the index, and the summary is empty, not made up.</summary>
internal static partial class Program
{
    private static Task OutlineSummaryChecksAsync() =>
        Check("outline (#12): only an index and no summary keeps the index with an empty summary; a summary as a list or under another name is read", () =>
        {
            var onlyIndex = DocLecture.ParseOutline("""{"sections":[{"page":1,"title":"题目一"},{"page":2,"title":"题目二"}]}""", 12);
            var asList = DocLecture.ParseOutline("""{"summary":["第一句。","第二句。"],"sections":[{"page":1,"title":"a"}]}""", 12);
            var other = DocLecture.ParseOutline("""{"overview":"A short exam paper.","sections":[]}""", 12);
            Console.WriteLine($"      only index: {onlyIndex?.Sections.Count} sections, summary '{onlyIndex?.Summary}'; list '{asList?.Summary}'; other '{other?.Summary}'");
            return Task.FromResult(onlyIndex is { Sections.Count: 2, Summary: "" } && asList?.Summary == "第一句。 第二句。" && other?.Summary == "A short exam paper.");
        });
}
