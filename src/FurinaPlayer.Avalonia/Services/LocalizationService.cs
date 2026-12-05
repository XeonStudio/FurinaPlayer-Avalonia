using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia.Data;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Services;

public sealed class LocEntry : INotifyPropertyChanged
{
    public string Key { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal LocEntry(string key)
    {
        Key = key;
    }

    public string Value => string.IsNullOrEmpty(Key) ? string.Empty : Loc.T(Key);

    internal void NotifyChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }
}

/// <summary>
/// Singleton reactive localization proxy wrapping <see cref="Loc"/> for Avalonia XAML and ViewModels.
/// </summary>
public sealed class LocProxy : INotifyPropertyChanged
{
    private readonly ConcurrentDictionary<string, LocEntry> _entries = new(StringComparer.Ordinal);

    public static LocProxy Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    private LocProxy()
    {
        Loc.LanguageChanged += OnCoreLanguageChanged;
    }

    public string this[string key] => string.IsNullOrEmpty(key) ? string.Empty : Loc.T(key);

    public string CurrentLanguage => Loc.CurrentLanguage;

    public IReadOnlyList<LanguageOption> SupportedLanguages => Loc.SupportedLanguages;

    public LocEntry Entry(string key) => _entries.GetOrAdd(key ?? string.Empty, k => new LocEntry(k));

    public string Get(string key) => string.IsNullOrEmpty(key) ? string.Empty : Loc.T(key);

    public string Format(string key, params object?[] args) => Loc.F(key, args);

    public void SetLanguage(string code, SettingsService? settings = null)
    {
        Loc.CurrentLanguage = code;
        settings?.Update(s => s.Language = Loc.CurrentLanguage);
    }

    private void OnCoreLanguageChanged(string _)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            RaiseIndexerChanged();
        }
        else
        {
            Dispatcher.UIThread.Post(RaiseIndexerChanged);
        }
    }

    private void RaiseIndexerChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        foreach (LocEntry entry in _entries.Values)
        {
            entry.NotifyChanged();
        }
    }
}

/// <summary>
/// XAML markup extension providing live-updating localized strings from <see cref="LocProxy.Instance"/>.
/// Usage: Text="{services:Tr '设置'}"
/// </summary>
public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key)
    {
        Key = key;
    }

    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        return new Binding(nameof(LocEntry.Value), BindingMode.OneWay)
        {
            Source = LocProxy.Instance.Entry(Key)
        };
    }
}
