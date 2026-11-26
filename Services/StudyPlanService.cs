using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;

namespace Northtropic.Services
{
    public class StudyPlanService : IStudyPlanService
    {
        private readonly AppDbContext _dbContext;
        private readonly IDbContextFactory<AppDbContext>? _dbContextFactory;
        private readonly IStudentEvolutionService _studentEvolutionService;

        public StudyPlanService(
            AppDbContext dbContext,
            IStudentEvolutionService studentEvolutionService,
            IDbContextFactory<AppDbContext>? dbContextFactory = null)
        {
            _dbContext = dbContext;
            _studentEvolutionService = studentEvolutionService;
            _dbContextFactory = dbContextFactory;
        }

        private ValueTask<AsyncDbScope> CreateDbScopeAsync()
        {
            return AsyncDbScope.CreateAsync(_dbContextFactory, _dbContext);
        }

        public static bool IsCrossSubjectTask(StudyPlanTask? t)
        {
            if (t == null) return false;
            if (string.IsNullOrWhiteSpace(t.Subject)) return true;
            string norm = t.Subject.Trim();
            return norm == "全部分科" || norm == "通用学科" || norm == "全学科" || norm == "综合" || norm == "通识";
        }

        private async Task<bool> IsAuthorizedToAccessStudentAsync(Guid callerUserId, Guid studentUserId, AppDbContext? db = null)
        {
            if (callerUserId == studentUserId) return true;

            if (db != null)
            {
                var caller = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
                if (caller == null) return false;
                if (caller.Role == UserRole.SuperAdmin || caller.Role == UserRole.Teacher) return true;

                if (caller.Role == UserRole.Parent)
                {
                    return await db.StudentParentBindings.AsNoTracking()
                        .AnyAsync(b => b.ParentUserId == callerUserId && b.StudentUserId == studentUserId);
                }
                return false;
            }

            await using var scope = await CreateDbScopeAsync();
            var ctx = scope.Context;
            var cUser = await ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            if (cUser == null) return false;
            if (cUser.Role == UserRole.SuperAdmin || cUser.Role == UserRole.Teacher) return true;

            if (cUser.Role == UserRole.Parent)
            {
                return await ctx.StudentParentBindings.AsNoTracking()
                    .AnyAsync(b => b.ParentUserId == callerUserId && b.StudentUserId == studentUserId);
            }

            return false;
        }

        public async Task<StudyPlan?> GetActivePlanAsync(Guid userId, Guid? requestorUserId = null)
        {
            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty && requestorUserId.Value != userId)
            {
                if (!await IsAuthorizedToAccessStudentAsync(requestorUserId.Value, userId))
                {
                    return null;
                }
            }

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            // 优先查找进行中的计划；若无进行中计划，则查找近 3 天内圆满达成的计划供学员复盘与成果庆祝
            var activePlan = await ctx.StudyPlans
                .Include(p => p.Tasks)
                .Where(p => p.UserId == userId && p.Status == StudyPlanStatus.Active)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

            if (activePlan != null)
            {
                return activePlan;
            }

            var threeDaysAgo = DateTime.Now.AddDays(-3);
            return await ctx.StudyPlans
                .Include(p => p.Tasks)
                .Where(p => p.UserId == userId && p.Status == StudyPlanStatus.Completed && p.CompletedDate >= threeDaysAgo)
                .OrderByDescending(p => p.CompletedDate ?? p.CreatedAt)
                .FirstOrDefaultAsync();
        }

        public async Task<StudyPlan> EnsureActivePlanAsync(Guid userId, string? preferredSubject = null, Guid? requestorUserId = null)
        {
            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty && requestorUserId.Value != userId)
            {
                if (!await IsAuthorizedToAccessStudentAsync(requestorUserId.Value, userId))
                {
                    throw new UnauthorizedAccessException("无权访问或生成该学员的学习计划");
                }
            }

            var activePlan = await GetActivePlanAsync(userId, requestorUserId);
            if (activePlan != null)
            {
                // 如果计划已圆满达成，保留给学员展示成果与闭环复盘，避免被自动冲刷
                if (activePlan.Status == StudyPlanStatus.Completed)
                {
                    return activePlan;
                }

                // 检查是否逾期，若逾期超过 3 天自动转为 Expired 并重新生成
                if (DateTime.Now > activePlan.TargetEndDate.AddDays(3))
                {
                    await using var dbScope = await CreateDbScopeAsync();
                    var ctx = dbScope.Context;
                    var tracked = await ctx.StudyPlans.FindAsync(activePlan.Id);
                    if (tracked != null)
                    {
                        tracked.Status = StudyPlanStatus.Expired;
                        tracked.UpdatedAt = DateTime.Now;
                        await ctx.SaveChangesAsync();
                    }
                }
                else
                {
                    return activePlan;
                }
            }

            return await GenerateAdaptivePlanAsync(userId, preferredSubject, requestorUserId);
        }

        public Task<StudyPlan> GenerateAdaptiveStudyPlanAsync(Guid userId, string? preferredSubject = null, Guid? requestorUserId = null)
        {
            return GenerateAdaptivePlanAsync(userId, preferredSubject, requestorUserId);
        }

        public async Task<StudyPlan> GenerateAdaptivePlanAsync(Guid userId, string? preferredSubject = null, Guid? requestorUserId = null)
        {
            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty && requestorUserId.Value != userId)
            {
                if (!await IsAuthorizedToAccessStudentAsync(requestorUserId.Value, userId))
                {
                    throw new UnauthorizedAccessException("无权生成该学员的学习计划");
                }
            }

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            // 1. 将现有的 Active / Completed 计划标记为 Adjusted
            var oldPlans = await ctx.StudyPlans
                .Where(p => p.UserId == userId && (p.Status == StudyPlanStatus.Active || p.Status == StudyPlanStatus.Completed))
                .ToListAsync();
            foreach (var old in oldPlans)
            {
                old.Status = StudyPlanStatus.Adjusted;
                old.UpdatedAt = DateTime.Now;
            }

            var user = await ctx.Users.FindAsync(userId);
            string userGrade = user?.Grade ?? "初中二年级";

            // 2. 获取学情画像与薄弱考点
            var masteryList = await _studentEvolutionService.GetMasteryOverviewAsync(userId, preferredSubject, requestorUserId);
            var spacedNodes = await _studentEvolutionService.GetPendingSpacedReviewNodesAsync(userId, requestorUserId);
            var unmasteredErrors = await ctx.ErrorItems
                .Include(e => e.Question)
                .Where(e => e.UserId == userId && !e.IsMastered && e.Question != null)
                .ToListAsync();

            // 3. 获取或评估最近持续迭代闭环复盘洞察 (Closed-Loop Evolution Diagnosis)
            ClosedLoopDiagnosisResultDto? latestInsight = null;
            try
            {
                latestInsight = await GetLatestClosedLoopInsightAsync(userId, requestorUserId) 
                    ?? await EvaluateClosedLoopProgressAsync(userId, requestorUserId);
            }
            catch { }

            bool isCorrectivePlan = latestInsight != null && !latestInsight.HasImproved;
            bool isAdvancingPlan = latestInsight != null && latestInsight.HasImproved;

            // 挑选弱项考点 (如果学生在上一阶段已有攻克突破，优先避开已突破考点)
            var overcomeCategoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (isAdvancingPlan && latestInsight!.WeaknessOvercomeCount > 0)
            {
                var recent7Days = DateTime.Now.AddDays(-7);
                var rawRecords = await ctx.PracticeRecords
                    .AsNoTracking()
                    .Where(r => r.UserId == userId && r.AnsweredAt >= recent7Days && r.Question != null && !string.IsNullOrEmpty(r.Question.Category))
                    .Select(r => new { r.Question!.Category, r.IsCorrect })
                    .ToListAsync();

                var overcome = rawRecords
                    .GroupBy(r => r.Category)
                    .Where(g => g.Count() >= 3 && ((double)g.Count(r => r.IsCorrect) / g.Count() * 100.0) >= 75.0)
                    .Select(g => g.Key)
                    .ToList();

                foreach (var oc in overcome)
                {
                    overcomeCategoryNames.Add(oc);
                }
            }

            var weakPool = masteryList
                .Where(m => !overcomeCategoryNames.Contains(m.Category))
                .ToList();

            var weakCategories = weakPool
                .Where(m => m.TotalAnswered > 0 && m.MasteryScore < 70)
                .OrderBy(m => m.MasteryScore)
                .Take(5)
                .ToList();

            if (weakCategories.Count == 0)
            {
                weakCategories = weakPool.OrderBy(m => m.MasteryScore).Take(5).ToList();
            }

            if (weakCategories.Count == 0)
            {
                weakCategories = masteryList.OrderBy(m => m.MasteryScore).Take(5).ToList();
            }

            if (weakCategories.Count == 0)
            {
                try
                {
                    var diag = await _studentEvolutionService.GenerateDiagnosisReportAsync(userId, requestorUserId);
                    if (diag?.TopWeakCategories?.Count > 0)
                    {
                        foreach (var weakCat in diag.TopWeakCategories)
                        {
                            string targetSub = (!string.IsNullOrWhiteSpace(preferredSubject) && preferredSubject != "全部分科" && preferredSubject != "通用学科")
                                ? preferredSubject
                                : (weakCat.Contains("物理") ? "物理" : (weakCat.Contains("化学") ? "化学" : (weakCat.Contains("英语") ? "英语" : "数学")));

                            weakCategories.Add(new KnowledgePointMasteryDto
                            {
                                Subject = targetSub,
                                Category = weakCat,
                                TotalAnswered = 0,
                                TotalCorrect = 0,
                                MasteryScore = 40,
                                MasteryLevel = "⚠️ 薄弱"
                            });
                        }
                    }
                }
                catch { }
            }

            if (weakCategories.Count == 0)
            {
                string targetSub = (!string.IsNullOrWhiteSpace(preferredSubject) && preferredSubject != "全部分科" && preferredSubject != "通用学科")
                    ? preferredSubject
                    : "数学";
                var defaultCats = GradeSubjectProvider.GetCategoriesBySubject(targetSub)
                    .Where(c => c != "全部" && c != "全部分类")
                    .Take(4)
                    .ToList();

                foreach (var cat in defaultCats)
                {
                    weakCategories.Add(new KnowledgePointMasteryDto
                    {
                        Subject = targetSub,
                        Category = cat,
                        TotalAnswered = 0,
                        TotalCorrect = 0,
                        MasteryScore = 50,
                        MasteryLevel = "🔒 待探索"
                    });
                }
            }

            // 4. 根据闭环反馈动态调整计划基准参数
            int dailyTarget = 15;
            double targetAccuracy = 85.0;

            if (isCorrectivePlan)
            {
                if (latestInsight!.FailureReasons.Contains(ProgressFailureReason.ExecutionProcrastination))
                {
                    dailyTarget = 8; // 微步起跑破除拖延惯性
                    targetAccuracy = 78.0;
                }
                else if (latestInsight.FailureReasons.Contains(ProgressFailureReason.InsufficientVolume))
                {
                    dailyTarget = 10;
                }

                if (latestInsight.FailureReasons.Contains(ProgressFailureReason.ConceptBlindSpotDeficit))
                {
                    targetAccuracy = 75.0; // 概念攻坚重在理解原理，适度宽容正确率
                }
                else if (latestInsight.FailureReasons.Contains(ProgressFailureReason.CognitiveOverload) ||
                         latestInsight.FailureReasons.Contains(ProgressFailureReason.DifficultyMismatchPlateau))
                {
                    targetAccuracy = 78.0;
                    if (dailyTarget > 10) dailyTarget = 10;
                }
            }
            else if (isAdvancingPlan)
            {
                if (latestInsight!.SuccessExperiences.Contains(ProgressSuccessExperience.DifficultyClimbingTriumph))
                {
                    dailyTarget = 20;
                    targetAccuracy = 90.0;
                }
                else
                {
                    dailyTarget = 18;
                    targetAccuracy = 88.0;
                }
            }

            string planTitle;
            if (isCorrectivePlan)
            {
                if (latestInsight!.FailureReasons.Contains(ProgressFailureReason.ExecutionProcrastination))
                {
                    planTitle = string.IsNullOrWhiteSpace(preferredSubject) || preferredSubject == "全部分科"
                        ? $"🎯 {userGrade} AI 微步启航 7 天自律计划（破除拖延）"
                        : $"🎯 {preferredSubject} 微步启航 7 天自律计划（破除拖延）";
                }
                else if (latestInsight.FailureReasons.Contains(ProgressFailureReason.ConceptBlindSpotDeficit))
                {
                    planTitle = string.IsNullOrWhiteSpace(preferredSubject) || preferredSubject == "全部分科"
                        ? $"💡 {userGrade} AI 概念透析 7 天稳基计划（攻坚盲区）"
                        : $"💡 {preferredSubject} 概念透析 7 天稳基计划（攻坚盲区）";
                }
                else if (latestInsight.FailureReasons.Contains(ProgressFailureReason.DifficultyMismatchPlateau))
                {
                    planTitle = string.IsNullOrWhiteSpace(preferredSubject) || preferredSubject == "全部分科"
                        ? $"⚖️ {userGrade} AI 梯度调优 7 天循序稳进计划"
                        : $"⚖️ {preferredSubject} 梯度调优 7 天循序稳进计划";
                }
                else
                {
                    planTitle = string.IsNullOrWhiteSpace(preferredSubject) || preferredSubject == "全部分科"
                        ? $"🛡️ {userGrade} AI 稳基破壁 7 天学习计划（靶向纠偏重构）"
                        : $"🛡️ {preferredSubject} 稳基破壁 7 天学习计划（靶向纠偏）";
                }
            }
            else if (isAdvancingPlan)
            {
                planTitle = string.IsNullOrWhiteSpace(preferredSubject) || preferredSubject == "全部分科"
                    ? $"🚀 {userGrade} AI 突破进阶 7 天提分计划（{latestInsight!.StatusBadgeTitle}）"
                    : $"🚀 {preferredSubject} 突破进阶 7 天提分计划（{latestInsight!.StatusBadgeTitle}）";
            }
            else
            {
                planTitle = string.IsNullOrWhiteSpace(preferredSubject) || preferredSubject == "全部分科"
                    ? $"🌟 {userGrade} AI 自适应 7 天提分攻坚计划"
                    : $"🎯 {preferredSubject} 专项能力靶向突破 7 天计划";
            }

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Title = planTitle,
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                DailyTargetQuestions = dailyTarget,
                TargetAccuracyRate = targetAccuracy,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now,
                Tasks = new List<StudyPlanTask>()
            };

            // 5. 构筑子任务序列（考虑深层病灶、前置断层、抗遗忘预警、薄弱攻坚、概念透析与综合冲刺）
            RootDeficiencyDiagnosisDto? rootDeficiency = null;
            PrerequisiteTraceWarningDto? prereqWarning = null;

            foreach (var wc in weakCategories)
            {
                rootDeficiency = await _studentEvolutionService.DiagnoseRootDeficiencyAsync(userId, wc.Subject, wc.Category, requestorUserId);
                if (rootDeficiency != null)
                {
                    break;
                }
                var warnings = await _studentEvolutionService.TraceWeakPrerequisitesAsync(userId, wc.Subject, wc.Category, requestorUserId);
                if (warnings.Count > 0)
                {
                    prereqWarning = warnings[0];
                    break;
                }
            }

            if (rootDeficiency != null && !string.IsNullOrWhiteSpace(rootDeficiency.RootCategory) && rootDeficiency.Depth >= 2)
            {
                plan.Tasks.Add(new StudyPlanTask
                {
                    Id = Guid.NewGuid(),
                    StudyPlanId = plan.Id,
                    Title = $"深层病灶根基筑底：【{rootDeficiency.RootCategory}】",
                    Subject = rootDeficiency.RootSubject,
                    Category = rootDeficiency.RootCategory,
                    TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                    TargetCount = 6,
                    CompletedCount = 0,
                    CorrectCount = 0,
                    TargetAccuracy = 80.0,
                    CreatedAt = DateTime.Now
                });
            }
            else if (prereqWarning != null && !string.IsNullOrWhiteSpace(prereqWarning.PrerequisiteCategory))
            {
                plan.Tasks.Add(new StudyPlanTask
                {
                    Id = Guid.NewGuid(),
                    StudyPlanId = plan.Id,
                    Title = $"前置筑底补漏：【{prereqWarning.PrerequisiteCategory}】",
                    Subject = prereqWarning.PrerequisiteSubject,
                    Category = prereqWarning.PrerequisiteCategory,
                    TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                    TargetCount = 6,
                    CompletedCount = 0,
                    CorrectCount = 0,
                    TargetAccuracy = 80.0,
                    CreatedAt = DateTime.Now
                });
            }
            else if (rootDeficiency != null && !string.IsNullOrWhiteSpace(rootDeficiency.RootCategory))
            {
                plan.Tasks.Add(new StudyPlanTask
                {
                    Id = Guid.NewGuid(),
                    StudyPlanId = plan.Id,
                    Title = $"前置筑底补漏：【{rootDeficiency.RootCategory}】",
                    Subject = rootDeficiency.RootSubject,
                    Category = rootDeficiency.RootCategory,
                    TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                    TargetCount = 6,
                    CompletedCount = 0,
                    CorrectCount = 0,
                    TargetAccuracy = 80.0,
                    CreatedAt = DateTime.Now
                });
            }

            // 如果没进步是因为核心概念盲区 (ConceptBlindSpotDeficit)，优先插入概念深度拆解任务！
            if (isCorrectivePlan && latestInsight!.FailureReasons.Contains(ProgressFailureReason.ConceptBlindSpotDeficit) && weakCategories.Count > 0)
            {
                var blindCat = weakCategories[0];
                plan.Tasks.Add(new StudyPlanTask
                {
                    Id = Guid.NewGuid(),
                    StudyPlanId = plan.Id,
                    Title = $"概念盲区深度拆解：【{blindCat.Category}】",
                    Subject = blindCat.Subject,
                    Category = blindCat.Category,
                    TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                    TargetCount = 6,
                    CompletedCount = 0,
                    TargetAccuracy = 75.0,
                    CreatedAt = DateTime.Now
                });
            }

            // 如果没进步是因为忽视艾宾浩斯抗遗忘 (NeglectedSpacedRepetition)，优先加入抗遗忘任务！
            bool spacedAdded = false;
            if (isCorrectivePlan && latestInsight!.FailureReasons.Contains(ProgressFailureReason.NeglectedSpacedRepetition) && spacedNodes.Count > 0)
            {
                var urgentSpaced = spacedNodes.First();
                plan.Tasks.Add(new StudyPlanTask
                {
                    Id = Guid.NewGuid(),
                    StudyPlanId = plan.Id,
                    Title = $"艾宾浩斯抗遗忘唤醒：【{urgentSpaced.Category}】",
                    Subject = urgentSpaced.Subject,
                    Category = urgentSpaced.Category,
                    TaskType = StudyPlanTaskType.SpacedRepetition,
                    TargetCount = 8,
                    CompletedCount = 0,
                    TargetAccuracy = 85.0,
                    CreatedAt = DateTime.Now
                });
                spacedAdded = true;
            }

            // 核心薄弱考点精准攻坚（如果存在行动拖延，降低单项题量目标至 6 题以提供即时成就感）
            int baseTaskCount = isCorrectivePlan && latestInsight!.FailureReasons.Contains(ProgressFailureReason.ExecutionProcrastination)
                ? 6
                : (isCorrectivePlan && latestInsight!.FailureReasons.Contains(ProgressFailureReason.InsufficientVolume) ? 8 : (isAdvancingPlan ? 12 : 10));

            // 追踪已选定的考点，避免同一计划中子任务分类重复
            var existingCategories = new HashSet<string>(plan.Tasks.Select(t => t.Category), StringComparer.OrdinalIgnoreCase);

            bool isCrossSubjectPlan = string.IsNullOrWhiteSpace(preferredSubject) || preferredSubject == "全部分科" || preferredSubject == "通用学科";

            // 核心薄弱考点精准攻坚
            var primaryWeak = weakCategories.FirstOrDefault(c => !existingCategories.Contains(c.Category))
                ?? weakPool.FirstOrDefault(c => !existingCategories.Contains(c.Category))
                ?? masteryList.FirstOrDefault(c => !existingCategories.Contains(c.Category));

            if (primaryWeak != null)
            {
                existingCategories.Add(primaryWeak.Category);
                string primaryTitle = isCorrectivePlan && latestInsight!.FailureReasons.Contains(ProgressFailureReason.CarelessnessAndSpeed)
                    ? $"审题推导与草稿精练：【{primaryWeak.Category}】"
                    : $"攻坚薄弱考点：【{primaryWeak.Category}】";

                plan.Tasks.Add(new StudyPlanTask
                {
                    Id = Guid.NewGuid(),
                    StudyPlanId = plan.Id,
                    Title = primaryTitle,
                    Subject = primaryWeak.Subject,
                    Category = primaryWeak.Category,
                    TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                    TargetCount = baseTaskCount,
                    CompletedCount = 0,
                    TargetAccuracy = isCorrectivePlan ? targetAccuracy : 80.0,
                    CreatedAt = DateTime.Now
                });
            }

            // 次弱考点攻坚 (确保至少配置 2 个差异化攻坚考点；全学科计划下优先兼顾跨学科平衡)
            var secondaryWeak = isCrossSubjectPlan && primaryWeak != null
                ? (weakCategories.FirstOrDefault(c => !existingCategories.Contains(c.Category) && c.Subject != primaryWeak.Subject)
                    ?? weakPool.FirstOrDefault(c => !existingCategories.Contains(c.Category) && c.Subject != primaryWeak.Subject)
                    ?? masteryList.FirstOrDefault(c => !existingCategories.Contains(c.Category) && c.Subject != primaryWeak.Subject)
                    ?? weakCategories.FirstOrDefault(c => !existingCategories.Contains(c.Category))
                    ?? weakPool.FirstOrDefault(c => !existingCategories.Contains(c.Category))
                    ?? masteryList.FirstOrDefault(c => !existingCategories.Contains(c.Category)))
                : (weakCategories.FirstOrDefault(c => !existingCategories.Contains(c.Category))
                    ?? weakPool.FirstOrDefault(c => !existingCategories.Contains(c.Category))
                    ?? masteryList.FirstOrDefault(c => !existingCategories.Contains(c.Category)));

            if (secondaryWeak != null && plan.Tasks.Count < 3)
            {
                existingCategories.Add(secondaryWeak.Category);
                plan.Tasks.Add(new StudyPlanTask
                {
                    Id = Guid.NewGuid(),
                    StudyPlanId = plan.Id,
                    Title = $"突破攻坚考点：【{secondaryWeak.Category}】",
                    Subject = secondaryWeak.Subject,
                    Category = secondaryWeak.Category,
                    TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                    TargetCount = baseTaskCount,
                    CompletedCount = 0,
                    TargetAccuracy = isCorrectivePlan ? targetAccuracy : 80.0,
                    CreatedAt = DateTime.Now
                });
            }

            // 艾宾浩斯抗遗忘记忆唤醒（若之前尚未添加）
            if (!spacedAdded)
            {
                var urgentSpaced = spacedNodes.FirstOrDefault(s => !plan.Tasks.Any(t => t.Category == s.Category));
                if (urgentSpaced != null)
                {
                    plan.Tasks.Add(new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        StudyPlanId = plan.Id,
                        Title = $"艾宾浩斯抗遗忘唤醒：【{urgentSpaced.Category}】",
                        Subject = urgentSpaced.Subject,
                        Category = urgentSpaced.Category,
                        TaskType = StudyPlanTaskType.SpacedRepetition,
                        TargetCount = 8,
                        CompletedCount = 0,
                        TargetAccuracy = 85.0,
                        CreatedAt = DateTime.Now
                    });
                }
                else
                {
                    var errorGroup = unmasteredErrors
                        .Where(e => e.Question != null && !string.IsNullOrWhiteSpace(e.Question.Category) && !plan.Tasks.Any(t => t.Category == e.Question.Category))
                        .GroupBy(e => e.Question!.Category)
                        .OrderByDescending(g => g.Count())
                        .FirstOrDefault()
                        ?? unmasteredErrors
                            .GroupBy(e => e.Question?.Category ?? "基础综合")
                            .OrderByDescending(g => g.Count())
                            .FirstOrDefault();

                    string errSubject = errorGroup?.FirstOrDefault()?.Question?.Subject ?? (weakCategories.FirstOrDefault()?.Subject ?? "数学");
                    string errCategory = errorGroup?.Key ?? (weakCategories.FirstOrDefault()?.Category ?? "基础综合");

                    plan.Tasks.Add(new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        StudyPlanId = plan.Id,
                        Title = $"错题变式重练净化：【{errCategory}】",
                        Subject = errSubject,
                        Category = errCategory,
                        TaskType = StudyPlanTaskType.ErrorPurification,
                        TargetCount = 8,
                        CompletedCount = 0,
                        TargetAccuracy = 85.0,
                        CreatedAt = DateTime.Now
                    });
                }
            }

            // 全真综合实战演练
            var mainSub = (string.IsNullOrWhiteSpace(preferredSubject) || preferredSubject == "全部分科" || preferredSubject == "通用学科")
                ? (weakCategories.FirstOrDefault()?.Subject ?? "数学")
                : preferredSubject;
            int sprintCount = isAdvancingPlan ? 15 : (isCorrectivePlan ? (latestInsight!.FailureReasons.Contains(ProgressFailureReason.ExecutionProcrastination) ? 8 : 10) : 12);
            string sprintTitle = isAdvancingPlan && latestInsight!.SuccessExperiences.Contains(ProgressSuccessExperience.DifficultyClimbingTriumph)
                ? $"中考高阶压轴拔高冲刺：【{mainSub}】"
                : $"中考仿真全卷综合冲刺：【{mainSub}】";

            plan.Tasks.Add(new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = sprintTitle,
                Subject = mainSub,
                Category = "全部分类",
                TaskType = StudyPlanTaskType.ComprehensiveSprint,
                TargetCount = sprintCount,
                CompletedCount = 0,
                TargetAccuracy = isAdvancingPlan ? Math.Min(95.0, targetAccuracy + 2.0) : targetAccuracy,
                CreatedAt = DateTime.Now
            });

            // 6. 拟定个性化闭环目标综述与主动督促文案
            if (isCorrectivePlan)
            {
                plan.PlanGoalSummary = $"【闭环靶向纠偏】针对近期{string.Join("、", latestInsight!.FailureReasons.Select(r => r switch { ProgressFailureReason.InsufficientVolume => "做题量不足", ProgressFailureReason.NeglectedSpacedRepetition => "抗遗忘衰减", ProgressFailureReason.PrerequisiteKnowledgeDeficit => "前置知识卡点", ProgressFailureReason.CarelessnessAndSpeed => "粗心急躁", ProgressFailureReason.CognitiveOverload => "认知负荷过重", ProgressFailureReason.ConceptBlindSpotDeficit => "概念认知盲区", ProgressFailureReason.DifficultyMismatchPlateau => "难度梯度不匹配", ProgressFailureReason.ExecutionProcrastination => "执行拖延滞后", _ => "状态瓶颈" }))}，针对性优化题量难度梯度，稳步重构提分势能！";
                plan.LatestSupervisionMessage = latestInsight.FailureReasons.Contains(ProgressFailureReason.ExecutionProcrastination)
                    ? $"🤖 小北助手已为你定制微步起跑自律方案：放下焦虑，今天仅需完成 3 题即可点燃学习引擎，稳步重建打卡节奏！"
                    : $"🤖 小北助手已结合闭环复盘为你纠偏重构计划：卸下心理包袱，从稳健筑底小步起跑，稳稳重回上升通道！";
            }
            else if (isAdvancingPlan)
            {
                plan.PlanGoalSummary = $"【闭环经验进阶】吸收本周期在考点攻坚与能力突破上的成功经验，乘胜追击，向更高综合难度与解题熟练度发起冲刺，冲击满分实力！";
                plan.LatestSupervisionMessage = $"🤖 恭喜你在上一周期取得【{latestInsight!.StatusBadgeTitle}】！小北助手已为你完成计划自适应升阶，继续保持优势突破！";
            }
            else
            {
                plan.PlanGoalSummary = $"本周期聚焦攻坚 {string.Join("与", weakCategories.Take(2).Select(w => $"【{w.Category}】"))}，强化抗遗忘复习，目标综合正确率达 {plan.TargetAccuracyRate:F0}%！";
                plan.LatestSupervisionMessage = $"🤖 小北助手已为你生成专属提分计划，涵盖 {plan.Tasks.Count} 项重点突破任务。加油冲刺，稳步达成目标！";
            }

            plan.LastSupervisedAt = DateTime.Now;

            ctx.StudyPlans.Add(plan);
            await ctx.SaveChangesAsync();

            return plan;
        }

        public async Task<(bool Updated, string? FeedbackMessage)> RecordPracticeProgressAsync(Guid userId, string subject, string category, bool isCorrect, Guid? planTaskId = null)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            StudyPlan? plan = null;
            if (planTaskId.HasValue && planTaskId.Value != Guid.Empty)
            {
                plan = await ctx.StudyPlans
                    .Include(p => p.Tasks)
                    .Where(p => p.UserId == userId && p.Tasks.Any(t => t.Id == planTaskId.Value))
                    .OrderByDescending(p => p.CreatedAt)
                    .FirstOrDefaultAsync();
            }

            if (plan == null)
            {
                plan = await ctx.StudyPlans
                    .Include(p => p.Tasks)
                    .Where(p => p.UserId == userId && p.Status == StudyPlanStatus.Active)
                    .OrderByDescending(p => p.CreatedAt)
                    .FirstOrDefaultAsync();
            }

            if (plan == null || plan.Tasks == null || plan.Tasks.Count == 0)
            {
                return (false, null);
            }

            // 查找优先匹配的子任务：
            // 0. 若明确指定了 planTaskId，优先精确匹配该任务（即使已完成也作为强化复习推进，避免回退污染其他任务）
            // 1. 精确匹配 Subject + Category 且未完成
            // 2. 知识图谱/语义模糊匹配 Subject + Category 且未完成
            // 3. 匹配 Subject 且 (Category 为综合/全部分类 或 冲刺任务) 且未完成
            // 4. 任意学科匹配未完成任务
            // 5. 计划中通识/跨学科未完成任务 (严禁跨学科污染单科专项任务)
            StudyPlanTask? targetTask = null;
            bool isReinforcementMode = false;
            if (planTaskId.HasValue && planTaskId.Value != Guid.Empty)
            {
                var specificTask = plan.Tasks.FirstOrDefault(t => t.Id == planTaskId.Value);
                if (specificTask != null)
                {
                    if (IsCrossSubjectTask(specificTask) || string.IsNullOrWhiteSpace(subject) || PrerequisiteKnowledgeGraph.MatchSubject(specificTask.Subject, subject))
                    {
                        targetTask = specificTask;
                        if (targetTask.IsCompleted)
                        {
                            isReinforcementMode = true;
                        }
                    }
                    else
                    {
                        // 明确指定了任务但学科不匹配，严禁回退并污染其他不相干的未完成任务
                        return (false, null);
                    }
                }
            }

            if (targetTask == null && (!planTaskId.HasValue || planTaskId.Value == Guid.Empty))
            {
                // 1. 精确匹配学科与考点分类
                targetTask = plan.Tasks
                    .FirstOrDefault(t => !t.IsCompleted && string.Equals(t.Subject, subject, StringComparison.OrdinalIgnoreCase) && string.Equals(t.Category, category, StringComparison.OrdinalIgnoreCase));

                // 2. 知识图谱/语义相似考点匹配
                if (targetTask == null)
                {
                    targetTask = plan.Tasks
                        .FirstOrDefault(t => !t.IsCompleted && 
                            PrerequisiteKnowledgeGraph.MatchSubject(t.Subject, subject) && 
                            PrerequisiteKnowledgeGraph.MatchCategory(t.Category, category));
                }

                // 3. 匹配同学科下的综合冲刺或全品类任务 (严禁非全品类的单项专项任务被其他不相关考点练习误匹配)
                if (targetTask == null)
                {
                    targetTask = plan.Tasks
                        .FirstOrDefault(t => !t.IsCompleted && 
                            PrerequisiteKnowledgeGraph.MatchSubject(t.Subject, subject) && 
                            (t.Category == "全部分类" || t.Category == "全真综合" || t.Category == "综合" || string.IsNullOrWhiteSpace(t.Category) || t.TaskType == StudyPlanTaskType.ComprehensiveSprint));
                }

                // 4. 跨学科综合冲刺任务
                if (targetTask == null)
                {
                    targetTask = plan.Tasks.FirstOrDefault(t => !t.IsCompleted && IsCrossSubjectTask(t) &&
                        (t.Category == "全部分类" || t.Category == "全真综合" || t.Category == "综合" || string.IsNullOrWhiteSpace(t.Category) || t.TaskType == StudyPlanTaskType.ComprehensiveSprint));
                }
            }

            if (targetTask == null)
            {
                // 任务全完成 (仅当计划存在且子任务非空、且全部子任务已标记完成时)
                if (plan.Tasks != null && plan.Tasks.Count > 0 && plan.Tasks.All(t => t.IsCompleted))
                {
                    if (plan.Status == StudyPlanStatus.Active)
                    {
                        plan.Status = StudyPlanStatus.Completed;
                        plan.CompletedDate = DateTime.Now;
                        plan.UpdatedAt = DateTime.Now;
                        await ctx.SaveChangesAsync();
                    }
                    return (true, "🎉 恭喜！你已圆满达成当前学习计划的全部任务指标！");
                }
                return (false, null);
            }

            targetTask.CompletedCount++;
            if (isCorrect)
            {
                targetTask.CorrectCount++;
            }

            double currentAcc = targetTask.CurrentAccuracyRate;
            if (!targetTask.IsCompleted)
            {
                // 达标判定严谨化：必须达到目标正确率；若持续练习刷满额外题量，底线要求至少达到 70% 或 (目标-10%)，严禁极低正确率（如 1/15=6%）虚假达标
                bool achievedAccuracy = targetTask.TargetAccuracy <= 0 || currentAcc >= (targetTask.TargetAccuracy - 0.1);
                bool achievedPerseverance = targetTask.TargetAccuracy > 0 && targetTask.CompletedCount >= (targetTask.TargetCount + 5) && currentAcc >= Math.Max(70.0, targetTask.TargetAccuracy - 10.0);

                if (targetTask.CompletedCount >= targetTask.TargetCount && (achievedAccuracy || achievedPerseverance))
                {
                    targetTask.IsCompleted = true;
                    targetTask.CompletedAt = DateTime.Now;
                }
            }

            plan.UpdatedAt = DateTime.Now;

            // 检查整个计划是否因此达成 (任务集合必须非空且全部完成)
            bool allFinished = plan.Tasks != null && plan.Tasks.Count > 0 && plan.Tasks.All(t => t.IsCompleted);
            if (allFinished && plan.Status == StudyPlanStatus.Active)
            {
                plan.Status = StudyPlanStatus.Completed;
                plan.CompletedDate = DateTime.Now;
            }

            await ctx.SaveChangesAsync();

            string feedback;
            if (isReinforcementMode)
            {
                feedback = $"🎯 【复习巩固强化】考点【{targetTask.Title}】已完成强化练习 (累计 {targetTask.CompletedCount} 题，当前正确率 {currentAcc:F1}%)！";
            }
            else if (allFinished)
            {
                feedback = $"🎉 恭喜达成计划任务【{targetTask.Title}】！你已圆满达成当前学习计划的全部任务指标！";
            }
            else if (targetTask.IsCompleted)
            {
                feedback = $"🎉 恭喜达成计划任务【{targetTask.Title}】(完成 {targetTask.CompletedCount}/{targetTask.TargetCount} 题，达标正确率 {currentAcc:F1}%)！";
            }
            else if (targetTask.CompletedCount >= targetTask.TargetCount)
            {
                feedback = $"🎯 计划任务【{targetTask.Title}】题量已满 ({targetTask.CompletedCount}/{targetTask.TargetCount} 题)，当前正确率 {currentAcc:F1}% 暂未达到 {targetTask.TargetAccuracy:F0}%，继续答对冲刺达标！";
            }
            else
            {
                feedback = $"🎯 学习计划推进：【{targetTask.Title}】已完成 {targetTask.CompletedCount}/{targetTask.TargetCount} 题 (当前正确率 {currentAcc:F1}%，目标 {targetTask.TargetAccuracy:F0}%)！";
            }

            return (true, feedback);
        }

        public async Task<(string NudgeMessage, string Severity, Guid? UrgentTaskId)> SuperviseAndNudgeAsync(Guid userId, Guid? requestorUserId = null)
        {
            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty && requestorUserId.Value != userId)
            {
                if (!await IsAuthorizedToAccessStudentAsync(requestorUserId.Value, userId))
                {
                    return ("无权访问该学员的学习计划", "Error", null);
                }
            }

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var plan = await ctx.StudyPlans
                .Include(p => p.Tasks)
                .Where(p => p.UserId == userId && (p.Status == StudyPlanStatus.Active || p.Status == StudyPlanStatus.Completed))
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

            var user = await ctx.Users.FindAsync(userId);
            if (user == null)
            {
                return ("欢迎开启今日学习！", "Info", null);
            }

            if (plan == null)
            {
                return ($"🌟 {user.Username}，你当前还没有制定学习计划，点击下方可由超级助手自适应定制一份专属提分计划！", "Info", null);
            }

            var unfinishedTasks = plan.Tasks.Where(t => !t.IsCompleted).ToList();
            if (unfinishedTasks.Count == 0 || plan.IsFullyCompleted || plan.Status == StudyPlanStatus.Completed)
            {
                return ($"🏆 太出色了，{user.Username}！本周学习计划已 100% 达成！建议进行持续迭代闭环复盘，沉淀经验并开启下一代计划！", "Success", null);
            }

            var daysPassed = (DateTime.Now.Date - plan.StartDate.Date).TotalDays;
            double progress = plan.ProgressPercent;
            var urgentTask = unfinishedTasks.FirstOrDefault();

            // 若家长在近 24 小时内发送了暖心督促寄语，优先呈现家长关怀与最紧迫任务提示，不被系统通用机器人文案冲刷覆盖
            bool hasRecentParentMessage = !string.IsNullOrWhiteSpace(plan.LatestSupervisionMessage) &&
                                          plan.LatestSupervisionMessage.StartsWith("👨‍👩‍👦") &&
                                          plan.LastSupervisedAt.HasValue &&
                                          plan.LastSupervisedAt.Value > DateTime.Now.AddHours(-24);

            if (hasRecentParentMessage)
            {
                return (plan.LatestSupervisionMessage, "Success", urgentTask?.Id);
            }

            string message;
            string severity;

            // 检查最近闭环洞察中是否有待纠偏或正向反馈
            var latestInsight = await ctx.EvolutionClosedLoopInsights
                .AsNoTracking()
                .Where(e => e.UserId == userId)
                .OrderByDescending(e => e.AnalyzedAt)
                .FirstOrDefaultAsync();

            // 1. 瓶颈卡点、前置筑底与遗忘衰退优先提醒
            var bottleneckTask = unfinishedTasks.FirstOrDefault(t => t.CompletedCount >= t.TargetCount && t.CurrentAccuracyRate < (t.TargetAccuracy - 10.0));
            var nearThresholdTask = unfinishedTasks.FirstOrDefault(t => t.CompletedCount >= t.TargetCount && !t.IsCompleted);
            var prereqTask = unfinishedTasks.FirstOrDefault(t => t.Title.StartsWith("前置筑底补漏") || t.Title.StartsWith("深层病灶根基筑底"));
            var spacedTask = unfinishedTasks.FirstOrDefault(t => t.TaskType == StudyPlanTaskType.SpacedRepetition);

            if (bottleneckTask != null)
            {
                message = $"🤝 【耐心破局点拨】助手注意到你在【{bottleneckTask.Title}】已完成 {bottleneckTask.CompletedCount} 题但正确率暂遇瓶颈（{bottleneckTask.CurrentAccuracyRate:F0}%）。切勿心急硬刷！建议点击题目解析梳理核心解法，或使用【苏格拉底 AI 启发】逐层推导，稳扎稳打攻克难关！";
                severity = "Info";
                urgentTask = bottleneckTask;
            }
            else if (nearThresholdTask != null)
            {
                message = $"🎯 【临界达标冲刺】当前任务【{nearThresholdTask.Title}】做题配额已达成（{nearThresholdTask.CompletedCount}/{nearThresholdTask.TargetCount} 题），正确率已逼近目标（{nearThresholdTask.CurrentAccuracyRate:F0}% / 目标 {nearThresholdTask.TargetAccuracy:F0}%）！再接再厉多做几道巩固题，一举跨越达标线！";
                severity = "Success";
                urgentTask = nearThresholdTask;
            }
            else if (prereqTask != null)
            {
                message = $"💡 【前置筑底提醒】小北助手已为你定位前置卡点与底层深层病灶，建议优先攻坚【{prereqTask.Title}】，筑牢地基后再攻难关！";
                severity = "Info";
                urgentTask = prereqTask;
            }
            else if (spacedTask != null)
            {
                message = $"⚠️ 【抗遗忘预警】考点【{spacedTask.Category}】记忆处于临界衰减期，建议今天优先完成 {spacedTask.TargetCount - spacedTask.CompletedCount} 道复习唤醒题！";
                severity = "Warning";
                urgentTask = spacedTask;
            }
            else if (latestInsight != null && !latestInsight.HasImproved && !string.IsNullOrWhiteSpace(latestInsight.FailureReasonsCsv) && latestInsight.FailureReasonsCsv.Contains(((int)ProgressFailureReason.ExecutionProcrastination).ToString()))
            {
                message = $"🌱 【微步启动督促】小北助手发现你最近有些懈怠。不要有心理包袱！今天只需轻松完成 3 道基础题，就能重新点燃学习引擎！";
                severity = "Warning";
            }
            else if (latestInsight != null && !latestInsight.HasImproved && !string.IsNullOrWhiteSpace(latestInsight.FailureReasonsCsv) && latestInsight.FailureReasonsCsv.Contains(((int)ProgressFailureReason.ConceptBlindSpotDeficit).ToString()))
            {
                message = $"🔍 【概念盲区点拨】复盘定位到底层考点存在认知盲区，切忌盲目硬刷！建议先查看解题解析与推导原理，再攻坚任务！";
                severity = "Info";
            }
            else if (latestInsight != null && !latestInsight.HasImproved && !string.IsNullOrWhiteSpace(latestInsight.FailureReasonsCsv) && latestInsight.FailureReasonsCsv.Contains(((int)ProgressFailureReason.CarelessnessAndSpeed).ToString()) && daysPassed <= 2)
            {
                message = $"🧘 【审题专注提醒】复盘检测到此前解题节奏偏急躁。做题时建议先读完题干停留 8 秒以上，开启草稿纸演算后再选！";
                severity = "Warning";
            }
            else if (latestInsight != null && latestInsight.HasImproved && !string.IsNullOrWhiteSpace(latestInsight.SuccessExperiencesCsv) && latestInsight.SuccessExperiencesCsv.Contains(((int)ProgressSuccessExperience.DifficultyClimbingTriumph).ToString()) && progress < 70.0)
            {
                message = $"🧗 【攀登突破激励】复盘见证你在高星拔高挑战题上实现硬核跨越！保持解题势能，继续攻坚【{urgentTask?.Title}】，稳固拔高实力！";
                severity = "Success";
            }
            else if (DateTime.Now.Date > plan.TargetEndDate.Date)
            {
                message = $"⚠️ 【逾期冲关督促】计划已超过预定截止日期！剩余 {unfinishedTasks.Count} 项突破任务，建议尽快攻坚【{urgentTask?.Title}】完成收官，或重新自适应演进新计划！";
                severity = "Warning";
            }
            else if (plan.RemainingDays == 0 || DateTime.Now.Date >= plan.TargetEndDate.Date)
            {
                message = $"⏳ 【临期决胜突围】计划周期已进入冲刺尾声！剩余 {unfinishedTasks.Count} 项突破任务，建议优先攻坚【{urgentTask?.Title}】，微步抢分达成目标！";
                severity = "Warning";
            }
            else if (daysPassed >= 2 && progress == 0.0)
            {
                message = $"🌱 【破冰起跑】计划已启动 {(int)daysPassed} 天尚未开练，万事开头难！小北助手已为你准备了轻量热身微步，优先攻坚【{urgentTask?.Title}】，做 1 题就能点燃学习引擎！";
                severity = "Warning";
            }
            else if (progress > 0.0 && progress < 100.0 && user.LastStudyDate != DateTime.MinValue && (DateTime.Now.Date - user.LastStudyDate.Date).TotalDays >= 2)
            {
                int idleDays = (int)(DateTime.Now.Date - user.LastStudyDate.Date).TotalDays;
                message = $"🌱 【节律唤醒】已连续 {idleDays} 天未练习，解题手感容易冷却！今天只需攻坚【{urgentTask?.Title}】完成 3 道微步热身题，就能重新找回学习心流！";
                severity = "Warning";
            }
            else if (daysPassed >= 3 && progress < 30.0)
            {
                message = $"⏳ 【进度稍有滞后】计划已过 {daysPassed:F0} 天，整体进度为 {progress:F0}%。建议抽空突破【{urgentTask?.Title}】，每天坚持 15 题即可按期达标！";
                severity = "Warning";
            }
            else if (urgentTask != null && !urgentTask.IsCompleted && urgentTask.CompletedCount > 0 && (urgentTask.TargetCount - urgentTask.CompletedCount) == 1)
            {
                message = $"🎯 【临门一脚冲刺】当前任务【{urgentTask.Title}】已完成 {urgentTask.CompletedCount}/{urgentTask.TargetCount} 题，仅差最后 1 题即可斩获达标勋章！一鼓作气拿下它！";
                severity = "Success";
            }
            else if (user.TodayAnsweredCount == 0)
            {
                int currentHour = DateTime.Now.Hour;
                if (currentHour >= 5 && currentHour < 12)
                {
                    message = $"🌅 【晨光破冰起跑】清晨是大脑敏锐度与记忆激活的黄金时段！今日距打卡还差 {user.DailyTargetQuestions} 题，攻坚【{urgentTask?.Title}】，开启高效晨间学习心流！";
                }
                else if (currentHour >= 12 && currentHour < 18)
                {
                    message = $"⚡ 【午后能量充能】午后思维活跃，距今日打卡还差 {user.DailyTargetQuestions} 题！攻坚【{urgentTask?.Title}】快速热身，保持连续打卡火花！";
                }
                else if (currentHour >= 18 && currentHour < 22)
                {
                    message = $"🌙 【晚间复盘冲刺】睡前巩固是固化知识神经突触的关键窗口！今日距打卡还差 {user.DailyTargetQuestions} 题，攻坚【{urgentTask?.Title}】，圆满完成今日打卡！";
                }
                else
                {
                    message = $"🌌 【深夜温馨提醒】夜深了注意劳逸结合！建议攻坚【{urgentTask?.Title}】微步完成 2-3 题打卡后早点休息，规律作息才能持久提分！";
                }
                severity = "Info";
            }
            else if (progress >= 70.0)
            {
                message = $"🔥 【冲刺在即】计划已完成 {progress:F0}%，冲刺势头非常棒！继续攻坚剩余 {unfinishedTasks.Count} 个任务，冲刺达标勋章！";
                severity = "Success";
            }
            else
            {
                message = $"💪 【保持节奏】当前计划进度 {progress:F0}%，坚持每日按计划练习，稳步攻克薄弱盲区！";
                severity = "Info";
            }

            bool shouldIncrementNudge = plan.SupervisionNudgeCount == 0 ||
                                        !plan.LastSupervisedAt.HasValue ||
                                        (DateTime.Now - plan.LastSupervisedAt.Value).TotalMinutes >= 30 ||
                                        plan.LatestSupervisionMessage != message;
            if (shouldIncrementNudge)
            {
                plan.SupervisionNudgeCount++;
            }
            plan.LastSupervisedAt = DateTime.Now;
            plan.LatestSupervisionMessage = message;
            await ctx.SaveChangesAsync();

            return (message, severity, urgentTask?.Id);
        }

        public async Task<ClosedLoopDiagnosisResultDto> EvaluateClosedLoopProgressAsync(Guid userId, Guid? requestorUserId = null)
        {
            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty && requestorUserId.Value != userId)
            {
                if (!await IsAuthorizedToAccessStudentAsync(requestorUserId.Value, userId))
                {
                    throw new UnauthorizedAccessException("无权查看或评估该学员的学习闭环进展");
                }
            }

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var user = await ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            var now = DateTime.Now;
            var sevenDaysAgo = now.AddDays(-7);
            var fourteenDaysAgo = now.AddDays(-14);

            // 1. 获取近 7 天与历史基准的答题数据
            var recentRecords = await ctx.PracticeRecords
                .AsNoTracking()
                .Include(r => r.Question)
                .Where(r => r.UserId == userId && r.AnsweredAt >= sevenDaysAgo)
                .ToListAsync();

            var prevRecords = await ctx.PracticeRecords
                .AsNoTracking()
                .Include(r => r.Question)
                .Where(r => r.UserId == userId && r.AnsweredAt >= fourteenDaysAgo && r.AnsweredAt < sevenDaysAgo)
                .ToListAsync();

            // 若 prevRecords 记录少于 3 条，尝试拉取更早的历史总记录作为对照均线
            double prevAccuracy;
            double prevSpeed;
            if (prevRecords.Count >= 3)
            {
                prevAccuracy = (double)prevRecords.Count(r => r.IsCorrect) / prevRecords.Count * 100.0;
                prevSpeed = prevRecords.Average(r => r.TimeTakenSeconds);
            }
            else
            {
                var olderRecords = await ctx.PracticeRecords
                    .AsNoTracking()
                    .Where(r => r.UserId == userId && r.AnsweredAt < sevenDaysAgo)
                    .Select(r => new { r.IsCorrect, r.TimeTakenSeconds })
                    .ToListAsync();

                if (olderRecords.Count > 0)
                {
                    prevAccuracy = (double)olderRecords.Count(r => r.IsCorrect) / olderRecords.Count * 100.0;
                    prevSpeed = olderRecords.Average(r => r.TimeTakenSeconds);
                }
                else
                {
                    prevAccuracy = recentRecords.Count > 0 ? (double)recentRecords.Count(r => r.IsCorrect) / recentRecords.Count * 100.0 : 70.0;
                    prevSpeed = recentRecords.Count > 0 ? recentRecords.Average(r => r.TimeTakenSeconds) : 45.0;
                }
            }

            double recentAccuracy = recentRecords.Count > 0
                ? (double)recentRecords.Count(r => r.IsCorrect) / recentRecords.Count * 100.0
                : prevAccuracy;

            double recentSpeed = recentRecords.Count > 0
                ? recentRecords.Average(r => r.TimeTakenSeconds)
                : prevSpeed;

            double accuracyDelta = Math.Round(recentAccuracy - prevAccuracy, 1);
            double speedImprovement = Math.Round(Math.Max(-20.0, Math.Min(60.0, prevSpeed - recentSpeed)), 1);

            // 2. 统计错题净化成效与薄弱点突破
            var purifiedRecentErrors = await ctx.ErrorItems
                .AsNoTracking()
                .Where(e => e.UserId == userId && e.IsMastered && e.LastRevisedAt >= sevenDaysAgo)
                .CountAsync();

            var totalUnmasteredErrors = await ctx.ErrorItems
                .AsNoTracking()
                .Where(e => e.UserId == userId && !e.IsMastered)
                .CountAsync();

            // 真实考点突破：近期有作答且正确率超过 75% 的候选考点
            var candidateCategories = recentRecords
                .Where(r => r.Question != null && !string.IsNullOrWhiteSpace(r.Question.Category))
                .GroupBy(r => r.Question!.Category)
                .Select(g => new
                {
                    Category = g.Key,
                    Total = g.Count(),
                    Correct = g.Count(r => r.IsCorrect),
                    Acc = (double)g.Count(r => r.IsCorrect) / g.Count() * 100.0,
                    HasRecentError = g.Any(r => !r.IsCorrect)
                })
                .Where(c => c.Total >= 3 && c.Acc >= 75.0)
                .ToList();

            // 严格考点薄弱溯源：仅将真正存在薄弱痕迹（错题本曾收录、历史基线正确率 < 75% 或有错、被列入弱项攻坚/抗遗忘任务、或近期初次尝试存在错题但终成达标）的考点计入 WeaknessOvercomeCount，杜绝固有优势考点虚假刷分
            var errorCategories = await ctx.ErrorItems
                .AsNoTracking()
                .Where(e => e.UserId == userId && e.Question != null && !string.IsNullOrWhiteSpace(e.Question.Category))
                .Select(e => e.Question!.Category)
                .Distinct()
                .ToListAsync();

            var priorCategoryStats = await ctx.PracticeRecords
                .AsNoTracking()
                .Where(r => r.UserId == userId && r.AnsweredAt < sevenDaysAgo && r.Question != null && !string.IsNullOrWhiteSpace(r.Question.Category))
                .GroupBy(r => r.Question!.Category)
                .Select(g => new
                {
                    Category = g.Key,
                    Total = g.Count(),
                    Correct = g.Count(r => r.IsCorrect)
                })
                .ToListAsync();

            var historicallyWeakCategories = priorCategoryStats
                .Where(p => p.Total > 0 && ((double)p.Correct / p.Total * 100.0 < 75.0 || p.Correct < p.Total))
                .Select(p => p.Category)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var planWeakCategories = await ctx.StudyPlanTasks
                .AsNoTracking()
                .Where(t => t.StudyPlan != null && t.StudyPlan.UserId == userId && !string.IsNullOrWhiteSpace(t.Category) &&
                            (t.TaskType == StudyPlanTaskType.WeaknessBreakthrough || t.TaskType == StudyPlanTaskType.SpacedRepetition))
                .Select(t => t.Category)
                .Distinct()
                .ToListAsync();

            var errorCategorySet = new HashSet<string>(errorCategories, StringComparer.OrdinalIgnoreCase);
            var planWeakCategorySet = new HashSet<string>(planWeakCategories, StringComparer.OrdinalIgnoreCase);

            var genuineOvercomeCategories = candidateCategories.Where(c =>
                errorCategorySet.Contains(c.Category) ||
                historicallyWeakCategories.Contains(c.Category) ||
                planWeakCategorySet.Contains(c.Category) ||
                c.HasRecentError
            ).ToList();

            int weaknessOvercomeCount = genuineOvercomeCategories.Count;
            var recentCategories = genuineOvercomeCategories.Count > 0 ? genuineOvercomeCategories : candidateCategories;

            // 3. 判定学生是否进步 (ProgressEvaluationStatus)
            ProgressEvaluationStatus status;
            bool hasImproved;

            int activeDaysCount = recentRecords.Select(r => r.AnsweredAt.Date).Distinct().Count();
            bool isIntermittent = recentRecords.Count >= 8 && activeDaysCount <= 2;

            if (recentRecords.Count >= 5 && (accuracyDelta >= 5.0 || (accuracyDelta >= -2.0 && weaknessOvercomeCount >= 2) || (accuracyDelta >= 0 && purifiedRecentErrors >= 3)))
            {
                status = ProgressEvaluationStatus.Progressing;
                hasImproved = true;
            }
            else if (accuracyDelta < -4.0 && recentRecords.Count >= 5)
            {
                // 正确率出现显著断崖式下滑（降幅超过4%），定性为滑坡倒退，需触发针对性归因与救偏
                status = ProgressEvaluationStatus.Regressing;
                hasImproved = false;
            }
            else if (isIntermittent)
            {
                // 间歇性单日/两日大突击后长时间断档停滞：缺乏匀速节律，定性为遭遇瓶颈
                status = ProgressEvaluationStatus.Stagnant;
                hasImproved = false;
            }
            else if (recentRecords.Count >= 3 && ((accuracyDelta >= 0.0 && recentAccuracy >= 60.0) || accuracyDelta >= 8.0 || (speedImprovement >= 3.0 && recentAccuracy >= 60.0 && accuracyDelta >= -4.0) || (purifiedRecentErrors >= 1 && accuracyDelta >= -4.0)))
            {
                status = ProgressEvaluationStatus.SteadilyImproving;
                hasImproved = true;
            }
            else if (recentRecords.Count > 0 && recentRecords.Count < 3 && recentAccuracy >= 70.0)
            {
                // 新启程阶段：少题量但高正确率，予以正向稳步起跑判定
                status = ProgressEvaluationStatus.SteadilyImproving;
                hasImproved = true;
            }
            else
            {
                status = ProgressEvaluationStatus.Stagnant;
                hasImproved = false;
            }

            int agileCount = recentRecords.Count(r => r.IsCorrect && r.TimeTakenSeconds <= 15);
            int steadyCount = recentRecords.Count(r => r.IsCorrect && r.TimeTakenSeconds > 15);
            int carelessCount = recentRecords.Count(r => !r.IsCorrect && r.TimeTakenSeconds <= 15);
            int strugglingCount = recentRecords.Count(r => !r.IsCorrect && r.TimeTakenSeconds > 15);

            string dominantPaceStyle = "稳健精进型";
            if (carelessCount > 0 && carelessCount >= Math.Max(2, recentRecords.Count / 3))
            {
                dominantPaceStyle = "急躁粗心型";
            }
            else if (strugglingCount > 0 && strugglingCount >= Math.Max(2, recentRecords.Count / 3))
            {
                dominantPaceStyle = "攻坚卡壳型";
            }
            else if (agileCount >= Math.Max(2, recentRecords.Count / 2))
            {
                dominantPaceStyle = "敏捷心流型";
            }

            string cognitivePaceInsight;
            switch (dominantPaceStyle)
            {
                case "敏捷心流型":
                    cognitivePaceInsight = $"⚡ 【敏捷心流】解题直觉敏锐且准确率极高（{agileCount} 道快速正确作答），已形成深层思维肌肉记忆。建议在保持敏锐节奏的同时，适当增加多步骤综合变式题，向中考压轴高分发起冲刺！";
                    break;
                case "急躁粗心型":
                    cognitivePaceInsight = $"⚠️ 【急躁警报】作答节奏偏急促且失误率较高（{carelessCount} 道快速丢分）。认知分析表明：多因未读完题干即凭直觉作答或计算跳步。强烈建议开启草稿纸演算，强制审题停留 8 秒以上！";
                    break;
                case "攻坚卡壳型":
                    cognitivePaceInsight = $"💡 【卡壳破局】在部分高阶题上耗时较长且受阻（{strugglingCount} 道耗时未果）。这表明遇到深层认知断层，切勿死磕硬拼，建议使用【苏格拉底 AI 启发】层层拆解子问题寻找突破口！";
                    break;
                case "稳健精进型":
                default:
                    cognitivePaceInsight = $"🎯 【稳健精进】审题严谨深思熟虑（{steadyCount} 道稳扎稳打正确作答），基础知识底座极其扎实。下一阶段可通过典型题型解法归纳，微幅提升前序基础题的解题熟练度。";
                    break;
            }

            string momentumPraiseBadge;
            if (hasImproved && (recentAccuracy >= 85.0 || (user != null && user.CurrentStreak >= 3) || weaknessOvercomeCount >= 2))
            {
                momentumPraiseBadge = "🔥 高能突破动量 · 极速蜕变";
            }
            else if (hasImproved)
            {
                momentumPraiseBadge = "✨ 稳健上升动量 · 循序渐进";
            }
            else if (status == ProgressEvaluationStatus.Stagnant)
            {
                momentumPraiseBadge = "⏳ 蓄势待发 · 蓄力突破期";
            }
            else
            {
                momentumPraiseBadge = "🛡️ 筑底守护 · 韧性重构";
            }

            var result = new ClosedLoopDiagnosisResultDto
            {
                UserId = userId,
                AnalyzedAt = DateTime.Now,
                EvaluationStatus = status,
                HasImproved = hasImproved,
                AccuracyDelta = accuracyDelta,
                SpeedDeltaSeconds = speedImprovement,
                WeaknessOvercomeCount = weaknessOvercomeCount,
                PurifiedErrorsCount = purifiedRecentErrors,
                PotentialScore = Math.Clamp((int)Math.Round((recentRecords.Count > 0 ? recentAccuracy : Math.Min(recentAccuracy, 50.0)) * 0.7 + (weaknessOvercomeCount * 5) + (purifiedRecentErrors * 3)), 40, 99),
                AgileCount = agileCount,
                SteadyCount = steadyCount,
                CarelessCount = carelessCount,
                StrugglingCount = strugglingCount,
                DominantPaceStyle = dominantPaceStyle,
                CognitivePaceInsight = cognitivePaceInsight,
                MomentumPraiseBadge = momentumPraiseBadge
            };

            switch (status)
            {
                case ProgressEvaluationStatus.Progressing:
                    result.StatusBadgeTitle = "🎉 显著飞跃";
                    result.StatusBadgeColor = "Success";
                    break;
                case ProgressEvaluationStatus.SteadilyImproving:
                    result.StatusBadgeTitle = "⚡ 稳步提升";
                    result.StatusBadgeColor = "Info";
                    break;
                case ProgressEvaluationStatus.Stagnant:
                    result.StatusBadgeTitle = "⏳ 遭遇瓶颈";
                    result.StatusBadgeColor = "Warning";
                    break;
                case ProgressEvaluationStatus.Regressing:
                default:
                    result.StatusBadgeTitle = "⚠️ 出现下滑";
                    result.StatusBadgeColor = "Error";
                    break;
            }

            // 4. 获取当前活跃计划上下文（供归因分析与成功经验提炼通用）
            var activePlanForDiag = await ctx.StudyPlans
                .AsNoTracking()
                .Include(p => p.Tasks)
                .Where(p => p.UserId == userId && p.Status == StudyPlanStatus.Active)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

            // 深度归因剖析：如果没进步，是什么原因？(Root Cause Analysis)
            var failureReasons = new List<ProgressFailureReason>();
            var failureDetails = new List<string>();
            var correctiveActions = new List<string>();

            if (!hasImproved)
            {
                // 检查行动拖延与督促履约 (Execution Procrastination)
                double activePlanDays = activePlanForDiag != null ? (now.Date - activePlanForDiag.StartDate.Date).TotalDays : 0;
                bool isProcrastinating = (activePlanForDiag != null && (
                    (activePlanDays >= 2 && activePlanForDiag.ProgressPercent < 25.0) ||
                    (activePlanForDiag.SupervisionNudgeCount >= 2 && activePlanForDiag.ProgressPercent < 35.0 && activePlanDays >= 1)
                )) || (recentRecords.Count == 0) || (user != null && user.CurrentStreak == 0 && recentRecords.Count < 5);

                if (isProcrastinating)
                {
                    failureReasons.Add(ProgressFailureReason.ExecutionProcrastination);
                    double curProgress = activePlanForDiag?.ProgressPercent ?? 0.0;
                    if (recentRecords.Count == 0)
                    {
                        failureDetails.Add($"• **缺乏执行督促与行动拖延**：近 7 天练习记录为 0 题，学习计划处于停滞状态，未迈出实践第一步。");
                    }
                    else
                    {
                        failureDetails.Add($"• **缺乏执行督促与行动拖延**：学习计划已推进 {(int)activePlanDays} 天，但实际达成进度仅 {curProgress:F0}%，多条督促提醒尚未充分转化为日常练习习惯。");
                    }
                    correctiveActions.Add("• 启动【微步履约策略】：将每日目标降阶为 5-8 题轻量切入，消除畏难情绪，优先通过每日首题完成打卡破冰。");
                }
                else if (isIntermittent)
                {
                    failureReasons.Add(ProgressFailureReason.ExecutionProcrastination);
                    failureDetails.Add($"• **练习节律断续失衡（间歇性突击后停滞）**：近 7 天虽累计完成 {recentRecords.Count} 题，但仅集中在 {activeDaysCount} 天突击作答，其余 {7 - activeDaysCount} 天处于停滞状态。认知科学表明突击式学习遗忘率极高，缺乏稳定的解题手感与知识沉淀。");
                    correctiveActions.Add("• 启动【每日匀速微步节律】：将单日大题量突击拆解为每日 10-15 题平稳打卡，用持续的心流节律对抗遗忘曲线！");
                }

                if (recentRecords.Count < 10)
                {
                    failureReasons.Add(ProgressFailureReason.InsufficientVolume);
                    failureDetails.Add("• **刷题刺激量不足**：近 7 天累计作答仅 " + recentRecords.Count + " 题，未达到巩固记忆与熟练度所需的最低刷题阈值。");
                    correctiveActions.Add("• 建议每天保持 15 道题的微步节奏，优先通过每日签到打卡重新建立解题手感。");
                }

                // 检查核心概念盲区 (Concept Blind Spot)
                var persistentErrorCategories = recentRecords
                    .Where(r => r.Question != null && !string.IsNullOrWhiteSpace(r.Question.Category))
                    .GroupBy(r => r.Question!.Category)
                    .Select(g => new
                    {
                        Category = g.Key,
                        Total = g.Count(),
                        Correct = g.Count(r => r.IsCorrect),
                        Acc = (double)g.Count(r => r.IsCorrect) / g.Count() * 100.0
                    })
                    .Where(c => c.Total >= 3 && c.Acc < 40.0)
                    .ToList();

                if (persistentErrorCategories.Count > 0)
                {
                    failureReasons.Add(ProgressFailureReason.ConceptBlindSpotDeficit);
                    var blindSpotNames = string.Join("、", persistentErrorCategories.Select(c => $"【{c.Category}】(近期正确率仅 {c.Acc:F0}%)"));
                    failureDetails.Add($"• **核心概念认知盲区卡点**：在 {blindSpotNames} 考点上反复失分，反映底层定义与定理推导存在认知盲区，绝非偶然粗心。");
                    correctiveActions.Add($"• 严禁机械刷题！建议先通过【苏格拉底 AI 启发】针对薄弱考点深度重构概念推导逻辑，再进行靶向变式巩固。");
                }

                // 检查艾宾浩斯临界
                var spacedNodes = await _studentEvolutionService.GetPendingSpacedReviewNodesAsync(userId, requestorUserId);
                if (spacedNodes.Count >= 2)
                {
                    failureReasons.Add(ProgressFailureReason.NeglectedSpacedRepetition);
                    failureDetails.Add($"• **艾宾浩斯记忆衰减临界未及时复习**：当前有 {spacedNodes.Count} 个考点记忆保留率已跌破 70%，旧错题反复丢分导致净正确率被拉低。");
                    correctiveActions.Add("• 优先进入【记忆唤醒副本】复习衰减考点，阻止知识滑坡。");
                }

                // 检查解题速度与粗心失误 (若错因多为审题不清或平均速度过快但错误高)
                var carelessErrors = await ctx.ErrorItems
                    .AsNoTracking()
                    .Where(e => e.UserId == userId && (e.ErrorReasonCategory.Contains("审题") || e.ErrorReasonCategory.Contains("粗心") || e.ErrorReasonCategory.Contains("计算")))
                    .CountAsync();

                if (carelessErrors >= 3 || (recentSpeed < 20.0 && recentAccuracy < 70.0))
                {
                    failureReasons.Add(ProgressFailureReason.CarelessnessAndSpeed);
                    failureDetails.Add("• **审题过急与粗心失误率过高**：做题时审题停留时长偏短，非受迫性概念误读或计算失误占比较大。");
                    correctiveActions.Add("• 启用【草稿纸步骤核算习惯】，强制审题至少读题 8 秒，勾画关键词后再作答。");
                }

                // 检查前置概念断层
                var weakCategories = await ctx.ErrorItems
                    .AsNoTracking()
                    .Include(e => e.Question)
                    .Where(e => e.UserId == userId && !e.IsMastered && e.Question != null && !string.IsNullOrWhiteSpace(e.Question.Category))
                    .Select(e => new { e.Question!.Subject, e.Question!.Category })
                    .Distinct()
                    .Take(2)
                    .ToListAsync();

                if (weakCategories.Count == 0 && recentRecords.Count > 0)
                {
                    weakCategories = recentRecords
                        .Where(r => !r.IsCorrect && r.Question != null && !string.IsNullOrWhiteSpace(r.Question.Category))
                        .Select(r => new { r.Question!.Subject, r.Question!.Category })
                        .Distinct()
                        .Take(2)
                        .ToList();
                }

                foreach (var wc in weakCategories)
                {
                    var prereqWarnings = await _studentEvolutionService.TraceWeakPrerequisitesAsync(userId, wc.Subject, wc.Category, requestorUserId);
                    if (prereqWarnings.Count > 0)
                    {
                        failureReasons.Add(ProgressFailureReason.PrerequisiteKnowledgeDeficit);
                        failureDetails.Add($"• **前置知识网断层卡点**：攻坚【{wc.Category}】时受阻，根源在前置概念【{prereqWarnings[0].PrerequisiteCategory}】未彻底掌握。");
                        correctiveActions.Add($"• 暂停直接死磕高难综合题，先回溯巩固前置基础【{prereqWarnings[0].PrerequisiteCategory}】。");
                        break;
                    }
                }

                // 检查试题难度梯度不匹配 (过陡超负荷或过易原地踏步)
                var hardRecords = recentRecords.Where(r => r.Question != null && r.Question.Difficulty >= 4).ToList();
                var easyRecords = recentRecords.Where(r => r.Question != null && r.Question.Difficulty <= 2).ToList();

                if (hardRecords.Count >= 3 && ((double)hardRecords.Count(r => r.IsCorrect) / hardRecords.Count * 100.0) < 40.0)
                {
                    failureReasons.Add(ProgressFailureReason.DifficultyMismatchPlateau);
                    failureDetails.Add("• **计划试题难度过陡/跨度过大**：近期练习中高星拔高题失分率过高，难度梯级超出当前认知舒适承载区，产生了挫败卡壳感。");
                    correctiveActions.Add("• 自适应调降难度梯级：优先在中档 Lv.2-3 试题中稳固核心解题范式，待正确率稳定在 80% 后再逐步攀升阶梯。");
                }
                else if (recentRecords.Count >= 10 && easyRecords.Count >= 8 && weaknessOvercomeCount == 0 && accuracyDelta <= 0)
                {
                    failureReasons.Add(ProgressFailureReason.DifficultyMismatchPlateau);
                    failureDetails.Add("• **练习停留在低难度舒适区**：近期练习主要集中在低星基础题，缺乏更高阶梯度的解题刺激，导致综合能力与提分潜力原地踏步。");
                    correctiveActions.Add("• 勇于打破舒适区：下一阶段计划将引入更多中考中高档题与压轴考点，激活深层思维潜能！");
                }

                if (failureReasons.Count == 0)
                {
                    failureReasons.Add(ProgressFailureReason.CognitiveOverload);
                    failureDetails.Add("• **题目综合难度偏高**：当前练习试题难度梯度过陡，直接冲击高星试题导致思维受阻。");
                    correctiveActions.Add("• 将做题难度自适应下调至 Lv.2-3 中档巩固题，以稳固信心为主。");
                }
            }

            result.FailureReasons = failureReasons;
            result.RootCauseDiagnosis = failureDetails.Count > 0
                ? string.Join("\n", failureDetails)
                : "当前处于平稳上升期，未检测到重大阻碍短板。";
            result.CorrectivePrescription = correctiveActions.Count > 0
                ? string.Join("\n", correctiveActions)
                : "继续保持当前节奏，按部就班推进自适应计划。";

            // 5. 深度经验沉淀：如果有进步，积累了什么宝贵经验？(Success Experience Harvest)
            var successExperiences = new List<ProgressSuccessExperience>();
            var successSummaries = new List<string>();

            if (weaknessOvercomeCount > 0)
            {
                successExperiences.Add(ProgressSuccessExperience.MasteredKeyBreakthrough);
                var overcameNames = string.Join("、", recentCategories.Take(2).Select(c => $"【{c.Category}】"));
                successSummaries.Add($"🏆 **靶向攻坚突破策略**：在 {overcameNames} 考点上集中火力专项突破，做题正确率已跃升至 75% 以上，证明集中精力攻坚薄弱考点极其高效！");
            }

            if (weaknessOvercomeCount > 0 && purifiedRecentErrors > 0)
            {
                successExperiences.Add(ProgressSuccessExperience.ConceptConsolidationMastery);
                successSummaries.Add($"🧠 **概念盲区攻坚清零**：在以往易错的核心概念上形成深刻认知闭环，彻底消除了认知盲区，考点掌握度实现质的飞跃！");
            }

            var hardSuccessRecords = recentRecords.Where(r => r.Question != null && r.Question.Difficulty >= 4).ToList();
            if (hardSuccessRecords.Count >= 2 && ((double)hardSuccessRecords.Count(r => r.IsCorrect) / hardSuccessRecords.Count * 100.0) >= 60.0)
            {
                successExperiences.Add(ProgressSuccessExperience.DifficultyClimbingTriumph);
                successSummaries.Add($"🧗 **难度阶梯爬坡突破**：成功跨越高难度试题门槛，在高星中考挑战题上取得高准确率，突破了原有能力天花板！");
            }

            if ((user?.CurrentStreak >= 3 || (activePlanForDiag != null && activePlanForDiag.ProgressPercent >= 60.0)) && recentRecords.Count >= 10)
            {
                successExperiences.Add(ProgressSuccessExperience.ProactiveSupervisionResponse);
                successSummaries.Add($"🎯 **主动履约敏捷自律**：对学习计划与打卡目标保持高度自律履约，按部就班高效执行，形成了极具韧性的自主学习节律！");
            }

            if (purifiedRecentErrors > 0)
            {
                successExperiences.Add(ProgressSuccessExperience.HighAccuracyPurification);
                successSummaries.Add($"🪄 **错题闭环净化红利**：本周期成功消灭净化了 {purifiedRecentErrors} 道历史错题，消灭死角的同时彻底筑牢了知识网底座。");
            }

            // 艾宾浩斯抗遗忘执行红利：计划中完成了抗遗忘任务
            bool completedSpacedTasks = activePlanForDiag?.Tasks?.Any(t => t.TaskType == StudyPlanTaskType.SpacedRepetition && t.IsCompleted) == true;
            if (completedSpacedTasks && !successExperiences.Contains(ProgressSuccessExperience.SpacedRepetitionDividend))
            {
                successExperiences.Add(ProgressSuccessExperience.SpacedRepetitionDividend);
                successSummaries.Add("⏳ **科学抗遗忘记忆红利**：高效完成了艾宾浩斯抗遗忘唤醒任务，在临界衰减点稳固知识结构，极大降低了后续旧知识失分率！");
            }

            if (user?.CurrentStreak >= 3)
            {
                successExperiences.Add(ProgressSuccessExperience.StreakDisciplineBonus);
                successSummaries.Add($"🔥 **连续打卡心流增益**：已保持连续 {user.CurrentStreak} 天坚持打卡，稳定的做题节律极大减少了应试心理波动与生疏感。");
            }

            if (speedImprovement >= 3.0 && recentAccuracy >= 75.0)
            {
                successExperiences.Add(ProgressSuccessExperience.OptimalSpeedAccuracyBalance);
                successSummaries.Add($"⚡ **速度与准度黄金平衡**：解题平均用时缩短 {speedImprovement} 秒且保持高准确率，说明核心题型已实现肌肉记忆般的高效识别。");
            }

            if (successExperiences.Count == 0 && hasImproved)
            {
                successExperiences.Add(ProgressSuccessExperience.SpacedRepetitionDividend);
                successSummaries.Add("🌱 **科学复习增益**：知识点掌握度平稳上升，循序渐进的系统练习正在沉淀为长期核心实力。");
            }

            result.SuccessExperiences = successExperiences;
            result.SuccessExperienceSummary = successSummaries.Count > 0
                ? string.Join("\n", successSummaries)
                : "尚未沉淀明显突破经验，坚持执行计划即可见证成长！";

            // 6. 反哺下一代计划的演进建议
            string breakthroughSummary = recentCategories.Count > 0
                ? string.Join("与", recentCategories.Take(2).Select(c => $"【{c.Category}】"))
                : "核心考点稳固与错题净化";

            result.NextEvolutionStrategy = hasImproved
                ? $"🚀 **下一代计划演进导向**：基于本周期在 {breakthroughSummary} 的优异战果，下一期学习计划将上述考点降频转为抗遗忘巡检，并将重心顺延推进至更深层综合变式与跨学科大题！"
                : $"🔄 **下一代计划演进导向**：下一期计划将自动启动纠偏重构：聚焦【{breakthroughSummary}】，适度降低任务难度梯度，插入针对性【前置基础回溯补漏】与【错题变式轻量过关】，帮助你卸下负荷、稳稳重回上升轨道！";

            // 7. 持久化记录
            var insightEntity = new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                AnalyzedAt = DateTime.Now,
                EvaluationStatus = status,
                AccuracyDelta = accuracyDelta,
                SpeedDeltaSeconds = speedImprovement,
                WeaknessOvercomeCount = weaknessOvercomeCount,
                PurifiedErrorsCount = purifiedRecentErrors,
                PotentialScore = result.PotentialScore,
                FailureReasonsCsv = string.Join(",", failureReasons.Select(r => (int)r)),
                RootCauseDiagnosis = result.RootCauseDiagnosis,
                CorrectivePrescription = result.CorrectivePrescription,
                SuccessExperiencesCsv = string.Join(",", successExperiences.Select(s => (int)s)),
                SuccessExperienceSummary = result.SuccessExperienceSummary,
                NextEvolutionStrategy = result.NextEvolutionStrategy,
                DominantPaceStyle = dominantPaceStyle,
                CognitivePaceInsight = cognitivePaceInsight,
                MomentumPraiseBadge = momentumPraiseBadge
            };

            ctx.EvolutionClosedLoopInsights.Add(insightEntity);
            await ctx.SaveChangesAsync();

            return result;
        }

        private static ClosedLoopDiagnosisResultDto MapToDto(EvolutionClosedLoopInsight entity)
        {
            var result = new ClosedLoopDiagnosisResultDto
            {
                UserId = entity.UserId,
                AnalyzedAt = entity.AnalyzedAt,
                EvaluationStatus = entity.EvaluationStatus,
                HasImproved = entity.HasImproved,
                AccuracyDelta = entity.AccuracyDelta,
                SpeedDeltaSeconds = entity.SpeedDeltaSeconds,
                WeaknessOvercomeCount = entity.WeaknessOvercomeCount,
                PurifiedErrorsCount = entity.PurifiedErrorsCount,
                PotentialScore = entity.PotentialScore,
                RootCauseDiagnosis = entity.RootCauseDiagnosis,
                CorrectivePrescription = entity.CorrectivePrescription,
                SuccessExperienceSummary = entity.SuccessExperienceSummary,
                NextEvolutionStrategy = entity.NextEvolutionStrategy,
                DominantPaceStyle = string.IsNullOrWhiteSpace(entity.DominantPaceStyle) ? "稳健精进型" : entity.DominantPaceStyle,
                CognitivePaceInsight = entity.CognitivePaceInsight ?? string.Empty,
                MomentumPraiseBadge = entity.MomentumPraiseBadge ?? string.Empty
            };

            switch (entity.EvaluationStatus)
            {
                case ProgressEvaluationStatus.Progressing:
                    result.StatusBadgeTitle = "🎉 显著飞跃";
                    result.StatusBadgeColor = "Success";
                    break;
                case ProgressEvaluationStatus.SteadilyImproving:
                    result.StatusBadgeTitle = "⚡ 稳步提升";
                    result.StatusBadgeColor = "Info";
                    break;
                case ProgressEvaluationStatus.Stagnant:
                    result.StatusBadgeTitle = "⏳ 遭遇瓶颈";
                    result.StatusBadgeColor = "Warning";
                    break;
                case ProgressEvaluationStatus.Regressing:
                default:
                    result.StatusBadgeTitle = "⚠️ 出现下滑";
                    result.StatusBadgeColor = "Error";
                    break;
            }

            if (!string.IsNullOrWhiteSpace(entity.FailureReasonsCsv))
            {
                var parts = entity.FailureReasonsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    if (int.TryParse(p, out int val) && Enum.IsDefined(typeof(ProgressFailureReason), val))
                    {
                        result.FailureReasons.Add((ProgressFailureReason)val);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(entity.SuccessExperiencesCsv))
            {
                var parts = entity.SuccessExperiencesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    if (int.TryParse(p, out int val) && Enum.IsDefined(typeof(ProgressSuccessExperience), val))
                    {
                        result.SuccessExperiences.Add((ProgressSuccessExperience)val);
                    }
                }
            }

            return result;
        }

        public async Task<ClosedLoopDiagnosisResultDto?> GetLatestClosedLoopInsightAsync(Guid userId, Guid? requestorUserId = null)
        {
            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty && requestorUserId.Value != userId)
            {
                if (!await IsAuthorizedToAccessStudentAsync(requestorUserId.Value, userId))
                {
                    return null;
                }
            }

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var entity = await ctx.EvolutionClosedLoopInsights
                .AsNoTracking()
                .Where(e => e.UserId == userId)
                .OrderByDescending(e => e.AnalyzedAt)
                .FirstOrDefaultAsync();

            return entity == null ? null : MapToDto(entity);
        }

        public async Task<List<ClosedLoopDiagnosisResultDto>> GetClosedLoopHistoryAsync(Guid userId, int take = 5, Guid? requestorUserId = null)
        {
            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty && requestorUserId.Value != userId)
            {
                if (!await IsAuthorizedToAccessStudentAsync(requestorUserId.Value, userId))
                {
                    return new List<ClosedLoopDiagnosisResultDto>();
                }
            }

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var entities = await ctx.EvolutionClosedLoopInsights
                .AsNoTracking()
                .Where(e => e.UserId == userId)
                .OrderByDescending(e => e.AnalyzedAt)
                .Take(Math.Max(1, take))
                .ToListAsync();

            return entities.Select(MapToDto).ToList();
        }

        public async Task<(bool Success, string Message)> SendParentSupervisionNudgeAsync(Guid parentUserId, Guid studentUserId, string customMessage)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            if (!await IsAuthorizedToAccessStudentAsync(parentUserId, studentUserId, ctx))
            {
                return (false, "您暂无权限向该学员发送督促或关怀");
            }

            var plan = await ctx.StudyPlans
                .Include(p => p.Tasks)
                .Where(p => p.UserId == studentUserId && p.Status == StudyPlanStatus.Active)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

            if (plan == null)
            {
                return (false, "学员当前暂无进行中的学习计划");
            }

            var parent = await ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == parentUserId);
            string senderName = parent?.Username ?? "家长";

            string cleanMsg = string.IsNullOrWhiteSpace(customMessage)
                ? "加油孩子，认真完成今天的计划，爸妈为你点赞！"
                : customMessage.Trim();

            plan.LatestSupervisionMessage = $"👨‍👩‍👦 【{senderName}寄语】{cleanMsg}";
            plan.LastSupervisedAt = DateTime.Now;
            plan.SupervisionNudgeCount++;
            plan.UpdatedAt = DateTime.Now;

            await ctx.SaveChangesAsync();
            return (true, "督促寄语已成功同步至学员的提分演进计划！");
        }

        public async Task<StudyPlanTask?> GetPlanTaskByIdAsync(Guid taskId, Guid? requestorUserId = null)
        {
            if (taskId == Guid.Empty) return null;

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var task = await ctx.StudyPlanTasks
                .Include(t => t.StudyPlan)
                .FirstOrDefaultAsync(t => t.Id == taskId);

            if (task == null) return null;

            if (requestorUserId.HasValue && requestorUserId.Value != Guid.Empty && task.StudyPlan != null)
            {
                if (task.StudyPlan.UserId != requestorUserId.Value)
                {
                    if (!await IsAuthorizedToAccessStudentAsync(requestorUserId.Value, task.StudyPlan.UserId, ctx))
                    {
                        return null; // 严格多租户与鉴权边界防护，杜绝水平越权访问
                    }
                }
            }

            return task;
        }
    }
}
