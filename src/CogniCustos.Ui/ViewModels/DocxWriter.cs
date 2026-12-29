using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 33, R33: the kinds of paragraph a .docx export has.</summary>
public enum DocxKind
{
    /// <summary>Heading1: the action's name.</summary>
    Title,

    /// <summary>Heading2: a <c>#</c> line of the result.</summary>
    Heading,

    Body,

    /// <summary>"• " in front, left indent 360 × (level + 1), levels 0 to 2.</summary>
    List,

    /// <summary>"N. " in front.</summary>
    Step,

    /// <summary>The source line (D2), 9 pt grey.</summary>
    Source,

    /// <summary>The label line, 9 pt grey.</summary>
    Label,

    /// <summary>A supporting sentence after its item, 9 pt grey, left indent 360.</summary>
    Evidence,

    /// <summary>A fenced block of the result, as written: its own spaces and lines, a fixed-width font, <c>**</c> is not bold.</summary>
    Code,
}

/// <summary>One paragraph; paired <c>**X**</c> in <see cref="Text"/> is bold, a line break stays a break in the paragraph.</summary>
public sealed record DocxBlock(DocxKind Kind, string Text, int Level = 0, int Number = 0);

/// <summary>
/// Design 33, R30–R38 (N3): a Word document written by hand, with no package: the five parts of R31 and the settings
/// part (12-10 ruling: Word opens it as a current file, not in compatibility mode) in a fixed order, no document
/// properties (no author, no computer name), no numbering part, no pictures. UTF-8 without a BOM.
/// </summary>
public static class DocxWriter
{
    public const string WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string TypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string RelBase = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>R31: the part names, in the order they are written.</summary>
    public static readonly IReadOnlyList<string> Parts =
        ["[Content_Types].xml", "_rels/.rels", "word/document.xml", "word/styles.xml", "word/_rels/document.xml.rels", "word/settings.xml"];

    /// <summary>What Word 2013 and later write for a new file; without it Word says 「兼容性模式」.</summary>
    public const string CompatibilityMode = "15";

    private static readonly Regex Bold = new(@"\*\*(?=\S)(.+?)(?<=\S)\*\*", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary>R38: the whole package in memory, ready to be written in one go.</summary>
    public static byte[] Write(IReadOnlyList<DocxBlock> blocks)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part(zip, Parts[0], ContentTypes);
            Part(zip, Parts[1], w => Relationships(w, ("officeDocument", "word/document.xml")));
            Part(zip, Parts[2], w => Document(w, blocks));
            Part(zip, Parts[3], Styles);
            Part(zip, Parts[4], w => Relationships(w, ("styles", "styles.xml"), ("settings", "settings.xml")));
            Part(zip, Parts[5], Settings);
        }

        return memory.ToArray();
    }

    /// <summary>
    /// R34: what XML 1.0 does not allow goes: control characters other than tab, line feed and carriage return, a
    /// surrogate without its pair, U+FFFE and U+FFFF.
    /// </summary>
    public static string XmlSafe(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var result = new StringBuilder(text.Length);
        for (var k = 0; k < text.Length; k++)
        {
            var c = text[k];
            if (char.IsHighSurrogate(c))
            {
                if (k + 1 < text.Length && char.IsLowSurrogate(text[k + 1]))
                {
                    result.Append(c).Append(text[k + 1]);
                    k++;
                }

                continue;
            }

            if (char.IsLowSurrogate(c)) continue;
            if (c < 0x20 && c != '\t' && c != '\n' && c != '\r') continue;
            if (c is '\uFFFE' or '\uFFFF') continue;
            result.Append(c);
        }

        return result.ToString();
    }

    private static void Part(ZipArchive zip, string name, Action<XmlWriter> body)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false });
        writer.WriteStartDocument(true);
        body(writer);
        writer.WriteEndDocument();
    }

    private static void ContentTypes(XmlWriter w)
    {
        w.WriteStartElement("Types", TypesNs);
        Default(w, "rels", "application/vnd.openxmlformats-package.relationships+xml");
        Default(w, "xml", "application/xml");
        Override(w, "/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml");
        Override(w, "/word/styles.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml");
        Override(w, "/word/settings.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.settings+xml");
        w.WriteEndElement();

        static void Default(XmlWriter w, string extension, string type)
        {
            w.WriteStartElement("Default", TypesNs);
            w.WriteAttributeString("Extension", extension);
            w.WriteAttributeString("ContentType", type);
            w.WriteEndElement();
        }

        static void Override(XmlWriter w, string part, string type)
        {
            w.WriteStartElement("Override", TypesNs);
            w.WriteAttributeString("PartName", part);
            w.WriteAttributeString("ContentType", type);
            w.WriteEndElement();
        }
    }

    private static void Relationships(XmlWriter w, params (string Type, string Target)[] links)
    {
        w.WriteStartElement("Relationships", PackageRelNs);
        for (var k = 0; k < links.Length; k++)
        {
            w.WriteStartElement("Relationship", PackageRelNs);
            w.WriteAttributeString("Id", "rId" + (k + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            w.WriteAttributeString("Type", RelBase + links[k].Type);
            w.WriteAttributeString("Target", links[k].Target);
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    private static void Settings(XmlWriter w)
    {
        w.WriteStartElement("w", "settings", WordNs);
        w.WriteStartElement("w", "compat", WordNs);
        Empty(w, "compatSetting", ("name", "compatibilityMode"), ("uri", "http://schemas.microsoft.com/office/word"), ("val", CompatibilityMode));
        w.WriteEndElement();
        w.WriteEndElement();
    }

    private static void Document(XmlWriter w, IReadOnlyList<DocxBlock> blocks)
    {
        w.WriteStartElement("w", "document", WordNs);
        w.WriteStartElement("w", "body", WordNs);
        foreach (var block in blocks) Paragraph(w, block);

        // A4, all four margins 1440 (one inch)
        w.WriteStartElement("w", "sectPr", WordNs);
        Empty(w, "pgSz", ("w", "11906"), ("h", "16838"));
        Empty(w, "pgMar", ("top", "1440"), ("right", "1440"), ("bottom", "1440"), ("left", "1440"), ("header", "708"), ("footer", "708"), ("gutter", "0"));
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndElement();
    }

    private static void Paragraph(XmlWriter w, DocxBlock block)
    {
        var text = XmlSafe(block.Text).Replace("\r\n", "\n").Replace('\r', '\n');
        var prefix = block.Kind switch
        {
            DocxKind.List => "• ",
            DocxKind.Step => block.Number + ". ",
            _ => string.Empty,
        };
        var small = block.Kind is DocxKind.Source or DocxKind.Label or DocxKind.Evidence;
        var indent = block.Kind switch
        {
            DocxKind.List => 360 * (Math.Clamp(block.Level, 0, 2) + 1),
            DocxKind.Evidence => 360,
            _ => 0,
        };
        var style = block.Kind switch
        {
            DocxKind.Title => "Heading1",
            DocxKind.Heading => "Heading2",
            _ => null,
        };

        w.WriteStartElement("w", "p", WordNs);
        if (style is not null || indent > 0)
        {
            w.WriteStartElement("w", "pPr", WordNs);
            if (style is not null) Empty(w, "pStyle", ("val", style));
            if (indent > 0) Empty(w, "ind", ("left", indent.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            w.WriteEndElement();
        }

        if (block.Kind == DocxKind.Code)
        {
            Run(w, text.Replace("\t", "    "), false, false, code: true);
            w.WriteEndElement();
            return;
        }

        if (prefix.Length > 0) Run(w, prefix, false, small);
        var at = 0;
        foreach (Match bold in Bold.Matches(text))
        {
            if (bold.Index > at) Run(w, text[at..bold.Index], false, small);
            Run(w, bold.Groups[1].Value, true, small);
            at = bold.Index + bold.Length;
        }

        if (at < text.Length) Run(w, text[at..], false, small);
        w.WriteEndElement();
    }

    /// <summary>R33–R34: one run; its only property is bold (the small grey of the source, label and evidence lines, and the font of code, aside).</summary>
    private static void Run(XmlWriter w, string text, bool bold, bool small, bool code = false)
    {
        w.WriteStartElement("w", "r", WordNs);
        if (bold || small || code)
        {
            w.WriteStartElement("w", "rPr", WordNs);
            if (code) Empty(w, "rFonts", ("ascii", "Consolas"), ("hAnsi", "Consolas"), ("eastAsia", "Microsoft YaHei"), ("cs", "Consolas"));
            if (bold) Empty(w, "b");
            if (small)
            {
                Empty(w, "color", ("val", "666666"));
                Empty(w, "sz", ("val", "18"));
            }

            w.WriteEndElement();
        }

        var lines = text.Split('\n');
        for (var k = 0; k < lines.Length; k++)
        {
            if (k > 0) Empty(w, "br");
            if (lines[k].Length == 0) continue;
            w.WriteStartElement("w", "t", WordNs);
            w.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
            w.WriteString(lines[k]);
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    private static void Styles(XmlWriter w)
    {
        w.WriteStartElement("w", "styles", WordNs);
        w.WriteStartElement("w", "docDefaults", WordNs);
        w.WriteStartElement("w", "rPrDefault", WordNs);
        w.WriteStartElement("w", "rPr", WordNs);
        Empty(w, "rFonts", ("ascii", "Calibri"), ("hAnsi", "Calibri"), ("eastAsia", "Microsoft YaHei"), ("cs", "Calibri"));
        Empty(w, "sz", ("val", "22"));
        Empty(w, "szCs", ("val", "22"));
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteStartElement("w", "pPrDefault", WordNs);
        w.WriteStartElement("w", "pPr", WordNs);
        Empty(w, "spacing", ("after", "120"), ("line", "276"), ("lineRule", "auto"));
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteStartElement("w", "style", WordNs);
        w.WriteAttributeString("w", "type", WordNs, "paragraph");
        w.WriteAttributeString("w", "default", WordNs, "1");
        w.WriteAttributeString("w", "styleId", WordNs, "Normal");
        Empty(w, "name", ("val", "Normal"));
        Empty(w, "qFormat");
        // Word (16) keeps its theme font for Chinese when the East Asian font is only in docDefaults; on Normal it is used
        w.WriteStartElement("w", "rPr", WordNs);
        Empty(w, "rFonts", ("ascii", "Calibri"), ("hAnsi", "Calibri"), ("eastAsia", "Microsoft YaHei"), ("cs", "Calibri"));
        w.WriteEndElement();
        w.WriteEndElement();

        Heading(w, "Heading1", "heading 1", "32", "0");
        Heading(w, "Heading2", "heading 2", "26", "1");
        w.WriteEndElement();

        static void Heading(XmlWriter w, string id, string name, string size, string outline)
        {
            w.WriteStartElement("w", "style", WordNs);
            w.WriteAttributeString("w", "type", WordNs, "paragraph");
            w.WriteAttributeString("w", "styleId", WordNs, id);
            Empty(w, "name", ("val", name));
            Empty(w, "basedOn", ("val", "Normal"));
            Empty(w, "next", ("val", "Normal"));
            Empty(w, "qFormat");
            w.WriteStartElement("w", "pPr", WordNs);
            Empty(w, "keepNext");
            Empty(w, "spacing", ("before", "240"), ("after", "120"));
            Empty(w, "outlineLvl", ("val", outline));
            w.WriteEndElement();
            w.WriteStartElement("w", "rPr", WordNs);
            Empty(w, "b");
            Empty(w, "sz", ("val", size));
            w.WriteEndElement();
            w.WriteEndElement();
        }
    }

    private static void Empty(XmlWriter w, string name, params (string Name, string Value)[] attributes)
    {
        w.WriteStartElement("w", name, WordNs);
        foreach (var (n, v) in attributes) w.WriteAttributeString("w", n, WordNs, v);
        w.WriteEndElement();
    }
}
