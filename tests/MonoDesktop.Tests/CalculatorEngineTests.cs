using System;
using System.Collections.Generic;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>Движок калькулятора: арифметика, приоритеты, скобки, ошибки (Stage 9.2).</summary>
public sealed class CalculatorEngineTests
{
    [Theory]
    [InlineData("1+1", 2)]
    [InlineData("10-4", 6)]
    [InlineData("6*7", 42)]
    [InlineData("20/4", 5)]
    [InlineData("10%3", 1)]
    [InlineData("2^10", 1024)]
    [InlineData("-5+3", -2)]
    [InlineData("2+3*4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("2*(3+(4-1))", 12)]
    [InlineData("1.5+2.5", 4)]
    [InlineData("2,5*2", 5)]           // запятая как десятичный разделитель
    [InlineData("2×3", 6)]
    [InlineData("10÷2", 5)]
    [InlineData("−4+1", -3)]
    [InlineData("50%+0.5", 1)]         // 50% = 0.5
    [InlineData("-(2+3)", -5)]
    [InlineData("2^3^2", 512)]         // право-ассоциативно
    [InlineData("pi", 3.14159265358979)]
    [InlineData("2*pi", 6.28318530717959)]
    public void Evaluate_handles_expressions(string expression, double expected)
        => Assert.Equal(expected, CalculatorEngine.Evaluate(expression), 10);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1/0")]
    [InlineData("5%0")]
    [InlineData("1+")]
    [InlineData("(1+2")]
    [InlineData("1+2)")]
    [InlineData("abc")]
    [InlineData("1++*2")]
    [InlineData("2^")]
    public void Evaluate_rejects_invalid_input(string expression)
        => Assert.Throws<CalculatorException>(() => CalculatorEngine.Evaluate(expression));

    [Fact]
    public void Division_by_zero_has_clear_message()
    {
        var ex = Assert.Throws<CalculatorException>(() => CalculatorEngine.Evaluate("1/0"));
        Assert.Contains("ноль", ex.Message);
    }

    [Theory]
    [InlineData(2.0, "2")]
    [InlineData(2.5, "2.5")]
    [InlineData(-3.25, "-3.25")]
    [InlineData(0.1 + 0.2, "0.3")]     // без плавающего мусора
    [InlineData(1e-10, "0.0000000001")]
    public void Format_produces_clean_strings(double value, string expected)
        => Assert.Equal(expected, CalculatorEngine.Format(value));

    [Fact]
    public void Format_large_numbers_uses_exponent()
        => Assert.Contains("E+", CalculatorEngine.Format(1e16));

    [Fact]
    public void History_append_keeps_limit()
    {
        var entries = new List<CalculationHistoryEntry>();
        for (var i = 0; i < CalculationHistoryStore.MaxEntries + 5; i++)
        {
            entries = CalculationHistoryStore.Append(
                entries, new CalculationHistoryEntry($"{i}+1", (i + 1).ToString()));
        }

        Assert.Equal(CalculationHistoryStore.MaxEntries, entries.Count);
        Assert.Equal($"{CalculationHistoryStore.MaxEntries + 4}+1",
            entries[^1].Expression); // последняя запись сохранена
    }
}
