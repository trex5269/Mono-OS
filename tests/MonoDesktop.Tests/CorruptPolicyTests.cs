using System;
using System.Collections.Generic;
using System.IO;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// Политика повреждённых файлов (Stage 8.4.4): самовосстановление из .bak,
/// сохранение .corrupt-<время>, никаких действий для UnknownVersion/Unavailable.
/// Все данные — генерируемые, каждая проверка — в собственной временной папке.
/// </summary>
public sealed class CorruptPolicyTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_corrupt_tests_" + Guid.NewGuid().ToString("N"));

    private string PathFor(string name) => Path.Combine(_dir, name);

    public CorruptPolicyTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        VersionedFile.ResetHealings();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private const string GoodEnvelope =
        """{"v":1,"data":{"FilesStartFolder":"C:\\Backup"}}""";
    private const string GoodValue = "C:\\Backup";
    private const string CorruptBytes = "{not valid json";

    [Fact]
    public void Corrupt_main_with_valid_backup_is_restored_and_corrupt_preserved()
    {
        var path = PathFor("heal.json");
        File.WriteAllText(path, CorruptBytes);
        File.WriteAllText(path + ".bak", GoodEnvelope);
        VersionedFile.ResetHealings();

        var read = VersionedFile.ReadRestoring<SettingsDto>(path);

        // Данные восстановлены из резерва.
        Assert.Equal(VersionedFileStatus.FromBackup, read.Status);
        Assert.Equal(GoodValue, read.Value!.FilesStartFolder);

        // Основной файл снова валиден (содержимое резерва), .bak не тронут.
        Assert.Equal(GoodEnvelope, File.ReadAllText(path));
        Assert.Equal(GoodEnvelope, File.ReadAllText(path + ".bak"));

        // Битые байты сохранены рядом (.corrupt-<время>).
        var corruptFiles = Directory.GetFiles(_dir, "heal.json.corrupt-*");
        var corrupt = Assert.Single(corruptFiles);
        Assert.Equal(CorruptBytes, File.ReadAllText(corrupt));

        // Уведомление записано.
        var healing = Assert.Single(VersionedFile.Healings);
        Assert.True(healing.RestoredFromBackup);
        Assert.Equal(path, healing.StorePath);
        Assert.Equal(corrupt, healing.CorruptFilePath);
    }

    [Fact]
    public void Corrupt_main_without_backup_keeps_corrupt_copy_and_reports()
    {
        var path = PathFor("noheal.json");
        File.WriteAllText(path, CorruptBytes);
        VersionedFile.ResetHealings();

        var read = VersionedFile.ReadRestoring<SettingsDto>(path);

        // Восстановить не удалось: дефолты в памяти, честный статус.
        Assert.Equal(VersionedFileStatus.Corrupt, read.Status);
        Assert.Null(read.Value);
        Assert.False(read.HasData);

        // Битый файл сохранён (.corrupt-…), основного больше нет.
        var corrupt = Assert.Single(Directory.GetFiles(_dir, "noheal.json.corrupt-*"));
        Assert.Equal(CorruptBytes, File.ReadAllText(corrupt));
        Assert.False(File.Exists(path));

        // Автоматической перезаписи не было: новая запись появится только
        // при реальном изменении пользователем.
        VersionedFile.Write(path, new SettingsDto("C:\\Fresh"));
        Assert.Equal(VersionedFileStatus.Ok, VersionedFile.ReadRestoring<SettingsDto>(path).Status);
        Assert.Equal("C:\\Fresh", VersionedFile.ReadRestoring<SettingsDto>(path).Value!.FilesStartFolder);
        // Копия битого файла не удалена.
        Assert.True(File.Exists(corrupt));

        Assert.Single(VersionedFile.Healings);
    }

    [Fact]
    public void Corrupt_backup_is_not_used_for_healing()
    {
        var path = PathFor("badbak.json");
        File.WriteAllText(path, CorruptBytes);
        File.WriteAllText(path + ".bak", CorruptBytes);
        VersionedFile.ResetHealings();

        var read = VersionedFile.ReadRestoring<SettingsDto>(path);

        Assert.Equal(VersionedFileStatus.Corrupt, read.Status);
        Assert.Null(read.Value);
        // Оба повреждённых артефакта сохранены.
        Assert.Single(Directory.GetFiles(_dir, "badbak.json.corrupt-*"));
        Assert.True(File.Exists(path + ".bak"));
    }

    [Fact]
    public void Backup_of_wrong_version_is_not_applied()
    {
        var path = PathFor("futurebak.json");
        File.WriteAllText(path, CorruptBytes);
        File.WriteAllText(path + ".bak", """{"v":99,"data":{"FilesStartFolder":"C:\\X"}}""");
        VersionedFile.ResetHealings();

        var read = VersionedFile.ReadRestoring<SettingsDto>(path);

        // Резерв несовместимой версии не применяется (решение владельца).
        Assert.Equal(VersionedFileStatus.Corrupt, read.Status);
        Assert.Null(read.Value);
    }

    [Fact]
    public void Unknown_version_main_is_neither_applied_nor_touched()
    {
        var path = PathFor("future.json");
        var future = """{"v":42,"data":{"FilesStartFolder":"C:\\Future"}}""";
        File.WriteAllText(path, future);
        VersionedFile.ResetHealings();

        var read = VersionedFile.ReadRestoring<SettingsDto>(path);

        Assert.Equal(VersionedFileStatus.UnknownVersion, read.Status);
        // Файл не переименован, .corrupt не создан, уведомлений нет.
        Assert.Equal(future, File.ReadAllText(path).Trim());
        Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*"));
        Assert.Empty(VersionedFile.Healings);
    }

    [Fact]
    public void Locked_main_is_not_treated_as_corrupt()
    {
        var path = PathFor("locked.json");
        File.WriteAllText(path, CorruptBytes); // даже битое содержимое
        File.WriteAllText(path + ".bak", GoodEnvelope);
        VersionedFile.ResetHealings();

        using var hold = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.None);

        var read = VersionedFile.ReadRestoring<SettingsDto>(path);

        // Блокировка ≠ повреждение: данные из резерва, файлы НЕ переименованы.
        Assert.Equal(VersionedFileStatus.FromBackup, read.Status);
        Assert.Equal(GoodValue, read.Value!.FilesStartFolder);
        Assert.True(File.Exists(path)); // основной не тронут
        Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*"));
        Assert.Empty(VersionedFile.Healings);
    }

    [Fact]
    public void Valid_main_is_read_without_any_healing_activity()
    {
        var path = PathFor("healthy.json");
        VersionedFile.Write(path, new SettingsDto("C:\\Ok"));
        VersionedFile.ResetHealings();

        var read = VersionedFile.ReadRestoring<SettingsDto>(path);

        Assert.Equal(VersionedFileStatus.Ok, read.Status);
        Assert.Equal("C:\\Ok", read.Value!.FilesStartFolder);
        Assert.Empty(VersionedFile.Healings);
        Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*"));
    }

    [Fact]
    public void Sequential_corruptions_get_distinct_names()
    {
        var path = PathFor("twice.json");
        VersionedFile.ResetHealings();

        // Две порчи подряд в одну секунду — имена не должны конфликтовать.
        for (var round = 1; round <= 2; round++)
        {
            File.WriteAllText(path, CorruptBytes);
            var read = VersionedFile.ReadRestoring<SettingsDto>(path);
            Assert.Equal(VersionedFileStatus.Corrupt, read.Status);
        }

        var corrupts = Directory.GetFiles(_dir, "twice.json.corrupt-*");
        Assert.Equal(2, corrupts.Length);
        Assert.Equal(2, VersionedFile.Healings.Count);
    }

    // ================== Уведомления ==================

    [Fact]
    public void Notices_are_human_readable_for_both_outcomes()
    {
        var restored = DataHealthNotices.Describe(
            new FileHealing(@"C:\Data\MonoOS\settings.json", true, @"C:\Data\MonoOS\settings.json.corrupt-20261128-100000"));
        Assert.Contains("Файл настроек", restored);
        Assert.Contains("резервной копии", restored);
        Assert.Contains(".corrupt-20261128-100000", restored);

        var failed = DataHealthNotices.Describe(
            new FileHealing(@"C:\Data\MonoOS\pinned.json", false, @"C:\Data\MonoOS\pinned.json.corrupt-20261128-100001"));
        Assert.Contains("закреплений", failed);
        Assert.Contains("по умолчанию", failed);
        Assert.Contains(".corrupt-20261128-100001", failed);
    }

    [Fact]
    public void Unknown_store_name_falls_back_to_file_name()
        => Assert.Contains("other.json",
            DataHealthNotices.Describe(new FileHealing(@"C:\x\other.json", true, @"C:\x\o")));
}
