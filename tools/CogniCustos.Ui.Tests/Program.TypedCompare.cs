using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 27, 10.3 (P2): a typed question's answer is labelled and offers 对照原文; it is not looked up by itself.</summary>
internal static partial class Program
{
    private static void TypedCompareTests()
    {
        Test("typed_question_offers_compare_but_does_not_look_up_by_itself", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.Question = "What does generalization mean here?";
            vm.AskAsync().GetAwaiter().GetResult();
            var exchange = vm.Exchanges.Single();
            Check(exchange.Typed && exchange.HasEvidenceLabel && exchange.EvidenceLabel == "AI 归纳，还没对照原文", $"label '{exchange.EvidenceLabel}'");
            Check(stub.EvidenceCalls == 0, "a typed question was looked up by itself");
            Check(exchange.CanCompare && exchange.CompareCommand is not null && exchange.Points.Count > 0, "no 对照原文 for a typed question");
            exchange.CompareCommand!.Execute(null);
            PumpUntil(() => !exchange.IsLooking, "the look-up to end");
            Check(stub.EvidenceCalls == 1, $"对照原文 asked {stub.EvidenceCalls} times");
        });
    }
}
