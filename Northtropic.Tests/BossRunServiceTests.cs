using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;
using Northtropic.Models.GameRun;
using Northtropic.Services.GameRun;
using Xunit;

namespace Northtropic.Tests
{
    /// <summary>
    /// M2.1 观测站 Boss 突围战：战术协议注册表、状态机、零局外惩罚、开箱幂等、星尘解锁与越权隔离。
    /// </summary>
    public class BossRunServiceTests
    {
        private static (AppDbContext Ctx, SqliteConnection Conn, BossRunService Svc, User User) Setup(int questionCount = 8, int starDust = 0)
        {
            var (ctx, conn) = TestDbContextFactory.CreateInMemoryContext();
            var user = new User
            {
                Id = Guid.NewGuid(),
                Username = "突围学员",
                Role = UserRole.Student,
                Grade = "高中二年级",
                PhoneNumber = "13912340000",
                Coins = 100,
                StarDust = starDust
            };
            ctx.Users.Add(user);
            for (int i = 0; i < questionCount; i++)
            {
                ctx.Questions.Add(MakeQuestion($"函数题目 {i}", "函数", 2));
            }
            ctx.SaveChanges();
            var svc = new BossRunService(ctx, new TacticalCardRegistry(), new FakeAiTutorService());
            return (ctx, conn, svc, user);
        }

        private static Question MakeQuestion(string stem, string category, int difficulty) => new Question
        {
            Id = Guid.NewGuid(),
            Subject = "数学",
            Category = category,
            Stem = stem,
            Type = QuestionType.SingleChoice,
            OptionsJson = "[\"A. 甲\",\"B. 乙\",\"C. 丙\",\"D. 丁\"]",
            CorrectAnswer = "A",
            StandardAnalysis = "解析：选 A。",
            Difficulty = difficulty,
            IsPublic = true,
            PublishStatus = PublishStatusEnum.Approved
        };

        private static async Task ForceDraftAsync(AppDbContext ctx, Guid runId, params string[] codes)
        {
            var run = await ctx.GameRunSessions.FirstAsync(r => r.Id == runId);
            run.PendingDraftOptionsJson = JsonSerializer.Serialize(codes);
            await ctx.SaveChangesAsync();
        }

        private static async Task<BossRunStateDto> StartAndPickAsync(AppDbContext ctx, BossRunService svc, Guid userId, string pickCode)
        {
            var (ok, _, state) = await svc.StartBossRunAsync(userId, "数学", "函数");
            Assert.True(ok);
            await ForceDraftAsync(ctx, state!.RunId, pickCode, "TIME_BLITZ", "TIME_CALM");
            var picked = await svc.SelectTacticalCardAsync(state.RunId, userId, pickCode);
            Assert.True(picked.Success);
            return picked.State!;
        }

        private static Task<BossTurnResolutionDto> AnswerAsync(BossRunService svc, BossRunStateDto s, Guid userId, bool correct, bool retry = false)
            => svc.SubmitTurnAnswerAsync(s.RunId, userId, correct ? "A" : "B", 12, retry);

        // ---------- 1. 注册表 ----------
        [Fact]
        public void Registry_Has12Cards_8Default_And4StarDustUnlocks()
        {
            var reg = new TacticalCardRegistry();
            Assert.Equal(12, reg.GetAll().Count);
            Assert.Equal(8, reg.GetDefaultUnlockedCodes().Count);

            var locked = reg.GetAll().Where(c => !c.IsDefaultUnlocked).ToDictionary(c => c.Code, c => c.UnlockCostStarDust);
            Assert.Equal(4, locked.Count);
            Assert.Equal(40, locked[TacticalCodes.AiDiagnose]);
            Assert.Equal(50, locked[TacticalCodes.RiskAllIn]);
            Assert.Equal(60, locked[TacticalCodes.DefSecond]);
            Assert.Equal(80, locked[TacticalCodes.RiskGlass]);
        }

        [Fact]
        public void Registry_RollDraft_ExcludesLockedAndActiveCards()
        {
            var reg = new TacticalCardRegistry();
            var unlocked = new System.Collections.Generic.HashSet<string>(reg.GetDefaultUnlockedCodes());
            var active = new System.Collections.Generic.HashSet<string> { TacticalCodes.DefAegis, TacticalCodes.TimeCalm };

            for (int i = 0; i < 50; i++)
            {
                var roll = reg.RollDraftOptions(unlocked, active, 3);
                Assert.Equal(3, roll.Count);
                Assert.Equal(3, roll.Select(r => r.Code).Distinct().Count());
                Assert.All(roll, c =>
                {
                    Assert.Contains(c.Code, unlocked);
                    Assert.DoesNotContain(c.Code, active);
                });
            }
        }

        // ---------- 2/3. 完整通关闭环 + 开箱幂等 ----------
        [Fact]
        public async Task FullRun_Victory_ThenClaimVault_IsIdempotent()
        {
            var (ctx, conn, svc, user) = Setup();
            using (conn) using (ctx)
            {
                var (ok, _, state) = await svc.StartBossRunAsync(user.Id, "数学", "函数");
                Assert.True(ok);
                Assert.Equal(GameRunStatus.InitialDraft, state!.Status);
                Assert.Equal(5, state.TotalTurns);
                Assert.Equal(3, state.PlayerHp);
                Assert.Equal(3, state.DraftOptions.Count);
                Assert.Equal("星轨双曲核心", state.BossName);

                bool sawMidDraft = false;
                int guard = 0;
                while (state!.Status != GameRunStatus.Victory && guard++ < 30)
                {
                    if (state.Status == GameRunStatus.InitialDraft || state.Status == GameRunStatus.MidRunDraft)
                    {
                        if (state.Status == GameRunStatus.MidRunDraft) sawMidDraft = true;
                        var sel = await svc.SelectTacticalCardAsync(state.RunId, user.Id, state.DraftOptions[0].Code);
                        Assert.True(sel.Success);
                        state = sel.State;
                    }
                    else
                    {
                        var r = await AnswerAsync(svc, state, user.Id, true);
                        Assert.True(r.Success);
                        Assert.True(r.IsCorrect);
                        state = r.State;
                    }
                }

                Assert.Equal(GameRunStatus.Victory, state.Status);
                Assert.True(sawMidDraft);
                Assert.NotEqual(VaultTier.None, state.VaultTier);
                Assert.False(state.VaultClaimed);
                Assert.True(state.EarnedCredits > 0);
                Assert.True(state.EarnedStarDust > 0);

                var claim = await svc.ClaimVictoryVaultAsync(state.RunId, user.Id);
                Assert.True(claim.Success);
                Assert.False(claim.AlreadyClaimed);

                var after = await ctx.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
                Assert.Equal(100 + state.EarnedCredits, after.Coins);
                Assert.Equal(state.EarnedStarDust, after.StarDust);
                int coinsAfterFirstClaim = after.Coins;
                int starAfterFirstClaim = after.StarDust;

                var again = await svc.ClaimVictoryVaultAsync(state.RunId, user.Id);
                Assert.True(again.Success);
                Assert.True(again.AlreadyClaimed);
                var after2 = await ctx.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
                Assert.Equal(coinsAfterFirstClaim, after2.Coins);
                Assert.Equal(starAfterFirstClaim, after2.StarDust);

                // 星图节点进度已落库
                var node = await ctx.UserStarNodeProgresses.AsNoTracking().FirstOrDefaultAsync(n => n.UserId == user.Id && n.Category == "函数");
                Assert.NotNull(node);
                Assert.Equal(1, node!.BossClearsCount);
            }
        }

        // ---------- 4. 答错零局外惩罚 ----------
        [Fact]
        public async Task WrongAnswer_OnlyCostsShield_NeverDeductsCoinsOrStarDust_AndRecordsErrorItem()
        {
            var (ctx, conn, svc, user) = Setup(starDust: 50);
            using (conn) using (ctx)
            {
                var s = await StartAndPickAsync(ctx, svc, user.Id, TacticalCodes.TimeBlitz);
                var r = await AnswerAsync(svc, s, user.Id, false);

                Assert.True(r.Success);
                Assert.False(r.IsCorrect);
                Assert.True(r.ShieldLost);
                Assert.Equal(2, r.State!.PlayerHp);
                Assert.Equal(0, r.State.CurrentCombo);

                var after = await ctx.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
                Assert.Equal(100, after.Coins);
                Assert.Equal(50, after.StarDust);
                Assert.True(await ctx.ErrorItems.AnyAsync(e => e.UserId == user.Id && !e.IsMastered));
                Assert.True(await ctx.PracticeRecords.AnyAsync(p => p.UserId == user.Id && !p.IsCorrect));
            }
        }

        // ---------- 5. 稳态偏导盾 ----------
        [Fact]
        public async Task Aegis_BlocksNextWrongAnswerDamage_AndKeepsCombo()
        {
            var (ctx, conn, svc, user) = Setup();
            using (conn) using (ctx)
            {
                var s = await StartAndPickAsync(ctx, svc, user.Id, TacticalCodes.DefAegis);
                Assert.Equal(1, s.AegisShieldCharges);

                var ok = await AnswerAsync(svc, s, user.Id, true);
                Assert.Equal(1, ok.State!.CurrentCombo);

                var wrong = await AnswerAsync(svc, ok.State, user.Id, false);
                Assert.True(wrong.ShieldBlocked);
                Assert.False(wrong.ShieldLost);
                Assert.Equal(3, wrong.State!.PlayerHp);
                Assert.Equal(1, wrong.State.CurrentCombo);
                Assert.Equal(0, wrong.State.AegisShieldCharges);
            }
        }

        // ---------- 6. 复盘再战 ----------
        [Fact]
        public async Task SecondChance_FirstWrongDoesNotAdvance_RetryCorrectDamagesBoss()
        {
            var (ctx, conn, svc, user) = Setup();
            using (conn) using (ctx)
            {
                var s = await StartAndPickAsync(ctx, svc, user.Id, TacticalCodes.DefSecond);
                Assert.Equal(1, s.SecondChanceCharges);

                var first = await AnswerAsync(svc, s, user.Id, false);
                Assert.True(first.Success);
                Assert.True(first.SecondChanceAvailable);
                Assert.Equal(0, first.State!.CurrentTurn);
                Assert.Equal(3, first.State.PlayerHp);
                Assert.Equal(0, first.State.SecondChanceCharges);

                var retry = await AnswerAsync(svc, first.State, user.Id, true, retry: true);
                Assert.True(retry.IsCorrect);
                Assert.Equal(20, retry.Damage);
                Assert.Equal(1, retry.State!.CurrentTurn);
                Assert.Equal(retry.State.BossMaxHp - 20, retry.State.BossHp);
            }
        }

        // ---------- 7. 玻璃大炮 ----------
        [Fact]
        public async Task Glass_CapsShieldAtOne_AndBoostsDamage()
        {
            var (ctx, conn, svc, user) = Setup();
            using (conn) using (ctx)
            {
                var s = await StartAndPickAsync(ctx, svc, user.Id, TacticalCodes.RiskGlass);
                Assert.Equal(1, s.PlayerMaxHp);
                Assert.Equal(1, s.PlayerHp);

                var r = await AnswerAsync(svc, s, user.Id, true);
                Assert.Equal(32, r.Damage); // 20 × 1.6
                Assert.Equal(r.State!.BossMaxHp - 32, r.State.BossHp);
            }
        }

        // ---------- 8. 高压狙击 ----------
        [Fact]
        public async Task Sniper_ReplacesWithHardQuestion_DoublesDamage_AndGivesStarDust()
        {
            var (ctx, conn, svc, user) = Setup();
            using (conn) using (ctx)
            {
                ctx.Questions.Add(MakeQuestion("压轴极值题", "极值", 5));
                await ctx.SaveChangesAsync();

                var s = await StartAndPickAsync(ctx, svc, user.Id, TacticalCodes.RiskSniper);
                Assert.True(s.NextTurnSnipeActive);
                Assert.Equal(5, s.CurrentQuestion!.Difficulty);

                var r = await AnswerAsync(svc, s, user.Id, true);
                Assert.Equal(80, r.Damage); // 难度 5 基础 40 × 2
                Assert.Equal(6, r.TurnStarDust);
                Assert.False(r.State!.NextTurnSnipeActive);
            }
        }

        // ---------- 9. 失败流程 ----------
        [Fact]
        public async Task Defeat_WhenShieldsDepleted_GrantsOnlyConsolationCredits_AndNoStarDust()
        {
            var (ctx, conn, svc, user) = Setup(starDust: 20);
            using (conn) using (ctx)
            {
                var s = await StartAndPickAsync(ctx, svc, user.Id, TacticalCodes.TimeBlitz);

                var r1 = await AnswerAsync(svc, s, user.Id, true);
                var r2 = await AnswerAsync(svc, r1.State!, user.Id, false);
                Assert.Equal(GameRunStatus.MidRunDraft, r2.State!.Status);

                await ForceDraftAsync(ctx, s.RunId, TacticalCodes.TimeCalm, TacticalCodes.AiRadar, TacticalCodes.AiSocrates);
                var picked = await svc.SelectTacticalCardAsync(s.RunId, user.Id, TacticalCodes.TimeCalm);
                Assert.True(picked.Success);

                var r3 = await AnswerAsync(svc, picked.State!, user.Id, false);
                var r4 = await AnswerAsync(svc, r3.State!, user.Id, false);

                Assert.Equal(GameRunStatus.Defeat, r4.State!.Status);
                Assert.Equal(0, r4.State.EarnedStarDust);
                Assert.Equal(VaultTier.None, r4.State.VaultTier);
                Assert.Equal(8, r4.State.EarnedCredits); // 命中 1 题 × 8

                var after = await ctx.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
                Assert.Equal(108, after.Coins);
                Assert.Equal(20, after.StarDust);

                var claim = await svc.ClaimVictoryVaultAsync(s.RunId, user.Id);
                Assert.False(claim.Success);
            }
        }

        // ---------- 10. 星尘解锁 ----------
        [Fact]
        public async Task UnlockProtocol_DeductsStarDust_AndIsIdempotent()
        {
            var (ctx, conn, svc, user) = Setup(starDust: 100);
            using (conn) using (ctx)
            {
                var ok = await svc.UnlockProtocolAsync(user.Id, TacticalCodes.AiDiagnose);
                Assert.True(ok.Success);
                Assert.Equal(60, (await ctx.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id)).StarDust);
                Assert.Contains(TacticalCodes.AiDiagnose, await svc.GetUnlockedProtocolCodesAsync(user.Id));

                var dup = await svc.UnlockProtocolAsync(user.Id, TacticalCodes.AiDiagnose);
                Assert.False(dup.Success);
                Assert.Equal(60, (await ctx.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id)).StarDust);

                var poor = await svc.UnlockProtocolAsync(user.Id, TacticalCodes.RiskGlass); // 需要 80，仅剩 60
                Assert.False(poor.Success);
                Assert.Equal(60, (await ctx.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id)).StarDust);

                var def = await svc.UnlockProtocolAsync(user.Id, TacticalCodes.DefAegis);
                Assert.False(def.Success);
            }
        }

        // ---------- 11. 越权隔离 ----------
        [Fact]
        public async Task OtherUser_CannotReadSelectSubmitOrClaim()
        {
            var (ctx, conn, svc, user) = Setup();
            using (conn) using (ctx)
            {
                var s = await StartAndPickAsync(ctx, svc, user.Id, TacticalCodes.TimeBlitz);
                var attacker = Guid.NewGuid();

                Assert.Null(await svc.GetRunStateAsync(s.RunId, attacker));
                var sel = await svc.SelectTacticalCardAsync(s.RunId, attacker, TacticalCodes.TimeCalm);
                Assert.False(sel.Success);
                var sub = await svc.SubmitTurnAnswerAsync(s.RunId, attacker, "A", 5);
                Assert.False(sub.Success);
                var claim = await svc.ClaimVictoryVaultAsync(s.RunId, attacker);
                Assert.False(claim.Success);
                Assert.False(await svc.AbandonRunAsync(s.RunId, attacker));

                // 本人对局未被篡改
                var mine = await svc.GetRunStateAsync(s.RunId, user.Id);
                Assert.Equal(0, mine!.CurrentTurn);
            }
        }

        // ---------- 12. 目录 / 裂隙清剿 ----------
        [Fact]
        public async Task Catalog_PutsRiftPurgeFirst_AndRiftRunPrioritizesErrorQuestions()
        {
            var (ctx, conn, svc, user) = Setup();
            using (conn) using (ctx)
            {
                var errorQ = await ctx.Questions.FirstAsync();
                ctx.ErrorItems.Add(new ErrorItem { UserId = user.Id, QuestionId = errorQ.Id, UserWrongAnswer = "B", IsMastered = false });
                await ctx.SaveChangesAsync();

                var catalog = await svc.GetBossCatalogAsync(user.Id);
                Assert.NotEmpty(catalog);
                Assert.True(catalog[0].IsRiftPurge);
                Assert.Equal("数学", catalog[0].Subject);
                Assert.Equal(30, catalog[0].StarDustBonusPercent);
                Assert.Contains(catalog, m => !m.IsRiftPurge && m.Category == "函数");

                var (ok, _, state) = await svc.StartBossRunAsync(user.Id, "数学", "错题裂隙清剿", GameRunMode.RiftPurge);
                Assert.True(ok);
                var run = await ctx.GameRunSessions.AsNoTracking().FirstAsync(r => r.Id == state!.RunId);
                Assert.Contains(errorQ.Id.ToString(), run.QuestionIdsJson, StringComparison.OrdinalIgnoreCase);
            }
        }

        [Fact]
        public async Task StartRun_WithoutQuestions_FailsGracefully()
        {
            var (ctx, conn, svc, user) = Setup(questionCount: 0);
            using (conn) using (ctx)
            {
                var (ok, msg, state) = await svc.StartBossRunAsync(user.Id, "数学", "函数");
                Assert.False(ok);
                Assert.Null(state);
                Assert.False(string.IsNullOrWhiteSpace(msg));
            }
        }

        // ---------- 13. 双库建表幂等 ----------
        [Fact]
        public async Task DbInitializer_IsIdempotent_AndObservatoryTablesAndColumnsExist()
        {
            var (ctx, conn) = TestDbContextFactory.CreateInMemoryContext();
            using (conn) using (ctx)
            {
                DbInitializer.Initialize(ctx);
                DbInitializer.Initialize(ctx);

                Assert.True(await ctx.GameRunSessions.CountAsync() >= 0);
                Assert.True(await ctx.UserStarNodeProgresses.CountAsync() >= 0);
                Assert.True(await ctx.UserUnlockItems.CountAsync() >= 0);
                var admin = await ctx.Users.AsNoTracking().FirstAsync(u => u.Role == UserRole.SuperAdmin);
                Assert.True(admin.StarDust >= 0);
                Assert.Equal("vega_default", admin.EquippedNavigatorId);
            }
        }
    }
}
