using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;

namespace Northtropic.Services
{
    public partial class PracticeService : IPracticeService
    {
        public async Task<List<LlmGenerationLog>> GetLlmGenerationLogsAsync(Guid userId)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            return await ctx.LlmGenerationLogs
                .AsNoTracking()
                .Include(l => l.Question)
                .Where(l => l.UserId == userId)
                .OrderByDescending(l => l.GeneratedAt)
                .ToListAsync();
        }

        private async Task<bool> IsAuthorizedToAccessStudentDataAsync(Guid callerUserId, Guid studentUserId, AppDbContext db)
        {
            if (callerUserId == studentUserId) return true;
            var caller = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            if (caller != null && (caller.Role == UserRole.SuperAdmin || caller.Role == UserRole.Teacher))
            {
                return true;
            }

            var hasBinding = await db.StudentParentBindings
                .AsNoTracking()
                .AnyAsync(b => b.ParentUserId == callerUserId && b.StudentUserId == studentUserId);

            return hasBinding;
        }

        public async Task<PracticeAnalyticsDto> GetPracticeAnalyticsAsync(Guid userId, string? subject = null, bool? isCorrect = null, Guid? requestorUserId = null)
        {
            if (userId == Guid.Empty) return new PracticeAnalyticsDto();

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            // 防越权 (IDOR) 鉴权：若查询目标非本人，必须验证调用者权限 (超级管理员/教师/合法绑定的监护人家长)
            var callerId = requestorUserId ?? _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != userId)
            {
                var isAuthorized = await IsAuthorizedToAccessStudentDataAsync(callerId.Value, userId, ctx);
                if (!isAuthorized)
                {
                    return new PracticeAnalyticsDto();
                }
            }

            var query = ctx.PracticeRecords
                .AsNoTracking()
                .Include(r => r.Question)
                .Where(r => r.UserId == userId);

            if (!string.IsNullOrWhiteSpace(subject) && subject != "全部分科")
            {
                query = query.Where(r => r.Question != null && r.Question.Subject == subject);
            }
            if (isCorrect.HasValue)
            {
                query = query.Where(r => r.IsCorrect == isCorrect.Value);
            }

            var records = await query.OrderByDescending(r => r.AnsweredAt).ToListAsync();

            var dto = new PracticeAnalyticsDto
            {
                TotalAnswered = records.Count,
                TotalCorrect = records.Count(r => r.IsCorrect),
                TotalTimeSpentSeconds = records.Sum(r => r.TimeTakenSeconds),
                TotalEarnedExp = records.Sum(r => r.EarnedExp),
                TotalEarnedCoins = records.Sum(r => r.EarnedCoins),
                RecentRecords = records
            };

            // 按学科统计
            var subjectGroups = records
                .Where(r => r.Question != null)
                .GroupBy(r => r.Question!.Subject);

            foreach (var group in subjectGroups)
            {
                var total = group.Count();
                var correct = group.Count(r => r.IsCorrect);
                var avgTime = total > 0 ? group.Average(r => r.TimeTakenSeconds) : 0;

                dto.SubjectStats.Add(new SubjectAnalyticsDto
                {
                    Subject = group.Key,
                    TotalAnswered = total,
                    CorrectCount = correct,
                    AverageTimeSeconds = Math.Round(avgTime, 1)
                });
            }

            // 认知科学架构分析：四象限速度与准确率分布
            if (records.Count > 0)
            {
                double avgTime = records.Average(r => r.TimeTakenSeconds);
                double speedThreshold = Math.Max(10.0, avgTime * 0.75);

                int agile = 0;
                int steady = 0;
                int careless = 0;
                int struggling = 0;

                foreach (var r in records)
                {
                    bool isFast = r.TimeTakenSeconds <= speedThreshold;
                    if (r.IsCorrect)
                    {
                        if (isFast) agile++;
                        else steady++;
                    }
                    else
                    {
                        if (isFast) careless++;
                        else struggling++;
                    }
                }

                dto.AgileMasteryCount = agile;
                dto.SteadyMasteryCount = steady;
                dto.CarelessCount = careless;
                dto.StrugglingCount = struggling;

                if (careless > 0 && careless >= struggling)
                {
                    dto.CognitivePaceAdvice = "💡 学情诊断提示：部分题目作答过急出现粗心失误，建议审题时放慢节奏，圈画题干限定条件与关键设问！";
                }
                else if (struggling > 0 && struggling > careless)
                {
                    dto.CognitivePaceAdvice = "💡 学情诊断提示：存在耗时较长仍未攻克的重难点，属于关键知识盲区，建议针对薄弱模块进行错题清零！";
                }
                else if (agile > 0 && careless == 0 && struggling == 0)
                {
                    dto.CognitivePaceAdvice = "🌟 学情诊断提示：敏捷度与准确度双双卓越，当前知识体系构建扎实，可适度挑战高难度综合题！";
                }
                else
                {
                    dto.CognitivePaceAdvice = "🎯 学情诊断提示：作答稳健踏实，持续巩固常考题型，保持良好的思考沉淀！";
                }
            }

            dto.SubjectStats = dto.SubjectStats.OrderByDescending(s => s.TotalAnswered).ToList();
            return dto;
        }

        public async Task<bool> ToggleFavoriteAsync(Guid userId, Guid questionId, string? note = null)
        {
            if (userId == Guid.Empty || questionId == Guid.Empty) return false;

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var callerId = _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != userId)
            {
                var caller = await ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerId.Value);
                if (caller == null || (caller.Role != UserRole.SuperAdmin && caller.Role != UserRole.Teacher))
                {
                    bool isBoundParent = await ctx.StudentParentBindings.AsNoTracking()
                        .AnyAsync(b => b.ParentUserId == callerId.Value && b.StudentUserId == userId);
                    if (!isBoundParent)
                    {
                        return false;
                    }
                }
            }

            var existing = await ctx.UserFavorites.FirstOrDefaultAsync(f => f.UserId == userId && f.QuestionId == questionId);
            if (existing != null)
            {
                ctx.UserFavorites.Remove(existing);
                await ctx.SaveChangesAsync();
                return false;
            }
            else
            {
                ctx.UserFavorites.Add(new UserFavorite
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    QuestionId = questionId,
                    Note = note ?? string.Empty,
                    CreatedAt = DateTime.Now
                });
                await ctx.SaveChangesAsync();

                int count = await ctx.UserFavorites.CountAsync(f => f.UserId == userId);
                if (count >= 3)
                {
                    await _gamificationService.UnlockAchievementAsync("FAVORITE_MASTER", userId, ctx);
                }

                return true;
            }
        }

        public async Task<bool> IsFavoriteAsync(Guid userId, Guid questionId, Guid? requestorUserId = null)
        {
            if (userId == Guid.Empty || questionId == Guid.Empty) return false;

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var callerId = requestorUserId ?? _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != userId)
            {
                var isAuthorized = await IsAuthorizedToAccessStudentDataAsync(callerId.Value, userId, ctx);
                if (!isAuthorized)
                {
                    return false;
                }
            }

            return await ctx.UserFavorites.AnyAsync(f => f.UserId == userId && f.QuestionId == questionId);
        }

        public async Task<List<Question>> GetFavoriteQuestionsAsync(Guid userId, Guid? requestorUserId = null)
        {
            if (userId == Guid.Empty) return new List<Question>();

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var callerId = requestorUserId ?? _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != userId)
            {
                var isAuthorized = await IsAuthorizedToAccessStudentDataAsync(callerId.Value, userId, ctx);
                if (!isAuthorized)
                {
                    return new List<Question>();
                }
            }

            var favs = await ctx.UserFavorites
                .Include(f => f.Question)
                .Where(f => f.UserId == userId && f.Question != null)
                .OrderByDescending(f => f.CreatedAt)
                .Select(f => f.Question!)
                .ToListAsync();

            return favs;
        }

        public async Task<List<Question>> GetSprintQuestionsFromErrorsAsync(Guid userId, string? subject = null, int count = 10, Guid? requestorUserId = null)
        {
            if (userId == Guid.Empty) return new List<Question>();

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var callerId = requestorUserId ?? _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != userId)
            {
                var isAuthorized = await IsAuthorizedToAccessStudentDataAsync(callerId.Value, userId, ctx);
                if (!isAuthorized)
                {
                    return new List<Question>();
                }
            }

            var query = ctx.ErrorItems
                .Include(e => e.Question)
                .Where(e => e.UserId == userId && !e.IsMastered && e.Question != null);

            if (!string.IsNullOrWhiteSpace(subject) && subject != "全部" && subject != "全部分科" && subject != "通用学科")
            {
                query = query.Where(e => e.Question!.Subject == subject);
            }

            var errors = await query
                .AsNoTracking()
                .OrderByDescending(e => e.RevisionCount)
                .ThenByDescending(e => e.CreatedAt)
                .Take(count)
                .Select(e => e.Question!)
                .ToListAsync();

            return errors.Select(q => Northtropic.Helpers.QuestionShuffleHelper.ShuffleQuestionOptions(q)).ToList();
        }

        public async Task<List<Question>> GetQuestionsByIdsAsync(List<Guid> questionIds)
        {
            if (questionIds == null || questionIds.Count == 0) return new List<Question>();

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var questions = await ctx.Questions
                .AsNoTracking()
                .Where(q => questionIds.Contains(q.Id))
                .ToListAsync();

            // 保持与传入 ID 列表相同的顺序
            var ordered = questionIds
                .Select(id => questions.FirstOrDefault(q => q.Id == id))
                .Where(q => q != null)
                .Select(q => q!)
                .ToList();

            return ordered;
        }

        public async Task<HomeworkAssignment> CreateHomeworkAssignmentAsync(
            Guid creatorUserId,
            Guid studentUserId,
            string title,
            string subject,
            string category,
            int questionCount,
            int difficulty,
            DateTime? deadline,
            string note)
        {
            if (creatorUserId == Guid.Empty || studentUserId == Guid.Empty)
            {
                throw new ArgumentException("创建人或目标学生ID无效！");
            }

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var creator = await ctx.Users.FindAsync(creatorUserId);
            if (creator == null)
            {
                throw new UnauthorizedAccessException("创建人用户不存在！");
            }
            if (creator.Role == UserRole.Student)
            {
                throw new UnauthorizedAccessException("学生账号无权布置专属作业！");
            }

            var student = await ctx.Users.FindAsync(studentUserId);
            if (student == null)
            {
                throw new InvalidOperationException("指定的学生账号不存在！");
            }

            // 防越权鉴权校验：若布置人为家长，必须确认其与该学员之间存在合法的监护绑定关系
            if (creator.Role == UserRole.Parent)
            {
                bool isBound = await ctx.StudentParentBindings
                    .AnyAsync(b => b.ParentUserId == creatorUserId && b.StudentUserId == studentUserId);
                if (!isBound)
                {
                    throw new UnauthorizedAccessException("越权拦截：您只能为已成功绑定的学员布置专属作业！");
                }
            }

            int clampedCount = Math.Clamp(questionCount, 1, 100);
            int clampedDifficulty = Math.Clamp(difficulty, 1, 5);

            var assignment = new HomeworkAssignment
            {
                Id = Guid.NewGuid(),
                CreatorUserId = creatorUserId,
                StudentUserId = studentUserId,
                Title = string.IsNullOrWhiteSpace(title) ? $"{subject} 靶向强化作业" : title.Trim(),
                Subject = subject,
                Category = category,
                QuestionCount = clampedCount,
                TargetDifficulty = clampedDifficulty,
                Deadline = deadline,
                ParentNote = note ?? string.Empty,
                CreatedAt = DateTime.Now,
                IsCompleted = false
            };

            ctx.HomeworkAssignments.Add(assignment);
            await ctx.SaveChangesAsync();
            return assignment;
        }

        public async Task<HomeworkAssignment?> GetHomeworkAssignmentByIdAsync(Guid assignmentId)
        {
            if (assignmentId == Guid.Empty) return null;

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            return await ctx.HomeworkAssignments
                .Include(a => a.CreatorUser)
                .Include(a => a.StudentUser)
                .FirstOrDefaultAsync(a => a.Id == assignmentId);
        }

        public async Task<List<HomeworkAssignment>> GetHomeworkAssignmentsByStudentAsync(Guid studentUserId, Guid? requestorUserId = null)
        {
            if (studentUserId == Guid.Empty) return new List<HomeworkAssignment>();

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            // 防越权 (IDOR) 鉴权：若查询目标非本人，必须验证调用者权限 (超级管理员/教师/合法绑定的监护人家长)
            var callerId = requestorUserId ?? _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != studentUserId)
            {
                var isAuthorized = await IsAuthorizedToAccessStudentDataAsync(callerId.Value, studentUserId, ctx);
                if (!isAuthorized)
                {
                    return new List<HomeworkAssignment>();
                }
            }

            return await ctx.HomeworkAssignments
                .Include(a => a.CreatorUser)
                .Where(a => a.StudentUserId == studentUserId)
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync();
        }

        public async Task<List<HomeworkAssignment>> GetHomeworkAssignmentsByCreatorAsync(Guid creatorUserId, Guid? requestorUserId = null)
        {
            if (creatorUserId == Guid.Empty) return new List<HomeworkAssignment>();

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            // 防越权 (IDOR) 鉴权：若查询布置者非本人，必须验证调用者权限 (超级管理员/教师)
            var callerId = requestorUserId ?? _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != creatorUserId)
            {
                var caller = await ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerId.Value);
                if (caller == null || (caller.Role != UserRole.SuperAdmin && caller.Role != UserRole.Teacher))
                {
                    return new List<HomeworkAssignment>();
                }
            }

            return await ctx.HomeworkAssignments
                .Include(a => a.StudentUser)
                .Where(a => a.CreatorUserId == creatorUserId)
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync();
        }

        public async Task<bool> CompleteHomeworkAssignmentAsync(Guid assignmentId, int correctCount, int totalAnswered, int score, Guid? studentUserId = null)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var assignment = await ctx.HomeworkAssignments.FindAsync(assignmentId);
            if (assignment == null) return false;

            // 校验调用者身份：若未显式传 studentUserId，则取会话用户；非作业所属学生且非管理员时予以拦截，杜绝越权伪造完成
            var callerId = studentUserId ?? _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != Guid.Empty && callerId.Value != assignment.StudentUserId)
            {
                var caller = await ctx.Users.FindAsync(callerId.Value);
                if (caller?.Role != UserRole.SuperAdmin)
                {
                    return false;
                }
            }

            // 幂等防重保障：若作业已处于完成状态，直接返回成功，避免重复派发激励与污染完成时间戳
            if (assignment.IsCompleted)
            {
                return true;
            }

            int validTotal = Math.Max(0, totalAnswered);
            int validCorrect = Math.Clamp(correctCount, 0, validTotal);
            int validScore = Math.Clamp(score, 0, 100);

            assignment.IsCompleted = true;
            assignment.CorrectCount = validCorrect;
            assignment.TotalAnswered = validTotal;
            assignment.Score = validScore;
            assignment.AccuracyRate = validTotal > 0 ? (int)Math.Round((double)validCorrect / validTotal * 100) : 0;
            assignment.CompletedAt = DateTime.Now;

            // 作业结课里程碑激励：为完成任务的学生派发成就经验与金币奖励
            var student = await ctx.Users.FindAsync(assignment.StudentUserId);
            if (student != null)
            {
                int bonusExp = 50;
                int bonusCoins = 30;

                // 若正确率达到 80% 及以上，追加学霸优异奖
                if (assignment.AccuracyRate >= 80)
                {
                    bonusExp += 25;
                    bonusCoins += 15;
                }

                student.Exp += bonusExp;
                student.Coins += bonusCoins;

                GamificationService.CheckAndProcessLevelUp(student);
            }

            await ctx.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteHomeworkAssignmentAsync(Guid assignmentId, Guid? requestorUserId = null)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var assignment = await ctx.HomeworkAssignments.FindAsync(assignmentId);
            if (assignment == null) return false;

            // 若提供了请求者 ID，校验是否为布置者本人或超级管理员，防 IDOR 越权恶意删除
            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty)
            {
                var caller = await ctx.Users.FindAsync(requestorUserId.Value);
                bool isSuperAdmin = caller?.Role == UserRole.SuperAdmin;
                if (!isSuperAdmin && assignment.CreatorUserId != requestorUserId.Value)
                {
                    return false;
                }
            }

            ctx.HomeworkAssignments.Remove(assignment);
            await ctx.SaveChangesAsync();
            return true;
        }

        public async Task<(bool Success, string Message)> SendHomeworkReminderNudgeAsync(Guid parentId, Guid assignmentId, string? customNudge = null)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var assignment = await ctx.HomeworkAssignments
                .Include(a => a.StudentUser)
                .FirstOrDefaultAsync(a => a.Id == assignmentId);

            if (assignment == null)
            {
                return (false, "未找到该专属作业记录。");
            }

            if (assignment.IsCompleted)
            {
                return (false, "该作业已全部完成，无需重复提醒。");
            }

            // RBAC & IDOR 防越权校验：必须为作业布置者 或 与该学生具有合法绑定关系的监护人
            bool isCreator = assignment.CreatorUserId == parentId;
            bool isBoundParent = await ctx.StudentParentBindings.AnyAsync(b => b.ParentUserId == parentId && b.StudentUserId == assignment.StudentUserId);

            if (!isCreator && !isBoundParent)
            {
                return (false, "无权对此作业发送催促提醒！");
            }

            var student = assignment.StudentUser ?? await ctx.Users.FirstOrDefaultAsync(u => u.Id == assignment.StudentUserId);
            if (student == null)
            {
                return (false, "作业关联的学生账号不存在。");
            }

            string nudgeText = !string.IsNullOrWhiteSpace(customNudge)
                ? customNudge.Trim()
                : $"【作业提醒】家长提醒你完成专属作业《{assignment.Title}》（共 {assignment.QuestionCount} 题），今日冲刺加油！";

            student.ParentEncouragementNote = nudgeText;
            student.ParentNoteUpdatedAt = DateTime.Now;

            await ctx.SaveChangesAsync();
            return (true, $"已成功向【{student.Username}】发送作业提醒寄语！");
        }

        public async Task<List<PracticeRecord>> GetUserPracticeRecordsAsync(Guid userId, int? take = null, Guid? requestorUserId = null)
        {
            if (userId == Guid.Empty) return new List<PracticeRecord>();

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var callerId = requestorUserId ?? _userSessionService.CurrentUserId ?? (await _userSessionService.GetActiveUserAsync())?.Id;
            if (callerId.HasValue && callerId.Value != userId)
            {
                var isAuthorized = await IsAuthorizedToAccessStudentDataAsync(callerId.Value, userId, ctx);
                if (!isAuthorized)
                {
                    return new List<PracticeRecord>();
                }
            }

            var query = ctx.PracticeRecords
                .AsNoTracking()
                .Include(r => r.Question)
                .Where(r => r.UserId == userId)
                .OrderByDescending(r => r.AnsweredAt);

            if (take.HasValue && take.Value > 0)
            {
                return await query.Take(take.Value).ToListAsync();
            }
            return await query.ToListAsync();
        }
    }
}
