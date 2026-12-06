using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace PzMapWizard.App;

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        // A muted green accent for primary buttons and focus outlines.
        Resources["SystemAccentColor"] = Color.FromRgb(0x3B, 0x6B, 0x36);
        Resources["SystemAccentColorDark1"] = Color.FromRgb(0x33, 0x5E, 0x2F);
        Resources["SystemAccentColorDark2"] = Color.FromRgb(0x2B, 0x50, 0x28);
        Resources["SystemAccentColorLight1"] = Color.FromRgb(0x4A, 0x7E, 0x44);
        RequestedThemeVariant = ThemeVariant.Light;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
