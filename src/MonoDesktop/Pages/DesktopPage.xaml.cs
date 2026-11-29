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
    private const double CellWidth = 104;
    private const double CellHeight = 100;
    private const double CanvasPadding = 12;

    /// <summary>Максимум колонок сетки (совпадает с логикой раскладки в Core).</summary>
    private const int MaxColumns = 64;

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

    // ================== Перемещение ярлыков (pointer) ==================

    /// <summary>
    /// Порог, после которого нажатие считается перетаскиванием, а не кликом.
    /// Предотвращает случайный запуск приложения при перетаскивании.
    /// </summary>
    private const double DragThreshold = 6;

    private DesktopIconItem? _dragIcon;
    private Grid? _dragSource;
    private Windows.Foundation.Point _dragStartPoint;
    private bool _isDragging;
    private Microsoft.UI.Input.InputCursor? _grabCursor;

    /// <summary>
    /// Нажатие: запоминаем точку старта и захватываем указатель. Запуск
    /// приложения по двойному клику продолжает работать (порог не пройден).
    /// </summary>
    private void OnIconPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (IconFrom(sender) is not { } icon || sender is not Grid grid)
        {
            return;
        }

        var point = e.GetCurrentPoint(IconsHost);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragIcon = icon;
        _dragSource = grid;
        _dragStartPoint = point.Position;
        _isDragging = false;

        // Захват указателя: все перемещения приходят в плитку, даже если
        // курсор вышел за её пределы — броска «в воздух» не бывает.
        grid.CapturePointer(e.Pointer);
    }

    /// <summary>
    /// Перемещение: после порога плитка следует за курсором (позиция в Canvas),
    /// остальные ярлыки не сдвигаются — раскладка меняется только при отпускании.
    /// </summary>
    private void OnIconPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragIcon is null || sender is not Grid grid)
        {
            return;
        }

        var position = e.GetCurrentPoint(IconsHost).Position;
        var dx = position.X - _dragStartPoint.X;
        var dy = position.Y - _dragStartPoint.Y;

        if (!_isDragging)
        {
            if (Math.Abs(dx) < DragThreshold && Math.Abs(dy) < DragThreshold)
            {
                return;
            }

            _isDragging = true;

            // Курсор «перетаскивание» — понятная обратная связь вместо запрета.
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

        // Живое перемещение: Canvas.Left/Top через свойства элемента.
        var left = Canvas.GetLeft(grid);
        var top = Canvas.GetTop(grid);
        if (double.IsNaN(left))
        {
            left = _dragIcon.IconLeft;
        }

        if (double.IsNaN(top))
        {
            top = _dragIcon.IconTop;
        }

        Canvas.SetLeft(grid, Math.Max(0, left + (position.X - _dragStartPoint.X)));
        Canvas.SetTop(grid, Math.Max(0, top + (position.Y - _dragStartPoint.Y)));

        // Базовая точка двигается вместе с плиткой (иначе накопление сдвига).
        _dragStartPoint = position;
    }

    /// <summary>
    /// Отпускание: если было перетаскивание — фиксируем ячейку и сохраняем;
    /// если нет — обычный клик (двойной клик обработается отдельно).
    /// </summary>
    private void OnIconPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_dragIcon is null || sender is not Grid grid)
        {
            return;
        }

        grid.ReleasePointerCapture(e.Pointer);

        if (_isDragging)
        {
            var position = e.GetCurrentPoint(IconsHost).Position;
            var column = (int)Math.Floor((position.X - CanvasPadding - 50 + CellWidth / 2) / CellWidth);
            var row = (int)Math.Floor((position.Y - CanvasPadding - 48 + CellHeight / 2) / CellHeight);

            column = Math.Clamp(column, 0, MaxColumns - 1);
            row = Math.Clamp(row, 0, Math.Max(0, ViewModel.GridRows - 1));

            var icon = _dragIcon;
            ResetDrag(grid);
            ViewModel.MoveTo(icon, column, row);
            return;
        }

        ResetDrag(grid);
    }

    private void OnIconPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (sender is Grid grid)
        {
            ResetDrag(grid);
        }
    }

    private void ResetDrag(Grid grid)
    {
        _dragIcon = null;
        _isDragging = false;

        try
        {
            ProtectedCursor = null;
        }
        catch
        {
            // Курсор мог быть уже освобождён.
        }

        // Возврат Canvas-координат к модели (после MoveTo они совпадут).
        if (grid.DataContext is DesktopIconItem icon)
        {
            Canvas.SetLeft(grid, icon.IconLeft);
            Canvas.SetTop(grid, icon.IconTop);
        }
    }

}
