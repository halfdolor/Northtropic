using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;

namespace Northtropic.Services
{
    public enum HyperbolaOrientation
    {
        Horizontal, // (x-x0)^2 / a^2 - (y-y0)^2 / b^2 = 1 (焦点在 x 轴 / 水平轴)
        Vertical    // (y-y0)^2 / a^2 - (x-x0)^2 / b^2 = 1 (焦点在 y 轴 / 垂直轴)
    }

    public enum ParabolaOrientation
    {
        Horizontal, // (y-y0)^2 = 2p(x-x0) (对称轴平行于 x 轴)
        Vertical    // (x-x0)^2 = 2p(y-y0) (对称轴平行于 y 轴)
    }

    public partial class PracticeService : IPracticeService
    {
        private readonly AppDbContext _context;
        private readonly IDbContextFactory<AppDbContext>? _dbContextFactory;
        private readonly IGamificationService _gamificationService;
        private readonly IUserSessionService _userSessionService;
        private readonly IAiTutorService _aiTutorService;

        public PracticeService(
            AppDbContext context,
            IGamificationService gamificationService,
            IUserSessionService userSessionService,
            IAiTutorService aiTutorService,
            IDbContextFactory<AppDbContext>? dbContextFactory = null)
        {
            _context = context;
            _dbContextFactory = dbContextFactory;
            _gamificationService = gamificationService;
            _userSessionService = userSessionService;
            _aiTutorService = aiTutorService;
        }

        private ValueTask<AsyncDbScope> CreateDbScopeAsync()
        {
            return AsyncDbScope.CreateAsync(_dbContextFactory, _context);
        }

        public async Task<List<Question>> GetQuestionsAsync(string? category = null, int count = 10)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var currentUserId = _userSessionService.CurrentUserId;
            var query = ctx.Questions.AsNoTracking().AsQueryable();
            if (!string.IsNullOrEmpty(category) && category != "全部")
            {
                query = query.Where(q => q.Category == category || q.Subject == category);
            }
            if (currentUserId.HasValue)
            {
                query = query.Where(q => q.IsPublic || q.CreatedByUserId == currentUserId.Value);
            }
            else
            {
                query = query.Where(q => q.IsPublic);
            }
            return await query.OrderBy(r => EF.Functions.Random()).Take(count).ToListAsync();
        }

        public async Task<List<Question>> GetRandomQuestionsAsync(Guid userId, string grade, string subject, string? category = null, int count = 5, int? difficulty = null)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var query = ctx.Questions.AsNoTracking().AsQueryable();

            // 过滤匹配学科
            if (!string.IsNullOrWhiteSpace(subject) && subject != "通用学科")
            {
                query = query.Where(q => q.Subject == subject);
            }
            // 过滤匹配知识点
            if (!string.IsNullOrWhiteSpace(category) && category != "全部" && category != "全部知识点")
            {
                query = query.Where(q => q.Category == category);
            }
            // 过滤匹配难度
            if (difficulty.HasValue && difficulty.Value > 0)
            {
                query = query.Where(q => q.Difficulty == difficulty.Value);
            }

            // 规则：拉取全网公共库，或者属于该用户的私有库题目
            query = query.Where(q => q.IsPublic || q.CreatedByUserId == userId);

            var list = await query.OrderBy(r => EF.Functions.Random()).Take(count * 3).ToListAsync();
            var distinctList = list.DistinctBy(q => q.Stem.Trim()).Take(count).ToList();
            var shuffledList = distinctList.Select(q => Northtropic.Helpers.QuestionShuffleHelper.ShuffleQuestionOptions(q)).ToList();
            return shuffledList;
        }

        public async Task<List<Question>> GetAdaptiveQuestionsAsync(Guid userId, string grade, string subject, string? category = null, int count = 5, int? difficulty = null)
        {
            if (count <= 0) count = 5;

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            // 1. 分析该学生在该学科下的近期作答表现 (取近 20 次练习记录)
            var recentRecords = await ctx.PracticeRecords
                .AsNoTracking()
                .Include(r => r.Question)
                .Where(r => r.UserId == userId && (string.IsNullOrWhiteSpace(subject) || subject == "通用学科" || (r.Question != null && r.Question.Subject == subject)))
                .OrderByDescending(r => r.AnsweredAt)
                .Take(20)
                .ToListAsync();

            int baselineDifficulty = 3; // 默认为中等难度
            if (difficulty.HasValue && difficulty.Value > 0)
            {
                baselineDifficulty = difficulty.Value;
            }
            else if (recentRecords.Count >= 3)
            {
                double accuracy = (double)recentRecords.Count(r => r.IsCorrect) / recentRecords.Count;
                if (accuracy >= 0.8)
                {
                    baselineDifficulty = 4; // 学霸型：主推难度4，向难度5进阶
                }
                else if (accuracy <= 0.45)
                {
                    baselineDifficulty = 2; // 薄弱型：主推难度2，从难度1巩固
                }
                else
                {
                    baselineDifficulty = 3; // 稳步提升型：主推难度3
                }
            }

            // 2. 检查是否有相关知识点的历史未攻克错题优先需要巩固
            var unmasteredErrorQuestionIds = await ctx.ErrorItems
                .AsNoTracking()
                .Where(e => e.UserId == userId && !e.IsMastered)
                .Select(e => e.QuestionId)
                .ToListAsync();

            // 3. 构造候选试题池
            var baseQuery = ctx.Questions.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(subject) && subject != "通用学科")
            {
                baseQuery = baseQuery.Where(q => q.Subject == subject);
            }
            if (!string.IsNullOrWhiteSpace(category) && category != "全部" && category != "全部知识点")
            {
                baseQuery = baseQuery.Where(q => q.Category == category);
            }
            if (difficulty.HasValue && difficulty.Value > 0)
            {
                baseQuery = baseQuery.Where(q => q.Difficulty == difficulty.Value);
            }
            baseQuery = baseQuery.Where(q => q.IsPublic || q.CreatedByUserId == userId);

            var candidatePool = await baseQuery.ToListAsync();
            if (candidatePool.Count == 0)
            {
                return await GetRandomQuestionsAsync(userId, grade, subject, category, count, difficulty);
            }

            // 4. 按最近发展区 (ZPD) 梯度智能分发配比：
            // - 巩固题 (Difficulty = baseline - 1, 最低1): 占 20%
            // - 核心对标题 (Difficulty = baseline): 占 60%
            // - 进阶挑战题 (Difficulty = baseline + 1, 最高5): 占 20%
            int warmupDifficulty = Math.Max(1, baselineDifficulty - 1);
            int coreDifficulty = baselineDifficulty;
            int challengeDifficulty = Math.Min(5, baselineDifficulty + 1);

            var selectedQuestions = new List<Question>();
            var rnd = new Random();

            // 优先检查是否有对应考点的错题待攻克
            if (unmasteredErrorQuestionIds.Count > 0)
            {
                var errorMatch = candidatePool.FirstOrDefault(q => unmasteredErrorQuestionIds.Contains(q.Id));
                if (errorMatch != null)
                {
                    selectedQuestions.Add(errorMatch);
                }
            }

            // 补充巩固题
            var warmupPool = candidatePool.Where(q => q.Difficulty <= warmupDifficulty && !selectedQuestions.Any(s => s.Id == q.Id)).OrderBy(_ => rnd.Next()).ToList();
            if (warmupPool.Count > 0 && selectedQuestions.Count < count)
            {
                selectedQuestions.Add(warmupPool[0]);
            }

            // 补充核心对标题
            int neededCore = Math.Max(1, count - selectedQuestions.Count - 1);
            var corePool = candidatePool.Where(q => q.Difficulty == coreDifficulty && !selectedQuestions.Any(s => s.Id == q.Id)).OrderBy(_ => rnd.Next()).Take(neededCore).ToList();
            selectedQuestions.AddRange(corePool);

            // 补充进阶挑战题
            var challengePool = candidatePool.Where(q => q.Difficulty >= challengeDifficulty && !selectedQuestions.Any(s => s.Id == q.Id)).OrderBy(_ => rnd.Next()).ToList();
            if (challengePool.Count > 0 && selectedQuestions.Count < count)
            {
                selectedQuestions.Add(challengePool[0]);
            }

            // 若依然不足设定题数，从剩余候选池随机补齐
            if (selectedQuestions.Count < count)
            {
                var remaining = candidatePool.Where(q => !selectedQuestions.Any(s => s.Id == q.Id)).OrderBy(_ => rnd.Next()).Take(count - selectedQuestions.Count).ToList();
                selectedQuestions.AddRange(remaining);
            }

            // 保证题目不重复，且选项顺序进行安全打乱
            var finalQuestions = selectedQuestions
                .DistinctBy(q => q.Stem.Trim())
                .Take(count)
                .Select(q => Northtropic.Helpers.QuestionShuffleHelper.ShuffleQuestionOptions(q))
                .ToList();

            if (finalQuestions.Count < count)
            {
                var existingIds = finalQuestions.Select(f => f.Id).ToList();

                // 架构师优化：优先从同学科（Subject == subject）补充试题，避免出现跨学科出题违和感
                if (!string.IsNullOrWhiteSpace(subject) && subject != "全部分科" && subject != "通用学科")
                {
                    var sameSubjectQuery = ctx.Questions
                        .AsNoTracking()
                        .Where(q => q.IsPublic && q.Subject == subject && !existingIds.Contains(q.Id));
                    if (difficulty.HasValue && difficulty.Value > 0)
                    {
                        sameSubjectQuery = sameSubjectQuery.Where(q => q.Difficulty == difficulty.Value);
                    }

                    var sameSubjectFallback = await sameSubjectQuery
                        .OrderBy(q => q.Difficulty)
                        .Take(count - finalQuestions.Count)
                        .ToListAsync();

                    foreach (var fq in sameSubjectFallback)
                    {
                        finalQuestions.Add(Northtropic.Helpers.QuestionShuffleHelper.ShuffleQuestionOptions(fq));
                        existingIds.Add(fq.Id);
                    }
                }

                // 核心安全隔离：仅在未限定具体学科时才允许从全网公共库跨学科补充！若限定了具体学科（如化学），严禁跨学科填充其他学科（如语文）题目！
                if (finalQuestions.Count < count && (string.IsNullOrWhiteSpace(subject) || subject == "全部分科" || subject == "通用学科"))
                {
                    var fallbackQuestions = await ctx.Questions
                        .AsNoTracking()
                        .Where(q => q.IsPublic && !existingIds.Contains(q.Id))
                        .OrderBy(q => q.Difficulty)
                        .Take(count - finalQuestions.Count)
                        .ToListAsync();

                    foreach (var fq in fallbackQuestions)
                    {
                        finalQuestions.Add(Northtropic.Helpers.QuestionShuffleHelper.ShuffleQuestionOptions(fq));
                    }
                }

                if (finalQuestions.Count == 0 && (string.IsNullOrWhiteSpace(subject) || subject == "全部分科" || subject == "通用学科"))
                {
                    finalQuestions = (await GetDemoQuestionsAsync(count)).Select(q => Northtropic.Helpers.QuestionShuffleHelper.ShuffleQuestionOptions(q)).ToList();
                }
            }

            return finalQuestions;
        }

        public async Task<List<Question>> GetDemoQuestionsAsync(int count = 5)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var demoQuestions = await ctx.Questions
                .AsNoTracking()
                .Where(q => q.IsPublic)
                .OrderBy(q => q.Difficulty)
                .Take(count)
                .ToListAsync();

            if (demoQuestions.Count == 0)
            {
                demoQuestions = new List<Question>
                {
                    new Question
                    {
                        Id = Guid.NewGuid(),
                        Subject = "数学",
                        Category = "勾股定理与几何计算",
                        GradeTarget = "初中二年级",
                        Type = QuestionType.SingleChoice,
                        Difficulty = 2,
                        Stem = "在直角三角形 ABC 中，∠C = 90°，两直角边长分别为 a = 3，b = 4。求斜边 c 的长是多少？",
                        OptionsJson = "[\"A. 5\", \"B. 6\", \"C. 7\", \"D. 8\"]",
                        CorrectAnswer = "A",
                        StandardAnalysis = "根据勾股定理公式 $c = \\sqrt{a^2 + b^2} = \\sqrt{3^2 + 4^2} = \\sqrt{9 + 16} = 5$。",
                        BaseExpReward = 15,
                        IsPublic = true
                    },
                    new Question
                    {
                        Id = Guid.NewGuid(),
                        Subject = "物理",
                        Category = "欧姆定律与电路分析",
                        GradeTarget = "初中三年级",
                        Type = QuestionType.SingleChoice,
                        Difficulty = 3,
                        Stem = "已知某定值电阻的阻值为 10 Ω，当在其两端加上 5 V 的恒定电压时，通过该电阻的电流大小为多少？",
                        OptionsJson = "[\"A. 0.2 A\", \"B. 0.5 A\", \"C. 2 A\", \"D. 50 A\"]",
                        CorrectAnswer = "B",
                        StandardAnalysis = "根据欧姆定律基本公式 $I = \\frac{U}{R} = \\frac{5\\text{V}}{10\\,\\Omega} = 0.5\\text{ A}$。",
                        BaseExpReward = 20,
                        IsPublic = true
                    },
                    new Question
                    {
                        Id = Guid.NewGuid(),
                        Subject = "化学",
                        Category = "质量守恒定律与化学方程式",
                        GradeTarget = "初中三年级",
                        Type = QuestionType.SingleChoice,
                        Difficulty = 2,
                        Stem = "根据质量守恒定律，化学反应前后肯定没有发生改变的是：",
                        OptionsJson = "[\"A. 分子的种类\", \"B. 分子的总数目\", \"C. 原子的种类和数目\", \"D. 物质的状态\"]",
                        CorrectAnswer = "C",
                        StandardAnalysis = "化学反应的实质是分子破裂成原子，原子重新组合成新的分子。因此在反应前后原子的种类、数目、质量均守恒不变。",
                        BaseExpReward = 15,
                        IsPublic = true
                    }
                };
            }

            return demoQuestions.Select(q => Northtropic.Helpers.QuestionShuffleHelper.ShuffleQuestionOptions(q)).ToList();
        }

        private static List<string>? _cachedCategories;
        private static DateTime _categoryCacheTime = DateTime.MinValue;
        private static readonly SemaphoreSlim _categoryCacheLock = new SemaphoreSlim(1, 1);
        private static readonly TimeSpan _categoryCacheTtl = TimeSpan.FromMinutes(5);
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime CachedAt, List<string> Categories)> _subjectCategoriesCache = new();

        // 架构遥测：分类考点缓存吞吐与命中率统计
        private static long _categoryCacheHitCount = 0;
        private static long _categoryCacheMissCount = 0;

        public static long CategoryCacheHitCount => Interlocked.Read(ref _categoryCacheHitCount);
        public static long CategoryCacheMissCount => Interlocked.Read(ref _categoryCacheMissCount);
        public static double CategoryCacheHitRatio
        {
            get
            {
                long hits = CategoryCacheHitCount;
                long misses = CategoryCacheMissCount;
                long total = hits + misses;
                return total > 0 ? Math.Round((double)hits / total * 100.0, 1) : 100.0;
            }
        }

        public static void ResetCategoryCacheTelemetry()
        {
            Interlocked.Exchange(ref _categoryCacheHitCount, 0);
            Interlocked.Exchange(ref _categoryCacheMissCount, 0);
        }

        public static void InvalidateCategoryCache()
        {
            _categoryCacheLock.Wait();
            try
            {
                _cachedCategories = null;
                _categoryCacheTime = DateTime.MinValue;
                _subjectCategoriesCache.Clear();
            }
            finally
            {
                _categoryCacheLock.Release();
            }
        }

        public async Task<List<string>> GetCategoriesAsync(bool forceRefresh = false)
        {
            var fastSnapshot = _cachedCategories;
            if (!forceRefresh && fastSnapshot != null && (DateTime.UtcNow - _categoryCacheTime) < _categoryCacheTtl)
            {
                Interlocked.Increment(ref _categoryCacheHitCount);
                return new List<string>(fastSnapshot);
            }

            await _categoryCacheLock.WaitAsync();
            try
            {
                var lockSnapshot = _cachedCategories;
                if (!forceRefresh && lockSnapshot != null && (DateTime.UtcNow - _categoryCacheTime) < _categoryCacheTtl)
                {
                    Interlocked.Increment(ref _categoryCacheHitCount);
                    return new List<string>(lockSnapshot);
                }

                Interlocked.Increment(ref _categoryCacheMissCount);
                await using var dbScope = await CreateDbScopeAsync();
                var ctx = dbScope.Context;
                var categories = await ctx.Questions.AsNoTracking()
                    .Where(q => !string.IsNullOrEmpty(q.Category))
                    .Select(q => q.Category)
                    .Distinct()
                    .OrderBy(c => c)
                    .ToListAsync();

                categories.Insert(0, "全部");
                _cachedCategories = categories;
                _categoryCacheTime = DateTime.UtcNow;
                return new List<string>(categories);
            }
            finally
            {
                _categoryCacheLock.Release();
            }
        }

        public async Task<List<string>> GetCategoriesBySubjectAsync(string? subject)
        {
            if (string.IsNullOrWhiteSpace(subject) || subject == "全部" || subject == "全部学科")
            {
                return await GetCategoriesAsync();
            }

            var trimmedSubject = subject.Trim();
            if (_subjectCategoriesCache.TryGetValue(trimmedSubject, out var cachedEntry) && (DateTime.UtcNow - cachedEntry.CachedAt) < _categoryCacheTtl)
            {
                Interlocked.Increment(ref _categoryCacheHitCount);
                return new List<string>(cachedEntry.Categories);
            }

            Interlocked.Increment(ref _categoryCacheMissCount);
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            var cats = await ctx.Questions.AsNoTracking()
                .Where(q => q.Subject == trimmedSubject && !string.IsNullOrEmpty(q.Category))
                .Select(q => q.Category)
                .Distinct()
                .OrderBy(c => c)
                .ToListAsync();

            if (cats.Count == 0)
            {
                // 知识图谱自适应兜底：从 GradeSubjectProvider 获取学科内置考点模块
                var defaultCats = GradeSubjectProvider.GetCategoriesBySubject(trimmedSubject);
                if (defaultCats != null && defaultCats.Count > 0)
                {
                    cats = defaultCats.Where(c => c != "全部").Distinct().OrderBy(c => c).ToList();
                }
            }

            cats.Insert(0, "全部");
            _subjectCategoriesCache[trimmedSubject] = (DateTime.UtcNow, cats);
            return new List<string>(cats);
        }

        public async Task<AnswerCheckResult> SubmitAnswerAsync(Question activeQuestion, string userAnswer, int timeTakenSeconds, int currentCombo, Guid? targetUserId = null, CancellationToken cancellationToken = default, Guid? planTaskId = null)
        {
            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            // 架构保障：引入事务保障单题提交的全链路 ACID 原子性
            // 题库持久化、经验金币结算、答题流水与错题艾宾浩斯状态推进属于不可分割的原子操作
            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
            if (ctx.Database.IsRelational() && ctx.Database.CurrentTransaction == null)
            {
                transaction = await ctx.Database.BeginTransactionAsync(cancellationToken);
            }

            try
            {
                var result = await SubmitAnswerInternalAsync(ctx, activeQuestion, userAnswer, timeTakenSeconds, currentCombo, targetUserId, cancellationToken, planTaskId);
                if (transaction != null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }
                return result;
            }
            catch
            {
                if (transaction != null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }
                throw;
            }
            finally
            {
                if (transaction != null)
                {
                    await transaction.DisposeAsync();
                }
            }
        }

        public async Task<WholePaperSubmissionResult> SubmitBatchPaperAsync(
            List<(Question Question, string UserAnswer, int TimeTakenSeconds)> submissions,
            int initialCombo,
            Guid? targetUserId = null,
            CancellationToken cancellationToken = default,
            Guid? planTaskId = null)
        {
            var wholePaperResult = new WholePaperSubmissionResult();
            if (submissions == null || submissions.Count == 0)
            {
                return wholePaperResult;
            }

            wholePaperResult.TotalQuestions = submissions.Count;

            await using var dbScope = await CreateDbScopeAsync();
            var ctx = dbScope.Context;

            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
            if (ctx.Database.IsRelational() && ctx.Database.CurrentTransaction == null)
            {
                transaction = await ctx.Database.BeginTransactionAsync(cancellationToken);
            }

            try
            {
                int currentCombo = initialCombo;
                int maxCombo = initialCombo;
                int correctCount = 0;
                int totalExp = 0;
                int totalCoins = 0;
                int agileCount = 0;
                int steadyCount = 0;
                int carelessCount = 0;
                int strugglingCount = 0;
                long totalTimeSeconds = 0;
                var feedbacks = new List<string>();

                for (int i = 0; i < submissions.Count; i++)
                {
                    var item = submissions[i];
                    int questionTime = item.TimeTakenSeconds > 0 ? item.TimeTakenSeconds : 15;
                    totalTimeSeconds += questionTime;

                    var itemResult = await SubmitAnswerInternalAsync(
                        ctx,
                        item.Question,
                        item.UserAnswer,
                        questionTime,
                        currentCombo,
                        targetUserId,
                        cancellationToken,
                        planTaskId);

                    int questionNumber = i + 1;
                    wholePaperResult.ItemResults[questionNumber] = itemResult;

                    if (itemResult.IsCorrect)
                    {
                        correctCount++;
                    }

                    currentCombo = itemResult.Reward.CurrentCombo;
                    if (currentCombo > maxCombo)
                    {
                        maxCombo = currentCombo;
                    }

                    totalExp += itemResult.Reward.EarnedExp;
                    totalCoins += itemResult.Reward.EarnedCoins;

                    switch (itemResult.CognitiveClassification)
                    {
                        case "AgileMastery":
                            agileCount++;
                            break;
                        case "SteadyMastery":
                            steadyCount++;
                            break;
                        case "Careless":
                            carelessCount++;
                            break;
                        case "Struggling":
                            strugglingCount++;
                            break;
                    }

                    if (!string.IsNullOrWhiteSpace(itemResult.StudyPlanProgressFeedback))
                    {
                        feedbacks.Add(itemResult.StudyPlanProgressFeedback);
                    }
                }

                if (transaction != null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                wholePaperResult.CorrectCount = correctCount;
                wholePaperResult.TotalEarnedExp = totalExp;
                wholePaperResult.TotalEarnedCoins = totalCoins;
                wholePaperResult.MaxComboAchieved = maxCombo;
                wholePaperResult.AgileMasteryCount = agileCount;
                wholePaperResult.SteadyMasteryCount = steadyCount;
                wholePaperResult.CarelessCount = carelessCount;
                wholePaperResult.StrugglingCount = strugglingCount;
                wholePaperResult.AverageTimePerQuestionSeconds = submissions.Count > 0 ? Math.Round((double)totalTimeSeconds / submissions.Count, 1) : 0;

                if (carelessCount > 0 && carelessCount >= Math.Max(1, submissions.Count / 3))
                {
                    wholePaperResult.CognitivePaceAdvice = "⚠️ 作答节奏过快存在急躁粗心！建议审题时圈出关键词，复查后再提交。";
                }
                else if (strugglingCount > 0 && strugglingCount >= Math.Max(1, submissions.Count / 3))
                {
                    wholePaperResult.CognitivePaceAdvice = "🧩 攻坚难点较多！建议结合错题解析与AI导师深度复盘概念盲区。";
                }
                else if (agileCount >= (submissions.Count + 1) / 2)
                {
                    wholePaperResult.CognitivePaceAdvice = "⚡ 思维敏捷且基础扎实！可适当挑战更高难度或进行综合模考冲关！";
                }
                else
                {
                    wholePaperResult.CognitivePaceAdvice = "🧘 节奏稳健从容，请保持良好的推导与答题习惯！";
                }

                if (feedbacks.Count > 0)
                {
                    wholePaperResult.StudyPlanProgressFeedback = string.Join(" | ", feedbacks.Distinct());
                }

                return wholePaperResult;
            }
            catch
            {
                if (transaction != null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }
                throw;
            }
            finally
            {
                if (transaction != null)
                {
                    await transaction.DisposeAsync();
                }
            }
        }

        private async Task<AnswerCheckResult> SubmitAnswerInternalAsync(AppDbContext ctx, Question activeQuestion, string userAnswer, int timeTakenSeconds, int currentCombo, Guid? targetUserId = null, CancellationToken cancellationToken = default, Guid? planTaskId = null)
        {
            if (activeQuestion == null)
            {
                return new AnswerCheckResult
                {
                    IsCorrect = false,
                    UserAnswer = userAnswer ?? string.Empty,
                    StandardAnswer = string.Empty,
                    Analysis = "试题数据异常或为空",
                    Reward = new RewardResult
                    {
                        CurrentCombo = 0,
                        EarnedExp = 0,
                        EarnedCoins = 0
                    },
                    TimeTakenSeconds = timeTakenSeconds
                };
            }

            var questionId = activeQuestion.Id;
            var trackedLocal = ctx.Questions.Local.FirstOrDefault(q => q.Id == questionId);
            var question = trackedLocal ?? await ctx.Questions.FirstOrDefaultAsync(q => q.Id == questionId, cancellationToken);
            
            // 如果是一道 AI 动态生成的非数据库存量题目，先持久化保存入库（防止 ChangeTracker 冲突）
            if (question == null)
            {
                var existingEntry = ctx.ChangeTracker.Entries<Question>().FirstOrDefault(e => e.Entity.Id == questionId);
                if (existingEntry != null)
                {
                    question = existingEntry.Entity;
                }
                else
                {
                    question = activeQuestion;
                    ctx.Questions.Add(question);
                    await ctx.SaveChangesAsync(cancellationToken);
                }
            }

            SubjectiveGradingResult? subjectiveGrading = null;
            // 修复关键缺陷：判卷必须基于当前活跃展示给用户的题目 activeQuestion (包含打乱后的选项与重映射的答案)
            bool isCorrect = CheckAnswerCorrectness(activeQuestion, userAnswer);

            // 若为主观大题 (简答题、问答综合大题) 或复杂填空题，调用 AI 进行深度打分批改 (但若是判断题且用户给出了确定相反的判断，绝不误判放行)
            bool isBinaryJudgement = TryNormalizeJudgement(activeQuestion.CorrectAnswer ?? "", out _) || TryNormalizeJudgement(userAnswer, out _);
            if (activeQuestion.Type == QuestionType.ShortAnswer || activeQuestion.Type == QuestionType.EssayAnalysis || (activeQuestion.Type == QuestionType.FillInBlank && !isCorrect && !isBinaryJudgement))
            {
                subjectiveGrading = await _aiTutorService.GradeSubjectiveAnswerAsync(activeQuestion, userAnswer);
                isCorrect = subjectiveGrading.IsPassed;
            }

            var currentUserId = targetUserId ?? _userSessionService.CurrentUserId ?? (ctx.Database.CurrentTransaction != null ? Guid.Empty : (await _userSessionService.GetActiveUserAsync())?.Id) ?? Guid.Empty;

            // 1. 结算动态金币与经验奖励/惩罚
            bool isHistoryWrong = currentUserId != Guid.Empty && (
                ctx.ErrorItems.Local.Any(e => e.UserId == currentUserId && e.QuestionId == questionId && !e.IsMastered) ||
                await ctx.ErrorItems.AnyAsync(e => e.UserId == currentUserId && e.QuestionId == questionId && !e.IsMastered, cancellationToken));
            var rewardResult = await _gamificationService.ProcessAnswerRewardAsync(isCorrect, activeQuestion.BaseExpReward, currentCombo, activeQuestion.Difficulty, timeTakenSeconds, isHistoryWrong, currentUserId, ctx);

            string? planFeedback = null;

            // 2. 若为有效登录用户，持久化保存答题记录与错题本；若为未鉴权访客（currentUserId == Guid.Empty），仅返回判分与模拟奖励，杜绝写入孤儿记录与数据库污染
            if (currentUserId != Guid.Empty)
            {
                var record = new PracticeRecord
                {
                    UserId = currentUserId,
                    QuestionId = questionId,
                    UserAnswer = userAnswer,
                    IsCorrect = isCorrect,
                    TimeTakenSeconds = timeTakenSeconds,
                    ComboAtAnswer = currentCombo,
                    EarnedExp = rewardResult.EarnedExp,
                    EarnedCoins = rewardResult.EarnedCoins
                };
                ctx.PracticeRecords.Add(record);

                // 3. 错题净化副本 (ErrorItem) 双向联动与艾宾浩斯强化
                if (!isCorrect)
                {
                    // 只有全新的 AI 实时生成题目 (非公共库且未绑定归属) 答错时，才纳入该学员的个人专属私有题库，避免从现有题库抽到的题目重复归集
                    if (question.CreatedByUserId == null && !question.IsPublic)
                    {
                        question.CreatedByUserId = currentUserId;
                    }

                    var existingError = ctx.ErrorItems.Local.FirstOrDefault(e => e.UserId == currentUserId && e.QuestionId == questionId)
                        ?? await ctx.ErrorItems.FirstOrDefaultAsync(e => e.UserId == currentUserId && e.QuestionId == questionId, cancellationToken);
                    if (existingError == null)
                    {
                        ctx.ErrorItems.Add(new ErrorItem
                        {
                            UserId = currentUserId,
                            QuestionId = questionId,
                            UserWrongAnswer = userAnswer,
                            ErrorReasonCategory = "概念模糊", // 默认假定分类，改错时可重置
                            IsMastered = false,
                            CreatedAt = DateTime.Now
                        });
                    }
                    else
                    {
                        existingError.UserWrongAnswer = userAnswer;
                        existingError.IsMastered = false; // 再次答错则取消消灭状态
                        existingError.LastRevisedAt = DateTime.Now;
                        if (existingError.RevisionCount > 0)
                        {
                            existingError.RevisionCount--;
                        }
                    }
                }
                else if (isHistoryWrong)
                {
                    // 核心联动：若答对历史未掌握错题，自动同步艾宾浩斯复练记忆曲线与掌握度
                    var existingError = ctx.ErrorItems.Local.FirstOrDefault(e => e.UserId == currentUserId && e.QuestionId == questionId && !e.IsMastered)
                        ?? await ctx.ErrorItems.FirstOrDefaultAsync(e => e.UserId == currentUserId && e.QuestionId == questionId && !e.IsMastered, cancellationToken);
                    if (existingError != null)
                    {
                        existingError.LastRevisedAt = DateTime.Now;
                        existingError.RevisionCount++;
                        if (existingError.RevisionCount >= 3)
                        {
                            existingError.IsMastered = true;
                            planFeedback = "🎉 绝杀突破！该题已连续 3 次复练答对，成功达成【已净化】！错题本消灭总数 +1！";
                            var user = ctx.Users.Local.FirstOrDefault(u => u.Id == currentUserId)
                                ?? await ctx.Users.FirstOrDefaultAsync(u => u.Id == currentUserId, cancellationToken);
                            if (user != null)
                            {
                                user.ResolvedErrorsCount++;
                                if (user.ResolvedErrorsCount >= 5)
                                {
                                    await _gamificationService.UnlockAchievementAsync("ERROR_KILLER_5", currentUserId, ctx);
                                }
                            }
                        }
                    }
                }

                // 4. 智能学习计划任务同步推进与自适应闭环联动
                try
                {
                    StudyPlan? activePlan = null;
                    if (planTaskId.HasValue && planTaskId.Value != Guid.Empty)
                    {
                        activePlan = ctx.StudyPlans.Local.FirstOrDefault(p => p.UserId == currentUserId && p.Tasks != null && p.Tasks.Any(t => t.Id == planTaskId.Value))
                            ?? await ctx.StudyPlans
                                .Include(p => p.Tasks)
                                .Where(p => p.UserId == currentUserId && p.Tasks.Any(t => t.Id == planTaskId.Value))
                                .OrderByDescending(p => p.CreatedAt)
                                .FirstOrDefaultAsync(cancellationToken);
                    }

                    if (activePlan == null)
                    {
                        activePlan = ctx.StudyPlans.Local.FirstOrDefault(p => p.UserId == currentUserId && p.Status == StudyPlanStatus.Active)
                            ?? await ctx.StudyPlans
                                .Include(p => p.Tasks)
                                .Where(p => p.UserId == currentUserId && p.Status == StudyPlanStatus.Active)
                                .OrderByDescending(p => p.CreatedAt)
                                .FirstOrDefaultAsync(cancellationToken);
                    }

                    if (activePlan != null)
                    {
                        if (activePlan.Tasks == null || activePlan.Tasks.Count == 0 || !ctx.Entry(activePlan).Collection(p => p.Tasks).IsLoaded)
                        {
                            await ctx.Entry(activePlan).Collection(p => p.Tasks).LoadAsync(cancellationToken);
                        }

                        if (activePlan.Tasks != null && activePlan.Tasks.Count > 0)
                        {
                            StudyPlanTask? targetTask = null;
                            bool isReinforcementMode = false;
                            if (planTaskId.HasValue && planTaskId.Value != Guid.Empty)
                            {
                                var specificTask = activePlan.Tasks.FirstOrDefault(t => t.Id == planTaskId.Value);
                                if (specificTask != null)
                                {
                                    if (StudyPlanService.IsCrossSubjectTask(specificTask) || string.IsNullOrWhiteSpace(activeQuestion.Subject) || PrerequisiteKnowledgeGraph.MatchSubject(specificTask.Subject, activeQuestion.Subject))
                                    {
                                        targetTask = specificTask;
                                        if (targetTask.IsCompleted)
                                        {
                                            isReinforcementMode = true;
                                        }
                                    }
                                }
                            }

                            if (targetTask == null && (!planTaskId.HasValue || planTaskId.Value == Guid.Empty))
                            {
                                targetTask = activePlan.Tasks
                                    .FirstOrDefault(t => !t.IsCompleted && string.Equals(t.Subject, activeQuestion.Subject, StringComparison.OrdinalIgnoreCase) && string.Equals(t.Category, activeQuestion.Category, StringComparison.OrdinalIgnoreCase))
                                    ?? activePlan.Tasks
                                        .FirstOrDefault(t => !t.IsCompleted && 
                                            PrerequisiteKnowledgeGraph.MatchSubject(t.Subject, activeQuestion.Subject) && 
                                            PrerequisiteKnowledgeGraph.MatchCategory(t.Category, activeQuestion.Category))
                                    ?? activePlan.Tasks
                                        .FirstOrDefault(t => !t.IsCompleted && 
                                            PrerequisiteKnowledgeGraph.MatchSubject(t.Subject, activeQuestion.Subject) && 
                                            (t.Category == "全部分类" || t.Category == "全真综合" || t.Category == "综合" || string.IsNullOrWhiteSpace(t.Category) || t.TaskType == StudyPlanTaskType.ComprehensiveSprint))
                                    ?? activePlan.Tasks.FirstOrDefault(t => !t.IsCompleted && StudyPlanService.IsCrossSubjectTask(t) &&
                                        (t.Category == "全部分类" || t.Category == "全真综合" || t.Category == "综合" || string.IsNullOrWhiteSpace(t.Category) || t.TaskType == StudyPlanTaskType.ComprehensiveSprint));
                            }

                            if (targetTask == null)
                            {
                                if (activePlan.Tasks != null && activePlan.Tasks.Count > 0 && activePlan.Tasks.All(t => t.IsCompleted) && activePlan.Status == StudyPlanStatus.Active)
                                {
                                    activePlan.Status = StudyPlanStatus.Completed;
                                    activePlan.CompletedDate = DateTime.Now;
                                    activePlan.UpdatedAt = DateTime.Now;
                                    string taskMsg = "🏆 太棒了！你已圆满达成当前提分学习计划全部任务指标！建议返回首页进入【持续迭代闭环复盘】沉淀经验并开启下一代计划！";
                                    planFeedback = string.IsNullOrEmpty(planFeedback) ? taskMsg : $"{planFeedback} | {taskMsg}";
                                }
                            }
                            else
                            {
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
                                activePlan.UpdatedAt = DateTime.Now;

                                if (activePlan.Tasks.All(t => t.IsCompleted) && activePlan.Status == StudyPlanStatus.Active)
                                {
                                    activePlan.Status = StudyPlanStatus.Completed;
                                    activePlan.CompletedDate = DateTime.Now;
                                    string taskMsg = isReinforcementMode
                                        ? $"🎯 【复习巩固强化】考点【{targetTask.Title}】已完成强化练习 (累计 {targetTask.CompletedCount} 题，当前正确率 {currentAcc:F1}%)！"
                                        : $"🎉 恭喜达成计划任务【{targetTask.Title}】！🏆 太棒了！你已圆满达成当前提分学习计划全部任务指标！建议返回首页进入【持续迭代闭环复盘】沉淀经验并开启下一代计划！";
                                    planFeedback = string.IsNullOrEmpty(planFeedback) ? taskMsg : $"{planFeedback} | {taskMsg}";
                                }
                                else
                                {
                                    string taskMsg;
                                    if (isReinforcementMode)
                                    {
                                        taskMsg = $"🎯 【复习巩固强化】考点【{targetTask.Title}】已完成强化练习 (累计 {targetTask.CompletedCount} 题，当前正确率 {currentAcc:F1}%)！";
                                    }
                                    else if (targetTask.IsCompleted)
                                    {
                                        taskMsg = $"🎉 恭喜达成学习计划任务【{targetTask.Title}】(完成 {targetTask.CompletedCount}/{targetTask.TargetCount} 题，达标正确率 {currentAcc:F1}%)！";
                                    }
                                    else if (targetTask.CompletedCount >= targetTask.TargetCount)
                                    {
                                        taskMsg = $"🎯 任务题量已满 ({targetTask.CompletedCount}/{targetTask.TargetCount} 题)，当前正确率 {currentAcc:F1}% 暂未达到 {targetTask.TargetAccuracy:F0}%，继续答对冲刺达标！";
                                    }
                                    else
                                    {
                                        taskMsg = $"🎯 学习计划推进：【{targetTask.Title}】已完成 {targetTask.CompletedCount}/{targetTask.TargetCount} 题 (正确率 {currentAcc:F1}%，目标 {targetTask.TargetAccuracy:F0}%)！";
                                    }
                                    planFeedback = string.IsNullOrEmpty(planFeedback) ? taskMsg : $"{planFeedback} | {taskMsg}";
                                }
                            }
                        }
                    }
                }
                catch { }

                await ctx.SaveChangesAsync(cancellationToken);
            }

            bool isEquivalentMatch = isCorrect && !string.Equals((userAnswer ?? "").Trim(), (activeQuestion.CorrectAnswer ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
            string? matchReason = isEquivalentMatch ? GenerateEquivalentMatchReason(activeQuestion, userAnswer ?? string.Empty) : null;

            string cognitiveClass = isCorrect 
                ? (timeTakenSeconds <= 12 ? "AgileMastery" : "SteadyMastery") 
                : (timeTakenSeconds <= 12 ? "Careless" : "Struggling");
            string cognitiveBadge = cognitiveClass switch
            {
                "AgileMastery" => "⚡ 敏捷秒杀",
                "SteadyMastery" => "🧘 稳健深思",
                "Careless" => "⚠️ 急躁粗心",
                "Struggling" => "🧩 攻坚盲区",
                _ => "⚡ 答题完成"
            };

            return new AnswerCheckResult
            {
                IsCorrect = isCorrect,
                UserAnswer = userAnswer ?? string.Empty,
                StandardAnswer = activeQuestion.CorrectAnswer ?? string.Empty,
                Analysis = !string.IsNullOrWhiteSpace(activeQuestion.StandardAnalysis) ? activeQuestion.StandardAnalysis : (question.StandardAnalysis ?? string.Empty),
                Reward = rewardResult,
                SubjectiveGrading = subjectiveGrading,
                IsEquivalentMatch = isEquivalentMatch,
                EquivalentMatchReason = matchReason,
                CognitiveClassification = cognitiveClass,
                CognitiveBadgeText = cognitiveBadge,
                StudyPlanProgressFeedback = planFeedback,
                TimeTakenSeconds = timeTakenSeconds
            };
        }
    }
}
