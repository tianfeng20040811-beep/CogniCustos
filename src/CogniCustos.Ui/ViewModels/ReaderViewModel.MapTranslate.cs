using System;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-10 ruling on design 27 P2-b: a map asked for in Chinese (or both) that still came back in English offers the same
/// translate button as A1; pressed, its nodes are translated one by one (<see cref="MindMapTranslation"/>) and the map is
/// drawn again in place with the same tree. Still not Chinese after that: M3's note.
/// </summary>
public sealed partial class ReaderViewModel
{
    private async Task TranslateMapAsync(ReaderExchange exchange, string mode)
    {
        if (TranslateAnswer is null) return;
        var session = _session;
        exchange.SetTranslating(true);
        try
        {
            var nodes = MindMapTranslation.Nodes(exchange.Answer);
            var done = nodes.Count == 0
                ? null
                : await TranslateAnswer(MindMapTranslation.Numbered(nodes), MindMapTranslation.Chinese,
                    exchange.ModelId.Length > 0 ? exchange.ModelId : null).ConfigureAwait(true);
            if (session != _session) return;
            var text = done is null ? null : MindMapTranslation.Rebuild(exchange.Answer, mode, done.Text);
            if (text is null)
            {
                Status = Localizer.Get("Assistant.Translate.Failed");
                return;
            }

            var note = MindMapTranslation.InChinese(text) ? done!.Note : Localizer.Get("Reader.Map.Lang.Wrong");
            var result = new ReaderActionResult(ReaderActionStatus.Ok, text, string.Empty, note, 0, 0, exchange.Cloud, exchange.ModelId);
            var fresh = BuildQuickExchange(exchange.Page, exchange.DocumentTitle, exchange.ActionId, exchange.Question, ReaderActionForms.Map,
                result, exchange.Excerpt, exchange.Box);
            if (fresh is not { IsMap: true })
            {
                Status = Localizer.Get("Assistant.Translate.Failed");
                return;
            }

            fresh.AddToReviewCommand = new RelayCommand(() => _ = AddToReviewAsync(fresh));
            var at = Exchanges.IndexOf(exchange);
            if (at >= 0) Exchanges[at] = fresh;
            else Exchanges.Add(fresh);
            WireEvidence(fresh);
            WireNote(fresh);
            if (MapView.IsOpen && ReferenceEquals(MapView.Exchange, exchange)) MapView.Open(fresh);
        }
        catch (Exception ex)
        {
            if (session == _session) Status = Localizer.Get("Assistant.Translate.Failed") + " " + ex.Message;
        }
        finally
        {
            exchange.SetTranslating(false);
        }
    }
}
