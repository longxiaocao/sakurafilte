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
