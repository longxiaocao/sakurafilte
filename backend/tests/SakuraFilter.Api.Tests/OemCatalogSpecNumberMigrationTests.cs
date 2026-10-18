using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

public class OemCatalogSpecNumberMigrationTests
{
    [Theory]
    [InlineData("044_catalog_spec_number.sql")]
    public void SpecNumberMigration_IsAvailableWithoutReplayingAppliedQualityMigration(string migration)
    {
        var sql = File.ReadAllText(FindMigration(migration));
        sql.Should().Contain("CREATE OR REPLACE FUNCTION catalog.spec_number");
        sql.Should().Contain("regexp_match(p_payload->>p_key");
        sql.Should().Contain(@"(?:\.[0-9]+)?");
    }

    private static string FindMigration(string name)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "backend", "migrations", name);
            if (File.Exists(candidate)) return candidate;
            current = current.Parent;
        }

        throw new FileNotFoundException($"未找到迁移文件: {name}");
    }
}
