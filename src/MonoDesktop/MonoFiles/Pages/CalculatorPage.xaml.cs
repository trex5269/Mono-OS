using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.MonoFiles.ViewModels;
using Windows.System;

namespace MonoDesktop.MonoFiles.Pages;

public sealed partial class CalculatorPage : Page
{
    public CalculatorViewModel ViewModel { get; }

    public CalculatorPage()
    {
        ViewModel = App.Services.GetRequiredService<CalculatorViewModel>();
        InitializeComponent();

        // Фокус на странице: клавиатура работает сразу после открытия и после
        // возврата из свёрнутого окна (Loaded срабатывает повторно).
        Loaded += OnPageLoaded;
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        Focus(FocusState.Programmatic);

        // Поле ввода получает фокус, чтобы печать сразу шла в выражение.
        if (ExpressionBox.Focus(FocusState.Programmatic) is false)
        {
            // Поле недоступно (например, страница ещё не в дереве) — фокус
            // остаётся на странице, обработчик KeyDown продолжает работать.
        }
    }

    private void OnDigitClick(object sender, RoutedEventArgs e)
        => AppendFromTag(sender);

    private void OnOperatorClick(object sender, RoutedEventArgs e)
        => AppendFromTag(sender);

    private void AppendFromTag(object sender)
    {
        if ((sender as Button)?.Tag is string text)
        {
            ViewModel.AppendInput(text);
            ExpressionBox.Focus(FocusState.Programmatic);
        }
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
        => ViewModel.ClearCommand.Execute(null);

    private void OnBackspaceClick(object sender, RoutedEventArgs e)
        => ViewModel.BackspaceCommand.Execute(null);

    private void OnEqualsClick(object sender, RoutedEventArgs e)
        => ViewModel.CommitCommand.Execute(null);

    /// <summary>Клавиатура: цифры/операторы, Enter, Esc, Ctrl+C.</summary>
    private void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        if (ctrl && e.Key == VirtualKey.C)
        {
            ViewModel.CopyResultCommand.Execute(null);
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Enter:
                ViewModel.CommitCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Escape:
                ViewModel.ClearCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Back:
                ViewModel.BackspaceCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Add:
                ViewModel.AppendInput("+");
                e.Handled = true;
                break;
            case VirtualKey.Subtract:
                ViewModel.AppendInput("-");
                e.Handled = true;
                break;
            case VirtualKey.Multiply:
                ViewModel.AppendInput("*");
                e.Handled = true;
                break;
            case VirtualKey.Divide:
                ViewModel.AppendInput("/");
                e.Handled = true;
                break;
            case VirtualKey.Decimal:
                ViewModel.AppendInput(".");
                e.Handled = true;
                break;
        }
    }
}
