using SakuraFilter.Cli;
using Xunit;

namespace SakuraFilter.Api.Tests.Cli;

[CollectionDefinition("Process-global environment", DisableParallelization = true)]
public sealed class ProcessGlobalEnvironmentCollection { }

[Collection("Process-global environment")]
public class StorageCredentialRequirementsTests
{
    [Theory]
    [InlineData("minio", "Minio:AccessKey / Minio:SecretKey")]
    [InlineData("r2", "R2:AccessKeyId / R2:AccessKeySecret")]
    [InlineData("oss", "Oss:AccessKey / Oss:SecretKey")]
    public async Task CleanupOrphanImages_RejectsMissingCredentialsBeforeConnectingToDatabase(
        string provider, string expectedConfig)
    {
        var keys = new[]
        {
            "Minio__AccessKey",
            "Minio__SecretKey",
            "R2__AccessKeyId",
            "R2__AccessKeySecret",
            "Oss__AccessKey",
            "Oss__SecretKey",
            "SakuraFilter_Postgres",
            "ConnectionStrings__Postgres",
        };
        var previous = keys.ToDictionary(key => key, Environment.GetEnvironmentVariable);
        var originalError = Console.Error;
        var originalDirectory = Directory.GetCurrentDirectory();
        var isolatedDirectory = Directory.CreateTempSubdirectory("sf-cli-credentials-");
        using var error = new StringWriter();

        try
        {
            Directory.SetCurrentDirectory(isolatedDirectory.FullName);
            foreach (var key in keys) Environment.SetEnvironmentVariable(key, null);
            Environment.SetEnvironmentVariable("ConnectionStrings__Postgres",
                "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=1");
            Console.SetError(error);

            var exitCode = await Program.Main(
                ["cleanup-orphan-images", "--storage", provider, "--dry-run"]);

            Assert.Equal(1, exitCode);
            Assert.Contains(expectedConfig, error.ToString());
        }
        finally
        {
            Console.SetError(originalError);
            Directory.SetCurrentDirectory(originalDirectory);
            foreach (var (key, value) in previous)
                Environment.SetEnvironmentVariable(key, value);
            isolatedDirectory.Delete(recursive: true);
        }
    }
}
