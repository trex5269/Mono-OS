using System;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MonoDesktop.Core;
using MonoDesktop.Messages;
namespace MonoDesktop.Controls;

/// <summary>
/// Единая шапка встроенного приложения Mono (Stage 10.1): название, кнопка
/// «Домой», свернуть, развернуть/восстановить, закрыть. Все действия реальные:
///  · «Домой»  — возврат на рабочий стол (приложение остаётся открытым);
///  · свернуть — приложение уходит в Dock, оболочка продолжает работать (Stage 11.2);
///  · развернуть — переключение fullscreen/окно;
///  · закрыть  — приложение закрывается, оболочка возвращается на рабочий стол.
///
/// Заголовок и состояние кнопок приходят из <see cref="MonoAppSession"/>, поэтому
/// шапка не дублирует логику навигации — только отправляет запросы.
/// </summary>
public sealed partial class MonoAppHeader : UserControl
{
    private MonoAppSession? _session;
    private string _appId = string.Empty;

    public MonoAppHeader()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>Id приложения, которому принадлежит шапка (задаётся в XAML).</summary>
    public string AppId { get; set; } = string.Empty;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _appId = string.IsNullOrWhiteSpace(AppId)
            ? MonoAppCatalog.Find(AppId)?.Id ?? AppId
            : AppId;

        _session = App.Services.GetService<MonoAppSession>();
        if (_session is not null)
        {
            _session.Changed += OnSessionChanged;
        }

        UpdateTitle();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_session is not null)
        {
            _session.Changed -= OnSessionChanged;
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e) => UpdateTitle();

    private void UpdateTitle()
    {
        var app = MonoAppCatalog.Find(_appId);
        TitleText.Text = app?.Name ?? "Mono";
        GlyphText.Text = app?.Glyph ?? string.Empty;

        // Stage 13.4/13.5: Mono Web показывает фирменный вектор, остальные —
        // глиф MDL2. Знак и глиф взаимоисключающи, двойной отрисовки нет.
        var isMonoWeb = string.Equals(
            app?.Id, MonoAppCatalog.BrowserId, StringComparison.OrdinalIgnoreCase);
        WebIcon.Visibility = isMonoWeb ? Visibility.Visible : Visibility.Collapsed;
        GlyphText.Visibility = isMonoWeb ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Свернуть приложение (НЕ окно оболочки): страница уходит в Dock,
    /// Mono остаётся на экране. Stage 11.2 — исправление критического дефекта,
    /// когда кнопка «Свернуть» сворачивала всю оболочку.
    /// </summary>
    private void OnMinimizeClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new MinimizeMonoAppMessage(_appId));

    /// <summary>Развернуть/восстановить оболочку.</summary>
    private void OnMaximizeClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new WindowToggleMaximizeRequest());

    /// <summary>Закрыть приложение (вернуться на рабочий стол; ресурсы освобождаются страницей).</summary>
    private void OnCloseClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new CloseMonoAppMessage(_appId));
}
