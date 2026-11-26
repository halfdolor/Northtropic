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
        public async Task<DataIntegrityPurgeResultDto> PurgeOrphanedRecordsAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new DataIntegrityPurgeResultDto();

            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? tx = null;
            if (db.Database.IsRelational() && db.Database.CurrentTransaction == null)
            {
                tx = await db.Database.BeginTransactionAsync();
            }

            try
            {
                var userIds = await db.Users.Select(u => u.Id).ToListAsync();
                var questionIds = await db.Questions.Select(q => q.Id).ToListAsync();
                var studyPlanIds = await db.StudyPlans.Select(s => s.Id).ToListAsync();
                var achievementIds = await db.Achievements.Select(a => a.Id).ToListAsync();
                var userIdSet = new HashSet<Guid>(userIds);
                var questionIdSet = new HashSet<Guid>(questionIds);
                var studyPlanIdSet = new HashSet<Guid>(studyPlanIds);
                var achievementIdSet = new HashSet<Guid>(achievementIds);

                // 1. ErrorItems
                var orphanErrors = (await db.ErrorItems.ToListAsync())
                    .Where(e => !questionIdSet.Contains(e.QuestionId) || !userIdSet.Contains(e.UserId))
                    .ToList();
                if (orphanErrors.Count > 0)
                {
                    db.ErrorItems.RemoveRange(orphanErrors);
                    result.PurgedErrorItemsCount = orphanErrors.Count;
                }

                // 2. PracticeRecords
                var orphanRecords = (await db.PracticeRecords.ToListAsync())
                    .Where(r => !questionIdSet.Contains(r.QuestionId) || !userIdSet.Contains(r.UserId))
                    .ToList();
                if (orphanRecords.Count > 0)
                {
                    db.PracticeRecords.RemoveRange(orphanRecords);
                    result.PurgedPracticeRecordsCount = orphanRecords.Count;
                }

                // 3. UserFavorites
                var orphanFavorites = (await db.UserFavorites.ToListAsync())
                    .Where(f => !questionIdSet.Contains(f.QuestionId) || !userIdSet.Contains(f.UserId))
                    .ToList();
                if (orphanFavorites.Count > 0)
                {
                    db.UserFavorites.RemoveRange(orphanFavorites);
                    result.PurgedUserFavoritesCount = orphanFavorites.Count;
                }

                // 4. HomeworkAssignments
                var orphanHomeworks = (await db.HomeworkAssignments.ToListAsync())
                    .Where(h => !userIdSet.Contains(h.StudentUserId) || !userIdSet.Contains(h.CreatorUserId))
                    .ToList();
                if (orphanHomeworks.Count > 0)
                {
                    db.HomeworkAssignments.RemoveRange(orphanHomeworks);
                    result.PurgedHomeworkAssignmentsCount = orphanHomeworks.Count;
                }

                // 5. StudentParentBindings
                var orphanBindings = (await db.StudentParentBindings.ToListAsync())
                    .Where(b => !userIdSet.Contains(b.ParentUserId) || !userIdSet.Contains(b.StudentUserId))
                    .ToList();
                if (orphanBindings.Count > 0)
                {
                    db.StudentParentBindings.RemoveRange(orphanBindings);
                    result.PurgedBindingsCount = orphanBindings.Count;
                }

                // 6. StudyPlans
                var orphanPlans = (await db.StudyPlans.ToListAsync())
                    .Where(s => !userIdSet.Contains(s.UserId))
                    .ToList();
                if (orphanPlans.Count > 0)
                {
                    db.StudyPlans.RemoveRange(orphanPlans);
                    result.PurgedStudyPlansCount = orphanPlans.Count;
                    var removedPlanIds = orphanPlans.Select(p => p.Id).ToHashSet();
                    studyPlanIdSet.RemoveWhere(removedPlanIds.Contains);
                }

                // 7. StudyPlanTasks
                var orphanTasks = (await db.StudyPlanTasks.ToListAsync())
                    .Where(t => !studyPlanIdSet.Contains(t.StudyPlanId))
                    .ToList();
                if (orphanTasks.Count > 0)
                {
                    db.StudyPlanTasks.RemoveRange(orphanTasks);
                    result.PurgedStudyPlanTasksCount = orphanTasks.Count;
                }

                // 8. UserAchievements
                var orphanAchievements = (await db.UserAchievements.ToListAsync())
                    .Where(a => !userIdSet.Contains(a.UserId) || !achievementIdSet.Contains(a.AchievementId))
                    .ToList();
                if (orphanAchievements.Count > 0)
                {
                    db.UserAchievements.RemoveRange(orphanAchievements);
                    result.PurgedUserAchievementsCount = orphanAchievements.Count;
                }

                // 9. EvolutionClosedLoopInsights
                var orphanInsights = (await db.EvolutionClosedLoopInsights.ToListAsync())
                    .Where(i => !userIdSet.Contains(i.UserId))
                    .ToList();
                if (orphanInsights.Count > 0)
                {
                    db.EvolutionClosedLoopInsights.RemoveRange(orphanInsights);
                    result.PurgedInsightsCount = orphanInsights.Count;
                }

                // 10. LlmGenerationLogs
                var orphanLogs = (await db.LlmGenerationLogs.ToListAsync())
                    .Where(l => !userIdSet.Contains(l.UserId) || (l.QuestionId.HasValue && !questionIdSet.Contains(l.QuestionId.Value)))
                    .ToList();
                if (orphanLogs.Count > 0)
                {
                    db.LlmGenerationLogs.RemoveRange(orphanLogs);
                    result.PurgedLlmLogsCount = orphanLogs.Count;
                }

                // 11. Questions Creator Topology (清理孤儿私有题，解绑悬垂公共题)
                var questionsWithCreator = await db.Questions
                    .Where(q => q.CreatedByUserId.HasValue)
                    .ToListAsync();
                var danglingQuestions = questionsWithCreator
                    .Where(q => !userIdSet.Contains(q.CreatedByUserId!.Value))
                    .ToList();

                var orphanPrivateQuestions = danglingQuestions.Where(q => !q.IsPublic).ToList();
                if (orphanPrivateQuestions.Count > 0)
                {
                    var privateQIds = orphanPrivateQuestions.Select(q => q.Id).ToHashSet();
                    var cascadeErrors = await db.ErrorItems.Where(e => privateQIds.Contains(e.QuestionId)).ToListAsync();
                    if (cascadeErrors.Count > 0) db.ErrorItems.RemoveRange(cascadeErrors);
                    var cascadeRecords = await db.PracticeRecords.Where(r => privateQIds.Contains(r.QuestionId)).ToListAsync();
                    if (cascadeRecords.Count > 0) db.PracticeRecords.RemoveRange(cascadeRecords);
                    var cascadeFavorites = await db.UserFavorites.Where(f => privateQIds.Contains(f.QuestionId)).ToListAsync();
                    if (cascadeFavorites.Count > 0) db.UserFavorites.RemoveRange(cascadeFavorites);

                    db.Questions.RemoveRange(orphanPrivateQuestions);
                    result.PurgedPrivateQuestionsCount = orphanPrivateQuestions.Count;
                }

                var danglingPublicQuestions = danglingQuestions.Where(q => q.IsPublic).ToList();
                if (danglingPublicQuestions.Count > 0)
                {
                    foreach (var pubQ in danglingPublicQuestions)
                    {
                        pubQ.CreatedByUserId = null;
                        if (pubQ.PublishStatus == PublishStatusEnum.Private)
                        {
                            pubQ.PublishStatus = PublishStatusEnum.Approved;
                        }
                    }
                    result.SanitizedPublicQuestionsCount = danglingPublicQuestions.Count;
                }

                if (result.TotalPurgedCount > 0)
                {
                    await db.SaveChangesAsync();
                }

                if (tx != null)
                {
                    await tx.CommitAsync();
                }

                sw.Stop();
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.Success = true;
                result.Message = result.TotalPurgedCount > 0
                    ? $"成功清理 {result.TotalPurgedCount} 条孤儿数据记录 (用时 {result.ElapsedMilliseconds}ms)"
                    : "数据库数据拓扑完整，无需清理任何孤儿记录。";

                RecordArchitectureEvent("SelfHealing", "Success", result.Message, result.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                if (tx != null) await tx.RollbackAsync();
                sw.Stop();
                result.Success = false;
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.Message = $"孤儿数据自愈清理失败: {ex.Message}";
                RecordArchitectureEvent("SelfHealing", "Error", result.Message, result.ElapsedMilliseconds);
            }

            return result;
        }

        public async Task<DataIntegrityDeduplicateResultDto> DeduplicateQuestionsAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new DataIntegrityDeduplicateResultDto();

            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? tx = null;
            try
            {
                if (db.Database.IsRelational())
                {
                    tx = await db.Database.BeginTransactionAsync();
                }

                var allQuestions = await db.Questions.ToListAsync();

                var duplicateGroups = allQuestions
                    .GroupBy(q => new { Stem = (q.Stem ?? "").Trim(), q.Type })
                    .Where(g => g.Count() > 1 && !string.IsNullOrWhiteSpace(g.Key.Stem))
                    .ToList();

                result.DuplicateGroupsDetected = duplicateGroups.Count;

                if (duplicateGroups.Count == 0)
                {
                    result.Success = true;
                    result.Message = "未检测到重复试题，题库拓扑结构健康！";
                    sw.Stop();
                    result.ElapsedMilliseconds = sw.ElapsedMilliseconds;
                    return result;
                }

                var allDupGroupQIds = duplicateGroups.SelectMany(g => g.Select(q => q.Id)).ToHashSet();

                var allPracticeRecords = await db.PracticeRecords
                    .Where(r => allDupGroupQIds.Contains(r.QuestionId))
                    .ToListAsync();
                var practiceMap = allPracticeRecords.GroupBy(r => r.QuestionId).ToDictionary(g => g.Key, g => g.ToList());

                var allErrorItems = await db.ErrorItems
                    .Where(e => allDupGroupQIds.Contains(e.QuestionId))
                    .ToListAsync();
                var errorMap = allErrorItems.GroupBy(e => e.QuestionId).ToDictionary(g => g.Key, g => g.ToList());

                var allFavorites = await db.UserFavorites
                    .Where(f => allDupGroupQIds.Contains(f.QuestionId))
                    .ToListAsync();
                var favMap = allFavorites.GroupBy(f => f.QuestionId).ToDictionary(g => g.Key, g => g.ToList());

                foreach (var group in duplicateGroups)
                {
                    // 选取主试题: 公共题优先 -> 关联流水/错题/收藏最多优先 -> 创建时间最早优先
                    var master = group
                        .OrderByDescending(q => q.IsPublic)
                        .ThenByDescending(q => (practiceMap.TryGetValue(q.Id, out var pr) ? pr.Count : 0) +
                                               (errorMap.TryGetValue(q.Id, out var er) ? er.Count : 0) +
                                               (favMap.TryGetValue(q.Id, out var fr) ? fr.Count : 0))
                        .ThenBy(q => q.CreatedAt)
                        .First();

                    var masterRecords = practiceMap.TryGetValue(master.Id, out var mPr) ? mPr : new List<PracticeRecord>();
                    var masterErrors = errorMap.TryGetValue(master.Id, out var mEr) ? mEr : new List<ErrorItem>();
                    var masterFavs = favMap.TryGetValue(master.Id, out var mFr) ? mFr : new List<UserFavorite>();

                    var duplicates = group.Where(q => q.Id != master.Id).ToList();

                    foreach (var dup in duplicates)
                    {
                        // 1. PracticeRecords 重定向
                        if (practiceMap.TryGetValue(dup.Id, out var dupPr))
                        {
                            foreach (var record in dupPr)
                            {
                                record.QuestionId = master.Id;
                                result.ReassignedPracticeRecordsCount++;
                            }
                        }

                        // 2. ErrorItems 重定向或合并
                        if (errorMap.TryGetValue(dup.Id, out var dupEr))
                        {
                            foreach (var err in dupEr)
                            {
                                var existingMasterErr = masterErrors.FirstOrDefault(e => e.UserId == err.UserId);
                                if (existingMasterErr != null)
                                {
                                    existingMasterErr.RevisionCount += (err.RevisionCount + 1);
                                    if (err.CreatedAt > existingMasterErr.CreatedAt)
                                    {
                                        existingMasterErr.CreatedAt = err.CreatedAt;
                                    }
                                    if (!err.IsMastered)
                                    {
                                        existingMasterErr.IsMastered = false;
                                    }
                                    db.ErrorItems.Remove(err);
                                }
                                else
                                {
                                    err.QuestionId = master.Id;
                                    masterErrors.Add(err);
                                }
                                result.ReassignedErrorItemsCount++;
                            }
                        }

                        // 3. UserFavorites 重定向或去重
                        if (favMap.TryGetValue(dup.Id, out var dupFr))
                        {
                            foreach (var fav in dupFr)
                            {
                                var existingMasterFav = masterFavs.FirstOrDefault(f => f.UserId == fav.UserId);
                                if (existingMasterFav != null)
                                {
                                    db.UserFavorites.Remove(fav);
                                }
                                else
                                {
                                    fav.QuestionId = master.Id;
                                    masterFavs.Add(fav);
                                }
                                result.ReassignedFavoritesCount++;
                            }
                        }

                        // 4. LlmGenerationLogs 重定向
                        var logs = await db.LlmGenerationLogs.Where(l => l.QuestionId == dup.Id).ToListAsync();
                        foreach (var l in logs)
                        {
                            l.QuestionId = master.Id;
                        }

                        // 5. 移除冗余副题
                        db.Questions.Remove(dup);
                        result.DuplicateQuestionsPurged++;
                    }
                }

                if (result.DuplicateQuestionsPurged > 0)
                {
                    await db.SaveChangesAsync();
                }

                if (tx != null)
                {
                    await tx.CommitAsync();
                }

                sw.Stop();
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.Success = true;
                result.Message = result.DuplicateQuestionsPurged > 0
                    ? $"题库去重自愈完成：检测到 {result.DuplicateGroupsDetected} 组重复，物理清理 {result.DuplicateQuestionsPurged} 道冗余题，重定向 {result.ReassignedPracticeRecordsCount} 条答题流水与 {result.ReassignedErrorItemsCount} 条错题 (耗时 {result.ElapsedMilliseconds}ms)。"
                    : "题库拓扑完整，未发现重复试题。";

                RecordArchitectureEvent("Deduplication", "Success", result.Message, result.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                if (tx != null) await tx.RollbackAsync();
                sw.Stop();
                result.Success = false;
                result.ElapsedMilliseconds = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
                result.Message = $"题库去重自愈失败: {ex.Message}";
                RecordArchitectureEvent("Deduplication", "Error", result.Message, result.ElapsedMilliseconds);
            }

            return result;
        }

        public async Task<int> HealGamificationInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var users = await db.Users.ToListAsync();
            int healedCount = 0;

            foreach (var user in users)
            {
                bool changed = false;
                if (user.Exp < 0)
                {
                    user.Exp = 0;
                    changed = true;
                }
                if (user.Coins < 0)
                {
                    user.Coins = 0;
                    changed = true;
                }

                if (user.Level < 1)
                {
                    user.Level = 1;
                    changed = true;
                }

                if (user.TotalAnswered < 0)
                {
                    user.TotalAnswered = 0;
                    changed = true;
                }
                if (user.TotalCorrect < 0)
                {
                    user.TotalCorrect = 0;
                    changed = true;
                }
                if (user.TotalCorrect > user.TotalAnswered)
                {
                    user.TotalCorrect = user.TotalAnswered;
                    changed = true;
                }
                if (user.TodayAnsweredCount < 0)
                {
                    user.TodayAnsweredCount = 0;
                    changed = true;
                }
                if (user.ResolvedErrorsCount < 0)
                {
                    user.ResolvedErrorsCount = 0;
                    changed = true;
                }
                if (user.ComboShieldCount < 0)
                {
                    user.ComboShieldCount = 0;
                    changed = true;
                }
                if (user.CurrentStreak < 0)
                {
                    user.CurrentStreak = 0;
                    changed = true;
                }
                if (user.MaxCombo < 0)
                {
                    user.MaxCombo = 0;
                    changed = true;
                }
                if (user.MaxCombo > user.TotalCorrect)
                {
                    user.MaxCombo = user.TotalCorrect;
                    changed = true;
                }
                if (user.TodayAnsweredCount > user.TotalAnswered)
                {
                    user.TodayAnsweredCount = user.TotalAnswered;
                    changed = true;
                }
                if (user.ResolvedErrorsCount > user.TotalCorrect)
                {
                    user.ResolvedErrorsCount = user.TotalCorrect;
                    changed = true;
                }
                if (user.CurrentStreak > user.TotalCorrect)
                {
                    user.CurrentStreak = user.TotalCorrect;
                    changed = true;
                }
                if (user.MaxCombo < user.CurrentStreak)
                {
                    user.MaxCombo = user.CurrentStreak;
                    changed = true;
                }
                if (user.TodayCountDate.Date < DateTime.Today && user.TodayAnsweredCount > 0)
                {
                    user.TodayAnsweredCount = 0;
                    user.TodayCountDate = DateTime.Today;
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(user.Grade))
                {
                    user.Grade = "初中二年级";
                    changed = true;
                }

                int expNeeded = GamificationService.CalculateExpNeeded(user.Level);
                while (user.Exp >= expNeeded)
                {
                    user.Exp -= expNeeded;
                    user.Level++;
                    changed = true;
                    expNeeded = GamificationService.CalculateExpNeeded(user.Level);
                }

                // 清理过期 30 天以上的无效 Buff 时间戳，避免数据库长期残留冗余脏状态
                if (user.ExpBoostUntil.HasValue && user.ExpBoostUntil.Value < DateTime.Now.AddDays(-30))
                {
                    user.ExpBoostUntil = null;
                    changed = true;
                }
                if (user.GoldBoostUntil.HasValue && user.GoldBoostUntil.Value < DateTime.Now.AddDays(-30))
                {
                    user.GoldBoostUntil = null;
                    changed = true;
                }

                // 规范化纯空白称号为默认青铜学童
                if (string.IsNullOrWhiteSpace(user.ActiveTitle))
                {
                    user.ActiveTitle = "青铜学童";
                    changed = true;
                }

                // 同步用户审核状态与时间戳领域闭环
                if (user.AccountStatus == UserAccountStatus.Approved && !user.ApprovedAt.HasValue)
                {
                    user.ApprovedAt = user.RegisteredAt;
                    changed = true;
                }
                if (user.AccountStatus == UserAccountStatus.Rejected && string.IsNullOrWhiteSpace(user.RejectReason))
                {
                    user.RejectReason = "未说明具体原因";
                    changed = true;
                }

                // 规范化学员绑定码 (BindingCode)
                if (user.Role == UserRole.Student)
                {
                    if (string.IsNullOrWhiteSpace(user.BindingCode))
                    {
                        user.BindingCode = "ST" + Guid.NewGuid().ToString("N").Substring(0, 4).ToUpperInvariant();
                        changed = true;
                    }
                    else if (user.BindingCode != user.BindingCode.Trim().ToUpperInvariant())
                    {
                        user.BindingCode = user.BindingCode.Trim().ToUpperInvariant();
                        changed = true;
                    }
                }

                // 规范化电话号码去除首尾空白与连字符
                if (!string.IsNullOrWhiteSpace(user.PhoneNumber))
                {
                    var cleanedPhone = user.PhoneNumber.Trim().Replace("-", "").Replace(" ", "");
                    if (cleanedPhone != user.PhoneNumber)
                    {
                        user.PhoneNumber = cleanedPhone;
                        changed = true;
                    }
                }

                // 规范化每日目标做题量
                if (user.DailyTargetQuestions < 5)
                {
                    user.DailyTargetQuestions = 20;
                    changed = true;
                }
                else if (user.DailyTargetQuestions > 200)
                {
                    user.DailyTargetQuestions = 200;
                    changed = true;
                }

                // 规范化用户登录安全态、密码与超级管理员特权豁免
                if (user.Role == UserRole.SuperAdmin)
                {
                    if (user.AccountStatus != UserAccountStatus.Approved)
                    {
                        user.AccountStatus = UserAccountStatus.Approved;
                        changed = true;
                    }
                }

                if (string.IsNullOrWhiteSpace(user.Password))
                {
                    user.Password = "123456";
                    user.MustChangePassword = true;
                    changed = true;
                }

                if (user.SessionTimeoutMinutes < 5 || user.SessionTimeoutMinutes > 1440)
                {
                    user.SessionTimeoutMinutes = Math.Clamp(user.SessionTimeoutMinutes, 5, 1440);
                    changed = true;
                }

                if (changed) healedCount++;
            }

            // 解决学生之间的 BindingCode 重复碰撞
            var duplicateBindingGroups = users
                .Where(u => u.Role == UserRole.Student && !string.IsNullOrWhiteSpace(u.BindingCode))
                .GroupBy(u => u.BindingCode)
                .Where(g => g.Count() > 1)
                .ToList();

            var existingCodes = new HashSet<string>(users.Where(u => !string.IsNullOrWhiteSpace(u.BindingCode)).Select(u => u.BindingCode), StringComparer.OrdinalIgnoreCase);

            foreach (var group in duplicateBindingGroups)
            {
                foreach (var dupUser in group.Skip(1))
                {
                    string newCode;
                    do
                    {
                        newCode = "ST" + Guid.NewGuid().ToString("N").Substring(0, 4).ToUpperInvariant();
                    } while (existingCodes.Contains(newCode));

                    existingCodes.Add(newCode);
                    dupUser.BindingCode = newCode;
                    healedCount++;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("GamificationInvariants", "Success", $"校准了 {healedCount} 个异常用户游戏化资产与等级");
            }

            return healedCount;
        }

        public async Task<int> HealHomeworkAssignmentInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var assignments = await db.HomeworkAssignments.ToListAsync();
            int healedCount = 0;

            foreach (var h in assignments)
            {
                bool changed = false;

                if (h.QuestionCount < 1)
                {
                    h.QuestionCount = 1;
                    changed = true;
                }

                if (h.TargetDifficulty < 1 || h.TargetDifficulty > 5)
                {
                    h.TargetDifficulty = Math.Clamp(h.TargetDifficulty, 1, 5);
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(h.Title))
                {
                    h.Title = "专属专项强化作业";
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(h.Subject))
                {
                    h.Subject = "初中物理";
                    changed = true;
                }

                if (h.ParentNote == null)
                {
                    h.ParentNote = string.Empty;
                    changed = true;
                }

                if (h.TotalAnswered < 0)
                {
                    h.TotalAnswered = 0;
                    changed = true;
                }
                else if (h.TotalAnswered > h.QuestionCount)
                {
                    h.TotalAnswered = h.QuestionCount;
                    changed = true;
                }

                if (h.CorrectCount < 0)
                {
                    h.CorrectCount = 0;
                    changed = true;
                }
                else if (h.CorrectCount > h.TotalAnswered)
                {
                    h.CorrectCount = h.TotalAnswered;
                    changed = true;
                }

                int expectedAccuracy = h.TotalAnswered > 0
                    ? (int)Math.Round((double)h.CorrectCount / h.TotalAnswered * 100.0)
                    : 0;
                expectedAccuracy = Math.Clamp(expectedAccuracy, 0, 100);

                if (h.AccuracyRate != expectedAccuracy)
                {
                    h.AccuracyRate = expectedAccuracy;
                    changed = true;
                }

                if (h.Score < 0 || h.Score > 100)
                {
                    h.Score = Math.Clamp(h.Score, 0, 100);
                    changed = true;
                }

                if (h.IsCompleted && !h.CompletedAt.HasValue)
                {
                    h.CompletedAt = DateTime.Now;
                    changed = true;
                }
                else if (!h.IsCompleted && h.CompletedAt.HasValue)
                {
                    if (h.TotalAnswered >= h.QuestionCount && h.QuestionCount > 0)
                    {
                        h.IsCompleted = true;
                        changed = true;
                    }
                    else
                    {
                        h.CompletedAt = null;
                        changed = true;
                    }
                }
                else if (!h.IsCompleted && h.TotalAnswered >= h.QuestionCount && h.QuestionCount > 0)
                {
                    h.IsCompleted = true;
                    h.CompletedAt = DateTime.Now;
                    changed = true;
                }

                if (h.Deadline.HasValue && h.Deadline.Value < h.CreatedAt)
                {
                    h.Deadline = h.CreatedAt.AddDays(7);
                    changed = true;
                }

                if (h.CompletedAt.HasValue && h.CompletedAt.Value < h.CreatedAt)
                {
                    h.CompletedAt = h.CreatedAt;
                    changed = true;
                }

                if (changed) healedCount++;
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("HomeworkInvariants", "Success", $"校准了 {healedCount} 个异常家庭作业记录领域不变量");
            }

            return healedCount;
        }

        public async Task<int> HealErrorBookInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var errorItems = await db.ErrorItems.ToListAsync();
            int healedCount = 0;

            // 1. 单项属性领域不变量纠偏
            foreach (var item in errorItems)
            {
                bool changed = false;

                // A. 改错复习次数不能为负数
                if (item.RevisionCount < 0)
                {
                    item.RevisionCount = 0;
                    changed = true;
                }

                // B. 复练次数达到 3 次以上自动对齐掌握状态
                if (item.RevisionCount >= 3 && !item.IsMastered)
                {
                    item.IsMastered = true;
                    item.LastRevisedAt ??= DateTime.Now;
                    changed = true;
                }

                // B2. 标记已掌握但复习次数为 0 的错题补偿为至少 1 次
                if (item.IsMastered && item.RevisionCount == 0)
                {
                    item.RevisionCount = 1;
                    changed = true;
                }

                // B3. 修复未来时间戳异常漂移
                if (item.CreatedAt > DateTime.Now.AddDays(1))
                {
                    item.CreatedAt = DateTime.Now;
                    changed = true;
                }

                // C. 已彻底掌握的题目，LastRevisedAt 不能为空
                if (item.IsMastered && !item.LastRevisedAt.HasValue)
                {
                    item.LastRevisedAt = item.CreatedAt != default ? item.CreatedAt : DateTime.Now;
                    changed = true;
                }

                // D. 错因归类清洗
                if (string.IsNullOrWhiteSpace(item.ErrorReasonCategory))
                {
                    item.ErrorReasonCategory = "未分类";
                    changed = true;
                }

                // E. 字符串字段防 Null 健壮性
                if (item.UserWrongAnswer == null)
                {
                    item.UserWrongAnswer = string.Empty;
                    changed = true;
                }
                if (item.AiCustomAdvice == null)
                {
                    item.AiCustomAdvice = string.Empty;
                    changed = true;
                }

                if (changed) healedCount++;
            }

            // 2. 相同用户针对同一试题的重复记录去重自愈 (保留最佳掌握度与最高复习次数)
            var duplicateGroups = errorItems
                .GroupBy(e => new { e.UserId, e.QuestionId })
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var group in duplicateGroups)
            {
                var canonical = group
                    .OrderByDescending(e => e.IsMastered)
                    .ThenByDescending(e => e.RevisionCount)
                    .ThenByDescending(e => e.LastRevisedAt ?? DateTime.MinValue)
                    .First();

                var duplicatesToRemove = group.Where(e => e.Id != canonical.Id).ToList();
                if (duplicatesToRemove.Count > 0)
                {
                    db.ErrorItems.RemoveRange(duplicatesToRemove);
                    healedCount += duplicatesToRemove.Count;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("ErrorBookInvariants", "Success", $"校准并自愈了 {healedCount} 项错题副本领域不变量与重复数据");
            }

            return healedCount;
        }

        public async Task<int> HealStudyPlanInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            int healedCount = 0;

            // 1. 加载所有计划及其任务列表
            var plans = await db.StudyPlans
                .Include(p => p.Tasks)
                .ToListAsync();

            foreach (var plan in plans)
            {
                bool planModified = false;

                // A. 计划全局参数约束校准
                if (plan.DailyTargetQuestions < 1)
                {
                    plan.DailyTargetQuestions = 15;
                    planModified = true;
                }
                else if (plan.DailyTargetQuestions > 100)
                {
                    plan.DailyTargetQuestions = 100;
                    planModified = true;
                }

                if (plan.TargetAccuracyRate < 50.0 || plan.TargetAccuracyRate > 100.0)
                {
                    plan.TargetAccuracyRate = Math.Clamp(plan.TargetAccuracyRate, 50.0, 100.0);
                    if (plan.TargetAccuracyRate < 50.0) plan.TargetAccuracyRate = 85.0;
                    planModified = true;
                }

                if (plan.TargetEndDate < plan.StartDate)
                {
                    plan.TargetEndDate = plan.StartDate.AddDays(7);
                    planModified = true;
                }

                if (plan.SupervisionNudgeCount < 0)
                {
                    plan.SupervisionNudgeCount = 0;
                    planModified = true;
                }

                // B. 子任务领域不变量校准与完成状态对齐
                foreach (var task in plan.Tasks)
                {
                    bool taskModified = false;

                    if (task.TargetCount < 1)
                    {
                        task.TargetCount = 1;
                        taskModified = true;
                    }

                    if (task.CompletedCount < 0)
                    {
                        task.CompletedCount = 0;
                        taskModified = true;
                    }

                    if (task.TargetAccuracy < 50.0 || task.TargetAccuracy > 100.0)
                    {
                        task.TargetAccuracy = Math.Clamp(task.TargetAccuracy, 50.0, 100.0);
                        if (task.TargetAccuracy < 50.0) task.TargetAccuracy = 80.0;
                        taskModified = true;
                    }

                    // 若已达到目标题量但未标记达标，自动推进为达标
                    if (task.CompletedCount >= task.TargetCount && !task.IsCompleted)
                    {
                        task.IsCompleted = true;
                        task.CompletedAt ??= DateTime.Now;
                        taskModified = true;
                    }
                    // 若已标记达标但完成题量小于目标题量，校准完成数
                    else if (task.IsCompleted && task.CompletedCount < task.TargetCount)
                    {
                        task.CompletedCount = task.TargetCount;
                        taskModified = true;
                    }

                    if (taskModified)
                    {
                        healedCount++;
                    }
                }

                // C. 计划整体完成态拓扑对齐
                bool allTasksCompleted = plan.Tasks.Count > 0 && plan.Tasks.All(t => t.IsCompleted);

                // 若所有子任务已全部达标，但计划仍处于 Active 状态，自动推进到 Completed
                if (allTasksCompleted && plan.Status == StudyPlanStatus.Active)
                {
                    plan.Status = StudyPlanStatus.Completed;
                    plan.CompletedDate ??= DateTime.Now;
                    plan.UpdatedAt = DateTime.Now;
                    planModified = true;
                }
                // 若处于 Completed 状态但没有完成时间戳，填补时间戳
                else if (plan.Status == StudyPlanStatus.Completed && plan.CompletedDate == null)
                {
                    plan.CompletedDate = plan.UpdatedAt != default ? plan.UpdatedAt : DateTime.Now;
                    planModified = true;
                }
                // 若处于 Active 状态但任务并未全部完成，却有 CompletedDate，清除异常完成时间戳
                else if (plan.Status == StudyPlanStatus.Active && !allTasksCompleted && plan.CompletedDate != null)
                {
                    plan.CompletedDate = null;
                    planModified = true;
                }

                if (plan.CompletedDate.HasValue && plan.CompletedDate.Value < plan.StartDate)
                {
                    plan.CompletedDate = plan.StartDate;
                    planModified = true;
                }

                if (plan.UpdatedAt < plan.CreatedAt)
                {
                    plan.UpdatedAt = plan.CreatedAt;
                    planModified = true;
                }

                if (planModified)
                {
                    healedCount++;
                }
            }

            // 2. 多重活跃计划冲突收敛（去重）：同一学生只允许一份 Active 计划，保留最新创建的一份，其余转为 Adjusted
            var userActivePlans = plans
                .Where(p => p.Status == StudyPlanStatus.Active)
                .GroupBy(p => p.UserId)
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var group in userActivePlans)
            {
                // 按创建时间倒序排，最新保留为 Active
                var sorted = group.OrderByDescending(p => p.CreatedAt).ToList();
                for (int i = 1; i < sorted.Count; i++)
                {
                    sorted[i].Status = StudyPlanStatus.Adjusted;
                    sorted[i].UpdatedAt = DateTime.Now;
                    healedCount++;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("StudyPlanInvariantSelfHealing", "Success", $"校准并自愈了 {healedCount} 项学习计划领域不变量与多活跃计划冲突");
            }

            return healedCount;
        }

        public async Task<int> HealStudentParentBindingInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            int healedCount = 0;

            var bindings = await db.StudentParentBindings.ToListAsync();

            // 1. 清理无效自我绑定 (ParentUserId == StudentUserId)
            var selfBindings = bindings.Where(b => b.ParentUserId == b.StudentUserId).ToList();
            if (selfBindings.Count > 0)
            {
                db.StudentParentBindings.RemoveRange(selfBindings);
                healedCount += selfBindings.Count;
            }

            // 2. 去除重复冗余绑定副本 (相同 ParentUserId 与 StudentUserId)
            var duplicateGroups = bindings
                .Where(b => b.ParentUserId != b.StudentUserId)
                .GroupBy(b => new { b.ParentUserId, b.StudentUserId })
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var group in duplicateGroups)
            {
                // 保留创建时间最早的一条合法记录
                var canonical = group.OrderBy(b => b.CreatedAt).First();
                var duplicatesToRemove = group.Where(b => b.Id != canonical.Id).ToList();
                if (duplicatesToRemove.Count > 0)
                {
                    db.StudentParentBindings.RemoveRange(duplicatesToRemove);
                    healedCount += duplicatesToRemove.Count;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("StudentParentBindingInvariantSelfHealing", "Success", $"清理并自愈了 {healedCount} 条无效自我监护与冗余绑定记录");
            }

            return healedCount;
        }

        public async Task<int> HealUserFavoriteInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            int healedCount = 0;
            var favorites = await db.UserFavorites.ToListAsync();

            var duplicateGroups = favorites
                .GroupBy(f => new { f.UserId, f.QuestionId })
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var group in duplicateGroups)
            {
                // 保留最早创建的一条合法收藏记录
                var canonical = group.OrderBy(f => f.CreatedAt).First();
                var duplicatesToRemove = group.Where(f => f.Id != canonical.Id).ToList();
                if (duplicatesToRemove.Count > 0)
                {
                    db.UserFavorites.RemoveRange(duplicatesToRemove);
                    healedCount += duplicatesToRemove.Count;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("UserFavoriteInvariantSelfHealing", "Success", $"清理并自愈了 {healedCount} 条收藏夹冗余重复副本");
            }

            return healedCount;
        }

        public async Task<int> HealPracticeRecordInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var records = await db.PracticeRecords.ToListAsync();
            int healedCount = 0;

            foreach (var r in records)
            {
                bool changed = false;

                // A. 答题用时校准 (不能为负数，超过 24 小时异常挂机限制收敛至 86400 秒)
                if (r.TimeTakenSeconds < 0)
                {
                    r.TimeTakenSeconds = 0;
                    changed = true;
                }
                else if (r.TimeTakenSeconds > 86400)
                {
                    r.TimeTakenSeconds = 86400;
                    changed = true;
                }

                // B. 答题时连击数校准 (不能为负数)
                if (r.ComboAtAnswer < 0)
                {
                    r.ComboAtAnswer = 0;
                    changed = true;
                }

                // C. 经验值与金币校准 (不能为负数)
                if (r.EarnedExp < 0)
                {
                    r.EarnedExp = 0;
                    changed = true;
                }

                if (r.EarnedCoins < 0)
                {
                    r.EarnedCoins = 0;
                    changed = true;
                }

                // D. 答题时间戳未来异常漂移或远古脏数据校准
                if (r.AnsweredAt > DateTime.Now.AddDays(1) || r.AnsweredAt < new DateTime(2020, 1, 1))
                {
                    r.AnsweredAt = DateTime.Now;
                    changed = true;
                }

                if (changed) healedCount++;
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("PracticeRecordInvariantSelfHealing", "Success", $"校准并自愈了 {healedCount} 条异常学生答题流水领域不变量");
            }

            return healedCount;
        }

        public async Task<int> HealCorruptedQuestionsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            int healedCount = 0;

            // 1. 修复选择题中 OptionsJson 破损（为空、空白或非 JSON 数组）的试题
            var corruptedChoiceQuestions = await db.Questions
                .Where(q => (q.Type == QuestionType.SingleChoice || q.Type == QuestionType.MultipleChoice) &&
                            (string.IsNullOrWhiteSpace(q.OptionsJson) || !q.OptionsJson.Trim().StartsWith("[")))
                .ToListAsync();

            foreach (var q in corruptedChoiceQuestions)
            {
                var extracted = ExtractOptionsFromStem(q.Stem, out var cleanedStem);
                if (extracted.Count >= 2)
                {
                    q.OptionsJson = System.Text.Json.JsonSerializer.Serialize(extracted, new System.Text.Json.JsonSerializerOptions
                    {
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    });
                    if (!string.IsNullOrWhiteSpace(cleanedStem) && cleanedStem != q.Stem)
                    {
                        q.Stem = cleanedStem;
                    }
                }
                else
                {
                    var defaultOptions = new[] { "A. 选项A", "B. 选项B", "C. 选项C", "D. 选项D" };
                    q.OptionsJson = System.Text.Json.JsonSerializer.Serialize(defaultOptions, new System.Text.Json.JsonSerializerOptions
                    {
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    });
                }
                healedCount++;
            }

            // 2. 清理题干为空白的无意义脏数据试题及其级联引用
            var unservableQuestions = await db.Questions
                .Where(q => string.IsNullOrWhiteSpace(q.Stem))
                .ToListAsync();

            if (unservableQuestions.Count > 0)
            {
                var unservableIds = unservableQuestions.Select(q => q.Id).ToHashSet();

                var relatedErrors = await db.ErrorItems.Where(e => unservableIds.Contains(e.QuestionId)).ToListAsync();
                if (relatedErrors.Count > 0) db.ErrorItems.RemoveRange(relatedErrors);

                var relatedRecords = await db.PracticeRecords.Where(r => unservableIds.Contains(r.QuestionId)).ToListAsync();
                if (relatedRecords.Count > 0) db.PracticeRecords.RemoveRange(relatedRecords);

                var relatedFavorites = await db.UserFavorites.Where(f => unservableIds.Contains(f.QuestionId)).ToListAsync();
                if (relatedFavorites.Count > 0) db.UserFavorites.RemoveRange(relatedFavorites);

                var relatedLogs = await db.LlmGenerationLogs.Where(l => l.QuestionId.HasValue && unservableIds.Contains(l.QuestionId.Value)).ToListAsync();
                if (relatedLogs.Count > 0)
                {
                    foreach (var log in relatedLogs)
                    {
                        log.QuestionId = null;
                    }
                }

                db.Questions.RemoveRange(unservableQuestions);
                healedCount += unservableQuestions.Count;
            }

            // 3. 修复难度越界、经验奖励异常与关键元数据缺失
            var allQuestions = await db.Questions.ToListAsync();
            var unservableSet = unservableQuestions.Select(q => q.Id).ToHashSet();
            var choiceSet = corruptedChoiceQuestions.Select(q => q.Id).ToHashSet();

            foreach (var q in allQuestions)
            {
                if (unservableSet.Contains(q.Id)) continue;

                bool modified = false;
                if (q.Difficulty < 1 || q.Difficulty > 5)
                {
                    q.Difficulty = Math.Clamp(q.Difficulty, 1, 5);
                    modified = true;
                }
                if (q.BaseExpReward < 0 || q.BaseExpReward > 100)
                {
                    q.BaseExpReward = Math.Clamp(q.BaseExpReward, 0, 100);
                    modified = true;
                }
                if (string.IsNullOrWhiteSpace(q.Subject))
                {
                    q.Subject = "通用知识";
                    modified = true;
                }
                if (string.IsNullOrWhiteSpace(q.Category))
                {
                    q.Category = "基础概念";
                    modified = true;
                }
                if (string.IsNullOrWhiteSpace(q.GradeTarget))
                {
                    q.GradeTarget = "通用";
                    modified = true;
                }

                // 深度自愈：清洗题干、正确答案与选项中的隐藏零宽字符与残留 HTML 实体
                static string CleanInvisibleAndHtmlEntities(string str)
                {
                    if (string.IsNullOrEmpty(str)) return str;
                    return str.Replace("\u200B", "")
                              .Replace("\u200C", "")
                              .Replace("\u200D", "")
                              .Replace("\uFEFF", "")
                              .Replace("\u200E", "")
                              .Replace("\u200F", "")
                              .Replace("\u202A", "")
                              .Replace("\u202B", "")
                              .Replace("\u202C", "")
                              .Replace("\u00A0", " ")
                              .Replace("\u202F", " ")
                              .Replace("&nbsp;", " ")
                              .Replace("&amp;", "&")
                              .Replace("&lt;", "<")
                              .Replace("&gt;", ">")
                              .Replace("&quot;", "\"")
                              .Replace("&#39;", "'")
                              .Replace("&#x27;", "'")
                              .Replace("&ldquo;", "“")
                              .Replace("&rdquo;", "”")
                              .Replace("&lsquo;", "‘")
                              .Replace("&rsquo;", "’")
                              .Replace("&deg;", "°")
                              .Replace("&plusmn;", "±")
                              .Replace("&times;", "×")
                              .Replace("&divide;", "÷")
                              .Replace("&hellip;", "…")
                              .Replace("&mdash;", "—")
                              .Replace("&ndash;", "–")
                              .Replace("&le;", "≤")
                              .Replace("&ge;", "≥")
                              .Replace("&ne;", "≠")
                              .Replace("&asymp;", "≈")
                              .Replace("&infin;", "∞")
                              .Replace("&alpha;", "α")
                              .Replace("&beta;", "β")
                              .Replace("&gamma;", "γ")
                              .Replace("&theta;", "θ")
                              .Replace("&pi;", "π")
                              .Replace("&lambda;", "λ")
                              .Replace("&mu;", "μ")
                              .Replace("&Delta;", "Δ")
                              .Replace("&delta;", "δ")
                              .Replace("&Sigma;", "Σ")
                              .Replace("&Omega;", "Ω")
                              .Replace("&tau;", "τ")
                              .Replace("&nu;", "ν")
                              .Replace("&rho;", "ρ")
                              .Replace("&phi;", "φ")
                              .Replace("&Phi;", "Φ")
                              .Replace("&omega;", "ω")
                              .Replace("&eta;", "η")
                              .Replace("&epsilon;", "ε")
                              .Replace("&radic;", "√")
                              .Replace("&sum;", "∑")
                              .Replace("&int;", "∫")
                              .Replace("&prop;", "∝")
                              .Replace("&permil;", "‰")
                              .Replace("&#176;", "°")
                              .Replace("&#177;", "±")
                              .Replace("&#215;", "×")
                              .Replace("&#247;", "÷")
                              .Replace("&#8804;", "≤")
                              .Replace("&#8805;", "≥")
                              .Replace("&#8800;", "≠")
                              .Replace("&#8776;", "≈")
                              .Replace("&#8734;", "∞")
                              .Replace("&#8730;", "√")
                              .Replace("&#960;", "π")
                              .Replace("&#945;", "α")
                              .Replace("&#946;", "β")
                              .Replace("&#947;", "γ")
                              .Replace("&#955;", "λ")
                              .Replace("&#956;", "μ")
                              .Replace("&#969;", "ω")
                              .Replace("&#916;", "Δ")
                              .Replace("&#937;", "Ω")
                              .Replace("&#8721;", "∑")
                              .Replace("&#8747;", "∫")
                              .Replace("&#8733;", "∝")
                              .Replace("&plus;", "+")
                              .Replace("&minus;", "-")
                              .Replace("&#8722;", "-")
                              .Replace("&#43;", "+")
                              .Replace("&#45;", "-")
                              .Replace("&equiv;", "≡")
                              .Replace("&#8801;", "≡")
                              .Replace("&sim;", "∼")
                              .Replace("&#8764;", "∼")
                              .Replace("&ang;", "∠")
                              .Replace("&#8736;", "∠")
                              .Replace("&perp;", "⊥")
                              .Replace("&#8869;", "⊥")
                              .Replace("&there4;", "∴")
                              .Replace("&#8756;", "∴")
                              .Replace("&because;", "∵")
                              .Replace("&#8757;", "∵")
                              .Replace("&isin;", "∈")
                              .Replace("&#8712;", "∈")
                              .Replace("&notin;", "∉")
                              .Replace("&#8713;", "∉")
                              .Replace("&sub;", "⊂")
                              .Replace("&#8834;", "⊂")
                              .Replace("&sup;", "⊃")
                              .Replace("&#8835;", "⊃")
                              .Replace("&cap;", "∩")
                              .Replace("&#8745;", "∩")
                              .Replace("&cup;", "∪")
                              .Replace("&#8746;", "∪")
                              .Replace("&empty;", "∅")
                              .Replace("&#8709;", "∅")
                              .Replace("&#952;", "θ")
                              .Replace("&#948;", "δ")
                              .Replace("&#966;", "φ")
                              .Replace("&#961;", "ρ")
                              .Replace("&#951;", "η")
                              .Replace("&#957;", "ν")
                              .Replace("&#964;", "τ")
                              .Replace("&#949;", "ε")
                              .Replace("&approx;", "≈")
                              .Replace("&#8776;", "≈")
                              .Replace("&cong;", "≌")
                              .Replace("&#8773;", "≌")
                              .Replace("&part;", "∂")
                              .Replace("&#8706;", "∂")
                              .Replace("&nabla;", "∇")
                              .Replace("&#8711;", "∇")
                              .Replace("&prod;", "∏")
                              .Replace("&#8719;", "∏")
                              .Replace("&sup1;", "¹")
                              .Replace("&#185;", "¹")
                              .Replace("&sup2;", "²")
                              .Replace("&#178;", "²")
                              .Replace("&sup3;", "³")
                              .Replace("&#179;", "³")
                              .Replace("&frac12;", "½")
                              .Replace("&#189;", "½")
                              .Replace("&frac14;", "¼")
                              .Replace("&#188;", "¼")
                              .Replace("&frac34;", "¾")
                              .Replace("&#190;", "¾")
                              .Replace("&harr;", "↔")
                              .Replace("&#8596;", "↔")
                              .Replace("&rarr;", "→")
                              .Replace("&#8594;", "→")
                              .Replace("&larr;", "←")
                              .Replace("&#8592;", "←")
                              .Replace("&rArr;", "⇒")
                              .Replace("&#8658;", "⇒")
                              .Replace("&hArr;", "⇔")
                              .Replace("&#8660;", "⇔")
                              .Replace("&forall;", "∀")
                              .Replace("&#8704;", "∀")
                              .Replace("&exist;", "∃")
                              .Replace("&#8707;", "∃")
                              .Replace("&prime;", "′")
                              .Replace("&#8242;", "′")
                              .Replace("&Prime;", "″")
                              .Replace("&#8243;", "″")
                              .Replace("&parallel;", "∥")
                              .Replace("&#8741;", "∥")
                              .Replace("&#8739;", "|")
                              .Replace("&#124;", "|")
                              .Replace("&asymp;", "≈")
                              .Replace("&ne;", "≠")
                              .Replace("&le;", "≤")
                              .Replace("&ge;", "≥")
                              .Replace("&plusmn;", "±")
                              .Replace("&times;", "×")
                              .Replace("&divide;", "÷")
                              .Replace("&deg;", "°")
                              .Replace("&bull;", "·")
                              .Replace("&#8226;", "·")
                              .Replace("&sdot;", "·")
                              .Replace("&#8901;", "·")
                              .Replace("&infin;", "∞")
                              .Replace("&infinity;", "∞")
                              .Replace("&sube;", "⊆")
                              .Replace("&#8838;", "⊆")
                              .Replace("&supe;", "⊇")
                              .Replace("&#8839;", "⊇")
                              .Replace("&oplus;", "⊕")
                              .Replace("&#8853;", "⊕")
                              .Replace("&otimes;", "⊗")
                              .Replace("&#8855;", "⊗")
                              .Replace("&real;", "ℝ")
                              .Replace("&#8476;", "ℝ")
                              .Replace("&#8484;", "ℤ")
                              .Replace("&#8469;", "ℕ")
                              .Replace("&#8474;", "ℚ")
                              .Replace("&#8450;", "ℂ")
                              .Replace("&kappa;", "κ")
                              .Replace("&#954;", "κ")
                              .Replace("&zeta;", "ζ")
                              .Replace("&#950;", "ζ")
                              .Replace("&chi;", "χ")
                              .Replace("&#967;", "χ")
                              .Replace("&psi;", "ψ")
                              .Replace("&#968;", "ψ")
                              .Replace("&Psi;", "Ψ")
                              .Replace("&#936;", "Ψ")
                              .Replace("&Theta;", "Θ")
                              .Replace("&#920;", "Θ")
                              .Replace("&Lambda;", "Λ")
                              .Replace("&#923;", "Λ")
                              .Replace("&Xi;", "Ξ")
                              .Replace("&#926;", "Ξ")
                              .Replace("&Sigma;", "Σ")
                              .Replace("&#931;", "Σ")
                              .Replace("&sigma;", "σ")
                              .Replace("&#963;", "σ")
                              .Replace("&and;", "∧")
                              .Replace("&#8743;", "∧")
                              .Replace("&or;", "∨")
                              .Replace("&#8744;", "∨")
                              .Replace("&not;", "¬")
                              .Replace("&#172;", "¬");
                }

                if (!string.IsNullOrEmpty(q.Stem))
                {
                    var cleanedStem = CleanInvisibleAndHtmlEntities(q.Stem);
                    if (cleanedStem != q.Stem)
                    {
                        q.Stem = cleanedStem;
                        modified = true;
                    }
                }
                if (!string.IsNullOrEmpty(q.CorrectAnswer))
                {
                    var cleanedAns = CleanInvisibleAndHtmlEntities(q.CorrectAnswer);
                    if (cleanedAns != q.CorrectAnswer)
                    {
                        q.CorrectAnswer = cleanedAns;
                        modified = true;
                    }
                }
                if (!string.IsNullOrEmpty(q.OptionsJson))
                {
                    var cleanedOpts = CleanInvisibleAndHtmlEntities(q.OptionsJson);
                    if (cleanedOpts != q.OptionsJson)
                    {
                        q.OptionsJson = cleanedOpts;
                        modified = true;
                    }
                }
                if (!string.IsNullOrEmpty(q.StandardAnalysis))
                {
                    var cleanedAnalysis = CleanInvisibleAndHtmlEntities(q.StandardAnalysis);
                    if (cleanedAnalysis != q.StandardAnalysis)
                    {
                        q.StandardAnalysis = cleanedAnalysis;
                        modified = true;
                    }
                }

                // 领域不变量：公开可见性与审批发布状态对齐自愈
                if (q.PublishStatus == PublishStatusEnum.Rejected || q.PublishStatus == PublishStatusEnum.Pending)
                {
                    if (q.IsPublic)
                    {
                        q.IsPublic = false;
                        modified = true;
                    }
                }
                else if (q.IsPublic && q.PublishStatus == PublishStatusEnum.Private)
                {
                    q.PublishStatus = PublishStatusEnum.Approved;
                    modified = true;
                }
                else if (!q.IsPublic && q.PublishStatus == PublishStatusEnum.Approved)
                {
                    q.IsPublic = true;
                    modified = true;
                }

                if (IsJudgementQuestion(q))
                {
                    if (q.Type == QuestionType.SingleChoice)
                    {
                        bool needOptionsHeal = false;
                        if (string.IsNullOrWhiteSpace(q.OptionsJson) || q.OptionsJson.Trim() == "[]")
                        {
                            needOptionsHeal = true;
                        }
                        else
                        {
                            try
                            {
                                var opts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson);
                                if (opts == null || opts.Count != 2 || !opts.Contains("正确") || !opts.Contains("错误"))
                                    needOptionsHeal = true;
                            }
                            catch { needOptionsHeal = true; }
                        }
                        if (needOptionsHeal)
                        {
                            q.OptionsJson = "[\"正确\",\"错误\"]";
                            modified = true;
                        }
                    }
                    else
                    {
                        if (!string.IsNullOrWhiteSpace(q.OptionsJson) && q.OptionsJson.Trim() != "[]")
                        {
                            q.OptionsJson = "[]";
                            modified = true;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(q.CorrectAnswer))
                    {
                        q.CorrectAnswer = "正确";
                        modified = true;
                    }
                    else
                    {
                        string normalized;
                        if (PracticeService.TryNormalizeJudgement(q.CorrectAnswer, out var isTrue))
                        {
                            normalized = isTrue ? "正确" : "错误";
                        }
                        else
                        {
                            normalized = "正确";
                        }

                        if (q.CorrectAnswer != normalized)
                        {
                            q.CorrectAnswer = normalized;
                            modified = true;
                        }
                    }
                }
                else if (q.Type == QuestionType.SingleChoice)
                {
                    bool needOptionsHeal = false;
                    List<string>? currentOpts = null;
                    if (string.IsNullOrWhiteSpace(q.OptionsJson) || q.OptionsJson.Trim() == "[]")
                    {
                        needOptionsHeal = true;
                    }
                    else
                    {
                        try
                        {
                            currentOpts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson);
                            if (currentOpts == null || currentOpts.Count < 2 || currentOpts.Any(string.IsNullOrWhiteSpace))
                            {
                                needOptionsHeal = true;
                            }
                            else
                            {
                                var nonBlank = currentOpts.Select(o => o.Trim()).Where(o => !string.IsNullOrEmpty(o)).ToList();
                                if (nonBlank.Distinct(StringComparer.OrdinalIgnoreCase).Count() < nonBlank.Count)
                                {
                                    needOptionsHeal = true;
                                }
                            }
                        }
                        catch { needOptionsHeal = true; }
                    }
                    if (needOptionsHeal)
                    {
                        var healed = new List<string>();
                        if (currentOpts != null)
                        {
                            foreach (var opt in currentOpts)
                            {
                                var t = opt?.Trim();
                                if (!string.IsNullOrWhiteSpace(t) && !healed.Any(h => string.Equals(h, t, StringComparison.OrdinalIgnoreCase)))
                                {
                                    healed.Add(t);
                                }
                            }
                        }
                        var fallbackPool = new[] { "选项A", "选项B", "选项C", "选项D" };
                        foreach (var f in fallbackPool)
                        {
                            if (healed.Count >= 4) break;
                            if (!healed.Any(h => string.Equals(h, f, StringComparison.OrdinalIgnoreCase)))
                            {
                                healed.Add(f);
                            }
                        }
                        if (healed.Count < 2)
                        {
                            var extracted = ExtractOptionsFromStem(q.Stem, out var cleanedStem);
                            if (extracted.Count >= 2)
                            {
                                healed = extracted;
                                if (!string.IsNullOrWhiteSpace(cleanedStem) && cleanedStem != q.Stem)
                                {
                                    q.Stem = cleanedStem;
                                }
                            }
                            else
                            {
                                healed = new List<string> { "选项A", "选项B", "选项C", "选项D" };
                            }
                        }
                        q.OptionsJson = System.Text.Json.JsonSerializer.Serialize(healed, new System.Text.Json.JsonSerializerOptions
                        {
                            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                        });
                        modified = true;
                    }

                    if (string.IsNullOrWhiteSpace(q.CorrectAnswer))
                    {
                        q.CorrectAnswer = "A";
                        modified = true;
                    }
                    else
                    {
                        var raw = q.CorrectAnswer.Trim();
                        raw = CleanAnswerPrefixes(raw);
                        if (raw.StartsWith("[") && raw.EndsWith("]"))
                        {
                            raw = raw.Trim('[', ']', '"', '\'', ' ');
                        }
                        raw = raw.TrimEnd('.', '、', ';', '；', ' ', ')', '）');
                        raw = raw.TrimStart('(', '（');
                        raw = ExtractChoiceLetter(raw);
                        raw = raw.ToUpperInvariant();
                        if (raw.Length == 1 && raw[0] >= '1' && raw[0] <= '9')
                        {
                            raw = ((char)('A' + (raw[0] - '1'))).ToString();
                        }
                        if (q.CorrectAnswer != raw)
                        {
                            q.CorrectAnswer = raw;
                            modified = true;
                        }
                    }
                }
                else if (q.Type == QuestionType.MultipleChoice)
                {
                    bool needOptionsHeal = false;
                    List<string>? currentOpts = null;
                    if (string.IsNullOrWhiteSpace(q.OptionsJson) || q.OptionsJson.Trim() == "[]")
                    {
                        needOptionsHeal = true;
                    }
                    else
                    {
                        try
                        {
                            currentOpts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson);
                            if (currentOpts == null || currentOpts.Count < 2 || currentOpts.Any(string.IsNullOrWhiteSpace))
                            {
                                needOptionsHeal = true;
                            }
                            else
                            {
                                var nonBlank = currentOpts.Select(o => o.Trim()).Where(o => !string.IsNullOrEmpty(o)).ToList();
                                if (nonBlank.Distinct(StringComparer.OrdinalIgnoreCase).Count() < nonBlank.Count)
                                {
                                    needOptionsHeal = true;
                                }
                            }
                        }
                        catch { needOptionsHeal = true; }
                    }
                    if (needOptionsHeal)
                    {
                        var healed = new List<string>();
                        if (currentOpts != null)
                        {
                            foreach (var opt in currentOpts)
                            {
                                var t = opt?.Trim();
                                if (!string.IsNullOrWhiteSpace(t) && !healed.Any(h => string.Equals(h, t, StringComparison.OrdinalIgnoreCase)))
                                {
                                    healed.Add(t);
                                }
                            }
                        }
                        var fallbackPool = new[] { "选项A", "选项B", "选项C", "选项D" };
                        foreach (var f in fallbackPool)
                        {
                            if (healed.Count >= 4) break;
                            if (!healed.Any(h => string.Equals(h, f, StringComparison.OrdinalIgnoreCase)))
                            {
                                healed.Add(f);
                            }
                        }
                        if (healed.Count < 2)
                        {
                            var extracted = ExtractOptionsFromStem(q.Stem, out var cleanedStem);
                            if (extracted.Count >= 2)
                            {
                                healed = extracted;
                                if (!string.IsNullOrWhiteSpace(cleanedStem) && cleanedStem != q.Stem)
                                {
                                    q.Stem = cleanedStem;
                                }
                            }
                            else
                            {
                                healed = new List<string> { "选项A", "选项B", "选项C", "选项D" };
                            }
                        }
                        q.OptionsJson = System.Text.Json.JsonSerializer.Serialize(healed, new System.Text.Json.JsonSerializerOptions
                        {
                            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                        });
                        modified = true;
                    }

                    if (string.IsNullOrWhiteSpace(q.CorrectAnswer))
                    {
                        q.CorrectAnswer = "AB";
                        modified = true;
                    }
                    else
                    {
                        var raw = q.CorrectAnswer.Trim();
                        raw = CleanAnswerPrefixes(raw);
                        if (raw.StartsWith("[") && raw.EndsWith("]"))
                        {
                            raw = raw.Trim('[', ']', ' ');
                            raw = raw.Replace("\"", "").Replace("'", "").Replace("、", ",");
                            raw = System.Text.RegularExpressions.Regex.Replace(raw, @"\s*,\s*", ",");
                            raw = raw.Trim(' ', ',');
                            raw = raw.ToUpperInvariant();
                        }
                        else
                        {
                            raw = raw.TrimEnd('.', '。', '、', ';', '；', ' ');
                            if (raw.StartsWith("选") || raw.EndsWith("选项") || raw.EndsWith("项"))
                            {
                                raw = ExtractMultipleChoiceLetters(raw);
                            }
                            else
                            {
                                raw = raw.ToUpperInvariant();
                            }
                        }
                        if (q.CorrectAnswer != raw)
                        {
                            q.CorrectAnswer = raw;
                            modified = true;
                        }
                    }
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(q.OptionsJson) && q.OptionsJson.Trim() != "[]")
                    {
                        q.OptionsJson = "[]";
                        modified = true;
                    }

                    if (q.Type == QuestionType.FillInBlank || q.Type == QuestionType.ShortAnswer || q.Type == QuestionType.EssayAnalysis)
                    {
                        if (string.IsNullOrWhiteSpace(q.CorrectAnswer))
                        {
                            q.CorrectAnswer = "待补充答案";
                            modified = true;
                        }
                        else
                        {
                            var cleaned = q.CorrectAnswer.Trim();
                            cleaned = CleanAnswerPrefixes(cleaned);
                            if ((cleaned.StartsWith("\"") && cleaned.EndsWith("\"") && cleaned.Length > 1) ||
                                (cleaned.StartsWith("“") && cleaned.EndsWith("”") && cleaned.Length > 1) ||
                                (cleaned.StartsWith("【") && cleaned.EndsWith("】") && cleaned.Length > 1) ||
                                (cleaned.StartsWith("[") && cleaned.EndsWith("]") && cleaned.Length > 1))
                            {
                                cleaned = cleaned.Substring(1, cleaned.Length - 2).Trim();
                            }
                            cleaned = CleanAnswerPrefixes(cleaned);
                            if (q.CorrectAnswer != cleaned)
                            {
                                q.CorrectAnswer = cleaned;
                                modified = true;
                            }
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(q.StandardAnalysis))
                {
                    var sa = q.StandardAnalysis.Trim();
                    bool saModified = false;
                    while (true)
                    {
                        if (sa.StartsWith("解析：解析：", StringComparison.OrdinalIgnoreCase)) { sa = "解析：" + sa.Substring(6).Trim(); saModified = true; }
                        else if (sa.StartsWith("解析:解析:", StringComparison.OrdinalIgnoreCase)) { sa = "解析:" + sa.Substring(6).Trim(); saModified = true; }
                        else if (sa.StartsWith("【解析】【解析】", StringComparison.OrdinalIgnoreCase)) { sa = "【解析】" + sa.Substring(8).Trim(); saModified = true; }
                        else if (sa.StartsWith("解析：【解析】", StringComparison.OrdinalIgnoreCase)) { sa = "解析：" + sa.Substring(7).Trim(); saModified = true; }
                        else if (sa.StartsWith("【解析】解析：", StringComparison.OrdinalIgnoreCase)) { sa = "【解析】" + sa.Substring(7).Trim(); saModified = true; }
                        else if (sa.StartsWith("解析:【解析】", StringComparison.OrdinalIgnoreCase)) { sa = "解析:" + sa.Substring(6).Trim(); saModified = true; }
                        else if (sa.StartsWith("【解析】解析:", StringComparison.OrdinalIgnoreCase)) { sa = "【解析】" + sa.Substring(7).Trim(); saModified = true; }
                        else { break; }
                    }
                    if (saModified && q.StandardAnalysis != sa)
                    {
                        q.StandardAnalysis = sa;
                        modified = true;
                    }
                }

                if (modified && !choiceSet.Contains(q.Id))
                {
                    healedCount++;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("QuestionIntegritySelfHealing", "Success", $"自愈修复并清理了 {healedCount} 道格式损坏/选项破损试题");
            }

            return healedCount;
        }

        public async Task<DataIntegrityHealAllResultDto> HealAllInvariantsAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new DataIntegrityHealAllResultDto();

            try
            {
                // 1. 清理孤儿记录
                var purgeRes = await PurgeOrphanedRecordsAsync();
                result.PurgedOrphansCount = purgeRes.TotalPurgedCount;
                if (result.PurgedOrphansCount > 0)
                    result.OperationsExecuted.Add($"清理孤儿记录: {result.PurgedOrphansCount} 条");

                // 2. 题库去重
                var dedupRes = await DeduplicateQuestionsAsync();
                result.DeduplicatedQuestionsCount = dedupRes.DuplicateQuestionsPurged;
                if (result.DeduplicatedQuestionsCount > 0)
                    result.OperationsExecuted.Add($"题库去重: 清理 {result.DeduplicatedQuestionsCount} 道冗余副本");

                // 3. 试题选项与破损试题自愈
                result.HealedCorruptedQuestionsCount = await HealCorruptedQuestionsAsync();
                if (result.HealedCorruptedQuestionsCount > 0)
                    result.OperationsExecuted.Add($"试题格式与选项自愈: 修复/清理 {result.HealedCorruptedQuestionsCount} 道试题");

                // 4. 用户资产与等级校准
                result.HealedBalancesCount = await HealGamificationInvariantsAsync();
                if (result.HealedBalancesCount > 0)
                    result.OperationsExecuted.Add($"游戏化资产与等级校准: 修复 {result.HealedBalancesCount} 个用户");

                // 5. 学习计划与任务领域不变量自愈
                result.HealedStudyPlansCount = await HealStudyPlanInvariantsAsync();
                if (result.HealedStudyPlansCount > 0)
                    result.OperationsExecuted.Add($"学习计划领域不变量自愈: 修正 {result.HealedStudyPlansCount} 项记录");

                // 6. 作业分配领域不变量自愈
                result.HealedHomeworkCount = await HealHomeworkAssignmentInvariantsAsync();
                if (result.HealedHomeworkCount > 0)
                    result.OperationsExecuted.Add($"作业分配领域不变量自愈: 修正 {result.HealedHomeworkCount} 份作业");

                // 7. 错题副本状态一致性修复
                result.HealedErrorBooksCount = await HealErrorBookInvariantsAsync();
                if (result.HealedErrorBooksCount > 0)
                    result.OperationsExecuted.Add($"错题副本领域不变量自愈: 修正 {result.HealedErrorBooksCount} 条记录");

                // 8. 家校监护绑定自愈
                result.HealedBindingsCount = await HealStudentParentBindingInvariantsAsync();
                if (result.HealedBindingsCount > 0)
                    result.OperationsExecuted.Add($"家校监护绑定自愈: 清理 {result.HealedBindingsCount} 条异常绑定");

                // 9. 收藏夹冗余自愈
                result.HealedFavoritesCount = await HealUserFavoriteInvariantsAsync();
                if (result.HealedFavoritesCount > 0)
                    result.OperationsExecuted.Add($"收藏夹冗余副本自愈: 清理 {result.HealedFavoritesCount} 条重复记录");

                // 10. 答题流水领域不变量自愈
                result.HealedPracticeRecordsCount = await HealPracticeRecordInvariantsAsync();
                if (result.HealedPracticeRecordsCount > 0)
                    result.OperationsExecuted.Add($"答题流水领域不变量自愈: 修正 {result.HealedPracticeRecordsCount} 条记录");

                // 11. 用户成就重复副本自愈
                result.HealedUserAchievementsCount = await HealUserAchievementInvariantsAsync();
                if (result.HealedUserAchievementsCount > 0)
                    result.OperationsExecuted.Add($"用户成就重复副本自愈: 清理 {result.HealedUserAchievementsCount} 条冗余记录");

                // 12. 大模型推理日志领域不变量自愈
                result.HealedLlmLogsCount = await HealLlmLogInvariantsAsync();
                if (result.HealedLlmLogsCount > 0)
                    result.OperationsExecuted.Add($"大模型推理日志自愈: 修正 {result.HealedLlmLogsCount} 条日志指标");

                // 13. 课程学科考点配置自愈
                result.HealedCurriculumConfigsCount = await HealCurriculumSubjectConfigInvariantsAsync();
                if (result.HealedCurriculumConfigsCount > 0)
                    result.OperationsExecuted.Add($"课程考点配置自愈: 合并修复 {result.HealedCurriculumConfigsCount} 项课程学科配置");

                // 14. 学情闭环演进洞察领域不变量自愈
                result.HealedInsightsCount = await HealClosedLoopInsightInvariantsAsync();
                if (result.HealedInsightsCount > 0)
                    result.OperationsExecuted.Add($"学情闭环洞察自愈: 纠偏去重 {result.HealedInsightsCount} 项洞察不变量");

                // 15. 成就目录基础定义不变量自愈
                result.HealedAchievementsCount = await HealAchievementInvariantsAsync();
                if (result.HealedAchievementsCount > 0)
                    result.OperationsExecuted.Add($"成就目录定义自愈: 合并修复 {result.HealedAchievementsCount} 项成就定义与关联重定向");

                // 16. 学习任务领域不变量与父级计划状态自愈
                result.HealedStudyPlanTasksCount = await HealStudyPlanTaskInvariantsAsync();
                if (result.HealedStudyPlanTasksCount > 0)
                    result.OperationsExecuted.Add($"学习计划任务自愈: 修正并闭环 {result.HealedStudyPlanTasksCount} 项任务目标与计划状态");

                // 17. 用户成就状态与时序漂移自愈
                result.HealedUserAchievementStatesCount = await HealUserAchievementStateInvariantsAsync();
                if (result.HealedUserAchievementStatesCount > 0)
                    result.OperationsExecuted.Add($"用户成就状态时序自愈: 校准修复 {result.HealedUserAchievementStatesCount} 项成就时间戳漂移");

                sw.Stop();
                result.ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds;
                result.Success = true;
                result.Message = result.TotalHealedCount > 0
                    ? $"全量自愈编排执行完成：共自愈收敛 {result.TotalHealedCount} 项领域不变量异常 (耗时 {result.ElapsedMilliseconds:F1}ms)"
                    : $"全量自愈编排校验完成：全库各领域实体状态完全健康，无异常不变量 (耗时 {result.ElapsedMilliseconds:F1}ms)";

                RecordArchitectureEvent("OrchestratedDomainHealing", "Success", result.Message, result.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.Success = false;
                result.ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds;
                result.Message = $"全量自愈编排执行失败: {ex.Message}";
                RecordArchitectureEvent("OrchestratedDomainHealing", "Error", result.Message, result.ElapsedMilliseconds);
            }

            return result;
        }

        public async Task<int> HealUserAchievementInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var userAchievements = await db.UserAchievements.ToListAsync();
            var duplicateGroups = userAchievements
                .GroupBy(a => new { a.UserId, a.AchievementId })
                .Where(g => g.Count() > 1)
                .ToList();

            int healedCount = 0;
            foreach (var group in duplicateGroups)
            {
                var canonical = group.OrderBy(a => a.UnlockedAt).First();
                var duplicatesToRemove = group.Where(a => a.Id != canonical.Id).ToList();
                if (duplicatesToRemove.Count > 0)
                {
                    db.UserAchievements.RemoveRange(duplicatesToRemove);
                    healedCount += duplicatesToRemove.Count;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("HealUserAchievements", "Success", $"自愈清理 {healedCount} 条用户成就重复解锁冗余副本");
            }

            return healedCount;
        }

        public async Task<int> HealLlmLogInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var llmLogs = await db.LlmGenerationLogs.ToListAsync();
            int healedCount = 0;

            foreach (var log in llmLogs)
            {
                bool changed = false;

                if (log.PromptTokens < 0)
                {
                    log.PromptTokens = 0;
                    changed = true;
                }

                if (log.CompletionTokens < 0)
                {
                    log.CompletionTokens = 0;
                    changed = true;
                }

                int expectedTotal = log.PromptTokens + log.CompletionTokens;
                if (log.TotalTokens != expectedTotal)
                {
                    log.TotalTokens = expectedTotal;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(log.ModelName))
                {
                    log.ModelName = "unknown-model";
                    changed = true;
                }

                if (changed) healedCount++;
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("HealLlmLogs", "Success", $"自愈纠偏 {healedCount} 条大模型推理日志指标与模型标识");
            }

            return healedCount;
        }

        public async Task<int> HealCurriculumSubjectConfigInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var configs = await db.CurriculumSubjectConfigs.ToListAsync();
            int healedCount = 0;

            // 1. 修复空年级或学科的脏数据（如果有）
            var invalidEmpty = configs.Where(c => string.IsNullOrWhiteSpace(c.Grade) || string.IsNullOrWhiteSpace(c.Subject)).ToList();
            if (invalidEmpty.Count > 0)
            {
                db.CurriculumSubjectConfigs.RemoveRange(invalidEmpty);
                healedCount += invalidEmpty.Count;
                foreach (var item in invalidEmpty)
                {
                    configs.Remove(item);
                }
            }

            // 2. 修复破损的 TopicsJson
            foreach (var cfg in configs)
            {
                bool jsonValid = false;
                List<string>? topics = null;
                if (!string.IsNullOrWhiteSpace(cfg.TopicsJson) && cfg.TopicsJson.Trim().StartsWith("[") && cfg.TopicsJson.Trim().EndsWith("]"))
                {
                    try
                    {
                        topics = System.Text.Json.JsonSerializer.Deserialize<List<string>>(cfg.TopicsJson);
                        if (topics != null) jsonValid = true;
                    }
                    catch
                    {
                        jsonValid = false;
                    }
                }

                if (!jsonValid || topics == null)
                {
                    var defaultTopics = new List<string> { "全部", "基础概念", "核心考点", "综合提升" };
                    cfg.TopicsJson = System.Text.Json.JsonSerializer.Serialize(defaultTopics);
                    cfg.UpdatedAt = DateTime.Now;
                    healedCount++;
                }
                else
                {
                    var cleanedTopics = topics
                        .Where(t => !string.IsNullOrWhiteSpace(t))
                        .Select(t => t.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    if (!cleanedTopics.Any(t => t.Equals("全部", StringComparison.OrdinalIgnoreCase)))
                    {
                        cleanedTopics.Insert(0, "全部");
                    }
                    var cleanJson = System.Text.Json.JsonSerializer.Serialize(cleanedTopics);
                    if (cleanJson != cfg.TopicsJson)
                    {
                        cfg.TopicsJson = cleanJson;
                        cfg.UpdatedAt = DateTime.Now;
                        healedCount++;
                    }
                }
            }

            // 3. 针对相同 (Grade, Subject) 的重复配置进行智能合并与清理
            var duplicateGroups = configs
                .Where(c => !string.IsNullOrWhiteSpace(c.Grade) && !string.IsNullOrWhiteSpace(c.Subject))
                .GroupBy(c => new { Grade = c.Grade.Trim(), Subject = c.Subject.Trim() })
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var group in duplicateGroups)
            {
                var canonical = group.OrderBy(c => c.SortOrder).ThenBy(c => c.UpdatedAt).First();
                var redundantList = group.Where(c => c.Id != canonical.Id).ToList();

                // 合并考点列表 (保持 "全部" 在首位并去重)
                var mergedTopics = new List<string>();
                foreach (var item in group)
                {
                    try
                    {
                        var list = System.Text.Json.JsonSerializer.Deserialize<List<string>>(item.TopicsJson);
                        if (list != null)
                        {
                            foreach (var t in list)
                            {
                                var clean = t.Trim();
                                if (!string.IsNullOrEmpty(clean) && !mergedTopics.Contains(clean, StringComparer.OrdinalIgnoreCase))
                                {
                                    mergedTopics.Add(clean);
                                }
                            }
                        }
                    }
                    catch { }
                }

                if (!mergedTopics.Contains("全部", StringComparer.OrdinalIgnoreCase))
                {
                    mergedTopics.Insert(0, "全部");
                }
                else
                {
                    mergedTopics.RemoveAll(t => t.Equals("全部", StringComparison.OrdinalIgnoreCase));
                    mergedTopics.Insert(0, "全部");
                }

                canonical.Grade = group.Key.Grade;
                canonical.Subject = group.Key.Subject;
                canonical.TopicsJson = System.Text.Json.JsonSerializer.Serialize(mergedTopics);
                canonical.UpdatedAt = DateTime.Now;

                db.CurriculumSubjectConfigs.RemoveRange(redundantList);
                healedCount += redundantList.Count;
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("HealCurriculumConfigs", "Success", $"自愈收敛 {healedCount} 项课程考点配置（合并去重或修复破损JSON）");
            }

            return healedCount;
        }

        public async Task<int> HealClosedLoopInsightInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var insights = await db.EvolutionClosedLoopInsights.ToListAsync();
            int healedCount = 0;

            // 1. 字段数值不变量纠偏 (潜力分在 0-100，攻克数与净化数非负)
            foreach (var ins in insights)
            {
                bool changed = false;

                if (ins.PotentialScore < 0)
                {
                    ins.PotentialScore = 0;
                    changed = true;
                }
                else if (ins.PotentialScore > 100)
                {
                    ins.PotentialScore = 100;
                    changed = true;
                }

                if (ins.WeaknessOvercomeCount < 0)
                {
                    ins.WeaknessOvercomeCount = 0;
                    changed = true;
                }

                if (ins.PurifiedErrorsCount < 0)
                {
                    ins.PurifiedErrorsCount = 0;
                    changed = true;
                }

                if (ins.AccuracyDelta < -100.0)
                {
                    ins.AccuracyDelta = -100.0;
                    changed = true;
                }
                else if (ins.AccuracyDelta > 100.0)
                {
                    ins.AccuracyDelta = 100.0;
                    changed = true;
                }

                if (double.IsNaN(ins.SpeedDeltaSeconds) || double.IsInfinity(ins.SpeedDeltaSeconds))
                {
                    ins.SpeedDeltaSeconds = 0.0;
                    changed = true;
                }
                else if (ins.SpeedDeltaSeconds < -86400.0)
                {
                    ins.SpeedDeltaSeconds = -86400.0;
                    changed = true;
                }
                else if (ins.SpeedDeltaSeconds > 86400.0)
                {
                    ins.SpeedDeltaSeconds = 86400.0;
                    changed = true;
                }

                if (ins.RootCauseDiagnosis == null) { ins.RootCauseDiagnosis = string.Empty; changed = true; }
                if (ins.CorrectivePrescription == null) { ins.CorrectivePrescription = string.Empty; changed = true; }
                if (ins.SuccessExperienceSummary == null) { ins.SuccessExperienceSummary = string.Empty; changed = true; }
                if (ins.NextEvolutionStrategy == null) { ins.NextEvolutionStrategy = string.Empty; changed = true; }
                if (ins.FailureReasonsCsv == null) { ins.FailureReasonsCsv = string.Empty; changed = true; }
                if (ins.SuccessExperiencesCsv == null) { ins.SuccessExperiencesCsv = string.Empty; changed = true; }

                if (ins.AnalyzedAt > DateTime.Now)
                {
                    ins.AnalyzedAt = DateTime.Now;
                    changed = true;
                }
                else if (ins.AnalyzedAt < new DateTime(2020, 1, 1))
                {
                    ins.AnalyzedAt = DateTime.Now;
                    changed = true;
                }

                if (changed) healedCount++;
            }

            // 2. 同一学员在同一秒内的重复洞察去重
            var duplicateGroups = insights
                .GroupBy(i => new { i.UserId, TimeKey = new DateTime(i.AnalyzedAt.Year, i.AnalyzedAt.Month, i.AnalyzedAt.Day, i.AnalyzedAt.Hour, i.AnalyzedAt.Minute, i.AnalyzedAt.Second) })
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var group in duplicateGroups)
            {
                var canonical = group.OrderByDescending(i => (i.RootCauseDiagnosis?.Length ?? 0) + (i.SuccessExperienceSummary?.Length ?? 0)).First();
                var redundantList = group.Where(i => i.Id != canonical.Id).ToList();
                if (redundantList.Count > 0)
                {
                    db.EvolutionClosedLoopInsights.RemoveRange(redundantList);
                    healedCount += redundantList.Count;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("HealClosedLoopInsights", "Success", $"自愈纠偏 {healedCount} 项学情闭环演进洞察领域不变量与重复副本");
            }

            return healedCount;
        }

        public async Task<int> HealAchievementInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var achievements = await db.Achievements.ToListAsync();
            var userAchievements = await db.UserAchievements.ToListAsync();
            int healedCount = 0;

            // 1. 规范化成就奖励与定义字段 (经验/金币非负，标题/标识非空并去除首尾空白)
            foreach (var ach in achievements)
            {
                bool changed = false;
                if (ach.RewardExp < 0)
                {
                    ach.RewardExp = 0;
                    changed = true;
                }
                else if (ach.RewardExp > 10000)
                {
                    ach.RewardExp = 10000;
                    changed = true;
                }

                if (ach.RewardCoins < 0)
                {
                    ach.RewardCoins = 0;
                    changed = true;
                }
                else if (ach.RewardCoins > 10000)
                {
                    ach.RewardCoins = 10000;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(ach.Title))
                {
                    ach.Title = "无名成就";
                    changed = true;
                }
                else if (ach.Title != ach.Title.Trim())
                {
                    ach.Title = ach.Title.Trim();
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(ach.Code))
                {
                    ach.Code = "ACHIEVEMENT_" + ach.Id.ToString("N").Substring(0, 8).ToUpperInvariant();
                    changed = true;
                }
                else if (ach.Code != ach.Code.Trim().ToUpperInvariant())
                {
                    ach.Code = ach.Code.Trim().ToUpperInvariant();
                    changed = true;
                }

                if (ach.Description == null)
                {
                    ach.Description = string.Empty;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(ach.Icon))
                {
                    ach.Icon = "EmojiEvents";
                    changed = true;
                }

                if (changed) healedCount++;
            }

            // 2. 合并重复 Code 的成就定义，重定向关联 UserAchievement 并清除冗余副本
            var duplicateCodeGroups = achievements
                .Where(a => !string.IsNullOrWhiteSpace(a.Code))
                .GroupBy(a => a.Code.Trim().ToUpperInvariant())
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var group in duplicateCodeGroups)
            {
                // 选定标准成就：优先保留描述更长或奖励更合理的，若相同则取首项
                var canonical = group
                    .OrderByDescending(a => (a.Description?.Length ?? 0) + a.RewardExp + a.RewardCoins)
                    .First();

                var duplicates = group.Where(a => a.Id != canonical.Id).ToList();

                foreach (var dup in duplicates)
                {
                    // 查找所有关联到此重复成就的用户解锁记录
                    var linkedUserAchs = userAchievements.Where(ua => ua.AchievementId == dup.Id).ToList();
                    foreach (var ua in linkedUserAchs)
                    {
                        // 检查该用户是否已有 canonical 成就解锁记录
                        bool hasCanonical = userAchievements.Any(existing =>
                            existing.UserId == ua.UserId &&
                            existing.AchievementId == canonical.Id &&
                            existing.Id != ua.Id);

                        if (hasCanonical)
                        {
                            // 用户已解锁标准成就，直接清理此多余副本
                            db.UserAchievements.Remove(ua);
                            userAchievements.Remove(ua);
                            healedCount++;
                        }
                        else
                        {
                            // 重定向至标准成就
                            ua.AchievementId = canonical.Id;
                            healedCount++;
                        }
                    }

                    // 移除重复的成就定义
                    db.Achievements.Remove(dup);
                    achievements.Remove(dup);
                    healedCount++;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("HealAchievements", "Success", $"自愈纠偏 {healedCount} 项成就目录基础定义不变量与重复定义合并");
            }

            return healedCount;
        }

        public async Task<int> HealStudyPlanTaskInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var tasks = await db.StudyPlanTasks.ToListAsync();
            var studyPlans = await db.StudyPlans.Include(p => p.Tasks).ToListAsync();
            int healedCount = 0;

            foreach (var task in tasks)
            {
                bool changed = false;

                // 1. 目标量校验 (最少 1 道题，最多 1000 道题)
                if (task.TargetCount < 1)
                {
                    task.TargetCount = 10;
                    changed = true;
                }
                else if (task.TargetCount > 1000)
                {
                    task.TargetCount = 1000;
                    changed = true;
                }

                // 2. 完成量范围纠偏
                if (task.CompletedCount < 0)
                {
                    task.CompletedCount = 0;
                    changed = true;
                }
                else if (task.CompletedCount > task.TargetCount)
                {
                    task.CompletedCount = task.TargetCount;
                    changed = true;
                }

                // 3. 期望达标率区间收敛
                if (task.TargetAccuracy < 50.0 || task.TargetAccuracy > 100.0)
                {
                    task.TargetAccuracy = Math.Clamp(task.TargetAccuracy, 50.0, 100.0);
                    changed = true;
                }

                // 4. 完成状态与完成量、时间戳闭环对齐
                if (task.CompletedCount >= task.TargetCount)
                {
                    if (!task.IsCompleted)
                    {
                        task.IsCompleted = true;
                        changed = true;
                    }
                    if (!task.CompletedAt.HasValue)
                    {
                        task.CompletedAt = DateTime.Now;
                        changed = true;
                    }
                }
                else if (task.IsCompleted)
                {
                    // 标记为完成但完成量不足，收敛对齐完成量
                    task.CompletedCount = task.TargetCount;
                    if (!task.CompletedAt.HasValue)
                    {
                        task.CompletedAt = DateTime.Now;
                    }
                    changed = true;
                }
                else if (!task.IsCompleted && task.CompletedAt.HasValue)
                {
                    task.CompletedAt = null;
                    changed = true;
                }

                // 5. 时间戳时序对齐（创建时间与完成时间均不得晚于当前时间，完成时间不得早于创建时间）
                if (task.CreatedAt > DateTime.Now)
                {
                    task.CreatedAt = DateTime.Now;
                    changed = true;
                }

                if (task.CompletedAt.HasValue)
                {
                    if (task.CompletedAt.Value > DateTime.Now)
                    {
                        task.CompletedAt = DateTime.Now;
                        changed = true;
                    }
                    else if (task.CompletedAt.Value < task.CreatedAt)
                    {
                        task.CompletedAt = task.CreatedAt;
                        changed = true;
                    }
                }

                // 6. 基础文本元数据清洗
                if (string.IsNullOrWhiteSpace(task.Title))
                {
                    task.Title = "专项学习任务";
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(task.Subject))
                {
                    task.Subject = "综合学科";
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(task.Category))
                {
                    task.Category = "基础专练";
                    changed = true;
                }

                if (changed) healedCount++;
            }

            // 7. 联动宿主 StudyPlan：若计划下全部任务均已完成，自动闭环宿主计划状态
            foreach (var plan in studyPlans)
            {
                if (plan.Tasks.Count > 0 && plan.Tasks.All(t => t.IsCompleted) && plan.Status == StudyPlanStatus.Active)
                {
                    plan.Status = StudyPlanStatus.Completed;
                    plan.CompletedDate ??= DateTime.Now;
                    healedCount++;
                }
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("HealStudyPlanTasks", "Success", $"自愈纠偏 {healedCount} 项学习计划任务领域不变量并闭环父级计划状态");
            }

            return healedCount;
        }

        public async Task<int> HealUserAchievementStateInvariantsAsync()
        {
            await using var dbScope = await CreateDbScopeAsync();
            var db = dbScope.Context;

            var userAchievements = await db.UserAchievements.ToListAsync();
            int healedCount = 0;

            foreach (var ua in userAchievements)
            {
                bool changed = false;

                // 纠偏时间戳未来漂移或历史非法纪元
                if (ua.UnlockedAt > DateTime.Now)
                {
                    ua.UnlockedAt = DateTime.Now;
                    changed = true;
                }
                else if (ua.UnlockedAt < new DateTime(2020, 1, 1))
                {
                    ua.UnlockedAt = DateTime.Now;
                    changed = true;
                }

                if (changed) healedCount++;
            }

            if (healedCount > 0)
            {
                await db.SaveChangesAsync();
                RecordArchitectureEvent("HealUserAchievementStates", "Success", $"自愈校准 {healedCount} 条用户成就解锁时间戳与时序漂移");
            }

            return healedCount;
        }

        public static bool IsJudgementQuestion(string? category, string? stem, QuestionType type, string? optionsJson, string? correctAnswer)
        {
            var cat = category ?? "";
            var st = stem ?? "";
            if (cat.Contains("判断") || st.Contains("判断") || st.Contains("对/错") || st.Contains("正确/错误"))
            {
                return true;
            }
            if (type == QuestionType.SingleChoice && !string.IsNullOrWhiteSpace(optionsJson))
            {
                try
                {
                    var opts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(optionsJson);
                    if (opts != null && opts.Count == 2 &&
                        opts.Any(o => PracticeService.TryNormalizeJudgement(o, out var v) && v) &&
                        opts.Any(o => PracticeService.TryNormalizeJudgement(o, out var v) && !v))
                    {
                        return true;
                    }
                }
                catch { }
            }
            if (PracticeService.TryNormalizeJudgement(correctAnswer ?? "", out _))
            {
                if (type == QuestionType.FillInBlank) return true;
            }
            return false;
        }

        public static bool IsJudgementQuestion(Question q)
        {
            if (q == null) return false;
            return IsJudgementQuestion(q.Category, q.Stem, q.Type, q.OptionsJson, q.CorrectAnswer);
        }

        public static string CleanAnswerPrefixes(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var s = text.Trim();
            string prev;
            do
            {
                prev = s;
                // 去除 HTML 标签与 markdown 格式修饰
                s = System.Text.RegularExpressions.Regex.Replace(s, @"<[^>]+>", "").Trim();
                if (s.StartsWith("**") && s.EndsWith("**") && s.Length > 4)
                {
                    s = s.Substring(2, s.Length - 4).Trim();
                }
                if (s.StartsWith("*") && s.EndsWith("*") && s.Length > 2)
                {
                    s = s.Substring(1, s.Length - 2).Trim();
                }
                if (s.StartsWith("`") && s.EndsWith("`") && s.Length > 2)
                {
                    s = s.Substring(1, s.Length - 2).Trim();
                }

                var prefixes = new[]
                {
                    "【答案】", "【参考答案】", "【标准答案】", "【正确答案】",
                    "【答案解析】", "【题目详解】", "【解析】", "【分析】", "【考点】", "【选项】", "【提示】",
                    "【参考解法】", "【解题思路】", "【参考结论】", "【正确选项】", "【本题解答】",
                    "【参考解题结论】", "【标准答案为】", "【本题答案为】", "【本题正确选项】", "【解析结论】", "【核心考点】",
                    "【解题指引】", "【命题立意】", "【答案呈现】", "【本题选】",
                    "由此可得：", "由此可得:", "根据题意可得：", "根据题意可得:", "经计算可知：", "经计算可知:",
                    "综合以上分析，选：", "综合以上分析，选:", "综合以上分析，故选：", "综合以上分析，故选:",
                    "由分析可知，选：", "由分析可知，选:", "由分析可知，故选：", "由分析可知，故选:",
                    "根据题意，选：", "根据题意，选:", "根据题意可知，选：", "根据题意可知，选:",
                    "由此可推知：", "由此可推知:", "由此可知：", "由此可知:",
                    "综上所述，故选：", "综上所述，故选:", "综上所述：", "综上所述:", "由上可知，选：", "由上可知，选:", "由上可知，选",
                    "故选：", "故选:", "故答案为：", "故答案为:", "故答案是：", "故答案是:",
                    "本题选：", "本题选:", "正确选项：", "正确选项:", "选项：", "选项:",
                    "答案：", "答案:", "答案是：", "答案是:", "答案为：", "答案为:",
                    "答：", "答:", "解：", "解:", "参考答案：", "参考答案:",
                    "标准答案：", "标准答案:", "正确答案：", "正确答案:",
                    "选：", "选:"
                };
                foreach (var prefix in prefixes)
                {
                    if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        s = s.Substring(prefix.Length).Trim();
                    }
                }
            } while (s != prev);
            return s;
        }

        public static string ExtractChoiceLetter(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var s = text.Trim();
            s = CleanAnswerPrefixes(s);
            s = s.Trim('[', ']', '(', ')', '（', '）', '【', '】', '《', '》', '`', '*', '"', '\'', ' ', '.', '、', ';', '；');
            
            var m = System.Text.RegularExpressions.Regex.Match(s, @"^(?:选\s*)?([A-Za-z])(?:\s*(?:项|选项))?$");
            if (m.Success)
            {
                return m.Groups[1].Value.ToUpperInvariant();
            }
            if (s.Length == 1 && s[0] >= 'Ａ' && s[0] <= 'Ｚ')
            {
                return ((char)('A' + (s[0] - 'Ａ'))).ToString();
            }
            if (s.Length == 1 && s[0] >= '1' && s[0] <= '9')
            {
                return ((char)('A' + (s[0] - '1'))).ToString();
            }
            if (s.Length == 1 && s[0] >= '①' && s[0] <= '⑧')
            {
                return ((char)('A' + (s[0] - '①'))).ToString();
            }
            if (s.Length == 1 && s[0] >= 'Ⅰ' && s[0] <= 'Ⅵ')
            {
                return ((char)('A' + (s[0] - 'Ⅰ'))).ToString();
            }
            return s;
        }

        public static string ExtractMultipleChoiceLetters(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var s = text.Trim();
            s = CleanAnswerPrefixes(s);
            s = s.TrimEnd('.', '。', '、', ';', '；', ' ');
            s = System.Text.RegularExpressions.Regex.Replace(s, @"<[^>]+>", "");
            s = s.Replace("**", "").Replace("*", "").Replace("`", "");
            // 全角括号与连接符规整
            s = s.Replace("与", " ").Replace("和", " ").Replace("及", " ").Replace("、", " ").Replace("，", " ").Replace(",", " ");
            s = s.Replace("（", " ").Replace("）", " ").Replace("(", " ").Replace(")", " ")
                 .Replace("【", " ").Replace("】", " ").Replace("[", " ").Replace("]", " ");

            var m = System.Text.RegularExpressions.Regex.Match(s, @"^(?:选\s*)?([A-Za-z\s]+)(?:\s*(?:项|选项))?$");
            if (m.Success)
            {
                var letters = System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"[^A-Za-z]", "").ToUpperInvariant();
                if (!string.IsNullOrEmpty(letters))
                {
                    var sorted = new string(letters.Distinct().OrderBy(c => c).ToArray());
                    return sorted;
                }
            }
            return s.ToUpperInvariant();
        }

        public static List<string> ExtractOptionsFromStem(string stem, out string cleanedStem)
        {
            cleanedStem = stem;
            if (string.IsNullOrWhiteSpace(stem)) return new List<string>();

            // 匹配 A 开头的选项序列，例如 A. ... B. ... C. ... D. ... 或 A．... B．... 或 A、... B、... 或 (A)... 或 （A）... 或 【A】... 或 A:... 或 A）... 或 [A]... 或 ①... ②... 或 Ⅰ... Ⅱ...
            var optionPattern = @"(?:(?<=^|[\s，。；：！？\.,:;!\?_\-\(\)（）\[\]【】])([A-H])[\.．、:：\s\)\）]|\(([A-H])\)|\（([A-H])\）|【([A-H])】|\[([A-H])\]|([①②③④⑤⑥⑦⑧])|([ⅠⅡⅢⅣⅤⅥ]))\s*";
            var matches = System.Text.RegularExpressions.Regex.Matches(stem, optionPattern);

            if (matches.Count >= 2)
            {
                var letters = new List<char>();
                foreach (System.Text.RegularExpressions.Match m in matches)
                {
                    if (m.Groups[1].Success) letters.Add(char.ToUpperInvariant(m.Groups[1].Value[0]));
                    else if (m.Groups[2].Success) letters.Add(char.ToUpperInvariant(m.Groups[2].Value[0]));
                    else if (m.Groups[3].Success) letters.Add(char.ToUpperInvariant(m.Groups[3].Value[0]));
                    else if (m.Groups[4].Success) letters.Add(char.ToUpperInvariant(m.Groups[4].Value[0]));
                    else if (m.Groups[5].Success) letters.Add(char.ToUpperInvariant(m.Groups[5].Value[0]));
                    else if (m.Groups[6].Success) letters.Add((char)('A' + (m.Groups[6].Value[0] - '①')));
                    else if (m.Groups[7].Success) letters.Add((char)('A' + (m.Groups[7].Value[0] - 'Ⅰ')));
                }

                if (letters.Count >= 2 && letters[0] == 'A')
                {
                    bool isConsecutive = true;
                    for (int i = 1; i < letters.Count; i++)
                    {
                        if (letters[i] != letters[i - 1] + 1)
                        {
                            isConsecutive = false;
                            break;
                        }
                    }

                    if (isConsecutive)
                    {
                        var options = new List<string>();
                        int firstOptionIndex = matches[0].Index;
                        for (int i = 0; i < matches.Count; i++)
                        {
                            int start = matches[i].Index + matches[i].Length;
                            int end = (i + 1 < matches.Count) ? matches[i + 1].Index : stem.Length;
                            string optContent = stem.Substring(start, end - start).Trim();
                            optContent = optContent.TrimEnd(';', '；', ' ', '\r', '\n');
                            char letter = letters[i];
                            options.Add($"{letter}. {optContent}");
                        }

                        if (options.Count >= 2 && options.All(o => o.Length >= 4))
                        {
                            var prefixStem = stem.Substring(0, firstOptionIndex).Trim();
                            if (!string.IsNullOrWhiteSpace(prefixStem))
                            {
                                cleanedStem = prefixStem;
                            }
                            return options;
                        }
                    }
                }
            }

            return new List<string>();
        }
    }
}
