namespace AppTimeTracker_Chronos_;

/// <summary>Оформление кнопок-переключателей (выбран/не выбран) в едином стиле.</summary>
public static class SegmentButtonStyle
{
    public static void Apply(Button button, bool selected)
    {
        var resources = Application.Current?.Resources;
        var primary = resources?["Primary"] as Color ?? Colors.MediumPurple;
        var selectedText = resources?["White"] as Color ?? Colors.White;
        var idleText = Application.Current?.RequestedTheme == AppTheme.Dark
            ? resources?["PrimaryDark"] as Color ?? primary
            : primary;

        button.BackgroundColor = selected ? primary : Colors.Transparent;
        button.TextColor = selected ? selectedText : idleText;
        button.BorderColor = primary;
        button.BorderWidth = 1;
        button.CornerRadius = 8;
    }
}
