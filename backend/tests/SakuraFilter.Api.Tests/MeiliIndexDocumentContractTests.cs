using System.Text.Json;
using FluentAssertions;
using SakuraFilter.Search;
using Xunit;

namespace SakuraFilter.Api.Tests;

public sealed class MeiliIndexDocumentContractTests
{
    [Fact]
    public void Document_ContainsOemNo1_ForSearchWhenMr1IsMissing()
    {
        typeof(Mr1IndexDoc).GetProperty("OemNo1").Should().NotBeNull();
    }

    [Fact]
    public void Document_UsesProductIdAsStableIdentity_AndAllowsMissingMr1()
    {
        var doc = new Mr1IndexDoc(
            ProductId: 42,
            OemNo1: "SL 5678",
            Mr1: null,
            ProductName1: "OIL FILTER",
            ProductName2: null,
            Oem2: null,
            Type: "oil",
            Remark: null,
            Media: null,
            D1Mm: null, D2Mm: null, D3Mm: null, D4Mm: null,
            H1Mm: null, H2Mm: null, H3Mm: null, H4Mm: null,
            D7Thread: null, D8Thread: null,
            IsPublished: true,
            IsDiscontinued: false,
            MachineCategories: new(), MachineBrandsStr: "", MachineModelsStr: "", EngineBrandsStr: "",
            OemListPublishedBrands: new(), OemListPublishedNo3s: new(), OemBrandsStr: "", OemNo3sStr: "",
            BrandSortOrderMin: null, OemListSortOrderMin: null,
            ImagePrimaryKeys: new(), ImageDetailKeys: new(), UpdatedAtUnix: 0);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(doc));
        json.RootElement.GetProperty("id").GetInt64().Should().Be(42);
        json.RootElement.GetProperty("mr_1").ValueKind.Should().Be(JsonValueKind.Null);
        json.RootElement.GetProperty("oem_no_1").GetString().Should().Be("SL 5678");
    }
}
