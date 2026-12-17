using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace CogniCustos.Ui.Views;

/// <summary>Design 54, R4: keeps which parts the student folded away (the shell does; a sample window keeps them until it closes).</summary>
public interface IFoldMemory
{
    /// <summary>True open, false folded, null when the student never touched this part.</summary>
    bool? PartOpen(string part);

    void SetPartOpen(string part, bool open);
}

/// <summary>
/// Design 54: one part of a card the student can fold away. Its head always stays: the chevron, the title and, while the
/// part is folded, one line that says what is inside. The choice belongs to the part, not to the card: folding the mail's
/// details once keeps them folded in the next mail and after a restart.
/// </summary>
public sealed class FoldSection : Expander
{
    /// <summary>The name the choice is kept under, for example "mail.details". Empty: not kept.</summary>
    public static readonly StyledProperty<string?> PartProperty = AvaloniaProperty.Register<FoldSection, string?>(nameof(Part));

    /// <summary>What the folded head says about the content, on one line.</summary>
    public static readonly StyledProperty<string?> SummaryProperty = AvaloniaProperty.Register<FoldSection, string?>(nameof(Summary));

    /// <summary>The student pressed the head (not raised while a kept choice is restored); the sizes are still those before it.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> ToggledEvent =
        RoutedEvent.Register<FoldSection, RoutedEventArgs>(nameof(Toggled), RoutingStrategies.Bubble);

    private IFoldMemory? _memory;
    private bool _restoring;

    public string? Part
    {
        get => GetValue(PartProperty);
        set => SetValue(PartProperty, value);
    }

    public string? Summary
    {
        get => GetValue(SummaryProperty);
        set => SetValue(SummaryProperty, value);
    }

    public event EventHandler<RoutedEventArgs>? Toggled
    {
        add => AddHandler(ToggledEvent, value);
        remove => RemoveHandler(ToggledEvent, value);
    }

    protected override Type StyleKeyOverride => typeof(FoldSection);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _memory = this.FindAncestorOfType<ShellView>()?.DataContext as IFoldMemory;
        if (Part is not { Length: > 0 } part || _memory?.PartOpen(part) is not { } open) return;
        _restoring = true;
        SetCurrentValue(IsExpandedProperty, open);
        _restoring = false;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _memory = null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsExpandedProperty || _restoring || _memory is null) return;
        if (Part is { Length: > 0 } part) _memory.SetPartOpen(part, IsExpanded);
        RaiseEvent(new RoutedEventArgs(ToggledEvent));
    }
}
