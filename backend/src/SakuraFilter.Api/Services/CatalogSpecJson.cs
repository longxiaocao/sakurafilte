using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace SakuraFilter.Api.Services;

/// <summary>
/// 目录规格 JSON 读取助手 — 公开目录端点与 SSR 详情页共享同一别名读取口径 (ADR #99)。
///
/// WHY: 目录规格是 jsonb 自由键值，历史 ETL 与手工建档键名/格式不一致（"99.0 mm" vs 99.0、
/// temperature_range vs temp_range、δ_collapse_pressure vs collapse_pressure_bar）。
/// 读取时按别名顺序取首个可解析值，并与 catalog.spec_number 同口径（取字符串中首个数字）。
/// 此前该逻辑私有在 PublicOemCatalogEndpoints 中，SSR 详情页无法复用，导致两条数据路径口径漂移
/// （SSR 读 legacy products 表，公开 SPA 读 catalog）——同一产品两个页面显示不一致。
/// </summary>
public static class CatalogSpecJson
{
    public static JsonElement ReadJson(NpgsqlDataReader reader, int ordinal)
    {
        using var document = JsonDocument.Parse(reader.GetString(ordinal));
        return document.RootElement.Clone();
    }

    public static string? ReadSpecText(JsonElement specs, string key)
    {
        if (!specs.TryGetProperty(key, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }

    private static readonly Regex SpecFirstNumber = new(
        @"[-+]?[0-9]+(?:\.[0-9]+)?", RegexOptions.Compiled);

    public static decimal? SpecNumberAny(JsonElement specs, params string[] keys)
    {
        foreach (var key in keys)
        {
            var raw = ReadSpecText(specs, key);
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var match = SpecFirstNumber.Match(raw);
            if (match.Success && decimal.TryParse(match.Value, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        return null;
    }

    public static int? SpecIntAny(JsonElement specs, params string[] keys)
    {
        var number = SpecNumberAny(specs, keys);
        if (number is null || number.Value != decimal.Truncate(number.Value)) return null;
        if (number.Value > int.MaxValue || number.Value < int.MinValue) return null;
        return (int)number.Value;
    }

    public static string? SpecTextAny(JsonElement specs, params string[] keys)
    {
        foreach (var key in keys)
        {
            var text = ReadSpecText(specs, key);
            if (!string.IsNullOrWhiteSpace(text)) return text.Trim();
        }
        return null;
    }
}
