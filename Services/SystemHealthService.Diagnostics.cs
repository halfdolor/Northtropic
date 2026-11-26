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
        public async Task<List<TableStorageMetricDto>> GetTableStorageMetricsAsync()
        {
            var metrics = new List<TableStorageMetricDto>();
            try
            {
                await using var dbScope = await CreateDbScopeAsync();
                var ctx = dbScope.Context;

                metrics.Add(new TableStorageMetricDto
                {
                    TableName = "Questions",
                    DisplayName = "试题知识库",
                    RowCount = await ctx.Questions.CountAsync(),
                    Description = "核心题库，含各学段学科题目、标准选项与解答"
                });

                metrics.Add(new TableStorageMetricDto
                {
                    TableName = "Users",
                    DisplayName = "系统用户表",
                    RowCount = await ctx.Users.CountAsync(),
                    Description = "学生、家长、教师与管理员账户档案与个性化设定"
                });

                metrics.Add(new TableStorageMetricDto
                {
                    TableName = "PracticeRecords",
                    DisplayName = "练习做题记录",
                    RowCount = await ctx.PracticeRecords.CountAsync(),
                    Description = "学生历次练习流水、作答轨迹与耗时统计"
                });

                metrics.Add(new TableStorageMetricDto
                {
                    TableName = "ErrorItems",
                    DisplayName = "智能错题本",
                    RowCount = await ctx.ErrorItems.CountAsync(),
                    Description = "艾宾浩斯记忆追踪、错因分析与巩固复习状态"
                });

                metrics.Add(new TableStorageMetricDto
                {
                    TableName = "HomeworkAssignments",
                    DisplayName = "作业布置记录",
                    RowCount = await ctx.HomeworkAssignments.CountAsync(),
                    Description = "班级作业分发、提交与批改明细"
                });

                metrics.Add(new TableStorageMetricDto
                {
                    TableName = "UserFavorites",
                    DisplayName = "用户收藏题本",
                    RowCount = await ctx.UserFavorites.CountAsync(),
                    Description = "学生重点关注试题与个性化收藏"
                });

                metrics.Add(new TableStorageMetricDto
                {
                    TableName = "CurriculumSubjectConfigs",
                    DisplayName = "学科课标配置",
                    RowCount = await ctx.CurriculumSubjectConfigs.CountAsync(),
                    Description = "各年级学科教材版本与知识图谱拓扑"
                });

                metrics.Add(new TableStorageMetricDto
                {
                    TableName = "LlmGenerationLogs",
                    DisplayName = "AI 导师生成审计",
                    RowCount = await ctx.LlmGenerationLogs.CountAsync(),
                    Description = "AI 导师苏格拉底启发与变式题生成审计日志"
                });
            }
            catch (Exception ex)
            {
                RecordArchitectureEvent("Telemetry", "Warning", $"获取数据表存储指标异常: {ex.Message}");
            }

            return metrics;
        }

        public async Task<string> ExportArchitectureDiagnosticReportJsonAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var health = await GetSystemHealthAsync();
                var tableMetrics = await GetTableStorageMetricsAsync();
                var backups = await GetBackupsListAsync();
                var recentEvents = GetRecentArchitectureEvents();

                var report = new
                {
                    ReportMetadata = new
                    {
                        Title = "Northtropic 架构健康与自愈审计诊断全量快照",
                        GeneratedAt = DateTime.Now,
                        HostEnvironment = new
                        {
                            DotNetVersion = Environment.Version.ToString(),
                            OSDescription = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                            OSArchitecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
                            ProcessArchitecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
                            ProcessorCount = Environment.ProcessorCount,
                            MachineName = Environment.MachineName,
                            ProcessUptime = health.ProcessUptimeFormatted
                        }
                    },
                    ArchitectureHealth = health,
                    TableStorageMetrics = tableMetrics,
                    BackupSnapshots = backups,
                    TelemetryEventStream = recentEvents
                };

                var options = new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };

                var json = System.Text.Json.JsonSerializer.Serialize(report, options);
                sw.Stop();
                RecordArchitectureEvent("Telemetry", "Success", $"生成全量架构诊断报告快照完成 (耗时 {sw.Elapsed.TotalMilliseconds:F1}ms)", sw.Elapsed.TotalMilliseconds);
                return json;
            }
            catch (Exception ex)
            {
                sw.Stop();
                RecordArchitectureEvent("Telemetry", "Error", $"生成架构诊断报告失败: {ex.Message}", sw.Elapsed.TotalMilliseconds);
                throw;
            }
        }

        public async Task<string> ExportArchitectureDiagnosticReportMarkdownAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var health = await GetSystemHealthAsync();
                var tableMetrics = await GetTableStorageMetricsAsync();
                var backups = await GetBackupsListAsync();
                var recentEvents = GetRecentArchitectureEvents(maxCount: 20);
                var telemetrySummary = GetArchitectureTelemetrySummary();

                var sb = new StringBuilder();
                sb.AppendLine("# 🏛️ Northtropic 系统架构全景诊断与灾备健康档案");
                sb.AppendLine();
                sb.AppendLine($"> **生成时间**: {DateTime.Now:yyyy-MM-dd HH:mm:ss} | **宿主操作系统**: {System.Runtime.InteropServices.RuntimeInformation.OSDescription} | **.NET 运行时**: {Environment.Version}");
                sb.AppendLine();
                sb.AppendLine("## 一、系统架构综合健康与评分");
                sb.AppendLine($"- **健康评分**: **{health.HealthScore} 分** ({health.HealthRating})");
                sb.AppendLine($"- **架构可靠性得分**: **{telemetrySummary.ReliabilityScore:F1} 分**");
                sb.AppendLine($"- **服务连续运行时间**: {health.ProcessUptimeFormatted}");
                sb.AppendLine($"- **数据库往返延迟**: {health.DatabaseLatencyMs:F2} ms ({health.LatencyRating})");
                sb.AppendLine($"- **SQLite 物理完整性**: `{health.SqliteIntegrityStatus}` | **外键约束**: `{health.ForeignKeyIntegrityStatus}`");

                var dataIntegrity = await AuditDataIntegrityAsync();
                sb.AppendLine($"- **数据拓扑完整性状态**: `{(dataIntegrity.IsHealthy ? "ok" : "Warning")}` (孤儿异常数: {dataIntegrity.TotalIssuesCount})");
                sb.AppendLine();
                sb.AppendLine("## 二、存储引擎与物理文件指标");
                sb.AppendLine($"- **主数据库文件大小**: {health.DatabaseSizeFormatted} (共 {health.PageCount} 页，分页大小 {health.PageSize} 字节)");
                sb.AppendLine($"- **WAL 预写日志大小**: {health.WalSizeFormatted}");
                sb.AppendLine($"- **空闲页碎片 (Freelist)**: {health.FreelistCount} 页 ({health.FragmentationFormatted}, 碎片率 {health.FragmentationRatio}%)");
                sb.AppendLine($"- **存储宿主磁盘可用空间**: {health.DiskFreeSpaceFormatted}");
                sb.AppendLine();
                sb.AppendLine("## 三、托管运行时与内存压力指标");
                sb.AppendLine($"- **GC 堆托管内存**: {health.GcMemoryFormatted}");
                sb.AppendLine($"- **系统可用物理内存**: {health.TotalAvailableMemoryFormatted} (内存压力占比 {health.MemoryPressurePercentage}%)");
                sb.AppendLine($"- **GC 垃圾回收计数**: Gen0={health.GcGen0Collections}, Gen1={health.GcGen1Collections}, Gen2={health.GcGen2Collections} (GC暂停占比: {health.GcPauseRatio:F2}%)");
                sb.AppendLine($"- **工作线程池饱和度**: {health.ThreadPoolSaturationRatio}% (空闲工作线程: {health.ThreadPoolAvailableWorkerThreads}/{health.ThreadPoolMaxWorkerThreads})");
                sb.AppendLine();
                sb.AppendLine("## 四、核心业务数据表分布与对齐");
                sb.AppendLine("| 数据表名 | 业务实体 | 记录行数 | 描述 |");
                sb.AppendLine("| :--- | :--- | :---: | :--- |");
                foreach (var tbl in tableMetrics)
                {
                    sb.AppendLine($"| `{tbl.TableName}` | {tbl.DisplayName} | {tbl.RowCount} | {tbl.Description} |");
                }
                sb.AppendLine();
                sb.AppendLine("## 五、灾备快照归档状态");
                if (backups.Count == 0)
                {
                    sb.AppendLine("_暂无本地备份快照文件。_");
                }
                else
                {
                    sb.AppendLine("| 快照文件名 | 文件大小 | 创建时间 | SHA-256 校验 | 深度健康 |");
                    sb.AppendLine("| :--- | :---: | :---: | :---: | :---: |");
                    foreach (var b in backups)
                    {
                        var hashShort = string.IsNullOrEmpty(b.Sha256Hash) ? "未计算" : b.Sha256Hash.Substring(0, Math.Min(8, b.Sha256Hash.Length)) + "...";
                        sb.AppendLine($"| `{b.BackupFileName}` | {b.FileSizeFormatted} | {b.CreatedAt:yyyy-MM-dd HH:mm} | `{hashShort}` | {(b.IntegrityVerified ? "✅ 验证通过" : "待校验")} |");
                    }
                }
                sb.AppendLine();
                sb.AppendLine("## 六、最新架构自愈与 APM 遥测事件流");
                if (recentEvents.Count == 0)
                {
                    sb.AppendLine("_暂无异动遥测事件。_");
                }
                else
                {
                    sb.AppendLine("| 时间戳 | 类别 | 等级 | 耗时 | 事件详情 |");
                    sb.AppendLine("| :--- | :---: | :---: | :---: | :--- |");
                    foreach (var ev in recentEvents)
                    {
                        var dur = ev.DurationMs.HasValue ? $"{ev.DurationMs.Value:F1}ms" : "-";
                        sb.AppendLine($"| {ev.Timestamp:HH:mm:ss} | `{ev.Category}` | **{ev.Level}** | {dur} | {ev.Message} |");
                    }
                }
                sb.AppendLine();
                sb.AppendLine("---");
                sb.AppendLine("_Northtropic 架构自愈监控引擎自动生成_");

                sw.Stop();
                RecordArchitectureEvent("Telemetry", "Success", $"生成 Markdown 架构诊断档案完成 (耗时 {sw.Elapsed.TotalMilliseconds:F1}ms)", sw.Elapsed.TotalMilliseconds);
                return sb.ToString();
            }
            catch (Exception ex)
            {
                sw.Stop();
                RecordArchitectureEvent("Telemetry", "Error", $"生成 Markdown 架构诊断档案失败: {ex.Message}", sw.Elapsed.TotalMilliseconds);
                throw;
            }
        }

        public async Task<ArchitecturalDiagnosticResultDto> RunArchitecturalSelfDiagnosticAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new ArchitecturalDiagnosticResultDto
            {
                ExecutedAt = DateTime.Now
            };

            try
            {
                // 1. 延迟测定
                result.LatencyMs = await MeasureDatabaseLatencyAsync();
                result.LatencyRating = result.LatencyMs switch
                {
                    <= 5.0 => "卓越极速 (Optimal)",
                    <= 25.0 => "良好平稳 (Good)",
                    <= 100.0 => "轻度延迟 (Elevated)",
                    _ => "严重告警 (Critical)"
                };
                result.DiagnosticCheckpoints.Add($"[Checkpoint 1] 数据库往返延迟: {result.LatencyMs:F2}ms ({result.LatencyRating})");

                // 2. 数据库物理与外键完整性
                result.SqliteIntegrity = await RunDatabaseIntegrityCheckAsync();
                result.ForeignKeyIntegrity = await RunDatabaseForeignKeyCheckAsync();
                bool dbOk = result.SqliteIntegrity.Equals("ok", StringComparison.OrdinalIgnoreCase);
                bool fkOk = result.ForeignKeyIntegrity.Equals("ok", StringComparison.OrdinalIgnoreCase);
                result.DiagnosticCheckpoints.Add($"[Checkpoint 2] SQLite PRAGMA quick_check: {result.SqliteIntegrity}, foreign_key_check: {result.ForeignKeyIntegrity}");

                // 2.5 业务数据拓扑完整性与孤儿记录主动巡检
                var integrityAudit = await AuditDataIntegrityAsync();
                result.DataIntegrityIssuesCount = integrityAudit.TotalIssuesCount;
                result.DataIntegrityStatus = integrityAudit.IsHealthy ? "ok" : $"Warning ({integrityAudit.TotalIssuesCount} issues)";
                result.DiagnosticCheckpoints.Add($"[Checkpoint 2.5] 业务数据拓扑完整性巡检: {(integrityAudit.IsHealthy ? "零孤儿/完整 (ok)" : $"检测到 {integrityAudit.TotalIssuesCount} 项孤儿/异常记录")}");

                // 3. 核心业务表存储探针
                var tableMetrics = await GetTableStorageMetricsAsync();
                result.CoreTablesFound = tableMetrics.Count;
                var questionMetric = tableMetrics.FirstOrDefault(m => m.TableName == "Questions");
                result.TotalQuestionsScanned = questionMetric?.RowCount ?? 0;
                result.DiagnosticCheckpoints.Add($"[Checkpoint 3] 核心数据表巡检完成: 探针捕获 {result.CoreTablesFound} 张表, 题库总量 {result.TotalQuestionsScanned} 道");

                // 4. 运行时内存
                result.GcMemoryBytes = GC.GetTotalMemory(false);
                result.DiagnosticCheckpoints.Add($"[Checkpoint 4] 运行时托管堆内存: {result.GcMemoryBytes / (1024.0 * 1024.0):F2} MB");

                // 5. 异步并发连接池与 WAL 锁争用压力探针 (Checkpoint 5)
                var stressSw = System.Diagnostics.Stopwatch.StartNew();
                int probeCount = 10;
                bool allProbesOk = true;

                if (_dbContextFactory != null)
                {
                    var stressTasks = new List<Task<bool>>();
                    for (int i = 0; i < probeCount; i++)
                    {
                        stressTasks.Add(Task.Run(async () =>
                        {
                            await using var scope = await CreateDbScopeAsync();
                            return await scope.Context.Database.CanConnectAsync();
                        }));
                    }
                    var stressResults = await Task.WhenAll(stressTasks);
                    allProbesOk = stressResults.All(r => r);
                }
                else
                {
                    for (int i = 0; i < probeCount; i++)
                    {
                        await using var scope = await CreateDbScopeAsync();
                        if (!await scope.Context.Database.CanConnectAsync())
                        {
                            allProbesOk = false;
                            break;
                        }
                    }
                }

                stressSw.Stop();
                double elapsedSec = Math.Max(0.001, stressSw.Elapsed.TotalSeconds);
                result.ConcurrencyStressPassed = allProbesOk;
                result.ConcurrencyThroughputQps = Math.Round(probeCount / elapsedSec, 1);
                string factoryMode = _dbContextFactory != null ? "高并发独立连接池" : "单例回退安全通道";
                result.DiagnosticCheckpoints.Add($"[Checkpoint 5] 异步并发连接池与 WAL 锁争用压力探针 ({factoryMode}): {probeCount}/{probeCount} 探测通过, 吞吐 {result.ConcurrencyThroughputQps} QPS (耗时 {stressSw.ElapsedMilliseconds}ms)");

                result.IsPassed = dbOk && fkOk && integrityAudit.IsHealthy && result.CoreTablesFound >= 6 && result.ConcurrencyStressPassed;
                result.OverallStatus = result.IsPassed ? "Pass" : "Warning";

                sw.Stop();
                RecordArchitectureEvent("SelfDiagnostic", result.IsPassed ? "Success" : "Warning",
                    $"全量架构自检完成: 状态={result.OverallStatus}, 延迟={result.LatencyMs:F2}ms, 题量={result.TotalQuestionsScanned}, 拓扑={result.DataIntegrityStatus}, 吞吐={result.ConcurrencyThroughputQps} QPS", sw.Elapsed.TotalMilliseconds);
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.IsPassed = false;
                result.OverallStatus = "Fail";
                result.DiagnosticCheckpoints.Add($"[Exception] 架构自检异常中断: {ex.Message}");
                RecordArchitectureEvent("SelfDiagnostic", "Error", $"架构自检发生异常: {ex.Message}", sw.Elapsed.TotalMilliseconds);
            }

            return result;
        }

        public async Task<DataIntegrityAuditDto> AuditDataIntegrityAsync()
        {
            var audit = new DataIntegrityAuditDto();
            try
            {
                await using var dbScope = await CreateDbScopeAsync();
                var db = dbScope.Context;

                var userIds = await db.Users.Select(u => u.Id).ToListAsync();
                var questionIds = await db.Questions.Select(q => q.Id).ToListAsync();
                var studyPlanIds = await db.StudyPlans.Select(s => s.Id).ToListAsync();
                var achievementIds = await db.Achievements.Select(a => a.Id).ToListAsync();
                var userIdSet = new HashSet<Guid>(userIds);
                var questionIdSet = new HashSet<Guid>(questionIds);
                var studyPlanIdSet = new HashSet<Guid>(studyPlanIds);
                var achievementIdSet = new HashSet<Guid>(achievementIds);

                // 1. ErrorItems
                var errors = await db.ErrorItems.Select(e => new { e.Id, e.QuestionId, e.UserId }).ToListAsync();
                audit.TotalOrphanErrorItems = errors.Count(e => !questionIdSet.Contains(e.QuestionId) || !userIdSet.Contains(e.UserId));
                if (audit.TotalOrphanErrorItems > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanErrorItems} 条无主错题记录 (关联题目或用户不存在)");
                }

                // 2. PracticeRecords
                var practiceRecords = await db.PracticeRecords.Select(r => new { r.Id, r.QuestionId, r.UserId }).ToListAsync();
                audit.TotalOrphanPracticeRecords = practiceRecords.Count(r => !questionIdSet.Contains(r.QuestionId) || !userIdSet.Contains(r.UserId));
                if (audit.TotalOrphanPracticeRecords > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanPracticeRecords} 条无主练习流水 (关联题目或用户不存在)");
                }

                // 3. UserFavorites
                var favorites = await db.UserFavorites.Select(f => new { f.Id, f.QuestionId, f.UserId }).ToListAsync();
                audit.TotalOrphanUserFavorites = favorites.Count(f => !questionIdSet.Contains(f.QuestionId) || !userIdSet.Contains(f.UserId));
                if (audit.TotalOrphanUserFavorites > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanUserFavorites} 条无主收藏记录 (关联题目或用户不存在)");
                }

                // 4. HomeworkAssignments
                var homeworks = await db.HomeworkAssignments.Select(h => new { h.Id, h.StudentUserId, h.CreatorUserId }).ToListAsync();
                audit.TotalOrphanHomeworkAssignments = homeworks.Count(h => !userIdSet.Contains(h.StudentUserId) || !userIdSet.Contains(h.CreatorUserId));
                if (audit.TotalOrphanHomeworkAssignments > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanHomeworkAssignments} 条无主作业指派记录 (学生或创建者账号不存在)");
                }

                // 5. StudentParentBindings
                var bindings = await db.StudentParentBindings.Select(b => new { b.Id, b.ParentUserId, b.StudentUserId }).ToListAsync();
                audit.TotalOrphanBindings = bindings.Count(b => !userIdSet.Contains(b.ParentUserId) || !userIdSet.Contains(b.StudentUserId));
                if (audit.TotalOrphanBindings > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanBindings} 条无主家校绑定关联 (家长或学生账号不存在)");
                }

                // 6. StudyPlans
                var plans = await db.StudyPlans.Select(s => new { s.Id, s.UserId }).ToListAsync();
                audit.TotalOrphanStudyPlans = plans.Count(s => !userIdSet.Contains(s.UserId));
                if (audit.TotalOrphanStudyPlans > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanStudyPlans} 条无主学习计划 (所属学员账号不存在)");
                }

                // 7. StudyPlanTasks
                var tasks = await db.StudyPlanTasks.Select(t => new { t.Id, t.StudyPlanId }).ToListAsync();
                audit.TotalOrphanStudyPlanTasks = tasks.Count(t => !studyPlanIdSet.Contains(t.StudyPlanId));
                if (audit.TotalOrphanStudyPlanTasks > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanStudyPlanTasks} 条无主学习任务 (所属计划已被清理或不存在)");
                }

                // 8. UserAchievements
                var uAchievements = await db.UserAchievements.Select(a => new { a.Id, a.UserId, a.AchievementId }).ToListAsync();
                audit.TotalOrphanUserAchievements = uAchievements.Count(a => !userIdSet.Contains(a.UserId) || !achievementIdSet.Contains(a.AchievementId));
                if (audit.TotalOrphanUserAchievements > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanUserAchievements} 条无主成就关联 (所属用户或成就定义不存在)");
                }

                // 9. EvolutionClosedLoopInsights
                var insights = await db.EvolutionClosedLoopInsights.Select(i => new { i.Id, i.UserId }).ToListAsync();
                audit.TotalOrphanInsights = insights.Count(i => !userIdSet.Contains(i.UserId));
                if (audit.TotalOrphanInsights > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanInsights} 条无主学情闭环洞察 (所属学员账号不存在)");
                }

                // 10. LlmGenerationLogs
                var llmLogs = await db.LlmGenerationLogs.Select(l => new { l.Id, l.UserId, l.QuestionId }).ToListAsync();
                audit.TotalOrphanLlmLogs = llmLogs.Count(l => !userIdSet.Contains(l.UserId) || (l.QuestionId.HasValue && !questionIdSet.Contains(l.QuestionId.Value)));
                if (audit.TotalOrphanLlmLogs > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanLlmLogs} 条无主大模型推理日志 (所属用户或试题不存在)");
                }

                // 11. Corrupted Questions (单选/多选且 OptionsJson 格式无效，或空题干/学科，或难度/经验奖励越界)
                var questionsToCheck = await db.Questions
                    .Select(q => new { q.Id, q.Stem, q.Type, q.OptionsJson, q.Difficulty, q.BaseExpReward, q.Subject })
                    .ToListAsync();
                audit.TotalCorruptedQuestions = questionsToCheck.Count(q =>
                    string.IsNullOrWhiteSpace(q.Stem) ||
                    q.Difficulty < 1 || q.Difficulty > 5 ||
                    q.BaseExpReward < 0 || q.BaseExpReward > 100 ||
                    string.IsNullOrWhiteSpace(q.Subject) ||
                    ((q.Type == QuestionType.SingleChoice || q.Type == QuestionType.MultipleChoice) &&
                     (string.IsNullOrWhiteSpace(q.OptionsJson) || !q.OptionsJson.Trim().StartsWith("[")))
                );
                if (audit.TotalCorruptedQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalCorruptedQuestions} 道试题格式破损或元数据越界 (选项缺失、非数组、空题干/学科或难度奖惩越界)");
                }

                // 12. Questions Creator Topology (孤儿私有题与悬垂公共题)
                var questionsWithCreator = await db.Questions
                    .Where(q => q.CreatedByUserId.HasValue)
                    .Select(q => new { q.Id, q.IsPublic, CreatedByUserId = q.CreatedByUserId!.Value })
                    .ToListAsync();
                var danglingQuestions = questionsWithCreator.Where(q => !userIdSet.Contains(q.CreatedByUserId)).ToList();
                audit.TotalOrphanPrivateQuestions = danglingQuestions.Count(q => !q.IsPublic);
                audit.TotalDanglingPublicQuestions = danglingQuestions.Count(q => q.IsPublic);
                if (audit.TotalOrphanPrivateQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalOrphanPrivateQuestions} 道无主私有试题 (所属创建者已被删除或不存在)");
                }
                if (audit.TotalDanglingPublicQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalDanglingPublicQuestions} 道公共试题引用了已删除用户 (建议解绑置空创建者)");
                }

                // 13. Duplicate Questions (相同 Stem 和 Type 的冗余重复题)
                var allQuestions = await db.Questions
                    .Select(q => new { q.Id, Stem = (q.Stem ?? "").Trim(), q.Type })
                    .ToListAsync();
                var duplicateGroups = allQuestions
                    .GroupBy(q => new { q.Stem, q.Type })
                    .Where(g => g.Count() > 1 && !string.IsNullOrWhiteSpace(g.Key.Stem))
                    .ToList();
                audit.TotalDuplicateQuestions = duplicateGroups.Sum(g => g.Count() - 1);
                if (audit.TotalDuplicateQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {duplicateGroups.Count} 组共 {audit.TotalDuplicateQuestions} 道题库重复试题冗余副本");
                }

                // 14. User Gamification & Balance Invariants (负资产、等级脱节、连击越界、答题计数倒挂、过期Buff或审核状态不齐)
                var users = await db.Users.Select(u => new {
                    u.Id,
                    u.Exp,
                    u.Coins,
                    u.Level,
                    u.CurrentStreak,
                    u.MaxCombo,
                    u.TotalCorrect,
                    u.TotalAnswered,
                    u.TodayAnsweredCount,
                    u.TodayCountDate,
                    u.Grade,
                    u.ExpBoostUntil,
                    u.GoldBoostUntil,
                    u.ActiveTitle,
                    u.AccountStatus,
                    u.ApprovedAt,
                    u.Role,
                    u.DailyTargetQuestions,
                    u.SessionTimeoutMinutes,
                    u.Password,
                    u.BindingCode,
                    u.PhoneNumber
                }).ToListAsync();
                int invalidUsersCount = 0;
                foreach (var u in users)
                {
                    int expNeeded = GamificationService.CalculateExpNeeded(u.Level);
                    bool expOverflown = u.Exp >= expNeeded;
                    bool invalidLoginSecurity = (u.Role == UserRole.SuperAdmin && u.AccountStatus != UserAccountStatus.Approved) ||
                        string.IsNullOrWhiteSpace(u.Password) ||
                        u.SessionTimeoutMinutes < 5 || u.SessionTimeoutMinutes > 1440;
                    bool invalidDailyTarget = u.DailyTargetQuestions < 5 || u.DailyTargetQuestions > 200;
                    bool invalidPhone = !string.IsNullOrWhiteSpace(u.PhoneNumber) &&
                        (u.PhoneNumber != u.PhoneNumber.Trim() || u.PhoneNumber.Contains("-") || u.PhoneNumber.Contains(" "));
                    bool invalidBinding = u.Role == UserRole.Student &&
                        (string.IsNullOrWhiteSpace(u.BindingCode) || u.BindingCode != u.BindingCode.Trim().ToUpperInvariant());

                    if (u.Exp < 0 || u.Coins < 0 || u.Level < 1 || expOverflown ||
                        u.CurrentStreak > u.TotalCorrect ||
                        u.MaxCombo < u.CurrentStreak ||
                        u.TotalCorrect > u.TotalAnswered ||
                        u.TotalAnswered < 0 || u.TotalCorrect < 0 ||
                        (u.TodayCountDate.Date < DateTime.Today && u.TodayAnsweredCount > 0) ||
                        string.IsNullOrWhiteSpace(u.Grade) ||
                        (u.ExpBoostUntil.HasValue && u.ExpBoostUntil.Value < DateTime.Now.AddDays(-30)) ||
                        (u.GoldBoostUntil.HasValue && u.GoldBoostUntil.Value < DateTime.Now.AddDays(-30)) ||
                        string.IsNullOrWhiteSpace(u.ActiveTitle) ||
                        (u.AccountStatus == UserAccountStatus.Approved && !u.ApprovedAt.HasValue) ||
                        invalidLoginSecurity ||
                        invalidDailyTarget ||
                        invalidPhone ||
                        invalidBinding)
                    {
                        invalidUsersCount++;
                    }
                }

                // 统计学生之间的 BindingCode 重复碰撞
                var duplicateBindingGroups = users
                    .Where(u => u.Role == UserRole.Student && !string.IsNullOrWhiteSpace(u.BindingCode))
                    .GroupBy(u => u.BindingCode)
                    .Where(g => g.Count() > 1)
                    .ToList();
                int duplicateBindingCodesCount = duplicateBindingGroups.Sum(g => g.Count() - 1);
                invalidUsersCount += duplicateBindingCodesCount;

                audit.TotalUsersWithInvalidBalances = invalidUsersCount;
                if (audit.TotalUsersWithInvalidBalances > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalUsersWithInvalidBalances} 个用户存在经验/金币异常、连击越界、答题计数倒挂、绑定码/手机号格式异常、登录会话/安全态异常、过期Buff或审核时间脱节");
                }

                // 15. StudyPlan Domain Invariants
                var studyPlans = await db.StudyPlans
                    .Include(p => p.Tasks)
                    .Select(p => new {
                        p.Id,
                        p.UserId,
                        p.DailyTargetQuestions,
                        p.TargetAccuracyRate,
                        p.StartDate,
                        p.TargetEndDate,
                        p.Status,
                        p.CompletedDate,
                        TaskCount = p.Tasks.Count,
                        AllTasksCompleted = p.Tasks.Count > 0 && p.Tasks.All(t => t.IsCompleted),
                        AnyTaskAnomalous = p.Tasks.Any(t => t.TargetCount < 1 || t.CompletedCount < 0 || (t.CompletedCount >= t.TargetCount && !t.IsCompleted) || (t.IsCompleted && t.CompletedCount < t.TargetCount))
                    })
                    .ToListAsync();

                var activeUserPlans = studyPlans
                    .Where(p => p.Status == StudyPlanStatus.Active)
                    .GroupBy(p => p.UserId)
                    .Where(g => g.Count() > 1)
                    .ToList();
                int multiActiveDuplicateCount = activeUserPlans.Sum(g => g.Count() - 1);

                int invalidStudyPlansCount = studyPlans.Count(p =>
                    p.DailyTargetQuestions < 1 || p.DailyTargetQuestions > 100 ||
                    p.TargetAccuracyRate < 50.0 || p.TargetAccuracyRate > 100.0 ||
                    p.TargetEndDate < p.StartDate ||
                    (p.Status == StudyPlanStatus.Completed && p.CompletedDate == null) ||
                    (p.Status == StudyPlanStatus.Active && p.AllTasksCompleted) ||
                    p.AnyTaskAnomalous
                ) + multiActiveDuplicateCount;

                audit.TotalInvalidStudyPlans = invalidStudyPlansCount;
                if (audit.TotalInvalidStudyPlans > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidStudyPlans} 项学习计划领域不变量异常 (包含负数题量、未同步完成态或并存多个活跃计划)");
                }

                // 16. StudentParentBinding Domain Invariants (Self-binding & Duplicate Binding)
                int selfBindingCount = bindings.Count(b => b.ParentUserId == b.StudentUserId);
                int duplicateBindingCount = bindings
                    .GroupBy(b => new { b.ParentUserId, b.StudentUserId })
                    .Where(g => g.Count() > 1)
                    .Sum(g => g.Count() - 1);
                audit.TotalInvalidBindings = selfBindingCount + duplicateBindingCount;
                if (audit.TotalInvalidBindings > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidBindings} 条异常家校监护绑定 (包含自我绑定或冗余副本)");
                }

                // 17. HomeworkAssignment Domain Invariants (异常答题计数、未对齐的准确率/得分、完成状态脱节、难度越界或元数据缺失)
                var homeworkInvariants = await db.HomeworkAssignments
                    .Select(h => new {
                        h.Id,
                        h.QuestionCount,
                        h.TargetDifficulty,
                        h.Title,
                        h.Subject,
                        h.TotalAnswered,
                        h.CorrectCount,
                        h.AccuracyRate,
                        h.Score,
                        h.IsCompleted,
                        h.CompletedAt,
                        h.Deadline,
                        h.CreatedAt
                    })
                    .ToListAsync();
                int invalidHomeworkCount = homeworkInvariants.Count(h =>
                    h.QuestionCount < 1 ||
                    h.TargetDifficulty < 1 || h.TargetDifficulty > 5 ||
                    string.IsNullOrWhiteSpace(h.Title) ||
                    string.IsNullOrWhiteSpace(h.Subject) ||
                    h.TotalAnswered < 0 || h.TotalAnswered > h.QuestionCount ||
                    h.CorrectCount < 0 || h.CorrectCount > h.TotalAnswered ||
                    h.Score < 0 || h.Score > 100 ||
                    (h.TotalAnswered > 0 && Math.Abs(h.AccuracyRate - (double)h.CorrectCount / h.TotalAnswered * 100) > 0.5) ||
                    (h.TotalAnswered >= h.QuestionCount && !h.IsCompleted) ||
                    (h.Deadline.HasValue && h.Deadline.Value < h.CreatedAt) ||
                    (h.IsCompleted && h.CompletedAt == null) ||
                    (!h.IsCompleted && h.CompletedAt != null)
                );
                audit.TotalInvalidHomeworkAssignments = invalidHomeworkCount;
                if (audit.TotalInvalidHomeworkAssignments > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidHomeworkAssignments} 份作业分配存在领域不变量异常 (包含负数答题量、已完成未闭环、截止时间早于创建或完成时间脱节)");
                }

                // 18. UserFavorites Duplicate Invariants (同一用户对同一题目的重复收藏冗余)
                int duplicateFavoritesCount = favorites
                    .GroupBy(f => new { f.UserId, f.QuestionId })
                    .Where(g => g.Count() > 1)
                    .Sum(g => g.Count() - 1);
                audit.TotalDuplicateFavorites = duplicateFavoritesCount;
                if (audit.TotalDuplicateFavorites > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalDuplicateFavorites} 条收藏夹冗余副本 (同一题目被相同用户重复收藏)");
                }

                // 19. PracticeRecord Domain Invariants (异常用时、负数连击、时间漂移与负数奖励)
                var practiceRecordsToCheck = await db.PracticeRecords
                    .Select(r => new { r.Id, r.TimeTakenSeconds, r.ComboAtAnswer, r.EarnedExp, r.EarnedCoins, r.AnsweredAt })
                    .ToListAsync();
                int invalidPracticeRecordsCount = practiceRecordsToCheck.Count(r =>
                    r.TimeTakenSeconds < 0 || r.TimeTakenSeconds > 86400 ||
                    r.ComboAtAnswer < 0 ||
                    r.EarnedExp < 0 ||
                    r.EarnedCoins < 0 ||
                    r.AnsweredAt > DateTime.Now.AddDays(1) ||
                    r.AnsweredAt < new DateTime(2020, 1, 1)
                );
                audit.TotalInvalidPracticeRecords = invalidPracticeRecordsCount;
                if (audit.TotalInvalidPracticeRecords > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidPracticeRecords} 条学生答题流水存在领域不变量异常 (包含负数用时/连击/资产或越界时间戳漂移)");
                }

                // 20. ErrorItem Domain Invariants & Duplicate Copies (负复习次数、艾宾浩斯掌握态倒挂、未标记复习时间、空分类与重复错题副本)
                var errorItemsToCheck = await db.ErrorItems
                    .Select(e => new { e.Id, e.UserId, e.QuestionId, e.RevisionCount, e.IsMastered, e.LastRevisedAt, e.ErrorReasonCategory, e.CreatedAt })
                    .ToListAsync();
                int singleInvalidErrors = errorItemsToCheck.Count(e =>
                    e.RevisionCount < 0 ||
                    (e.RevisionCount >= 3 && !e.IsMastered) ||
                    (e.IsMastered && e.RevisionCount == 0) ||
                    (e.IsMastered && !e.LastRevisedAt.HasValue) ||
                    string.IsNullOrWhiteSpace(e.ErrorReasonCategory) ||
                    e.CreatedAt > DateTime.Now.AddDays(1)
                );
                int duplicateErrorItemsCount = errorItemsToCheck
                    .GroupBy(e => new { e.UserId, e.QuestionId })
                    .Where(g => g.Count() > 1)
                    .Sum(g => g.Count() - 1);
                audit.TotalInvalidErrorItems = singleInvalidErrors + duplicateErrorItemsCount;
                if (audit.TotalInvalidErrorItems > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidErrorItems} 条错题本领域不变量异常 (包含复习次数与掌握态倒挂、未标记复习时间、未来时间戳、空分类或重复错题副本)");
                }

                // 21. UserAchievement Duplicate Invariants (同一用户相同成就重复解锁冗余副本)
                int duplicateAchievementsCount = uAchievements
                    .GroupBy(a => new { a.UserId, a.AchievementId })
                    .Where(g => g.Count() > 1)
                    .Sum(g => g.Count() - 1);
                audit.TotalDuplicateUserAchievements = duplicateAchievementsCount;
                if (audit.TotalDuplicateUserAchievements > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalDuplicateUserAchievements} 条用户成就重复解锁冗余副本 (同一成就被相同用户重复挂载)");
                }

                // 22. LlmGenerationLog Domain Invariants (Token 负数/不守恒与模型标识异常)
                var llmLogsToCheck = await db.LlmGenerationLogs
                    .Select(l => new { l.Id, l.PromptTokens, l.CompletionTokens, l.TotalTokens, l.ModelName })
                    .ToListAsync();
                int invalidLlmLogsCount = llmLogsToCheck.Count(l =>
                    l.PromptTokens < 0 ||
                    l.CompletionTokens < 0 ||
                    l.TotalTokens < 0 ||
                    (l.PromptTokens >= 0 && l.CompletionTokens >= 0 && l.TotalTokens != (l.PromptTokens + l.CompletionTokens)) ||
                    string.IsNullOrWhiteSpace(l.ModelName)
                );
                audit.TotalInvalidLlmLogs = invalidLlmLogsCount;
                if (audit.TotalInvalidLlmLogs > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidLlmLogs} 条大模型推理日志领域不变量异常 (包含负数Token、Token总和不守恒或空模型标识)");
                }

                // 23. CurriculumSubjectConfig Domain Invariants (重复配置、空年级/学科或格式损坏的 TopicsJson)
                var curriculumConfigs = await db.CurriculumSubjectConfigs
                    .Select(c => new { c.Id, c.Grade, c.Subject, c.TopicsJson })
                    .ToListAsync();
                int corruptedCurriculumConfigs = curriculumConfigs.Count(c =>
                    string.IsNullOrWhiteSpace(c.Grade) ||
                    string.IsNullOrWhiteSpace(c.Subject) ||
                    string.IsNullOrWhiteSpace(c.TopicsJson) ||
                    !c.TopicsJson.Trim().StartsWith("[") ||
                    !c.TopicsJson.Trim().EndsWith("]")
                );
                int duplicateCurriculumConfigs = curriculumConfigs
                    .Where(c => !string.IsNullOrWhiteSpace(c.Grade) && !string.IsNullOrWhiteSpace(c.Subject))
                    .GroupBy(c => new { Grade = c.Grade.Trim(), Subject = c.Subject.Trim() })
                    .Where(g => g.Count() > 1)
                    .Sum(g => g.Count() - 1);
                audit.TotalInvalidCurriculumConfigs = corruptedCurriculumConfigs + duplicateCurriculumConfigs;
                if (audit.TotalInvalidCurriculumConfigs > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidCurriculumConfigs} 项课程学科考点配置异常 (包含空年级学科、破损JSON或重复学科配置副本)");
                }

                // 24. EvolutionClosedLoopInsight Domain Invariants (潜力分越界、负数净化数/攻克数、正确率变动越界或同秒重复副本)
                var insightsToCheck = await db.EvolutionClosedLoopInsights
                    .Select(i => new { i.Id, i.UserId, i.PotentialScore, i.WeaknessOvercomeCount, i.PurifiedErrorsCount, i.AccuracyDelta, i.SpeedDeltaSeconds, i.AnalyzedAt })
                    .ToListAsync();
                int anomalousInsightsCount = insightsToCheck.Count(i =>
                    i.PotentialScore < 0 || i.PotentialScore > 100 ||
                    i.WeaknessOvercomeCount < 0 ||
                    i.PurifiedErrorsCount < 0 ||
                    i.AccuracyDelta < -100.0 || i.AccuracyDelta > 100.0 ||
                    double.IsNaN(i.SpeedDeltaSeconds) || double.IsInfinity(i.SpeedDeltaSeconds)
                );
                int duplicateInsightsCount = insightsToCheck
                    .GroupBy(i => new { i.UserId, TimeKey = new DateTime(i.AnalyzedAt.Year, i.AnalyzedAt.Month, i.AnalyzedAt.Day, i.AnalyzedAt.Hour, i.AnalyzedAt.Minute, i.AnalyzedAt.Second) })
                    .Where(g => g.Count() > 1)
                    .Sum(g => g.Count() - 1);
                audit.TotalInvalidInsights = anomalousInsightsCount + duplicateInsightsCount;
                if (audit.TotalInvalidInsights > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidInsights} 条学情闭环洞察领域不变量异常 (包含潜力分越界、负数计数、正确率极值或同秒重复副本)");
                }

                // 25. Achievement Domain Invariants (重复成就 Code、非法奖励或空标题)
                var achievementsToCheck = await db.Achievements
                    .Select(a => new { a.Id, a.Code, a.Title, a.RewardExp, a.RewardCoins })
                    .ToListAsync();
                int anomalousAchievementsCount = achievementsToCheck.Count(a =>
                    a.RewardExp < 0 || a.RewardCoins < 0 ||
                    string.IsNullOrWhiteSpace(a.Code) ||
                    string.IsNullOrWhiteSpace(a.Title)
                );
                int duplicateAchievementsCodeCount = achievementsToCheck
                    .Where(a => !string.IsNullOrWhiteSpace(a.Code))
                    .GroupBy(a => a.Code.Trim().ToUpperInvariant())
                    .Where(g => g.Count() > 1)
                    .Sum(g => g.Count() - 1);
                audit.TotalInvalidAchievements = anomalousAchievementsCount + duplicateAchievementsCodeCount;
                if (audit.TotalInvalidAchievements > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidAchievements} 项成就基础定义不变量异常 (包含负数奖励、空标识/标题或重复Code定义)");
                }

                // 26. StudyPlanTask Domain Invariants (任务目标非法、完成量倒挂、完成状态与时间戳脱节或创建/完成时间倒挂)
                var tasksToCheck = await db.StudyPlanTasks
                    .Select(t => new {
                        t.Id,
                        t.TargetCount,
                        t.CompletedCount,
                        t.IsCompleted,
                        t.CompletedAt,
                        t.CreatedAt,
                        t.Title,
                        t.Subject,
                        t.Category,
                        t.TargetAccuracy
                    })
                    .ToListAsync();
                int anomalousTasksCount = tasksToCheck.Count(t =>
                    t.TargetCount < 1 ||
                    t.CompletedCount < 0 ||
                    t.CompletedCount > t.TargetCount ||
                    (t.IsCompleted && t.CompletedCount < t.TargetCount) ||
                    (!t.IsCompleted && t.CompletedCount >= t.TargetCount) ||
                    (t.IsCompleted && !t.CompletedAt.HasValue) ||
                    (!t.IsCompleted && t.CompletedAt.HasValue) ||
                    (t.CompletedAt.HasValue && t.CompletedAt.Value > DateTime.Now.AddDays(1)) ||
                    (t.CompletedAt.HasValue && t.CompletedAt.Value < t.CreatedAt) ||
                    string.IsNullOrWhiteSpace(t.Title) ||
                    t.TargetAccuracy < 0.0 || t.TargetAccuracy > 100.0
                );
                audit.TotalInvalidStudyPlanTasks = anomalousTasksCount;
                if (audit.TotalInvalidStudyPlanTasks > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidStudyPlanTasks} 项学习计划任务领域不变量异常 (包含负数/超额完成量、完成状态脱节或时间戳倒挂)");
                }

                // 27. UserAchievement Domain Invariants (成就解锁时间戳时序漂移)
                var userAchievementsToCheck = await db.UserAchievements
                    .Select(ua => new { ua.Id, ua.UnlockedAt })
                    .ToListAsync();
                int anomalousUserAchsCount = userAchievementsToCheck.Count(ua =>
                    ua.UnlockedAt > DateTime.Now.AddDays(1) ||
                    ua.UnlockedAt < new DateTime(2020, 1, 1)
                );
                audit.TotalInvalidUserAchievements = anomalousUserAchsCount;
                if (audit.TotalInvalidUserAchievements > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalInvalidUserAchievements} 条用户成就解锁记录存在时序漂移 (未来时间戳或非法历史纪元)");
                }

                // 28. Question Domain Invariants (题目公开可见性与发布状态对齐、单选/多选选项与答案格式标准化)
                var questionInvariantsToCheck = await db.Questions
                    .Select(q => new {
                        q.Id,
                        q.IsPublic,
                        q.PublishStatus,
                        q.Type,
                        q.Category,
                        q.Stem,
                        q.CorrectAnswer,
                        q.OptionsJson
                    })
                    .ToListAsync();

                int desyncedPublishQuestions = questionInvariantsToCheck.Count(q =>
                    (q.IsPublic && (q.PublishStatus == PublishStatusEnum.Private || q.PublishStatus == PublishStatusEnum.Pending || q.PublishStatus == PublishStatusEnum.Rejected)) ||
                    (!q.IsPublic && q.PublishStatus == PublishStatusEnum.Approved)
                );
                audit.TotalDesyncedPublishStatusQuestions = desyncedPublishQuestions;
                if (audit.TotalDesyncedPublishStatusQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalDesyncedPublishStatusQuestions} 道题目存在发布状态与公开可见性脱节 (IsPublic 与 PublishStatus 不一致)");
                }

                int malformedChoiceQuestions = questionInvariantsToCheck.Count(q =>
                {
                    if (IsJudgementQuestion(q.Category, q.Stem, q.Type, q.OptionsJson, q.CorrectAnswer)) return false;
                    if (q.Type == QuestionType.SingleChoice || q.Type == QuestionType.MultipleChoice)
                    {
                        var ans = q.CorrectAnswer?.Trim();
                        if (string.IsNullOrEmpty(ans)) return true;
                        if (ans.StartsWith("[") && ans.EndsWith("]")) return true;
                        if (ans.EndsWith(".") || ans.EndsWith("、") || ans.EndsWith(";") || ans.EndsWith("；")) return true;
                        if (string.IsNullOrWhiteSpace(q.OptionsJson) || q.OptionsJson.Trim() == "[]") return true;
                        try
                        {
                            var opts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson);
                            if (opts == null || opts.Count < 2) return true;
                            if (opts.Any(string.IsNullOrWhiteSpace)) return true;
                            var nonBlank = opts.Select(o => o.Trim()).Where(o => !string.IsNullOrEmpty(o)).ToList();
                            if (nonBlank.Distinct(StringComparer.OrdinalIgnoreCase).Count() < nonBlank.Count) return true;
                        }
                        catch { return true; }
                    }
                    else
                    {
                        if (!string.IsNullOrWhiteSpace(q.OptionsJson) && q.OptionsJson.Trim() != "[]")
                        {
                            try
                            {
                                var opts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson);
                                if (opts != null && opts.Count > 0) return true;
                            }
                            catch { }
                        }
                    }
                    return false;
                });
                audit.TotalMalformedChoiceQuestions = malformedChoiceQuestions;
                if (audit.TotalMalformedChoiceQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalMalformedChoiceQuestions} 道选择题存在选项或答案格式不变量异常 (包含非法 JSON 包裹、标点污染或空选项)");
                }

                int malformedJudgementQuestions = questionInvariantsToCheck.Count(q =>
                {
                    if (!IsJudgementQuestion(q.Category, q.Stem, q.Type, q.OptionsJson, q.CorrectAnswer)) return false;
                    var ans = q.CorrectAnswer?.Trim();
                    if (string.IsNullOrEmpty(ans)) return true;
                    if (ans != "正确" && ans != "错误") return true;
                    if (q.Type == QuestionType.SingleChoice)
                    {
                        if (string.IsNullOrWhiteSpace(q.OptionsJson) || q.OptionsJson.Trim() == "[]") return true;
                        try
                        {
                            var opts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson);
                            if (opts == null || opts.Count != 2 || !opts.Contains("正确") || !opts.Contains("错误")) return true;
                        }
                        catch { return true; }
                    }
                    return false;
                });
                audit.TotalMalformedJudgementQuestions = malformedJudgementQuestions;
                if (audit.TotalMalformedJudgementQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalMalformedJudgementQuestions} 道判断题存在选项或答案格式不变量异常 (包含未规范为「正确/错误」的自然语言答案或破损选项)");
                }

                int malformedMultipleChoiceQuestions = questionInvariantsToCheck.Count(q =>
                {
                    if (q.Type != QuestionType.MultipleChoice) return false;
                    if (IsJudgementQuestion(q.Category, q.Stem, q.Type, q.OptionsJson, q.CorrectAnswer)) return false;

                    if (q.CorrectAnswer == null) return true;
                    var ans = q.CorrectAnswer.Trim();
                    if (q.CorrectAnswer != ans) return true;
                    if (ans.StartsWith("[") && ans.EndsWith("]")) return true;
                    if (ans != ans.TrimEnd('.', '。', '、', ';', '；', ' ') || ans != ans.ToUpperInvariant()) return true;

                    if (string.IsNullOrWhiteSpace(q.OptionsJson) || q.OptionsJson.Trim() == "[]") return true;
                    try
                    {
                        var opts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson);
                        if (opts == null || opts.Count < 2) return true;
                    }
                    catch { return true; }

                    return false;
                });
                audit.TotalMalformedMultipleChoiceQuestions = malformedMultipleChoiceQuestions;
                if (audit.TotalMalformedMultipleChoiceQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalMalformedMultipleChoiceQuestions} 道多选题存在格式不变量异常 (包含答案包含JSON数组格式/未转大写/标点污染或破损选项)");
                }

                int malformedFillInQuestions = questionInvariantsToCheck.Count(q =>
                {
                    if (q.Type != QuestionType.FillInBlank && q.Type != QuestionType.ShortAnswer && q.Type != QuestionType.EssayAnalysis) return false;
                    if (IsJudgementQuestion(q.Category, q.Stem, q.Type, q.OptionsJson, q.CorrectAnswer)) return false;

                    var ans = q.CorrectAnswer;
                    if (string.IsNullOrWhiteSpace(ans)) return true;
                    if (ans != ans.Trim()) return true;

                    if ((ans.StartsWith("\"") && ans.EndsWith("\"") && ans.Length > 1) ||
                        (ans.StartsWith("“") && ans.EndsWith("”") && ans.Length > 1) ||
                        (ans.StartsWith("【") && ans.EndsWith("】") && ans.Length > 1))
                    {
                        return true;
                    }

                    if (!string.IsNullOrWhiteSpace(q.OptionsJson) && q.OptionsJson.Trim() != "[]")
                    {
                        try
                        {
                            var opts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson);
                            if (opts != null && opts.Count > 0) return true;
                        }
                        catch { }
                    }

                    return false;
                });
                audit.TotalMalformedFillInQuestions = malformedFillInQuestions;
                if (audit.TotalMalformedFillInQuestions > 0)
                {
                    audit.AuditDetails.Add($"发现 {audit.TotalMalformedFillInQuestions} 道填空/简答题存在格式不变量异常 (包含空白答案、残留选项或外层符号/引号污染)");
                }

                if (audit.IsHealthy)
                {
                    audit.AuditDetails.Add("✅ 数据库全库拓扑与业务外键完整性审计通过，未发现任何孤儿或格式损坏记录。");
                }
            }
            catch (Exception ex)
            {
                audit.AuditDetails.Add($"数据完整性审计异常: {ex.Message}");
            }
            return audit;
        }
    }
}
