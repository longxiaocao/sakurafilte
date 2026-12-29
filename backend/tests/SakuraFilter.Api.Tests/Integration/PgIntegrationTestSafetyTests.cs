using Npgsql;
using Xunit;

namespace SakuraFilter.Api.Tests.Integration;

/// <summary>
/// PgIntegrationTestBase 守卫测试。
/// WHY 不再读写 PG_TEST_CONNECTION_STRING 进程级环境变量：xUnit 不同 Collection 并行时，
///   SetEnvironmentVariable 会污染其他集成测试构造函数的连接串读取（已导致 CI 随机失败），
///   故改为显式注入连接串到基类构造重载。
/// </summary>
public sealed class PgIntegrationTestSafetyTests
{
    private sealed class Probe : PgIntegrationTestBase
    {
        public Probe(string? connectionString) : base(connectionString)
        {
        }

        public bool Enabled => IsEnabled;
    }

    [Fact]
    public void RejectsConnectionThatDoesNotTargetDedicatedIntegrationDatabase()
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = "localhost",
            Database = "sakurafilter_dev",
            Username = "test",
            Password = "test"
        };

        var act = () => new Probe(builder.ConnectionString);

        Assert.Throws<InvalidOperationException>(act);
    }

    [Fact]
    public void EnablesOnlyExplicitDedicatedIntegrationDatabase()
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = "localhost",
            Database = "sakurafilter_int_tests",
            Username = "test",
            Password = "test"
        };

        Assert.True(new Probe(builder.ConnectionString).Enabled);
    }

    [Fact]
    public void DisabledWhenConnectionStringMissing()
    {
        Assert.False(new Probe(null).Enabled);
        Assert.False(new Probe(string.Empty).Enabled);
    }
}
