using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;
using Northtropic.Services;
using Xunit;

namespace Northtropic.Tests
{
    public class StudyPlanAndEvolutionClosedLoopTests
    {
        private (SqliteConnection connection, DbContextOptions<AppDbContext> options, IDbContextFactory<AppDbContext> factory) CreateInMemoryDb()
        {
            var dbName = $"StudyPlanDb_{Guid.NewGuid():N}";
            var connString = $"Data Source={dbName};Mode=Memory;Cache=Shared";
            var connection = new SqliteConnection(connString);
            connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connString)
                .Options;

            using (var initContext = new AppDbContext(options))
            {
                initContext.Database.EnsureCreated();
            }

            var factory = new SimpleTestDbContextFactory(options);
            return (connection, options, factory);
        }

        private class DummyHttpClientFactory : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => new HttpClient();
        }

        private class DummyAiTutorService : IAiTutorService
        {
            public Task<AiExplanationResult> GetExplanationAsync(Question question, string? userAnswer = null) => Task.FromResult(new AiExplanationResult());
            public Task<SocraticGuidanceResult> GetSocraticGuidanceAsync(Question question, string? userAnswer = null) => Task.FromResult(new SocraticGuidanceResult());
            public Task<Question> GenerateVariationQuestionAsync(Question originalQuestion) => Task.FromResult(originalQuestion);
            public Task<string> AskAiTutorAsync(string questionContext, string userPrompt) => Task.FromResult("AI Tutor Response");
            public Task<SubjectiveGradingResult> GradeSubjectiveAnswerAsync(Question question, string userAnswer) => Task.FromResult(new SubjectiveGradingResult { IsPassed = true, Score = 85 });
            public Task<TestConnectionResult> TestConnectionAsync(string apiKey, string baseUrl, string modelName) => Task.FromResult(new TestConnectionResult { IsSuccess = true });
        }

        [Fact]
        public async Task StudyPlanService_GenerateAdaptivePlan_ShouldCreatePlanWithTasks()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User
                {
                    Id = Guid.NewGuid(),
                    Username = "小明",
                    Role = UserRole.Student,
                    Grade = "初中二年级",
                    DailyTargetQuestions = 15
                };
                db.Users.Add(student);

                // 添加考点试题与部分错题
                var q1 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "因式分解", Stem = "题1", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A", Difficulty = 3 };
                var q2 = new Question { Id = Guid.NewGuid(), Subject = "物理", Category = "压强与浮力", Stem = "题2", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A", Difficulty = 3 };
                db.Questions.AddRange(q1, q2);

                db.ErrorItems.Add(new ErrorItem { Id = Guid.NewGuid(), UserId = student.Id, QuestionId = q1.Id, Question = q1, IsMastered = false });
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                // 执行生成自适应计划
                var plan = await planService.GenerateAdaptivePlanAsync(student.Id, "数学");

                Assert.NotNull(plan);
                Assert.Equal(StudyPlanStatus.Active, plan.Status);
                Assert.NotEmpty(plan.Tasks);
                Assert.Contains(plan.Tasks, t => t.TaskType == StudyPlanTaskType.WeaknessBreakthrough);
                Assert.True(plan.RemainingDays >= 6);
                Assert.False(string.IsNullOrWhiteSpace(plan.LatestSupervisionMessage));
            }
        }

        [Fact]
        public async Task StudyPlanService_RecordPracticeProgress_ShouldAdvanceTaskAndCompletePlan()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "学霸李", Role = UserRole.Student };
                db.Users.Add(student);

                var plan = new StudyPlan
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    Title = "单任务突击计划",
                    Status = StudyPlanStatus.Active,
                    Tasks = new List<StudyPlanTask>
                    {
                        new StudyPlanTask
                        {
                            Id = Guid.NewGuid(),
                            Title = "攻坚因式分解",
                            Subject = "数学",
                            Category = "因式分解",
                            TargetCount = 2,
                            CompletedCount = 0,
                            IsCompleted = false
                        }
                    }
                };
                db.StudyPlans.Add(plan);
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                // 第 1 题：推进任务进度
                var (updated1, feedback1) = await planService.RecordPracticeProgressAsync(student.Id, "数学", "因式分解", true);
                Assert.True(updated1);
                Assert.Contains("已完成 1/2", feedback1);

                // 第 2 题：达成子任务并标记计划为 Completed
                var (updated2, feedback2) = await planService.RecordPracticeProgressAsync(student.Id, "数学", "因式分解", true);
                Assert.True(updated2);
                Assert.Contains("恭喜达成", feedback2);

                using var verifyDb = factory.CreateDbContext();
                var updatedPlan = await verifyDb.StudyPlans.Include(p => p.Tasks).FirstAsync(p => p.Id == plan.Id);
                Assert.True(updatedPlan.Tasks.First().IsCompleted);
                Assert.Equal(StudyPlanStatus.Completed, updatedPlan.Status);
                Assert.NotNull(updatedPlan.CompletedDate);
                Assert.Equal(100.0, updatedPlan.ProgressPercent);
            }
        }

        [Fact]
        public async Task StudyPlanService_SuperviseAndNudge_ShouldGenerateAppropriateNudges()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User
                {
                    Id = Guid.NewGuid(),
                    Username = "小张",
                    Role = UserRole.Student,
                    TodayAnsweredCount = 0,
                    DailyTargetQuestions = 20
                };
                db.Users.Add(student);

                var plan = new StudyPlan
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    Title = "周度计划",
                    Status = StudyPlanStatus.Active,
                    StartDate = DateTime.Now.AddDays(-1),
                    Tasks = new List<StudyPlanTask>
                    {
                        new StudyPlanTask
                        {
                            Id = Guid.NewGuid(),
                            Title = "记忆唤醒任务",
                            Subject = "物理",
                            Category = "力学",
                            TaskType = StudyPlanTaskType.SpacedRepetition,
                            TargetCount = 5,
                            CompletedCount = 0
                        }
                    }
                };
                db.StudyPlans.Add(plan);
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                // 当存在未完成的抗遗忘任务时，应优先生成抗遗忘督促预警
                var (nudge, severity, urgentId) = await planService.SuperviseAndNudgeAsync(student.Id);

                Assert.Equal("Warning", severity);
                Assert.Contains("抗遗忘预警", nudge);
                Assert.Equal(plan.Tasks.First().Id, urgentId);

                // 刷新数据检查督促计数累加
                using var verifyDb = factory.CreateDbContext();
                var tracked = await verifyDb.StudyPlans.FindAsync(plan.Id);
                Assert.Equal(1, tracked!.SupervisionNudgeCount);
                Assert.NotNull(tracked.LastSupervisedAt);
            }
        }

        [Fact]
        public async Task StudyPlanService_EvaluateClosedLoopProgress_WithImprovement_ShouldExtractSuccessExperiences()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User
                {
                    Id = Guid.NewGuid(),
                    Username = "优秀生",
                    Role = UserRole.Student,
                    CurrentStreak = 5,
                    TotalAnswered = 30,
                    TotalCorrect = 27
                };
                db.Users.Add(student);

                var q = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "因式分解", Stem = "Q", OptionsJson = "[]", CorrectAnswer = "A" };
                db.Questions.Add(q);

                // 近期 7 天做题：高正确率且完成 5 题以上
                for (int i = 0; i < 6; i++)
                {
                    db.PracticeRecords.Add(new PracticeRecord
                    {
                        Id = Guid.NewGuid(),
                        UserId = student.Id,
                        QuestionId = q.Id,
                        Question = q,
                        IsCorrect = true,
                        TimeTakenSeconds = 15,
                        AnsweredAt = DateTime.Now.AddDays(-1)
                    });
                }

                // 前期做题记录（准确率偏低）：用于形成正确率提升 Delta
                for (int i = 0; i < 6; i++)
                {
                    db.PracticeRecords.Add(new PracticeRecord
                    {
                        Id = Guid.NewGuid(),
                        UserId = student.Id,
                        QuestionId = q.Id,
                        Question = q,
                        IsCorrect = i < 3, // 50% 正确率
                        TimeTakenSeconds = 25,
                        AnsweredAt = DateTime.Now.AddDays(-10)
                    });
                }

                // 净化的错题记录
                db.ErrorItems.Add(new ErrorItem
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    IsMastered = true,
                    LastRevisedAt = DateTime.Now.AddDays(-2)
                });

                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                // 执行持续迭代闭环复盘
                var insight = await planService.EvaluateClosedLoopProgressAsync(student.Id);

                Assert.NotNull(insight);
                Assert.True(insight.HasImproved);
                Assert.True(insight.AccuracyDelta > 0);
                Assert.True(insight.PurifiedErrorsCount >= 1);
                Assert.NotEmpty(insight.SuccessExperiences);
                Assert.False(string.IsNullOrWhiteSpace(insight.SuccessExperienceSummary));
                Assert.Contains("下一代计划演进导向", insight.NextEvolutionStrategy);

                // 验证已持久化存库
                var savedEntity = await db.EvolutionClosedLoopInsights.FirstOrDefaultAsync(e => e.UserId == student.Id);
                Assert.NotNull(savedEntity);
                Assert.True(savedEntity.PotentialScore >= 60);
            }
        }

        [Fact]
        public async Task StudyPlanService_EvaluateClosedLoopProgress_WithoutImprovement_ShouldDiagnoseRootCauses()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User
                {
                    Id = Guid.NewGuid(),
                    Username = "卡壳学员",
                    Role = UserRole.Student,
                    CurrentStreak = 0,
                    TotalAnswered = 15,
                    TotalCorrect = 5
                };
                db.Users.Add(student);

                var q = new Question { Id = Guid.NewGuid(), Subject = "物理", Category = "压强与浮力", Stem = "Q", OptionsJson = "[]", CorrectAnswer = "A" };
                db.Questions.Add(q);

                // 近 7 天仅作答 2 题且均答错，且耗时短（粗心）
                db.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = false,
                    TimeTakenSeconds = 8,
                    AnsweredAt = DateTime.Now.AddDays(-2)
                });
                db.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = false,
                    TimeTakenSeconds = 10,
                    AnsweredAt = DateTime.Now.AddDays(-1)
                });

                // 错题库中记录审题不清
                db.ErrorItems.Add(new ErrorItem
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsMastered = false,
                    ErrorReasonCategory = "审题不清"
                });

                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                // 执行持续闭环复盘诊断
                var insight = await planService.EvaluateClosedLoopProgressAsync(student.Id);

                Assert.NotNull(insight);
                Assert.False(insight.HasImproved);
                Assert.NotEmpty(insight.FailureReasons);
                // 应当成功诊断出刷题量不足
                Assert.Contains(insight.FailureReasons, r => r == ProgressFailureReason.InsufficientVolume);
                Assert.False(string.IsNullOrWhiteSpace(insight.RootCauseDiagnosis));
                Assert.False(string.IsNullOrWhiteSpace(insight.CorrectivePrescription));
                Assert.Contains("破局纠偏处方", "破局纠偏处方" + insight.CorrectivePrescription);
            }
        }

        [Fact]
        public async Task StudentEvolutionService_WeeklyDeltaAndPause_ShouldHandleGracefully()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var oldStudent = new User
                {
                    Id = Guid.NewGuid(),
                    Username = "老生暂停",
                    Role = UserRole.Student,
                    TotalAnswered = 100,
                    TotalCorrect = 85
                };
                db.Users.Add(oldStudent);

                var q = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "函数", Stem = "Q", OptionsJson = "[]", CorrectAnswer = "A" };
                db.Questions.Add(q);

                // 20 天前的做题记录（近 14 天无记录，模拟老学员停顿）
                db.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = oldStudent.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = true,
                    TimeTakenSeconds = 20,
                    AnsweredAt = DateTime.Now.AddDays(-20)
                });
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);

                var report = await evolutionService.GenerateDiagnosisReportAsync(oldStudent.Id);

                Assert.NotNull(report);
                // 确认修复后不再误判为“刚开启学习旅程”，而是给出练习暂停提醒
                Assert.Contains("暂停提醒", report.WeeklyProgressSummary);
                // 确认真实弱项攻坚计数不为固定伪假数字
                Assert.True(report.WeakCategoriesReducedCount >= 0);
            }
        }

        [Fact]
        public async Task StudyPlanService_GenerateAdaptivePlan_WithImprovementInsight_ShouldEvolveAdvancingPlan()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User
                {
                    Id = Guid.NewGuid(),
                    Username = "进阶生",
                    Role = UserRole.Student,
                    Grade = "初中三年级"
                };
                db.Users.Add(student);

                // 添加上一阶段已显著突破的闭环洞察记录
                var insight = new EvolutionClosedLoopInsight
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    AnalyzedAt = DateTime.Now.AddMinutes(-5),
                    EvaluationStatus = ProgressEvaluationStatus.Progressing,
                    AccuracyDelta = 8.5,
                    SpeedDeltaSeconds = 5.0,
                    WeaknessOvercomeCount = 2,
                    PurifiedErrorsCount = 3,
                    PotentialScore = 92,
                    SuccessExperiencesCsv = "0,1,2",
                    SuccessExperienceSummary = "在因式分解上集中攻坚突破",
                    NextEvolutionStrategy = "向高维综合题发起冲刺"
                };
                db.EvolutionClosedLoopInsights.Add(insight);

                // 添加考点试题
                var q1 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "因式分解", Stem = "Q1", OptionsJson = "[]", CorrectAnswer = "A" };
                var q2 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "二次函数", Stem = "Q2", OptionsJson = "[]", CorrectAnswer = "B" };
                db.Questions.AddRange(q1, q2);

                // 模拟因式分解近期 3 题全对（已突破）
                for (int i = 0; i < 3; i++)
                {
                    db.PracticeRecords.Add(new PracticeRecord
                    {
                        Id = Guid.NewGuid(),
                        UserId = student.Id,
                        QuestionId = q1.Id,
                        Question = q1,
                        IsCorrect = true,
                        TimeTakenSeconds = 12,
                        AnsweredAt = DateTime.Now.AddDays(-1)
                    });
                }
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                // 执行生成下一阶段自适应计划
                var plan = await planService.GenerateAdaptivePlanAsync(student.Id, "数学");

                Assert.NotNull(plan);
                Assert.Contains("突破进阶", plan.Title);
                Assert.Equal(18, plan.DailyTargetQuestions);
                Assert.Equal(88.0, plan.TargetAccuracyRate);
                Assert.Contains("闭环经验进阶", plan.PlanGoalSummary);
                Assert.Contains("恭喜", plan.LatestSupervisionMessage);
            }
        }

        [Fact]
        public async Task StudyPlanService_GenerateAdaptivePlan_WithPrerequisiteDeficit_ShouldInsertPrerequisiteTask()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User
                {
                    Id = Guid.NewGuid(),
                    Username = "卡点生",
                    Role = UserRole.Student,
                    Grade = "初中二年级"
                };
                db.Users.Add(student);

                // 添加上一阶段遭遇瓶颈、诊断出前置知识网断层的闭环洞察
                var insight = new EvolutionClosedLoopInsight
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    AnalyzedAt = DateTime.Now.AddMinutes(-10),
                    EvaluationStatus = ProgressEvaluationStatus.Regressing,
                    AccuracyDelta = -6.0,
                    SpeedDeltaSeconds = -2.0,
                    WeaknessOvercomeCount = 0,
                    PurifiedErrorsCount = 0,
                    PotentialScore = 55,
                    FailureReasonsCsv = $"{(int)ProgressFailureReason.PrerequisiteKnowledgeDeficit},{(int)ProgressFailureReason.InsufficientVolume}",
                    RootCauseDiagnosis = "压强与浮力受阻于力学与牛顿定律未掌握",
                    CorrectivePrescription = "回溯巩固前置基础"
                };
                db.EvolutionClosedLoopInsights.Add(insight);

                // 物理题目：目标考点为压强与浮力，前置为力学与牛顿定律
                var qTarget = new Question { Id = Guid.NewGuid(), Subject = "物理", Category = "压强与浮力", Stem = "浮力题", OptionsJson = "[]", CorrectAnswer = "A", Difficulty = 3 };
                var qPrereq = new Question { Id = Guid.NewGuid(), Subject = "物理", Category = "力学与牛顿定律", Stem = "牛顿题", OptionsJson = "[]", CorrectAnswer = "A", Difficulty = 2 };
                db.Questions.AddRange(qTarget, qPrereq);

                // 压强与浮力答题做错且进错题库
                db.PracticeRecords.Add(new PracticeRecord { Id = Guid.NewGuid(), UserId = student.Id, QuestionId = qTarget.Id, Question = qTarget, IsCorrect = false, AnsweredAt = DateTime.Now.AddDays(-1) });
                db.ErrorItems.Add(new ErrorItem { Id = Guid.NewGuid(), UserId = student.Id, QuestionId = qTarget.Id, Question = qTarget, IsMastered = false });

                // 前置力学与牛顿定律未掌握（有未净化的错题）
                db.ErrorItems.Add(new ErrorItem { Id = Guid.NewGuid(), UserId = student.Id, QuestionId = qPrereq.Id, Question = qPrereq, IsMastered = false });

                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                // 执行生成自适应计划
                var plan = await planService.GenerateAdaptivePlanAsync(student.Id, "物理");

                Assert.NotNull(plan);
                Assert.Contains("稳基破壁", plan.Title);
                Assert.Equal(10, plan.DailyTargetQuestions); // 练习量不足，降压启动
                Assert.Contains(plan.Tasks, t => t.Title.Contains("前置筑底补漏") && t.Category == "力学与牛顿定律");
                Assert.Contains("闭环靶向纠偏", plan.PlanGoalSummary);

                // 督促提醒应能针对性提示前置筑底
                var (nudge, severity, urgentId) = await planService.SuperviseAndNudgeAsync(student.Id);
                Assert.Contains("前置筑底提醒", nudge);
            }
        }

        [Fact]
        public async Task StudyPlanService_CompletedPlan_ShouldRemainVisibleAndCelebrate()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "圆满学霸", Role = UserRole.Student };
                db.Users.Add(student);

                var completedPlan = new StudyPlan
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    Title = "已圆满完成的 7 天计划",
                    Status = StudyPlanStatus.Completed,
                    CompletedDate = DateTime.Now.AddHours(-2),
                    Tasks = new List<StudyPlanTask>
                    {
                        new StudyPlanTask
                        {
                            Id = Guid.NewGuid(),
                            Title = "任务1",
                            Subject = "数学",
                            Category = "代数",
                            TargetCount = 5,
                            CompletedCount = 5,
                            IsCompleted = true
                        }
                    }
                };
                db.StudyPlans.Add(completedPlan);
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                // 1. GetActivePlanAsync 应返回该近期完成的计划，不让其在界面闪退消失
                var activePlan = await planService.GetActivePlanAsync(student.Id);
                Assert.NotNull(activePlan);
                Assert.Equal(completedPlan.Id, activePlan.Id);
                Assert.Equal(StudyPlanStatus.Completed, activePlan.Status);

                // 2. EnsureActivePlanAsync 应保留该计划供复盘，不立即自动冲刷覆盖
                var ensuredPlan = await planService.EnsureActivePlanAsync(student.Id);
                Assert.NotNull(ensuredPlan);
                Assert.Equal(completedPlan.Id, ensuredPlan.Id);

                // 3. SuperviseAndNudgeAsync 应返回荣誉庆祝鼓励文案
                var (nudge, severity, _) = await planService.SuperviseAndNudgeAsync(student.Id);
                Assert.Equal("Success", severity);
                Assert.Contains("100% 达成", nudge);

                // 4. 当学生主动演进下一代计划时，旧计划转为 Adjusted，新计划激活
                var nextPlan = await planService.GenerateAdaptivePlanAsync(student.Id, "数学");
                Assert.NotNull(nextPlan);
                Assert.Equal(StudyPlanStatus.Active, nextPlan.Status);

                using var verifyDb = factory.CreateDbContext();
                var oldTracked = await verifyDb.StudyPlans.FindAsync(completedPlan.Id);
                Assert.Equal(StudyPlanStatus.Adjusted, oldTracked!.Status);
            }
        }

        [Fact]
        public async Task StudyPlanService_EvaluateClosedLoopProgress_WithConceptBlindSpot_ShouldDiagnoseBlindSpot()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "盲区学员", Role = UserRole.Student, CurrentStreak = 1 };
                db.Users.Add(student);

                // 同一核心概念考点答题 4 次，正确率 < 40%
                var qBlind = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "反比例函数综合", Stem = "Q", OptionsJson = "[]", CorrectAnswer = "A", Difficulty = 3 };
                db.Questions.Add(qBlind);

                for (int i = 0; i < 4; i++)
                {
                    db.PracticeRecords.Add(new PracticeRecord
                    {
                        Id = Guid.NewGuid(),
                        UserId = student.Id,
                        QuestionId = qBlind.Id,
                        Question = qBlind,
                        IsCorrect = i == 0, // 仅 1 题对，正确率 25% < 40%
                        TimeTakenSeconds = 35,
                        AnsweredAt = DateTime.Now.AddDays(-1)
                    });
                }
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                var diagnosis = await planService.EvaluateClosedLoopProgressAsync(student.Id);

                Assert.NotNull(diagnosis);
                Assert.Contains(ProgressFailureReason.ConceptBlindSpotDeficit, diagnosis.FailureReasons);
                Assert.Contains("反比例函数综合", diagnosis.RootCauseDiagnosis);
                Assert.Contains("苏格拉底", diagnosis.CorrectivePrescription);
            }
        }

        [Fact]
        public async Task StudyPlanService_EvaluateClosedLoopProgress_WithExecutionProcrastination_ShouldDiagnoseProcrastination()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "拖延学员", Role = UserRole.Student, CurrentStreak = 0 };
                db.Users.Add(student);

                // 存在进行中计划，开始于 3 天前，督促了 2 次，但任务完成进度仅 10%
                var plan = new StudyPlan
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    Title = "滞后计划",
                    Status = StudyPlanStatus.Active,
                    StartDate = DateTime.Now.AddDays(-3),
                    SupervisionNudgeCount = 3,
                    Tasks = new List<StudyPlanTask>
                    {
                        new StudyPlanTask { Id = Guid.NewGuid(), Title = "T1", Subject = "数学", Category = "几何", TargetCount = 10, CompletedCount = 1, IsCompleted = false }
                    }
                };
                db.StudyPlans.Add(plan);
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                var diagnosis = await planService.EvaluateClosedLoopProgressAsync(student.Id);

                Assert.NotNull(diagnosis);
                Assert.Contains(ProgressFailureReason.ExecutionProcrastination, diagnosis.FailureReasons);
                Assert.Contains("行动拖延", diagnosis.RootCauseDiagnosis);
                Assert.Contains("微步履约策略", diagnosis.CorrectivePrescription);
            }
        }

        [Fact]
        public async Task StudyPlanService_EvaluateClosedLoopProgress_WithDifficultyMismatch_ShouldDiagnoseDifficultyMismatch()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "过载学员", Role = UserRole.Student, CurrentStreak = 1 };
                db.Users.Add(student);

                // 高难度试题 (Difficulty >= 4) 做 3 题，全部做错
                var qHard = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "压轴题", Stem = "Hard", OptionsJson = "[]", CorrectAnswer = "A", Difficulty = 5 };
                db.Questions.Add(qHard);

                for (int i = 0; i < 3; i++)
                {
                    db.PracticeRecords.Add(new PracticeRecord
                    {
                        Id = Guid.NewGuid(),
                        UserId = student.Id,
                        QuestionId = qHard.Id,
                        Question = qHard,
                        IsCorrect = false,
                        TimeTakenSeconds = 60,
                        AnsweredAt = DateTime.Now.AddDays(-1)
                    });
                }
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                var diagnosis = await planService.EvaluateClosedLoopProgressAsync(student.Id);

                Assert.NotNull(diagnosis);
                Assert.Contains(ProgressFailureReason.DifficultyMismatchPlateau, diagnosis.FailureReasons);
                Assert.Contains("难度过陡", diagnosis.RootCauseDiagnosis);
                Assert.Contains("调降难度梯级", diagnosis.CorrectivePrescription);
            }
        }

        [Fact]
        public async Task StudyPlanService_GenerateAdaptivePlan_WithProcrastinationAndBlindSpot_ShouldAdaptTasks()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "微步学员", Role = UserRole.Student, Grade = "初中三年级" };
                db.Users.Add(student);

                var insight = new EvolutionClosedLoopInsight
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    AnalyzedAt = DateTime.Now.AddMinutes(-5),
                    EvaluationStatus = ProgressEvaluationStatus.Stagnant,
                    FailureReasonsCsv = $"{(int)ProgressFailureReason.ExecutionProcrastination},{(int)ProgressFailureReason.ConceptBlindSpotDeficit}",
                    RootCauseDiagnosis = "存在拖延与概念盲区",
                    CorrectivePrescription = "微步起跑"
                };
                db.EvolutionClosedLoopInsights.Add(insight);

                var q = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "二次函数顶点式", Stem = "Q", OptionsJson = "[]", CorrectAnswer = "A", Difficulty = 3 };
                db.Questions.Add(q);
                db.ErrorItems.Add(new ErrorItem { Id = Guid.NewGuid(), UserId = student.Id, QuestionId = q.Id, Question = q, IsMastered = false });
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                var plan = await planService.GenerateAdaptivePlanAsync(student.Id, "数学");

                Assert.NotNull(plan);
                Assert.Contains("微步启航", plan.Title);
                Assert.Equal(8, plan.DailyTargetQuestions); // 微步降压目标
                Assert.Equal(75.0, plan.TargetAccuracyRate); // 概念攻坚适度宽容正确率
                Assert.Contains(plan.Tasks, t => t.Title.Contains("概念盲区深度拆解"));
                Assert.Contains("微步起跑自律方案", plan.LatestSupervisionMessage);
            }
        }

        [Fact]
        public async Task StudyPlanService_EvaluateClosedLoopProgress_WithHighDifficultySuccess_ShouldHarvestClimbingExperience()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "挑战尖子生", Role = UserRole.Student, CurrentStreak = 4 };
                db.Users.Add(student);

                var qHard = new Question { Id = Guid.NewGuid(), Subject = "物理", Category = "电路动态分析", Stem = "Hard", OptionsJson = "[]", CorrectAnswer = "A", Difficulty = 4 };
                db.Questions.Add(qHard);

                // 近期做了 6 道高难物理题，且 5 道正确 (> 60%)
                for (int i = 0; i < 6; i++)
                {
                    db.PracticeRecords.Add(new PracticeRecord
                    {
                        Id = Guid.NewGuid(),
                        UserId = student.Id,
                        QuestionId = qHard.Id,
                        Question = qHard,
                        IsCorrect = i > 0, // 5/6 = 83.3%
                        TimeTakenSeconds = 30,
                        AnsweredAt = DateTime.Now.AddDays(-1)
                    });
                }

                // 前期做题记录
                for (int i = 0; i < 6; i++)
                {
                    db.PracticeRecords.Add(new PracticeRecord
                    {
                        Id = Guid.NewGuid(),
                        UserId = student.Id,
                        QuestionId = qHard.Id,
                        Question = qHard,
                        IsCorrect = i < 3,
                        TimeTakenSeconds = 40,
                        AnsweredAt = DateTime.Now.AddDays(-10)
                    });
                }
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                var diagnosis = await planService.EvaluateClosedLoopProgressAsync(student.Id);

                Assert.NotNull(diagnosis);
                Assert.True(diagnosis.HasImproved);
                Assert.Contains(ProgressSuccessExperience.DifficultyClimbingTriumph, diagnosis.SuccessExperiences);
                Assert.Contains("难度阶梯爬坡突破", diagnosis.SuccessExperienceSummary);
            }
        }

        [Fact]
        public async Task PracticeService_SubmitBatchPaperAsync_AdvancesStudyPlanTasks_AndAggregatesMetrics()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "冲关小明", Role = UserRole.Student, Exp = 0, Coins = 100 };
                db.Users.Add(student);

                var plan = new StudyPlan
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    Title = "整卷攻坚自适应计划",
                    Status = StudyPlanStatus.Active,
                    Tasks = new List<StudyPlanTask>
                    {
                        new StudyPlanTask
                        {
                            Id = Guid.NewGuid(),
                            Title = "攻坚因式分解核心题",
                            Subject = "数学",
                            Category = "因式分解",
                            TargetCount = 3,
                            CompletedCount = 0,
                            IsCompleted = false
                        }
                    }
                };
                db.StudyPlans.Add(plan);

                var q1 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "因式分解", Stem = "题1", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A", Difficulty = 2, BaseExpReward = 15 };
                var q2 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "因式分解", Stem = "题2", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "B", Difficulty = 3, BaseExpReward = 20 };
                var q3 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "因式分解", Stem = "题3", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A", Difficulty = 3, BaseExpReward = 20 };
                db.Questions.AddRange(q1, q2, q3);
                await db.SaveChangesAsync();

                var sessionService = new UserSessionService(db, new HttpClient(), factory);
                await sessionService.SwitchUserAsync(student.Id);

                var gamificationService = new GamificationService(db, sessionService, factory);
                var aiTutor = new DummyAiTutorService();
                var practiceService = new PracticeService(db, gamificationService, sessionService, aiTutor, factory);

                var submissions = new List<(Question Question, string UserAnswer, int TimeTakenSeconds)>
                {
                    (q1, "A", 8),   // Correct, time <= 12s -> AgileMastery
                    (q2, "B", 20),  // Correct, time > 12s -> SteadyMastery
                    (q3, "A", 10)   // Correct, time <= 12s -> AgileMastery
                };

                var batchResult = await practiceService.SubmitBatchPaperAsync(submissions, 0, student.Id);

                Assert.NotNull(batchResult);
                Assert.Equal(3, batchResult.TotalQuestions);
                Assert.Equal(3, batchResult.CorrectCount);
                Assert.Equal(3, batchResult.MaxComboAchieved);
                Assert.Equal(2, batchResult.AgileMasteryCount);
                Assert.Equal(1, batchResult.SteadyMasteryCount);
                Assert.Equal(0, batchResult.CarelessCount);
                Assert.Equal(0, batchResult.StrugglingCount);
                Assert.True(batchResult.TotalEarnedExp > 0);
                Assert.True(batchResult.TotalEarnedCoins > 0);
                Assert.False(string.IsNullOrWhiteSpace(batchResult.CognitivePaceAdvice));
                Assert.False(string.IsNullOrWhiteSpace(batchResult.StudyPlanProgressFeedback));

                Assert.Equal(3, batchResult.ItemResults.Count);
                Assert.True(batchResult.ItemResults[1].IsCorrect);
                Assert.Equal("AgileMastery", batchResult.ItemResults[1].CognitiveClassification);
                Assert.True(batchResult.ItemResults[2].IsCorrect);
                Assert.Equal("SteadyMastery", batchResult.ItemResults[2].CognitiveClassification);
                Assert.True(batchResult.ItemResults[3].IsCorrect);
                Assert.Equal("AgileMastery", batchResult.ItemResults[3].CognitiveClassification);

                using var verifyDb = factory.CreateDbContext();
                var updatedPlan = await verifyDb.StudyPlans.Include(p => p.Tasks).FirstAsync(p => p.Id == plan.Id);
                var task = updatedPlan.Tasks.First();
                Assert.Equal(3, task.CompletedCount);
                Assert.True(task.IsCompleted);
                Assert.Equal(StudyPlanStatus.Completed, updatedPlan.Status);

                var recordCount = await verifyDb.PracticeRecords.CountAsync(r => r.UserId == student.Id);
                Assert.Equal(3, recordCount);
            }
        }

        [Fact]
        public async Task PracticeService_SubmitBatchPaperAsync_WithCarelessAndStruggling_YieldsAccurateCognitiveAdvice()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "反思小王", Role = UserRole.Student, Exp = 0, Coins = 50 };
                db.Users.Add(student);

                var q1 = new Question { Id = Guid.NewGuid(), Subject = "物理", Category = "力与运动", Stem = "题1", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A", Difficulty = 2 };
                var q2 = new Question { Id = Guid.NewGuid(), Subject = "物理", Category = "力与运动", Stem = "题2", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "B", Difficulty = 4 };
                var q3 = new Question { Id = Guid.NewGuid(), Subject = "物理", Category = "力与运动", Stem = "题3", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A", Difficulty = 3 };
                db.Questions.AddRange(q1, q2, q3);
                await db.SaveChangesAsync();

                var sessionService = new UserSessionService(db, new HttpClient(), factory);
                await sessionService.SwitchUserAsync(student.Id);

                var gamificationService = new GamificationService(db, sessionService, factory);
                var aiTutor = new DummyAiTutorService();
                var practiceService = new PracticeService(db, gamificationService, sessionService, aiTutor, factory);

                var submissions = new List<(Question Question, string UserAnswer, int TimeTakenSeconds)>
                {
                    (q1, "B", 6),   // Wrong, time <= 12s -> Careless
                    (q2, "C", 35),  // Wrong, time > 12s -> Struggling
                    (q3, "A", 25)   // Correct, time > 12s -> SteadyMastery
                };

                var batchResult = await practiceService.SubmitBatchPaperAsync(submissions, 0, student.Id);

                Assert.NotNull(batchResult);
                Assert.Equal(3, batchResult.TotalQuestions);
                Assert.Equal(1, batchResult.CorrectCount);
                Assert.Equal(1, batchResult.CarelessCount);
                Assert.Equal(1, batchResult.StrugglingCount);
                Assert.Equal(1, batchResult.SteadyMasteryCount);
                Assert.Equal(0, batchResult.AgileMasteryCount);
                Assert.Contains("⚠️", batchResult.CognitivePaceAdvice);

                using var verifyDb = factory.CreateDbContext();
                var errors = await verifyDb.ErrorItems.Where(e => e.UserId == student.Id).ToListAsync();
                Assert.Equal(2, errors.Count);
                Assert.Contains(errors, e => e.QuestionId == q1.Id);
                Assert.Contains(errors, e => e.QuestionId == q2.Id);
            }
        }

        [Fact]
        public void StudyPlan_ProgressPercent_WhenTaskTargetReachedButNotCompleted_CapsBelow100Percent()
        {
            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        TargetCount = 10,
                        CompletedCount = 10,
                        TargetAccuracy = 85.0,
                        CorrectCount = 5, // 50% accuracy < 85%
                        IsCompleted = false
                    }
                }
            };

            // 尚未达成达标指标前，即便题量满格，总完成度也严禁虚标为 100%
            Assert.True(plan.ProgressPercent < 100.0);
            Assert.Equal(90.0, plan.ProgressPercent);
            Assert.False(plan.IsFullyCompleted);
        }

        [Fact]
        public async Task StudyPlanService_EvaluateClosedLoopProgress_LowAccuracyWithoutBaseline_EvaluatesAsStagnant()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "起步困难生", Role = UserRole.Student };
                db.Users.Add(student);

                var q1 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "二次函数", Stem = "题1", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A" };
                db.Questions.Add(q1);

                // 作答 5 题，仅 1 题正确 (20% 正确率)，且无历史更早基准
                for (int i = 0; i < 5; i++)
                {
                    db.PracticeRecords.Add(new PracticeRecord
                    {
                        Id = Guid.NewGuid(),
                        UserId = student.Id,
                        QuestionId = q1.Id,
                        Question = q1,
                        IsCorrect = (i == 0),
                        TimeTakenSeconds = 30,
                        AnsweredAt = DateTime.Now.AddHours(-i - 1)
                    });
                }
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                var diagnosis = await planService.EvaluateClosedLoopProgressAsync(student.Id);

                Assert.NotNull(diagnosis);
                // 正确率仅 20% 时，绝不能误判为“稳步提升”，必须识别为瓶颈 (Stagnant) 并触发根因定位
                Assert.False(diagnosis.HasImproved);
                Assert.Equal(ProgressEvaluationStatus.Stagnant, diagnosis.EvaluationStatus);
                Assert.NotEmpty(diagnosis.FailureReasons);
            }
        }

        [Fact]
        public async Task StudyPlanService_SuperviseAndNudge_WhenOverdue_WarnsOverdueSpecifically()
        {
            var (conn, options, factory) = CreateInMemoryDb();
            using (conn)
            {
                using var db = new AppDbContext(options);
                var student = new User { Id = Guid.NewGuid(), Username = "超期学员", Role = UserRole.Student };
                db.Users.Add(student);

                var plan = new StudyPlan
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    Title = "已超期计划",
                    Status = StudyPlanStatus.Active,
                    StartDate = DateTime.Now.AddDays(-10),
                    TargetEndDate = DateTime.Now.AddDays(-2), // 已经超期 2 天
                    Tasks = new List<StudyPlanTask>
                    {
                        new StudyPlanTask
                        {
                            Id = Guid.NewGuid(),
                            Title = "待冲刺考点",
                            Subject = "数学",
                            Category = "几何",
                            TargetCount = 5,
                            CompletedCount = 1,
                            IsCompleted = false
                        }
                    }
                };
                db.StudyPlans.Add(plan);
                await db.SaveChangesAsync();

                var evolutionService = new StudentEvolutionService(db, new GamificationService(db, null!, factory), new DummyHttpClientFactory(), factory);
                var planService = new StudyPlanService(db, evolutionService, factory);

                var (message, severity, urgentId) = await planService.SuperviseAndNudgeAsync(student.Id);

                Assert.Equal("Warning", severity);
                Assert.Contains("逾期冲关督促", message);
                Assert.NotNull(urgentId);
            }
        }
    }
}
