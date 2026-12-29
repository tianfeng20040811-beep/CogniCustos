using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// A short word right behind something a model explained: "shorter please", 「举个例子」, "I don't get it". The question was asked once more with the same pages of the material, and the small model gave
/// the same text again, three times running; the bigger one took it for a letter and refused (12-29). Here the model gets the text it wrote itself, and one plain wish.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private enum MoWish { Shorter, Simpler, Example }

    // what a model explained, the turn, the pages it used, and the question it answered
    private (string Text, int Turn, IReadOnlyList<AnswerSource> Sources, string Asked)? _moTold;

    // the last turn that wrote something for somebody: "shorter" behind a letter belongs to the letter
    private int _moLetter = -9;

    // the turn told what a pasted text says: "shorter" behind it has its own way (WorkNow.cs, R12)
    private int _moPasted = -9;

    // the sentence that was answered here
    private int _moGave = -1;

    private const string MoLeadZh = @"^\W*(?:(?:能不能|可不可以|可以|能|麻烦|请|你|再|帮我|给我|那|好|嗯|有没有|有)[，,\s]*)*", MoTailZh = @"(?:吗|吧|呗|呢|啊|行吗|好吗|可以吗|谢谢)*\W*$";

    private static readonly Regex
        MoShortZh = new(MoLeadZh + @"(?:(?:说|讲|写|弄|改|回答|概括|总结|解释)(?:得|的)?)?(?:再|更)?(?:(?:简?短|精简|简洁)(?:一|那么一)?[点些](?:儿)?(?:说|讲)?|太长了?|(?:用)?[一两1-2]句话(?:概括|总结|说|讲|解释)?(?:一下|完|清楚)?|长话短说|(?:概括|总结)(?:一下)?)" + MoTailZh, Loose),
        MoShortEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|and|now|a\s+(?:bit|little)|even|much|make|it|that|this|say|explain|put|keep|tell\s+me|give\s+me|that['’]?s|it['’]?s|too|a|the|an|one)[,\s]+)*(?:shorter|short|brief(?:er|ly)?|more\s+concise|concise(?:ly)?|long|in\s+(?:one|a|two|1|2)\s+(?:short\s+|simple\s+)?sentences?|in\s+short|sum\s+(?:it|that)\s+up|summari[sz]e\s+(?:it|that))(?:\s+(?:please|pls|version|answer|summary|thanks|for\s+me))*\W*$", Loose),
        MoShortMs = new(@"^\W*(?:(?:boleh|tolong|sila|buat|jadikan|terangkan|cakap|jawab|lagi|lebih|dengan|secara|dalam|terlalu)\s+)*(?:pendekkan|ringkaskan|pendek|ringkas|panjang|(?:satu|dua)\s+ayat)(?:\s+(?:lagi|sikit|sedikit|itu|sahaja|saja|boleh))*\W*$", Loose),
        MoSimpleZh = new(MoLeadZh + @"(?:(?:说|讲|解释)(?:得|的)?)?(?:再|更)?(?:(?:简单|通俗|容易|直白)(?:一)?[点些]?(?:儿)?(?:地)?(?:说|讲|解释)?(?:一下|一遍)?|用?(?:简单|通俗|大白话|白话|容易懂)的?(?:话|语言)?(?:说|讲|解释)?(?:一下|一遍)?)" + MoTailZh + @"|^\W*(?:我)?(?:还是|有点|好像)?(?:没|不|没有|看不|听不|没太|不太)(?:听|看|搞|弄|太)*(?:懂|明白|清楚)(?:了|诶|欸|哎|啊)?\W*$", Loose),
        MoSimpleEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|and|now|a\s+(?:bit|little)|even|much|make|it|that|this|say|explain|put|tell\s+me|again|sorry)[,\s]+)*(?:simpler|simple|easier|more\s+simply|simply|in\s+(?:simple|simpler|plain|easy|easier|other)\s+(?:words?|terms|english|language)|like\s+i['’]?m\s+(?:five|5|a\s+(?:kid|child|beginner)))(?:\s+(?:please|pls|for\s+me|again))*\W*$|^\W*(?:(?:sorry|hmm+|but|umm?)[,\s]+)*i\s+(?:still\s+)?(?:don['’]?t|do\s+not|didn['’]?t|cannot|can['’]?t)\s+(?:really\s+)?(?:get|understand|follow)(?:\s+(?:it|that|this|you))?\W*$", Loose),
        MoSimpleMs = new(@"^\W*(?:(?:boleh|tolong|sila|terangkan|jelaskan|cakap|lagi|lebih|dengan|secara|dalam|semula)\s+)*(?:mudah|senang|bahasa\s+(?:yang\s+)?mudah|perkataan\s+mudah)(?:\s+(?:lagi|sikit|sedikit|difaham|difahami|faham))*\W*$|^\W*saya\s+(?:masih\s+)?(?:tak|tidak|kurang)\s+(?:berapa\s+)?faham\W*$", Loose),
        MoExampleZh = new(MoLeadZh + @"(?:举|来|说|想要|要)?(?:我)?(?:[一几两]|个|些|点)*(?:具体|简单|生活中?|实际|真实|现实|别的|其他|另外|好懂)*(?:一点)?(?:的)?(?:[一几两]个)?(?:例子|栗子|实例|例)(?:来)?(?:说明|解释|讲)?(?:一下)?" + MoTailZh, Loose),
        MoExampleEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|do\s+you\s+have|is\s+there|are\s+there|ok(?:ay)?|and|now|show\s+me|show|give\s+me|give|got|any|an|a|one|some|another|more|real|simple|real[-\s]life|everyday|concrete|practical|with|for|by|i\s+(?:want|need))[,\s]+)*(?:examples?|instance)(?:\s+(?:please|pls|of\s+(?:it|that|this|one)|for\s+(?:it|that|this|me)|from\s+(?:real|daily|everyday)\s+life))*\W*$", Loose),
        MoExampleMs = new(@"^\W*(?:(?:boleh|tolong|sila|beri|berikan|bagi|bagikan|saya|satu|ada|tunjukkan|lagi)\s+)*contoh(?:nya)?(?:\s+(?:lain|lagi|mudah|itu|boleh|sebenar|satu))*\W*$", Loose),
        // "20%. The material says: …": the short form of it is what stands before the quoted line
        MoQuoted = new(@"^(?<a>[^\n]{1,90}?[。.])\s*(?:资料里写的是|The\s+material\s+says|Bahan\s+menyatakan)", Loose),
        MoSize = new(@"\btoo\s+short\b|\bterlalu\s+pendek\b|太(?:长|短|简单|难)了?呢\W*$|^\W*(?:and|what\s+(?:if|about)|if)\b.*\btoo\s+(?:long|short|simple|easy)\b|\btoo\s+(?:long|simple|easy)\s*\?\W*$", Loose),
        MoOfText = new(@"\bthe\s+(?:text|passage|explanation|description)\b|这段(?:文字|话|描述)|上(?:面的?|述)(?:文字|话|内容)|\bteks\s+(?:itu|ini|tersebut)\b", Loose),
        MoInto = new(@"\b(?:in|into|to)\s+(?:chinese|english|malay|mandarin)\b|(?:用|换成|说成|改成|翻成)(?:中文|英文|英语|汉语|华文|华语|马来文|马来语)|\bdalam\s+(?:bahasa\s+)?(?:inggeris|cina|melayu)\b", Loose),
        MoWrites = new(@"写|拟|起草|回复|回信|翻译|译成|润色|改写|消息|短信|邮件|作文|\b(?:write|draft|compose|reply|message|text|note|letter|e-?mail|mail|translate|rewrite|reword|polish|essay|tulis|tuliskan|karang|mesej|terjemah\w*|balas)\b", Loose);

    private static (MoWish Wish, string Tongue)? MoKind(string said)
    {
        // 「太长呢」, "and too short?": a size of the thing talked of, and no wish
        if (said.Length > 60 || said.Contains('\n') || StudyTurn.AsksSize(said) || MoSize.IsMatch(said)) return null;
        foreach (var (form, wish, tongue) in new[]
        {
            (MoShortZh, MoWish.Shorter, "zh"), (MoShortEn, MoWish.Shorter, "en"), (MoShortMs, MoWish.Shorter, "ms"), (MoExampleZh, MoWish.Example, "zh"), (MoExampleEn, MoWish.Example, "en"),
            (MoExampleMs, MoWish.Example, "ms"), (MoSimpleZh, MoWish.Simpler, "zh"), (MoSimpleEn, MoWish.Simpler, "en"), (MoSimpleMs, MoWish.Simpler, "ms")
        })
            if (form.IsMatch(said)) return (wish, tongue);
        return null;
    }

    /// <summary>What is wished, when the sentence stands right behind an explanation; null for anything else.</summary>
    private (MoWish Wish, string Tongue)? MoAbout(string said, int turn)
    {
        if (CurrentFrame is { Waiting: not "none" } || MoKind(said.Trim()) is not { } kind) return null;
        if (kind.Wish == MoWish.Shorter && _moPasted == turn) return null;
        if (kind.Wish == MoWish.Shorter && MoBare(turn) is not null) return kind;
        if (_moTold is not var (told, at, _, _) || at != turn) return null;
        // 「简单一点」, "an example" behind practice questions are about the questions
        return kind.Wish != MoWish.Shorter && told.Count(c => c is '?' or '？') >= 2 ? null : kind;
    }

    private string? MoBare(int turn) => _lastTold is var (told, at) && at == turn && MoQuoted.Match(told) is { Success: true } bare ? bare.Groups["a"].Value.Trim() : null;

    private void MoKeep(string typed, ChatReply reply)
    {
        if (reply.Route?.Basis is "frame-notice" or "text-back") _moPasted = _turnNo;
        if (MoWrites.IsMatch(typed) || _moLetter == _turnNo - 1 && MeantIs(MeaningReader.Text)) _moLetter = _turnNo;
        var asked = _moTold is var (_, at, _, before) && (at == _turnNo || at == _turnNo - 1 && (MoKind(typed) is not null || typed.Length <= 48 && MoInto.IsMatch(typed))) ? before : typed;
        _moTold = !reply.ByProgram && reply.Cards is null or { Count: 0 } && _moLetter != _turnNo && reply.Answer.Trim().Length >= 12 ? (reply.Answer.Trim(), _turnNo, reply.Sources, asked) : null;
    }

    private async Task<ChatReply?> MoreOfItAsync(string message, CancellationToken ct)
    {
        var typed = _rawSaid ?? message;
        if (MoAbout(typed, _turnNo - 1) is not var (wish, tongue)) return null;
        if (_moTold is not var (told, at, sources, asked) || at != _turnNo - 1) return wish == MoWish.Shorter && MoBare(_turnNo - 1) is { } bare ? Gave(bare, null, true, []) : null;
        if (OnDevice.Reasoning(Models) is not { } model) return null;
        // the shorter text stays in its language; what is said anew is in the student's
        var into = wish == MoWish.Shorter ? AnswerLanguage.IsMalayText(told) ? "ms" : AnswerLanguage.Of(told) : tongue;
        var whole = $"{(into == "zh" ? "学生的问题" : into == "ms" ? "Soalan pelajar" : "The student's question")}: {WorkNow.OneLine(asked, 160)}\n\n{(told.Length > 2400 ? told[..2400] : told)}";
        var system = into switch
        {
            "zh" => "你在帮一个学生学习。只输出要的那段话，不加标题，不加开头语，不提“这段话”。",
            "ms" => "Anda membantu seorang pelajar. Tulis hanya jawapan yang diminta, dalam Bahasa Melayu, tanpa tajuk dan tanpa ayat pembuka. Jangan sebut \"teks\".",
            _ => "You help a student to learn. Write only what is asked for, without a title and without an opening line. Do not speak of \"the text\"."
        };
        string Wish(bool again) => (wish, into) switch
        {
            (MoWish.Shorter, "zh") => $"把下面的回答缩短：只说最重要的意思，{(again ? "只用一句话" : "用一到两句话")}，不列点，不加新的内容。\n\n{whole}",
            (MoWish.Shorter, "ms") => $"Pendekkan jawapan di bawah. Nyatakan perkara yang paling penting sahaja dalam {(again ? "satu ayat" : "satu atau dua ayat")}, tanpa senarai dan tanpa perkara baharu.\n\n{whole}",
            (MoWish.Shorter, _) => $"Make the answer below much shorter. Say only its main point, in {(again ? "one short sentence" : "one or two sentences")}, without a list, and add nothing new.\n\n{whole}",
            (MoWish.Simpler, "zh") => $"学生没有听懂下面的回答。用最简单的话再讲一遍，像讲给第一次听的人，{(again ? "用两句话" : "用两到三句话")}，不列点。\n\n{whole}",
            (MoWish.Simpler, "ms") => $"Pelajar tidak faham jawapan di bawah. Terangkan perkara yang sama sekali lagi dengan perkataan yang paling mudah, dalam {(again ? "dua ayat" : "dua atau tiga ayat")}, tanpa senarai.\n\n{whole}",
            (MoWish.Simpler, _) => $"The student did not understand the answer below. Explain the same thing again in the simplest words, for somebody who hears of it for the first time, in {(again ? "two sentences" : "two or three sentences")}, without a list.\n\n{whole}",
            (_, "zh") => $"学生想要一个例子。针对学生的问题举一个具体的例子，以“比如”开头，用{(again ? "两句话" : "两到四句话")}。只说例子，不重复下面的回答，不讲步骤。\n\n{whole}",
            (_, "ms") => $"Pelajar mahukan satu contoh. Beri satu contoh yang nyata untuk soalan pelajar itu, bermula dengan \"Contohnya\", dalam {(again ? "dua ayat" : "dua hingga empat ayat")}. Beri contoh sahaja, jangan ulang jawapan di bawah.\n\n{whole}",
            _ => $"The student wants an example. Give one concrete example for the student's question. Begin with \"For example\" and use {(again ? "two sentences" : "two to four sentences")}. Give only the example, do not repeat the answer below, and do not list steps.\n\n{whole}"
        };
        (string Text, string By)? shorter = null, onTopic = null;
        for (var i = 0; i < 2; i++)
        {
            string text, by;
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(40));
                var came = await ModelCalls.CompleteAsync(model, system, Wish(i > 0), limit.Token).ConfigureAwait(false);
                by = came.ServedBy.Id;
                text = AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log?.Invoke("more of it: " + ex.GetType().Name);
                break;
            }

            text = TextLoop.Cut(text.Trim().Trim('"', '“', '”').Trim());
            Log?.Invoke($"more of it ({wish}): {WorkNow.OneLine(text, 240)}");
            if (text.Length < 6 || text[0] is '{' or '[' || (into == "zh" ? !text.Any(SearchTerms.IsCjk) : text.Count(SearchTerms.IsCjk) > 4 || AnswerLanguage.IsMalayText(text) != (into == "ms"))) continue;
            if (wish == MoWish.Shorter && text.Length < told.Length && (shorter is not var (least, _) || text.Length < least.Length)) shorter = (text, by);
            if (i == 0 && MoOfText.IsMatch(text) && !MoOfText.IsMatch(asked)) continue;
            if (wish != MoWish.Shorter && MoSame(text, told) < 0.95) onTopic ??= (text, by);
            if (wish == MoWish.Shorter ? text.Length > Math.Max(into == "zh" ? 40 : 100, told.Length * 6 / 10) : MoSame(text, told) > 0.5) continue;
            return Gave(text, by, false, sources);
        }

        // much of it stood there already, and it still speaks of what was asked: a page of the guide would not
        if ((shorter ?? onTopic) is var (given, from)) return Gave(given, from, false, sources);
        // the model did not manage it: the first sentence of what it said before is what matters most
        return wish == MoWish.Shorter && MoFirst(told) is { } first ? Gave(first, null, true, sources) : null;

        ChatReply Gave(string text, string? by, bool byProgram, IReadOnlyList<AnswerSource> pages)
        {
            _moGave = _sentenceFrom;
            if (CurrentFrame is { } idle) idle.Idle++;
            Remember(typed, text, withOwnNotes: false);
            var route = new RouteTrace("chat", "text", by, "", 0, [], by, byProgram, false, null, null);
            RecordRequest(typed, new Trace { Model = by ?? "program:text" }, text, route);
            _wrote = text;   // "say it in English" is about it
            return new ChatReply(text, []) { ServedBy = by, ByProgram = byProgram, Route = route, Sources = wish == MoWish.Example ? [] : pages };
        }
    }

    /// <summary>
    /// 「再详细一点」, "why do we draw it", and the answer is the text of the turn before, word for word (the 2B with the same pages before it, 12-29): asked once more, with what was said already and the new
    /// question alone.
    /// </summary>
    private async Task<ChatReply> MoNotAgainAsync(string typed, ChatReply reply, CancellationToken ct)
    {
        if (reply.ByProgram || _moGave == _sentenceFrom || reply.Answer.Length < 60 || PointAsked.In(typed) is not null || typed.Length > 90 || _moTold is not var (told, at, _, asked) || at != _turnNo - 1 || typed.Trim().Equals(asked.Trim(), StringComparison.OrdinalIgnoreCase)
            || told.Count(c => c is '?' or '？') >= 2 || MoSame(reply.Answer, told) < 0.85 || OnDevice.Reasoning(Models) is not { } model) return reply;
        var into = AnswerLanguage.IsMalaySaid(typed) ? "ms" : AnswerLanguage.Of(typed);
        var whole = told.Length > 2400 ? told[..2400] : told;
        var (system, user) = into switch
        {
            "zh" => ("你在帮一个学生学习。只输出要的那段话，不加标题，不加开头语。", $"学生先问：「{WorkNow.OneLine(asked, 160)}」。他已经看过下面的回答，现在说：「{typed}」。用两到五句话回答这一句，讲下面没有讲到的，不重复下面的话，不肯定的不说。\n\n{whole}"),
            "ms" => ("Anda membantu seorang pelajar. Tulis hanya jawapan, dalam Bahasa Melayu, tanpa tajuk dan tanpa ayat pembuka.", $"Pelajar bertanya: \"{WorkNow.OneLine(asked, 160)}\". Dia sudah membaca jawapan di bawah dan sekarang berkata: \"{typed}\". Jawab ayat ini dalam dua hingga lima ayat dengan perkara yang belum disebut, tanpa mengulang jawapan di bawah.\n\n{whole}"),
            _ => ("You help a student to learn. Write only the answer, without a title and without an opening line.", $"The student asked: \"{WorkNow.OneLine(asked, 160)}\". They have read the answer below and now say: \"{typed}\". Answer that in two to five sentences with what is not in it yet. Do not repeat the answer below, and leave out what you are not sure of.\n\n{whole}")
        };
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(40));
            var came = await ModelCalls.CompleteAsync(model, system, user, limit.Token).ConfigureAwait(false);
            var text = TextLoop.Cut((AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text).Trim());
            Log?.Invoke("the same answer once more; asked again: " + WorkNow.OneLine(text, 240));
            if (text.Length < 12 || text[0] is '{' or '[' || (into == "zh") != text.Any(SearchTerms.IsCjk) || MoSame(text, told) > 0.5) return reply;
            return reply with { Answer = text, ServedBy = came.ServedBy.Id };
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log?.Invoke("the same answer once more: " + ex.GetType().Name);
            return reply;
        }
    }

    /// <summary>How much of a text stands in another one, by runs of eight letters.</summary>
    private static double MoSame(string text, string told)
    {
        static string Bare(string s) => Regex.Replace(s, @"[\W_]+", string.Empty).ToLowerInvariant();
        var (a, b) = (Bare(text), Bare(told));
        if (a.Length < 8) return 0;
        var runs = Enumerable.Range(0, a.Length - 7).Select(i => a.Substring(i, 8)).ToList();
        return runs.Count(r => b.Contains(r, StringComparison.Ordinal)) / (double)runs.Count;
    }

    private static string? MoFirst(string told)
    {
        foreach (var line in told.Split('\n').Select(l => l.Replace("**", string.Empty).Trim()))
        {
            if (line.Length < 12 || Regex.IsMatch(line, @"^(?:[-*•#]|\d{1,2}[.)、])|[:：]$")) continue;
            var end = Regex.Match(line, @"[。！？]|[.!?](?=\s|$)");
            var first = end.Success ? line[..(end.Index + 1)] : line;
            if (first.Length is >= 12 and <= 220 && first.Length < told.Length) return first;
        }

        return null;
    }
}
