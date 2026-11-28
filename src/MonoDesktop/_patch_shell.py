import re

p = 'ShellWindow.xaml.cs'
s = open(p, encoding='utf-8').read()

# 1) usings
old = """using Microsoft.UI.Xaml.Input;
using MonoDesktop.Messages;"""
new = """using Microsoft.UI.Xaml.Input;
using MonoDesktop.Platform;
using MonoDesktop.Messages;"""
assert old in s, 'usings anchor'
s = s.replace(old, new, 1)

# 2) VM-свойства (после свойства лаунчера)
old = """    /// <summary>ViewModel лаунчера приложений (до InitializeComponent: нужен x:Bind).</summary>
    public AppLibraryViewModel AppLibraryViewModel { get; } =
        App.Services.GetRequiredService<AppLibraryViewModel>();
"""
new = """    /// <summary>ViewModel лаунчера приложений (до InitializeComponent: нужен x:Bind).</summary>
    public AppLibraryViewModel AppLibraryViewModel { get; } =
        App.Services.GetRequiredService<AppLibraryViewModel>();

    /// <summary>ViewModel переключателя окон.</summary>
    public MonoFiles.ViewModels.SwitcherViewModel SwitcherViewModel { get; } =
        App.Services.GetRequiredService<MonoFiles.ViewModels.SwitcherViewModel>();

    private HotkeyRegistration? _hotkey;
"""
assert old in s, 'props anchor'
s = s.replace(old, new, 1)

# 3) подписки
old = """        // Приложение запущено из лаунчера — закрываем сетку.
        AppLibraryViewModel.AppLaunched += (_, _) => HideAppLibrary();
"""
new = """        // Приложение запущено из лаунчера — закрываем сетку.
        AppLibraryViewModel.AppLaunched += (_, _) => HideAppLibrary();

        // Переключатель окон: активировано окно — свитчер закрывается.
        SwitcherViewModel.WindowActivated += (_, _) => HideSwitcher();

        // Alt+Tab → свитчер Mono (RegisterHotKey, без хуков клавиатуры).
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        _hotkey = HotkeyRegistration.TryRegisterAltTabSwitcher(hwnd);
        Microsoft.UI.Xaml.Media.HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
"""
assert old in s, 'subs anchor'
s = s.replace(old, new, 1)

# 4) Dispose hotkey
old = """            App.Services.GetRequiredService<ThemeService>().Dispose();
            Design.Shadow.UnregisterReceiver(Wallpaper);"""
new = """            App.Services.GetRequiredService<ThemeService>().Dispose();
            _hotkey?.Dispose();
            Design.Shadow.UnregisterReceiver(Wallpaper);"""
assert old in s, 'dispose anchor'
s = s.replace(old, new, 1)

# 5) Esc-цепочка: свитчер → лаунчер → Mono Files
old = """        else if (e.Key == Windows.System.VirtualKey.Escape
                 && ContentFrame.CurrentSourcePageType == typeof(MonoFiles.Pages.MonoFilesPage))
        {
            // Esc из Mono Files — возврат на рабочий стол.
            GoToDesktop();
            e.Handled = true;
        }
    }"""
new = """        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            // Esc: свитчер → лаунчер → Mono Files (возврат на рабочий стол).
            if (SwitcherOverlay.Visibility == Visibility.Visible)
            {
                HideSwitcher();
                e.Handled = true;
                return;
            }

            if (AppLibraryOverlay.Visibility == Visibility.Visible)
            {
                HideAppLibrary();
                e.Handled = true;
                return;
            }

            if (ContentFrame.CurrentSourcePageType == typeof(MonoFiles.Pages.MonoFilesPage))
            {
                GoToDesktop();
                e.Handled = true;
            }
        }
    }"""
assert old in s, 'esc anchor'
s = s.replace(old, new, 1)

# 6) методы свитчера в конец класса
old = """    private void ExitFullScreen()
    {
        if (IsFullScreen && _overlappedPresenter is not null)
        {
            _overlappedPresenter.SetBorderAndTitleBar(true, true);
            AppWindow.SetPresenter(_overlappedPresenter);
            _overlappedPresenter.Maximize();
        }
    }
}"""
new = """    private void ExitFullScreen()
    {
        if (IsFullScreen && _overlappedPresenter is not null)
        {
            _overlappedPresenter.SetBorderAndTitleBar(true, true);
            AppWindow.SetPresenter(_overlappedPresenter);
            _overlappedPresenter.Maximize();
        }
    }

    // ================== Переключатель окон ==================

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == HotkeyRegistration.WM_HOTKEY
            && unchecked((int)(long)wParam) == HotkeyRegistration.IdSwitchWindows)
        {
            ToggleSwitcher();
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void ToggleSwitcher()
    {
        if (SwitcherOverlay.Visibility == Visibility.Visible)
        {
            HideSwitcher();
        }
        else
        {
            ShowSwitcher();
        }
    }

    private void ShowSwitcher()
    {
        SwitcherViewModel.Refresh();
        SwitcherOverlay.Visibility = Visibility.Visible;
        SwitcherGrid.SelectedIndex = IndexOfForeground();
        _ = SwitcherGrid.Focus(FocusState.Programmatic);
    }

    private void HideSwitcher()
        => SwitcherOverlay.Visibility = Visibility.Collapsed;

    private void OnSwitcherBackdropTapped(object sender, TappedRoutedEventArgs e)
        => HideSwitcher();

    private void OnSwitcherPanelTapped(object sender, TappedRoutedEventArgs e)
        => e.Handled = true;

    private void OnSwitcherItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is MonoFiles.ViewModels.SwitcherTileItem tile)
        {
            SwitcherViewModel.ActivateCommand.Execute(tile);
        }
    }

    private void OnSwitcherTileClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MonoFiles.ViewModels.SwitcherTileItem tile)
        {
            SwitcherViewModel.ActivateCommand.Execute(tile);
        }
    }

    private void OnSwitcherKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var count = SwitcherViewModel.Windows.Count;
        if (count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Windows.System.VirtualKey.Left:
            case Windows.System.VirtualKey.Up:
                SwitcherGrid.SelectedIndex = Math.Max(0, SwitcherGrid.SelectedIndex - 1);
                e.Handled = true;
                break;
            case Windows.System.VirtualKey.Right:
            case Windows.System.VirtualKey.Down:
            case Windows.System.VirtualKey.Tab:
                SwitcherGrid.SelectedIndex = Math.Min(count - 1, SwitcherGrid.SelectedIndex + 1);
                e.Handled = true;
                break;
            case Windows.System.VirtualKey.Enter:
            case Windows.System.VirtualKey.Space:
                if (SwitcherGrid.SelectedItem is MonoFiles.ViewModels.SwitcherTileItem tile)
                {
                    SwitcherViewModel.ActivateCommand.Execute(tile);
                }
                e.Handled = true;
                break;
            case Windows.System.VirtualKey.Escape:
                HideSwitcher();
                e.Handled = true;
                break;
        }
    }

    /// <summary>Индекс окна переднего плана в списке свитчера.</summary>
    private int IndexOfForeground()
    {
        var fg = App.Services.GetRequiredService<WindowMonitorService>().ForegroundKey;
        for (var i = 0; i < SwitcherViewModel.Windows.Count; i++)
        {
            if (SwitcherViewModel.Windows[i].Hwnd == fg)
            {
                return i;
            }
        }

        return 0;
    }
}"""
assert old in s, 'methods anchor'
s = s.replace(old, new, 1)

open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('ShellWindow.xaml.cs updated')
