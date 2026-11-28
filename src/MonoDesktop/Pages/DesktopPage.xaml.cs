using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.ViewModels;
using Windows.ApplicationModel.DataTransfer;

namespace MonoDesktop.Pages;

public sealed partial class DesktopPage : Page
{
    private const double CellWidth = 104;
    private const double CellHeight = 100;
    private const double CanvasPadding = 12;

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

    // ================== Drag & drop ==================

    private void OnIconDragStarting(UIElement sender, DragStartingEventArgs args)
    {
        if (IconFrom(sender) is { } icon)
        {
            args.Data.SetText(icon.Id);
            args.Data.RequestedOperation = DataPackageOperation.Move;
        }
        else
        {
            args.Cancel = true;
        }
    }

    private void OnIconDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.Text))
        {
            e.AcceptedOperation = DataPackageOperation.Move;
        }
    }

    private async void OnIconDrop(object sender, DragEventArgs e)
    {
        try
        {
            if (!e.DataView.Contains(StandardDataFormats.Text))
            {
                return;
            }

            var id = await e.DataView.GetTextAsync();
            var icon = ViewModel.Icons.FirstOrDefault(i => i.Id == id);
            if (icon is null)
            {
                return;
            }

            var position = e.GetPosition(IconsHost);
            var column = Math.Max(0, (int)((position.X - CanvasPadding) / CellWidth));
            var row = Math.Max(0, (int)((position.Y - CanvasPadding) / CellHeight));
            row = Math.Min(row, Math.Max(0, ViewModel.GridRows - 1));

            ViewModel.MoveTo(icon, column, row);
        }
        catch (Exception)
        {
            ViewModel.StatusText = "Не удалось переместить ярлык.";
        }
    }
}
