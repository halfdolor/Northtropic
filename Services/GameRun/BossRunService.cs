using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;
using Northtropic.Models.GameRun;

namespace Northtropic.Services.GameRun
{
    /// <summary>
    /// 抽象科幻 Boss 意象映射：按学科映射到统一美术 IP 中的 Boss 立绘。
    /// </summary>
    public static class BossThemeCatalog
    {
        public const string NavigatorPathPrefix = "/assets/ip/navigators/vega_";

        public static (string Code, string Name, string Image) Resolve(string? subject)
        {
            string s = subject ?? string.Empty;
            if (s.Contains("数学")) return ("math_singularity", "星轨双曲核心", "/assets/ip/bosses/math_singularity.jpg");
            if (s.Contains("物理")) return ("physics_flux", "楞次磁暴矩阵", "/assets/ip/bosses/physics_flux.jpg");
            if (s.Contains("化学")) return ("chem_reactor", "双极电势反应堆", "/assets/ip/bosses/chem_reactor.jpg");
            return ("general_rift", "曜石裂隙棱镜", "/assets/ip/bosses/general_rift.jpg");
        }

        public static string NavigatorImage(string mood) => $"{NavigatorPathPrefix}{mood}.jpg";
    }

    /// <summary>
    /// 2.0 专题 Boss 突围战服务 (轻肉鸽状态机)。
    /// 设计铁律：答错只扣对局内护盾，绝不扣除局外已获得的算力点 / 星尘；所有写操作校验对局归属，防止横向越权。
    /// </summary>
    public class BossRunService : IBossRunService
    {
        private const int MaxTurns = 7;
        private const int MinTurns = 3;

        private readonly AppDbContext _context;
        private readonly IDbContextFactory<AppDbContext>? _dbContextFactory;
        private readonly ITacticalCardRegistry _registry;
        private readonly IAiTutorService _aiTutor;

        public BossRunService(
            AppDbContext context,
            ITacticalCardRegistry registry,
            IAiTutorService aiTutor,
            IDbContextFactory<AppDbContext>? dbContextFactory = null)
        {
            _context = context;
            _registry = registry;
            _aiTutor = aiTutor;
            _dbContextFactory = dbContextFactory;
        }

        private ValueTask<AsyncDbScope> CreateScopeAsync() => AsyncDbScope.CreateAsync(_dbContextFactory, _context);

        // ================= JSON / 题库辅助 =================

        private static List<Guid> ParseGuids(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<Guid>();
            try { return JsonSerializer.Deserialize<List<Guid>>(json) ?? new List<Guid>(); }
            catch { return new List<Guid>(); }
        }

        private static List<string> ParseStrings(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<string>();
            try { return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>(); }
            catch { return new List<string>(); }
        }

        private static List<int> ParseInts(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<int>();
            try { return JsonSerializer.Deserialize<List<int>>(json) ?? new List<int>(); }
            catch { return new List<int>(); }
        }

        private static string ToJson<T>(T value) => JsonSerializer.Serialize(value);

        /// <summary>Boss 战可玩题池：公共题 + 自己的私有题，仅限可客观判分的题型。</summary>
        private static IQueryable<Question> PlayablePool(AppDbContext ctx, Guid userId)
            => ctx.Questions.AsNoTracking().Where(q =>
                (q.IsPublic || q.CreatedByUserId == userId) &&
                (q.Type == QuestionType.SingleChoice || q.Type == QuestionType.MultipleChoice || q.Type == QuestionType.FillInBlank));

        private static string OptionLetter(string option, int index)
        {
            var prefix = Northtropic.Helpers.QuestionShuffleHelper.ExtractChoicePrefix(option ?? string.Empty);
            if (!string.IsNullOrEmpty(prefix) && prefix.Length == 1 && char.IsLetter(prefix[0]))
            {
                return prefix.ToUpperInvariant();
            }
            return ((char)('A' + index)).ToString();
        }

        private async Task<HashSet<string>> GetUnlockedSetAsync(AppDbContext ctx, Guid userId)
        {
            var set = new HashSet<string>(_registry.GetDefaultUnlockedCodes(), StringComparer.OrdinalIgnoreCase);
            var owned = await ctx.UserUnlockItems.AsNoTracking()
                .Where(u => u.UserId == userId && u.ItemType == UnlockItemType.Protocol)
                .Select(u => u.ItemCode)
                .ToListAsync();
            foreach (var c in owned) set.Add(c);
            return set;
        }

        private static QuestionViewDto ToView(Question q) => new()
        {
            Id = q.Id,
            Subject = q.Subject,
            Category = q.Category,
            Stem = q.Stem,
            Type = q.Type,
            TypeName = q.TypeDisplayName,
            Options = q.Options,
            Difficulty = q.Difficulty
        };

        // ================= 状态映射 =================

        private async Task<BossRunStateDto> BuildStateAsync(AppDbContext ctx, GameRunSession run)
        {
            var qIds = ParseGuids(run.QuestionIdsJson);
            QuestionViewDto? current = null;
            bool terminal = run.Status is GameRunStatus.Victory or GameRunStatus.Defeat or GameRunStatus.Abandoned;
            if (!terminal && run.CurrentTurn < qIds.Count)
            {
                var q = await ctx.Questions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == qIds[run.CurrentTurn]);
                if (q != null) current = ToView(q);
            }

            var active = ParseStrings(run.ActiveProtocolCodesJson)
                .Select(c => _registry.GetByCode(c)).Where(c => c != null).Select(c => c!).ToList();
            var draft = ParseStrings(run.PendingDraftOptionsJson)
                .Select(c => _registry.GetByCode(c)).Where(c => c != null).Select(c => c!).ToList();

            string mood = run.Status switch
            {
                GameRunStatus.Victory => "victory",
                GameRunStatus.Defeat => "hint",
                _ => (run.OverclockCharge >= 3 || run.CurrentCombo >= 3) ? "combo"
                     : (run.PlayerHp <= 1 && run.PlayerMaxHp > 1) ? "hint" : "idle"
            };

            string grade = string.Empty;
            if (run.Status == GameRunStatus.Victory)
            {
                bool flawless = run.PlayerHp == run.PlayerMaxHp;
                bool early = run.CurrentTurn < qIds.Count;
                grade = flawless && early ? "S+" : flawless ? "S" : "A";
            }

            return new BossRunStateDto
            {
                RunId = run.Id,
                Mode = run.Mode,
                Status = run.Status,
                Subject = run.Subject,
                Category = run.Category,
                BossName = run.BossName,
                BossImagePath = run.BossImagePath,
                PlayerHp = run.PlayerHp,
                PlayerMaxHp = run.PlayerMaxHp,
                OverclockCharge = run.OverclockCharge,
                CurrentCombo = run.CurrentCombo,
                MaxCombo = run.MaxCombo,
                BossHp = run.BossHp,
                BossMaxHp = run.BossMaxHp,
                CurrentTurn = run.CurrentTurn,
                TotalTurns = run.TotalTurns,
                CorrectCount = run.CorrectCount,
                CurrentQuestion = current,
                ActiveCards = active,
                DraftOptions = draft,
                NextTurnTimeLimitSeconds = run.NextTurnTimeLimitSeconds,
                NextTurnCalmSeconds = run.NextTurnCalmSeconds,
                NextTurnSnipeActive = run.NextTurnSnipeActive,
                AllInBetActive = run.AllInBetActive,
                SocratesCharges = run.SocratesCharges,
                RadarCharges = run.RadarCharges,
                SecondChanceCharges = run.SecondChanceCharges,
                AegisShieldCharges = run.AegisShieldCharges,
                EarnedCredits = run.EarnedCredits,
                EarnedStarDust = run.EarnedStarDust,
                VaultTier = run.VaultTier,
                VaultClaimed = run.VaultClaimed,
                Grade = grade,
                NavigatorMood = mood,
                NavigatorImagePath = BossThemeCatalog.NavigatorImage(mood)
            };
        }

        // ================= 大厅与任务目录 =================

        public async Task<List<BossMissionPreviewDto>> GetBossCatalogAsync(Guid userId, string? subjectFilter = null)
        {
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;
            var missions = new List<BossMissionPreviewDto>();
            if (userId == Guid.Empty) return missions;

            bool hasFilter = !string.IsNullOrWhiteSpace(subjectFilter) && subjectFilter != "全部";

            var errorRows = await (from e in ctx.ErrorItems.AsNoTracking()
                                   join q in ctx.Questions.AsNoTracking() on e.QuestionId equals q.Id
                                   where e.UserId == userId && !e.IsMastered
                                   select new { q.Subject, q.Category }).ToListAsync();

            // 1) 错题裂隙清剿置顶 (星尘 +30%)
            var riftSubjectGroup = errorRows
                .Where(r => !hasFilter || r.Subject == subjectFilter)
                .GroupBy(r => r.Subject)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();
            if (riftSubjectGroup != null)
            {
                var theme = BossThemeCatalog.Resolve(riftSubjectGroup.Key);
                int cnt = Math.Min(5, riftSubjectGroup.Count());
                missions.Add(new BossMissionPreviewDto
                {
                    Subject = riftSubjectGroup.Key,
                    Category = "错题裂隙清剿",
                    Mode = GameRunMode.RiftPurge,
                    BossCode = theme.Code,
                    BossName = theme.Name,
                    BossImagePath = theme.Image,
                    QuestionCount = cnt,
                    PoolSize = riftSubjectGroup.Count(),
                    UnmasteredErrors = riftSubjectGroup.Count(),
                    EstimatedMinutes = Math.Max(3, (int)Math.Round(cnt * 1.3)),
                    StarDustBonusPercent = 30
                });
            }

            // 2) 按学科-专题列出常规 Boss
            var poolRows = await PlayablePool(ctx, userId)
                .GroupBy(q => new { q.Subject, q.Category })
                .Select(g => new { g.Key.Subject, g.Key.Category, Count = g.Count() })
                .ToListAsync();

            var subjectGroups = poolRows
                .Where(r => !hasFilter || r.Subject == subjectFilter)
                .GroupBy(r => r.Subject)
                .OrderByDescending(g => g.Sum(x => x.Count));

            foreach (var sg in subjectGroups)
            {
                var theme = BossThemeCatalog.Resolve(sg.Key);
                var ordered = sg
                    .Select(r => new
                    {
                        r.Subject,
                        r.Category,
                        r.Count,
                        Errors = errorRows.Count(e => e.Subject == r.Subject && e.Category == r.Category)
                    })
                    .OrderByDescending(x => x.Errors)
                    .ThenByDescending(x => x.Count)
                    .Take(6);

                foreach (var r in ordered)
                {
                    int cnt = Math.Min(5, r.Count);
                    missions.Add(new BossMissionPreviewDto
                    {
                        Subject = r.Subject,
                        Category = r.Category,
                        Mode = GameRunMode.BossRun,
                        BossCode = theme.Code,
                        BossName = theme.Name,
                        BossImagePath = theme.Image,
                        QuestionCount = cnt,
                        PoolSize = r.Count,
                        UnmasteredErrors = r.Errors,
                        EstimatedMinutes = Math.Max(3, (int)Math.Round(cnt * 1.3)),
                        StarDustBonusPercent = 0
                    });
                }
            }

            return missions;
        }

        public async Task<ObservatoryDashboardDto> GetObservatoryDashboardAsync(Guid userId)
        {
            var dto = new ObservatoryDashboardDto { UserId = userId };
            if (userId == Guid.Empty) return dto;

            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;

            var user = await ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null) return dto;

            dto.Username = user.Username;
            dto.Level = user.Level;
            dto.Credits = user.Coins;
            dto.StarDust = user.StarDust;
            dto.Streak = user.CurrentStreak;
            dto.UnmasteredErrors = await ctx.ErrorItems.AsNoTracking().CountAsync(e => e.UserId == userId && !e.IsMastered);

            var activeRun = await ctx.GameRunSessions.AsNoTracking()
                .Where(r => r.UserId == userId &&
                            (r.Status == GameRunStatus.InitialDraft || r.Status == GameRunStatus.InProgress || r.Status == GameRunStatus.MidRunDraft))
                .OrderByDescending(r => r.StartedAt)
                .FirstOrDefaultAsync();
            if (activeRun != null) dto.ActiveRun = await BuildStateAsync(ctx, activeRun);

            var catalog = await GetBossCatalogAsync(userId);
            dto.RecommendedMission = catalog.FirstOrDefault();

            if (dto.UnmasteredErrors > 0)
                dto.NavigatorLine = $"检测到 {dto.UnmasteredErrors} 处未净化裂隙，建议先清剿再推进新专题。";
            else if (dto.Streak >= 3)
                dto.NavigatorLine = $"已连续 {dto.Streak} 天保持节奏，状态稳定。今日目标：突破 1 个专题 Boss。";
            else
                dto.NavigatorLine = "观测站待命。选择一个专题，发起今天的第一次突围。";

            return dto;
        }

        public async Task<BossRunStateDto?> GetActiveRunAsync(Guid userId)
        {
            if (userId == Guid.Empty) return null;
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;
            var run = await ctx.GameRunSessions.AsNoTracking()
                .Where(r => r.UserId == userId &&
                            (r.Status == GameRunStatus.InitialDraft || r.Status == GameRunStatus.InProgress || r.Status == GameRunStatus.MidRunDraft))
                .OrderByDescending(r => r.StartedAt)
                .FirstOrDefaultAsync();
            return run == null ? null : await BuildStateAsync(ctx, run);
        }

        public async Task<BossRunStateDto?> GetRunStateAsync(Guid runId, Guid userId)
        {
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;
            var run = await ctx.GameRunSessions.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId);
            if (run == null || run.UserId != userId) return null;
            return await BuildStateAsync(ctx, run);
        }

        // ================= 开局 =================

        public async Task<(bool Success, string Message, BossRunStateDto? State)> StartBossRunAsync(
            Guid userId, string subject, string category, GameRunMode mode = GameRunMode.BossRun, int totalTurns = 5)
        {
            if (userId == Guid.Empty) return (false, "请先登录后再发起突围。", null);

            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;

            var user = await ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null) return (false, "用户不存在。", null);

            int turns = Math.Clamp(totalTurns, MinTurns, MaxTurns);
            subject = (subject ?? string.Empty).Trim();
            category = (category ?? string.Empty).Trim();

            // 先放弃旧的未完成对局
            var stale = await ctx.GameRunSessions
                .Where(r => r.UserId == userId &&
                            (r.Status == GameRunStatus.InitialDraft || r.Status == GameRunStatus.InProgress || r.Status == GameRunStatus.MidRunDraft))
                .ToListAsync();
            foreach (var s in stale)
            {
                s.Status = GameRunStatus.Abandoned;
                s.CompletedAt = DateTime.Now;
            }

            var chosen = new List<Question>();
            async Task FillAsync(IQueryable<Question> query)
            {
                int remaining = turns - chosen.Count;
                if (remaining <= 0) return;
                var exclude = chosen.Select(c => c.Id).ToList();
                var list = await query.Where(q => !exclude.Contains(q.Id))
                    .OrderBy(q => EF.Functions.Random())
                    .Take(remaining)
                    .ToListAsync();
                chosen.AddRange(list);
            }

            if (mode == GameRunMode.RiftPurge)
            {
                var errorQuestionIds = await ctx.ErrorItems.AsNoTracking()
                    .Where(e => e.UserId == userId && !e.IsMastered)
                    .Select(e => e.QuestionId)
                    .ToListAsync();
                var riftPool = PlayablePool(ctx, userId).Where(q => errorQuestionIds.Contains(q.Id));
                if (!string.IsNullOrEmpty(subject)) riftPool = riftPool.Where(q => q.Subject == subject);
                await FillAsync(riftPool);
                if (!string.IsNullOrEmpty(subject)) await FillAsync(PlayablePool(ctx, userId).Where(q => q.Subject == subject));
            }
            else
            {
                if (string.IsNullOrEmpty(subject)) return (false, "请选择要突围的学科专题。", null);
                if (!string.IsNullOrEmpty(category) && category != "全部")
                    await FillAsync(PlayablePool(ctx, userId).Where(q => q.Subject == subject && q.Category == category));
                await FillAsync(PlayablePool(ctx, userId).Where(q => q.Subject == subject));
            }

            if (chosen.Count == 0)
            {
                await ctx.SaveChangesAsync(); // 持久化被放弃的旧对局
                return (false, "题库中暂无可用于突围的客观题，请先录入或导入题目。", null);
            }

            // 难度由低到高：开局热身，压轴最难
            chosen = chosen.OrderBy(q => q.Difficulty).ToList();

            var theme = BossThemeCatalog.Resolve(subject);
            var unlocked = await GetUnlockedSetAsync(ctx, userId);
            var draft = _registry.RollDraftOptions(unlocked, new HashSet<string>(), 3);

            var run = new GameRunSession
            {
                UserId = userId,
                Mode = mode,
                Subject = subject,
                Category = string.IsNullOrEmpty(category) ? (mode == GameRunMode.RiftPurge ? "错题裂隙清剿" : "综合") : category,
                BossCode = theme.Code,
                BossName = theme.Name,
                BossImagePath = theme.Image,
                Status = draft.Count > 0 ? GameRunStatus.InitialDraft : GameRunStatus.InProgress,
                PlayerHp = 3,
                PlayerMaxHp = 3,
                TotalTurns = chosen.Count,
                BossHp = chosen.Count * 20,
                BossMaxHp = chosen.Count * 20,
                QuestionIdsJson = ToJson(chosen.Select(c => c.Id).ToList()),
                PendingDraftOptionsJson = ToJson(draft.Select(d => d.Code).ToList()),
                StartedAt = DateTime.Now
            };
            ctx.GameRunSessions.Add(run);
            await ctx.SaveChangesAsync();

            return (true, "突围已就绪。", await BuildStateAsync(ctx, run));
        }

        // ================= 战术协议选择 =================

        public async Task<(bool Success, string Message, BossRunStateDto? State)> SelectTacticalCardAsync(Guid runId, Guid userId, string cardCode)
        {
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;

            var run = await ctx.GameRunSessions.FirstOrDefaultAsync(r => r.Id == runId);
            if (run == null || run.UserId != userId) return (false, "对局不存在或无权访问。", null);
            if (run.Status != GameRunStatus.InitialDraft && run.Status != GameRunStatus.MidRunDraft)
                return (false, "当前对局不在战术协议选择阶段。", null);

            var options = ParseStrings(run.PendingDraftOptionsJson);
            var card = _registry.GetByCode(cardCode);
            if (card == null || !options.Contains(card.Code, StringComparer.OrdinalIgnoreCase))
                return (false, "所选协议不在本次可选列表中。", null);

            var active = ParseStrings(run.ActiveProtocolCodesJson);
            active.Add(card.Code);
            run.ActiveProtocolCodesJson = ToJson(active);
            run.PendingDraftOptionsJson = "[]";
            run.Status = GameRunStatus.InProgress;

            switch (card.Code)
            {
                case TacticalCodes.RiskGlass:
                    run.PlayerMaxHp = 1;
                    run.PlayerHp = Math.Min(run.PlayerHp, 1);
                    break;
                case TacticalCodes.RiskAllIn:
                    run.AllInBetActive = true;
                    break;
                case TacticalCodes.RiskSniper:
                    run.NextTurnSnipeActive = true;
                    await ReplaceCurrentQuestionAsync(ctx, run, userId, hardOnly: true);
                    break;
                case TacticalCodes.TimeCollapse:
                    run.NextTurnTimeLimitSeconds = 60;
                    break;
                case TacticalCodes.TimeCalm:
                    run.NextTurnCalmSeconds = 8;
                    break;
                case TacticalCodes.AiSocrates:
                    run.SocratesCharges++;
                    break;
                case TacticalCodes.AiRadar:
                    run.RadarCharges++;
                    break;
                case TacticalCodes.AiDiagnose:
                    await ReplaceCurrentQuestionAsync(ctx, run, userId, hardOnly: false, fromErrors: true);
                    break;
                case TacticalCodes.DefAegis:
                    run.AegisShieldCharges++;
                    break;
                case TacticalCodes.DefSecond:
                    run.SecondChanceCharges++;
                    break;
            }

            await ctx.SaveChangesAsync();
            return (true, $"已装载协议【{card.Name}】。", await BuildStateAsync(ctx, run));
        }

        private async Task ReplaceCurrentQuestionAsync(AppDbContext ctx, GameRunSession run, Guid userId, bool hardOnly, bool fromErrors = false)
        {
            var qIds = ParseGuids(run.QuestionIdsJson);
            int idx = run.CurrentTurn;
            if (idx < 0 || idx >= qIds.Count) return;

            IQueryable<Question> pool = PlayablePool(ctx, userId).Where(q => !qIds.Contains(q.Id));
            if (!string.IsNullOrEmpty(run.Subject)) pool = pool.Where(q => q.Subject == run.Subject);
            if (hardOnly) pool = pool.Where(q => q.Difficulty >= 4);
            if (fromErrors)
            {
                var errorQIds = await ctx.ErrorItems.AsNoTracking()
                    .Where(e => e.UserId == userId && !e.IsMastered)
                    .Select(e => e.QuestionId).ToListAsync();
                pool = pool.Where(q => errorQIds.Contains(q.Id));
            }

            var replacement = await pool.OrderBy(q => EF.Functions.Random()).FirstOrDefaultAsync();
            if (replacement == null) return;
            qIds[idx] = replacement.Id;
            run.QuestionIdsJson = ToJson(qIds);
        }

        // ================= AI 支援 =================

        public async Task<BossSupportResultDto> UseAiSupportAsync(Guid runId, Guid userId, string supportType)
        {
            var result = new BossSupportResultDto { SupportType = supportType ?? string.Empty };
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;

            var run = await ctx.GameRunSessions.FirstOrDefaultAsync(r => r.Id == runId);
            if (run == null || run.UserId != userId) { result.Message = "对局不存在或无权访问。"; return result; }
            if (run.Status != GameRunStatus.InProgress) { result.Message = "当前对局不在作答阶段。"; return result; }

            var qIds = ParseGuids(run.QuestionIdsJson);
            if (run.CurrentTurn >= qIds.Count) { result.Message = "没有可支援的当前题目。"; return result; }
            var q = await ctx.Questions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == qIds[run.CurrentTurn]);
            if (q == null) { result.Message = "当前题目不存在。"; return result; }

            if (string.Equals(supportType, "socrates", StringComparison.OrdinalIgnoreCase))
            {
                if (run.SocratesCharges <= 0) { result.Message = "苏格拉底链路次数已用完。"; return result; }
                run.SocratesCharges--;
                string hint = string.Empty;
                try
                {
                    var g = await _aiTutor.GetSocraticGuidanceAsync(q);
                    var parts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(g.ThinkingHint)) parts.Add(g.ThinkingHint.Trim());
                    parts.AddRange(g.ProgressiveQuestions.Where(p => !string.IsNullOrWhiteSpace(p)).Select((p, i) => $"{i + 1}. {p.Trim()}"));
                    hint = string.Join("\n", parts);
                }
                catch
                {
                    // AI 不可用时降级为通用解题切入点
                }
                if (string.IsNullOrWhiteSpace(hint))
                {
                    hint = $"先圈出题干中的已知条件与所求目标，再回忆本题对应考点【{q.Category}】的核心公式或定理，最后尝试把已知条件代入。";
                }
                result.Success = true;
                result.HintText = hint;
                result.Message = "已为你展开思路切入点（不直接给答案，不扣护盾）。";
            }
            else if (string.Equals(supportType, "radar", StringComparison.OrdinalIgnoreCase))
            {
                if (run.RadarCharges <= 0) { result.Message = "干扰排除次数已用完。"; return result; }
                run.RadarCharges--;
                if (q.Type == QuestionType.SingleChoice || q.Type == QuestionType.MultipleChoice)
                {
                    var opts = q.Options;
                    var correctLetters = Regex.Matches((q.CorrectAnswer ?? string.Empty).ToUpperInvariant(), @"\b[A-Z]\b")
                        .Select(m => m.Value).ToHashSet();
                    var wrongIdx = new List<int>();
                    for (int i = 0; i < opts.Count; i++)
                    {
                        string letter = OptionLetter(opts[i], i);
                        bool isCorrect = correctLetters.Contains(letter) ||
                                         (correctLetters.Count == 0 && string.Equals(opts[i].Trim(), (q.CorrectAnswer ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));
                        if (!isCorrect) wrongIdx.Add(i);
                    }
                    result.DisabledOptionIndexes = wrongIdx.OrderBy(_ => Random.Shared.Next()).Take(2).OrderBy(i => i).ToList();
                    result.HintText = $"已屏蔽 {result.DisabledOptionIndexes.Count} 个干扰项。";
                }
                else
                {
                    int len = (q.CorrectAnswer ?? string.Empty).Trim().Length;
                    result.HintText = $"答案结构提示：标准答案共 {len} 个字符。";
                }
                result.Success = true;
                result.Message = "干扰排除完成。";
            }
            else
            {
                result.Message = "未知的支援类型。";
                return result;
            }

            await ctx.SaveChangesAsync();
            result.State = await BuildStateAsync(ctx, run);
            return result;
        }

        // ================= 回合结算 =================

        public async Task<BossTurnResolutionDto> SubmitTurnAnswerAsync(Guid runId, Guid userId, string userAnswer, int elapsedSeconds, bool isSecondChanceRetry = false)
        {
            var res = new BossTurnResolutionDto();
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;

            var run = await ctx.GameRunSessions.FirstOrDefaultAsync(r => r.Id == runId);
            if (run == null || run.UserId != userId) { res.Message = "对局不存在或无权访问。"; return res; }
            if (run.Status != GameRunStatus.InProgress) { res.Message = "当前对局不在作答阶段。"; return res; }
            if (string.IsNullOrWhiteSpace(userAnswer)) { res.Message = "请先作答。"; return res; }

            var qIds = ParseGuids(run.QuestionIdsJson);
            if (run.CurrentTurn >= qIds.Count) { res.Message = "当前对局已无待答题目。"; return res; }
            var q = await ctx.Questions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == qIds[run.CurrentTurn]);
            if (q == null) { res.Message = "当前题目不存在。"; return res; }
            var user = await ctx.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null) { res.Message = "用户不存在。"; return res; }

            int elapsed = Math.Clamp(elapsedSeconds, 0, 3600);
            bool correct = PracticeService.CheckAnswerCorrectness(q, userAnswer);
            var active = ParseStrings(run.ActiveProtocolCodesJson);

            // 复盘再战：首次答错不判负，保留重答机会
            if (!correct && !isSecondChanceRetry && run.SecondChanceCharges > 0)
            {
                run.SecondChanceCharges--;
                await ctx.SaveChangesAsync();
                res.Success = true;
                res.IsCorrect = false;
                res.SecondChanceAvailable = true;
                res.Message = "复盘再战：已保留 1 次重答机会，可先查看 AI 线索再作答。";
                res.State = await BuildStateAsync(ctx, run);
                return res;
            }

            // 作答前该题是否为未净化错题 (供弱点穿透加成与错题净化判定)
            var existingError = await ctx.ErrorItems.FirstOrDefaultAsync(e => e.UserId == userId && e.QuestionId == q.Id);
            bool wasUnmasteredError = existingError != null && !existingError.IsMastered;

            bool limitMet = run.NextTurnTimeLimitSeconds > 0 && elapsed <= run.NextTurnTimeLimitSeconds;
            bool snipe = run.NextTurnSnipeActive;
            bool calm = run.NextTurnCalmSeconds > 0;
            int turnCredits = 0;
            int turnStarDust = 0;

            if (correct)
            {
                int baseDamage = q.Difficulty >= 5 ? 40 : q.Difficulty == 4 ? 30 : 20;
                double mult = 1.0;
                if (run.OverclockCharge >= 3)
                {
                    mult *= 1.5;
                    res.OverclockCrit = true;
                    run.OverclockCharge = 0;
                }
                else
                {
                    run.OverclockCharge = Math.Min(3, run.OverclockCharge + 1);
                }
                if (snipe) { mult *= 2.0; turnStarDust += 6; }
                if (active.Contains(TacticalCodes.RiskGlass)) mult *= 1.6;

                int damage = (int)Math.Round(baseDamage * mult);
                run.BossHp = Math.Max(0, run.BossHp - damage);
                res.Damage = damage;

                run.CorrectCount++;
                run.CurrentCombo++;
                if (run.CurrentCombo > run.MaxCombo) run.MaxCombo = run.CurrentCombo;

                run.FastStreakCount = elapsed <= 35 ? run.FastStreakCount + 1 : 0;
                if (active.Contains(TacticalCodes.TimeBlitz) && run.FastStreakCount >= 2)
                {
                    run.OverclockCharge = 3;
                    run.FastStreakCount = 0;
                }

                run.NanoRepairStreak++;
                if (active.Contains(TacticalCodes.DefRepair) && run.NanoRepairStreak >= 2 && run.PlayerHp < run.PlayerMaxHp)
                {
                    run.PlayerHp++;
                    run.NanoRepairStreak = 0;
                    res.ShieldRepaired = true;
                }
                if (limitMet && run.PlayerHp < run.PlayerMaxHp)
                {
                    run.PlayerHp++;
                    res.ShieldRepaired = true;
                }
                if (calm) turnCredits += 15;
                if (active.Contains(TacticalCodes.AiDiagnose) && wasUnmasteredError) turnStarDust += 8;
            }
            else
            {
                if (run.AegisShieldCharges > 0)
                {
                    run.AegisShieldCharges--;
                    res.ShieldBlocked = true; // 抵挡伤害并保留连击
                }
                else
                {
                    run.PlayerHp = Math.Max(0, run.PlayerHp - 1);
                    run.CurrentCombo = 0;
                    run.OverclockCharge = 0;
                    res.ShieldLost = true;
                }
                run.FastStreakCount = 0;
                run.NanoRepairStreak = 0;
                if (run.AllInBetActive) run.AllInBetFailed = true;
            }

            // 一次性回合 Buff 消耗
            run.NextTurnSnipeActive = false;
            run.NextTurnTimeLimitSeconds = 0;
            run.NextTurnCalmSeconds = 0;

            // 学情数据打通：作答记录 / 错题本 / 用户统计 (注意：不改动 Coins 与 StarDust)
            ctx.PracticeRecords.Add(new PracticeRecord
            {
                UserId = userId,
                QuestionId = q.Id,
                UserAnswer = userAnswer.Trim(),
                IsCorrect = correct,
                TimeTakenSeconds = elapsed,
                ComboAtAnswer = run.CurrentCombo,
                EarnedExp = 0,
                EarnedCoins = 0,
                AnsweredAt = DateTime.Now
            });

            if (!correct)
            {
                if (existingError != null)
                {
                    existingError.IsMastered = false;
                    existingError.UserWrongAnswer = userAnswer.Trim();
                }
                else
                {
                    ctx.ErrorItems.Add(new ErrorItem
                    {
                        UserId = userId,
                        QuestionId = q.Id,
                        UserWrongAnswer = userAnswer.Trim(),
                        ErrorReasonCategory = "未分类",
                        CreatedAt = DateTime.Now
                    });
                }
            }
            else if (wasUnmasteredError && existingError != null)
            {
                existingError.IsMastered = true;
                existingError.LastRevisedAt = DateTime.Now;
                existingError.RevisionCount++;
                user.ResolvedErrorsCount++;
            }

            if (user.TodayCountDate.Date != DateTime.Today)
            {
                user.TodayAnsweredCount = 0;
                user.TodayCountDate = DateTime.Today;
            }
            user.TodayAnsweredCount++;
            user.TotalAnswered++;
            if (correct) user.TotalCorrect++;
            user.LastStudyDate = DateTime.Now;

            // 回合推进
            var steps = ParseInts(run.StepElapsedSecondsJson);
            steps.Add(elapsed);
            run.StepElapsedSecondsJson = ToJson(steps);
            run.AnsweredCount++;
            run.CurrentTurn++;
            run.EarnedCredits += turnCredits;
            run.EarnedStarDust += turnStarDust;

            bool defeat = run.PlayerHp <= 0;
            bool bossDown = run.BossHp <= 0;
            bool turnsDone = run.CurrentTurn >= qIds.Count;

            if (defeat)
            {
                run.Status = GameRunStatus.Defeat;
                run.CompletedAt = DateTime.Now;
                run.VaultTier = VaultTier.None;
                run.EarnedStarDust = 0;
                run.EarnedCredits = run.CorrectCount * 8; // 安慰算力点，护盾耗尽不影响局外资产
                user.Coins += run.EarnedCredits;
                run.VaultClaimed = true;
            }
            else if (bossDown || turnsDone)
            {
                await FinalizeVictoryAsync(ctx, run, qIds, active, steps);
            }
            else if (run.CurrentTurn == 2 || run.CurrentTurn == 4)
            {
                var unlocked = await GetUnlockedSetAsync(ctx, userId);
                var draft = _registry.RollDraftOptions(unlocked, new HashSet<string>(active, StringComparer.OrdinalIgnoreCase), 3);
                if (draft.Count > 0)
                {
                    run.Status = GameRunStatus.MidRunDraft;
                    run.PendingDraftOptionsJson = ToJson(draft.Select(d => d.Code).ToList());
                }
            }

            await ctx.SaveChangesAsync();

            res.Success = true;
            res.IsCorrect = correct;
            res.TurnCredits = turnCredits;
            res.TurnStarDust = turnStarDust;
            res.StandardAnswer = q.CorrectAnswer ?? string.Empty;
            res.Analysis = q.StandardAnalysis ?? string.Empty;
            res.Message = correct
                ? (res.OverclockCrit ? "超频暴击！" : "命中！")
                : (res.ShieldBlocked ? "稳态偏导盾抵挡了本次反击。" : "判定失误，护盾受损。");
            res.State = await BuildStateAsync(ctx, run);
            return res;
        }

        private async Task FinalizeVictoryAsync(AppDbContext ctx, GameRunSession run, List<Guid> qIds, List<string> active, List<int> steps)
        {
            run.Status = GameRunStatus.Victory;
            run.CompletedAt = DateTime.Now;
            run.PendingDraftOptionsJson = "[]";

            var difficulties = await ctx.Questions.AsNoTracking()
                .Where(q => qIds.Contains(q.Id))
                .Select(q => q.Difficulty)
                .ToListAsync();
            double avgDiff = difficulties.Count > 0 ? difficulties.Average() : 0;

            bool flawless = run.PlayerHp == run.PlayerMaxHp;
            bool allInSuccess = run.AllInBetActive && !run.AllInBetFailed;

            VaultTier tier;
            if (flawless && avgDiff >= 4) tier = VaultTier.Epic;
            else if (flawless || run.MaxCombo >= 4 || allInSuccess) tier = VaultTier.Rare;
            else tier = VaultTier.Common;
            if (allInSuccess && tier < VaultTier.Epic) tier = (VaultTier)((int)tier + 1);

            (int baseCredits, int baseStarDust) = tier switch
            {
                VaultTier.Epic => (140, 40),
                VaultTier.Rare => (85, 22),
                _ => (50, 12)
            };
            if (run.Mode == GameRunMode.RiftPurge)
            {
                baseCredits = (int)Math.Round(baseCredits * 1.2);
                baseStarDust = (int)Math.Round(baseStarDust * 1.3);
            }

            int bonusCredits = 0;
            int bonusStarDust = 0;

            // 星图节点进度 (仅常规专题 Boss)
            if (run.Mode == GameRunMode.BossRun && !string.IsNullOrWhiteSpace(run.Category))
            {
                var node = await ctx.UserStarNodeProgresses
                    .FirstOrDefaultAsync(n => n.UserId == run.UserId && n.Subject == run.Subject && n.Category == run.Category);
                if (node == null)
                {
                    node = new UserStarNodeProgress { UserId = run.UserId, Subject = run.Subject, Category = run.Category };
                    ctx.UserStarNodeProgresses.Add(node);
                }
                node.BossClearsCount++;
                node.LastClearedAt = DateTime.Now;
                int total = steps.Sum();
                if (node.BestRunTotalSeconds <= 0 || total < node.BestRunTotalSeconds)
                {
                    node.BestRunTotalSeconds = total;
                    node.BestGhostStepsJson = ToJson(steps);
                }
                if (flawless && avgDiff >= 4)
                {
                    node.FlawlessHighDiffClears++;
                    if (!node.FirstGoldenClaimed)
                    {
                        node.FirstGoldenClaimed = true;
                        bonusCredits += 100; // 首次黄金精通奖励
                        bonusStarDust += 30;
                    }
                }
            }

            int totalCredits = baseCredits + run.EarnedCredits + bonusCredits;
            int totalStarDust = baseStarDust + run.EarnedStarDust + bonusStarDust;
            if (active.Contains(TacticalCodes.RiskGlass)) totalStarDust = (int)Math.Round(totalStarDust * 1.8);

            run.VaultTier = tier;
            run.EarnedCredits = totalCredits;
            run.EarnedStarDust = totalStarDust;
        }

        // ================= 开箱 / 解锁 / 放弃 =================

        public async Task<VaultClaimResultDto> ClaimVictoryVaultAsync(Guid runId, Guid userId)
        {
            var result = new VaultClaimResultDto();
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;

            var run = await ctx.GameRunSessions.FirstOrDefaultAsync(r => r.Id == runId);
            if (run == null || run.UserId != userId) { result.Message = "对局不存在或无权访问。"; return result; }
            if (run.Status != GameRunStatus.Victory) { result.Message = "仅通关对局可开启加密宝箱。"; return result; }

            result.Tier = run.VaultTier;
            if (run.VaultClaimed)
            {
                result.Success = true;
                result.AlreadyClaimed = true;
                result.Message = "该宝箱已开启，奖励已入账。";
                return result;
            }

            var user = await ctx.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null) { result.Message = "用户不存在。"; return result; }

            int exp = run.VaultTier switch { VaultTier.Epic => 80, VaultTier.Rare => 50, _ => 30 };
            user.Coins += run.EarnedCredits;
            user.StarDust += run.EarnedStarDust;
            user.Exp += exp;
            bool leveled = GamificationService.CheckAndProcessLevelUp(user);
            run.VaultClaimed = true;
            await ctx.SaveChangesAsync();

            result.Success = true;
            result.Credits = run.EarnedCredits;
            result.StarDust = run.EarnedStarDust;
            result.Exp = exp;
            result.LeveledUp = leveled;
            result.NewLevel = user.Level;
            result.Message = "加密宝箱已解密，奖励入账。";
            return result;
        }

        public async Task<bool> AbandonRunAsync(Guid runId, Guid userId)
        {
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;
            var run = await ctx.GameRunSessions.FirstOrDefaultAsync(r => r.Id == runId);
            if (run == null || run.UserId != userId) return false;
            if (run.Status is GameRunStatus.Victory or GameRunStatus.Defeat or GameRunStatus.Abandoned) return false;
            run.Status = GameRunStatus.Abandoned;
            run.CompletedAt = DateTime.Now;
            await ctx.SaveChangesAsync();
            return true;
        }

        public async Task<(bool Success, string Message)> UnlockProtocolAsync(Guid userId, string cardCode)
        {
            await using var scope = await CreateScopeAsync();
            var ctx = scope.Context;

            var card = _registry.GetByCode(cardCode);
            if (card == null) return (false, "未找到该战术协议。");
            if (card.IsDefaultUnlocked) return (false, "该协议为默认解锁，无需消耗星尘。");

            var user = await ctx.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null) return (false, "用户不存在。");

            bool owned = await ctx.UserUnlockItems.AnyAsync(u =>
                u.UserId == userId && u.ItemType == UnlockItemType.Protocol && u.ItemCode == card.Code);
            if (owned) return (false, "该协议已解锁。");

            if (user.StarDust < card.UnlockCostStarDust)
                return (false, $"星尘不足：解锁【{card.Name}】需要 {card.UnlockCostStarDust} 星尘，当前 {user.StarDust}。");

            user.StarDust -= card.UnlockCostStarDust;
            ctx.UserUnlockItems.Add(new UserUnlockItem
            {
                UserId = userId,
                ItemType = UnlockItemType.Protocol,
                ItemCode = card.Code,
                UnlockedAt = DateTime.Now
            });
            await ctx.SaveChangesAsync();
            return (true, $"已解锁战术协议【{card.Name}】。");
        }

        public async Task<HashSet<string>> GetUnlockedProtocolCodesAsync(Guid userId)
        {
            await using var scope = await CreateScopeAsync();
            return await GetUnlockedSetAsync(scope.Context, userId);
        }

        public async Task<List<ProtocolCodexEntryDto>> GetProtocolCodexAsync(Guid userId)
        {
            var unlocked = await GetUnlockedProtocolCodesAsync(userId);
            return _registry.GetAll()
                .Select(c => new ProtocolCodexEntryDto { Card = c, Unlocked = unlocked.Contains(c.Code) })
                .ToList();
        }
    }
}
