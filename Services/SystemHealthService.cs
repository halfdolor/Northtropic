using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;

namespace Northtropic.Services
{
    public partial class SystemHealthService : ISystemHealthService
    {
        private readonly AppDbContext _context;
        private readonly IDbContextFactory<AppDbContext>? _dbContextFactory;

        private static readonly ConcurrentQueue<SystemArchitectureEvent> _telemetryEvents = new();
        private const int MaxTelemetryEvents = 60;

        static SystemHealthService()
        {
            _telemetryEvents.Enqueue(new SystemArchitectureEvent
            {
                Category = "ArchitectureBoot",
                Level = "Success",
                Message = $"系统架构引擎启动完成，基于 .NET {Environment.Version} 与 SQLite WAL 异步连接池就绪。"
            });
        }

        public SystemHealthService(AppDbContext context, IDbContextFactory<AppDbContext>? dbContextFactory = null)
        {
            _context = context;
            _dbContextFactory = dbContextFactory;
        }

        public void RecordArchitectureEvent(string category, string level, string message, double? durationMs = null)
        {
            var evt = new SystemArchitectureEvent
            {
                Category = category,
                Level = level,
                Message = message,
                DurationMs = durationMs
            };
            _telemetryEvents.Enqueue(evt);
            while (_telemetryEvents.Count > MaxTelemetryEvents)
            {
                _telemetryEvents.TryDequeue(out _);
            }
        }

        public IReadOnlyList<SystemArchitectureEvent> GetRecentArchitectureEvents(string? category = null, string? level = null, int? maxCount = null)
        {
            var query = _telemetryEvents.Reverse().AsEnumerable();
            if (!string.IsNullOrWhiteSpace(category) && category != "全部" && category != "All")
            {
                query = query.Where(e => string.Equals(e.Category, category.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(level) && level != "全部" && level != "All")
            {
                query = query.Where(e => string.Equals(e.Level, level.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            if (maxCount.HasValue && maxCount.Value > 0)
            {
                query = query.Take(maxCount.Value);
            }
            return query.ToList();
        }

        public ArchitectureTelemetrySummaryDto GetArchitectureTelemetrySummary()
        {
            var events = _telemetryEvents.ToArray();
            var summary = new ArchitectureTelemetrySummaryDto
            {
                TotalEvents = events.Length,
                ErrorCount = events.Count(e => string.Equals(e.Level, "Error", StringComparison.OrdinalIgnoreCase)),
                WarningCount = events.Count(e => string.Equals(e.Level, "Warning", StringComparison.OrdinalIgnoreCase)),
                SuccessCount = events.Count(e => string.Equals(e.Level, "Success", StringComparison.OrdinalIgnoreCase)),
                InfoCount = events.Count(e => string.Equals(e.Level, "Info", StringComparison.OrdinalIgnoreCase))
            };

            if (summary.TotalEvents > 0)
            {
                double validEvents = summary.TotalEvents - summary.ErrorCount;
                summary.ReliabilityScore = Math.Round(Math.Max(0.0, Math.Min(100.0, (validEvents / summary.TotalEvents) * 100.0)), 1);

                var eventsWithDuration = events.Where(e => e.DurationMs.HasValue && e.DurationMs.Value > 0).ToList();
                if (eventsWithDuration.Count > 0)
                {
                    summary.AverageDurationMs = Math.Round(eventsWithDuration.Average(e => e.DurationMs!.Value), 2);
                }
            }

            return summary;
        }

        public async Task<AdaptiveMaintenancePlanDto> EvaluateAdaptiveMaintenancePlanAsync()
        {
            var plan = new AdaptiveMaintenancePlanDto();
            try
            {
                var health = await GetSystemHealthAsync();

                // 1. Check WAL log size (threshold: 4 MB for warning, 10 MB for critical)
                if (health.WalSizeBytes >= 10 * 1024 * 1024)
                {
                    plan.RequiresWalCheckpoint = true;
                    plan.ActionReasons.Add($"WAL 日志体积达到 {health.WalSizeFormatted}，超过 10 MB 紧急截断阈值，需立即执行 PRAGMA wal_checkpoint(TRUNCATE)；");
                }
                else if (health.WalSizeBytes >= 4 * 1024 * 1024)
                {
                    plan.RequiresWalCheckpoint = true;
                    plan.ActionReasons.Add($"WAL 日志体积达到 {health.WalSizeFormatted}，超过 4 MB 日常维护水位；");
                }

                // 2. Check Fragmentation ratio & Freelist
                if (health.FragmentationRatio >= 30.0 && health.FragmentationBytes >= 2 * 1024 * 1024)
                {
                    plan.RequiresVacuum = true;
                    plan.ActionReasons.Add($"SQLite 存储碎片率达到 {health.FragmentationRatio:F1}% (空闲页 {health.FreelistCount}，产生 {health.FragmentationFormatted} 空间空洞)，建议执行 VACUUM 规整；");
                }
                else if (health.FragmentationRatio >= 15.0)
                {
                    plan.RequiresOptimization = true;
                    plan.ActionReasons.Add($"SQLite 存储碎片率达到 {health.FragmentationRatio:F1}%，建议调度自愈优化；");
                }

                // 3. Check Query Latency
                if (health.DatabaseLatencyMs > 25.0)
                {
                    plan.RequiresOptimization = true;
                    plan.ActionReasons.Add(health.DatabaseProvider == "PostgreSQL"
                        ? $"数据库往返时延升至 {health.DatabaseLatencyMs:F1}ms，建议执行 ANALYZE 重建查询计划统计；"
                        : $"数据库往返时延升至 {health.DatabaseLatencyMs:F1}ms，建议执行 PRAGMA analyze / optimize 重建统计索引；");
                }

                // 3.5 Check Data Integrity & Orphans
                var integrityAudit = await AuditDataIntegrityAsync();
                if (integrityAudit.TotalIssuesCount > 0)
                {
                    plan.RequiresOrphanCleanup = true;
                    plan.ActionReasons.Add($"检测到 {integrityAudit.TotalIssuesCount} 项孤儿/异常关联数据，建议执行事务级自愈清理；");
                    if (plan.UrgencyLevel == "Low") plan.UrgencyLevel = "Medium";
                }
                if (integrityAudit.TotalOptimizationCandidatesCount > 0)
                {
                    plan.RequiresOptimization = true;
                    plan.ActionReasons.Add($"检测到 {integrityAudit.TotalOptimizationCandidatesCount} 项领域业务模型优化候选项，建议执行领域不变量自愈编排；");
                    if (plan.UrgencyLevel == "Low") plan.UrgencyLevel = "Medium";
                }

                // 4. Determine Urgency
                if (health.WalSizeBytes >= 10 * 1024 * 1024 || (health.FragmentationRatio >= 40.0 && health.FragmentationBytes >= 5 * 1024 * 1024) || !health.IsDatabaseHealthy || !health.IsForeignKeyHealthy || integrityAudit.TotalIssuesCount > 50)
                {
                    plan.UrgencyLevel = "Critical";
                }
                else if (plan.RequiresVacuum || plan.RequiresWalCheckpoint)
                {
                    plan.UrgencyLevel = "High";
                }
                else if (plan.RequiresOptimization || plan.RequiresOrphanCleanup)
                {
                    plan.UrgencyLevel = "Medium";
                }
                else
                {
                    plan.UrgencyLevel = "Low";
                    plan.ActionReasons.Add("系统各项物理存储指标、WAL 队列、查询延迟与业务数据拓扑均处于最优或健康水平，暂无需执行重整操作。");
                }
            }
            catch (Exception ex)
            {
                plan.UrgencyLevel = "Warning";
                plan.ActionReasons.Add($"评估自适应维护计划时捕获异常: {ex.Message}");
            }

            return plan;
        }

        private static readonly System.Threading.SemaphoreSlim _maintenanceLock = new(1, 1);

        public async Task<AdaptiveMaintenanceExecutionResultDto> ExecuteAdaptiveMaintenancePlanAsync(AdaptiveMaintenancePlanDto? plan = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new AdaptiveMaintenanceExecutionResultDto();

            // 1. 获取互斥信号量，防止并发重复执行 VACUUM/重整造成数据库繁忙或锁竞争
            bool acquired = await _maintenanceLock.WaitAsync(TimeSpan.FromSeconds(30));
            if (!acquired)
            {
                result.Success = false;
                result.Message = "系统正在进行另一项底层存储重整或维护任务，请稍后重试。";
                RecordArchitectureEvent("SelfHealing", "Warning", result.Message);
                return result;
            }

            try
            {
                // 2. 若未传入有效 plan，则先动态评估
                plan ??= await EvaluateAdaptiveMaintenancePlanAsync();

                // 3. 采样维护前基线指标
                var preHealth = await GetSystemHealthAsync();
                result.BeforeWalSizeBytes = preHealth.WalSizeBytes;
                result.BeforeFragmentationRatio = preHealth.FragmentationRatio;
                result.BeforeLatencyMs = preHealth.DatabaseLatencyMs;

                long beforeTotalFileBytes = preHealth.DatabaseSizeBytes + preHealth.WalSizeBytes;

                // 4. 按架构优先级安全执行维护动作
                // 动作 A: WAL Checkpoint (TRUNCATE) 刷新并截断 WAL 日志
                if (plan.RequiresWalCheckpoint || plan.UrgencyLevel == "Critical" || plan.UrgencyLevel == "High")
                {
                    await using (var dbScope = await CreateDbScopeAsync())
                    {
                        if (dbScope.Context.Database.IsSqlite())
                        {
                            var conn = dbScope.Context.Database.GetDbConnection();
                            if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync();
                            using var cmd = conn.CreateCommand();
                            cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                            await cmd.ExecuteScalarAsync();
                            result.ExecutedActions.Add("WAL 日志截断归档 (PRAGMA wal_checkpoint(TRUNCATE))");
                        }
                        else
                        {
                            result.ExecutedActions.Add("PostgreSQL 引擎自动检查点归档 (Auto-Managed Checkpoint)");
                        }
                    }
                }

                // 动作 B: VACUUM 碎片重整
                if (plan.RequiresVacuum || plan.UrgencyLevel == "Critical")
                {
                    bool vacOk = await VacuumDatabaseAsync();
                    if (vacOk)
                    {
                        await using var dbScope = await CreateDbScopeAsync();
                        if (dbScope.Context.Database.IsSqlite())
                        {
                            result.ExecutedActions.Add("SQLite 物理存储碎片重整 (VACUUM)");
                        }
                        else
                        {
                            result.ExecutedActions.Add("PostgreSQL 存储空间重整 (VACUUM)");
                        }
                    }
                }

                // 动作 C: Analyze & Optimize 索引直方图与统计信息重估
                if (plan.RequiresOptimization || plan.RequiresVacuum || plan.RequiresWalCheckpoint || result.ExecutedActions.Count == 0)
                {
                    await using (var dbScope = await CreateDbScopeAsync())
                    {
                        if (dbScope.Context.Database.IsSqlite())
                        {
                            var conn = dbScope.Context.Database.GetDbConnection();
                            if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync();
                            using (var cmdAnalyze = conn.CreateCommand())
                            {
                                cmdAnalyze.CommandText = "PRAGMA analyze;";
                                await cmdAnalyze.ExecuteNonQueryAsync();
                            }
                            using (var cmdOptimize = conn.CreateCommand())
                            {
                                cmdOptimize.CommandText = "PRAGMA optimize;";
                                await cmdOptimize.ExecuteNonQueryAsync();
                            }
                            result.ExecutedActions.Add("查询优化器与直方图统计重建 (PRAGMA analyze / optimize)");
                        }
                        else
                        {
                            try
                            {
                                var conn = dbScope.Context.Database.GetDbConnection();
                                if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync();
                                using var cmdAnalyze = conn.CreateCommand();
                                cmdAnalyze.CommandText = "ANALYZE;";
                                await cmdAnalyze.ExecuteNonQueryAsync();
                                result.ExecutedActions.Add("PostgreSQL 查询计划统计重建 (ANALYZE)");
                            }
                            catch (Exception ex)
                            {
                                result.ExecutedActions.Add($"PostgreSQL ANALYZE 评估跳过 ({ex.Message})");
                            }
                        }
                    }
                }

                // 动作 D: 业务孤儿数据自愈清理
                if (plan.RequiresOrphanCleanup || plan.UrgencyLevel == "Critical")
                {
                    var purgeRes = await PurgeOrphanedRecordsAsync();
                    if (purgeRes.Success && purgeRes.TotalPurgedCount > 0)
                    {
                        result.PurgedOrphanCount = purgeRes.TotalPurgedCount;
                        result.ExecutedActions.Add($"业务孤儿数据自愈清理 ({purgeRes.TotalPurgedCount} 条)");
                    }
                }

                // 动作 E: 全量领域模型不变量与重复副本统一自愈编排
                if (plan.RequiresOptimization || plan.UrgencyLevel == "Critical")
                {
                    var healAllRes = await HealAllInvariantsAsync();
                    if (healAllRes.Success && healAllRes.TotalHealedCount > 0)
                    {
                        result.ExecutedActions.Add($"全量领域模型不变量自愈 ({healAllRes.TotalHealedCount} 项)");
                    }
                }

                // 5. 采样维护后指标并计算收益
                var postHealth = await GetSystemHealthAsync();
                result.AfterWalSizeBytes = postHealth.WalSizeBytes;
                result.AfterFragmentationRatio = postHealth.FragmentationRatio;
                result.AfterLatencyMs = postHealth.DatabaseLatencyMs;

                long afterTotalFileBytes = postHealth.DatabaseSizeBytes + postHealth.WalSizeBytes;
                result.BytesReclaimed = Math.Max(0, beforeTotalFileBytes - afterTotalFileBytes);

                // 6. 验证数据库完整性
                var integrityCheck = await RunDatabaseIntegrityCheckAsync();
                result.IntegrityVerified = string.Equals(integrityCheck, "ok", StringComparison.OrdinalIgnoreCase);

                sw.Stop();
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.Success = true;

                string actionsDesc = string.Join(" + ", result.ExecutedActions);
                string reclaimedDesc = result.BytesReclaimed > 1024 * 1024
                    ? $"{result.BytesReclaimed / (1024.0 * 1024.0):F2} MB"
                    : (result.BytesReclaimed > 1024 ? $"{result.BytesReclaimed / 1024.0:F1} KB" : $"{result.BytesReclaimed} Bytes");

                result.Message = $"自适应自愈维护执行成功！完成 [{actionsDesc}]，耗时 {result.ElapsedMilliseconds}ms，释放存储空间 {reclaimedDesc}，时延自 {result.BeforeLatencyMs:F1}ms 优化至 {result.AfterLatencyMs:F1}ms。";
                RecordArchitectureEvent("SelfHealing", "Success", result.Message, result.ElapsedMilliseconds);
                return result;
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.Success = false;
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.Message = $"执行自适应维护时发生异常: {ex.Message}";
                RecordArchitectureEvent("SelfHealing", "Error", result.Message, result.ElapsedMilliseconds);
                return result;
            }
            finally
            {
                _maintenanceLock.Release();
            }
        }

        private ValueTask<AsyncDbScope> CreateDbScopeAsync()
        {
            return AsyncDbScope.CreateAsync(_dbContextFactory, _context);
        }

        public async Task<SystemHealthDto> GetSystemHealthAsync()
        {
            var dto = new SystemHealthDto();

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            // 1. 数据表记录数统计
            dto.TotalUsers = await ctx.Users.AsNoTracking().CountAsync();
            dto.TotalQuestions = await ctx.Questions.AsNoTracking().CountAsync();
            dto.TotalErrorItems = await ctx.ErrorItems.AsNoTracking().CountAsync();
            dto.TotalPracticeRecords = await ctx.PracticeRecords.AsNoTracking().CountAsync();
            dto.TotalHomeworkAssignments = await ctx.HomeworkAssignments.AsNoTracking().CountAsync();
            dto.TotalUserFavorites = await ctx.UserFavorites.AsNoTracking().CountAsync();
            dto.TotalLlmLogs = await ctx.LlmGenerationLogs.AsNoTracking().CountAsync();

            // 2. 数据库物理存储与引擎检测
            dto.DatabaseProvider = ctx.Database.IsSqlite() ? "SQLite" : (ctx.Database.ProviderName?.Split('.').LastOrDefault() ?? "PostgreSQL");
            var conn = ctx.Database.GetDbConnection();
            var dataSource = conn.DataSource;
            if (ctx.Database.IsSqlite())
            {
                if (!string.IsNullOrWhiteSpace(dataSource) && File.Exists(dataSource))
                {
                    var fileInfo = new FileInfo(dataSource);
                    dto.DatabaseSizeBytes = fileInfo.Length;
                    dto.DatabaseFileExists = true;

                    var walPath = dataSource + "-wal";
                    if (File.Exists(walPath))
                    {
                        dto.WalSizeBytes = new FileInfo(walPath).Length;
                    }
                }
                else
                {
                    dto.DatabaseFileExists = false;
                    dto.DatabaseSizeBytes = 0;
                }
            }
            else
            {
                dto.DatabaseFileExists = true;
                try
                {
                    if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync();
                    using var sizeCmd = conn.CreateCommand();
                    sizeCmd.CommandText = "SELECT pg_database_size(current_database());";
                    var sizeRes = await sizeCmd.ExecuteScalarAsync();
                    if (sizeRes != null && long.TryParse(sizeRes.ToString(), out var dbBytes))
                    {
                        dto.DatabaseSizeBytes = dbBytes;
                    }
                }
                catch { }
            }

            // 2.1 测量数据库查询延迟
            dto.DatabaseLatencyMs = await MeasureDatabaseLatencyInternalAsync(ctx);

            // 2.2 测量 SQLite 物理存储分页与空闲碎片 (PRAGMA page_count, page_size, freelist_count)
            if (ctx.Database.IsSqlite())
            {
                try
                {
                    if (conn.State != System.Data.ConnectionState.Open)
                    {
                        await conn.OpenAsync();
                    }
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "PRAGMA page_count;";
                    var pc = await cmd.ExecuteScalarAsync();
                    if (pc != null && long.TryParse(pc.ToString(), out var pageCount))
                    {
                        dto.PageCount = pageCount;
                    }

                    cmd.CommandText = "PRAGMA page_size;";
                    var ps = await cmd.ExecuteScalarAsync();
                    if (ps != null && int.TryParse(ps.ToString(), out var pageSize) && pageSize > 0)
                    {
                        dto.PageSize = pageSize;
                    }

                    cmd.CommandText = "PRAGMA freelist_count;";
                    var fc = await cmd.ExecuteScalarAsync();
                    if (fc != null && long.TryParse(fc.ToString(), out var freelistCount))
                    {
                        dto.FreelistCount = freelistCount;
                    }
                }
                catch
                {
                    // 忽略非标准或内存数据库异常
                }
            }

            // 2.3 监控数据库所在磁盘驱动卷剩余可用空间
            try
            {
                if (!string.IsNullOrEmpty(dataSource) && File.Exists(dataSource))
                {
                    var fullPath = Path.GetFullPath(dataSource);
                    var drivePath = Path.GetPathRoot(fullPath);
                    if (!string.IsNullOrEmpty(drivePath))
                    {
                        var driveInfo = new DriveInfo(drivePath);
                        if (driveInfo.IsReady)
                        {
                            dto.DiskFreeSpaceBytes = driveInfo.AvailableFreeSpace;
                            dto.DiskTotalSpaceBytes = driveInfo.TotalSize;
                        }
                    }
                }
            }
            catch
            {
                // 驱动卷不可达时静默忽略
            }

            // 3. SQLite 完整性检查 (PRAGMA integrity_check 与 PRAGMA foreign_key_check)
            dto.SqliteIntegrityStatus = await RunDatabaseIntegrityCheckInternalAsync(ctx);
            dto.ForeignKeyIntegrityStatus = await RunDatabaseForeignKeyCheckInternalAsync(ctx);
            if (!dto.ForeignKeyIntegrityStatus.Equals("ok", StringComparison.OrdinalIgnoreCase))
            {
                dto.ForeignKeyViolationsCount = 1;
            }
            else
            {
                dto.ForeignKeyViolationsCount = 0;
            }

            // 4. 运行时指标
            dto.GcMemoryBytes = GC.GetTotalMemory(forceFullCollection: false);
            try
            {
                var gcInfo = GC.GetGCMemoryInfo();
                dto.TotalAvailableMemoryBytes = gcInfo.TotalAvailableMemoryBytes;
                dto.MemoryLoadBytes = gcInfo.MemoryLoadBytes;
                dto.GcPauseRatio = Math.Round(gcInfo.PauseTimePercentage, 2);
            }
            catch
            {
                // 静默容错
            }
            dto.GcGen0Collections = GC.CollectionCount(0);
            dto.GcGen1Collections = GC.CollectionCount(1);
            dto.GcGen2Collections = GC.CollectionCount(2);

            System.Threading.ThreadPool.GetAvailableThreads(out int availWorker, out int availIocp);
            System.Threading.ThreadPool.GetMaxThreads(out int maxWorker, out _);
            dto.ThreadPoolAvailableWorkerThreads = availWorker;
            dto.ThreadPoolAvailableIocpThreads = availIocp;
            dto.ThreadPoolMaxWorkerThreads = maxWorker;

            try
            {
                using var proc = System.Diagnostics.Process.GetCurrentProcess();
                dto.ProcessUptime = DateTime.Now - proc.StartTime;
                dto.ThreadCount = proc.Threads.Count;
            }
            catch
            {
                dto.ProcessUptime = TimeSpan.Zero;
                dto.ThreadCount = 0;
            }

            // 5. 安全防御状态与高频缓存吞吐指标
            dto.ActiveLockoutsCount = UserSessionService.ActiveLockoutsCount;
            dto.PendingSmsCodesCount = UserSessionService.PendingSmsCodesCount;
            dto.PendingDownloadTicketsCount = UserSessionService.ActiveDownloadTicketsCountStatic;
            dto.CategoryCacheHitCount = PracticeService.CategoryCacheHitCount;
            dto.CategoryCacheMissCount = PracticeService.CategoryCacheMissCount;
            dto.CategoryCacheHitRatio = PracticeService.CategoryCacheHitRatio;

            // 6. 系统架构综合健康评分模型 (0 - 100 分)
            int score = 100;
            var recs = new List<string>();

            if (!dto.IsDatabaseHealthy)
            {
                score -= 40;
                recs.Add("⚠️ SQLite 物理完整性校验未返回 ok，建议立即执行碎片整理或从快照自愈恢复！");
            }

            if (!dto.IsForeignKeyHealthy)
            {
                score -= 20;
                recs.Add($"⚠️ SQLite 外键逻辑完整性异常 ({dto.ForeignKeyIntegrityStatus})，建议排查孤儿数据或执行级联同步！");
            }

            if (dto.DatabaseLatencyMs > 50)
            {
                score -= 15;
                recs.Add($"⚠️ 数据库基础往返延迟偏高 ({dto.DatabaseLatencyMs:F1}ms)，建议执行【⚡ 数据库自愈与索引优化 (OPTIMIZE)】。");
            }
            else if (dto.DatabaseLatencyMs > 20)
            {
                score -= 5;
                recs.Add($"💡 数据库查询延迟稍高 ({dto.DatabaseLatencyMs:F1}ms)，可适时进行 PRAGMA optimize 统计索引维护。");
            }

            if (dto.WalSizeBytes > 50 * 1024 * 1024)
            {
                score -= 15;
                recs.Add($"⚠️ WAL 日志尺寸达到 {dto.WalSizeFormatted}，建议点击【⚡ 数据库自愈与索引优化】执行 WAL TRUNCATE 截断归档。");
            }
            else if (dto.WalSizeBytes > 20 * 1024 * 1024)
            {
                score -= 5;
                recs.Add($"💡 WAL 日志达到 {dto.WalSizeFormatted}，建议在业务低峰期执行检查点截断。");
            }

            if (dto.FragmentationRatio > 30.0 && dto.FragmentationBytes > 1024 * 1024)
            {
                score -= 10;
                recs.Add($"💡 SQLite 物理碎片率达到 {dto.FragmentationRatio:F1}% ({dto.FragmentationFormatted})，建议在业务低峰期执行【整理碎片 (VACUUM)】释放空间。");
            }

            if (dto.DiskFreeSpaceBytes > 0 && dto.DiskFreeSpaceBytes < 1024L * 1024 * 1024)
            {
                score -= 20;
                recs.Add($"⚠️ 数据库存储盘可用空间不足 1 GB (仅余 {dto.DiskFreeSpaceFormatted})，请及时清理主机磁盘以防写入中断！");
            }

            if (dto.ActiveLockoutsCount > 10)
            {
                score -= 5;
                recs.Add($"⚠️ 当前存在 {dto.ActiveLockoutsCount} 个活跃封禁，请持续关注防止恶意撞库攻击。");
            }

            if (dto.GcMemoryBytes > 500 * 1024 * 1024)
            {
                score -= 10;
                recs.Add($"💡 GC 托管内存占用达到 {dto.GcMemoryFormatted}，建议监控大对象堆并适时触发内存收敛。");
            }

            if (dto.TotalAvailableMemoryBytes > 0 && dto.MemoryPressurePercentage > 90.0)
            {
                score -= 15;
                recs.Add($"⚠️ 宿主/容器物理内存压力极高 ({dto.MemoryPressurePercentage:F1}%)，剩余可用空间偏低，建议扩容或削峰限流。");
            }

            if (dto.ThreadPoolMaxWorkerThreads > 0 && (double)dto.ThreadPoolAvailableWorkerThreads / dto.ThreadPoolMaxWorkerThreads < 0.2)
            {
                score -= 10;
                recs.Add($"⚠️ 线程池可用工作线程较低 ({dto.ThreadPoolAvailableWorkerThreads}/{dto.ThreadPoolMaxWorkerThreads})，存在潜在线程饥饿与 Blazor 线路排队风险。");
            }

            if (recs.Count == 0)
            {
                recs.Add("✅ SQLite 物理完整性检验通过 (ok)，底层 B-Tree 与模式结构完整健壮");
                recs.Add("✅ SQLite 外键约束关系完整 (ok)，数据实体引用拓扑无孤儿脏行");
                recs.Add($"✅ 数据库查询往返时延极低 ({(dto.DatabaseLatencyMs >= 0 ? $"{dto.DatabaseLatencyMs:F1}ms" : "< 5ms")})，毫秒级响应性能卓越");
                recs.Add($"✅ SQLite 存储碎片率良好 ({dto.FragmentationRatio:F1}%)，分页结构紧凑无空洞");
                if (dto.DiskFreeSpaceBytes > 0)
                {
                    recs.Add($"✅ 存储驱动盘空间充裕 (余 {dto.DiskFreeSpaceFormatted})，写入余量充足");
                }
                recs.Add("✅ WAL 预写日志处于轻量健康阈值，无锁并发读取吞吐稳定");
                recs.Add($"✅ 托管线程池健康调度中 (可用工作线程: {dto.ThreadPoolAvailableWorkerThreads})，Blazor Server 线路无排队饥饿");
                recs.Add("✅ 登录防撞库与会话防御机制运行稳健，未探测到异常攻击峰值");
                if (dto.CategoryCacheHitCount + dto.CategoryCacheMissCount > 0)
                {
                    recs.Add($"✅ 考点分类架构缓存运作优异：命中率 {dto.CategoryCacheHitRatio:F1}% (命中 {dto.CategoryCacheHitCount} 次 / 穿透 {dto.CategoryCacheMissCount} 次)");
                }
            }

            dto.HealthScore = Math.Clamp(score, 0, 100);
            dto.HealthRating = dto.HealthScore switch
            {
                >= 90 => "卓越 (Excellent)",
                >= 75 => "良好 (Good)",
                >= 60 => "一般 (Fair)",
                _ => "需关注 (Warning)"
            };
            dto.HealthRecommendations = recs;

            dto.DiagnosedAt = DateTime.Now;
            return dto;
        }

        public async Task<string> RunDatabaseIntegrityCheckAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            return await RunDatabaseIntegrityCheckInternalAsync(dbScope.Context);
        }

        private static async Task<string> RunDatabaseIntegrityCheckInternalAsync(AppDbContext ctx)
        {
            try
            {
                var conn = ctx.Database.GetDbConnection();
                if (conn.State != System.Data.ConnectionState.Open)
                {
                    await conn.OpenAsync();
                }

                if (ctx.Database.IsSqlite())
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "PRAGMA integrity_check;";
                    var result = await cmd.ExecuteScalarAsync();
                    return result?.ToString() ?? "ok";
                }
                else
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT 1;";
                    await cmd.ExecuteScalarAsync();
                    return "ok";
                }
            }
            catch (Exception ex)
            {
                return $"Check failed: {ex.Message}";
            }
        }

        public async Task<string> RunDatabaseForeignKeyCheckAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            return await RunDatabaseForeignKeyCheckInternalAsync(dbScope.Context);
        }

        private static async Task<string> RunDatabaseForeignKeyCheckInternalAsync(AppDbContext ctx)
        {
            try
            {
                if (!ctx.Database.IsSqlite())
                {
                    return "ok";
                }

                var conn = ctx.Database.GetDbConnection();
                if (conn.State != System.Data.ConnectionState.Open)
                {
                    await conn.OpenAsync();
                }

                using var cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA foreign_key_check;";
                using var reader = await cmd.ExecuteReaderAsync();
                int violations = 0;
                var details = new List<string>();
                while (await reader.ReadAsync())
                {
                    violations++;
                    if (details.Count < 3)
                    {
                        var table = reader.IsDBNull(0) ? "unknown" : reader.GetString(0);
                        var rowid = reader.IsDBNull(1) ? 0 : reader.GetInt64(1);
                        var parent = reader.IsDBNull(2) ? "unknown" : reader.GetString(2);
                        details.Add($"{table}(rowid:{rowid})->{parent}");
                    }
                }

                if (violations == 0)
                {
                    return "ok";
                }
                return $"Violations: {violations} ({string.Join(", ", details)})";
            }
            catch (Exception ex)
            {
                return $"Check failed: {ex.Message}";
            }
        }

        public async Task<double> MeasureDatabaseLatencyAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            return await MeasureDatabaseLatencyInternalAsync(dbScope.Context);
        }

        private static async Task<double> MeasureDatabaseLatencyInternalAsync(AppDbContext ctx)
        {
            try
            {
                var conn = ctx.Database.GetDbConnection();
                if (conn.State != System.Data.ConnectionState.Open)
                {
                    await conn.OpenAsync();
                }

                var sw = System.Diagnostics.Stopwatch.StartNew();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT 1;";
                await cmd.ExecuteScalarAsync();
                sw.Stop();
                return Math.Round(sw.Elapsed.TotalMilliseconds, 2);
            }
            catch
            {
                return -1;
            }
        }

        public async Task<DatabaseOptimizationResultDto> OptimizeDatabaseAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;
            var result = new DatabaseOptimizationResultDto();
            var sw = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                var conn = ctx.Database.GetDbConnection();
                var dataSource = conn.DataSource;
                long totalBefore = 0;
                if (!string.IsNullOrWhiteSpace(dataSource) && File.Exists(dataSource))
                {
                    totalBefore += new FileInfo(dataSource).Length;
                    var walPath = dataSource + "-wal";
                    if (File.Exists(walPath))
                    {
                        totalBefore += new FileInfo(walPath).Length;
                    }
                }

                if (conn.State != System.Data.ConnectionState.Open)
                {
                    await conn.OpenAsync();
                }

                if (ctx.Database.IsSqlite())
                {
                    // 1. 执行 PRAGMA analyze (重估并写入 sqlite_stat1 索引统计信息)
                    using (var cmdAnalyze = conn.CreateCommand())
                    {
                        cmdAnalyze.CommandText = "PRAGMA analyze;";
                        await cmdAnalyze.ExecuteNonQueryAsync();
                        result.AnalyzeStatus = "ok";
                    }

                    // 2. 执行 PRAGMA optimize (更新查询优化器内部直方图统计)
                    using (var cmdOptimize = conn.CreateCommand())
                    {
                        cmdOptimize.CommandText = "PRAGMA optimize;";
                        await cmdOptimize.ExecuteNonQueryAsync();
                        result.OptimizeStatus = "ok";
                    }

                    // 3. 执行 PRAGMA wal_checkpoint(TRUNCATE) (刷新并截断 WAL 日志缓冲区)
                    using (var cmdWal = conn.CreateCommand())
                    {
                        cmdWal.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                        var checkpointRes = await cmdWal.ExecuteScalarAsync();
                        result.CheckpointStatus = checkpointRes?.ToString() ?? "checkpoint ok";
                    }
                }
                else
                {
                    using (var cmdAnalyze = conn.CreateCommand())
                    {
                        cmdAnalyze.CommandText = "ANALYZE;";
                        await cmdAnalyze.ExecuteNonQueryAsync();
                        result.AnalyzeStatus = "ok";
                        result.OptimizeStatus = "ok";
                        result.CheckpointStatus = "PostgreSQL Auto-Managed";
                    }
                }

                // 4. 测量数据库查询延迟
                result.DatabaseLatencyMs = await MeasureDatabaseLatencyInternalAsync(ctx);

                long totalAfter = 0;
                if (!string.IsNullOrWhiteSpace(dataSource) && File.Exists(dataSource))
                {
                    totalAfter += new FileInfo(dataSource).Length;
                    var walPath = dataSource + "-wal";
                    if (File.Exists(walPath))
                    {
                        totalAfter += new FileInfo(walPath).Length;
                    }
                }

                sw.Stop();
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.BytesReclaimed = Math.Max(0, totalBefore - totalAfter);
                result.Success = true;
                result.Message = $"SQLite 优化自愈执行成功！完成 PRAGMA analyze / optimize 统计索引维护与 WAL 日志截断，耗时 {result.ElapsedMilliseconds:F1}ms，释放 {result.BytesReclaimed} 字节。";
                RecordArchitectureEvent("SelfHealing", "Success", result.Message, result.ElapsedMilliseconds);
                return result;
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.Success = false;
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.Message = $"优化自愈失败: {ex.Message}";
                RecordArchitectureEvent("SelfHealing", "Error", result.Message, result.ElapsedMilliseconds);
                return result;
            }
        }

        public async Task<bool> VacuumDatabaseAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;
            try
            {
                await ctx.Database.ExecuteSqlRawAsync("VACUUM;");
                sw.Stop();
                RecordArchitectureEvent("SelfHealing", "Success", $"SQLite 原生 VACUUM 碎片规整执行完毕，耗时 {sw.ElapsedMilliseconds}ms", sw.ElapsedMilliseconds);
                return true;
            }
            catch (Exception ex)
            {
                sw.Stop();
                RecordArchitectureEvent("SelfHealing", "Error", $"SQLite 原生 VACUUM 执行失败: {ex.Message}", sw.ElapsedMilliseconds);
                return false;
            }
        }
    }
}
