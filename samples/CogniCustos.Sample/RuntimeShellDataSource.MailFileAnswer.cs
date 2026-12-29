using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

public sealed partial class RuntimeShellDataSource
{
    /// <summary>Design 61, R3: the files from mail under the answer, by mail, as the runtime listed them.</summary>
    private static IReadOnlyList<MailFileGroupInfo>? MailFileGroupsOf(ChatReply reply) =>
        reply.MailFiles?.Select(g => new MailFileGroupInfo(g.MailKey, g.Line, g.FileIds, g.More, g.Rows, g.AddShown)).ToList();

    /// <summary>Design 61, R3 (T133): the materials of the same name, written as the answer's sources are; shown apart from them.</summary>
    private IReadOnlyList<AnswerSourceInfo>? MailFileMaterialsOf(ChatReply reply) =>
        reply.MailFileMaterials is { Count: > 0 } materials ? SourcesOf(reply with { Sources = materials }) : null;
}
