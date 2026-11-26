using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;
using Northtropic.Services;
using Xunit;

namespace Northtropic.Tests
{
    public class AdaptiveFakeStudentEvolutionService : IStudentEvolutionService
    {
        public List<string> WeakCategories { get; set; } = new() { "初中物理-浮力与阿基米德原理", "初中物理-杠杆平衡条件" };
        public List<string> MasteredCategories { get; set; } = new() { "初中物理-声音的产生与传播" };

        public Task<List<KnowledgePointMasteryDto>> GetMasteryOverviewAsync(Guid userId, string? subject = null, Guid? requestorUserId = null)
        {
            return Task.FromResult(new List<KnowledgePointMasteryDto>());
        }

        public Task<EvolutionDiagnosisReportDto> GenerateDiagnosisReportAsync(Guid userId, Guid? requestorUserId = null)
        {
            return Task.FromResult(new EvolutionDiagnosisReportDto
            {
                UserId = userId,
                TopWeakCategories = new List<string>(WeakCategories),
                TopMasteredCategories = new List<string>(MasteredCategories),
                OverallMasteryRate = 76.5,
                StarRating = 4,
                AiGrowthAdvice = "重点巩固浮力与阿基米德原理"
            });
        }

        public Task<List<KnowledgePointMasteryDto>> GetPendingSpacedReviewNodesAsync(Guid userId, Guid? requestorUserId = null)
        {
            return Task.FromResult(new List<KnowledgePointMasteryDto>());
        }

        public Task<List<PrerequisiteTraceWarningDto>> TraceWeakPrerequisitesAsync(Guid userId, string subject, string category, Guid? requestorUserId = null)
        {
            return Task.FromResult(new List<PrerequisiteTraceWarningDto>());
        }

        public RootDeficiencyDiagnosisDto? CustomRootDeficiency { get; set; }

        public Task<RootDeficiencyDiagnosisDto?> DiagnoseRootDeficiencyAsync(Guid userId, string subject, string category, Guid? requestorUserId = null)
        {
            return Task.FromResult(CustomRootDeficiency);
        }
    }

    public class AdaptiveStudyPlanClosedLoopEvolutionTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly AppDbContext _context;
        private readonly AdaptiveFakeStudentEvolutionService _evolutionService;
        private readonly StudyPlanService _studyPlanService;

        // 预设测试用户 ID (与系统标准测试种子对齐：管理员 11111111、家长 22222222、学生 33333333)
        private readonly Guid _adminId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private readonly Guid _parentId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private readonly Guid _studentId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private readonly Guid _strangerStudentId = Guid.NewGuid();

        public AdaptiveStudyPlanClosedLoopEvolutionTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            _context = new AppDbContext(options);
            _context.Database.EnsureCreated();

            // EnsureCreated() 已内置管理员(_adminId)、学生(_studentId)、家长(_parentId)与监护人关系种子
            // 仅补全未绑定的陌生学生即可
            if (!_context.Users.Any(u => u.Id == _strangerStudentId))
            {
                _context.Users.Add(new User
                {
                    Id = _strangerStudentId,
                    Username = "陌生学生-李雷",
                    PhoneNumber = "13599998888",
                    Role = UserRole.Student,
                    BindingCode = "STR001"
                });
                _context.SaveChanges();
            }

            _evolutionService = new AdaptiveFakeStudentEvolutionService();
            _studyPlanService = new StudyPlanService(_context, _evolutionService);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        [Fact]
        public async Task GetPlanTaskByIdAsync_OwnerStudent_CanAccess()
        {
            // Arrange
            var plan = await _studyPlanService.EnsureActivePlanAsync(_studentId);
            var task = plan.Tasks.First();

            // Act
            var accessedTask = await _studyPlanService.GetPlanTaskByIdAsync(task.Id, requestorUserId: _studentId);

            // Assert
            Assert.NotNull(accessedTask);
            Assert.Equal(task.Id, accessedTask.Id);
            Assert.Equal(plan.Id, accessedTask.StudyPlanId);
        }

        [Fact]
        public async Task GetPlanTaskByIdAsync_UnauthorizedStrangerStudent_ReturnsNull_PreventingIDOR()
        {
            // Arrange
            var plan = await _studyPlanService.EnsureActivePlanAsync(_studentId);
            var task = plan.Tasks.First();

            // Act: 陌生人李雷尝试越权跨租户访问小明的计划子任务
            var accessedTask = await _studyPlanService.GetPlanTaskByIdAsync(task.Id, requestorUserId: _strangerStudentId);

            // Assert: 必须返回 null，严格保护数据隔离
            Assert.Null(accessedTask);
        }

        [Fact]
        public async Task GetPlanTaskByIdAsync_BoundParent_CanAccess()
        {
            // Arrange: 王家长已绑定极客小明
            var plan = await _studyPlanService.EnsureActivePlanAsync(_studentId);
            var task = plan.Tasks.First();

            // Act: 监护人家长查阅孩子的任务
            var accessedTask = await _studyPlanService.GetPlanTaskByIdAsync(task.Id, requestorUserId: _parentId);

            // Assert
            Assert.NotNull(accessedTask);
            Assert.Equal(task.Id, accessedTask.Id);
        }

        [Fact]
        public async Task GetPlanTaskByIdAsync_SuperAdminOrTeacher_CanAccess()
        {
            // Arrange
            var plan = await _studyPlanService.EnsureActivePlanAsync(_studentId);
            var task = plan.Tasks.First();

            // Act: 超级管理员/教师查阅
            var accessedTask = await _studyPlanService.GetPlanTaskByIdAsync(task.Id, requestorUserId: _adminId);

            // Assert
            Assert.NotNull(accessedTask);
            Assert.Equal(task.Id, accessedTask.Id);
        }

        [Fact]
        public async Task GetPlanTaskByIdAsync_InvalidOrEmptyGuid_ReturnsNull()
        {
            // Act
            var res = await _studyPlanService.GetPlanTaskByIdAsync(Guid.Empty, _studentId);

            // Assert
            Assert.Null(res);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_MatchingSubjectAndCategory_AdvancesTaskProgress()
        {
            // Arrange
            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = _studentId,
                Title = "单元专项突破计划",
                Status = StudyPlanStatus.Active,
                TargetEndDate = DateTime.Now.AddDays(7)
            };
            var targetTask = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "浮力与阿基米德原理突破",
                Subject = "初中物理",
                Category = "浮力与阿基米德原理",
                TargetCount = 2,
                CompletedCount = 0,
                IsCompleted = false
            };
            plan.Tasks.Add(targetTask);
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act 1: 第一次答对该考点
            var (updated1, feedback1) = await _studyPlanService.RecordPracticeProgressAsync(
                _studentId, "初中物理", "浮力与阿基米德原理", isCorrect: true);

            // Assert 1
            Assert.True(updated1);
            Assert.NotNull(feedback1);
            var refreshedTask1 = await _context.StudyPlanTasks.FindAsync(targetTask.Id);
            Assert.NotNull(refreshedTask1);
            Assert.Equal(1, refreshedTask1.CompletedCount);
            Assert.False(refreshedTask1.IsCompleted);

            // Act 2: 第二次答对，达成目标
            var (updated2, feedback2) = await _studyPlanService.RecordPracticeProgressAsync(
                _studentId, "初中物理", "浮力与阿基米德原理", isCorrect: true);

            // Assert 2
            Assert.True(updated2);
            var refreshedTask2 = await _context.StudyPlanTasks.FindAsync(targetTask.Id);
            Assert.NotNull(refreshedTask2);
            Assert.Equal(2, refreshedTask2.CompletedCount);
            Assert.True(refreshedTask2.IsCompleted);
            Assert.NotNull(refreshedTask2.CompletedAt);

            // 整个计划也应判定达成并完成
            var refreshedPlan = await _context.StudyPlans.FindAsync(plan.Id);
            Assert.NotNull(refreshedPlan);
            Assert.Equal(StudyPlanStatus.Completed, refreshedPlan.Status);
            Assert.NotNull(refreshedPlan.CompletedDate);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenStagnant_DiagnosesRootCausesAndPrescriptions()
        {
            // Arrange: 确保无刷题或处于低量未履约状态
            var plan = await _studyPlanService.EnsureActivePlanAsync(_studentId);

            // Act: 评估闭环学情
            var insight = await _studyPlanService.EvaluateClosedLoopProgressAsync(_studentId);

            // Assert
            Assert.NotNull(insight);
            Assert.Equal(_studentId, insight.UserId);
            Assert.False(insight.HasImproved);
            Assert.True(insight.EvaluationStatus == ProgressEvaluationStatus.Stagnant || insight.EvaluationStatus == ProgressEvaluationStatus.Regressing);
            Assert.NotEmpty(insight.FailureReasons);
            Assert.False(string.IsNullOrWhiteSpace(insight.RootCauseDiagnosis));
            Assert.False(string.IsNullOrWhiteSpace(insight.CorrectivePrescription));
            Assert.False(string.IsNullOrWhiteSpace(insight.NextEvolutionStrategy));

            // 检查持久化可读取
            var latestInsight = await _studyPlanService.GetLatestClosedLoopInsightAsync(_studentId, _studentId);
            Assert.NotNull(latestInsight);
            Assert.Equal(insight.EvaluationStatus, latestInsight.EvaluationStatus);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenProgressing_HarvestsSuccessExperiences()
        {
            // Arrange: 注入模拟学生近期的优秀做题记录与已净化错题
            var now = DateTime.Now;
            var testQuestion = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "初中物理",
                Category = "光学基础",
                Stem = "光在真空中传播速度是？",
                Difficulty = 3,
                CreatedByUserId = _adminId
            };
            _context.Questions.Add(testQuestion);

            for (int i = 0; i < 6; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = _studentId,
                    QuestionId = testQuestion.Id,
                    UserAnswer = "3×10^8m/s",
                    IsCorrect = true,
                    TimeTakenSeconds = 15,
                    AnsweredAt = now.AddDays(-1)
                });
            }

            // 添加一条已净化的错题
            _context.ErrorItems.Add(new ErrorItem
            {
                Id = Guid.NewGuid(),
                UserId = _studentId,
                QuestionId = testQuestion.Id,
                IsMastered = true,
                LastRevisedAt = now.AddDays(-1),
                RevisionCount = 3
            });
            await _context.SaveChangesAsync();

            // Act: 评估闭环学情
            var insight = await _studyPlanService.EvaluateClosedLoopProgressAsync(_studentId);

            // Assert
            Assert.NotNull(insight);
            Assert.True(insight.HasImproved);
            Assert.True(insight.EvaluationStatus == ProgressEvaluationStatus.Progressing || insight.EvaluationStatus == ProgressEvaluationStatus.SteadilyImproving);
            Assert.NotEmpty(insight.SuccessExperiences);
            Assert.False(string.IsNullOrWhiteSpace(insight.SuccessExperienceSummary));
            Assert.Contains("下一代计划", insight.NextEvolutionStrategy);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_GeneratesMotivationalNudge_AndIncrementsNudgeCount()
        {
            // Arrange
            var plan = await _studyPlanService.EnsureActivePlanAsync(_studentId);
            int initialCount = plan.SupervisionNudgeCount;

            // Act
            var (nudgeMsg, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(_studentId);

            // Assert
            Assert.False(string.IsNullOrWhiteSpace(nudgeMsg));
            Assert.False(string.IsNullOrWhiteSpace(severity));

            var refreshedPlan = await _studyPlanService.GetActivePlanAsync(_studentId);
            Assert.NotNull(refreshedPlan);
            Assert.Equal(initialCount + 1, refreshedPlan.SupervisionNudgeCount);
            Assert.Equal(nudgeMsg, refreshedPlan.LatestSupervisionMessage);
        }

        [Fact]
        public async Task GetClosedLoopHistoryAsync_ReturnsHistoryList_AndEnforcesMultiTenantSecurity()
        {
            // Arrange
            var now = DateTime.Now;
            _context.EvolutionClosedLoopInsights.AddRange(
                new EvolutionClosedLoopInsight
                {
                    Id = Guid.NewGuid(),
                    UserId = _studentId,
                    AnalyzedAt = now.AddDays(-3),
                    EvaluationStatus = ProgressEvaluationStatus.Progressing,
                    AccuracyDelta = 12.5,
                    SpeedDeltaSeconds = 5.0,
                    WeaknessOvercomeCount = 2,
                    PurifiedErrorsCount = 1,
                    PotentialScore = 88,
                    SuccessExperiencesCsv = "0,1"
                },
                new EvolutionClosedLoopInsight
                {
                    Id = Guid.NewGuid(),
                    UserId = _studentId,
                    AnalyzedAt = now.AddDays(-1),
                    EvaluationStatus = ProgressEvaluationStatus.SteadilyImproving,
                    AccuracyDelta = 5.0,
                    SpeedDeltaSeconds = 2.0,
                    WeaknessOvercomeCount = 1,
                    PurifiedErrorsCount = 0,
                    PotentialScore = 90
                }
            );
            await _context.SaveChangesAsync();

            // Act 1: 学生本人查询历史
            var history = await _studyPlanService.GetClosedLoopHistoryAsync(_studentId, take: 5, requestorUserId: _studentId);

            // Assert 1
            Assert.NotNull(history);
            Assert.Equal(2, history.Count);
            Assert.Equal(ProgressEvaluationStatus.SteadilyImproving, history[0].EvaluationStatus);
            Assert.Equal(ProgressEvaluationStatus.Progressing, history[1].EvaluationStatus);

            // Act 2: 未绑定的陌生学生越权窃取历史
            var unauthorizedHistory = await _studyPlanService.GetClosedLoopHistoryAsync(_studentId, take: 5, requestorUserId: _strangerStudentId);

            // Assert 2: 必须返回空列表，杜绝越权泄露
            Assert.NotNull(unauthorizedHistory);
            Assert.Empty(unauthorizedHistory);
        }

        [Fact]
        public async Task SendParentSupervisionNudgeAsync_WhenAuthorizedParent_UpdatesPlanMessageAndIncrementsNudge()
        {
            // Arrange
            var plan = await _studyPlanService.EnsureActivePlanAsync(_studentId);
            int initialCount = plan.SupervisionNudgeCount;

            // Act: 监护人家长发送温暖鼓励
            var (success, message) = await _studyPlanService.SendParentSupervisionNudgeAsync(
                _parentId, _studentId, "今天完成浮力专项后带你去科技馆！加油冲刺！");

            // Assert
            Assert.True(success);
            Assert.Contains("成功", message);

            var refreshedPlan = await _studyPlanService.GetActivePlanAsync(_studentId);
            Assert.NotNull(refreshedPlan);
            Assert.Equal(initialCount + 1, refreshedPlan.SupervisionNudgeCount);
            Assert.Contains("科技馆", refreshedPlan.LatestSupervisionMessage);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenRecentParentMessageExists_PreservesParentMessage()
        {
            // Arrange
            var plan = await _studyPlanService.EnsureActivePlanAsync(_studentId);
            var (parentSuccess, _) = await _studyPlanService.SendParentSupervisionNudgeAsync(
                _parentId, _studentId, "小明，今晚做完浮力题我们一起拼乐高！");
            Assert.True(parentSuccess);

            // Act: 模拟学生打开首页触发 SuperviseAndNudgeAsync
            var (nudgeMsg, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(_studentId);

            // Assert: 家长寄语必须被保留，不能被系统机器人覆盖
            Assert.Equal("Success", severity);
            Assert.Contains("小明，今晚做完浮力题我们一起拼乐高！", nudgeMsg);
            Assert.NotNull(urgentTaskId);

            var refreshedPlan = await _studyPlanService.GetActivePlanAsync(_studentId);
            Assert.NotNull(refreshedPlan);
            Assert.Contains("小明，今晚做完浮力题我们一起拼乐高！", refreshedPlan.LatestSupervisionMessage);
        }

        [Fact]
        public async Task SendParentSupervisionNudgeAsync_WhenUnauthorizedStranger_Fails()
        {
            // Arrange
            await _studyPlanService.EnsureActivePlanAsync(_studentId);

            // Act: 陌生人李雷尝试发送寄语
            var (success, message) = await _studyPlanService.SendParentSupervisionNudgeAsync(
                _strangerStudentId, _studentId, "恶作剧提醒");

            // Assert
            Assert.False(success);
            Assert.Contains("暂无权限", message);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WithExplicitPlanTaskId_AdvancesTargetTaskDirectly()
        {
            // Arrange
            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = _studentId,
                Title = "多任务靶向计划",
                Status = StudyPlanStatus.Active,
                TargetEndDate = DateTime.Now.AddDays(7)
            };
            var taskA = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "考点A突破",
                Subject = "初中物理",
                Category = "浮力",
                TargetCount = 3,
                CompletedCount = 0
            };
            var taskB = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "考点B突破",
                Subject = "初中物理",
                Category = "浮力",
                TargetCount = 3,
                CompletedCount = 0
            };
            plan.Tasks.Add(taskA);
            plan.Tasks.Add(taskB);
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act: 明确指定针对 taskB 作答
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(
                _studentId, "初中物理", "浮力", isCorrect: true, planTaskId: taskB.Id);

            // Assert
            Assert.True(updated);
            var refA = await _context.StudyPlanTasks.FindAsync(taskA.Id);
            var refB = await _context.StudyPlanTasks.FindAsync(taskB.Id);
            Assert.NotNull(refA);
            Assert.NotNull(refB);
            Assert.Equal(0, refA.CompletedCount);
            Assert.Equal(1, refB.CompletedCount);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenDeadlineApproachingOrPassed_ShouldWarnDeadline()
        {
            // Arrange: 计划已到期/当天到期
            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = _studentId,
                Title = "临期突围计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now.AddDays(-7),
                TargetEndDate = DateTime.Now.Date, // 剩余 0 天
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "冲刺考点",
                        Subject = "数学",
                        Category = "几何",
                        TargetCount = 5,
                        CompletedCount = 1,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (message, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(_studentId);

            // Assert
            Assert.Equal("Warning", severity);
            Assert.Contains("临期决胜突围", message);
            Assert.NotNull(urgentTaskId);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenTargetCountReachedButAccuracyBelowThreshold_ShouldPromptToKeepPushing()
        {
            // Arrange: 目标 2 题，要求正确率 85%
            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = _studentId,
                Title = "高标计划",
                Status = StudyPlanStatus.Active,
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "高难考点",
                        Subject = "数学",
                        Category = "函数综合",
                        TargetCount = 2,
                        CompletedCount = 1,
                        CorrectCount = 0,
                        TargetAccuracy = 85.0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act: 第 2 题答对 (CompletedCount=2, CorrectCount=1, 正确率 50%，未达到 85%)
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(_studentId, "数学", "函数综合", isCorrect: true);

            // Assert
            Assert.True(updated);
            Assert.NotNull(msg);
            Assert.Contains("题量已满", msg);
            Assert.Contains("暂未达到 85%", msg);
            var updatedTask = plan.Tasks.First();
            Assert.False(updatedTask.IsCompleted); // 仍未达标完成
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenFewRecordsWithHighAccuracy_EvaluatesAsSteadilyImproving()
        {
            // Arrange: 新学生只有 2 条练习记录且全部答对
            var freshStudentId = Guid.NewGuid();
            _context.Users.Add(new User
            {
                Id = freshStudentId,
                Username = "起步学霸",
                Role = UserRole.Student,
                Grade = "初中三年级"
            });

            var q = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "二次函数", Stem = "题A", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A" };
            _context.Questions.Add(q);

            _context.PracticeRecords.AddRange(
                new PracticeRecord { Id = Guid.NewGuid(), UserId = freshStudentId, QuestionId = q.Id, Question = q, IsCorrect = true, AnsweredAt = DateTime.Now.AddHours(-1) },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = freshStudentId, QuestionId = q.Id, Question = q, IsCorrect = true, AnsweredAt = DateTime.Now.AddHours(-2) }
            );
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(freshStudentId);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.True(diagnosis.HasImproved);
            Assert.Equal(ProgressEvaluationStatus.SteadilyImproving, diagnosis.EvaluationStatus);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenPlanHasEmptyTasks_NeverPrematurelyCompletesPlan()
        {
            // Arrange
            var emptyTasksPlan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = _studentId,
                Title = "无子任务初始化中计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>() // 0 个任务
            };
            _context.StudyPlans.Add(emptyTasksPlan);
            await _context.SaveChangesAsync();

            // Act: 尝试推进进度，因无任务应安全返回 (false, null)，严禁因空真误标为已完成
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(_studentId, "数学", "几何", isCorrect: true);

            // Assert
            Assert.False(updated);
            Assert.Null(msg);

            var refreshedPlan = await _context.StudyPlans.FindAsync(emptyTasksPlan.Id);
            Assert.NotNull(refreshedPlan);
            Assert.Equal(StudyPlanStatus.Active, refreshedPlan.Status);
            Assert.Null(refreshedPlan.CompletedDate);
        }

        [Fact]
        public async Task GenerateAdaptiveStudyPlanAsync_WhenDeepRootDeficiencyDiagnosed_GeneratesDeepRootTaskAndSupervisesNudge()
        {
            // Arrange: 模拟多跳深层知识病灶 (Depth = 2，跨学科底层考点)
            _evolutionService.CustomRootDeficiency = new RootDeficiencyDiagnosisDto
            {
                TargetSubject = "物理",
                TargetCategory = "初中物理-浮力与阿基米德原理",
                RootSubject = "数学",
                RootCategory = "二元一次方程组与代数推导",
                Depth = 2,
                RootAccuracy = 45.0,
                RootTotalPracticed = 5,
                RootUnmasteredErrors = 2,
                LearningPathRoadmap = new List<string> { "二元一次方程组 -> 浮力公式变形 -> 浮力综合" },
                StrategicAdvice = "底层代数推导薄弱导致公式变形障碍"
            };

            // Act 1: 生成自适应学习计划
            var plan = await _studyPlanService.GenerateAdaptiveStudyPlanAsync(_studentId);

            // Assert 1: 应生成以【深层病灶根基筑底】为前缀的专属攻坚任务
            Assert.NotNull(plan);
            var rootTask = plan.Tasks.FirstOrDefault(t => t.Title.StartsWith("深层病灶根基筑底"));
            Assert.NotNull(rootTask);
            Assert.Equal("数学", rootTask.Subject);
            Assert.Equal("二元一次方程组与代数推导", rootTask.Category);
            Assert.Equal(StudyPlanTaskType.WeaknessBreakthrough, rootTask.TaskType);

            // Act 2: 督促与学习指导
            var (nudgeMsg, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(_studentId);

            // Assert 2: 督促文案应精准包含前置筑底与深层病灶提醒，并锁定该任务为最高优先级
            Assert.NotNull(nudgeMsg);
            Assert.Contains("前置筑底提醒", nudgeMsg);
            Assert.Contains("深层病灶", nudgeMsg);
            Assert.Equal(rootTask.Id, urgentTaskId);
            Assert.Equal("Info", severity);
        }

        [Fact]
        public void TaskProgressPercent_WhenQuotaReached_ButAccuracyUnmet_CapsAt95Percent()
        {
            // Arrange: 题量已达成 (10/10)，但正确率仅 50% 未达标 (目标 80%)，IsCompleted 为 false
            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "函数弱项突破",
                TargetCount = 10,
                CompletedCount = 10,
                CorrectCount = 5,
                TargetAccuracy = 80.0,
                IsCompleted = false
            };

            // Act & Assert: 应被限制封顶在 95%，严禁呈现误导性 100%
            Assert.Equal(95.0, task.TaskProgressPercent);

            // 当正确率满足且标记为已完成时，应完整呈现 100%
            task.CorrectCount = 9;
            task.IsCompleted = true;
            Assert.Equal(100.0, task.TaskProgressPercent);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenZeroRecentCategories_FallbacksNextEvolutionStrategyGracefully()
        {
            // Arrange: 建立无特定考点分类的新学员答题记录
            var freshStudentId = Guid.NewGuid();
            _context.Users.Add(new User
            {
                Id = freshStudentId,
                Username = "无考点新学员",
                PhoneNumber = "13700000000",
                Role = UserRole.Student,
                Grade = "初中一年级"
            });
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(freshStudentId);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.False(string.IsNullOrWhiteSpace(diagnosis.NextEvolutionStrategy));
            Assert.DoesNotContain("基于本周期在  的优异战果", diagnosis.NextEvolutionStrategy);
            Assert.Contains("核心考点稳固与错题净化", diagnosis.NextEvolutionStrategy);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_AccuratelyProfilesCognitivePaceQuadrants()
        {
            // Arrange: 创建不同答题耗时与正确率的做题记录
            var paceStudentId = Guid.NewGuid();
            _context.Users.Add(new User
            {
                Id = paceStudentId,
                Username = "心流节奏学员",
                PhoneNumber = "13700000001",
                Role = UserRole.Student,
                Grade = "初中二年级"
            });

            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "一元二次方程",
                Stem = "测试题1",
                OptionsJson = "[\"A\",\"B\"]",
                CorrectAnswer = "A"
            };
            _context.Questions.Add(q);

            // 4道敏捷心流题 (<=15s 且正确) + 1道急躁粗心题 (<=15s 且错误)
            _context.PracticeRecords.AddRange(
                new PracticeRecord { Id = Guid.NewGuid(), UserId = paceStudentId, QuestionId = q.Id, Question = q, IsCorrect = true, TimeTakenSeconds = 8, AnsweredAt = DateTime.Now.AddHours(-1) },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = paceStudentId, QuestionId = q.Id, Question = q, IsCorrect = true, TimeTakenSeconds = 12, AnsweredAt = DateTime.Now.AddHours(-2) },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = paceStudentId, QuestionId = q.Id, Question = q, IsCorrect = true, TimeTakenSeconds = 10, AnsweredAt = DateTime.Now.AddHours(-3) },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = paceStudentId, QuestionId = q.Id, Question = q, IsCorrect = true, TimeTakenSeconds = 14, AnsweredAt = DateTime.Now.AddHours(-4) },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = paceStudentId, QuestionId = q.Id, Question = q, IsCorrect = false, TimeTakenSeconds = 7, AnsweredAt = DateTime.Now.AddHours(-5) }
            );
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(paceStudentId);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.Equal(4, diagnosis.AgileCount);
            Assert.Equal(1, diagnosis.CarelessCount);
            Assert.Equal("敏捷心流型", diagnosis.DominantPaceStyle);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenCarelessMistakesDominate_ProfilesAsCarelessStyle()
        {
            // Arrange: 创建急躁粗心主导的做题记录 (做题极快但频繁失分)
            var carelessStudentId = Guid.NewGuid();
            _context.Users.Add(new User
            {
                Id = carelessStudentId,
                Username = "急躁粗心学员",
                PhoneNumber = "13700000002",
                Role = UserRole.Student,
                Grade = "初中二年级"
            });

            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "物理",
                Category = "电路分析",
                Stem = "测试题2",
                OptionsJson = "[\"A\",\"B\"]",
                CorrectAnswer = "A"
            };
            _context.Questions.Add(q);

            _context.PracticeRecords.AddRange(
                new PracticeRecord { Id = Guid.NewGuid(), UserId = carelessStudentId, QuestionId = q.Id, Question = q, IsCorrect = false, TimeTakenSeconds = 6, AnsweredAt = DateTime.Now.AddHours(-1) },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = carelessStudentId, QuestionId = q.Id, Question = q, IsCorrect = false, TimeTakenSeconds = 9, AnsweredAt = DateTime.Now.AddHours(-2) },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = carelessStudentId, QuestionId = q.Id, Question = q, IsCorrect = false, TimeTakenSeconds = 8, AnsweredAt = DateTime.Now.AddHours(-3) }
            );
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(carelessStudentId);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.Equal(3, diagnosis.CarelessCount);
            Assert.Equal("急躁粗心型", diagnosis.DominantPaceStyle);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_UnauthorizedRequestor_ThrowsUnauthorizedAccessException()
        {
            // Act & Assert: 陌生未绑定用户越权拉取学生闭环复盘数据，应触发安全红线防护
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _studyPlanService.EvaluateClosedLoopProgressAsync(_studentId, _strangerStudentId));
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenAccuracyDropsSignificantly_EvaluatesAsRegressing_EvenIfSpeedImproved()
        {
            // Arrange: 建立历史高正确率与近期正确率暴跌的做题记录
            var regressingStudentId = Guid.NewGuid();
            _context.Users.Add(new User
            {
                Id = regressingStudentId,
                Username = "下滑学员",
                PhoneNumber = "13700000003",
                Role = UserRole.Student,
                Grade = "初中三年级"
            });

            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "化学",
                Category = "酸碱盐综合",
                Stem = "化学测试题",
                OptionsJson = "[\"A\",\"B\"]",
                CorrectAnswer = "A"
            };
            _context.Questions.Add(q);

            // 历史对照基线：10 天前完成 5 题，全部正确 (100% 正确率，平均用时 30s)
            for (int i = 0; i < 5; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = regressingStudentId,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = true,
                    TimeTakenSeconds = 30,
                    AnsweredAt = DateTime.Now.AddDays(-10).AddHours(i)
                });
            }

            // 近期做题：1 天前完成 5 题，仅 1 题正确 (20% 正确率，降幅 -80%，但用时极快 10s，提速 20s)
            _context.PracticeRecords.Add(new PracticeRecord
            {
                Id = Guid.NewGuid(),
                UserId = regressingStudentId,
                QuestionId = q.Id,
                Question = q,
                IsCorrect = true,
                TimeTakenSeconds = 10,
                AnsweredAt = DateTime.Now.AddDays(-1).AddHours(1)
            });
            for (int i = 2; i <= 5; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = regressingStudentId,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = false,
                    TimeTakenSeconds = 10,
                    AnsweredAt = DateTime.Now.AddDays(-1).AddHours(i)
                });
            }
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(regressingStudentId);

            // Assert: 正确率下滑超过 4% 时，即使速度提升也不得误判为稳步提升，必须定性为出现下滑(Regressing)
            Assert.NotNull(diagnosis);
            Assert.Equal(ProgressEvaluationStatus.Regressing, diagnosis.EvaluationStatus);
            Assert.False(diagnosis.HasImproved);
            Assert.True(diagnosis.AccuracyDelta < -4.0);
            Assert.Contains(ProgressFailureReason.CarelessnessAndSpeed, diagnosis.FailureReasons);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenQuotaFilledButAccuracyPending_ProvidesNearThresholdEncouragement()
        {
            // Arrange: 任务配额达成但正确率逼近目标未完成 (做题 10/10，正确率 80%，目标 85%)
            var sprintStudentId = Guid.NewGuid();
            _context.Users.Add(new User
            {
                Id = sprintStudentId,
                Username = "冲刺学员",
                PhoneNumber = "13700000004",
                Role = UserRole.Student,
                Grade = "初中二年级"
            });

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = sprintStudentId,
                Title = "冲刺达标计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now.AddDays(-1),
                TargetEndDate = DateTime.Now.AddDays(6)
            };
            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "浮力压强冲刺突破",
                Subject = "初中物理",
                Category = "浮力与压强",
                TargetCount = 10,
                CompletedCount = 10,
                CorrectCount = 8, // 80% 正确率，距 85% 仅差 5%（在 10% 缓冲内）
                TargetAccuracy = 85.0,
                IsCompleted = false
            };
            plan.Tasks.Add(task);
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (msg, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(sprintStudentId);

            // Assert
            Assert.NotNull(msg);
            Assert.Contains("临界达标冲刺", msg);
            Assert.Contains("做题配额已达成", msg);
            Assert.Equal("Success", severity);
            Assert.Equal(task.Id, urgentTaskId);
        }

        [Fact]
        public void ProgressPercent_WhenStatusIsCompleted_AlwaysReturns100Percent()
        {
            // Arrange
            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = _studentId,
                Title = "已完结计划",
                Status = StudyPlanStatus.Completed,
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "子任务A",
                        TargetCount = 10,
                        CompletedCount = 8,
                        IsCompleted = false
                    }
                }
            };

            // Act & Assert: 状态为 Completed 时，ProgressPercent 恒定为 100.0%
            Assert.Equal(100.0, plan.ProgressPercent);
        }
    }
}
