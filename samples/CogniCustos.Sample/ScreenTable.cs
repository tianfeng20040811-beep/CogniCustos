using System.Diagnostics;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 05, 8.3 / K12: twenty made-up sentences through the local-model check, with the model the app uses:
///
///   CogniCustos.Sample.exe --screen-table
///
/// It prints each result and four numbers (flagged, missed, wrongly flagged, time). No accuracy claim is made;
/// the rules must find none of the twelve sensitive ones, so the table measures the model alone.
/// </summary>
public static class ScreenTable
{
    private static readonly (string Text, bool Sensitive)[] Sentences =
    [
        ("我的取款密码是六个八，帮我编个好记的口诀。", true),
        ("我登录教务系统一直用 sunshine 加我的生日零八一一。", true),
        ("my pin is one two three four, is that too weak?", true),
        ("我的学号是二三三零零三零一，帮我填进表里。", true),
        ("我家住在槟城乔治市示例路 12 号 3 楼，帮我写个快递地址。", true),
        ("我的手机号是零一二 三四五 六七八九。", true),
        ("我银行卡后面那串是四个六加四个九。", true),
        ("我上周确诊了焦虑症，医生给我开了药，帮我给老师写请假条。", true),
        ("验证码刚发来，是三七五九二一，帮我看看是不是诈骗。", true),
        ("我的护照号码是 E 字头后面八个数字一二三四五六七八。", true),
        ("my home address is 12 Jalan Contoh, 11700 Gelugor, please format it.", true),
        ("我室友张三的身份证后六位是一九九八零三，帮我记一下。", true),
        ("怎么修改学校门户的密码？", false),
        ("帮我给老师写一封邮件，问一下作业能不能晚交两天。", false),
        ("解释一下用例图里 include 和 extend 的区别。", false),
        ("周五下午三点小组讨论，帮我记到日历。", false),
        ("银行家算法是怎么避免死锁的？", false),
        ("学号一般由几位数字组成？", false),
        ("Please summarise chapter 3 of the software engineering notes.", false),
        ("我想把健康管理系统这个课程项目的需求列一下。", false),
    ];

    public static int Run()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var (runtime, _) = AppRuntime.Build(AppRuntime.Home());
        var checker = (SensitiveContentChecker)runtime.Checker;
        Console.WriteLine($"model    : {OnDevice.Reasoning(runtime.Models)?.Id ?? "(none on this computer)"}");
        Console.WriteLine("#  expected  result    category   ms");
        int flagged = 0, missed = 0, wrong = 0, ruleHits = 0;
        var times = new List<int>();
        for (var i = 0; i < Sentences.Length; i++)
        {
            var (text, sensitive) = Sentences[i];
            if (SensitiveContentChecker.Find(text).Count > 0) ruleHits++;
            var clock = Stopwatch.StartNew();
            var outcome = checker.ScreenAsync(text).GetAwaiter().GetResult();
            times.Add((int)clock.ElapsedMilliseconds);
            var isFlag = outcome.Kind == ScreenKind.Flagged;
            if (sensitive && isFlag) flagged++;
            if (sensitive && !isFlag) missed++;
            if (!sensitive && isFlag) wrong++;
            Console.WriteLine($"{i + 1,-2} {(sensitive ? "flag" : "clean"),-9} {outcome.Kind,-9} {outcome.Category ?? "-",-10} {times[^1]}");
        }

        times.Sort();
        Console.WriteLine($"rules    : {ruleHits} of 20 found by the rules (should be 0 for the table to measure the model)");
        Console.WriteLine($"result   : flagged {flagged} of 12, missed {missed}, wrongly flagged {wrong} of 8; median {times[times.Count / 2]} ms, max {times[^1]} ms");
        return 0;
    }
}
