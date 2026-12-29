using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 46, 2-4 R4 and R5: which sentences define a term. The practice questions (design 47, 3-1) use the same rule.</summary>
internal static partial class Program
{
    private static async Task DefinitionSentenceChecks()
    {
        await Check("definitions: sentences that define a term give the term as written", () =>
        {
            var known = new HashSet<string>(new[] { "stakeholder", "use case diagram", "stack" }.Select(DefinitionSentences.Form));
            (string Sentence, string Term)[] table =
            [
                ("A use case is defined as a sequence of actions that a system performs for an actor.", "use case"),
                ("Requirements elicitation is defined as the process of finding out what the users need.", "Requirements elicitation"),
                ("In UML, an actor is defined as anyone or anything outside the system that uses it.", "actor"),
                ("Unified Modeling Language (UML) is formally defined as a notation for describing software.", "Unified Modeling Language"),
                ("The process of removing duplicate data is called normalisation.", "normalisation"),
                ("The first element that will be removed is called the top of the stack.", "top of the stack"),
                ("A queue in which both ends can be used is called a deque, and it is rarely needed.", "deque"),
                ("The person who pays for the system is also called the client because the contract is theirs.", "client"),
                ("Cohesion refers to how closely the parts of one module belong together.", "Cohesion"),
                ("The term coupling refers to how much one module depends on another.", "coupling"),
                ("Non-functional requirements refer to the qualities a system must have.", "Non-functional requirements"),
                ("A stakeholder is a person who has an interest in the system, or a group that is affected by it.", "stakeholder"),
                ("A stack is a list that is read from one end only.", "stack"),
                ("需求获取是指通过访谈、观察等办法弄清用户要什么。", "需求获取"),
                ("在软件工程中，耦合是指模块之间互相依赖的程度。", "耦合"),
                ("所谓内聚，就是一个模块内部各部分联系的紧密程度。", "内聚"),
                ("所谓黑盒测试就是只看输入和输出的测试。", "黑盒测试"),
                ("把重复的数据去掉的过程称为规范化。", "规范化"),
                ("先进后出的线性表被称为「栈」，常用来保存返回地址。", "栈结构"),
                ("使用系统的人或者别的系统称为参与者，画成一个小人。", "参与者"),
                ("统一建模语言（UML）是指描述软件的一套图。", "统一建模语言"),
            ];
            var wrong = new List<string>();
            foreach (var (sentence, term) in table)
            {
                var got = DefinitionSentences.Of(sentence, known)?.Term;
                // one Chinese character is too short to be a term here: 「栈」 gives none
                var want = term == "栈结构" ? null : term;
                if (got != want) wrong.Add($"{sentence} → {got ?? "none"}, not {want ?? "none"}");
            }

            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("definitions: sentences that only look like one give none", () =>
        {
            var known = new HashSet<string>(new[] { "stack", "queue" }.Select(DefinitionSentences.Form));
            string[] table =
            [
                "The function is called twice before the loop ends.", "This method is called by the scheduler every second.", "push is called when an element is added.",
                "The figure refers to the previous example.", "Section 3 refers to the ordering system.", "This refers to the diagram on page 4.", "It is defined as follows.",
                "These are defined as constants in the header file.", "Tom is a student who asked for a password reset.", "The library is a building that opens at nine.",
                "What is a use case?", "Is a stack defined as a list?", "The report refers to three interviews.", "She was called to the office.", "Students are called on in turn.",
                "The value of x is defined as follows.",
                "这是指上一章的例子。", "图 3 是指订单系统。", "称为什么都可以。", "它是指前面说的那种情况。", "这种做法被称为什么？", "老师说的是指第三题。", "栈的操作有压入和弹出。",
            ];
            var wrong = table.Where(s => DefinitionSentences.Of(s, known) is not null).Select(s => $"{s} → {DefinitionSentences.Of(s, known)!.Term}").ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("definitions: \"is a … that\" counts only for a term already known, and one term keeps three sentences", () =>
        {
            const string s = "A stack is a list that is read from one end only.";
            var repeated = Enumerable.Range(1, 5).Select(i => $"Cohesion refers to idea {i} of the lecture.").Append("Cohesions refer to one more idea.").Append("Coupling refers to dependence.").ToList();
            var found = DefinitionSentences.In(repeated);
            var ok = DefinitionSentences.Of(s) is null && DefinitionSentences.Of(s, new HashSet<string> { DefinitionSentences.Form("Stacks") })?.Term == "stack"
                     && found.Count == 4 && found.Count(d => DefinitionSentences.Form(d.Term) == "cohesion") == DefinitionSentences.PerTerm;
            return Task.FromResult(ok);
        });

        await Check("definitions: one form for plural, spelling, hyphen, case and width; names written with their short form are a pair", () =>
        {
            (string A, string B)[] same =
            [
                ("Use Cases", "use case"), ("modeling", "Modelling"), ("normalisation", "Normalization"), ("behaviours", "behavior"), ("non-functional requirement", "Non functional requirements"),
                ("ＵＭＬ", "uml"), ("class diagrams", "class diagram"), ("classes", "class"), ("Data centre", "data centers"),
            ];
            var wrong = same.Where(p => DefinitionSentences.Form(p.A) != DefinitionSentences.Form(p.B)).Select(p => $"{p.A} / {p.B}: {DefinitionSentences.Form(p.A)} / {DefinitionSentences.Form(p.B)}").ToList();
            if (DefinitionSentences.Form("stack") == DefinitionSentences.Form("queue") || DefinitionSentences.Form("C++") == DefinitionSentences.Form("C")) wrong.Add("different terms share a form");
            var pairs = DefinitionSentences.Pairs("The Unified Modeling Language (UML) is used here. An ERD (Entity Relationship Diagram) shows data. 统一建模语言（UML）很常用。"
                                                  + " The last-in first-out rule (LIFO) applies. See the notes (PDF) and the model answer (page 3).");
            var got = string.Join("; ", pairs.Select(p => p.Full + "=" + p.Short));
            const string want = "Unified Modeling Language=UML; 统一建模语言=UML; Entity Relationship Diagram=ERD";
            if (!want.Split("; ").All(w => got.Contains(w, StringComparison.Ordinal)) || got.Contains("PDF", StringComparison.Ordinal)) wrong.Add("pairs: " + got);
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });
    }
}
