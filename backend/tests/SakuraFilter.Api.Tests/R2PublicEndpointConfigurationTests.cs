using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Moq;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Core.Interfaces;
using Xunit;

namespace SakuraFilter.Api.Tests;

public class R2PublicEndpointConfigurationTests
{
    [Fact]
    public void R2WithoutPublicEndpoint_ShouldUseProxyUrl()
    {
        using var provider = CreateProvider(publicEndpoint: null);
        var storage = provider.GetRequiredService<IObjectStorage>();

        storage.GetPublicUrl("products/test.png").Should().BeNull();
    }

    [Fact]
    public void R2WithPublicEndpoint_ShouldUseConfiguredCdnUrl()
    {
        using var provider = CreateProvider("https://images.example.com");
        var storage = provider.GetRequiredService<IObjectStorage>();

        storage.GetPublicUrl("products/test.png").Should().Be("https://images.example.com/products/test.png");
    }

    [Fact]
    public void MinioWithoutPublicEndpoint_ShouldUseProxyUrl()
    {
        // ADR #98 P3/P4: MinIO 桶默认私有, 直连端点只会 403 裂图;
        // 未显式配置公开前缀时必须回退 /api/public/images 代理 (GetPublicUrl 返回 null)。
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = "Host=localhost;Database=unused;Username=unused;Password=unused",
            ["Storage:Provider"] = "minio",
            ["Minio:Endpoint"] = "localhost:9000",
            ["Minio:AccessKey"] = "test-access-key",
            ["Minio:SecretKey"] = "test-secret-key",
            ["Minio:BucketName"] = "sakurafilter",
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Production");
        environment.SetupGet(x => x.ApplicationName).Returns("SakuraFilter.Api");
        environment.SetupGet(x => x.ContentRootPath).Returns(Path.GetTempPath());
        environment.SetupGet(x => x.ContentRootFileProvider).Returns(new NullFileProvider());
        environment.SetupGet(x => x.WebRootPath).Returns(Path.GetTempPath());
        environment.SetupGet(x => x.WebRootFileProvider).Returns(new NullFileProvider());

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSakuraFilterServices(configuration, environment.Object);
        using var provider = services.BuildServiceProvider();
        var storage = provider.GetRequiredService<IObjectStorage>();

        storage.GetPublicUrl("catalog-products/SH56212/1.png").Should().BeNull();
    }

    private static ServiceProvider CreateProvider(string? publicEndpoint)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = "Host=localhost;Database=unused;Username=unused;Password=unused",
            ["Storage:Provider"] = "r2",
            ["R2:Endpoint"] = "account.r2.cloudflarestorage.com",
            ["R2:AccessKeyId"] = "test-access-key",
            ["R2:AccessKeySecret"] = "test-secret-key",
            ["R2:BucketName"] = "sakurafilter-images-prod",
            ["R2:PublicEndpoint"] = publicEndpoint,
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Production");
        environment.SetupGet(x => x.ApplicationName).Returns("SakuraFilter.Api");
        environment.SetupGet(x => x.ContentRootPath).Returns(Path.GetTempPath());
        environment.SetupGet(x => x.ContentRootFileProvider).Returns(new NullFileProvider());
        environment.SetupGet(x => x.WebRootPath).Returns(Path.GetTempPath());
        environment.SetupGet(x => x.WebRootFileProvider).Returns(new NullFileProvider());

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSakuraFilterServices(configuration, environment.Object);
        return services.BuildServiceProvider();
    }
}
