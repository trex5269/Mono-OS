using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>TrayIndicators: глифы громкости, текст сети, язык раскладки (Stage 7.5).</summary>
public sealed class TrayIndicatorsTests
{
    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(50, 50)]
    [InlineData(100, 100)]
    [InlineData(250, 100)]
    public void NormalizePercent_clamps_0_100(int value, int expected)
        => Assert.Equal(expected, TrayIndicators.NormalizePercent(value));

    [Theory]
    [InlineData(true, 0, "\uE74F")]
    [InlineData(true, 80, "\uE74F")]
    [InlineData(false, 0, "\uE74F")]
    [InlineData(false, 30, "\uE768")]
    [InlineData(false, 50, "\uE768")]
    [InlineData(false, 51, "\uE769")]
    [InlineData(false, 100, "\uE769")]
    public void VolumeGlyph_reflects_mute_and_level(bool muted, int percent, string expected)
        => Assert.Equal(expected, TrayIndicators.VolumeGlyph(muted, percent));

    [Fact]
    public void FormatNetwork_disconnected()
        => Assert.Equal("Нет подключения к сети",
            TrayIndicators.FormatNetwork(false, false, string.Empty));

    [Fact]
    public void FormatNetwork_connected_with_internet_and_profile()
        => Assert.Equal("My Wi-Fi · доступ в интернет",
            TrayIndicators.FormatNetwork(true, true, "My Wi-Fi"));

    [Fact]
    public void FormatNetwork_connected_without_internet()
        => Assert.Equal("Сеть · без доступа в интернет",
            TrayIndicators.FormatNetwork(true, false, "   "));

    [Theory]
    [InlineData(0x0409, "ENG")]
    [InlineData(0x0809, "ENG")]
    [InlineData(0x0419, "РУС")]
    [InlineData(0x0422, "УКР")]
    [InlineData(0x0407, "DEU")]
    [InlineData(0x040C, "FRA")]
    public void FormatLanguageTag_common_layouts(uint layout, string expected)
        => Assert.Equal(expected, TrayIndicators.FormatLanguageTag(layout));

    [Fact]
    public void FormatLanguageTag_unknown_layout_falls_back_to_hex()
        => Assert.Equal("1C3A", TrayIndicators.FormatLanguageTag(0x1C3A));

    [Fact]
    public void FormatLanguageTag_empty_layout_is_empty()
        => Assert.Equal(string.Empty, TrayIndicators.FormatLanguageTag(0));

    [Theory]
    [InlineData(true, "\uE701")]
    [InlineData(false, "\uE839")]
    public void NetworkGlyph_wlan_vs_ethernet(bool isWlan, string expected)
        => Assert.Equal(expected, TrayIndicators.NetworkGlyph(isWlan));
}
