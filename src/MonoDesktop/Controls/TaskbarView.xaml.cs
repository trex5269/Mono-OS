using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System.Linq;
using MonoDesktop.Services;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Controls;

public sealed partial class TaskbarView : UserControl
{
    private MonoDesktop.ViewModels.DockChipItem? _contextChip;

    public TaskbarViewModel ViewModel { get; }

    public TaskbarView()
    {
        // Централизованный DI: ViewModel из App.Services.
        ViewModel = App.Services.GetRequiredService<TaskbarViewModel>();

        InitializeComponent();

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Initialize();
        Loaded -= OnLoaded;
    }

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        // Меню закрывается автоматически при нажатии пункта.
        new AboutWindow().Activate();
    }

    private void OnAppsClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ToggleAppLibraryMessage());

    private void OnFilesClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.OpenMonoFilesMessage());

    private void OnSettingsClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.OpenSettingsMessage());

    private void OnCalculatorClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new MonoDesktop.Messages.OpenMonoAppMessage(
            MonoDesktop.Core.MonoAppCatalog.CalculatorId));

    private void OnNotesClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new MonoDesktop.Messages.OpenMonoAppMessage(
            MonoDesktop.Core.MonoAppCatalog.NotesId));

    private void OnBrowserClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new MonoDesktop.Messages.OpenMonoAppMessage(
            MonoDesktop.Core.MonoAppCatalog.BrowserId));

    private void OnSwitcherClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ToggleSwitcherMessage());

    private void OnDesktopClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ShowDesktopMessage());

    /// <summary>Часы/дата → панель быстрых настроек и календаря (Stage 9.5).</summary>
    private void OnClockClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ToggleQuickSettingsMessage());

    /// <summary>
    /// Показ только применимых пунктов меню чипа (вместо Visibility-биндингов:
    /// x:Bind в ContextFlyout MenuFlyout вызывал WMC9999-краш компилятора).
    /// </summary>
    private void OnChipMenuOpening(object sender, object e)
    {
        if (sender is not MenuFlyout menu
            || (menu.Target as FrameworkElement)?.DataContext is not MonoDesktop.ViewModels.DockChipItem chip)
        {
            return;
        }

        _contextChip = chip;
        foreach (var item in menu.Items.OfType<MenuFlyoutItem>())
        {
            // Встроенное приложение Mono не имеет hwnd, но его окном служит
            // страница оболочки: «Свернуть»/«Закрыть» для него реальны (Stage 11.2).
            var canOperate = chip.HasWindow || (chip.IsMonoApp && chip.IsRunning);

            item.Visibility = item.Text switch
            {
                "Открыть" => chip.WindowKey is null
                    ? Visibility.Visible : Visibility.Collapsed,
                "Закрепить" => chip.CanPin
                    ? Visibility.Visible : Visibility.Collapsed,
                "Открепить" => chip.CanUnpin
                    ? Visibility.Visible : Visibility.Collapsed,
                "Свернуть" or "Закрыть" => canOperate
                    ? Visibility.Visible : Visibility.Collapsed,
                // «Развернуть» для страницы оболочки не имеет смысла.
                "Развернуть" => chip.HasWindow
                    ? Visibility.Visible : Visibility.Collapsed,
                _ => Visibility.Visible,
            };
        }
    }

    private void OnWindowButtonClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MonoDesktop.ViewModels.DockChipItem chip)
        {
            ViewModel.ActivateOrMinimizeCommand.Execute(chip);
        }
    }

    private MonoDesktop.ViewModels.DockChipItem? ChipFromMenuItem(object sender)
        => sender is MenuFlyoutItem
            ? _contextChip
            : (sender as FrameworkElement)?.DataContext as MonoDesktop.ViewModels.DockChipItem;

    private void OnWindowLaunchClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            // «Открыть» у свёрнутого Mono-приложения обязан именно открыть его
            // (а не свернуть по признаку активности) — шлём запрос напрямую.
            if (chip.IsMonoApp)
            {
                WeakReferenceMessenger.Default.Send(
                    new MonoDesktop.Messages.OpenMonoAppMessage(chip.LaunchPath));
                return;
            }

            ViewModel.ActivateOrMinimizeCommand.Execute(chip);
        }
    }

    private void OnWindowPinClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.PinRunning(chip);
        }
    }

    private void OnWindowUnpinClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.Unpin(chip);
        }
    }

    private void OnWindowMinimizeClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.MinimizeWindowCommand.Execute(chip);
        }
    }

    private void OnWindowMaximizeClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.MaximizeWindowCommand.Execute(chip);
        }
    }

    private void OnWindowCloseClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.CloseWindowCommand.Execute(chip);
        }
    }

    // ================== Системный трей (Stage 7.5) ==================

    /// <summary>Слайдер не биндим напрямую: значение применяется при каждом сдвиге.</summary>
    private void OnVolumeSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        ViewModel.SetVolumePercent((int)e.NewValue);
    }

    /// <summary>Открытие флайаута: слайдер синхронизируется с текущей громкостью.</summary>
    private void OnVolumeFlyoutOpening(object sender, object e)
    {
        VolumeSlider.Value = ViewModel.VolumePercent;
    }
}
