using System.Globalization;
using MonoDesktop.Core;

namespace MonoDesktop.Tests;

public class MonoPathFormatterTests
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    [Theory]
    [InlineData(0, "0 Б")]
    [InlineData(512, "512 Б")]
    [InlineData(1023, "1023 Б")]
    public void FormatSize_bytes_range(long bytes, string expected)
        => Assert.Equal(expected, MonoPathFormatter.FormatSize(bytes, Ru));

    [Fact]
    public void FormatSize_kilobytes_with_decimal()
    {
        // 1,5 КБ
        Assert.Equal("1,5 КБ", MonoPathFormatter.FormatSize(1536, Ru));
    }

    [Fact]
    public void FormatSize_kilobytes_whole()
    {
        Assert.Equal("245 КБ", MonoPathFormatter.FormatSize(245 * 1024, Ru));
    }

    [Fact]
    public void FormatSize_megabytes()
    {
        Assert.Equal("1,5 МБ", MonoPathFormatter.FormatSize((long)(1.5 * 1024 * 1024), Ru));
    }

    [Fact]
    public void FormatSize_gigabytes()
    {
        Assert.Equal("2 ГБ", MonoPathFormatter.FormatSize(2L * 1024 * 1024 * 1024, Ru));
    }

    [Fact]
    public void FormatSize_negative_is_dash()
    {
        Assert.Equal("—", MonoPathFormatter.FormatSize(-1, Ru));
    }

    [Fact]
    public void FormatFileDateTime_standard_format()
    {
        var value = new DateTime(2026, 11, 27, 21, 44, 0);
        Assert.Equal("27.11.2026 21:44", MonoPathFormatter.FormatFileDateTime(value, Ru));
    }

    [Fact]
    public void FormatFileType_folder()
        => Assert.Equal("Папка", MonoPathFormatter.FormatFileType("Projects", isFolder: true));

    [Theory]
    [InlineData("report.docx", "Документ Word")]
    [InlineData("photo.jpg", "Изображение JPEG")]
    [InlineData("setup.exe", "Приложение")]
    [InlineData("archive.7z", "Архив 7Z")]
    public void FormatFileType_known_extensions(string name, string expected)
        => Assert.Equal(expected, MonoPathFormatter.FormatFileType(name, isFolder: false));

    [Fact]
    public void FormatFileType_unknown_extension()
        => Assert.Equal("Файл .xyz", MonoPathFormatter.FormatFileType("data.xyz", isFolder: false));
}
