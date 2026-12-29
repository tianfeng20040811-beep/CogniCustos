using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml.MarkupExtensions;

namespace CogniCustos.Ui.Mvvm;

/// <summary>
/// Design 49, R5: a colour whose name is data ("PlanHue3", "DoneInk"): <c>mvvm:Tint.Background="{Binding Fill}"</c>. The view-model
/// names a token and the control is tied to it as DynamicResource ties one, so a change of theme redraws it. An empty name clears it.
/// </summary>
public static class Tint
{
    public static readonly AttachedProperty<string?> BackgroundProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Background", typeof(Tint));
    public static readonly AttachedProperty<string?> ForegroundProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Foreground", typeof(Tint));
    public static readonly AttachedProperty<string?> BorderProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Border", typeof(Tint));
    public static readonly AttachedProperty<string?> FillProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Fill", typeof(Tint));

    static Tint()
    {
        BackgroundProperty.Changed.AddClassHandler<Control>((c, e) => Tie(c, Of(c, Avalonia.Controls.Border.BackgroundProperty, TemplatedBackground), e));
        ForegroundProperty.Changed.AddClassHandler<Control>((c, e) => Tie(c, TextElement.ForegroundProperty, e));
        BorderProperty.Changed.AddClassHandler<Control>((c, e) => Tie(c, Of(c, Avalonia.Controls.Border.BorderBrushProperty, TemplatedBorder), e));
        FillProperty.Changed.AddClassHandler<Control>((c, e) => Tie(c, Shape.FillProperty, e));
    }

    private static AvaloniaProperty TemplatedBackground => Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty;

    private static AvaloniaProperty TemplatedBorder => Avalonia.Controls.Primitives.TemplatedControl.BorderBrushProperty;

    public static string? GetBackground(Control c) => c.GetValue(BackgroundProperty);

    public static void SetBackground(Control c, string? value) => c.SetValue(BackgroundProperty, value);

    public static string? GetForeground(Control c) => c.GetValue(ForegroundProperty);

    public static void SetForeground(Control c, string? value) => c.SetValue(ForegroundProperty, value);

    public static string? GetBorder(Control c) => c.GetValue(BorderProperty);

    public static void SetBorder(Control c, string? value) => c.SetValue(BorderProperty, value);

    public static string? GetFill(Control c) => c.GetValue(FillProperty);

    public static void SetFill(Control c, string? value) => c.SetValue(FillProperty, value);

    private static AvaloniaProperty Of(Control c, AvaloniaProperty border, AvaloniaProperty templated) =>
        c is Avalonia.Controls.Primitives.TemplatedControl ? templated : border;

    private static void Tie(Control control, AvaloniaProperty property, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is string { Length: > 0 } key) control[!property] = new DynamicResourceExtension(key);
        else control.ClearValue(property);
    }
}
