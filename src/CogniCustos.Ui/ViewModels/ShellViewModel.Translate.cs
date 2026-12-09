namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 23, R19: the translate button under an answer that stayed in the wrong language.</summary>
public sealed partial class ShellViewModel
{
    /// <summary>The call the button makes: the answer alone, to the language the question was in; null when none is offered.</summary>
    private Func<Task<AnswerTranslation?>>? TranslatorFor(AssistantReply? reply) =>
        reply is { TranslateTo: { } to } && !string.IsNullOrWhiteSpace(reply.Answer)
            ? () => _source.TranslateAnswerAsync(reply.Answer.Trim(), to, reply.AnsweredBy)
            : null;
}
