using System;
using System.IO;
using System.Threading;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// AtomicFile: атомарная запись, резерв .bak, разделение Missing/Unavailable (Stage 8.4.2).
/// Все данные — генерируемые, каждая проверка — в собственной временной папке.
/// </summary>
public sealed class AtomicFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_atomic_tests_" + Guid.NewGuid().ToString("N"));

    private string PathFor(string name) => Path.Combine(_dir, name);

    public AtomicFileTests() => Directory.CreateDirectory(_dir);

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

    [Fact]
    public void Write_read_roundtrip()
    {
        var path = PathFor("a.json");
        var bytes = "привет мир"u8.ToArray();

        AtomicFile.Write(path, bytes);

        var result = AtomicFile.Read(path);
        Assert.Equal(DataFileStatus.Ok, result.Status);
        Assert.Equal(bytes, result.Bytes);
    }

    [Fact]
    public void First_write_creates_no_backup_and_no_temp_leftover()
    {
        var path = PathFor("first.json");

        AtomicFile.Write(path, "v1"u8.ToArray());

        Assert.False(File.Exists(path + ".bak"));
        Assert.False(File.Exists(path + ".mono-tmp"));
    }

    [Fact]
    public void Second_write_keeps_previous_version_in_backup()
    {
        var path = PathFor("versioned.json");
        var v1 = "version-1"u8.ToArray();
        var v2 = "version-2"u8.ToArray();

        AtomicFile.Write(path, v1);
        AtomicFile.Write(path, v2);

        Assert.Equal(v2, AtomicFile.Read(path).Bytes);
        Assert.Equal(v1, File.ReadAllBytes(path + ".bak"));
    }

    [Fact]
    public void Orphan_temp_from_crash_is_cleaned_and_target_survives()
    {
        // Симуляция обрыва посреди прошлой записи: осиротевший temp + старый файл.
        var path = PathFor("orphan.json");
        var old = "old-content"u8.ToArray();
        File.WriteAllText(path, System.Text.Encoding.UTF8.GetString(old));
        File.WriteAllText(path + ".mono-tmp", "half-written garbage");

        AtomicFile.Write(path, "new-content"u8.ToArray());

        Assert.Equal("new-content", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".mono-tmp"));
    }

    [Fact]
    public void Missing_file_reports_missing_not_error()
    {
        var result = AtomicFile.Read(PathFor("nope.json"));

        Assert.Equal(DataFileStatus.Missing, result.Status);
        Assert.Null(result.Bytes);
        Assert.False(result.HasData);
    }

    [Fact]
    public void Missing_main_with_backup_present_reads_backup()
    {
        var path = PathFor("main-missing.json");
        File.WriteAllText(path + ".bak", "backup-data");

        var result = AtomicFile.ReadWithBackup(path);

        // Основного нет, резерв есть — данные приходят из резерва
        // (в т.ч. после переименования битого файла политикой 8.4.4).
        Assert.Equal(DataFileStatus.FromBackup, result.Status);
        Assert.Equal("backup-data"u8.ToArray(), result.Bytes);
        Assert.True(result.HasData);
    }

    [Fact]
    public void Locked_main_file_reads_from_backup()
    {
        var path = PathFor("locked.json");
        File.WriteAllText(path, "main");
        File.WriteAllText(path + ".bak", "backup");

        // Имитируем блокировку основного файла сторонним процессом/антивирусом.
        using var hold = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.None);

        var result = AtomicFile.ReadWithBackup(path);

        Assert.Equal(DataFileStatus.FromBackup, result.Status);
        Assert.Equal("backup"u8.ToArray(), result.Bytes);
        Assert.True(result.HasData);
    }

    [Fact]
    public void Locked_main_file_without_backup_reports_unavailable()
    {
        var path = PathFor("locked-nobackup.json");
        File.WriteAllText(path, "main");

        using var hold = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.None);

        var result = AtomicFile.ReadWithBackup(path);

        // Недоступность ≠ повреждение: вызывающий НЕ должен считать данные битыми.
        Assert.Equal(DataFileStatus.Unavailable, result.Status);
        Assert.Null(result.Bytes);
        Assert.False(result.HasData);
    }

    [Fact]
    public void Write_to_locked_target_throws_and_keeps_old_content()
    {
        var path = PathFor("locked-write.json");
        var old = "precious-old"u8.ToArray();
        AtomicFile.Write(path, old);

        // Держим целевой файл с FileShare.None — запись не сможет подменить его.
        using (var hold = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(
                () => AtomicFile.Write(path, "new"u8.ToArray()));
        }

        Assert.Equal(old, AtomicFile.Read(path).Bytes);
        Assert.False(File.Exists(path + ".mono-tmp"));
    }

    [Fact]
    public void Write_creates_missing_directory()
    {
        var path = Path.Combine(_dir, "sub", "dir", "deep.json");

        AtomicFile.Write(path, "deep"u8.ToArray());

        Assert.Equal("deep", File.ReadAllText(path));
    }

    [Fact]
    public void Empty_bytes_write_is_valid()
    {
        var path = PathFor("empty.json");

        AtomicFile.Write(path, Array.Empty<byte>());

        var result = AtomicFile.Read(path);
        Assert.Equal(DataFileStatus.Ok, result.Status);
        Assert.Empty(result.Bytes!);
    }

    [Fact]
    public void Write_is_serialized_under_concurrent_calls()
    {
        var path = PathFor("concurrent.json");
        var errors = new System.Collections.Concurrent.ConcurrentBag<Exception>();

        var threads = new Thread[4];
        for (var i = 0; i < threads.Length; i++)
        {
            var index = i;
            threads[i] = new Thread(() =>
            {
                try
                {
                    for (var n = 0; n < 5; n++)
                    {
                        AtomicFile.Write(path,
                            System.Text.Encoding.UTF8.GetBytes($"t{index}-n{n}"));
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            });
            threads[i].Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }

        Assert.Empty(errors);
        Assert.True(AtomicFile.Read(path).HasData);
    }
}
