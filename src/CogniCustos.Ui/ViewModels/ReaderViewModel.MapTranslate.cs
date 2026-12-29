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
            // 12-23: a translated answer approach stays one (it came back as a mind map)
            var form = exchange.IsFlow ? ReaderActionForms.Flow : ReaderActionForms.Map;
            var fresh = BuildQuickExchange(exchange.Page, exchange.DocumentTitle, exchange.ActionId, exchange.Question, form,
                result, exchange.Excerpt, exchange.Box);
            if (fresh is not { IsMap: true })
            {
                Status = Localizer.Get("Assistant.Translate.Failed");
                return;
            }

            fresh.AddToReviewCommand = new RelayCommand(() => _ = AddToReviewAsync(fresh));
            exchange.PairWith(fresh);
            exchange.ShareMapsWith(fresh);
            fresh.InReview = exchange.InReview;
            WireTranslate(fresh);
            PutInPlace(exchange, fresh);
            WireEvidence(fresh);
            WireNote(fresh);
        }
        catch (Exception ex)
        {
            if (session == _session) Status = Localizer.Get("Assistant.Translate.Failed") + " " + Localizer.Reason(ex);
        }
        finally
        {
            exchange.SetTranslating(false);
        }
    }

    /// <summary>The map that takes another's place in the log, and in the map window when that one is open there.</summary>
    private void PutInPlace(ReaderExchange old, ReaderExchange shown)
    {
        var at = Exchanges.IndexOf(old);
        if (at >= 0) Exchanges[at] = shown;
        else Exchanges.Add(shown);
        if (MapView.IsOpen && ReferenceEquals(MapView.Exchange, old)) MapView.Open(shown);
    }
}
