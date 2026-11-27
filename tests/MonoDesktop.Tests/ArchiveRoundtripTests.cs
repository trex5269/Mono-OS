using MonoDesktop.MonoFiles.Archives;

namespace MonoDesktop.Tests;

/// <summary>
/// Roundtrip-тесты архиватора: создание → чтение → извлечение на temp-каталогах.
/// RAR-создание отсутствует по лицензии (проверено отдельно).
/// </summary>
public sealed class ArchiveRoundtripTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly ZipAdapter _zip = new();
    private readonly TarAdapter _tar = new();

    public ArchiveRoundtripTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "mono_arch_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);

        File.WriteAllText(Path.Combine(_tempRoot, "a.txt"), "hello mono");
        File.WriteAllText(Path.Combine(_tempRoot, "b.log"), new string('x', 5000));
        Directory.CreateDirectory(Path.Combine(_tempRoot, "sub"));
        File.WriteAllText(Path.Combine(_tempRoot, "sub", "c.md"), "# nested");
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    private IReadOnlyList<string> Sources() => new[]
    {
        Path.Combine(_tempRoot, "a.txt"),
        Path.Combine(_tempRoot, "b.log"),
        Path.Combine(_tempRoot, "sub"),
    };

    private async Task RoundtripAsync(IArchiveAdapter adapter, string archiveName)
    {
        var archivePath = Path.Combine(_tempRoot, archiveName);

        // Создание
        await adapter.CreateAsync(archivePath, Sources(), null);
        Assert.True(File.Exists(archivePath), $"архив {archiveName} не создан");

        // Чтение
        var entries = await adapter.ListAsync(archivePath);
        Assert.Contains(entries, e => e.Name == "a.txt");

        // Извлечение
        var target = Path.Combine(_tempRoot, "out_" + archiveName);
        await adapter.ExtractAsync(archivePath, target, null, null, null);

        Assert.True(File.Exists(Path.Combine(target, "a.txt")));
        Assert.Equal("hello mono", File.ReadAllText(Path.Combine(target, "a.txt")));
        Assert.True(File.Exists(Path.Combine(target, "sub", "c.md")));
    }

    [Fact]
    public Task Zip_roundtrip() => RoundtripAsync(_zip, "test.zip");

    [Fact]
    public Task Tar_roundtrip() => RoundtripAsync(_tar, "test.tar");

    [Fact]
    public async Task TarGz_roundtrip()
    {
        var archivePath = Path.Combine(_tempRoot, "test.tar.gz");
        await _tar.CreateAsync(archivePath, Sources(), null);
        Assert.True(File.Exists(archivePath));

        var entries = await _tar.ListAsync(archivePath);
        Assert.NotEmpty(entries);

        var target = Path.Combine(_tempRoot, "out_tgz");
        await _tar.ExtractAsync(archivePath, target, null, null, null);
        Assert.True(File.Exists(Path.Combine(target, "a.txt")));
    }

    [Fact]
    public async Task Zip_add_to_existing_appends_entries()
    {
        var archivePath = Path.Combine(_tempRoot, "append.zip");
        await _zip.CreateAsync(archivePath, new[] { Path.Combine(_tempRoot, "a.txt") }, null);

        await _zip.AddToArchiveAsync(archivePath, new[] { Path.Combine(_tempRoot, "sub") }, null);

        var entries = await _zip.ListAsync(archivePath);
        Assert.Contains(entries, e => e.Name == "a.txt");
        Assert.Contains(entries, e => e.Name == "c.md");
    }

    [Fact]
    public async Task Zip_slip_entries_are_skipped_and_reported()
    {
        // Формируем вредоносный zip вручную: запись с ../ в имени.
        var archivePath = Path.Combine(_tempRoot, "evil.zip");
        using (var stream = File.Create(archivePath))
        using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create))
        {
            var evil = archive.CreateEntry("../evil.txt");
            await using var writer = evil.Open();
            var payload = System.Text.Encoding.UTF8.GetBytes("pwned");
            writer.Write(payload);
        }

        var target = Path.Combine(_tempRoot, "out_slip");
        var result = await _zip.ExtractAsync(archivePath, target, null, null, null);

        Assert.Single(result.SkippedUnsafePaths);
        Assert.False(File.Exists(Path.Combine(_tempRoot, "evil.txt")),
            "Zip Slip: файл НЕ должен был оказаться вне целевой папки");
    }

    [Fact]
    public void Rar_creation_is_not_supported_by_license()
    {
        var rar = SharpCompressAdapter.Rar;
        Assert.False(rar.CanWrite);
        Assert.True(rar.CanRead);
        Assert.True(rar.Handles(".rar"));
    }
}
