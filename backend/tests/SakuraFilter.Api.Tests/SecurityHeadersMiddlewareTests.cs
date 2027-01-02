using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using SakuraFilter.Api.Services;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// 安全响应头中间件 —— 生产 CSP 与 SSR 详情页兼容性回归。
/// WHY: nginx 与 API 同时下发 CSP，浏览器按最严格策略执行；API 若在 ProdCsp 中禁用
///   unsafe-inline，SSR 产品详情页的内联主题脚本/内联样式与 Element Plus inline style
///   会被拦截，Vue 交互模块在 setup 阶段报错。
/// </summary>
public class SecurityHeadersMiddlewareTests
{
    private sealed class ProdEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "SakuraFilter.Api";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public async Task InvokeAsync_Production_CspAllowsInlineForSsrDetailPage()
    {
        var ctx = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask,
            new ProdEnvironment(),
            NullLogger<SecurityHeadersMiddleware>.Instance);

        await middleware.InvokeAsync(ctx);

        var csp = ctx.Response.Headers.ContentSecurityPolicy.ToString();
        csp.Should().Contain("style-src 'self' 'unsafe-inline'",
            "SSR 详情页与 Element Plus 运行时均依赖 inline style，严格 CSP 会导致页面交互模块初始化失败");
        csp.Should().Contain("script-src 'self' 'unsafe-inline'",
            "SSR 详情页包含内联主题脚本与挂载失败兜底脚本，不能被 CSP 拦截");
        csp.Should().Contain("frame-ancestors 'none'");
    }
}
