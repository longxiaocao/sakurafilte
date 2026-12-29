using ClosedXML.Excel;

namespace SakuraFilter.Etl.Staging;

/// <summary>
/// 正式 OEM 目录导入（staging -> clean -> catalog）三份 Excel 模板生成器。
/// WHY: 表头必须与 <see cref="StagingWorkbookReader"/> 的 KnownHeaders / 归一化规则及
///      <see cref="StagingImportService"/> 的 Field(row, ...) 字段一一对应，否则客户按模板
///      填写后会出现「缺少 OEM NO 1 列」或规格/机型字段静默为空。
///      第一个工作表只放表头行（读取器会 Skip(1)，放示例行会被当作真实数据导入）；
///      填写说明放在第二个工作表，读取器只读第一个工作表。
/// </summary>
public static class OemImportTemplateGenerator
{
    public const string SpecsKind = "specs";
    public const string OemNumbersKind = "oem-numbers";
    public const string ApplicationsKind = "applications";

    private static readonly string[] SpecsHeaders =
    {
        "oem_no_1", "product_name_1", "type", "remark",
        "d1", "d2", "d3", "d4", "h1", "h2", "h3", "h4", "d7", "d8",
        "thread", "media", "efficiency_1", "efficiency_2", "seal_material"
    };

    private static readonly string[] OemNumbersHeaders =
    {
        "oem_no_1", "product_name_1", "oem_brand", "oem_no_3"
    };

    private static readonly string[] ApplicationsHeaders =
    {
        // WHY 第三列起使用 "name"：StagingImportService 以 Field(row, "name") 写入 machine_brand，
        //     这是既有客户数据 dataa0827 的列名契约；写成 machine_brand 会导致机器品牌为空。
        "oem_no_1", "name", "machine_model", "product_name_1", "product_name_2",
        "model_name", "engine_brand", "engine_type", "engine_energy",
        "production_date", "power", "engine_model"
    };

    private static readonly Dictionary<string, string[]> HeadersByKind = new(StringComparer.Ordinal)
    {
        [SpecsKind] = SpecsHeaders,
        [OemNumbersKind] = OemNumbersHeaders,
        [ApplicationsKind] = ApplicationsHeaders
    };

    private static readonly Dictionary<string, string[]> NotesByKind = new(StringComparer.Ordinal)
    {
        [SpecsKind] = new[]
        {
            "oem_no_1=OEM NO 1 主锚点（必填，如 SH 56212）",
            "product_name_1=产品名称 1（如 OIL FILTER）",
            "type=产品类型（如 OIL FILTER / AIR FILTER / FUEL FILTER）",
            "remark=备注（可选）",
            "d1~d4、h1~h4=尺寸数值（mm，可选，仅填数字）",
            "d7、d8=螺纹规格（可选，如 M36x1.5）",
            "thread/media/efficiency_1/efficiency_2/seal_material=规格补充字段（可选）"
        },
        [OemNumbersKind] = new[]
        {
            "oem_no_1=OEM NO 1 主锚点（必填，与规格表同一写法）",
            "product_name_1=产品名称 1（可选）",
            "oem_brand=OEM 品牌（必填，如 MAHLE / BOSCH）",
            "oem_no_3=OEM 三级号（必填，如 S1002390）"
        },
        [ApplicationsKind] = new[]
        {
            "oem_no_1=OEM NO 1 主锚点（必填）",
            "name=机器品牌（必填，如 DEUTZ / KUBOTA；列名保持 name 以兼容导入契约）",
            "machine_model=机器型号（必填，如 D5297）",
            "product_name_1/product_name_2/model_name=产品与机型名称（可选）",
            "engine_brand/engine_type/engine_energy/engine_model=发动机信息（可选）",
            "production_date=生产日期（可选，建议 yyyy-MM-dd）",
            "power=功率（可选）"
        }
    };

    public static bool IsValidKind(string? kind) => kind is not null && HeadersByKind.ContainsKey(kind);

    public static IReadOnlyList<string> GetHeaders(string kind)
    {
        if (!HeadersByKind.TryGetValue(kind, out var headers))
            throw new ArgumentException($"不支持的导入模板类型: {kind}", nameof(kind));
        return headers;
    }

    public static string GetFileName(string kind) => kind switch
    {
        SpecsKind => "sakurafilter-oem-specs-template.xlsx",
        OemNumbersKind => "sakurafilter-oem-numbers-template.xlsx",
        ApplicationsKind => "sakurafilter-oem-applications-template.xlsx",
        _ => throw new ArgumentException($"不支持的导入模板类型: {kind}", nameof(kind))
    };

    public static byte[] Build(string kind)
    {
        var headers = GetHeaders(kind);
        var notes = NotesByKind[kind];

        using var workbook = new XLWorkbook();
        var dataSheet = workbook.Worksheets.Add("data");
        for (var i = 0; i < headers.Count; i++)
        {
            var cell = dataSheet.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F2F4F7");
        }
        dataSheet.SheetView.FreezeRows(1);
        dataSheet.Columns(1, headers.Count).Width = 20;

        var notesSheet = workbook.Worksheets.Add("填写说明");
        notesSheet.Cell(1, 1).Value = "列名";
        notesSheet.Cell(1, 2).Value = "说明";
        notesSheet.Cell(1, 1).Style.Font.Bold = true;
        notesSheet.Cell(1, 2).Style.Font.Bold = true;
        for (var i = 0; i < notes.Length; i++)
        {
            var parts = notes[i].Split('=', 2);
            notesSheet.Cell(i + 2, 1).Value = parts[0];
            notesSheet.Cell(i + 2, 2).Value = parts.Length > 1 ? parts[1] : string.Empty;
        }
        notesSheet.Column(1).Width = 28;
        notesSheet.Column(2).Width = 90;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
