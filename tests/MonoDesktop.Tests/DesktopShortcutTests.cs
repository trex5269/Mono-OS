using System;
using System.Collections.Generic;
using System.IO;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// Раскладка и хранение ярлыков рабочего стола (Stage 9.1) + математика
/// перетаскивания (Stage 10.2): пиксели → ячейка, порог клика, попадание.
/// </summary>
public sealed class DesktopShortcutTests : IDisposable
{
    // ================== Геометрия перетаскивания (Stage 10.2) ==================

    /// <summary>Центр ячейки даёт ту же ячейку (обратимость преобразования).</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(0, 3)]
    [InlineData(5, 4)]
    public void Cell_center_maps_back_to_same_cell(int column, int row)
    {
        var (left, top) = DesktopShortcutLayout.CellToPixels(column, row);

        // Проверяется чистая математика преобразования — без ограничения
        // видимой зоной, поэтому columns задан техническим максимумом.
        var (actualColumn, actualRow) = DesktopShortcutLayout.PixelsToCell(
            left + 50, top + 48, rows: 10, columns: DesktopShortcutLayout.MaxColumns);

        Assert.Equal(column, actualColumn);
        Assert.Equal(row, actualRow);
    }

    /// <summary>Бросок рядом с ячейкой фиксируется в этой ячейке (округление).</summary>
    [Theory]
    [InlineData(0, 0, 40, 30)]
    [InlineData(1, 0, 150, 40)]
    [InlineData(2, 2, 260, 250)]
    [InlineData(3, 1, 370, 150)]
    public void Nearby_drop_snaps_to_expected_cell(
        int expectedColumn, int expectedRow, double x, double y)
    {
        var (column, row) = DesktopShortcutLayout.PixelsToCell(
            x, y, rows: 10, columns: DesktopShortcutLayout.MaxColumns);

        Assert.Equal(expectedColumn, column);
        Assert.Equal(expectedRow, row);
    }

    /// <summary>Бросок за пределы сетки клампится, а не уходит в минус.</summary>
    [Theory]
    [InlineData(-500, -500, 0, 0)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(99999, 99999, 63, 2)]
    public void Out_of_bounds_drop_is_clamped(double x, double y, int expectedColumn, int expectedRow)
    {
        var (column, row) = DesktopShortcutLayout.PixelsToCell(
            x, y, rows: 3, columns: DesktopShortcutLayout.MaxColumns);

        Assert.Equal(expectedColumn, column);
        Assert.Equal(expectedRow, row);
    }

    // ================== Ограничение видимой зоной (Stage 12.2) ==================

    /// <summary>
    /// Дефект «ярлык уезжает за пределы рабочего стола»: зона ярлыков —
    /// 240 DIP (2 колонки), а бросок правее хоста клампился до 63. Теперь
    /// по умолчанию ограничение — видимая ширина, и ярлык не попадает в
    /// невидимую колонку.
    /// </summary>
    [Theory]
    [InlineData(99999, 99999, 1, 2)]   // правый нижний угол видимой зоны
    [InlineData(370, 150, 1, 1)]       // за второй колонкой → последняя видимая
    [InlineData(-500, -500, 0, 0)]
    public void Drop_is_clamped_to_visible_columns(
        double x, double y, int expectedColumn, int expectedRow)
    {
        var (column, row) = DesktopShortcutLayout.PixelsToCell(
            x, y, rows: 3, columns: 2);

        Assert.Equal(expectedColumn, column);
        Assert.Equal(expectedRow, row);
    }

    /// <summary>
    /// Ярлык, сохранённый в невидимой колонке (реальный desktop.json имел
    /// column: 2 при двух видимых колонках), при загрузке возвращается в
    /// видимую зону и не теряется.
    /// </summary>
    [Fact]
    public void Normalize_returns_shortcuts_from_hidden_columns()
    {
        var list = new List<DesktopShortcutDto>
        {
            Shortcut("a", 2, 4), // невидимая колонка
            Shortcut("b", 0, 0),
        };

        var normalized = DesktopShortcutLayout.Normalize(list, rows: 6, columns: 2);

        Assert.Equal(2, normalized.Count);
        foreach (var shortcut in normalized)
        {
            Assert.InRange(shortcut.Column, 0, 1); // все в видимой зоне
        }

        Assert.Equal((0, 0), (normalized[1].Column, normalized[1].Row)); // b не сдвинут
        Assert.NotEqual((0, 0), (normalized[0].Column, normalized[0].Row)); // a разведён
    }

    /// <summary>Нормализация не теряет ярлыки и не создаёт коллизий.</summary>
    [Fact]
    public void Normalize_hidden_column_keeps_unique_cells()
    {
        var list = new List<DesktopShortcutDto>
        {
            Shortcut("a", 5, 0), Shortcut("b", 9, 0), Shortcut("c", 7, 0),
        };

        var normalized = DesktopShortcutLayout.Normalize(list, rows: 6, columns: 2);

        Assert.Equal(3, normalized.Count);
        Assert.Equal(3, normalized.Select(s => (s.Column, s.Row)).Distinct().Count());
        Assert.All(normalized, s => Assert.InRange(s.Column, 0, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Invalid_row_count_falls_back_to_single_row(int rows)
    {
        var (_, row) = DesktopShortcutLayout.PixelsToCell(200, 400, rows);
        Assert.Equal(0, row);
    }

    [Fact]
    public void Hit_test_matches_cell_rectangle()
    {
        // Ячейка (1,1): left = 12 + 104 = 116, top = 12 + 100 = 112.
        Assert.True(DesktopShortcutLayout.HitTest(1, 1, 116, 112));
        Assert.True(DesktopShortcutLayout.HitTest(1, 1, 166, 160));
        Assert.False(DesktopShortcutLayout.HitTest(1, 1, 100, 112));   // левее
        Assert.False(DesktopShortcutLayout.HitTest(1, 1, 116, 100));   // выше
        Assert.False(DesktopShortcutLayout.HitTest(1, 1, 217, 150));   // правее (116+100=216)
    }

    [Fact]
    public void Neighbouring_cells_do_not_overlap()
    {
        var (left0, _) = DesktopShortcutLayout.CellToPixels(0, 0);
        var (left1, _) = DesktopShortcutLayout.CellToPixels(1, 0);

        Assert.True(left0 + 100 <= left1);
    }

    /// <summary>Порог отличает клик (запуск) от перетаскивания.</summary>
    [Fact]
    public void Drag_threshold_separates_click_from_drag()
    {
        Assert.False(DesktopShortcutLayout.ExceedsDragThreshold(2, 3));
        Assert.False(DesktopShortcutLayout.ExceedsDragThreshold(-4, 4));

        Assert.True(DesktopShortcutLayout.ExceedsDragThreshold(7, 0));
        Assert.True(DesktopShortcutLayout.ExceedsDragThreshold(0, -8));
        Assert.True(DesktopShortcutLayout.ExceedsDragThreshold(6, 6));
    }

    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_desktop_tests_" + Guid.NewGuid().ToString("N"));

    private string StorePath => Path.Combine(_dir, "desktop.json");

    public DesktopShortcutTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static DesktopShortcutDto Shortcut(string id, int col, int row)
        => new(id, id, "Shell", $@"C:\{id}.lnk", "key", col, row);

    // ================== Раскладка ==================

    [Fact]
    public void First_free_cell_fills_top_down_then_right()
    {
        var shortcuts = new List<DesktopShortcutDto> { Shortcut("a", 0, 0), Shortcut("b", 0, 1) };

        Assert.Equal((0, 2), DesktopShortcutLayout.FirstFreeCell(shortcuts, rows: 3));
        Assert.Equal((1, 0), DesktopShortcutLayout.FirstFreeCell(
            new List<DesktopShortcutDto>
            {
                Shortcut("a", 0, 0), Shortcut("b", 0, 1), Shortcut("c", 0, 2),
            },
            rows: 3));
    }

    [Fact]
    public void Add_places_new_shortcut_in_free_cell()
    {
        var list = DesktopShortcutLayout.Add(
            new List<DesktopShortcutDto> { Shortcut("a", 0, 0) },
            Shortcut("b", 5, 5), rows: 4);

        var added = list[1];
        Assert.Equal("b", added.Id);
        Assert.Equal(0, added.Column);
        Assert.Equal(1, added.Row); // позиция из свободной ячейки, не из аргумента
    }

    [Fact]
    public void Add_duplicate_id_is_ignored()
    {
        var original = new List<DesktopShortcutDto> { Shortcut("a", 0, 0) };

        var list = DesktopShortcutLayout.Add(original, Shortcut("a", 3, 3), rows: 4);

        Assert.Single(list);
    }

    [Fact]
    public void Move_swaps_two_shortcuts()
    {
        var list = new List<DesktopShortcutDto> { Shortcut("a", 0, 0), Shortcut("b", 0, 1) };

        var moved = DesktopShortcutLayout.Move(list, "a", 0, 1);

        Assert.Equal((0, 1), (moved[0].Column, moved[0].Row)); // a на месте b
        Assert.Equal((0, 0), (moved[1].Column, moved[1].Row)); // b на месте a
    }

    [Fact]
    public void Move_to_empty_cell_keeps_others()
    {
        var list = new List<DesktopShortcutDto> { Shortcut("a", 0, 0), Shortcut("b", 0, 1) };

        // Move не ограничивает колонки сам (ограничение — в вызывающем, где
        // известна раскладка); здесь проверяется свап/сохранение соседей.
        var moved = DesktopShortcutLayout.Move(
            list, "a", 2, 1, columns: DesktopShortcutLayout.MaxColumns);

        Assert.Equal((2, 1), (moved[0].Column, moved[0].Row));
        Assert.Equal((0, 1), (moved[1].Column, moved[1].Row));
    }

    /// <summary>
    /// Перемещение не выводит ярлык за видимую зону даже при броске в
    /// невидимую колонку (Stage 12.2).
    /// </summary>
    [Fact]
    public void Move_clamps_target_to_visible_columns()
    {
        var list = new List<DesktopShortcutDto> { Shortcut("a", 0, 0) };

        var moved = DesktopShortcutLayout.Move(list, "a", 50, 2, rows: 6, columns: 2);

        Assert.Equal((1, 2), (moved[0].Column, moved[0].Row));
    }

    /// <summary>Перемещение клампит строку по известному числу строк.</summary>
    [Fact]
    public void Move_clamps_target_row_when_rows_known()
    {
        var list = new List<DesktopShortcutDto> { Shortcut("a", 0, 0) };

        var moved = DesktopShortcutLayout.Move(list, "a", 0, 99, rows: 4, columns: 2);

        Assert.Equal((0, 3), (moved[0].Column, moved[0].Row));
    }

    [Fact]
    public void Move_unknown_id_is_noop()
    {
        var list = new List<DesktopShortcutDto> { Shortcut("a", 0, 0) };

        var moved = DesktopShortcutLayout.Move(list, "zzz", 1, 1);

        Assert.Single(moved);
        Assert.Equal((0, 0), (moved[0].Column, moved[0].Row));
    }

    [Fact]
    public void Remove_deletes_only_shortcut()
    {
        var list = new List<DesktopShortcutDto> { Shortcut("a", 0, 0), Shortcut("b", 0, 1) };

        var result = DesktopShortcutLayout.Remove(list, "a");

        Assert.Single(result);
        Assert.Equal("b", result[0].Id);
    }

    [Fact]
    public void Normalize_fixes_negative_and_colliding_cells()
    {
        var list = new List<DesktopShortcutDto>
        {
            Shortcut("a", -1, -5),
            Shortcut("b", 0, 0),
            Shortcut("c", 0, 0), // коллизия с b
        };

        var normalized = DesktopShortcutLayout.Normalize(list, rows: 6);

        // a: отрицательные координаты → 0,0; b и c разведены в свободные ячейки.
        Assert.Equal((0, 0), (normalized[0].Column, normalized[0].Row));
        Assert.NotEqual((0, 0), (normalized[1].Column, normalized[1].Row));
        Assert.NotEqual((0, 0), (normalized[2].Column, normalized[2].Row));
        Assert.NotEqual(
            (normalized[1].Column, normalized[1].Row),
            (normalized[2].Column, normalized[2].Row));
        Assert.Equal(3, normalized.Count); // ничего не потеряно
    }

    [Fact]
    public void Normalize_empty_list_is_empty()
        => Assert.Empty(DesktopShortcutLayout.Normalize(
            new List<DesktopShortcutDto>(), rows: 6));

    // ================== Хранилище ==================

    [Fact]
    public void Store_roundtrip_and_envelope()
    {
        DesktopShortcutsStore.Save(StorePath, new List<DesktopShortcutDto>
        {
            Shortcut("a", 0, 0), Shortcut("b", 1, 2),
        });

        var loaded = DesktopShortcutsStore.Load(StorePath);

        Assert.Equal(2, loaded.Count);
        Assert.Equal("b", loaded[1].Id);
        Assert.Contains("\"v\":", File.ReadAllText(StorePath));
    }

    [Fact]
    public void Store_missing_or_corrupt_returns_empty_without_throwing()
    {
        Assert.Empty(DesktopShortcutsStore.Load(StorePath));

        File.WriteAllText(StorePath, "{broken");
        Assert.Empty(DesktopShortcutsStore.Load(StorePath));
    }

    [Fact]
    public void Store_saves_are_atomic_with_backup()
    {
        DesktopShortcutsStore.Save(StorePath, new List<DesktopShortcutDto> { Shortcut("a", 0, 0) });
        DesktopShortcutsStore.Save(StorePath, new List<DesktopShortcutDto> { Shortcut("b", 0, 0) });

        Assert.True(File.Exists(StorePath + ".bak"));
        Assert.Equal("b", DesktopShortcutsStore.Load(StorePath)[0].Id);
    }
}
