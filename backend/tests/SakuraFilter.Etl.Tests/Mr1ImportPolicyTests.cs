using System.Reflection;
using FluentAssertions;
using SakuraFilter.Etl;
using Xunit;

namespace SakuraFilter.Etl.Tests;

public class Mr1ImportPolicyTests
{
    [Fact]
    public void BlankSourceMr1_RemainsNull()
    {
        var method = typeof(EtlImportService).GetMethod(
            "NormalizeImportedMr1", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("NormalizeImportedMr1 未找到");

        var result = method.Invoke(null, new object?[] { "   " });

        result.Should().BeNull();
    }

    [Fact]
    public void SourceMr1_IsTrimmedWithoutGeneration()
    {
        var method = typeof(EtlImportService).GetMethod(
            "NormalizeImportedMr1", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("NormalizeImportedMr1 未找到");

        var result = method.Invoke(null, new object?[] { " MR-001 " });

        result.Should().Be("MR-001");
    }
}
