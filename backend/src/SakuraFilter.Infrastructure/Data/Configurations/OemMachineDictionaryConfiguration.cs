using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SakuraFilter.Core.Entities;

namespace SakuraFilter.Infrastructure.Data.Configurations;

/// <summary>
/// 正式 OEM 机型字典 EF Core 配置 (catalog.oem_machine_dictionary)
/// 设计:
///   - 表位于 catalog schema, 由 ETL 迁移脚本维护
///   - is_enabled 启用状态: 停用记录保留, 公开查询过滤, 管理查询可包含
///   - 仅映射启停相关列, 不参与 EF Migrations 结构生成 (迁移由 backend/migrations/047 维护)
/// </summary>
public class OemMachineDictionaryConfiguration : IEntityTypeConfiguration<OemMachineDictionary>
{
    public void Configure(EntityTypeBuilder<OemMachineDictionary> e)
    {
        e.ToTable("oem_machine_dictionary", "catalog");
        e.HasKey(p => p.Id);
        e.Property(p => p.MachineBrand).HasMaxLength(200).IsRequired();
        e.Property(p => p.MachineModel).HasMaxLength(200);
        e.Property(p => p.MachineName).HasMaxLength(200);
        e.Property(p => p.MachineCategory).HasMaxLength(50).IsRequired().HasDefaultValue("others");
        e.Property(p => p.IsEnabled).HasDefaultValue(true);
        e.Property(p => p.DisabledBy).HasMaxLength(100);
        e.HasIndex(p => new { p.IsEnabled, p.MachineCategory, p.MachineBrand })
            .HasDatabaseName("idx_oem_machine_dictionary_enabled");
    }
}
