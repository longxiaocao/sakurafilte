namespace SakuraFilter.Core.Extensions;

/// <summary>
/// 规范化 OEM 搜索输入，只用于查询匹配，不改变目录中保存和展示的原始编号。
/// </summary>
public static class OemSearchNormalizer
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        return new string(value
            .Where(char.IsAsciiLetterOrDigit)
            .Select(char.ToUpperInvariant)
            .ToArray());
    }
}
