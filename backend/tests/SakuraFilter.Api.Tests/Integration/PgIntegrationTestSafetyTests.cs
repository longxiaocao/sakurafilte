using Npgsql;
using Xunit;

namespace SakuraFilter.Api.Tests.Integration;

public sealed class PgIntegrationTestSafetyTests
{
    private sealed class Probe : PgIntegrationTestBase
    {
        public bool Enabled => IsEnabled;
    }

    [Fact]
    public void RejectsConnectionThatDoesNotTargetDedicatedIntegrationDatabase()
    {
        var previous = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        try
        {
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = "localhost",
                Database = "sakurafilter_dev",
                Username = "test",
                Password = "test"
            };
            Environment.SetEnvironmentVariable("PG_TEST_CONNECTION_STRING", builder.ConnectionString);

            var act = () => new Probe();

            Assert.Throws<InvalidOperationException>(act);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PG_TEST_CONNECTION_STRING", previous);
        }
    }

    [Fact]
    public void EnablesOnlyExplicitDedicatedIntegrationDatabase()
    {
        var previous = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        try
        {
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = "localhost",
                Database = "sakurafilter_int_tests",
                Username = "test",
                Password = "test"
            };
            Environment.SetEnvironmentVariable("PG_TEST_CONNECTION_STRING", builder.ConnectionString);

            Assert.True(new Probe().Enabled);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PG_TEST_CONNECTION_STRING", previous);
        }
    }
}
