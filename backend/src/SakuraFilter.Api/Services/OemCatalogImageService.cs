using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NpgsqlTypes;
using SakuraFilter.Core.Interfaces;
using System.Text.RegularExpressions;

namespace SakuraFilter.Api.Services;

/// <summary>OEM 目录图片服务。目录图片只按 OEM NO 1 归属，不读取旧 products 表。</summary>
public sealed class OemCatalogImageService
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly IObjectStorage _storage;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OemCatalogImageService> _logger;

    public OemCatalogImageService(
        NpgsqlDataSource dataSource,
        IObjectStorage storage,
        IConfiguration configuration,
        ILogger<OemCatalogImageService>? logger = null)
    {
        _dataSource = dataSource;
        _storage = storage;
        _configuration = configuration;
        _logger = logger ?? NullLogger<OemCatalogImageService>.Instance;
    }

    public async Task<IReadOnlyList<OemCatalogImageInfo>> ListAsync(string oemNo1, CancellationToken ct)
    {
        var anchor = Normalize(oemNo1);
        var productId = await ResolveIdAsync(anchor, ct) ?? throw new KeyNotFoundException($"OEM NO 1 不存在: {oemNo1}");
        const string sql = """
            SELECT i.slot, i.image_key, i.content_type, i.size_bytes, i.uploaded_by, i.uploaded_at
            FROM catalog.oem_product_images i
            JOIN catalog.oem_products p ON p.id = i.oem_product_id
            WHERE p.id = @product_id
            ORDER BY i.slot;
            """;
        await using var command = _dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("product_id", productId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<OemCatalogImageInfo>();
        while (await reader.ReadAsync(ct))
            result.Add(await ToInfoAsync(reader.GetInt16(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetDateTime(5), ct));
        return result;
    }

    public async Task<OemCatalogImageInfo> UploadAsync(string oemNo1, short slot, Stream stream, string contentType, string? uploadedBy, CancellationToken ct)
    {
        if (slot is < 1 or > 6) throw new InvalidOperationException("目录图片槽位必须在 1-6 之间");
        var anchor = Normalize(oemNo1);
        var maxBytes = _configuration.GetValue<long?>("Minio:ImageMaxBytes") ?? 10L * 1024 * 1024;
        if (stream.Length > maxBytes) throw new InvalidOperationException($"图片超过最大尺寸 {maxBytes / 1024 / 1024}MB");
        var ext = contentType.ToLowerInvariant() switch
        {
            "image/jpeg" or "image/jpg" => "jpg",
            "image/png" => "png",
            "image/webp" => "webp",
            _ => throw new InvalidOperationException($"不支持的图片类型: {contentType}")
        };
        if (!await HasMatchingSignatureAsync(stream, contentType, ct))
            throw new InvalidOperationException("图片内容与声明的类型不匹配");
        var key = $"catalog-products/{anchor}/{slot}.{ext}";
        var productId = await ResolveIdAsync(anchor, ct) ?? throw new KeyNotFoundException($"OEM NO 1 不存在: {oemNo1}");
        // WHY 先读旧键: 对象存储写入成功但数据库失败时, 只有「新键与旧键不同」才能安全删除新对象;
        //      同键覆盖时旧记录仍指向该键, 删除会让数据库留下指向缺失对象的记录。
        var previousKey = await FindExistingKeyAsync(productId, slot, ct);
        await _storage.UploadAsync(key, stream, contentType, ct);
        const string sql = """
            INSERT INTO catalog.oem_product_images (oem_product_id, slot, image_key, content_type, size_bytes, uploaded_by)
            VALUES (@product_id, @slot, @image_key, @content_type, @size_bytes, @uploaded_by)
            ON CONFLICT (oem_product_id, slot) DO UPDATE SET image_key = EXCLUDED.image_key,
                content_type = EXCLUDED.content_type, size_bytes = EXCLUDED.size_bytes,
                uploaded_by = EXCLUDED.uploaded_by, uploaded_at = now()
            RETURNING uploaded_at;
            """;
        DateTime uploadedAt;
        try
        {
            await using var command = _dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("product_id", productId);
            command.Parameters.AddWithValue("slot", slot);
            command.Parameters.AddWithValue("image_key", key);
            command.Parameters.AddWithValue("content_type", contentType);
            command.Parameters.AddWithValue("size_bytes", stream.Length);
            command.Parameters.AddWithValue("uploaded_by", NpgsqlDbType.Text, (object?)uploadedBy ?? DBNull.Value);
            uploadedAt = (DateTime)(await command.ExecuteScalarAsync(ct))!;
        }
        catch (Exception ex)
        {
            await TryCleanupOrphanObjectAsync(key, previousKey, ex, ct);
            throw;
        }
        // 换扩展名替换（如 png→jpg）后新键与旧键不同：新记录已指向新对象，旧对象不再被引用，
        // 必须同步删除，否则每次换格式都会在存储里留下永久孤儿对象。
        // 清理失败只记日志：保存本身已成功，孤儿对象可交由运维清理，不应向用户报错。
        if (!string.IsNullOrEmpty(previousKey) && !string.Equals(previousKey, key, StringComparison.Ordinal))
        {
            try
            {
                await _storage.DeleteAsync(previousKey, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "目录图片替换后清理旧对象失败 Key={Key}", previousKey);
            }
        }
        return await ToInfoAsync(slot, key, contentType, stream.Length, uploadedBy, uploadedAt, ct);
    }

    /// <summary>
    /// 数据库写入失败后清理刚上传、且未被旧记录引用的对象；清理本身失败只记日志，不掩盖原始异常。
    /// </summary>
    private async Task TryCleanupOrphanObjectAsync(string key, string? previousKey, Exception cause, CancellationToken ct)
    {
        if (previousKey == key) return;
        try
        {
            await _storage.DeleteAsync(key, ct);
            _logger.LogWarning(cause, "目录图片数据库写入失败，已清理本次上传对象 Key={Key}", key);
        }
        catch (Exception cleanupEx)
        {
            _logger.LogError(cleanupEx, "目录图片数据库写入失败且清理对象失败，需人工清理 Key={Key}", key);
        }
    }

    private async Task<string?> FindExistingKeyAsync(long productId, short slot, CancellationToken ct)
    {
        const string sql = "SELECT image_key FROM catalog.oem_product_images WHERE oem_product_id = @product_id AND slot = @slot";
        await using var command = _dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("product_id", productId);
        command.Parameters.AddWithValue("slot", slot);
        return await command.ExecuteScalarAsync(ct) as string;
    }

    public async Task DeleteAsync(string oemNo1, short slot, CancellationToken ct)
    {
        if (slot is < 1 or > 6) throw new InvalidOperationException("目录图片槽位必须在 1-6 之间");
        var anchor = Normalize(oemNo1);
        const string sql = """
            DELETE FROM catalog.oem_product_images i USING catalog.oem_products p
            WHERE i.oem_product_id = p.id AND p.oem_key = catalog.normalize_oem_no1(@anchor) AND i.slot = @slot
            RETURNING i.image_key;
            """;
        await using var command = _dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("anchor", anchor);
        command.Parameters.AddWithValue("slot", slot);
        var key = await command.ExecuteScalarAsync(ct) as string;
        if (key is null) throw new KeyNotFoundException($"目录图片不存在: {oemNo1}/{slot}");
        try
        {
            await _storage.DeleteAsync(key, ct);
        }
        catch (Exception ex)
        {
            // WHY 数据库行已删除: 此时重试只会得到 404, 抛错会让用户误以为删除未完成;
            //      残留对象单独记录 Key, 交由孤儿对象清理流程处理。
            _logger.LogError(ex, "目录图片记录已删除但对象删除失败，需人工清理 Key={Key}", key);
        }
    }

    private async Task<long?> ResolveIdAsync(string anchor, CancellationToken ct)
    {
        await using var command = _dataSource.CreateCommand("SELECT id FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@anchor)");
        command.Parameters.AddWithValue("anchor", anchor);
        var value = await command.ExecuteScalarAsync(ct);
        return value is null or DBNull ? null : Convert.ToInt64(value);
    }

    private async Task<OemCatalogImageInfo> ToInfoAsync(short slot, string key, string contentType, long sizeBytes, string? uploadedBy, DateTime uploadedAt, CancellationToken ct)
        // WHY: 未配置公开直链（如 R2 仅 S3 端点、无自定义域）时必须回退 API 代理路径。
        //   GetUrl 返回的是 1 小时过期的预签名地址，写进接口响应/前端后被长期引用会失效，
        //   且 URL 内含签名与凭据信息；与 AdminProductImageService / AdminProductService 行为保持一致。
        => new(slot, key, _storage.GetPublicUrl(key) ?? $"/api/public/images/{key}", contentType, sizeBytes, uploadedBy, uploadedAt);

    private static async Task<bool> HasMatchingSignatureAsync(Stream stream, string contentType, CancellationToken ct)
    {
        var position = stream.Position;
        var header = new byte[12];
        var length = 0;
        try
        {
            while (length < header.Length)
            {
                var read = await stream.ReadAsync(header.AsMemory(length), ct);
                if (read == 0) break;
                length += read;
            }
        }
        finally
        {
            stream.Position = position;
        }

        return contentType.ToLowerInvariant() switch
        {
            "image/png" => length >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            "image/jpeg" or "image/jpg" => length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            "image/webp" => length >= 12 && header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && header.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        };
    }

    private static string Normalize(string value)
    {
        var normalized = Regex.Replace(value.Trim().ToUpperInvariant(), @"\s+", "");
        if (normalized.Length == 0 || normalized.Length > 100) throw new ArgumentException("OEM NO 1 无效", nameof(value));
        return normalized;
    }
}

public sealed record OemCatalogImageInfo(short Slot, string ImageKey, string ImageUrl, string ContentType, long SizeBytes, string? UploadedBy, DateTime UploadedAt);
