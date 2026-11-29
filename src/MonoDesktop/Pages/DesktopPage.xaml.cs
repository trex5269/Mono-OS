using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Pages;

public sealed partial class DesktopPage : Page
{
    // Геометрия и математика перетаскивания — в Core (тестируется без UI):
    // DesktopShortcutLayout.CellWidth / CellHeight / CanvasPadding / PixelsToCell.
    private const double CellWidth = Core.DesktopShortcutLayout.CellWidth;
    private const double CellHeight = Core.DesktopShortcutLayout.CellHeight;
    private const double CanvasPadding = Core.DesktopShortcutLayout.CanvasPadding;

    public DesktopViewModel ViewModel { get; }

    public DesktopPage()
    {
        ViewModel = App.Services.GetRequiredService<DesktopViewModel>();

        InitializeComponent();

        // Число строк сетки зависит от высоты рабочей области.
        SizeChanged += OnRootSizeChanged;
        Loaded += (_, _) => UpdateGridRows();
    }

    private void OnRootSizeChanged(object sender, SizeChangedEventArgs e)
        => UpdateGridRows();

    private void UpdateGridRows()
    {
        var available = IconsHost.ActualHeight - CanvasPadding * 2;
        var rows = Math.Max(1, (int)(available / CellHeight));
        if (rows != ViewModel.GridRows)
        {
            ViewModel.GridRows = rows;
            ViewModel.Reload();
        }
    }

    // ================== Запуск ==================

    private async void OnIconDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (IconFrom(sender) is { } icon)
        {
            e.Handled = true;
            await ViewModel.LaunchAsync(icon);
        }
    }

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

    private static DesktopIconItem? IconFrom(object sender)
        => (sender as FrameworkElement)?.DataContext as DesktopIconItem;

    // ================== Перемещение ярлыков (pointer на хосте) ==================


    private DesktopIconItem? _dragIcon;
    private FrameworkElement? _dragContainer;
    private Windows.Foundation.Point _dragStartPoint;
    private Windows.Foundation.Point _iconOrigin;
    private bool _isDragging;
    private Microsoft.UI.Input.InputCursor? _grabCursor;

    /// <summary>
    /// Нажатие на хосте ярлыков. Обработчик на хосте, а не на элементе шаблона:
    /// события шаблона DataTemplate не приходили (диагностика показала пустой
    /// лог), из-за чего перетаскивание не начиналось вовсе. Хост получает
    /// события всегда, а координаты сразу в системе Canvas.
    /// </summary>
    private void OnHostPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(IconsHost);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var icon = FindIconAt(point.Position, out var container);
        if (icon is null || container is null)
        {
            return;
        }

        _dragIcon = icon;
        _dragContainer = container;
        _dragStartPoint = point.Position;
        _iconOrigin = new Windows.Foundation.Point(icon.IconLeft, icon.IconTop);
        _isDragging = false;

        // Захват указателя: перемещения приходят даже за пределами хоста,
        // поэтому бросок «в воздух» не теряется.
        IconsHost.CapturePointer(e.Pointer);
    }

    private void OnHostPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragIcon is null || _dragContainer is null)
        {
            return;
        }

        var position = e.GetCurrentPoint(IconsHost).Position;
        var dx = position.X - _dragStartPoint.X;
        var dy = position.Y - _dragStartPoint.Y;

        if (!_isDragging)
        {
            if (!Core.DesktopShortcutLayout.ExceedsDragThreshold(dx, dy))
            {
                return;
            }

            _isDragging = true;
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

        Canvas.SetLeft(_dragContainer, Math.Max(0, _iconOrigin.X + dx));
        Canvas.SetTop(_dragContainer, Math.Max(0, _iconOrigin.Y + dy));
    }

    private void OnHostPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_dragIcon is null)
        {
            return;
        }

        IconsHost.ReleasePointerCapture(e.Pointer);

        if (_isDragging)
        {
            var position = e.GetCurrentPoint(IconsHost).Position;
            var icon = _dragIcon;

            ResetDrag();

            // Математика ячейки — в Core (проверено тестами).
            var (column, row) = Core.DesktopShortcutLayout.PixelsToCell(
                position.X, position.Y, ViewModel.GridRows);

            ViewModel.MoveTo(icon, column, row);
            return;
        }

        ResetDrag();
    }

    private void OnHostPointerCaptureLost(object sender, PointerRoutedEventArgs e)
        => ResetDrag();

    private void ResetDrag()
    {
        _dragIcon = null;
        _dragContainer = null;
        _isDragging = false;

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
            if (Core.DesktopShortcutLayout.HitTest(
                    icon.Column, icon.Row, position.X, position.Y))
            {
                container = FindContainer(icon);
                return icon;
            }
        }

        return null;
    }

    /// <summary>Контейнер ярлыка в визуальном дереве (для живого перемещения).</summary>
    private FrameworkElement? FindContainer(DesktopIconItem icon)
    {
        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(IconsHost);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(IconsHost, i);
            if (child is FrameworkElement element && ReferenceEquals(element.DataContext, icon))
            {
                return element;
            }
        }

        return null;
    }
}
