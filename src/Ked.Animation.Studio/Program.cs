using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Ked.Animation.Studio;

internal sealed class App : Application
{
    [STAThread]
    public static void Main(string[] args) => AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            if (desktop.Args is [var file] && file.EndsWith(".kedmotion", StringComparison.OrdinalIgnoreCase))
            {
                try { window.OpenProject(Path.GetFullPath(file)); }
                catch (Exception ex) { window.Notify("파일을 열지 못했습니다. " + ex.Message, true); }
            }
            window.StartClock();
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
