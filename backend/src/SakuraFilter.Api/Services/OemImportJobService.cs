using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Npgsql;
using SakuraFilter.Etl.Staging;

namespace SakuraFilter.Api.Services;

public sealed record OemImportUploadResult(string UploadId, string Kind, string FileName, long SizeBytes);

public sealed record OemImportJobRequest(
    string SpecsUploadId,
    string OemNumbersUploadId,
    string ApplicationsUploadId);

public sealed record OemImportUploadFileInfo(string Kind, string FileName, long SizeBytes);

public sealed record OemImportStageSourceInfo(
    string SourceKind,
    long SourceRows,
    long StagedRows,
    long DuplicateRows,
    long BlankOemRows,
    long IssueRows);

public sealed record OemImportStageInfo(long BatchId, IReadOnlyList<OemImportStageSourceInfo> Sources, long TotalIssues);

public sealed record OemImportCleanInfo(
    long BatchId,
    string Status,
    long ProductSpecsRows,
    long ProductSpecConflictRows,
    long OemNumbersRows,
    long OemNumbersMergedRows,
    long ApplicationsRows);

public sealed record OemImportPublishInfo(
    long BatchId,
    string Status,
    long OemProductRows,
    long CrossReferenceRows,
    long MachineApplicationRows);

public sealed record OemImportJobSnapshot(
    string JobId,
    string Status,
    string? CurrentStep,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? Error,
    long? BatchId,
    OemImportStageInfo? Stage,
    OemImportCleanInfo? Clean,
    OemImportPublishInfo? Publish,
    IReadOnlyList<OemImportUploadFileInfo> Files);

public sealed record OemImportCreateResult(OemImportJobSnapshot? Job, bool Conflict, string? Error);

/// <summary>
/// 正式 OEM 目录导入（staging -> clean -> catalog）后台任务编排。
/// WHY: 三份 Excel 的导入/清洗/发布在生产可达数分钟，超过生产 nginx 60s 代理超时；
///      因此 HTTP 只负责上传与创建任务，后台单例按「暂存导入 → 清洗 → 发布目录」顺序执行，
///      前端通过轮询任务快照获取进度与报告。同一时刻只允许一个导入任务，避免 catalog 发布互相覆盖。
/// </summary>
public sealed class OemImportJobService
{
    public const long MaxUploadBytes = 100L * 1024 * 1024;
    private const int MaxRetainedJobs = 20;
    private static readonly TimeSpan UploadRetention = TimeSpan.FromHours(24);
    private static readonly Regex UploadIdPattern = new("^[a-f0-9]{32}$", RegexOptions.Compiled);

    private readonly IConfiguration _config;
    private readonly ILogger<OemImportJobService> _logger;
    private readonly string _uploadRoot;
    private readonly object _gate = new();
    private readonly Dictionary<string, UploadedFile> _uploads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JobState> _jobs = new(StringComparer.Ordinal);
    private string? _activeJobId;
    private string? _latestJobId;

    public OemImportJobService(IConfiguration config, ILogger<OemImportJobService> logger)
    {
        _config = config;
        _logger = logger;
        _uploadRoot = Path.Combine(Path.GetTempPath(), "sakurafilter-oem-import");
    }

    public async Task<OemImportUploadResult> SaveUploadAsync(string kind, IFormFile file, CancellationToken ct)
    {
        if (!OemImportTemplateGenerator.IsValidKind(kind))
            throw new ArgumentException("kind 必须是 specs / oem-numbers / applications");
        if (file.Length <= 0)
            throw new ArgumentException("请选择要上传的文件");
        if (file.Length > MaxUploadBytes)
            throw new ArgumentException($"文件超过上限 {MaxUploadBytes / 1024 / 1024}MB");
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext != ".xlsx")
            throw new ArgumentException("仅支持 .xlsx 文件");

        CleanupExpiredUploads();

        var uploadId = Guid.NewGuid().ToString("N");
        var dir = Path.Combine(_uploadRoot, uploadId);
        Directory.CreateDirectory(dir);
        var safeName = SanitizeFileName(file.FileName);
        var path = Path.Combine(dir, safeName);
        await using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await file.CopyToAsync(fs, ct);
        }

        // 上传即校验工作簿可读且表头含 OEM NO 1，损坏/伪造 .xlsx 在此拦截并清理临时目录；
        // 否则会"上传成功"并在创建任务后才以 ClosedXML 原始异常失败（客户无法判断该改什么）。
        try
        {
            StagingWorkbookReader.ValidateWorkbook(path);
        }
        catch
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* 清理失败不掩盖原始校验错误 */ }
            throw;
        }

        var record = new UploadedFile(uploadId, kind, safeName, path, file.Length, DateTimeOffset.UtcNow);
        lock (_gate)
        {
            _uploads[uploadId] = record;
        }
        return new OemImportUploadResult(uploadId, kind, safeName, file.Length);
    }

    public OemImportCreateResult CreateJob(OemImportJobRequest request)
    {
        var requested = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OemImportTemplateGenerator.SpecsKind] = request.SpecsUploadId,
            [OemImportTemplateGenerator.OemNumbersKind] = request.OemNumbersUploadId,
            [OemImportTemplateGenerator.ApplicationsKind] = request.ApplicationsUploadId
        };
        foreach (var (kind, id) in requested)
        {
            if (string.IsNullOrWhiteSpace(id) || !UploadIdPattern.IsMatch(id))
                return new OemImportCreateResult(null, false, $"缺少或非法的上传标识: {kind}");
        }

        lock (_gate)
        {
            if (_activeJobId is not null)
                return new OemImportCreateResult(null, true, "已有导入任务正在执行，请等待完成后再发起新的导入");

            var files = new List<UploadedFile>();
            foreach (var (kind, id) in requested)
            {
                if (!_uploads.TryGetValue(id, out var record) || record.Kind != kind)
                    return new OemImportCreateResult(null, false, $"上传文件不存在或类型不匹配（请重新上传）: {kind}");
                if (!File.Exists(record.Path))
                    return new OemImportCreateResult(null, false, $"上传文件已过期（请重新上传）: {kind}");
                files.Add(record);
            }

            var jobId = Guid.NewGuid().ToString("N");
            var now = DateTimeOffset.UtcNow;
            var state = new JobState(jobId, now, files);
            _jobs[jobId] = state;
            _activeJobId = jobId;
            _latestJobId = jobId;
            PruneOldJobsLocked();
            _logger.LogInformation("OEM 目录导入任务已创建: {JobId} files={Files}", jobId, string.Join(",", files.Select(f => $"{f.Kind}:{f.FileName}")));
            var snapshot = state.Snapshot();
            // 后台执行必须在释放锁之后启动，避免任务线程与创建请求互相等待。
            _ = Task.Run(() => RunAsync(state));
            return new OemImportCreateResult(snapshot, false, null);
        }
    }

    public OemImportJobSnapshot? GetJob(string jobId)
    {
        lock (_gate)
        {
            return _jobs.TryGetValue(jobId, out var state) ? state.Snapshot() : null;
        }
    }

    public OemImportJobSnapshot? GetLatestJob()
    {
        lock (_gate)
        {
            return _latestJobId is not null && _jobs.TryGetValue(_latestJobId, out var state) ? state.Snapshot() : null;
        }
    }

    private string BuildJobConnectionString()
    {
        var raw = _config.GetConnectionString("Postgres");
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException("缺少 ConnectionStrings:Postgres 配置，无法执行正式 OEM 导入");
        // WHY CommandTimeout=0: 清洗 70 万级机型与目录发布可能超过 Npgsql 默认 30s 命令超时，
        //     与 OemCatalogPublishService.PublishCommandTimeoutSeconds=0 保持一致。
        var builder = new NpgsqlConnectionStringBuilder(raw) { CommandTimeout = 0 };
        return builder.ConnectionString;
    }

    private async Task RunAsync(JobState state)
    {
        try
        {
            var connectionString = BuildJobConnectionString();
            Update(state.JobId, s =>
            {
                s.Status = "running";
                s.CurrentStep = "stage";
                s.StartedAt = DateTimeOffset.UtcNow;
            });

            var specs = state.Files.First(f => f.Kind == OemImportTemplateGenerator.SpecsKind).Path;
            var oemNumbers = state.Files.First(f => f.Kind == OemImportTemplateGenerator.OemNumbersKind).Path;
            var applications = state.Files.First(f => f.Kind == OemImportTemplateGenerator.ApplicationsKind).Path;

            var stage = await new StagingImportService().ImportAsync(
                new StagingImportOptions(specs, oemNumbers, applications, connectionString, DryRun: false));
            Update(state.JobId, s =>
            {
                s.BatchId = stage.BatchId;
                s.Stage = new OemImportStageInfo(
                    stage.BatchId,
                    stage.Sources.Select(x => new OemImportStageSourceInfo(
                        x.SourceKind, x.SourceRows, x.StagedRows, x.DuplicateRows, x.BlankOemRows, x.IssueRows)).ToList(),
                    stage.TotalIssues);
                s.CurrentStep = "clean";
            });

            var clean = await new StagingCleanService().RefreshAsync(new StagingCleanOptions(stage.BatchId, connectionString));
            Update(state.JobId, s =>
            {
                s.Clean = new OemImportCleanInfo(
                    clean.BatchId, clean.Status, clean.ProductSpecsRows, clean.ProductSpecConflictRows,
                    clean.OemNumbersRows, clean.OemNumbersMergedRows, clean.ApplicationsRows);
                s.CurrentStep = "publish";
            });

            var publish = await new OemCatalogPublishService().PublishAsync(new OemCatalogPublishOptions(stage.BatchId, connectionString));
            Update(state.JobId, s =>
            {
                s.Publish = new OemImportPublishInfo(
                    publish.BatchId, publish.Status, publish.OemProductRows,
                    publish.CrossReferenceRows, publish.MachineApplicationRows);
                s.Status = "succeeded";
                s.CurrentStep = "done";
                s.FinishedAt = DateTimeOffset.UtcNow;
            });
            _logger.LogInformation(
                "OEM 目录导入任务完成: {JobId} batch={BatchId} products={Products} xrefs={Xrefs} apps={Apps}",
                state.JobId, publish.BatchId, publish.OemProductRows, publish.CrossReferenceRows, publish.MachineApplicationRows);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "OEM 目录导入任务失败: {JobId}", state.JobId);
            Update(state.JobId, s =>
            {
                s.Status = "failed";
                s.Error = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                s.FinishedAt = DateTimeOffset.UtcNow;
            });
        }
        finally
        {
            lock (_gate)
            {
                if (_activeJobId == state.JobId) _activeJobId = null;
                foreach (var file in state.Files) _uploads.Remove(file.UploadId);
            }
            foreach (var file in state.Files)
            {
                try { if (File.Exists(file.Path)) File.Delete(file.Path); }
                catch (Exception ex) { _logger.LogWarning(ex, "清理 OEM 导入上传文件失败: {Path}", file.Path); }
                try
                {
                    var dir = Path.GetDirectoryName(file.Path);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                        Directory.Delete(dir);
                }
                catch (Exception ex) { _logger.LogWarning(ex, "清理 OEM 导入上传目录失败: {Dir}", Path.GetDirectoryName(file.Path)); }
            }
        }
    }

    private void Update(string jobId, Action<JobState> mutate)
    {
        lock (_gate)
        {
            if (_jobs.TryGetValue(jobId, out var state)) mutate(state);
        }
    }

    private void PruneOldJobsLocked()
    {
        if (_jobs.Count <= MaxRetainedJobs) return;
        var removable = _jobs.Values
            .Where(j => j.JobId != _activeJobId && j.Status is "succeeded" or "failed")
            .OrderBy(j => j.CreatedAt)
            .Take(_jobs.Count - MaxRetainedJobs)
            .Select(j => j.JobId)
            .ToList();
        foreach (var id in removable) _jobs.Remove(id);
    }

    private void CleanupExpiredUploads()
    {
        try
        {
            if (!Directory.Exists(_uploadRoot)) return;
            var cutoff = DateTime.UtcNow - UploadRetention;
            foreach (var dir in Directory.GetDirectories(_uploadRoot))
            {
                if (Directory.GetLastWriteTimeUtc(dir) > cutoff) continue;
                try { Directory.Delete(dir, recursive: true); } catch { /* 忽略个别清理失败 */ }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "清理过期 OEM 导入上传目录失败");
        }
    }

    private static string SanitizeFileName(string raw)
    {
        var name = Path.GetFileName(raw ?? string.Empty);
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Where(c => !invalid.Contains(c) && !char.IsControl(c)).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = "upload.xlsx";
        if (cleaned.Length > 160) cleaned = cleaned[^160..];
        return cleaned.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ? cleaned : cleaned + ".xlsx";
    }

    private sealed record UploadedFile(string UploadId, string Kind, string FileName, string Path, long SizeBytes, DateTimeOffset UploadedAt);

    private sealed class JobState
    {
        public JobState(string jobId, DateTimeOffset createdAt, List<UploadedFile> files)
        {
            JobId = jobId;
            CreatedAt = createdAt;
            Files = files;
        }

        public string JobId { get; }
        public DateTimeOffset CreatedAt { get; }
        public List<UploadedFile> Files { get; }
        public string Status { get; set; } = "queued";
        public string? CurrentStep { get; set; } = "stage";
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        public string? Error { get; set; }
        public long? BatchId { get; set; }
        public OemImportStageInfo? Stage { get; set; }
        public OemImportCleanInfo? Clean { get; set; }
        public OemImportPublishInfo? Publish { get; set; }

        public OemImportJobSnapshot Snapshot() => new(
            JobId, Status, CurrentStep, CreatedAt, StartedAt, FinishedAt, Error, BatchId, Stage, Clean, Publish,
            Files.Select(f => new OemImportUploadFileInfo(f.Kind, f.FileName, f.SizeBytes)).ToList());
    }
}
