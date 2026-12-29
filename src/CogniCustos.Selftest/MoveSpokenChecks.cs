using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>12-24: what is said of a move in the chat is written at once, so a sentence that only speaks of one must be told from an order.</summary>
    private static async Task MoveSpokenChecksAsync()
    {
        await Check("move spoken (12-24): refused, only thought of, wished, past and habitual moves are none to make; an order with 别忘了, 要不, 可以的话, \"don't forget\" or \"why don't we\" in it stays one", () =>
        {
            (MoveSpoken.Kind Kind, string[] Said)[] rows =
            [
                (MoveSpoken.Kind.Stays, [
                    "小组会别改到四点",
                    "我不想把小组会改到四点",
                    "小组会没有推迟",
                    "小组会可别往后推，我五点半有事",
                    "谁说小组会改到四点了",
                    "我跟组长说了别把小组会改到四点",
                    "小组会本来是要推迟一个小时的，后来没有",
                    "千万不要把小组会往后推",
                    "别把三点的小组会改到四点",
                    "小组会不改到四点了",
                    "小组会不用推迟",
                    "小组会先别改到四点，等我问问",
                    "老师还没说小组会要不要推迟一个小时",
                    "没人说小组会改到四点",
                    "小组会不能改到四点，那时候有课",
                    "小组会不推迟了",
                    "don't move the group meeting to 4",
                    "I'd rather not move the group meeting to Friday",
                    "the group meeting is not pushed back",
                    "nobody said the group meeting moved to 4",
                    "I hope they don't push the group meeting back an hour",
                    "they wanted to move the group meeting to 4 but we said no",
                    "the group meeting hasn't been moved to 4",
                    "I don't want to move the group meeting to 4",
                    "we are not moving the group meeting to 4",
                    "the group meeting can't be moved to 4",
                    "who said the group meeting moved to 4?",
                    "I don't think we should move the group meeting to 4",
                    "please do not push the group meeting back",
                    "小组会别往后推，我五点半有事",
                    "don't move the group meeting to 4, I have a class at 4",
                    "小组会别改到四点，不然我赶不上五点的车",
                    "小组会没取消",
                    "谁说小组会取消了",
                    "别把小组会删了",
                    "不要取消小组会",
                    "the group meeting is not cancelled",
                    "nobody said the group meeting was cancelled",
                    "please don't delete the group meeting",
                    "实验二报告别改到周日",
                ]),
                (MoveSpoken.Kind.None, [
                    "别忘了把小组会改到四点",
                    "不要忘记把小组会推后一小时",
                    "要不把小组会改到四点吧",
                    "不如把小组会推迟一个小时",
                    "小组会三点不行，改到四点",
                    "三点不行，小组会改到四点",
                    "别改羽毛球，把小组会改到四点",
                    "小组会不是三点，改到四点",
                    "小组会不在三点了，改到四点",
                    "老师说小组会改到四点",
                    "昨天老师说小组会改到四点了",
                    "上次说的小组会改到四点",
                    "可以的话把小组会改到四点",
                    "方便的话把小组会往后推一个小时",
                    "如果可以，把小组会改到四点",
                    "我想把小组会改到四点",
                    "希望你能把小组会改到四点",
                    "小组会改到四点",
                    "把小组会往后推一个小时",
                    "能不能把小组会改到四点？",
                    "小组会往后推一个小时，开两个小时",
                    "以后小组会都改到四点",
                    "如果要把小组会改到四点，该怎么操作",
                    "我三点没空，把小组会改到四点",
                    "我不能三点去，小组会改到四点",
                    "把小组会改到四点，不过羽毛球不动",
                    "把小组会改到四点，别提醒我",
                    "小组会往后推一个小时，晚点再说",
                    "don't forget to move the group meeting to 4",
                    "why don't we move the group meeting to 4",
                    "if you don't mind, move the group meeting to 4",
                    "I can't do 3, push the group meeting to 4",
                    "I can't make 3 so move the group meeting to 4",
                    "never mind badminton, move the group meeting to 4",
                    "if possible, move the group meeting to 4",
                    "move the group meeting to 4 if you can",
                    "the lecturer said yesterday that the group meeting is moved to 4",
                    "the group meeting is moved to 4",
                    "push the group meeting back an hour",
                    "can't you move the group meeting to 4?",
                    "move the group meeting to 4 but not badminton",
                    "the group meeting isn't at 3 any more, it moved to 4",
                    "I want to move the group meeting to 4",
                    "she asked me to move the group meeting to 4",
                    "小组会改到四点了吗",
                    "小组会还有多久",
                    "小组会还有几天",
                    "小组会几点开",
                    "音乐会改到四点了吗",
                    "is the group meeting on Monday?",
                    "if I take Friday off, can I go to the group meeting?",
                    "why don't we move the group meeting to 4",
                    "怎么把小组会改到四点",
                    "还上什么课啊",
                    "取消小组会",
                    "小组会别改，明天上午十点图书馆自习",
                    "don't move the group meeting, tomorrow 10am library",
                    "小组会取消了",
                    "把小组会删掉",
                    "cancel the group meeting",
                    "明天下午三点换宿舍，别迟到",
                    "老师推荐的书周五还",
                    "我不想推荐这本书",
                    "周六去图书馆，别忘了还书",
                    "if the quiz is on Friday, what is in it?",
                ]),
                (MoveSpoken.Kind.OnlyIf, [
                    "小组会改到四点的话，我就赶不上羽毛球了",
                    "要是小组会推迟一个小时就好了",
                    "小组会推迟一个小时的话会和羽毛球冲突吗",
                    "希望小组会能往后推一个小时",
                    "假如小组会提前一个小时，我来得及吗",
                    "小组会如果改到第二天，羽毛球还来得及吗",
                    "能不能把小组会推迟一个小时，我去问问组长",
                    "我让组长把小组会改到四点",
                    "我问老师能不能把小组会改到四点",
                    "小组会改到四点会不会跟羽毛球冲突",
                    "要是能把小组会改到四点就好了",
                    "组长想把小组会改到四点",
                    "万一小组会改到四点怎么办",
                    "小组会晚一个小时的话我就能先吃饭",
                    "I wish the group meeting were an hour later",
                    "what if the group meeting moves to 4?",
                    "if the group meeting gets pushed back an hour I can't make badminton",
                    "would badminton clash if the group meeting starts an hour later?",
                    "I asked them to push the group meeting back an hour",
                    "it would be better if the group meeting was at 4",
                    "if we move the group meeting to 4, can I still make badminton?",
                    "the others want to move the group meeting to 4",
                    "I hope the group meeting gets moved to 4",
                    "what if we pushed the group meeting back an hour",
                    "I suggested moving the group meeting to 4",
                    "if only the group meeting started an hour earlier",
                ]),
                (MoveSpoken.Kind.Told, [
                    "上次小组会就往后推了一个小时，烦死了",
                    "小组会每次都要拖半小时",
                    "昨天小组会推迟了一个小时才开始",
                    "小组会老是推迟半小时",
                    "上周的小组会推迟了半小时",
                    "last week the group meeting ran an hour late",
                    "the group meeting always starts half an hour late",
                    "the group meeting started an hour late yesterday",
                    "the group meeting is often pushed back",
                ]),
                (MoveSpoken.Kind.Instead, [
                    "小组会别改到四点，五点吧",
                    "小组会别改到周六，改到周日",
                    "小组会不要改到四点，还是三点吧",
                    "don't move the group meeting to 4, make it 5",
                    "don't move the group meeting to 4 but to 5",
                    "don't move the group meeting to Friday, Saturday is better",
                ]),
                (MoveSpoken.Kind.Again, [
                    "you haven't moved the group meeting to 4 yet",
                    "小组会还没改到四点呢",
                    "你没把小组会改到四点",
                    "你怎么没把小组会改到四点",
                ]),
                (MoveSpoken.Kind.Asks, [
                    "小组会会不会推迟一个小时？",
                    "不知道小组会会不会改到四点",
                    "小组会会改到四点吗",
                    "老师会不会把小组会推迟",
                    "小组会会取消吗",
                    "will the group meeting be moved to 4?",
                    "is the group meeting going to be postponed?",
                    "I don't know if the group meeting will be moved to 4",
                    "do you know whether the group meeting got pushed back",
                    "小组会还开吗",
                    "小组会照常吗",
                    "羽毛球还打不打",
                    "那小组会还开不开",
                    "上次小组会取消了，这次还开吗",
                    "为什么小组会要往后推一个小时",
                    "is the group meeting still on?",
                    "is badminton still on tomorrow?",
                    "is the group meeting going ahead?",
                    "why was the group meeting pushed back an hour?",
                ]),
                (MoveSpoken.Kind.IfOff, [
                    "小组会取消的话，我就去打球",
                    "小组会要是取消了就好了",
                    "万一小组会取消了怎么办",
                    "希望小组会取消",
                    "if the group meeting is cancelled I can go swimming",
                    "I wish the group meeting was cancelled",
                    "what if the group meeting gets called off",
                ]),
            ];
            (string Said, string Plain)[] plain =
            [
                ("昨天老师说小组会改到四点了", "老师说小组会改到四点了"),
                ("把小组会改到四点，谢谢", "把小组会改到四点"),
                ("把小组会改到四点，麻烦你了", "把小组会改到四点"),
                ("昨天小组会讨论了什么", "昨天小组会讨论了什么"),
                ("the lecturer said yesterday that the group meeting is moved to 4", "the lecturer said that the group meeting is moved to 4"),
                ("yesterday the lecturer said the group meeting is moved to 4", "the lecturer said the group meeting is moved to 4"),
                ("move the group meeting to 4 if you can", "move the group meeting to 4"),
                ("I can't do 3, push the group meeting to 4", "push the group meeting to 4"),
                ("I can't make 3 so move the group meeting to 4", "I can't make 3 so move the group meeting to 4"),
                ("what did we do yesterday", "what did we do yesterday"),
            ];
            (string Said, string Order)[] orders =
            [
                ("the group meeting gets pushed back an hour", "push the group meeting back an hour"),
                ("we moved the group meeting to 4", "move the group meeting to 4"),
                ("moving the group meeting to 4", "move the group meeting to 4"),
                ("the group meeting were an hour later", "the group meeting is an hour later"),
                ("the group meeting moves to Friday", "move the group meeting to Friday"),
                ("the group meeting was at 4", "move the group meeting to 4"),
            ];
            var wrong = 0;
            void Miss(string line)
            {
                wrong++;
                Console.WriteLine("      " + line);
            }

            foreach (var (kind, said) in rows)
                foreach (var s in said)
                    if (MoveSpoken.Read(s) is var got && got.Kind != kind) Miss($"{s}: {got.Kind} ({got.Move}), want {kind}");
            foreach (var (said, want) in plain)
                if (MoveSpoken.Plainly(said) is var got && got != want) Miss($"{said}: {got}");
            foreach (var (said, want) in orders)
                if (MoveSpoken.Order(said) is var got && got != want) Miss($"{said}: {got}");
            if (MoveSpoken.Read("小组会改到四点的话，我就赶不上羽毛球了").Move is var move && move != "小组会改到四点") Miss("move: " + move);
            if (MoveSpoken.Read("小组会别改到四点，五点吧").Move is var instead && instead != "五点") Miss("instead: " + instead);
            Console.WriteLine($"      {rows.Sum(r => r.Said.Length)} sentences, {plain.Length + orders.Length} rewritten, {wrong} wrong");
            return Task.FromResult(wrong == 0);
        });
    }
}
