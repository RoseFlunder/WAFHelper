using System.ComponentModel;
using Avalonia.Data;
using WafHelper.Core.Localization;

namespace WafHelper.App.Localization;

/// <summary>Bindable access to <see cref="Loc"/>; raises change notifications when the language is switched.</summary>
public sealed class Localizer : INotifyPropertyChanged
{
    public static Localizer Instance { get; } = new();

    private Localizer() => Loc.LanguageChanged += () =>
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    };

    public string this[string key] => Loc.T(key);

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>XAML: <c>Text="{l:Tr Ui_Squad}"</c> — a live binding that follows the selected language.</summary>
public sealed class TrExtension(string key)
{
    public string Key { get; } = key;

    public object ProvideValue(IServiceProvider serviceProvider) =>
        new ReflectionBinding($"[{Key}]") { Source = Localizer.Instance, Mode = BindingMode.OneWay };
}
