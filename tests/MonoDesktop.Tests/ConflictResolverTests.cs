using MonoDesktop.Core;

namespace MonoDesktop.Tests;

public class ConflictResolverTests
{
    private static ConflictInfo Info(string target = @"C:\dst\file.txt")
        => new(target, 100, 200);

    [Theory]
    [InlineData(ConflictPolicy.OverwriteAll, ConflictDecision.Overwrite)]
    [InlineData(ConflictPolicy.SkipAll, ConflictDecision.Skip)]
    [InlineData(ConflictPolicy.Cancel, ConflictDecision.Cancel)]
    public void Decide_policy_maps_directly(ConflictPolicy policy, ConflictDecision expected)
    {
        Assert.Equal(expected, ConflictResolver.Decide(policy, Info()));
    }

    [Fact]
    public void Decide_ask_returns_null_needs_user()
    {
        Assert.Null(ConflictResolver.Decide(ConflictPolicy.Ask, Info()));
    }

    [Fact]
    public void Apply_overwrite_for_all_switches_policy()
    {
        var result = ConflictResolver.Apply(
            ConflictPolicy.Ask, ConflictDecision.Overwrite, applyToAll: true);
        Assert.Equal(ConflictPolicy.OverwriteAll, result);
    }

    [Fact]
    public void Apply_without_for_all_keeps_ask()
    {
        var result = ConflictResolver.Apply(
            ConflictPolicy.Ask, ConflictDecision.Overwrite, applyToAll: false);
        Assert.Equal(ConflictPolicy.Ask, result);
    }

    [Fact]
    public void Apply_keep_both_never_becomes_global()
    {
        var result = ConflictResolver.Apply(
            ConflictPolicy.Ask, ConflictDecision.KeepBoth, applyToAll: true);
        Assert.Equal(ConflictPolicy.Ask, result);
    }

    [Fact]
    public void Apply_cancel_is_not_sticky()
    {
        var result = ConflictResolver.Apply(
            ConflictPolicy.OverwriteAll, ConflictDecision.Cancel, applyToAll: true);
        Assert.Equal(ConflictPolicy.OverwriteAll, result);
    }

    [Fact]
    public void KeepBoth_path_inserts_counter_before_extension()
    {
        var result = ConflictResolver.BuildKeepBothPath(@"C:\dst\file.txt", 1);
        Assert.Equal(@"C:\dst\file (1).txt", result);
    }

    [Fact]
    public void KeepBoth_path_handles_second_attempt()
    {
        var result = ConflictResolver.BuildKeepBothPath(@"C:\dst\file (1).txt", 2);
        Assert.Equal(@"C:\dst\file (2).txt", result);
    }

    [Fact]
    public void KeepBoth_path_without_extension()
    {
        var result = ConflictResolver.BuildKeepBothPath(@"C:\dst\readme", 1);
        Assert.Equal(@"C:\dst\readme (1)", result);
    }
}
