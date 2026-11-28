using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MonoDesktop.Core;

/// <summary>Ошибка вычисления калькулятора (сообщение — для UI).</summary>
public sealed class CalculatorException : Exception
{
    public CalculatorException(string message) : base(message)
    {
    }
}

/// <summary>
/// Движок выражений Mono Calculator (Stage 9.2): рекурсивный спуск,
/// + - * / % ^, скобки, унарный минус, десятичные с точкой и запятой,
/// проценты («50%» = 0.5), константы pi/e. Без UI — полностью тестируемый.
/// Ошибки ввода и деления на ноль → <see cref="CalculatorException"/>.
/// </summary>
public static class CalculatorEngine
{
    /// <summary>Вычисляет выражение. Бросает <see cref="CalculatorException"/> при ошибке.</summary>
    public static double Evaluate(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            throw new CalculatorException("Пустое выражение.");
        }

        var parser = new Parser(Normalize(expression));
        var value = parser.ParseExpression();

        if (!parser.AtEnd)
        {
            throw new CalculatorException($"Неожиданный символ «{parser.Current}».");
        }

        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new CalculatorException("Результат не определён.");
        }

        return value;
    }

    /// <summary>Форматирование результата: до 12 значащих цифр, без хвостовых нулей.</summary>
    public static string Format(double value)
    {
        // Экспонента — только для действительно огромных/микроскопических значений.
        if (Math.Abs(value) >= 1e15 || (Math.Abs(value) < 1e-12 && value != 0))
        {
            return value.ToString("0.##########E+0", CultureInfo.InvariantCulture);
        }

        var rounded = Math.Round(value, 12);
        return rounded.ToString("0.############", CultureInfo.InvariantCulture);
    }

    /// <summary>Нормализация ввода: запятая → точка, × ÷ − → * / -, пробелы вон.</summary>
    private static string Normalize(string input)
        => input
            .Replace(',', '.')
            .Replace('×', '*')
            .Replace('÷', '/')
            .Replace('−', '-')
            .Replace(" ", string.Empty)
            .Trim();

    private sealed class Parser
    {
        private readonly string _text;
        private int _position;

        public Parser(string text) => _text = text;

        public bool AtEnd => _position >= _text.Length;

        public char Current => _text[_position];

        public double ParseExpression()
        {
            var left = ParseTerm();

            while (!AtEnd && (Current == '+' || Current == '-'))
            {
                var op = Current;
                _position++;
                var right = ParseTerm();
                left = op == '+' ? left + right : left - right;
            }

            return left;
        }

        private double ParseTerm()
        {
            var left = ParsePower();

            while (!AtEnd && (Current == '*' || Current == '/' || Current == '%'))
            {
                var op = Current;
                _position++;
                var right = ParsePower();

                left = op switch
                {
                    '*' => left * right,
                    '/' => Math.Abs(right) < double.Epsilon
                        ? throw new CalculatorException("Деление на ноль.")
                        : left / right,
                    _ => Math.Abs(right) < double.Epsilon
                        ? throw new CalculatorException("Деление на ноль.")
                        : left % right,
                };
            }

            return left;
        }

        private double ParsePower()
        {
            var baseValue = ParseUnary();

            if (!AtEnd && Current == '^')
            {
                _position++;
                var exponent = ParsePower(); // право-ассоциативно
                return Math.Pow(baseValue, exponent);
            }

            return baseValue;
        }

        private double ParseUnary()
        {
            if (!AtEnd && Current == '-')
            {
                _position++;
                return -ParseUnary();
            }

            if (!AtEnd && Current == '+')
            {
                _position++;
                return ParseUnary();
            }

            return ParseAtom();
        }

        private double ParseAtom()
        {
            if (AtEnd)
            {
                throw new CalculatorException("Неожиданный конец выражения.");
            }

            if (Current == '(')
            {
                _position++;
                var inner = ParseExpression();
                if (AtEnd || Current != ')')
                {
                    throw new CalculatorException("Не закрыта скобка.");
                }

                _position++;
                return inner;
            }

            if (Current == ')')
            {
                throw new CalculatorException("Лишняя закрывающая скобка.");
            }

            // Константы.
            if (char.IsLetter(Current))
            {
                var start = _position;
                while (!AtEnd && char.IsLetter(Current))
                {
                    _position++;
                }

                var name = _text[start.._position].ToLowerInvariant();
                return name switch
                {
                    "pi" => Math.PI,
                    "e" => Math.E,
                    _ => throw new CalculatorException($"Неизвестная константа «{name}»."),
                };
            }

            // Число (с необязательным процентом: 50% → 0.5).
            var numberStart = _position;
            var hasDigits = false;
            var hasDot = false;

            while (!AtEnd)
            {
                var c = Current;
                if (char.IsDigit(c))
                {
                    hasDigits = true;
                    _position++;
                }
                else if (c == '.' && !hasDot)
                {
                    hasDot = true;
                    _position++;
                }
                else
                {
                    break;
                }
            }

            if (!hasDigits)
            {
                throw new CalculatorException($"Неожиданный символ «{Current}».");
            }

            var text = _text[numberStart.._position];
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                throw new CalculatorException($"Не удалось разобрать число «{text}».");
            }

            if (!AtEnd && Current == '%')
            {
                // Процент только если дальше НЕТ операнда: «50%» → 0.5,
                // «10%3» → остаток 1 (обрабатывается в ParseTerm).
                var next = _position + 1 < _text.Length ? _text[_position + 1] : '\0';
                if (next is not ('0' or '1' or '2' or '3' or '4' or '5' or '6' or '7' or '8' or '9' or '.'))
                {
                    _position++;
                    value /= 100.0;
                }
            }

            return value;
        }
    }
}

/// <summary>
/// Запись истории вычислений (Stage 9.2). Обычный класс, а не record:
/// XAML-компилятор WinAppSDK 2.7 падает (WMC9999) на records в DataTemplate.
/// </summary>
public sealed class CalculationHistoryEntry
{
    public CalculationHistoryEntry(string expression, string result)
    {
        Expression = expression;
        Result = result;
    }

    public string Expression { get; }

    public string Result { get; }
}

/// <summary>Хранилище истории вычислений (последние N, атомарно, v1).</summary>
public static class CalculationHistoryStore
{
    public const int MaxEntries = 50;

    public static List<CalculationHistoryEntry> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<List<CalculationHistoryEntry>>(path).Value
               ?? new List<CalculationHistoryEntry>();
    }

    public static void Save(string path, IReadOnlyList<CalculationHistoryEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(entries);

        var trimmed = entries.Count <= MaxEntries
            ? new List<CalculationHistoryEntry>(entries)
            : new List<CalculationHistoryEntry>(
                entries.Skip(entries.Count - MaxEntries));

        VersionedFile.Write(path, trimmed);
    }

    /// <summary>Добавляет запись в конец, обрезая историю до лимита.</summary>
    public static List<CalculationHistoryEntry> Append(
        IReadOnlyList<CalculationHistoryEntry> entries, CalculationHistoryEntry entry)
    {
        var result = new List<CalculationHistoryEntry>(entries) { entry };
        if (result.Count > MaxEntries)
        {
            result.RemoveRange(0, result.Count - MaxEntries);
        }

        return result;
    }
}
