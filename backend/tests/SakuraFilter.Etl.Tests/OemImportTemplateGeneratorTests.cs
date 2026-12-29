using ClosedXML.Excel;
using FluentAssertions;
using SakuraFilter.Etl.Staging;
using Xunit;

namespace SakuraFilter.Etl.Tests;

public class OemImportTemplateGeneratorTests
{
    [Theory]
    [InlineData("specs", new[] { "oem_no_1", "product_name_1", "type", "remark" })]
    [InlineData("oem-numbers", new[] { "oem_no_1", "product_name_1", "oem_brand", "oem_no_3" })]
    [InlineData("applications", new[] { "oem_no_1", "name", "machine_model" })]
    public void Build_EmitsReadableWorkbookWithExpectedHeaders(string kind, string[] expectedHeaders)
    {
        var bytes = OemImportTemplateGenerator.Build(kind);

        bytes.Should().NotBeEmpty();
        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        var data = workbook.Worksheets.First();
        foreach (var header in expectedHeaders)
        {
            data.Row(1).CellsUsed().Select(c => c.GetString()).Should().Contain(header);
        }
        // 只允许表头行：读取器会 Skip(1)，若模板自带示例行会被当真实数据导入
        data.RowsUsed().Count().Should().Be(1);
        workbook.Worksheets.Count.Should().Be(2);
        workbook.Worksheets.Last().Name.Should().Be("填写说明");
    }

    [Fact]
    public void ApplicationsTemplate_UsesNameColumnForMachineBrandContract()
    {
        var headers = OemImportTemplateGenerator.GetHeaders("applications");
        headers.Should().Contain("name");
        headers.Should().NotContain("machine_brand");
    }

    [Fact]
    public void KindValidation_IsStrict()
    {
        OemImportTemplateGenerator.IsValidKind("specs").Should().BeTrue();
        OemImportTemplateGenerator.IsValidKind("oem-numbers").Should().BeTrue();
        OemImportTemplateGenerator.IsValidKind("applications").Should().BeTrue();
        OemImportTemplateGenerator.IsValidKind("products").Should().BeFalse();
        OemImportTemplateGenerator.IsValidKind(null).Should().BeFalse();
        Action act = () => OemImportTemplateGenerator.Build("products");
        act.Should().Throw<ArgumentException>();
    }
}
