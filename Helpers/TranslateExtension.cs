using System.ComponentModel;
using Microsoft.Maui.Controls.Xaml;
using ShubhMatchManager.Services;

namespace ShubhMatchManager.Helpers;

[ContentProperty(nameof(Key))]
public class TranslateExtension : IMarkupExtension<BindingBase>
{
    public string Key { get; set; } = string.Empty;

    public BindingBase ProvideValue(IServiceProvider serviceProvider)
    {
        return new Binding
        {
            Mode = BindingMode.OneWay,
            Path = $"[{Key}]",
            Source = LocalizationResourceManager.Instance
        };
    }

    object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider)
    {
        return ProvideValue(serviceProvider);
    }
}

public class LocalizationResourceManager : INotifyPropertyChanged
{
    public static LocalizationResourceManager Instance { get; } = new();

    private ILocalizationService? _localizationService;
    
    public event PropertyChangedEventHandler? PropertyChanged;

    private LocalizationResourceManager() { }

    public void Init(ILocalizationService service)
    {
        _localizationService = service;
        _localizationService.LanguageChanged += (s, e) =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); // Refresh all bindings
            });
        };
    }

    public string this[string key] => _localizationService?.GetString(key) ?? key;

    public string GetString(string key, string fallback)
    {
        if (_localizationService is null) return fallback;
        var val = _localizationService.GetString(key);
        return string.IsNullOrEmpty(val) ? fallback : val;
    }

    public string Format(string key, string fallbackFormat, params object[] args)
    {
        var fmt = GetString(key, fallbackFormat);
        try
        {
            return string.Format(fmt, args);
        }
        catch (FormatException)
        {
            return string.Format(fallbackFormat, args);
        }
    }
}
