using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Minio;
using Aliyun.OSS;
using Npgsql;
using System.Text;
using System.Threading.RateLimiting;
using FluentValidation;
using FluentValidation.AspNetCore;
using SakuraFilter.Api.Services;
using SakuraFilter.Api.Services.Alerts;
using SakuraFilter.Core.Interfaces;
using SakuraFilter.Infrastructure.Data;
using SakuraFilter.Infrastructure.Storage;
using SakuraFilter.Search;
using SakuraFilter.Etl;
using SakuraFilter.Core.DTOs;
using Microsoft.Extensions.Caching.Memory;

namespace SakuraFilter.Api.Extensions;

/// <summary>
/// 统一服务注册扩展。
/// 将 Program.cs 中的 DI 注册逻辑按职责拆分为私有方法，
/// 避免启动文件过于臃肿，违反单一职责。
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSakuraFilterServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IWebHostEnvironment env)
    {
        services.AddApiDocumentation();
        services.AddAuthServices(configuration);
        services.AddValidationServices();
        services.AddDatabaseServices(configuration);
        services.AddSearchServices(configuration);
        services.AddEtlServices(configuration);
        services.AddStorageServices(configuration);
        services.AddCorsServices(configuration);
        services.AddRateLimitServices(configuration, env);
        services.AddBusinessServices();
        services.AddHostedServices();
        services.AddInfrastructureSingletons(configuration, env);
        return services;
    }

    // -------------------- Swagger / 文档 --------------------

    private static IServiceCollection AddApiDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddControllers();
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
            {
                Title = "SakuraFilter API",
                Version = "1.0.0",
                Description = "工业/汽车滤清器产品管理平台 API\r\n\r\n" +
                              "## 模块说明\r\n" +
                              "- **认证**: JWT 登录/刷新/登出/用户管理\r\n" +
                              "- **公开搜索**: 前台产品搜索/详情 (无需认证)\r\n" +
                              "- **后台产品管理**: CRUD (需 admin 角色)\r\n" +
                              "- **字典管理**: 8 类字典 CRUD (需认证)\r\n" +
                              "- **ETL**: 数据导入/状态/进度 (X-Admin-Token)\r\n" +
                              "- **运维**: 健康检查/指标/性能告警\r\n\r\n" +
                              "## 认证方式\r\n" +
                              "1. **JWT Bearer** (推荐): 登录 /api/auth/login 获取 token, 放入 Authorization: Bearer {token}\r\n" +
                              "2. **X-Admin-Token** (ETL/CI 备用): 放入 X-Admin-Token: {token}",
                Contact = new Microsoft.OpenApi.Models.OpenApiContact
                {
                    Name = "SakuraFilter Team",
                    Email = "admin@sakurafilter.dev"
                },
                License = new Microsoft.OpenApi.Models.OpenApiLicense
                {
                    Name = "Proprietary"
                }
            });

            c.TagActionsBy(api =>
            {
                if (!string.IsNullOrEmpty(api.GroupName)) return new[] { api.GroupName };
                api.ActionDescriptor.RouteValues.TryGetValue("controller", out var c);
                return new[] { c ?? "Default" };
            });
            c.DocInclusionPredicate((_, _) => true);

            c.AddSecurityDefinition("X-Admin-Token", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Name = "X-Admin-Token",
                Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
                In = Microsoft.OpenApi.Models.ParameterLocation.Header,
                Description = "Day 8.4: dev 静态 token, 从 appsettings.json 的 Auth:DevStaticToken 读"
            });
            c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
            {
                {
                    new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                    {
                        Reference = new Microsoft.OpenApi.Models.OpenApiReference
                        {
                            Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                            Id = "X-Admin-Token"
                        }
                    },
                    Array.Empty<string>()
                }
            });
            c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = Microsoft.OpenApi.Models.ParameterLocation.Header,
                Description = "JWT Bearer token. 格式: Bearer {token} (登录 /api/auth/login 获取)"
            });
            c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
            {
                {
                    new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                    {
                        Reference = new Microsoft.OpenApi.Models.OpenApiReference
                        {
                            Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                            Id = "Bearer"
                        }
                    },
                    Array.Empty<string>()
                }
            });

            var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
            if (File.Exists(xmlPath))
            {
                c.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
            }
            else
            {
                Console.WriteLine($"[Swagger] XML doc not found: {xmlPath} (确保 csproj 启用 GenerateDocumentationFile)");
            }
        });
        return services;
    }

    // -------------------- 认证 / 授权 --------------------

    private static IServiceCollection AddAuthServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<JwtTokenService>();
        services.AddScoped<UserService>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = configuration["Jwt:Issuer"],
                    ValidAudience = configuration["Jwt:Audience"],
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
                        configuration["Jwt:SigningKey"]
                            ?? throw new InvalidOperationException("Jwt:SigningKey not configured"))),
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
            });
        services.AddAuthorization(options =>
        {
            options.AddPolicy("Admin", p => p.RequireRole("admin"));
            options.AddPolicy("Operator", p => p.RequireRole("admin", "operator"));
            // WHY: viewer 角色按 user-manual.md 定义为"只读浏览后台/查看监控/审计",
            //      此前仅定义 Admin/Operator 策略, 所有后台端点 RequireAuthorization("Admin")
            //      导致 viewer 完全无法访问任何后台端点 (前端只对用户管理页限制 admin, 其余页面登录即可见 → 前后端权限不一致)。
            //      新增 ReadOnly 策略供纯读取端点使用。
            options.AddPolicy("ReadOnly", p => p.RequireRole("admin", "operator", "viewer"));
        });
        return services;
    }

    // -------------------- 验证 / XSS --------------------

    private static IServiceCollection AddValidationServices(this IServiceCollection services)
    {
        services.AddFluentValidationAutoValidation();
        services.AddValidatorsFromAssemblyContaining<Program>();
        services.AddSingleton<XssSanitizer>();
        return services;
    }

    // -------------------- 数据库 --------------------

    private static IServiceCollection AddDatabaseServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Npgsql 6+: 默认只接受 DateTime Kind=Utc, 反序列化 "2007-01-01" 这类无时区字符串会抛异常
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

        var pgConn = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres 未配置 (检查 appsettings.json 或环境变量 ConnectionStrings__Postgres)");

        // v30-25 P0 修复: 注册全局 NpgsqlDataSource 单例, 消除进程内多连接池
        //   根因: EtlProgressBroadcaster 自建 NpgsqlDataSource.Create() 独立池 (100 槽位)
        //         + AddDbContext 默认池 (100 槽位) = 200 条连接上限, PG max_connections=100 时主池借连接被拒
        //   修复: 统一 DataSource, AddDbContext + EtlProgressBroadcaster + AuthTokenStore 等全部复用
        //   WHY AddNpgsqlDataSource: 单例注册, AddDbContext(opt => opt.UseNpgsql(dataSource)) 复用同一池
        var dataSource = new NpgsqlDataSourceBuilder(BuildApiConnectionString(pgConn)).Build();
        services.AddSingleton(dataSource);

        services.AddDbContext<ProductDbContext>(opt => opt.UseNpgsql(dataSource));
        return services;
    }

    /// <summary>
    /// 构造 API 侧连接串：在原始连接串上追加启动参数 <c>-c jit=off</c>。
    /// </summary>
    /// <remarks>
    /// WHY 关掉 JIT（2026-12-07 生产库实测，机型目录分类过滤列表接口）：
    /// <list type="bullet">
    /// <item>SQL 里多层 EXISTS 子计划让 PG 把估价推到 1.81 亿，超过 <c>jit_above_cost</c>(100000)，触发 JIT 编译 114 个函数。</item>
    /// <item>JIT 自身耗时 1463ms，而真实执行只要 191ms —— 同一条 SQL：JIT on <b>1474ms</b> / off <b>204ms</b>（7 倍差）。</item>
    /// <item>API 侧全是毫秒级、小结果集查询，JIT 不会带来收益，只会放大估价误差的代价。</item>
    /// </list>
    /// 作用域：只影响 API 的 <see cref="NpgsqlDataSource"/>。ETL 用独立连接串（<c>EtlImportService</c>）保持 PG 默认，
    /// 批量导入这类长事务仍可享受 JIT。
    /// </remarks>
    public static string BuildApiConnectionString(string pgConn)
    {
        var builder = new NpgsqlConnectionStringBuilder(pgConn);
        builder.Options = string.IsNullOrWhiteSpace(builder.Options)
            ? "-c jit=off"
            : builder.Options + " -c jit=off";
        return builder.ConnectionString;
    }

    // -------------------- 搜索 --------------------

    private static IServiceCollection AddSearchServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MeiliSearchOptions>(configuration.GetSection("MeiliSearch"));
        services.AddScoped<PostgresSearchProvider>();
        services.AddScoped<MeiliSearchProvider>();
        // 2026-08 性能优化: 富化结果缓存 + 搜索响应缓存 (独立 MemoryCache 实例, 单例共享, 不与全局 10000 槽竞争)
        // 2026-12-07: 容量按数据规模可配置 (Search:EnrichmentCache:SizeLimit / :TtlSeconds)
        //   WHY: 覆盖率 = SizeLimit / 产品数。默认 50000 在 2 万级产品上几乎全命中,
        //   但百万行时仅 5% → 每次搜索回 PG 富化, 高并发退化且无报错。
        //   数据规模扩大时改配置即可, 不必改代码。缺省值与原硬编码行为一致。
        var enrichCacheSize = configuration.GetValue("Search:EnrichmentCache:SizeLimit", EnrichmentCache.DefaultSizeLimit);
        var enrichCacheTtlSeconds = configuration.GetValue("Search:EnrichmentCache:TtlSeconds", EnrichmentCache.DefaultTtlMinutes * 60);
        services.AddSingleton<EnrichmentCache>(_ => new EnrichmentCache(
            ttl: TimeSpan.FromSeconds(enrichCacheTtlSeconds),
            sizeLimit: enrichCacheSize));
        services.AddSingleton<SearchResponseCache>();
        // 2026-12-08: 公开聚合搜索的「最终响应字节」缓存 —— 命中即省掉每请求的
        //   DTO 投影 + 90KB JSON 序列化 + 2 次 primaryImage 回填 PG 查询, 并用
        //   Content-Length 直写取代 chunked (消除 Docker/WSL2 网关上的 40ms 尾块停顿)。
        //   容量按字节计 (默认 32MB), TTL 30s, 与 SearchResponseCache 对齐。
        services.AddSingleton<PublicAggregateResponseCache>();
        services.AddScoped<ISearchProvider, ResilientSearchProvider>();
        // v30-20: Meili 主路径性能指标 (Singleton, 与 PerfMetrics 同模式)
        //   WHY Singleton: ring buffer 是无状态共享的, 全局唯一实例, 不需要 Scoped 生命周期
        services.AddSingleton<MeiliSearchMetrics>();
        return services;
    }

    // -------------------- ETL --------------------

    private static IServiceCollection AddEtlServices(this IServiceCollection services, IConfiguration configuration)
    {
        var pgConn = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres 未配置");

        services.AddOptions<EtlOptions>()
            .Bind(configuration.GetSection("Etl"))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EtlOptions>, EtlOptionsValidator>();

        // ADR #71: legacy EtlImportService 退役；仅保留 Meili 重建服务（原始连接串走 PG 默认 JIT）
        services.AddSingleton(sp => new MeiliReindexService(
            pgConn,
            sp.GetRequiredService<ILogger<MeiliReindexService>>(),
            sp));
        services.AddSingleton<OemImportJobService>();
        services.AddSingleton<TypeaheadDictRebuildService>();
        return services;
    }

    // -------------------- 对象存储 (MinIO / Aliyun OSS) --------------------

    private static IServiceCollection AddStorageServices(this IServiceCollection services, IConfiguration configuration)
    {
        var storageProvider = configuration["Storage:Provider"]?.ToLowerInvariant() ?? "minio";
        services.AddSingleton<IObjectStorage>(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<StorageProviderMarker>>();
            // 🔧 fix(审查): Cloudflare R2 — S3 兼容协议, 复用 MinioStorage (Minio SDK 即 S3 客户端)
            //   外贸场景推荐 (无流出流量费 + 自带全球边缘); 运维中心存储配置页可切换
            if (storageProvider == "r2")
            {
                var r2Config = configuration.GetSection("R2");
                var r2Endpoint = NormalizeS3Endpoint(r2Config["Endpoint"] ?? "");
                var r2AccessKey = r2Config["AccessKeyId"] ?? "";
                var r2SecretKey = r2Config["AccessKeySecret"] ?? "";
                if (string.IsNullOrEmpty(r2AccessKey) || string.IsNullOrEmpty(r2SecretKey))
                    throw new InvalidOperationException(
                        "R2:AccessKeyId / AccessKeySecret 未配置 (Cloudflare R2 S3 API 凭证, 环境变量 R2__AccessKeyId / R2__AccessKeySecret)");
                var r2Client = new MinioClient()
                    // MinIO SDK 的 endpoint 只能是 host[:port]，不能包含 https://。
                    .WithEndpoint(r2Endpoint)
                    .WithCredentials(r2AccessKey, r2SecretKey)
                    .WithSSL(true)
                    .WithRegion("auto")
                    .Build();
                logger.LogInformation("[Storage] Provider=r2, Endpoint={Endpoint}, Bucket={Bucket}", r2Endpoint, r2Config["BucketName"]);
                // 只有显式配置的公开域名才能直连；S3 API endpoint 不是浏览器图片 CDN 地址。
                var r2PublicEndpoint = r2Config["PublicEndpoint"];
                return new MinioStorage(
                    r2Client,
                    r2Config["BucketName"] ?? "sakurafilter",
                    string.IsNullOrWhiteSpace(r2PublicEndpoint) ? "" : r2PublicEndpoint);
            }

            if (storageProvider == "aliyun-oss")
            {
                var config = configuration.GetSection("Aliyun");
                var endpoint = config["Endpoint"] ?? "oss-cn-hangzhou.aliyuncs.com";
                var accessKeyId = config["AccessKeyId"] ?? "";
                var accessKeySecret = config["AccessKeySecret"] ?? "";
                if (string.IsNullOrEmpty(accessKeyId) || string.IsNullOrEmpty(accessKeySecret))
                {
                    throw new InvalidOperationException(
                        "Aliyun:AccessKeyId / AccessKeySecret 不能为空, 配置 appsettings.json 或环境变量 Aliyun__AccessKeyId / Aliyun__AccessKeySecret");
                }
                var ossClient = new OssClient(endpoint, accessKeyId, accessKeySecret);
                logger.LogInformation("[Storage] Provider=aliyun-oss, Endpoint={Endpoint}, Bucket={Bucket}, Cdn={Cdn}",
                    endpoint, config["BucketName"], config["CdnEndpoint"]);
                return new AliyunOssStorage(
                    ossClient,
                    config["BucketName"] ?? "sakurafilter-prod",
                    config["PublicEndpoint"] ?? $"https://{config["BucketName"]}.{endpoint}",
                    config["CdnEndpoint"]);
            }

            var minioConfig = configuration.GetSection("Minio");
            var minioEndpoint = minioConfig["Endpoint"] ?? "localhost:9000";
            var useSSL = bool.TryParse(minioConfig["UseSSL"], out var ssl) && ssl;
            var minioAccessKey = minioConfig["AccessKey"]
                ?? throw new InvalidOperationException("Minio:AccessKey 未配置 (检查 appsettings.json 或环境变量 Minio__AccessKey)");
            var minioSecretKey = minioConfig["SecretKey"]
                ?? throw new InvalidOperationException("Minio:SecretKey 未配置 (检查 appsettings.json 或环境变量 Minio__SecretKey)");
            var minioClient = new MinioClient()
                .WithEndpoint(minioEndpoint)
                .WithCredentials(minioAccessKey, minioSecretKey)
                .WithSSL(useSSL)
                .Build();
            logger.LogInformation("[Storage] Provider=minio, Endpoint={Endpoint}, Bucket={Bucket}", minioEndpoint, minioConfig["BucketName"]);
            // WHY 不再默认拼 http://{endpoint}：MinIO 桶默认私有且对象路径需含 bucket，直连只会 403 →
            //   管理端/前台上传后图片裂图。未显式配置可公开访问的前缀（如反代 /media/sakurafilter）时
            //   返回 null，由调用方回退 /api/public/images/{key} 代理（生产 R2 同为该约定）。
            return new MinioStorage(
                minioClient,
                minioConfig["BucketName"] ?? "sakurafilter",
                minioConfig["PublicEndpoint"] ?? ""
            );
        });
        return services;
    }

    private static string NormalizeS3Endpoint(string endpoint)
    {
        if (endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return endpoint[(endpoint.IndexOf("://", StringComparison.Ordinal) + 3)..].TrimEnd('/');
        return endpoint.TrimEnd('/');
    }

    // -------------------- CORS --------------------

    private static IServiceCollection AddCorsServices(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? new[] { "http://localhost:5173", "http://localhost:5174", "http://localhost:3000" };
        services.AddCors(o => o.AddPolicy("SakuraFilterCors", p =>
            p.WithOrigins(allowedOrigins)
             .AllowAnyMethod()
             .AllowAnyHeader()
             .AllowCredentials()));
        return services;
    }

    // -------------------- 限流 --------------------

    private static IServiceCollection AddRateLimitServices(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment env)
    {
        var rateLimitConfig = configuration.GetSection("RateLimit").Get<RateLimitOptions>()
            ?? new RateLimitOptions();
        if (!rateLimitConfig.Enabled)
        {
            return services;
        }
        // WHY 开发环境禁用登录限流: E2E 测试多个 workers 并发登录会触发 AuthPermitsPerMinute=5,
        //   导致测试偶发 429 失败。生产环境仍保持严格限流防暴力破解。
        bool isDev = env.IsDevelopment();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.HttpContext.Response.ContentType = "application/problem+json";
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)retryAfter.TotalSeconds).ToString();
                }
                await context.HttpContext.Response.WriteAsync(
                    "{\"type\":\"https://tools.ietf.org/html/rfc6585#section-4\"," +
                    "\"title\":\"Too Many Requests\"," +
                    "\"status\":429," +
                    "\"detail\":\"请求频率超限, 请稍后重试\"}", ct);
            };
            options.AddPolicy("global", ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetClientIp(ctx) ?? "global",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitConfig.GlobalPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            options.AddPolicy("search", ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetClientIp(ctx) ?? "search",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitConfig.SearchPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            options.AddPolicy("etl", ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetClientIp(ctx) ?? "etl",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitConfig.EtlPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        // WHY: E2E 测试并发登录会触发 AuthPermitsPerMinute=5，Dev 时提高阈值避免 429
        int authPermitLimit = isDev ? 999 : rateLimitConfig.AuthPermitsPerMinute;
        options.AddPolicy("auth", ctx =>
            RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: GetClientIp(ctx) ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = authPermitLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
            // P1-2 F6: 公开路径限流 (120/min per IP)
            options.AddPolicy("public", ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetClientIp(ctx) ?? "public",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitConfig.PublicPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            // P1-2 F6: sitemap 分片页限流 (600/min per IP, 搜索引擎爬虫高频抓取)
            options.AddPolicy("sitemap", ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetClientIp(ctx) ?? "sitemap",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitConfig.SitemapPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });
        return services;
    }

    /// <summary>
    /// 限流分区键取已由 ForwardedHeaders 中间件规范化后的客户端 IP。
    /// WHY: 不能直接读取 X-Forwarded-For；客户端可伪造该请求头绕过限流。
    /// MiddlewarePipelineExtensions 仅信任内部反向代理网络并限制转发层数，
    /// 所以此处的 RemoteIpAddress 才可作为可信分区键。
    /// </summary>
    private static string GetClientIp(HttpContext ctx)
    {
        return ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    // -------------------- 业务服务 (Scoped) --------------------

    private static IServiceCollection AddBusinessServices(this IServiceCollection services)
    {
        // WHY: typeahead 候选项重复查询率高 (用户连续输入/同 q 多次请求),
        //      IMemoryCache 5 分钟 TTL 显著降低 PG distinct ILIKE 查询压力
        //      SizeLimit=10000: 防止缓存无限增长 (8 字段 × ~1250 个不同 q 即满),
        //      超限时 LRU 淘汰, 配合 5 分钟 TTL 双重保护内存
        services.AddMemoryCache(options =>
        {
            options.SizeLimit = 10000;
        });
        services.AddScoped<AdminProductService>();
        services.AddScoped<AdminProductImageService>();
        services.AddScoped<OemCatalogImageService>();
        services.AddScoped<PublicTypeaheadService>();
        services.AddScoped<OemBrandDictService>();
        services.AddScoped<ProductName1DictService>();
        services.AddScoped<ProductName2DictService>();
        services.AddScoped<TypeDictService>();
        services.AddScoped<OemNo3DictService>();
        services.AddScoped<MediaDictService>();
        services.AddScoped<MachineDictService>();
        services.AddScoped<EngineDictService>();

        // P2-1 告警渠道 (3 个实现 + 1 个中心, AlertCenter 注入 IEnumerable<IAlertChannel>)
        services.AddSingleton<IAlertChannel, DingTalkChannel>();
        services.AddSingleton<IAlertChannel, WeChatChannel>();
        services.AddSingleton<IAlertChannel, GenericWebhookChannel>();
        services.AddSingleton<AlertCenter>();
        // 渠道统一 HttpClient, 5s 超时 (避免 webhook 阻塞告警流程)
        services.AddHttpClient("AlertChannel", c =>
        {
            c.Timeout = TimeSpan.FromSeconds(5);
        });
        return services;
    }

    // -------------------- 后台服务 (HostedService) --------------------

    private static IServiceCollection AddHostedServices(this IServiceCollection services)
    {
        services.AddHostedService<HistoryCleanupService>();
        services.AddHostedService<EtlLogCleanupService>();
        services.AddHostedService<DeadLetterCleanupService>();
        services.AddHostedService<DeadLetterRecoveryService>();
        services.AddHostedService<IndexReplayWorker>();
        services.AddHostedService<EtlAlertService>();
        services.AddSingleton<PerfAlertService>();
        services.AddHostedService(sp => sp.GetRequiredService<PerfAlertService>());
        services.AddHttpClient("EtlAlert", c =>
        {
            c.Timeout = TimeSpan.FromSeconds(5);
        });
        services.AddHostedService<BusinessMetricsRefreshWorker>();
        services.AddSingleton<AuthTokenBroadcaster>();
        services.AddHostedService(sp => sp.GetRequiredService<AuthTokenBroadcaster>());
        return services;
    }

    // -------------------- 基础设施单例 (跨模块共享) --------------------

    private static IServiceCollection AddInfrastructureSingletons(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment env)
    {
        services.AddSingleton<CursorHmac>();
        services.AddSingleton<PerfMetrics>();
        // V2 Task 4.7: ProductDetailService 公共服务 (Razor Pages + Controller 共用)
        services.AddScoped<IProductDetailService, ProductDetailService>();
        // ADR #99: SSR 详情页 catalog 口径取数 (与公开 SPA 单一数据路径)
        services.AddScoped<PublicCatalogDisplayService>();
        services.AddSingleton<IHostedServiceStatus, HostedServiceStatus>();
        services.AddSingleton<BusinessMetrics>();
        services.AddSingleton<IAuthTokenStore, AuthTokenStore>();
        return services;
    }
}

/// <summary>
/// 类型 marker: 用于 ILogger&lt;T&gt; 泛型实参（避免与同名静态类冲突）。
/// </summary>
internal sealed class StorageProviderMarker
{
}
