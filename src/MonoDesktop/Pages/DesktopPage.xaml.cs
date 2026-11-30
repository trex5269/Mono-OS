using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.Core;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Pages;

public sealed partial class DesktopPage : Page
{
    // Геометрия и математика перетаскивания — в Core (тестируется без UI):
    // DesktopShortcutLayout.CellWidth / CellHeight / CanvasPadding / PixelsToCell.
    private const double CellWidth = DesktopShortcutLayout.CellWidth;
    private const double CellHeight = DesktopShortcutLayout.CellHeight;
    private const double CanvasPadding = DesktopShortcutLayout.CanvasPadding;

    public DesktopViewModel ViewModel { get; }

    /// <summary>
    /// Версия оболочки на карточке бренда. Берётся из сборки через
    /// MonoAppInfo (Stage 12.4): hardcoded «v0.2.0» расходился с csproj.
    /// </summary>
    public string VersionCaption { get; } = MonoAppInfo.ShellCaption;

    public DesktopPage()
    {
        ViewModel = App.Services.GetRequiredService<DesktopViewModel>();

        InitializeComponent();

        // Число строк И видимых колонок зависит от размера зоны ярлыков.
        SizeChanged += OnRootSizeChanged;
        Loaded += (_, _) => UpdateGridSize();
    }

    private void OnRootSizeChanged(object sender, SizeChangedEventArgs e)
        => UpdateGridSize();

    /// <summary>
    /// Раскладка по фактическому размеру хоста (Stage 12.2).
    ///
    /// Колонки считаются, а не берутся из константы: ширина хоста задана в
    /// DIP и одинакова при любом DPI, но при будущем изменении ширины зоны
    /// ограничение останется корректным. Попадание мышью и перемещение идут
    /// в тех же координатах (DIP), поэтому масштаб DPI уже учтён WinUI.
    /// </summary>
    private void UpdateGridSize()
    {
        // До первой раскладки ActualWidth = 0. Если бы мы посчитали колонки
        // в этот момент, получилась бы одна, и нормализация сжала бы
        // сохранённую раскладку пользователя. Ждём реальных размеров.
        if (IconsHost.ActualHeight <= 0 || IconsHost.ActualWidth <= 0)
        {
            return;
        }

        // Canvas растянут на всю высоту/ширину хоста; крайние отступы по
        // 12 DIP заложены в позиции ярлыков (CellToPixels), поэтому
        // полезный размер — минус отступы с обеих сторон.
        var availableHeight = IconsHost.ActualHeight - CanvasPadding * 2;
        var availableWidth = IconsHost.ActualWidth - CanvasPadding * 2;

        var rows = Math.Max(1, (int)(availableHeight / CellHeight));
        var columns = Math.Max(1, (int)(availableWidth / CellWidth));

        // Ширина хоста — 240 DIP: укладываются ровно две колонки (2×104+24=232).
        columns = Math.Clamp(columns, 1, DesktopShortcutLayout.MaxColumns);

        if (rows != ViewModel.GridRows || columns != ViewModel.GridColumns)
        {
            ViewModel.GridRows = rows;
            ViewModel.GridColumns = columns;
            ViewModel.Reload();
        }
    }

    // ================== Запуск ==================

    private async void OnIconOpenClick(object sender, RoutedEventArgs e)
    {
        if (IconFrom(sender) is { } icon)
        {
            await ViewModel.LaunchAsync(icon);
        }
    }

    private void OnIconRemoveClick(object sender, RoutedEventArgs e)
    {
        if (IconFrom(sender) is { } icon)
        {
            ViewModel.RemoveCommand.Execute(icon);
        }
    }

    /// <summary>
    /// Показ только применимых пунктов меню (Stage 13.6): «Закрепить в Dock»
    /// имеет смысл для незакреплённого, «Открепить» — для закреплённого.
    /// Видимость решается здесь, а не x:Bind: биндинги в ContextFlyout
    /// ломают XAML-компилятор WinAppSDK 2.7 (WMC9999).
    /// </summary>
    private void OnIconMenuOpening(object sender, object e)
    {
        if (sender is not MenuFlyout menu
            || (menu.Target as FrameworkElement)?.DataContext is not DesktopIconItem icon)
        {
            return;
        }

        var pinned = App.Services.GetRequiredService<Services.DockService>()
            .IsPinned(icon.Shortcut.Target);

        foreach (var item in menu.Items.OfType<MenuFlyoutItem>())
        {
            item.Visibility = item.Text switch
            {
                "Закрепить в Dock" => pinned ? Visibility.Collapsed : Visibility.Visible,
                "Открепить от Dock" => pinned ? Visibility.Visible : Visibility.Collapsed,
                _ => Visibility.Visible,
            };
        }
    }

    /// <summary>Закрепление ярлыка рабочего стола в Dock.</summary>
    private void OnIconPinDockClick(object sender, RoutedEventArgs e)
    {
        if (IconFrom(sender) is { } icon)
        {
            ViewModel.PinToDock(icon);
        }
    }

    /// <summary>Открепление ярлыка рабочего стола из Dock.</summary>
    private void OnIconUnpinDockClick(object sender, RoutedEventArgs e)
    {
        if (IconFrom(sender) is { } icon)
        {
            ViewModel.UnpinFromDock(icon);
        }
    }

    private static DesktopIconItem? IconFrom(object sender)
        => (sender as FrameworkElement)?.DataContext as DesktopIconItem;

    // ================== Жест: клик запускает, drag перемещает ==================

    private readonly DesktopIconGesture _gesture = new();
    private DesktopIconItem? _dragIcon;
    private FrameworkElement? _dragContainer;
    private Windows.Foundation.Point _dragStartPoint;
    private Windows.Foundation.Point _iconOrigin;
    private Microsoft.UI.Input.InputCursor? _grabCursor;
    private bool _dragBegun;
    private bool _captured;

    /// <summary>
    /// Нажатие на хосте ярлыков. Обработчик на хосте, а не на элементе шаблона:
    /// события шаблона DataTemplate не приходили (диагностика показала пустой
    /// лог), из-за чего перетаскивание не начиналось вовсе. Хост получает
    /// события всегда, а координаты сразу в системе Canvas.
    ///
    /// Захват указателя здесь НЕ берётся: захват на нажатии переадресует все
    /// последующие события хосту и ломает распознавание клика. Захватываем
    /// только после того, как движение превысило порог (см. Moved).
    /// </summary>
    private void OnHostPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(IconsHost);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var icon = FindIconAt(point.Position, out var container);
        _gesture.Press(icon?.Id, point.Position.X, point.Position.Y);

        if (icon is null)
        {
            _dragIcon = null;
            _dragContainer = null;
            return;
        }

        // Запуск не должен зависеть от контейнера: даже если ItemsControl ещё
        // не создал визуальный элемент (или его не удалось найти), отпускание
        // обязано запустить приложение. Контейнер нужен только переносу.
        _dragIcon = icon;
        _dragContainer = container;
        _dragStartPoint = point.Position;
        _iconOrigin = new Windows.Foundation.Point(icon.IconLeft, icon.IconTop);
    }

    private void OnHostPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragIcon is null)
        {
            return;
        }

        var position = e.GetCurrentPoint(IconsHost).Position;
        _gesture.MoveTo(position.X, position.Y);

        if (!_gesture.IsDragging)
        {
            return;
        }

        // Перенос без найденного контейнера невозможен — но жест не ломается:
        // он просто остаётся кликом (запуск сработает на отпускании).
        if (_dragContainer is null)
        {
            return;
        }

        if (!_dragBegun)
        {
            _dragBegun = true;

            // Захват берётся ровно один раз — в момент, когда жест стал
            // переносом. Перемещения приходят даже за пределами хоста,
            // поэтому бросок «в воздух» не теряется.
            _captured = IconsHost.CapturePointer(e.Pointer);

            try
            {
                ProtectedCursor = _grabCursor ??=
                    Microsoft.UI.Input.InputSystemCursor.Create(
                        Microsoft.UI.Input.InputSystemCursorShape.SizeAll);
            }
            catch
            {
                // Курсор недоступен — перетаскивание продолжает работать.
            }
        }

        var dx = position.X - _dragStartPoint.X;
        var dy = position.Y - _dragStartPoint.Y;
        Canvas.SetLeft(_dragContainer, Math.Max(0, _iconOrigin.X + dx));
        Canvas.SetTop(_dragContainer, Math.Max(0, _iconOrigin.Y + dy));
    }

    private async void OnHostPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_dragIcon is null)
        {
            _gesture.Cancel();
            return;
        }

        var icon = _dragIcon;
        var outcome = _gesture.Release();

        if (outcome == DesktopGestureOutcome.Move && _dragContainer is not null)
        {
            var position = e.GetCurrentPoint(IconsHost).Position;
            ResetDrag();

            // Математика ячейки — в Core (проверено тестами).
            var (column, row) = DesktopShortcutLayout.PixelsToCell(
                position.X, position.Y, ViewModel.GridRows, ViewModel.GridColumns);

            ViewModel.MoveTo(icon, column, row);
            return;
        }

        ResetDrag();

        // Одиночный клик по ярлыку запускает приложение. Раньше запуск жил
        // только на DoubleTapped; жест теперь решается по факту движения,
        // поэтому путаницы «клик или перенос» нет.
        if (outcome is DesktopGestureOutcome.Launch)
        {
            await ViewModel.LaunchAsync(icon);
        }
    }

    /// <summary>Указатель ушёл с хоста без отпускания кнопки — жест отменяем.</summary>
    private void OnHostPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_gesture.IsDragging)
        {
            _gesture.Cancel();
            _dragIcon = null;
            _dragContainer = null;
        }
    }

    private void OnHostPointerCaptureLost(object sender, PointerRoutedEventArgs e)
        => ResetDrag();

    private void ResetDrag()
    {
        if (_captured)
        {
            _captured = false;
            IconsHost.ReleasePointerCaptures();
        }

        _dragIcon = null;
        _dragContainer = null;
        _dragBegun = false;

        try
        {
            ProtectedCursor = null;
        }
        catch
        {
            // Курсор мог быть уже освобождён.
        }
    }

    /// <summary>
    /// Ярлык под точкой (в координатах хоста). Прямой перебор модели:
    /// Canvas-координаты известны из <see cref="DesktopIconItem"/>, поэтому
    /// попадание вычисляется без обхода визуального дерева.
    /// </summary>
    private DesktopIconItem? FindIconAt(
        Windows.Foundation.Point position, out FrameworkElement? container)
    {
        container = null;

        foreach (var icon in ViewModel.Icons)
        {
            if (DesktopShortcutLayout.HitTest(
                    icon.Column, icon.Row, position.X, position.Y))
            {
                container = FindContainer(icon);
                return icon;
            }
        }

        return null;
    }

    /// <summary>
    /// Контейнер ярлыка в визуальном дереве (для живого перемещения).
    ///
    /// Поиск рекурсивный: ItemsControl кладёт элементы внутрь ItemsPresenter,
    /// поэтому среди прямых детей хоста контейнеров нет. Плоский перебор
    /// возвращал null, и перетаскивание не начиналось вовсе.
    /// </summary>
    private FrameworkElement? FindContainer(DesktopIconItem icon)
        => FindContainerCore(IconsHost, icon, depth: 0);

    private static FrameworkElement? FindContainerCore(
        Microsoft.UI.Xaml.DependencyObject root, DesktopIconItem icon, int depth)
    {
        // Глубина ограничена: защита от неожиданно глубокого дерева.
        if (depth > 8)
        {
            return null;
        }

        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element && ReferenceEquals(element.DataContext, icon))
            {
                return element;
            }

            if (FindContainerCore(child, icon, depth + 1) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
