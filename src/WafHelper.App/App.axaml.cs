using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WafHelper.App.ViewModels;
using WafHelper.App.Views;
using WafHelper.Core.Localization;

namespace WafHelper.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var settings = AppSettings.Load();
        if (!string.IsNullOrWhiteSpace(settings.GameFolder)) GameTerms.GameFolder = settings.GameFolder;
        Loc.SetLanguage(settings.Language);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainViewModel(settings);
            desktop.MainWindow = new MainWindow { DataContext = vm };
            desktop.ShutdownRequested += (_, _) => vm.Dispose();
            _ = vm.LoadSelectedAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
