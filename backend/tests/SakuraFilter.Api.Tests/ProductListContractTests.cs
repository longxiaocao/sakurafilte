using FluentAssertions;
using SakuraFilter.Core.DTOs;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// 产品管理列表字段契约。
/// WHY: OEM NO 1 是当前业务锚点，OEM 关联与完整尺寸字段是后台筛选/展示的基础，不能因 DTO 重构而静默丢失。
/// </summary>
public class ProductListContractTests
{
    [Fact]
    public void ProductListItem_ContainsOemAnchorAssociationsAndAllDimensions()
    {
        var properties = typeof(ProductListItem)
            .GetProperties()
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        properties.Should().Contain(new[]
        {
            nameof(ProductListItem.OemNoDisplay),
            nameof(ProductListItem.OemBrand),
            nameof(ProductListItem.OemNo3),
            nameof(ProductListItem.Media),
            nameof(ProductListItem.MediaModel),
            nameof(ProductListItem.D1Mm),
            nameof(ProductListItem.D2Mm),
            nameof(ProductListItem.D3Mm),
            nameof(ProductListItem.D4Mm),
            nameof(ProductListItem.H1Mm),
            nameof(ProductListItem.H2Mm),
            nameof(ProductListItem.H3Mm),
            nameof(ProductListItem.H4Mm)
        });
    }
}
