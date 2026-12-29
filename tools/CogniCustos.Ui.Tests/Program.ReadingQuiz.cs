using Avalonia.Controls;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

internal sealed partial class QuickReader
{
    /// <summary>Design 47, 3-2 R5: how many questions the sentences give, and the round, when set.</summary>
    public Func<int, IReadOnlyList<string>, int>? Quizzes { get; set; }
    public Func<IReadOnlyList<string>, IPracticeRound?>? QuizRound { get; set; }

    public int QuizCount(int page, IReadOnlyList<string> quotes) => Quizzes?.Invoke(page, quotes) ?? 0;

    public Task<(IPracticeRound? Round, string? Failure)> QuizAsync(int page, IReadOnlyList<string> quotes, CancellationToken ct = default) =>
        Task.FromResult<(IPracticeRound?, string?)>((QuizRound?.Invoke(quotes), null));
}

/// <summary>Design 47, 3-2 R5: a few questions right after an explanation, in place.</summary>
internal static partial class Program
{
    /// <summary>One gap a sentence; the answer is its last word.</summary>
    private sealed class SentenceRound(IReadOnlyList<string> sentences) : IPracticeRound
    {
        public int Ended { get; private set; }
        public List<string> Kept { get; } = [];
        public int Count => sentences.Count;
        public IReadOnlyList<int> ThinPages => [];
        private string Answer(int i) => sentences[i].TrimEnd('.').Split(' ')[^1];
        public Task<PracticeCard> CardAsync(int index, CancellationToken ct) => Task.FromResult(new PracticeCard(1, sentences[index].Replace(Answer(index), "____"), [], false));

        public Task<(PracticeOutcome? Outcome, string? Failure)> AnswerAsync(int index, string given, int seconds)
        {
            Kept.Add(given);
            return Task.FromResult<(PracticeOutcome?, string?)>((new PracticeOutcome(given == Answer(index), Answer(index), sentences[index]), null));
        }

        public string? SetOwnCall(int index, bool own) => null;
        public string? SetBad(int index, bool bad) => null;
        public void End() => Ended++;
    }

    private static readonly string[] QuizSentences = ["A stack gives back the newest item.", "A queue gives back the oldest item first.", "Pop takes the top element."];

    /// <summary>A result whose points have these states, each with a sentence.</summary>
    private static (ReaderViewModel Vm, QuickReader Stub, ReaderExchange Result) Explained(string action, params string[] states)
    {
        var stub = new QuickReader { Quizzes = (_, quotes) => quotes.Count };
        stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, "- one\n- two\n- three", "", "", 10, 10));
        stub.Evidence = (_, _) => Task.FromResult<ReaderEvidenceResult?>(new ReaderEvidenceResult(
            states.Select((s, i) => new ReaderEvidencePoint(i + 1, "point " + i, s, s == ReaderEvidenceStates.Found ? QuizSentences[i] : "")).ToList(), ReaderEvidenceOutcomes.Checked, 0, false));
        var vm = QuickReaderVm(stub);
        var result = RunReaderAction(vm, action);
        PumpUntil(() => result.HasEvidenceRows || action == ReaderActionIds.Translate, "the look-up");
        return (vm, stub, result);
    }

    private static void ReadingQuizTests()
    {
        const string yes = ReaderEvidenceStates.Found, no = ReaderEvidenceStates.NotFound;

        Test("reading_quiz_is_offered_when_two_points_have_their_sentence_and_a_question_can_be_made", (_, _) =>
        {
            Check(Explained(ReaderActionIds.Explain, yes, yes, no).Result.HasQuiz, "two sentences, and no button");
            Check(!Explained(ReaderActionIds.Explain, yes, no, no).Result.HasQuiz, "one sentence is enough for it");
            var (vm, stub, _) = Explained(ReaderActionIds.Deep, yes, yes);
            stub.Quizzes = (_, _) => 0;
            var bare = RunReaderAction(vm, ReaderActionIds.Explain);
            PumpUntil(() => bare.HasEvidenceRows, "the look-up");
            Check(!bare.HasQuiz, "offered although no question can be made");
            foreach (var name in new[] { "ReaderQuizStart" }) Check(Localizer.Get("Reader.QuizMe").Length > 0, name);
        });

        Test("reading_quiz_in_place_right_wrong_own_call_bad_and_the_count_after_reading", (_, _) =>
        {
            var (vm, stub, result) = Explained(ReaderActionIds.Explain, yes, yes, yes);
            SentenceRound? round = null;
            stub.QuizRound = quotes => round = new SentenceRound(quotes);
            var quiz = result.Quiz!;
            quiz.StartCommand.Execute(null);
            PumpUntil(() => quiz.IsAsking, "the first question");
            Check(quiz.Question == "A stack gives back the newest ____." && !quiz.CanStart && quiz.AnswerText.Length == 0 && quiz.Quote.Length == 0, "the first question gives something away: " + quiz.Question);

            quiz.Given = "item";
            quiz.AnswerCommand.Execute(null);
            PumpUntil(() => quiz.IsAnswered, "the verdict");
            Check(quiz.IsRight && quiz.Verdict == Localizer.Get("Practice.Verdict.Right") && quiz.Quote == QuizSentences[0] && !quiz.CanCallRight, "right: " + quiz.Verdict);

            quiz.NextCommand.Execute(null);
            PumpUntil(() => quiz.IsAsking, "the second question");
            Check(quiz.Given.Length == 0, "the last answer is still in the box");
            quiz.Given = "one";
            quiz.AnswerCommand.Execute(null);
            PumpUntil(() => quiz.IsAnswered, "the second verdict");
            Check(quiz.IsWrong && quiz.CanCallRight, "wrong: " + quiz.Verdict);
            quiz.OwnCallCommand.Execute(null);
            Check(quiz.IsRight && quiz.Verdict == Localizer.Get("Practice.Verdict.Own"), "算我对: " + quiz.Verdict);

            quiz.NextCommand.Execute(null);
            PumpUntil(() => quiz.IsAsking, "the third question");
            quiz.AnswerCommand.Execute(null);
            PumpUntil(() => quiz.IsAnswered, "the third verdict");
            Check(quiz.Verdict == Localizer.Get("Practice.Verdict.Blank") && quiz.NextText == Localizer.Get("Reader.QuizMe.Finish"), "blank: " + quiz.Verdict);
            quiz.BadCommand.Execute(null);
            Check(!quiz.IsRight && !quiz.IsWrong, "题目有错 still counts");
            quiz.NextCommand.Execute(null);
            Check(quiz.IsDone && quiz.DoneText == string.Format(Localizer.Get("Reader.QuizMe.Done"), 2, 2) && round!.Ended == 1 && round.Kept.Count == 3, "the count: " + quiz.DoneText);
            Check(quiz.CanStart && quiz.StartText == Localizer.Get("Reader.QuizMe.Again"), "it cannot be asked again");
            vm.Close();
        });

        Test("reading_quiz_stops_without_a_trace_before_the_first_answer_and_with_the_file", (_, _) =>
        {
            var (vm, stub, result) = Explained(ReaderActionIds.Explain, yes, yes);
            var rounds = new List<SentenceRound>();
            stub.QuizRound = quotes => { rounds.Add(new SentenceRound(quotes)); return rounds[^1]; };
            var quiz = result.Quiz!;
            quiz.StartCommand.Execute(null);
            PumpUntil(() => quiz.IsAsking, "a question");
            quiz.StopCommand.Execute(null);
            Check(quiz.CanStart && !quiz.IsDone && !quiz.ShowQuestion && rounds[0].Ended == 1 && rounds[0].Kept.Count == 0, "stopping left something");

            quiz.StartCommand.Execute(null);
            PumpUntil(() => quiz.IsAsking, "a question again");
            quiz.Given = "item";
            quiz.AnswerCommand.Execute(null);
            PumpUntil(() => quiz.IsAnswered, "the verdict");
            vm.Close();
            Check(quiz.IsDone && rounds[1].Ended == 1 && quiz.DoneText == string.Format(Localizer.Get("Reader.QuizMe.Done"), 1, 1), "closing the file did not end it: " + quiz.DoneText);

            stub.QuizRound = _ => null;
            quiz.StartCommand.Execute(null);
            PumpUntil(() => quiz.HasMessage, "why there is none");
            Check(quiz.CanStart && quiz.Message == Localizer.Get("Reader.QuizMe.None"), "no round: " + quiz.Message);
        });

        Test("reading_quiz_shows_beside_the_rounds_on_the_practice_page", (_, _) =>
        {
            var source = new RecordingSource();
            var practice = new PracticeViewModel(source, (_, _) => { }, () => { });
            var line = PracticeViewModel.LineOf(new PracticePageResult(3, false, [new PracticeNumbers(3, 5, 0, 40)], new PracticeNumbers(2, 3, 1, 20)));
            Check(line.Rounds.EndsWith(Localizer.Get("Practice.Rounds.Join") + string.Format(Localizer.Get("Reader.QuizMe.Done"), 2, 3), StringComparison.Ordinal) && line.HasOwn, "the line: " + line.Rounds);
            Check(PracticeViewModel.LineOf(new PracticePageResult(4, false, [], new PracticeNumbers(1, 1, 0, 5))).Rounds == string.Format(Localizer.Get("Reader.QuizMe.Done"), 1, 1), "a page with no round has a loose separator");
            _ = practice;
            var page = new ReaderPage();
            Check(page.Resources.ContainsKey("ExchangeRow"), "the result template is not on the page");
        });
    }
}
