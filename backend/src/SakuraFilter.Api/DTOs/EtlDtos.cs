namespace SakuraFilter.Api.DTOs;

// ADR #71: legacy JSONL ETL 请求 DTO (ImportRequest / CancelRequest) 已随旧端点下线移除
// Day 8.2: 批量对比请求体
public record CompareRequest(List<long> Ids);

/// <summary>项目规划V2：按 OEM3/MR.1 命名规则批量导入产品图片。</summary>
public record ImageFolderImportRequest(string FolderPath);

// Day 7.5: 死信查询参数 (运维可见性)
// Day 7.10: 增加 recovery_count / last_recovery_at / last_recovery_error 字段
// Day 7.10.1: 增加 status / recovered_at / recovered_to_pending_id 字段
public record DeadLetterItem(long Id, long OriginalId, string Operation, int RetryCount,
    string? LastError, DateTime CreatedAt, DateTime MovedAt, string PayloadPreview,
    int RecoveryCount, DateTime? LastRecoveryAt, string? LastRecoveryError,
    string Status, DateTime? RecoveredAt, long? RecoveredToPendingId);
