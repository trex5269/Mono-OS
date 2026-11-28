using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Core;
using Windows.ApplicationModel.DataTransfer;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>
/// Mono Calculator (Stage 9.2): выражение слева от «=», мгновенный результат,
/// история (лимит 50, атомарное хранение), копирование результата.
/// </summary>
public partial class CalculatorViewModel : ObservableObject
{
    private static string HistoryPath => MonoDataPaths.Default.CalculatorHistoryFile;

    public CalculatorViewModel()
    {
        ReloadHistory();
    }

    /// <summary>Текущее выражение.</summary>
    [ObservableProperty]
    public partial string Expression { get; set; } = string.Empty;

    /// <summary>Текущий результат (пусто — ошибка/нет выражения).</summary>
    [ObservableProperty]
    public partial string Result { get; set; } = "0";

    /// <summary>Текст ошибки (пусто — нет ошибки).</summary>
    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    /// <summary>История вычислений (новые внизу).</summary>
    public ObservableCollection<CalculationHistoryEntry> History { get; } = new();

    /// <summary>Есть ли история.</summary>
    public bool HasHistory => History.Count > 0;

    /// <summary>
    /// Пересчёт при каждом изменении выражения (ошибки показываются, но не мешают вводу).
    /// </summary>
    partial void OnExpressionChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Result = "0";
            ErrorText = string.Empty;
            return;
        }

        try
        {
            Result = CalculatorEngine.Format(CalculatorEngine.Evaluate(value));
            ErrorText = string.Empty;
        }
        catch (CalculatorException ex)
        {
            Result = string.Empty;
            ErrorText = ex.Message;
        }
    }

    /// <summary>Ввод с клавиатуры/кнопок (цифры, операторы, скобки).</summary>
    public void AppendInput(string text)
    {
        Expression += text;
    }

    /// <summary>Очистка выражения.</summary>
    [RelayCommand]
    private void Clear()
    {
        Expression = string.Empty;
        ErrorText = string.Empty;
        Result = "0";
    }

    /// <summary>Удаление последнего символа.</summary>
    [RelayCommand]
    private void Backspace()
    {
        if (Expression.Length > 0)
        {
            Expression = Expression[..^1];
        }
    }

    /// <summary>Вычислить и добавить в историю («=»).</summary>
    [RelayCommand]
    private void Commit()
    {
        if (string.IsNullOrWhiteSpace(Expression))
        {
            return;
        }

        try
        {
            var value = CalculatorEngine.Evaluate(Expression);
            var result = CalculatorEngine.Format(value);

            var entries = CalculationHistoryStore.Append(
                History.ToList(),
                new CalculationHistoryEntry(Expression, result));

            CalculationHistoryStore.Save(HistoryPath, entries);
            ReloadHistory();

            Expression = result;
            ErrorText = string.Empty;
        }
        catch (CalculatorException ex)
        {
            ErrorText = ex.Message;
        }
    }

    /// <summary>Копирует текущий результат в системный буфер.</summary>
    [RelayCommand]
    private void CopyResult()
    {
        if (string.IsNullOrWhiteSpace(Result))
        {
            return;
        }

        try
        {
            var package = new DataPackage();
            package.SetText(Result);
            Clipboard.SetContent(package);
        }
        catch (Exception)
        {
            // Буфер недоступен — не критично для вычислений.
        }
    }

    /// <summary>Подстановка результата из истории в выражение.</summary>
    [RelayCommand]
    private void UseHistoryEntry(CalculationHistoryEntry? entry)
    {
        if (entry is not null)
        {
            Expression = entry.Result;
        }
    }

    private void ReloadHistory()
    {
        History.Clear();
        foreach (var entry in CalculationHistoryStore.Load(HistoryPath))
        {
            History.Add(entry);
        }

        OnPropertyChanged(nameof(HasHistory));
    }
}
