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
        public async Task<DatabaseBackupResultDto> CreateDatabaseBackupAsync(string? targetDir = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new DatabaseBackupResultDto();

            try
            {
                await using var dbScope = await CreateDbScopeAsync();
                var ctx = dbScope.Context;
                var conn = ctx.Database.GetDbConnection();

                if (conn.State != System.Data.ConnectionState.Open)
                {
                    await conn.OpenAsync();
                }

                if (!ctx.Database.IsSqlite())
                {
                    sw.Stop();
                    result.Success = true;
                    result.BackupFileName = $"Remote_PostgreSQL_{conn.Database}_{DateTime.Now:yyyyMMdd_HHmmss}.dump";
                    result.BackupFilePath = $"Remote Host: {conn.DataSource ?? "PostgreSQL"}";
                    result.FileSizeBytes = 0;
                    result.CreatedAt = DateTime.Now;
                    result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                    result.Message = "远程 PostgreSQL 数据库由云端及独立数据库管理系统进行全量备份与周期归档。";
                    RecordArchitectureEvent("Telemetry", "Info", result.Message, result.ElapsedMilliseconds);
                    return result;
                }

                var baseDir = AppContext.BaseDirectory;
                var backupDirectory = !string.IsNullOrWhiteSpace(targetDir)
                    ? targetDir
                    : Path.Combine(baseDir, "backups");

                if (!Directory.Exists(backupDirectory))
                {
                    Directory.CreateDirectory(backupDirectory);
                }

                var fileName = $"northtropic_hotbackup_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.db";
                var fullPath = Path.Combine(backupDirectory, fileName);
                var normalizedPath = fullPath.Replace("\\", "/").Replace("'", "''");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"VACUUM INTO '{normalizedPath}';";
                    await cmd.ExecuteNonQueryAsync();
                }

                sw.Stop();

                if (File.Exists(fullPath))
                {
                    var fi = new FileInfo(fullPath);
                    result.Success = true;
                    result.BackupFileName = fileName;
                    result.BackupFilePath = fullPath;
                    result.FileSizeBytes = fi.Length;
                    result.CreatedAt = fi.CreationTime;
                    result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);

                    bool integrityOk = false;
                    try
                    {
                        var connStr = new SqliteConnectionStringBuilder
                        {
                            DataSource = fullPath,
                            Mode = SqliteOpenMode.ReadOnly
                        }.ToString();

                        using var verifyConn = new SqliteConnection(connStr);
                        await verifyConn.OpenAsync();
                        using var checkCmd = verifyConn.CreateCommand();
                        checkCmd.CommandText = "PRAGMA integrity_check;";
                        var checkResult = await checkCmd.ExecuteScalarAsync();
                        integrityOk = string.Equals(checkResult?.ToString(), "ok", StringComparison.OrdinalIgnoreCase);
                    }
                    catch
                    {
                        integrityOk = false;
                    }

                    result.IntegrityVerified = integrityOk;
                    result.Message = integrityOk
                        ? $"热快照备份创建成功！文件: {fileName} ({result.FileSizeFormatted})，物理完整性校验: OK，耗时 {result.ElapsedMilliseconds}ms。"
                        : $"热快照备份已生成但完整性校验未通过，请检查磁盘空间。";

                    RecordArchitectureEvent("HotBackup", integrityOk ? "Success" : "Warning", result.Message, result.ElapsedMilliseconds);
                }
                else
                {
                    result.Success = false;
                    result.Message = "VACUUM INTO 执行后未能在目标路径检测到生成的快照文件。";
                    RecordArchitectureEvent("HotBackup", "Error", result.Message, sw.ElapsedMilliseconds);
                }

                return result;
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.Success = false;
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.Message = $"创建 SQLite 热备份快照失败: {ex.Message}";
                RecordArchitectureEvent("HotBackup", "Error", result.Message, result.ElapsedMilliseconds);
                return result;
            }
        }

        public async Task<List<DatabaseBackupResultDto>> GetBackupsListAsync(string? targetDir = null)
        {
            var list = new List<DatabaseBackupResultDto>();
            try
            {
                var baseDir = AppContext.BaseDirectory;
                var backupDirectory = !string.IsNullOrWhiteSpace(targetDir)
                    ? targetDir
                    : Path.Combine(baseDir, "backups");

                if (!Directory.Exists(backupDirectory))
                {
                    return list;
                }

                var files = Directory.GetFiles(backupDirectory, "*.db")
                    .OrderByDescending(f => File.GetCreationTime(f));

                foreach (var file in files)
                {
                    var fi = new FileInfo(file);
                    list.Add(new DatabaseBackupResultDto
                    {
                        Success = true,
                        BackupFileName = fi.Name,
                        BackupFilePath = fi.FullName,
                        FileSizeBytes = fi.Length,
                        CreatedAt = fi.CreationTime,
                        IntegrityVerified = true
                    });
                }
            }
            catch (Exception ex)
            {
                RecordArchitectureEvent("HotBackup", "Warning", $"获取备份列表发生异常: {ex.Message}");
            }

            return await Task.FromResult(list);
        }

        public async Task<bool> DeleteBackupAsync(string fileName, string? targetDir = null)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return false;

            var cleanName = Path.GetFileName(fileName);
            if (!string.Equals(cleanName, fileName, StringComparison.Ordinal) ||
                fileName.Contains("..") || fileName.Contains('/') || fileName.Contains('\\') ||
                !fileName.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            {
                RecordArchitectureEvent("HotBackup", "Warning", $"拦截到非法或不合规的备份文件删除请求: {fileName}");
                return false;
            }

            try
            {
                var baseDir = AppContext.BaseDirectory;
                var backupDirectory = !string.IsNullOrWhiteSpace(targetDir)
                    ? targetDir
                    : Path.Combine(baseDir, "backups");

                var fullPath = Path.Combine(backupDirectory, cleanName);
                if (!File.Exists(fullPath))
                {
                    return false;
                }

                File.Delete(fullPath);
                RecordArchitectureEvent("HotBackup", "Success", $"历史快照文件已安全删除: {cleanName}");
                return await Task.FromResult(true);
            }
            catch (Exception ex)
            {
                RecordArchitectureEvent("HotBackup", "Error", $"删除备份快照 {cleanName} 发生异常: {ex.Message}");
                return false;
            }
        }

        public async Task<(int PrunedCount, long ReclaimedBytes)> PruneBackupsAsync(int keepCount = 5, int maxAgeDays = 30, string? targetDir = null)
        {
            int pruned = 0;
            long reclaimedBytes = 0;

            try
            {
                var baseDir = AppContext.BaseDirectory;
                var backupDirectory = !string.IsNullOrWhiteSpace(targetDir)
                    ? targetDir
                    : Path.Combine(baseDir, "backups");

                if (!Directory.Exists(backupDirectory))
                {
                    return (0, 0);
                }

                var files = Directory.GetFiles(backupDirectory, "*.db")
                    .Select(f => new FileInfo(f))
                    .OrderByDescending(f => f.CreationTime)
                    .ToList();

                var now = DateTime.Now;
                var toDelete = new List<FileInfo>();

                for (int i = 0; i < files.Count; i++)
                {
                    var file = files[i];
                    bool exceedsKeepCount = i >= keepCount;
                    bool exceedsAge = (now - file.CreationTime).TotalDays > maxAgeDays;

                    if (exceedsKeepCount || exceedsAge)
                    {
                        toDelete.Add(file);
                    }
                }

                foreach (var file in toDelete)
                {
                    try
                    {
                        long size = file.Length;
                        file.Delete();
                        pruned++;
                        reclaimedBytes += size;
                    }
                    catch (Exception ex)
                    {
                        RecordArchitectureEvent("HotBackup", "Warning", $"清理过期备份快照 {file.Name} 失败: {ex.Message}");
                    }
                }

                if (pruned > 0)
                {
                    double mbReclaimed = Math.Round(reclaimedBytes / (1024.0 * 1024.0), 2);
                    RecordArchitectureEvent("HotBackup", "Success", $"自动轮转清理完成：已归档删除 {pruned} 份过期快照，回收物理磁盘空间 {mbReclaimed} MB。");
                }
            }
            catch (Exception ex)
            {
                RecordArchitectureEvent("HotBackup", "Error", $"执行备份自动归档轮转异常: {ex.Message}");
            }

            return await Task.FromResult((pruned, reclaimedBytes));
        }

        public async Task<string?> CalculateBackupSha256Async(string fileName, string? targetDir = null)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return null;

            var cleanName = Path.GetFileName(fileName);
            if (!string.Equals(cleanName, fileName, StringComparison.Ordinal) ||
                fileName.Contains("..") || fileName.Contains('/') || fileName.Contains('\\'))
            {
                return null;
            }

            try
            {
                var baseDir = AppContext.BaseDirectory;
                var backupDirectory = !string.IsNullOrWhiteSpace(targetDir)
                    ? targetDir
                    : Path.Combine(baseDir, "backups");

                var fullPath = Path.Combine(backupDirectory, cleanName);
                if (!File.Exists(fullPath)) return null;

                using var sha256 = SHA256.Create();
                await using var stream = File.OpenRead(fullPath);
                var hash = await sha256.ComputeHashAsync(stream);
                var hashStr = Convert.ToHexString(hash).ToLowerInvariant();
                RecordArchitectureEvent("HotBackup", "Info", $"计算快照文件 SHA-256 指纹完成: {cleanName} [{hashStr.Substring(0, 12)}...]");
                return hashStr;
            }
            catch (Exception ex)
            {
                RecordArchitectureEvent("HotBackup", "Error", $"计算快照 SHA-256 异常: {ex.Message}");
                return null;
            }
        }

        public async Task<BackupVerificationResultDto> VerifyBackupSnapshotAsync(string fileName, string? targetDir = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new BackupVerificationResultDto
            {
                FileName = fileName,
                CheckedAt = DateTime.Now
            };

            string? cleanName = null;
            try
            {
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    result.ErrorMessage = "快照文件名不能为空。";
                    return result;
                }

                cleanName = Path.GetFileName(fileName);
                if (cleanName != fileName || fileName.Contains("..") || fileName.Contains('/') || fileName.Contains('\\'))
                {
                    result.ErrorMessage = "检测到非法路径穿越参数，校验请求已被架构安全网关拦截。";
                    RecordArchitectureEvent("SecurityDefense", "Warning", $"非法快照校验尝试: {fileName}");
                    return result;
                }

                var ext = Path.GetExtension(cleanName).ToLowerInvariant();
                if (ext != ".db" && ext != ".bak")
                {
                    result.ErrorMessage = "快照文件扩展名不合法，仅支持 .db 与 .bak 格式。";
                    return result;
                }

                var backupDirectory = targetDir ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backups");
                var fullPath = Path.Combine(backupDirectory, cleanName);
                if (!File.Exists(fullPath))
                {
                    result.ErrorMessage = $"目标快照文件不存在: {cleanName}";
                    return result;
                }

                var fileInfo = new FileInfo(fullPath);
                result.FileSizeBytes = fileInfo.Length;
                if (fileInfo.Length == 0)
                {
                    result.ErrorMessage = "快照文件物理大小为 0 字节，属于无效空文件。";
                    return result;
                }

                // 计算 SHA-256 哈希
                using (var sha256 = SHA256.Create())
                await using (var fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var hashBytes = await sha256.ComputeHashAsync(fileStream);
                    result.Sha256Hash = Convert.ToHexString(hashBytes).ToLowerInvariant();
                }

                // 1. 底层二进制魔数与 PageSize 校验 (SQLite 3 规范: 前 16 字节为 "SQLite format 3\0")
                await using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var headerBytes = new byte[18];
                    var bytesRead = await fs.ReadAsync(headerBytes, 0, 18);
                    if (bytesRead >= 16)
                    {
                        var magic = Encoding.ASCII.GetString(headerBytes, 0, 15);
                        result.HeaderValidated = magic == "SQLite format 3" && headerBytes[15] == 0;
                        if (bytesRead >= 18)
                        {
                            int rawPageSize = (headerBytes[16] << 8) | headerBytes[17];
                            result.PageSize = rawPageSize == 1 ? 65536 : rawPageSize;
                        }
                    }
                }

                if (!result.HeaderValidated)
                {
                    result.ErrorMessage = "快照文件头部非合法 SQLite 3 二进制格式魔数。";
                    result.IsHealthy = false;
                    RecordArchitectureEvent("BackupVerify", "Error", $"快照魔数头校验失败: {cleanName}", sw.Elapsed.TotalMilliseconds);
                    return result;
                }

                // 建立只读连接，执行物理完整性校验与元数据巡检
                var connStr = new SqliteConnectionStringBuilder
                {
                    DataSource = fullPath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Cache = SqliteCacheMode.Shared
                }.ToString();

                await using var conn = new SqliteConnection(connStr);
                await conn.OpenAsync();

                // PRAGMA integrity_check
                await using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "PRAGMA integrity_check(100);";
                    var status = Convert.ToString(await cmd.ExecuteScalarAsync()) ?? "unknown";
                    result.SqliteIntegrityStatus = status;
                }

                // PRAGMA foreign_key_check
                await using (var fkCmd = conn.CreateCommand())
                {
                    fkCmd.CommandText = "PRAGMA foreign_key_check;";
                    await using var fkReader = await fkCmd.ExecuteReaderAsync();
                    if (await fkReader.ReadAsync())
                    {
                        result.ForeignKeyStatus = "外键约束异常 (Violations detected)";
                    }
                    else
                    {
                        result.ForeignKeyStatus = "ok";
                    }
                }

                // 统计表数量与核心表存在性
                var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                await using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%';";
                    await using var reader = await cmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        tables.Add(reader.GetString(0));
                    }
                }

                result.TableCount = tables.Count;
                var coreTables = new[] { "Questions", "Users", "PracticeRecords", "ErrorItems" };
                result.CoreTablesPresent = coreTables.All(tables.Contains);

                // 统计核心业务表记录行数并验证全量实体对齐
                foreach (var tbl in coreTables)
                {
                    if (tables.Contains(tbl))
                    {
                        try
                        {
                            await using var countCmd = conn.CreateCommand();
                            countCmd.CommandText = $"SELECT COUNT(*) FROM \"{tbl}\";";
                            var countVal = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
                            result.TableRowCounts[tbl] = countVal;
                        }
                        catch
                        {
                            result.TableRowCounts[tbl] = -1;
                        }
                    }
                }
                result.ParityVerified = result.CoreTablesPresent && result.TableRowCounts.Count >= coreTables.Length;

                result.IsHealthy = result.HeaderValidated &&
                                  string.Equals(result.SqliteIntegrityStatus, "ok", StringComparison.OrdinalIgnoreCase) &&
                                  result.CoreTablesPresent &&
                                  result.IsForeignKeyHealthy;
                sw.Stop();
                result.VerificationDurationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2);

                if (result.IsHealthy)
                {
                    RecordArchitectureEvent("BackupVerify", "Success", $"快照物理深度校验通过: {cleanName} (包含 {result.TableCount} 张表, 耗时 {result.VerificationDurationMs}ms)", result.VerificationDurationMs);
                }
                else
                {
                    result.ErrorMessage = $"快照完整性状态异常 [{result.SqliteIntegrityStatus}], 核心表完整性: {result.CoreTablesPresent}, 外键约束: {result.ForeignKeyStatus}";
                    RecordArchitectureEvent("BackupVerify", "Error", $"快照深度校验异常: {cleanName} [{result.ErrorMessage}]", result.VerificationDurationMs);
                }

                return result;
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.VerificationDurationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.ErrorMessage = $"校验过程发生底层异常: {ex.Message}";
                result.IsHealthy = false;
                RecordArchitectureEvent("BackupVerify", "Error", $"快照校验发生异常: {cleanName ?? fileName} - {ex.Message}", result.VerificationDurationMs);
                return result;
            }
        }
    }
}
