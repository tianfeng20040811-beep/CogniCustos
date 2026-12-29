using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Selftest;

/// <summary>
/// 22a, section 27 (12-29): what is said after a picture, a course plan or a card is about what it says. The walk through the demo showed "What does it cover?", 「第8周干嘛」 and "what time is it now?"
/// answered about the thing before; the question sets nobody had seen before never held a picture.
/// </summary>
internal static partial class Program
{
    private static async Task AfterPictureChecksAsync()
    {
        const string cases = """
            fixture p2
            ABC221 Lab test: Wed 10 Mar 2027, 3:00pm-4:00pm, Lab 2
            ABC221 Group presentation: Fri 12 Mar 2027, 4:30pm-6:00pm, Room 108

            fixture p1
            Club photo day: Fri 12 Mar 2027, 4:30pm-6:00pm, Room 110

            ## AP01 both items of a picture added, then a question about a course plan and "it": the test of the plan is meant
            material ABC123 course plan | ABC123 Course plan\nTest 1 in Week 9, covers Weeks 1-7, 20%\nFinal exam, covers Weeks 1-14, 40%
            picture p2
            frame add
            > add these to my calendar
            > add all
            = staged 2
            > When is Test 1 of ABC123?
            = says Week 9
            > What does it cover?
            = says Weeks 1-7
            = not-says under To confirm
            > how much is it worth?
            = says 20%
            = staged 2

            ## AP02 the same in Chinese
            material ABC123 课程计划 | ABC123 课程计划\nTest 1 第9周，考第1到7周，占20%\n期末考试，占40%
            picture p2
            frame add
            > 帮我加进日历
            > 都加
            = staged 2
            > ABC123 的 Test 1 是第几周？
            = says 第 9 周
            > 那它占多少
            = says 20%
            = staged 2

            ## AP03 the list is still open and the week of a plan is asked: the plan answers, the list is not shown again
            material ABC123 课程计划 | ABC123 课程计划\n第8周 期中复习\n第9周 Test 1，占20%
            picture p2
            frame add
            > 帮我加进日历
            = staged 0
            > 第8周干嘛
            = says 期中复习
            = not-says 要加哪条
            = staged 0

            ## AP04 the list is still open and a new thing is said: that one waits, and none of the picture
            today 2026-12-25 17:20
            picture p2
            frame add
            > 帮我加进日历
            = staged 0
            frame add date=明天 time=下午两点 title=去图书馆自习
            > 明天下午两点去图书馆自习
            = card 去图书馆自习 | 2026-12-26 | 14:00 | 15:00
            = no-card 2027-03-10
            = no-card 2027-03-12

            ## AP05 the list is still open and an item is picked by its number: it is still picked
            picture p2
            frame add
            > 帮我加进日历
            = staged 0
            > 第二个
            = card ABC221 Group presentation | 2027-03-12 | 16:30 | 18:00
            = staged 1

            ## AP06 "on the 2nd and the 3rd" are days, and not the items of the picture
            today 2026-12-25 17:20
            picture p2
            frame add
            > add these to my calendar
            > add all
            = staged 2
            frame add date=2 January time=2-4pm title=revision
            > revision 2-4pm on the 2nd
            = card revision | 2027-01-02 | 14:00 | 16:00
            = staged 3

            ## AP07 a card waits and the calendar holds the fuller name: that entry is changed, the card stays
            today 2026-12-25 17:20
            entry 2026-12-29 | 15:00 | 16:00 | Group meeting
            picture p2
            frame add
            > add these to my calendar
            > add all
            = staged 2
            frame change date=tuesday time=4pm title=group meeting
            > move the group meeting to 4pm on tuesday
            = card ABC221 Group presentation | 2027-03-12 | 16:30 | 18:00
            = not-says presentation" changed

            ## AP08 the same with a task: "Lab report 3" beside a card "Lab test"
            today 2026-12-25 17:20
            task Lab report 3 | 2026-12-30
            picture p2
            frame add
            > add these to my calendar
            > add all
            = staged 2
            frame change date=4 January title=lab report 3
            > move lab report 3 to monday the 4th
            = card ABC221 Lab test | 2027-03-10 | 15:00 | 16:00
            = not-says Lab test" changed

            ## AP09 the card itself is named: the card is changed
            today 2026-12-25 17:20
            entry 2026-12-29 | 15:00 | 16:00 | Group meeting
            picture p2
            frame add
            > add these to my calendar
            > add all
            = staged 2
            frame change time=5pm title=group presentation
            > make the group presentation start at 5pm
            = card ABC221 Group presentation | 2027-03-12 | 17:00 | 18:30
            = staged 2

            ## AP10 a question on what the program can do with pictures is no question on the picture that was sent
            picture p1
            frame add
            > add this to my calendar
            = staged 1
            > can i add my class timetable from a screenshot?
            = not-says Club photo day
            = staged 1

            ## AP11 the clock behind a question about a plan
            today 2026-12-25 17:20
            material ABC123 course plan | ABC123 Course plan\nTest 1 in Week 9, covers Weeks 1-7, 20%
            > When is Test 1 of ABC123?
            = says Week 9
            > what time is it now?
            = says 17:20
            = not-says Week 9
            > what does it cover?
            = says Weeks 1-7

            ## AP12 the same in Chinese
            today 2026-12-25 17:20
            material ABC123 课程计划 | ABC123 课程计划\nTest 1 第9周，考第1到7周，占20%
            > ABC123 的 Test 1 是第几周？
            = says 第 9 周
            > 现在几点了
            = says 17:20
            = not-says 第 9 周

            ## AP13 an hour that is said without its half behind a card, and 「上午」 right after it
            today 2026-12-25 17:20
            frame add date=明天 time=下午三点 title=小组会
            > 加个小组会，明天下午三点
            = card 小组会 | 2026-12-26 | 15:00 | 16:00
            frame change time=7点 title=小组会
            > 小组会 7 点
            = card 小组会 | 2026-12-26 | 19:00 | 20:00
            > 上午
            = card 小组会 | 2026-12-26 | 07:00 | 08:00
            = staged 1

            ## AP14 a day with its month, and the half of the day once
            today 2026-12-25 17:20
            frame add date=3月12号 time=下午四点半到六点 title=小组展示
            > 3月12号下午四点半小组展示，到六点
            = card 小组展示 | 2027-03-12 | 16:30 | 18:00

            ## AP15 a question about the picture, then "Add these to my calendar": all of it that is still to come
            today 2027-03-01 09:00
            picture p2
            reply Look at your notes for both.
            > what should i prepare for these
            = staged 0
            > Add these to my calendar
            = staged 2
            = card ABC221 Lab test | 2027-03-10 | 15:00 | 16:00
            = card ABC221 Group presentation | 2027-03-12 | 16:30 | 18:00

            ## AP16 the same in Chinese
            today 2027-03-01 09:00
            picture p2
            reply 两件都看看笔记。
            > 用这张图告诉我考试在哪里
            = staged 0
            > 都帮我记下来
            = staged 2

            ## AP17 the same in Malay
            today 2027-03-01 09:00
            picture p2
            > Apa dalam gambar ini?
            = says Lab 2
            = says Room 108
            = staged 0
            > Masukkan semuanya ke dalam kalendar
            = staged 2

            ## AP18 a picture sent without a word that holds hardly more than its items: the program tells them; "the first one" is the first of the picture
            today 2027-03-01 09:00
            picture p2
            reply The picture shows two events: 1. Lab test on Wednesday, 10 March 2027. 2. Group presentation on Friday, 12 March 2027.
            >
            = says Lab 2
            = says Room 108
            = not-says two events
            = staged 0
            > add the first one
            = staged 1
            = card ABC221 Lab test | 2027-03-10 | 15:00 | 16:00

            ## AP19 the same, and the model leaves one of them out: the program tells both
            today 2027-03-01 09:00
            picture p2
            reply The picture lists two lab tests.
            >
            = says Lab 2
            = says Room 108
            = staged 0
            > add the second one
            = staged 1
            = card ABC221 Group presentation | 2027-03-12 | 16:30 | 18:00
            """;
        var file = Path.Combine(AppContext.BaseDirectory, "ap-cases-" + Guid.NewGuid().ToString("N")[..6] + ".txt");
        File.WriteAllText(file, cases);
        var (fixtures, list) = CalendarCases.Parse(file);
        File.Delete(file);
        foreach (var c in list)
        {
            await Check($"after a picture, case {c.Id} {c.Title}", async () =>
            {
                var folder = Path.Combine(AppContext.BaseDirectory, "ap" + c.Id + "-" + Guid.NewGuid().ToString("N")[..6]);
                var was = PromptLanguage.Code;
                try
                {
                    PromptLanguage.Set("zh");
                    var rt = CogniCustosRuntime.Create(folder);
                    var model = new CaseModel();
                    rt.AddModel(model);
                    var clock = CalendarCases.DefaultToday;
                    rt.FrameClock = () => clock;
                    var seen = new List<string>();
                    rt.Log += line => seen.Add("  . " + line);
                    var problems = await CalendarCases.RunAsync(c, rt, fixtures,
                        turn =>
                        {
                            clock = turn.Today ?? clock;
                            model.NextFrame = turn.Frame is null ? null : CalendarCases.FrameJson(turn.Frame);
                            model.NextReply = turn.Reply;
                            rt.Vision = new FakeVision(turn.Picture is { } p && fixtures.TryGetValue(p, out var text) ? text : null);
                        },
                        _ => rt.ReadImageAsync(TinyPng), seen.Add);
                    foreach (var line in problems.Count > 0 ? seen : []) Console.WriteLine("    " + line);
                    foreach (var p in problems) Console.WriteLine("      " + p);
                    return problems.Count == 0;
                }
                finally
                {
                    PromptLanguage.Set(was);
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
                }
            });
        }
    }
}
