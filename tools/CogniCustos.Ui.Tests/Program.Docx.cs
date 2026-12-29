using System.IO.Compression;
using System.Xml.Linq;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 33, 5.3 a and b: the hand-written .docx package (N3), checked without Word.</summary>
internal static partial class Program
{
    private static readonly XNamespace W = DocxWriter.WordNs;

    /// <summary>5.3 a: the package opens, has exactly the parts of the writer in order, each part is XML, the links resolve, the styles exist,
    /// and the paragraphs' text joined is the input. Returns the paragraphs' text for further checks.</summary>
    internal static List<string> CheckDocx(byte[] bytes, IReadOnlyList<DocxBlock> blocks)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Check(names.SequenceEqual(DocxWriter.Parts), "parts: " + string.Join(", ", names));
        var parts = names.ToDictionary(n => n, n =>
        {
            using var s = zip.GetEntry(n)!.Open();
            return XDocument.Load(s);
        });
        var doc = parts["word/document.xml"];
        Check(doc.Root!.Name == W + "document" && doc.Root.Element(W + "body")?.Element(W + "sectPr") is not null, "document root, namespace or sectPr");
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        foreach (var o in parts["[Content_Types].xml"].Root!.Elements(types + "Override"))
            Check(names.Contains(o.Attribute("PartName")!.Value.TrimStart('/')), "an Override names a missing part");
        XNamespace rels = "http://schemas.openxmlformats.org/package/2006/relationships";
        Check(names.Contains(parts["_rels/.rels"].Root!.Element(rels + "Relationship")!.Attribute("Target")!.Value), "the package link");
        var links = parts["word/_rels/document.xml.rels"].Root!.Elements(rels + "Relationship").ToList();
        Check(links.Count == 2 && links.All(r => names.Contains("word/" + r.Attribute("Target")!.Value)) && links.Select(r => r.Attribute("Id")!.Value).Distinct().Count() == 2,
            "the styles and settings links");
        // 12-10 ruling: a current file, not one Word opens in compatibility mode
        var compat = parts["word/settings.xml"].Root!.Element(W + "compat")?.Element(W + "compatSetting");
        Check(compat?.Attribute(W + "name")?.Value == "compatibilityMode" && compat.Attribute(W + "val")?.Value == "15", "no compatibility mode 15 in settings.xml");
        var styleIds = parts["word/styles.xml"].Root!.Elements(W + "style").Select(s => s.Attribute(W + "styleId")!.Value).ToHashSet();
        foreach (var used in doc.Descendants(W + "pStyle").Select(p => p.Attribute(W + "val")!.Value))
            Check(styleIds.Contains(used), "style " + used + " is not in styles.xml");
        var paragraphs = doc.Root.Element(W + "body")!.Elements(W + "p")
            .Select(p => string.Concat(p.Descendants().Select(e => e.Name == W + "t" ? e.Value : e.Name == W + "br" ? "\n" : string.Empty)))
            .ToList();
        Check(paragraphs.Count == blocks.Count, $"{paragraphs.Count} paragraphs for {blocks.Count} blocks");
        for (var k = 0; k < Math.Min(paragraphs.Count, blocks.Count); k++)
        {
            var b = blocks[k];
            var expected = (b.Kind == DocxKind.List ? "• " : b.Kind == DocxKind.Step ? b.Number + ". " : string.Empty)
                           + (b.Kind == DocxKind.Code ? b.Text : StripBold(DocxWriter.XmlSafe(b.Text).Replace("\r\n", "\n").Replace('\r', '\n')));
            Check(paragraphs[k] == expected, $"paragraph {k + 1}: '{Short(paragraphs[k])}' is not '{Short(expected)}'");
        }

        return paragraphs;

        static string StripBold(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\*\*(?=\S)(.+?)(?<=\S)\*\*", "$1",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        static string Short(string s) => s.Length > 60 ? s[..60] + "…" : s;
    }

    private static void DocxTests()
    {
        Test("export_file_names_carry_the_result_and_each_type_writes_its_own_bytes", (vm, _) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
            vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.Approach)).GetAwaiter().GetResult();
            var flow = vm.Reader.Exchanges.Last();
            var bare = Path.GetFileNameWithoutExtension(flow.DocumentTitle);
            foreach (var c in Path.GetInvalidFileNameChars()) bare = bare.Replace(c, '_');
            Check(ReaderExport.FileName(flow) == flow.Question + "_" + bare + "_p" + flow.Page, $"the answer approach is offered as '{ReaderExport.FileName(flow)}'");
            var odd = new ReaderExchange(3, "中/英 对照?", "text") { ActionId = "c-1", DocumentTitle = "a?b.pdf" };
            Check(ReaderExport.FileName(odd) == "中_英 对照__a_b_p3", $"'{ReaderExport.FileName(odd)}'");
            var typed = new ReaderExchange(3, "what does this long question ask about the page?", "text") { Typed = true, DocumentTitle = "f.pdf" };
            Check(ReaderExport.FileName(typed) == Localization.Localizer.Get("Reader.Export.FileName") + "_f_p3", $"'{ReaderExport.FileName(typed)}'");
            var day = new DateTime(2026, 12, 23);
            var docx = ReaderExport.FileBytes(flow, "x.DOCX", day);
            CheckDocx(docx, ReaderDocx.Blocks(flow, flow.ShowHighlights, day));
            string Text(string name) => new StreamReader(new MemoryStream(ReaderExport.FileBytes(flow, name, day))).ReadToEnd();
            Check(Text("x.md") == ReaderExport.Md(flow, day) && Text("x.txt") == ReaderExport.Txt(flow, day) && Text("no extension") == ReaderExport.Txt(flow, day)
                  && ReaderExport.FileBytes(flow, "x.txt", day)[0] == 0xEF, "a text type wrote something else, or its mark is gone");
            vm.Reader.Close();
        });

        Test("docx_has_the_five_parts_valid_xml_and_the_input_text", (_, _) =>
        {
            var blocks = new List<DocxBlock>
            {
                new(DocxKind.Title, "解释"),
                new(DocxKind.Source, "出自《ABC123_L3.pdf》第 2 页 · 2026-12-10"),
                new(DocxKind.Heading, "Stacks"),
                new(DocxKind.Body, "A stack is **last-in, first-out**.\nSecond line."),
                new(DocxKind.List, "Push", 0),
                new(DocxKind.List, "adds to the top", 1),
                new(DocxKind.List, "a detail", 2),
                new(DocxKind.Evidence, "依据：『Push adds an item to the top;』"),
                new(DocxKind.Step, "Write the start state", 0, 1),
                new(DocxKind.Label, "AI 归纳 · 1/1 条在第 2 页找到了依据"),
            };
            var bytes = DocxWriter.Write(blocks);
            CheckDocx(bytes, blocks);
            // 5.3 c: CC_DOCX_OUT keeps the samples for scripts\check-docx.ps1
            if (Environment.GetEnvironmentVariable("CC_DOCX_OUT") is { Length: > 0 } outDir) File.WriteAllBytes(Path.Combine(outDir, "sample.docx"), bytes);
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            using var s = zip.GetEntry("word/document.xml")!.Open();
            var doc = XDocument.Load(s);
            Check(doc.Descendants(W + "b").Count() == 1, "the bold pair did not make exactly one bold run");
            var indents = doc.Descendants(W + "ind").Select(i => i.Attribute(W + "left")!.Value).ToList();
            Check(indents.SequenceEqual(["360", "720", "1080", "360"]), "indents: " + string.Join(",", indents));
            Check(!zip.Entries.Any(e => e.FullName.StartsWith("docProps", StringComparison.Ordinal)), "docProps is in the package");
            var raw = new StreamReader(zip.GetEntry("word/document.xml")!.Open()).ReadToEnd();
            Check(!raw.StartsWith(((char)0xFEFF).ToString(), StringComparison.Ordinal), "the part starts with a BOM");
        });

        Test("docx_export_offers_txt_then_docx_and_writes_a_map_as_a_three_level_list", (vm, _) =>
        {
            var types = ReaderDocx.SaveTypes();
            Check(types.Count == 3 && types[0].Pattern == "*.txt" && types[1].Pattern == "*.docx" && types[2].Pattern == "*.md"
                  && types[1].Name == Localization.Localizer.Get("Reader.Docx.Type"), "save types: " + string.Join(", ", types.Select(t => t.Pattern)));
            vm.Reader.OpenPreview("demo.pdf");
            vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
            vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
            var map = vm.Reader.Exchanges.Last();
            PumpUntil(() => !map.IsLooking, "the map's look-up"); // design 27, R27: no label while it looks
            var blocks = ReaderDocx.Blocks(map, false, new DateTime(2026, 12, 10));
            CheckDocx(DocxWriter.Write(blocks), blocks);
            if (Environment.GetEnvironmentVariable("CC_DOCX_OUT") is { Length: > 0 } mapOut) File.WriteAllBytes(Path.Combine(mapOut, "demo-map.docx"), DocxWriter.Write(blocks));
            Check(blocks[0] is { Kind: DocxKind.Title } && blocks[0].Text == map.Question, "the title is not the action's name");
            Check(blocks[1].Kind == DocxKind.Source && blocks[1].Text.Contains("2026-12-10") && blocks[1].Text.Contains(map.Page.ToString()), "no D2 source line");
            var levels = blocks.Where(b => b.Kind == DocxKind.List).Select(b => b.Level).Distinct().OrderBy(l => l).ToList();
            Check(levels.SequenceEqual([0, 1, 2]), "map levels: " + string.Join(",", levels));
            Check(blocks.Count(b => b.Kind == DocxKind.List) == map.Map!.NodeCount, "not every node is a list item");
            Check(blocks[^1].Kind == DocxKind.Label && blocks[^1].Text == map.EvidenceLabel, $"the label is not last: {blocks[^1].Kind} '{blocks[^1].Text}' label '{map.EvidenceLabel}'");
            if (map.Excerpt.Length > 0) Check(blocks.Any(b => b.Text.StartsWith(Localization.Localizer.Get("Reader.Kb.Boxed"), StringComparison.Ordinal)), "no S5 line");

            vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.Explain)).GetAwaiter().GetResult();
            var text = vm.Reader.Exchanges.Last();
            PumpUntil(() => !text.IsLooking, "the explanation's look-up");
            var textBlocks = ReaderDocx.Blocks(text, true, new DateTime(2026, 12, 10));
            CheckDocx(DocxWriter.Write(textBlocks), textBlocks);
            if (Environment.GetEnvironmentVariable("CC_DOCX_OUT") is { Length: > 0 } textOut) File.WriteAllBytes(Path.Combine(textOut, "demo-explain.docx"), DocxWriter.Write(textBlocks));
            Check(textBlocks.Any(b => b.Kind == DocxKind.Body), "the explanation has no body paragraph");
            vm.Reader.Close();
        });

        // 7.3: a Chinese-interface sample too (the new D2 line and S5 in Chinese)
        Test("docx_export_in_the_chinese_interface", (vm, _) =>
        {
            var before = Localization.Localizer.Current;
            Localization.Localizer.SetLanguage(Localization.Localizer.Chinese);
            try
            {
                vm.Reader.OpenPreview("demo.pdf");
                vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
                vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
                var map = vm.Reader.Exchanges.Last();
                PumpUntil(() => !map.IsLooking, "the map's look-up");
                var blocks = ReaderDocx.Blocks(map, false, new DateTime(2026, 12, 10));
                var bytes = DocxWriter.Write(blocks);
                CheckDocx(bytes, blocks);
                Check(blocks[1].Text.StartsWith("出自《", StringComparison.Ordinal) && blocks[^1].Kind == DocxKind.Label, $"Chinese D2 or label: '{blocks[1].Text}'");
                if (Environment.GetEnvironmentVariable("CC_DOCX_OUT") is { Length: > 0 } outDir) File.WriteAllBytes(Path.Combine(outDir, "demo-map-zh.docx"), bytes);
                vm.Reader.Close();
            }
            finally
            {
                Localization.Localizer.SetLanguage(before);
            }
        });

        Test("docx_paragraphs_follow_the_result_lines", (_, _) =>
        {
            var p = ReaderDocx.Paragraphs("# Topic\n\n- one\n  - two\n    - three\n      - four\n1. first step\n2) second\n1.5 GB is not a step\n```\ncode line\n```\n**bold** text");
            var kinds = string.Join(",", p.Select(b => b.Kind + ":" + b.Level + ":" + b.Number));
            Check(kinds == "Heading:0:0,List:0:0,List:1:0,List:2:0,List:2:0,Step:0:1,Step:0:2,Body:0:0,Code:0:0,Body:0:0", kinds);
            Check(p[^1].Text == "**bold** text" && p[^3].Text == "1.5 GB is not a step", "bold marks or the number line changed");
            // code stays as written: its comment is not a heading, its spaces and ** stay, an answer cut off inside it keeps it
            var code = ReaderDocx.Paragraphs("before\n```python\n# not a heading\ndef f(a):\n    return a ** 2 ** 2\n\n- x\n");
            Check(code.Count == 2 && code[1] == new DocxBlock(DocxKind.Code, "# not a heading\ndef f(a):\n    return a ** 2 ** 2\n\n- x\n"), string.Join(" | ", code));
            var bytes = DocxWriter.Write(code);
            CheckDocx(bytes, code);
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            using var part = zip.GetEntry("word/document.xml")!.Open();
            var written = XDocument.Load(part);
            Check(!written.Descendants(W + "b").Any() && written.Descendants(W + "rFonts").Any(f => f.Attribute(W + "ascii")!.Value == "Consolas"),
                "the code is bold or not in a fixed-width font");
        });

        Test("docx_survives_hard_text", (_, _) =>
        {
            var lone = ((char)0xD800).ToString();
            List<List<DocxBlock>> cases =
            [
                [new(DocxKind.Body, "& < > \" ' ]]> <w:t>")],
                [new(DocxKind.Body, "emoji " + char.ConvertFromUtf32(0x1F600) + " 表情")],
                [new(DocxKind.Body, "nul" + (char)0 + "bell" + (char)7 + "end" + (char)0xFFFE + (char)0xFFFF)],
                [new(DocxKind.Body, "lone " + lone + " surrogate " + (char)0xDC00)],
                [new(DocxKind.Body, string.Concat(Enumerable.Repeat("一段很长的文字。", 1250)))],
                [],
                [new(DocxKind.Body, "**unpaired bold and ** half")],
            ];
            var index = 0;
            foreach (var blocks in cases)
            {
                var bytes = DocxWriter.Write(blocks);
                if (Environment.GetEnvironmentVariable("CC_DOCX_OUT") is { Length: > 0 } outDir) File.WriteAllBytes(Path.Combine(outDir, $"hard{++index}.docx"), bytes);
                var paragraphs = CheckDocx(bytes, blocks);
                foreach (var p in paragraphs)
                    Check(!p.Any(c => (c < 0x20 && c != '\t' && c != '\n') || char.IsSurrogate(c) && !p.Contains(char.ConvertFromUtf32(0x1F600))),
                        "a character XML 1.0 does not allow got through");
            }
        });
    }
}
