using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Another name for a card, an entry or a task, said in the chat (12-25): "call it project meeting instead" was answered "still waiting", 「名字改成项目讨论」 was looked for as an entry called 「讨论」, and
/// 「把小组会改名叫…」 was asked for a day. The student's own words are written at once, with 「撤销」, like every other change of theirs.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string RnLeadEn = @"^\s*(?:(?:ok(?:ay)?|and|also|actually|no|nah|sorry|oh|please|pls|hmm+|wait|then|so|just|let['’]?s|(?:can|could|would)\s+(?:you|we))[,\s]+)*",
        RnThingEn = @"(?:(?:the|my|our|that|this)\s+)?[^,.;:?!\n]{2,40}?", RnNameEn = @"(?<n>[^\n?]{2,60}?)", RnTailEn = @"(?:\s+(?:instead|please|pls|now|then|again|for\s+me))*\s*[.!?]*\s*$",
        RnLeadZh = @"^(?:(?:那么?|好的?|嗯|对了|请|麻烦你?|帮我|再|还是|算了|不对|等等|能不能|可以|你能)[，,\s]*)*", RnNameZh = @"(?<n>[^，,。？?！!\n]{1,30}?)", RnTailZh = @"(?:吧|好了|就行|就好|可以吗|好吗|行吗|吗)*[。！!？?\s]*$";

    private static readonly Regex
        RnEn = new(RnLeadEn + @"(?:(?:rename|retitle)\s+(?<x>" + RnThingEn + @")\s+(?:to|as|into)\s+" + RnNameEn
            + @"|(?:call|name|title)\s+(?<x>it|that|this|(?:the|that|this)\s+(?:entry|event|one|task|card))\s+" + RnNameEn
            + @"|(?:call|name)\s+(?<x>(?:the|my|our)\s+[^,.;:?!\n]{2,40}?)\s+(?=[""“'‘])" + RnNameEn
            + @"|(?:change|set|switch|update|make)\s+(?:(?<x>its|" + RnThingEn + @"['’]s)\s+)?(?:the\s+)?(?:name|title)(?:\s+(?:of|for)\s+(?<x>" + RnThingEn + @"))?\s+(?:to|as|into)\s+" + RnNameEn
            + @"|(?:it|that|this)\s+(?:should|is\s+supposed\s+to)\s+be\s+(?:called|named|titled)\s+" + RnNameEn
            + @"|(?:the\s+|its\s+)?(?:name|title)\s+should\s+be\s+" + RnNameEn + ")" + RnTailEn, Loose),
        RnZh = new(RnLeadZh + @"(?:(?:把|将)?(?<x>[^，,。？?！!\n]{1,20}?|[A-Za-z0-9 &'’:.()/-]{1,60}?)?的?(?:名字|名称|标题)(?:(?:要|应该)?(?:改|换|写|设|定)(?:成|为|叫做|叫|作|做)+|应该(?:是|叫))\s*" + RnNameZh
            + @"|(?:把|将)?(?<x>[^，,。？?！!\n]{1,20}?|[A-Za-z0-9 &'’:.()/-]{1,60}?)?(?:改名|重命名|更名|改个名字?|换个名字?)[，,]?\s*(?:就)?(?:成|为|叫做|叫|作|做|字)+\s*" + RnNameZh
            + @"|(?:把|将)?(?<x>[^，,。？?！!\n]{1,20}?|[A-Za-z0-9 &'’:.()/-]{1,60}?)?(?:改|换)(?:叫|称)(?:成|为|作|做)?\s*" + RnNameZh
            + @"|(?<x>它|这个|这条|那条)?(?:就|应该|干脆)叫(?:它|作|做)?\s*" + RnNameZh
            // 「叫它聚餐」, 「叫聚餐吧」; 「叫外卖吧」 is something else
            + @"|叫它(?!走|停|来|去|别|不)\s*" + RnNameZh + @"|叫(?![他她我你它大人醒停上什啥作做个一服老同朋爸妈车小]|外卖|出租|滴滴|救护|快递|大家|客服)" + RnNameZh + @"(?=吧[。！!\s]*$))" + RnTailZh, Loose),
        RnIt = new(@"^(?:(?:the|that|this)\s+(?:entry|event|one|task|card)|it|its|that|this|它|这个|那个|这条|那条|刚才那个|刚才那条|日程|任务|卡片)$", Loose),
        RnNoName = new(@"^(?:good|fine|ok(?:ay)?|done|nothing|luck|art|love|a\s+(?:night|wrap|week|draw|win|success))\s*$|^(?:(?:a|the)\s+day|off|quits|even|back|again|later|what(?:ever)?|something(?:\s+else)?|anything|it|that|this|different|another\s+name|names?)\b|^(?:什么|啥|别的|其他|其它|另外|回|不一样)", Loose);

    /// <summary>What was renamed last, for 「撤销」 and for the news to the others.</summary>
    private (string Id, string Old, string New)? _renamed;

    // 「改回原来的名字」, "change the name back", "the old name was better"
    private static readonly Regex RnBack = new(RnLeadZh + @"(?:把|将)?(?:它|这个|那个)?的?(?:名字|名称|标题)?(?:还是|就)?(?:改|换|用|叫|恢复|还原|变)?(?:回|成|为)?(?:去|到)?(?:用|叫)?(?:它)?(?:原来|以前|之前|旧|原先|最初|原本)的?那?个?(?:名字|名称|叫法|标题)" + RnTailZh
        + "|" + RnLeadZh + @"(?:把|将)?(?:名字|名称|标题)(?:再|还是|给我)?(?:改|换|变)回(?:去|来|原来的?|原样)" + RnTailZh
        + "|" + RnLeadEn + @"(?:(?:change|put|set|switch|turn)\s+(?:the|its)\s+(?:name|title)\s+back(?:\s+to\s+(?:the\s+)?(?:old|original|previous|first)\s+one|\s+to\s+what\s+it\s+was)?|(?:use|keep|restore|take|go\s+back\s+to|revert\s+to|(?:change|put|set|switch)\s+(?:it\s+)?back\s+to)\s+(?:the\s+|its\s+)?(?:old|original|previous|first)\s+(?:name|title)|(?:the\s+)?(?:old|original|previous|first)\s+(?:name|title)\s+(?:was|is)\s+(?:better|fine|ok(?:ay)?|good|nicer))" + RnTailEn, Loose);

    private async Task<ChatReply?> RenameAsync(string message, bool english, CancellationToken ct)
    {
        if (_renamed is { } before && message.Length <= 60 && RnBack.IsMatch(message))
        {
            // right after it: taken back as 「撤销」 does; after another change of the thing the old name is put in like a new one
            if ((_lastAtOnce?.Id == before.Id || _lastRevised?.Id == before.Id) && TakesBackLast(english ? "undo" : "撤销") is { } taken) return taken;
            (message, _renamed) = (english ? $"rename {before.New} to {before.Old}" : $"把{before.New}改名叫{before.Old}", null);
        }

        if (message.Length > 110 || (english ? RnEn : RnZh).Match(message) is not { Success: true } m || WorkNow.WantsText(message) || message.IndexOfAny(['"', '“', '‘', '「']) < 0 && WorkNow.BringsText(message)) return null;
        var (x, name) = (m.Groups["x"].Value.Trim(), m.Groups["n"].Value.Trim().Trim('"', '“', '”', '\'', '‘', '’', '「', '」', '《', '》', '.', ' '));
        if (name.Length == 0 || RnNoName.IsMatch(name) || name.Length > 40) return null;
        if (english) name = Respelled.Of(name, []);
        x = Regex.Replace(x, @"['’]s$", string.Empty);
        FocusThing? it;
        // "it should be called recursion" in a talk about something else: only right after the thing was told of
        if (x.Length == 0 || RnIt.IsMatch(x)) it = await FocusAsync(x.Length == 0 ? 1 : 3, ct, kept: x.Length > 0).ConfigureAwait(false);
        else
        {
            var names = await NamesThereAsync(ct).ConfigureAwait(false);
            var called = OneCalled(x, names) ?? (names.Where(n => NamesTitle(x, n)).Distinct().ToList() is [var one] ? one : null) ?? LooselyCalled(x, names);
            it = called is null ? null : await StandsNowAsync(called, null, _turnNo, ct).ConfigureAwait(false);
        }

        var told9 = NwReader && x.Length > 0 ? EvToldDay(it?.Name ?? x, (await PaAllAsync(ct).ConfigureAwait(false)).Select(a => (a.Name, (DateTime?)a.At.Date))) : null;
        // "stick one just like it on this friday", then "except call it lab catch-up": the card, and not the entry of that name (12-28)
        if (NwReader && x.Length > 0 && (it?.Name ?? x) is { Length: > 1 } called9 && Gate.Pending().LastOrDefault(p => p.Changes is [{ Target: PlannerTools.TargetScheduleAdd } c9] && BareName(Field(c9.Payload, "title")).Equals(called9, StringComparison.OrdinalIgnoreCase) && (_madeAll.Any(m => m.Id == p.Id && m.Turn >= _sentenceBefore) || told9 is { } toldOn && Planned([p]) is [{ } onDay9] && onDay9.Day.ToDateTime(TimeOnly.MinValue).Date == toldOn)) is { } justMade
            && Planned([justMade]) is [{ } its9] && !name.Equals(called9, StringComparison.Ordinal))
            return RenameCard(justMade.Id, name, FrameMessages.When(its9.Day.ToDateTime(TimeOnly.MinValue), its9.Start?.ToString("HH:mm", CultureInfo.InvariantCulture), its9.End?.ToString("HH:mm", CultureInfo.InvariantCulture), its9.Start is null), message);
        // a change of it waits: the new name goes into that change (12-27: the program asked "to when?", and the change would have brought the old name back)
        if (it is { Task: false, Card: null } && Gate.Pending().LastOrDefault(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate }] && PlannerTools.SplitPlace(Field(p.Payload, "title")).Title.Trim().Equals(it.Name, StringComparison.OrdinalIgnoreCase)) is { } moves
            && DateTime.TryParseExact(Field(moves.Payload, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var movesTo))
            return RenameCard(moves.Id, name, FrameMessages.When(movesTo, Field(moves.Payload, "start") is { Length: 5 } s9 ? s9 : null, Field(moves.Payload, "end") is { Length: 5 } e9 ? e9 : null, Field(moves.Payload, "start").Length == 0), message);
        if (it is null || await TargetOfAsync(it, ct).ConfigureAwait(false) is not { } target) return null;
        var when = it.Task ? target.Date == DateTime.MinValue ? PromptLanguage.A("没有截止日期", "no deadline") : FrameMessages.DueWhen(target.Date, target.Start)
            : FrameMessages.When(target.Date, target.Start.Length == 0 ? null : target.Start, target.End.Length == 0 ? null : target.End, target.Start.Length == 0);
        if (name.Equals(it.Name, StringComparison.Ordinal)) return FrameReply(FrameMessages.T270Same(name, when));
        return target.ProposalId is { } id ? RenameCard(id, name, when, message) : await RenameWrittenAsync(target, name, when, message, ct).ConfigureAwait(false);
    }

    /// <summary>A card that waits takes the new name and goes on waiting.</summary>
    private ChatReply? RenameCard(string id, string name, string when, string message)
    {
        if (Gate.Get(id) is not { Status: ProposalStatus.Pending, Changes: [var change] } proposal) return null;
        var old = PlannerTools.SplitPlace(Field(change.Payload, "title"));
        var changed = (JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(change.Payload) ?? []).ToDictionary(p => p.Key, p => (object?)p.Value);
        changed["title"] = name;
        if (old.Place is { Length: > 0 } place && !changed.ContainsKey("place")) changed["place"] = place;
        var title = proposal.Title.Contains(old.Title, StringComparison.Ordinal) ? proposal.Title.Replace(old.Title, name, StringComparison.Ordinal) : null;
        var stamp = AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code);
        var note = PromptLanguage.L($"改名为「{name}」（{stamp}）：{message.Trim()}", $"Now called \"{name}\" ({stamp}): {message.Trim()}", $"Kini dinamakan \"{name}\" ({stamp}): {message.Trim()}");
        if (!((ApprovalGate)Gate).Revise(id, [new Change(change.Target, JsonSerializer.Serialize(changed))], title, note).Ok) return FrameReply(FrameMessages.T22());
        _lastRevised = (id, name, when, change.Payload, title is null ? null : proposal.Title, _turnNo);
        _renamed = (id, old.Title, name);
        if (_frame is { } f && f.StagedIds.Contains(id) && (f.Title.Length == 0 || PlannerTools.SplitPlace(f.Title).Title == old.Title)) f.Title = name;
        if (_lastMade is var (items, _)) _lastMade = (items.Select(i => i.ProposalId == id ? i with { Title = name } : i).ToList(), _turnNo);
        return FrameReply(FrameMessages.T270Card(name, when));
    }

    private async Task<ChatReply?> RenameWrittenAsync(ChangeTarget target, string name, string when, string message, CancellationToken ct)
    {
        string old, payload, kind;
        if (target.Block is { } block)
        {
            (old, var place) = PlannerTools.TitleAndPlace(block.Title ?? string.Empty, block.Place);
            var entry = new Dictionary<string, object?>
            {
                ["id"] = block.Id, ["date"] = block.Date, ["start"] = block.Start ?? string.Empty, ["end"] = block.End ?? string.Empty, ["title"] = name, ["reason"] = "changed in the chat",
                ["was"] = new Dictionary<string, string?> { ["date"] = block.Date, ["start"] = block.Start, ["end"] = block.End, ["title"] = old, ["place"] = place },
            };
            if (place is { Length: > 0 }) entry["place"] = place;
            (payload, kind) = (JsonSerializer.Serialize(entry), PlannerTools.TargetScheduleUpdate);
        }
        else if (target.Task is { } task)
        {
            old = task.Title;
            (payload, kind) = (JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["id"] = task.Id, ["title"] = name, ["due"] = task.Due, ["level"] = task.Level, ["reason"] = "changed in the chat", ["was"] = new Dictionary<string, string?> { ["due"] = task.Due, ["title"] = old },
            }), BuiltinTools.TargetTasksUpdate);
        }
        else return null;

        var code = PromptLanguage.Code;
        var summary = $"{PromptLanguage.L("来自对话", "From the chat")}（{AnswerDates.Stamp(DateTime.Now, code: code)}）\n" + PromptLanguage.L("原文：", "Text: ") + MeetingLinks.MaskForDisplay(Typed(message), code == "en" ? "en" : "zh") + "\n"
            + PromptLanguage.L($"名字：原来是「{old}」，改成「{name}」；时间不变：{when}", $"Name: was \"{old}\", now \"{name}\"; the time stays: {when}", $"Nama: asalnya \"{old}\", kini \"{name}\"; masanya kekal: {when}");
        var proposal = ((ApprovalGate)Gate).Propose(PromptLanguage.L($"改名：{old}", $"Rename: {old}", $"Tukar nama: {old}"), summary, kind, payload);
        await Sandbox.AppendThoughtAsync($"staged another name (typed) -> {proposal.Id}", ct).ConfigureAwait(false);
        if (Gate.Get(proposal.Id)?.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.NotStaged(old));
        _renamed = (proposal.Id, old, name);
        if (!Ordered(message) || !WriteAtOnce(proposal.Id, name, when, when)) return FrameReply(FrameMessages.T270Waits(old, name));
        if (target.Task is not null) _changeWhen = null;
        else await KeepChangedAsync(name, target.Date, target.Start, ct).ConfigureAwait(false);
        return FrameReply(FrameMessages.T270(old, name, when, target.Task is not null));
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: another name, written at once.</summary>
    public static string T270(string old, string name, string when, bool task) => (task
        ? PromptLanguage.A($"已改好：任务「{Bare(old)}」现在叫「{Bare(name)}」，截止不变（{when}）。", $"Done: the task \"{Bare(old)}\" is now called \"{Bare(name)}\". Its deadline stays the same ({when}).",
            $"Sudah diubah: tugas \"{Bare(old)}\" kini dinamakan \"{Bare(name)}\". Tarikh akhirnya kekal sama ({when}).")
        : PromptLanguage.A($"已改好：「{Bare(old)}」现在叫「{Bare(name)}」，时间不变（{when}）。", $"Done: \"{Bare(old)}\" is now called \"{Bare(name)}\". The time stays the same ({when}).",
            $"Sudah diubah: \"{Bare(old)}\" kini dinamakan \"{Bare(name)}\". Masanya kekal sama ({when}).")) + BackLine();

    public static string T270Card(string name, string when) => PromptLanguage.A($"名字已改成「{Bare(name)}」（{when}），还在待确认里。", $"Now called \"{Bare(name)}\" ({when}); still waiting to be confirmed.",
        $"Kini dinamakan \"{Bare(name)}\" ({when}); masih menunggu untuk disahkan.");

    public static string T270Waits(string old, string name) => PromptLanguage.A($"已放进待确认：把「{Bare(old)}」改名为「{Bare(name)}」，时间不变。确认以后才会变。", $"To confirm: rename \"{Bare(old)}\" to \"{Bare(name)}\"; the time stays the same. It changes only after you confirm.",
        $"Untuk disahkan: tukar nama \"{Bare(old)}\" kepada \"{Bare(name)}\"; masanya kekal sama. Namanya hanya berubah selepas anda mengesahkannya.");

    public static string T270Same(string name, string when) => PromptLanguage.A($"它已经叫「{Bare(name)}」了（{when}），没有改动。", $"It is called \"{Bare(name)}\" already ({when}). Nothing was changed.", $"Namanya memang sudah \"{Bare(name)}\" ({when}). Tiada apa-apa diubah.");

    public static string T270Back(string old, string when) => PromptLanguage.A($"已改回原来的名字：「{Bare(old)}」（{when}）。", $"The old name is back: \"{Bare(old)}\" ({when}).", $"Nama asal dikembalikan: \"{Bare(old)}\" ({when}).");

    public static string T270Told(string old, string name) => PromptLanguage.A($"「{Bare(old)}」已经改名叫「{Bare(name)}」了。要改回去，点卡片上的「{InterfaceNames.UndoOne}」，或者说「撤销」。",
        $"\"{Bare(old)}\" is called \"{Bare(name)}\" now. To go back, press \"{InterfaceNames.UndoOne}\" on the card, or say \"undo\".", $"\"{Bare(old)}\" kini dinamakan \"{Bare(name)}\". Untuk kembali, klik \"{InterfaceNames.UndoOne}\" pada kad itu, atau taip \"undo\".");
}
