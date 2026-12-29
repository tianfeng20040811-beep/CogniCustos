using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 61, R1–R2: a sentence that names a file from mail (or an attachment), and what it wants: the file, what it says, or
/// something else. Fable's 38 made-up sentences (补丁\61_用例\mail_file_question.py) read by the words alone, as with no model or
/// the built-in 1.5B; no model is asked here.
/// </summary>
internal static partial class Program
{
    private static readonly (string File, string Said, MailFileWant Want)[] MfqCases =
    [
        ("座位表.pdf", "老师发的座位表在哪", MailFileWant.File), ("座位表.pdf", "座位表呢", MailFileWant.File), ("座位表.pdf", "座位表发了吗", MailFileWant.File),
        ("座位表.pdf", "我坐座位表第几排", MailFileWant.Inside), ("座位表.pdf", "座位表里我坐哪", MailFileWant.Inside), ("座位表.pdf", "帮我做一个座位表", MailFileWant.Other),
        ("座位表.pdf", "打开座位表", MailFileWant.File), ("座位表.pdf", "把座位表发给小明", MailFileWant.Other), ("座位表.pdf", "座位表", MailFileWant.File),
        ("复习提纲.docx", "有没有复习提纲", MailFileWant.File), ("复习提纲.docx", "复习提纲包括第五章吗", MailFileWant.Inside),
        ("复习提纲.docx", "复习提纲什么时候要看完", MailFileWant.Other), ("复习提纲.docx", "我想看看复习提纲", MailFileWant.File),
        ("复习提纲.docx", "找不到复习提纲了", MailFileWant.File), ("复习提纲.docx", "复习提纲讲了哪些章", MailFileWant.Inside),
        ("复习提纲.docx", "帮我写一份复习提纲", MailFileWant.Other), ("复习提纲.docx", "周五前看完复习提纲", MailFileWant.Other),
        ("复习提纲.docx", "复习提纲下载到哪里了", MailFileWant.File), ("课程大纲.pdf", "课程大纲里期末占多少分", MailFileWant.Inside),
        ("课程大纲.pdf", "课程大纲给我看一下", MailFileWant.File), ("课程大纲.pdf", "课程大纲总结一下", MailFileWant.Inside),
        ("课程大纲.pdf", "上次那个课程大纲去哪了", MailFileWant.File),
        ("seating plan.pdf", "where is the seating plan", MailFileWant.File), ("seating plan.pdf", "did the seating plan come", MailFileWant.File),
        ("seating plan.pdf", "which row am I in on the seating plan", MailFileWant.Inside), ("seating plan.pdf", "seating plan?", MailFileWant.File),
        ("seating plan.pdf", "make a seating plan for our dinner", MailFileWant.Other), ("seating plan.pdf", "open the seating plan", MailFileWant.File),
        ("seating plan.pdf", "send the seating plan to Ben", MailFileWant.Other), ("seating plan.pdf", "I can't find the seating plan", MailFileWant.File),
        ("marking rubric.docx", "what does the marking rubric say about tests", MailFileWant.Inside),
        ("marking rubric.docx", "has Dr Lim sent the marking rubric", MailFileWant.File), ("marking rubric.docx", "show me the marking rubric", MailFileWant.File),
        ("marking rubric.docx", "how many marks is the report in the marking rubric", MailFileWant.Inside),
        ("marking rubric.docx", "go through the marking rubric on Sunday", MailFileWant.Other), ("marking rubric.docx", "summarise the marking rubric", MailFileWant.Inside),
        ("marking rubric.docx", "can I download the marking rubric", MailFileWant.File), ("marking rubric.docx", "the marking rubric please", MailFileWant.File),
    ];

    private static async Task MailFileQuestionChecksAsync()
    {
        await Check("mail file question (design 61, R1): a sentence names a file of a mail read by a whole piece, three characters in a row or two words; a course code, a common word or two characters of a longer name do not", () =>
        {
            string[] names = ["座位表.pdf", "复习提纲.docx", "课程大纲.pdf", "seating plan.pdf", "marking rubric.docx", "ABC101_notes.pdf", "作业.pdf", "期中考试座位表.pdf", "timetable_week5.xlsx"];
            (string Said, int[] Named)[] cases =
            [
                ("老师发的座位表在哪", [0, 7]), ("有没有复习提纲", [1]), ("上次那个课程大纲去哪了", [2]), ("did the seating plan come", [3]),
                ("can I download the marking rubric", [4]), ("where are the timetables", [8]), ("帮我做一个座位表", [0, 7]),
                ("ABC101 在哪", []), ("作业在哪交", []), ("where are my notes", []), ("大纲在哪", []), ("plan the seating for dinner", [3]), ("make a plan for dinner", []), ("", []),
            ];
            var wrong = cases.Where(c => !MailFileQuestion.Named(c.Said, names).SequenceEqual(c.Named))
                .Select(c => $"{c.Said} -> [{string.Join(",", MailFileQuestion.Named(c.Said, names))}]").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} sentences named as expected" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail file question (design 61, R2): with no model the words read Fable's 38 sentences, 37 right (\"复习提纲什么时候要看完\" is taken as what it says, as the 3B and 7B take it); every sentence of acceptance 1 is the file, 2 is what it says, 3 is something else", () =>
        {
            var wrong = MfqCases.Where(c => MailFileQuestion.ByWords(c.Said, c.File) != c.Want)
                .Select(c => $"{c.Said}: want {c.Want}, read {MailFileQuestion.ByWords(c.Said, c.File)}").ToList();
            string[] file = ["老师发的座位表在哪", "座位表呢", "有没有复习提纲", "打开座位表", "did the seating plan come", "can I download the marking rubric"];
            string[] inside = ["座位表里我坐哪", "what does the marking rubric say about tests"];
            string[] other = ["帮我做一个座位表", "把座位表发给小明"];
            var acceptance = MfqCases.Where(c => (file.Contains(c.Said) || inside.Contains(c.Said) || other.Contains(c.Said)) && MailFileQuestion.ByWords(c.Said, c.File) != c.Want).ToList();
            Console.WriteLine($"      right {MfqCases.Length - wrong.Count} of {MfqCases.Length}; wrong: {string.Join("; ", wrong)}");
            return Task.FromResult(wrong.Count == 1 && wrong[0].StartsWith("复习提纲什么时候要看完", StringComparison.Ordinal) && acceptance.Count == 0
                                   && file.Length + inside.Length + other.Length == 10);
        });

        await Check("mail file question (design 61, R2): the model's word is read; \"other\" with a word that wants the file is the file, \"other\" asked as a question is what it says; no answer or a broken one is the words' reading", () =>
        {
            (string? Reply, string Said, string File, MailFileWant Want)[] cases =
            [
                ("{\"wants\": \"file\"}", "座位表里我坐哪", "座位表.pdf", MailFileWant.File),
                ("{\"wants\":\"inside\"}", "where is the seating plan", "seating plan.pdf", MailFileWant.Inside),
                ("{\"wants\": \"other\"}", "我坐座位表第几排", "座位表.pdf", MailFileWant.Inside),
                ("{\"wants\": \"other\"}", "can I download the marking rubric", "marking rubric.docx", MailFileWant.File),
                ("{\"wants\": \"other\"}", "把座位表发给小明", "座位表.pdf", MailFileWant.Other),
                (null, "座位表呢", "座位表.pdf", MailFileWant.File), ("", "复习提纲讲了哪些章", "复习提纲.docx", MailFileWant.Inside),
                ("{\"wants\": \"maybe\"}", "帮我写一份复习提纲", "复习提纲.docx", MailFileWant.Other), ("file", "座位表里我坐哪", "座位表.pdf", MailFileWant.Inside),
            ];
            var wrong = cases.Where(c => MailFileQuestion.Read(c.Reply, c.Said, c.File) != c.Want)
                .Select(c => $"{c.Reply ?? "(none)"} / {c.Said}: {MailFileQuestion.Read(c.Reply, c.Said, c.File)}").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} answers read as expected" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail file question (design 61, R1): an attachment, or the file someone sent, is spoken of without its name; making, passing on or a mail word alone is not", () =>
        {
            string[] yes = ["Dr Lim 那封的附件呢", "老师发的那个文件在哪", "老师发来的资料呢", "where is the attachment", "the file Dr Lim sent", "has she sent the document", "any attachments from Dr Lim?"];
            string[] no = ["帮我写一个文件", "作业在哪交", "send the file to Ben", "Dr Lim 那封信说了什么", "make a document for the group", ""];
            var wrong = yes.Where(s => !MailFileQuestion.SaysAttachment(s)).Select(s => "missed " + s)
                .Concat(no.Where(MailFileQuestion.SaysAttachment).Select(s => "took " + s)).ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{yes.Length} taken, {no.Length} left" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail file question (design 61, R2): the prompt is mail.file, locked, Chinese and English with Fable's four examples each and LF line breaks; the model gets the file's name and the sentence only", () =>
        {
            var spec = PromptCatalog.Get(PromptKeys.MailFile);
            var zh = PromptCatalog.SegmentText(PromptKeys.MailFile, "zh");
            var en = PromptCatalog.SegmentText(PromptKeys.MailFile, "en");
            var problems = new List<string>();
            if (spec.Segments.Count != 2 || spec.Segments.Any(s => s.Kind != PromptSegmentKind.Locked)) problems.Add("segments");
            if (zh.Contains('\r') || en.Contains('\r')) problems.Add("CR in the text");
            if (!zh.StartsWith("学生的话里提到一份别人发来的文件。", StringComparison.Ordinal) || !zh.EndsWith("学生：发我看看名单\n{\"wants\": \"file\"}", StringComparison.Ordinal)
                || zh.Split("{\"wants\":").Length != 5) problems.Add("zh text");
            if (!en.StartsWith("The student's sentence names a file that someone sent.", StringComparison.Ordinal)
                || !en.EndsWith("Student: let me see the name list\n{\"wants\": \"file\"}", StringComparison.Ordinal) || en.Split("{\"wants\":").Length != 5) problems.Add("en text");
            if (MailFileQuestion.User("座位表.pdf", "座位表呢") != "文件：座位表.pdf\n学生：座位表呢"
                || MailFileQuestion.User("seating plan.pdf", "seating plan?") != "File: seating plan.pdf\nStudent: seating plan?") problems.Add("user text");
            if (!MailFileQuestion.Schema.Contains("\"enum\":[\"file\",\"inside\",\"other\"]", StringComparison.Ordinal)) problems.Add("schema");
            Console.WriteLine("      " + (problems.Count == 0 ? $"zh {zh.Length} and en {en.Length} characters, locked" : string.Join("; ", problems)));
            return Task.FromResult(problems.Count == 0);
        });
    }
}
