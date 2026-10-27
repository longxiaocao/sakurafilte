using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

public class AdminProductImageAnchorContractTests
{
    [Fact]
    public void ProductDetail_UsesOemNo1WhenMr1IsMissingToLoadImages()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminProductEndpoints.cs"));

        endpoint.Should().Contain("var imageAnchor = string.IsNullOrWhiteSpace(p.Mr1) ? p.OemNoDisplay : p.Mr1;");
        endpoint.Should().Contain("await imgSvc.ListAsync(imageAnchor, ct)");
    }

    private static string FindRepoFile(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(new[] { directory.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"Could not find repository file: {string.Join(Path.DirectorySeparatorChar, parts)}");
    }
}
