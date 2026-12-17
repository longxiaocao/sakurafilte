using System.Reflection;
using FluentAssertions;
using SakuraFilter.Etl;
using Xunit;

namespace SakuraFilter.Etl.Tests;

/// <summary>
/// 2026-12-17: ETL engine_brand 上游清洗单元测试
///
/// 测试目标: EtlImportService.SanitizeEngineBrand (private static)
///   - 7 组已知脏值 (ISO 日期 / 排放标准 / 型号错位) 必须返回 null
///   - 合法发动机品牌 (含数字/斜杠/大小写) 必须原样保留 (零误伤)
///
/// WHY 反射: 与 EtlGetStringOrNullTests 同风格, 不暴露公共入口。
/// 背景: 客户源 Excel 机型区 "Engine brand" 列混入非品牌值, 扩散到
///   machine_applications / typeahead_dict(客户联想可见) / dict_engine, 在 ETL 写库前拦截。
/// </summary>
public class EtlSanitizeEngineBrandTests
{
    private static readonly MethodInfo Method =
        typeof(EtlImportService).GetMethod("SanitizeEngineBrand",
            BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("EtlImportService.SanitizeEngineBrand 未找到 (反射失败)");

    private static string? Invoke(string? brand) =>
        (string?)Method.Invoke(null, new object?[] { brand });

    [Theory]
    [InlineData("2024-01-01")]
    [InlineData("97/68 Ec")]
    [InlineData("97/68 EC")]
    [InlineData("0Hv")]
    [InlineData("2.7T")]
    [InlineData("404J-E22T")]
    [InlineData("49 Awf")]
    [InlineData("4Jj1-Tc")]
    public void DirtyEngineBrand_ReturnsNull(string dirty)
    {
        Invoke(dirty).Should().BeNull($"'{dirty}' 是非品牌脏值, 必须被清洗为 null");
    }

    [Theory]
    [InlineData(" 2024-01-01 ")]
    [InlineData(" 4Jj1-Tc ")]
    public void DirtyEngineBrand_WithWhitespace_ReturnsNull(string dirty)
    {
        Invoke(dirty).Should().BeNull("首尾空白不应绕过清洗");
    }

    [Theory]
    [InlineData("Cummins")]
    [InlineData("Deutz")]
    [InlineData("Kubota")]
    [InlineData("John Deere")]
    [InlineData("Cummins QSB6.7")]
    [InlineData("Mercedes-Benz OM 904")]
    [InlineData("Perkins 1104D-44T")]
    [InlineData("Yanmar 4TNV98")]
    [InlineData("Fpt Powertrain")]
    public void LegitBrand_Preserved(string brand)
    {
        Invoke(brand).Should().Be(brand, "合法品牌 (含数字/连字符/空格) 必须零误伤");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_ReturnsNull(string? brand)
    {
        Invoke(brand).Should().BeNull();
    }

    [Fact]
    public void LegitBrand_Trimmed()
    {
        Invoke("  Kubota  ").Should().Be("Kubota");
    }
}
