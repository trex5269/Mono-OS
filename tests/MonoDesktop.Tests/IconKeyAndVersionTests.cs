using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// Ключ кэша иконок (Stage 12.1). Регрессия: иконки закреплений в Dock
/// пропадали после перезапуска, потому что запись шла по SHA256(lower(path)),
/// а чтение — по SHA256(path).
/// </summary>
public sealed class IconKeyTests
{
    [Fact]
    public void Normalize_is_case_insensitive()
    {
        Assert.Equal(
            IconKey.Normalize(@"C:\Program Files\App\app.exe"),
            IconKey.Normalize(@"c:\program files\app\app.EXE"));
    }

    [Fact]
    public void Normalize_trims_surrounding_spaces()
    {
        Assert.Equal(IconKey.Normalize("mono.browser"), IconKey.Normalize("  mono.browser  "));
    }

    /// <summary>Ядро дефекта: имена файлов записи и чтения обязаны совпадать.</summary>
    [Theory]
    [InlineData(@"C:\Program Files\App\App.exe")]
    [InlineData(@"C:\Users\Admin\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\X.lnk")]
    [InlineData("mono.calculator")]
    [InlineData("MONO.BROWSER")]
    public void Write_and_read_produce_same_file_name(string key)
    {
        // GetPathForExe/Save нормализуют ключ; TryGetPath — тем же правилом.
        Assert.Equal(IconKey.FileName(key), IconKey.FileName(IconKey.ForPath(key)));
    }

    /// <summary>Разный регистр пути не создаёт второй файл кэша.</summary>
    [Fact]
    public void Case_variants_share_one_cache_file()
    {
        Assert.Equal(
            IconKey.FileName(@"C:\Tools\App.exe"),
            IconKey.FileName(@"c:\tools\app.EXE"));
    }

    /// <summary>Разные приложения — разные файлы.</summary>
    [Fact]
    public void Different_paths_get_different_files()
    {
        Assert.NotEqual(
            IconKey.FileName(@"C:\Tools\A.exe"),
            IconKey.FileName(@"C:\Tools\B.exe"));
    }

    /// <summary>Имя файла — стабильный PNG-ключ (SHA-256 hex + .png).</summary>
    [Fact]
    public void File_name_is_sha256_hex_png()
    {
        var name = IconKey.FileName("mono.notes");

        Assert.EndsWith(".png", name);
        Assert.Equal(64 + 4, name.Length); // 64 hex + ".png"
        Assert.Matches("^[0-9a-f]{64}\\.png$", name);
    }

    /// <summary>Ключ сопоставляется с MonoHash: никаких «двойных» нормализаций.</summary>
    [Fact]
    public void File_name_matches_mono_hash_of_normalized_key()
    {
        Assert.Equal(
            MonoHash.Sha256Hex("mono.browser") + ".png",
            IconKey.FileName("MONO.BROWSER"));
    }
}

/// <summary>Единый источник версии (Stage 12.4).</summary>
public sealed class MonoAppInfoTests
{
    /// <summary>Версия читается из сборки и имеет вид «x.y.z».</summary>
    [Fact]
    public void Version_is_read_from_assembly()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+", MonoAppInfo.Version);
    }

    /// <summary>
    /// Карточка и окно «О программе» берут одну и ту же версию:
    /// рассинхронизация «0.1.0 в csproj / v0.2.0 на карточке» невозможна.
    /// </summary>
    [Fact]
    public void Display_version_and_shell_caption_stay_in_sync()
    {
        Assert.Equal("v" + MonoAppInfo.Version, MonoAppInfo.DisplayVersion);
        Assert.Equal("Desktop Shell " + MonoAppInfo.DisplayVersion, MonoAppInfo.ShellCaption);
    }

    /// <summary>Версия сборки совпадает с объявленной в csproj (0.1.0).</summary>
    [Fact]
    public void Assembly_version_matches_project_version()
    {
        // Ожидание зафиксировано намеренно: при смене <Version> в csproj
        // тест обновится вместе с ней — это и есть контроль единого источника.
        Assert.Equal("0.1.0", MonoAppInfo.Version);
    }
}
