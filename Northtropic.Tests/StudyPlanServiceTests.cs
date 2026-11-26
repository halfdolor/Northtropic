using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;
using Northtropic.Services;
using Xunit;

namespace Northtropic.Tests
{
    public class StudyPlanServiceTests : IDisposable
    {
        private readonly AppDbContext _context;
        private readonly Microsoft.Data.Sqlite.SqliteConnection _connection;
        private readonly FakeGamificationService _gamificationService;
        private readonly StudentEvolutionService _evolutionService;
        private readonly StudyPlanService _studyPlanService;

        public StudyPlanServiceTests()
        {
            (_context, _connection) = TestDbContextFactory.CreateInMemoryContext();
            _gamificationService = new FakeGamificationService();
            _evolutionService = new StudentEvolutionService(_context, _gamificationService, new SimpleHttpClientFactory());
            _studyPlanService = new StudyPlanService(_context, _evolutionService, null);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        [Fact]
        public async Task EnsureActivePlanAsync_WhenNoExistingPlan_CreatesAdaptivePlanWithTasks()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "test_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);
            await _context.SaveChangesAsync();

            // Act
            var plan = await _studyPlanService.EnsureActivePlanAsync(student.Id, "数学");

            // Assert
            Assert.NotNull(plan);
            Assert.Equal(student.Id, plan.UserId);
            Assert.Equal(StudyPlanStatus.Active, plan.Status);
            Assert.True(plan.DailyTargetQuestions > 0);
            Assert.True(plan.TargetEndDate > plan.StartDate);
            Assert.NotNull(plan.Tasks);
            Assert.NotEmpty(plan.Tasks);

            // 再次调用 EnsureActivePlanAsync 应当幂等返回已存在的活跃计划
            var existingPlan = await _studyPlanService.EnsureActivePlanAsync(student.Id, "数学");
            Assert.Equal(plan.Id, existingPlan.Id);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_MatchesExactAndSemanticCategory_AdvancesCountAndCompletesTask()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "semantic_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "单元提分计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "攻坚一元一次方程",
                        Subject = "数学",
                        Category = "一元一次方程",
                        TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                        TargetCount = 2,
                        CompletedCount = 0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act 1: 精确考点匹配推进 (1/2)
            var (updated1, msg1) = await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "一元一次方程", true);

            // Assert 1
            Assert.True(updated1);
            Assert.NotNull(msg1);
            var updatedTask = plan.Tasks.First();
            Assert.Equal(1, updatedTask.CompletedCount);
            Assert.False(updatedTask.IsCompleted);

            // Act 2: 知识图谱/语义切词匹配推进 (如 "一元一次方程应用题" 与 "一元一次方程" 概念关联合并)
            var (updated2, msg2) = await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "一元一次方程应用题", true);

            // Assert 2
            Assert.True(updated2);
            Assert.NotNull(msg2);
            Assert.Equal(2, updatedTask.CompletedCount);
            Assert.True(updatedTask.IsCompleted);
            Assert.NotNull(updatedTask.CompletedAt);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenAllTasksCompleted_MarksPlanCompletedAndSetsDate()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "finisher_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "终极冲刺计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "冲刺单项",
                        Subject = "数学",
                        Category = "代数方程与函数",
                        TargetCount = 1,
                        CompletedCount = 0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "代数方程与函数", true);

            // Assert
            Assert.True(updated);
            Assert.Contains("圆满达成", msg ?? "");
            var savedPlan = await _context.StudyPlans.FindAsync(plan.Id);
            Assert.NotNull(savedPlan);
            Assert.Equal(StudyPlanStatus.Completed, savedPlan.Status);
            Assert.NotNull(savedPlan.CompletedDate);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WithActivePlan_IncrementsCountAndGeneratesMessage()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "supervised_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "监督督促计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                SupervisionNudgeCount = 0,
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "艾宾浩斯抗遗忘记忆唤醒",
                        Subject = "物理",
                        Category = "压强与浮力",
                        TaskType = StudyPlanTaskType.SpacedRepetition,
                        TargetCount = 5,
                        CompletedCount = 0
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (message, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(student.Id);

            // Assert
            Assert.False(string.IsNullOrWhiteSpace(message));
            Assert.Equal("Warning", severity);
            Assert.Equal(plan.Tasks.ElementAt(0).Id, urgentTaskId);

            var savedPlan = await _context.StudyPlans.FindAsync(plan.Id);
            Assert.NotNull(savedPlan);
            Assert.Equal(1, savedPlan.SupervisionNudgeCount);
            Assert.NotNull(savedPlan.LastSupervisedAt);
            Assert.Equal(message, savedPlan.LatestSupervisionMessage);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenRecentParentMessageExists_PreservesParentMessage()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "parent_nudge_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            var parent = new User
            {
                Id = Guid.NewGuid(),
                Username = "暖心家长",
                Role = UserRole.Parent
            };
            _context.Users.AddRange(student, parent);
            _context.StudentParentBindings.Add(new StudentParentBinding
            {
                Id = Guid.NewGuid(),
                ParentUserId = parent.Id,
                StudentUserId = student.Id,
                RelationType = "家长",
                CreatedAt = DateTime.Now
            });

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "家长协同计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "浮力突破",
                        Subject = "物理",
                        Category = "浮力",
                        TargetCount = 5,
                        CompletedCount = 0
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // 家长发送关怀寄语
            var (sent, sendMsg) = await _studyPlanService.SendParentSupervisionNudgeAsync(parent.Id, student.Id, "孩子，做完今天这组题晚上带你去吃大餐！");
            Assert.True(sent);

            // Act: 学生刷新进入仪表盘触发督促
            var (message, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(student.Id);

            // Assert: 家长寄语必须被优先保留与呈现，严禁被通用 AI 机器人文案覆盖冲刷
            Assert.Equal("Success", severity);
            Assert.Contains("大餐", message);
            Assert.Equal(plan.Tasks.ElementAt(0).Id, urgentTaskId);

            var savedPlan = await _context.StudyPlans.FindAsync(plan.Id);
            Assert.NotNull(savedPlan);
            Assert.Contains("大餐", savedPlan.LatestSupervisionMessage);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WithHighAccuracyAndOvercomeWeaknesses_DiagnosesProgressing()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "improving_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var q1 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "一元一次方程", Stem = "Q1", CorrectAnswer = "A" };
            var q2 = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "二元一次方程组", Stem = "Q2", CorrectAnswer = "B" };
            _context.Questions.AddRange(q1, q2);

            var now = DateTime.Now;

            // 历史对照期 (14 ~ 7 天前): 准确率低 (50%)
            for (int i = 0; i < 6; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q1.Id,
                    Question = q1,
                    IsCorrect = i % 2 == 0, // 50%
                    TimeTakenSeconds = 40,
                    AnsweredAt = now.AddDays(-10)
                });
            }

            // 近期评估期 (近 7 天内): 大量练习且正确率高 (>= 75%)，在两个考点均达到突破门槛
            for (int i = 0; i < 4; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q1.Id,
                    Question = q1,
                    IsCorrect = true,
                    TimeTakenSeconds = 25,
                    AnsweredAt = now.AddDays(-2)
                });
            }
            for (int i = 0; i < 4; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q2.Id,
                    Question = q2,
                    IsCorrect = true,
                    TimeTakenSeconds = 25,
                    AnsweredAt = now.AddDays(-1)
                });
            }

            // 净化了 2 个错题
            _context.ErrorItems.AddRange(
                new ErrorItem
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q1.Id,
                    IsMastered = true,
                    LastRevisedAt = now.AddDays(-2)
                },
                new ErrorItem
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q2.Id,
                    IsMastered = true,
                    LastRevisedAt = now.AddDays(-1)
                }
            );

            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.True(diagnosis.HasImproved);
            Assert.Equal(ProgressEvaluationStatus.Progressing, diagnosis.EvaluationStatus);
            Assert.True(diagnosis.AccuracyDelta > 0);
            Assert.True(diagnosis.WeaknessOvercomeCount >= 2);
            Assert.True(diagnosis.PurifiedErrorsCount >= 2);
            Assert.NotEmpty(diagnosis.SuccessExperiences);

            // 验证诊断已持久化到数据库
            var latestFromDb = await _studyPlanService.GetLatestClosedLoopInsightAsync(student.Id);
            Assert.NotNull(latestFromDb);
            Assert.Equal(diagnosis.EvaluationStatus, latestFromDb.EvaluationStatus);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WithAccuracyDrop_DiagnosesRegressingAndRootCauses()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "regressing_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var q = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "函数与图像", Stem = "Q_Func", CorrectAnswer = "A" };
            _context.Questions.Add(q);

            var now = DateTime.Now;

            // 历史对照期 (14 ~ 7 天前): 正确率高 (90%)
            for (int i = 0; i < 10; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = i < 9, // 90%
                    TimeTakenSeconds = 30,
                    AnsweredAt = now.AddDays(-10)
                });
            }

            // 近期评估期 (近 7 天内): 正确率大幅滑坡 (< 50%)，做题速度极快 (粗心急躁)
            for (int i = 0; i < 6; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = i == 0, // 1/6 = 16.7%
                    TimeTakenSeconds = 4, // 4 秒，粗心急躁
                    AnsweredAt = now.AddDays(-2)
                });
            }

            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.False(diagnosis.HasImproved);
            Assert.Equal(ProgressEvaluationStatus.Regressing, diagnosis.EvaluationStatus);
            Assert.True(diagnosis.AccuracyDelta < -10.0);
            Assert.NotEmpty(diagnosis.FailureReasons);
            Assert.False(string.IsNullOrWhiteSpace(diagnosis.CorrectivePrescription));
        }

        [Fact]
        public async Task GenerateAdaptivePlanAsync_AfterProcrastinationDiagnosis_ReducesDailyTargets()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "procrastinating_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            // 预存一份拖延懈怠导致的未进步洞察
            var insight = new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                AnalyzedAt = DateTime.Now,
                EvaluationStatus = ProgressEvaluationStatus.Stagnant,
                FailureReasonsCsv = ((int)ProgressFailureReason.ExecutionProcrastination).ToString(),
                CorrectivePrescription = "设定每日 8 题微步启动小目标",
                RootCauseDiagnosis = "连续多日未打卡，产生心理拖延屏障"
            };
            _context.EvolutionClosedLoopInsights.Add(insight);
            await _context.SaveChangesAsync();

            // Act
            var plan = await _studyPlanService.GenerateAdaptivePlanAsync(student.Id, "数学");

            // Assert
            Assert.NotNull(plan);
            Assert.Equal(8, plan.DailyTargetQuestions); // 微步起跑破除拖延
            Assert.Contains("破除拖延", plan.Title);
        }

        [Fact]
        public async Task MultiTenantSecurity_UnrelatedStudentAccess_ThrowsUnauthorizedAccessException()
        {
            // Arrange
            var studentA = new User { Id = Guid.NewGuid(), Username = "student_a", Role = UserRole.Student };
            var studentB = new User { Id = Guid.NewGuid(), Username = "student_b", Role = UserRole.Student };
            _context.Users.AddRange(studentA, studentB);

            var planA = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = studentA.Id,
                Title = "学生A的隐私计划",
                Status = StudyPlanStatus.Active,
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask { Id = Guid.NewGuid(), Title = "A的专属任务", Subject = "数学", Category = "几何" }
                }
            };
            _context.StudyPlans.Add(planA);
            await _context.SaveChangesAsync();

            // Act & Assert 1: 学生B尝试评估学生A的学习闭环 -> 应抛出未授权异常
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _studyPlanService.EvaluateClosedLoopProgressAsync(studentA.Id, studentB.Id));

            // Act & Assert 2: 学生B尝试生成学生A的计划 -> 应抛出未授权异常
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _studyPlanService.GenerateAdaptivePlanAsync(studentA.Id, "数学", studentB.Id));

            // Act & Assert 3: 学生B尝试根据任务ID越权查询学生A的任务 -> 返回 null
            var unauthorizedTask = await _studyPlanService.GetPlanTaskByIdAsync(planA.Tasks.ElementAt(0).Id, studentB.Id);
            Assert.Null(unauthorizedTask);

            // Act & Assert 4: 学生A本人查询自身任务 -> 成功返回
            var authorizedTask = await _studyPlanService.GetPlanTaskByIdAsync(planA.Tasks.ElementAt(0).Id, studentA.Id);
            Assert.NotNull(authorizedTask);
            Assert.Equal("A的专属任务", authorizedTask.Title);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_TracksCorrectCountAndRequiresTargetAccuracyForCompletion()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "accuracy_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "准确率靶向达标计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "高标攻坚考点",
                        Subject = "数学",
                        Category = "勾股定理",
                        TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                        TargetCount = 2,
                        CompletedCount = 0,
                        CorrectCount = 0,
                        TargetAccuracy = 80.0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act 1: 答错第 1 题 (1/2 完成，0 正确，准确率 0%)
            var (updated1, msg1) = await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "勾股定理", false);
            var task = plan.Tasks.First();
            Assert.True(updated1);
            Assert.Equal(1, task.CompletedCount);
            Assert.Equal(0, task.CorrectCount);
            Assert.Equal(0.0, task.CurrentAccuracyRate);
            Assert.False(task.IsCompleted);

            // Act 2: 答错第 2 题 (题量已达 2/2，但正确率 0% 未达 80% 达标线) -> 严谨阻断标记完成！
            var (updated2, msg2) = await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "勾股定理", false);
            Assert.True(updated2);
            Assert.Equal(2, task.CompletedCount);
            Assert.Equal(0, task.CorrectCount);
            Assert.Equal(0.0, task.CurrentAccuracyRate);
            Assert.False(task.IsCompleted); // 正确率未达标，不可通过

            // Act 3: 答对后续题目提升正确率
            var (updated3, msg3) = await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "勾股定理", true);
            Assert.True(updated3);
            Assert.Equal(3, task.CompletedCount);
            Assert.Equal(1, task.CorrectCount);
            Assert.Equal(33.3, task.CurrentAccuracyRate);
        }

        [Fact]
        public async Task GenerateAdaptivePlanAsync_WhenPrerequisiteDeficitDetected_CreatesDeepestRootFoundationTask()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "deep_root_student",
                Grade = "初中三年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            // 创建目标学科考点题目 (物理 - 压强与浮力)
            var qPhysics = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "物理",
                Category = "压强与浮力",
                Stem = "液体压强公式计算",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };

            // 创建根因基础考点题目 (数学 - 四则混合运算与绝对值)
            var qMathRoot = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "四则混合运算与绝对值",
                Stem = "有理数混合运算",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.AddRange(qPhysics, qMathRoot);

            // 物理压强做题 3 题全错 (掌握度极低)
            for (int i = 0; i < 3; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = qPhysics.Id,
                    Question = qPhysics,
                    IsCorrect = false,
                    AnsweredAt = DateTime.Now
                });
            }

            // 底层数学根基做题 3 题错 2 题 (正确率 33.3% < 70%，确诊为底层病灶)
            _context.PracticeRecords.AddRange(
                new PracticeRecord { Id = Guid.NewGuid(), UserId = student.Id, QuestionId = qMathRoot.Id, Question = qMathRoot, IsCorrect = false, AnsweredAt = DateTime.Now },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = student.Id, QuestionId = qMathRoot.Id, Question = qMathRoot, IsCorrect = false, AnsweredAt = DateTime.Now },
                new PracticeRecord { Id = Guid.NewGuid(), UserId = student.Id, QuestionId = qMathRoot.Id, Question = qMathRoot, IsCorrect = true, AnsweredAt = DateTime.Now }
            );

            // 上一周期的闭环反馈：因前置知识断层遭遇停滞 (PrerequisiteKnowledgeDeficit)
            _context.EvolutionClosedLoopInsights.Add(new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                EvaluationStatus = ProgressEvaluationStatus.Stagnant,
                AnalyzedAt = DateTime.Now,
                FailureReasonsCsv = "2", // PrerequisiteKnowledgeDeficit
                RootCauseDiagnosis = "知识图谱前置断层"
            });

            await _context.SaveChangesAsync();

            // Act: 生成自适应计划
            var plan = await _studyPlanService.GenerateAdaptivePlanAsync(student.Id, "物理");

            // Assert
            Assert.NotNull(plan);
            Assert.Contains(plan.Tasks, t => t.Title.Contains("深层病灶根基筑底") || t.Title.Contains("前置筑底补漏"));
            var foundationTask = plan.Tasks.FirstOrDefault(t => t.Title.Contains("深层病灶根基筑底") || t.Title.Contains("前置筑底补漏"));
            Assert.NotNull(foundationTask);
            Assert.Equal("数学", foundationTask.Subject);
            Assert.Equal("四则混合运算与绝对值", foundationTask.Category);
            Assert.Equal(0, foundationTask.CorrectCount);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenImprovedWithDifficultyClimbing_EncouragesClimbingSuccess()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "climbing_student",
                Grade = "初中三年级",
                Role = UserRole.Student,
                TodayAnsweredCount = 5
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "拔高冲刺计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "高星压轴挑战",
                        Subject = "数学",
                        Category = "几何综合压轴题",
                        TargetCount = 10,
                        CompletedCount = 2,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);

            // 注入上一阶段攀登突破成功的闭环复盘洞察
            _context.EvolutionClosedLoopInsights.Add(new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                EvaluationStatus = ProgressEvaluationStatus.Progressing,
                AnalyzedAt = DateTime.Now,
                SuccessExperiencesCsv = ((int)ProgressSuccessExperience.DifficultyClimbingTriumph).ToString(),
                SuccessExperienceSummary = "在高难度压轴题上取得高准确率突破"
            });
            await _context.SaveChangesAsync();

            // Act
            var (nudge, severity, _) = await _studyPlanService.SuperviseAndNudgeAsync(student.Id);

            // Assert
            Assert.Equal("Success", severity);
            Assert.Contains("攀登突破激励", nudge);
            Assert.Contains("高星拔高挑战题", nudge);
        }

        [Fact]
        public async Task GenerateAdaptivePlanAsync_WithCarelessnessDiagnosis_InsertsScratchpadAwareTask()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "careless_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "整式的乘除",
                Stem = "(a+b)^2",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(q);
            _context.ErrorItems.Add(new ErrorItem
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                QuestionId = q.Id,
                Question = q,
                IsMastered = false,
                ErrorReasonCategory = "审题粗心"
            });

            _context.EvolutionClosedLoopInsights.Add(new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                EvaluationStatus = ProgressEvaluationStatus.Stagnant,
                AnalyzedAt = DateTime.Now,
                FailureReasonsCsv = ((int)ProgressFailureReason.CarelessnessAndSpeed).ToString(),
                RootCauseDiagnosis = "审题过急与粗心失误率过高"
            });
            await _context.SaveChangesAsync();

            // Act
            var plan = await _studyPlanService.GenerateAdaptivePlanAsync(student.Id, "数学");

            // Assert
            Assert.NotNull(plan);
            Assert.Contains(plan.Tasks, t => t.Title.Contains("审题推导与草稿精练"));
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WithNullOrWhitespaceCategory_HandlesSafelyWithoutException()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "whitespace_cat_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "   ", // 空白考点
                Stem = "测试空白题干",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(q);

            _context.PracticeRecords.Add(new PracticeRecord
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                QuestionId = q.Id,
                Question = q,
                IsCorrect = true,
                TimeTakenSeconds = 20,
                AnsweredAt = DateTime.Now.AddDays(-1)
            });
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert: 不发生 NullReferenceException 或 空字符串异常，安全完成闭环评估
            Assert.NotNull(diagnosis);
            Assert.Equal(student.Id, diagnosis.UserId);
        }

        [Fact]
        public async Task GenerateAdaptivePlanAsync_WithConceptBlindSpotDeficit_DoesNotDuplicateCategoryAcrossTasks()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "concept_blindspot_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            // 加入一个掌握度极低的薄弱考点
            var question = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "一元二次方程",
                Stem = "一元二次方程测试题",
                GradeTarget = "初中二年级",
                Difficulty = 3,
                OptionsJson = "[\"A\",\"B\"]",
                CorrectAnswer = "A"
            };
            _context.Questions.Add(question);

            for (int i = 0; i < 10; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = question.Id,
                    Question = question,
                    IsCorrect = i < 3, // 3次正确，7次错误
                    AnsweredAt = DateTime.Now.AddHours(-i),
                    TimeTakenSeconds = 40
                });
            }

            // 模拟最近一次闭环诊断报告为概念盲区 (ConceptBlindSpotDeficit)
            _context.EvolutionClosedLoopInsights.Add(new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                AnalyzedAt = DateTime.Now,
                EvaluationStatus = ProgressEvaluationStatus.Stagnant,
                FailureReasonsCsv = ((int)ProgressFailureReason.ConceptBlindSpotDeficit).ToString(),
                RootCauseDiagnosis = "存在底层概念盲区"
            });
            await _context.SaveChangesAsync();

            // Act
            var plan = await _studyPlanService.GenerateAdaptivePlanAsync(student.Id, "数学");

            // Assert
            Assert.NotNull(plan);
            Assert.NotEmpty(plan.Tasks);

            // 检查包含概念拆解任务
            var conceptTask = plan.Tasks.FirstOrDefault(t => t.Title.StartsWith("概念盲区深度拆解"));
            Assert.NotNull(conceptTask);
            Assert.Equal("一元二次方程", conceptTask.Category);

            // 确保任务列表中针对非“全部分类”的任务，不存在同名考点的重复定义（避免双重派发重复考点）
            var specificTasks = plan.Tasks
                .Where(t => t.TaskType == StudyPlanTaskType.WeaknessBreakthrough)
                .ToList();

            var categoryCounts = specificTasks
                .GroupBy(t => t.Category)
                .ToDictionary(g => g.Key, g => g.Count());

            foreach (var kvp in categoryCounts)
            {
                Assert.True(kvp.Value <= 1, $"考点【{kvp.Key}】在薄弱攻坚任务中被重复添加了 {kvp.Value} 次！");
            }
        }

        [Fact]
        public async Task GenerateAdaptivePlanAsync_WhenAdvancingPlan_ElevatesComprehensiveSprintTargetAccuracy()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "advancing_student",
                Grade = "初中三年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            // 模拟最近一次闭环诊断报告为突破进阶（DifficultyClimbingTriumph）
            _context.EvolutionClosedLoopInsights.Add(new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                AnalyzedAt = DateTime.Now,
                EvaluationStatus = ProgressEvaluationStatus.ProgressingRapidly,
                SuccessExperiencesCsv = ((int)ProgressSuccessExperience.DifficultyClimbingTriumph).ToString(),
                SuccessExperienceSummary = "成功攻克高难度阶梯"
            });
            await _context.SaveChangesAsync();

            // Act
            var plan = await _studyPlanService.GenerateAdaptivePlanAsync(student.Id, "数学");

            // Assert
            Assert.NotNull(plan);
            var sprintTask = plan.Tasks.FirstOrDefault(t => t.TaskType == StudyPlanTaskType.ComprehensiveSprint);
            Assert.NotNull(sprintTask);
            // 确保进阶计划下的全卷综合冲刺指标向上抬升，提供具有挑战性的进阶牵引目标
            Assert.True(sprintTask.TargetAccuracy >= 90.0, $"进阶冲刺目标正确率应达到或超过 90%，实际为 {sprintTask.TargetAccuracy}%");
        }

        [Fact]
        public async Task TraceWeakPrerequisitesAsync_WithSubtopicMatch_QueriesWithoutErrors()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "prereq_test_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "代数方程",
                Stem = "求解方程 2x + 1 = 5",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"x=2\", \"x=3\"]"
            };
            _context.Questions.Add(q);

            _context.PracticeRecords.Add(new PracticeRecord
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                QuestionId = q.Id,
                Question = q,
                IsCorrect = true,
                TimeTakenSeconds = 15,
                AnsweredAt = DateTime.Now.AddDays(-1)
            });
            await _context.SaveChangesAsync();

            // Act: 针对上层考点“三角函数”，测试溯源其前置考点“代数方程与函数”
            var warnings = await PrerequisiteKnowledgeGraph.TraceWeakPrerequisitesAsync(student.Id, "数学", "三角函数", _context);

            // Assert: 方法正常执行且不产生异常
            Assert.NotNull(warnings);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenZeroCorrectAnswers_DoesNotCompleteTaskEvenIfCountExceedsTargetPlusFive()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "struggling_zero_student",
                Grade = "初中一年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "薄弱突破：有理数运算",
                Subject = "数学",
                Category = "有理数运算",
                TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                TargetCount = 5,
                CompletedCount = 0,
                CorrectCount = 0,
                TargetAccuracy = 80.0,
                CreatedAt = DateTime.Now
            };

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "有理数运算专项计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                DailyTargetQuestions = 10,
                TargetAccuracyRate = 80.0,
                Tasks = new List<StudyPlanTask> { task },
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };
            task.StudyPlanId = plan.Id;

            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act: 连续作答 11 次全部错误 (CompletedCount = 11 >= TargetCount + 5, 但 CorrectCount == 0)
            for (int i = 0; i < 11; i++)
            {
                await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "有理数运算", isCorrect: false);
            }

            // Assert: 任务必须坚决不得被判定为达标已完成，防止无正确率纯刷错题通关
            var savedTask = await _context.StudyPlanTasks.FindAsync(task.Id);
            Assert.NotNull(savedTask);
            Assert.Equal(11, savedTask.CompletedCount);
            Assert.Equal(0, savedTask.CorrectCount);
            Assert.False(savedTask.IsCompleted, "全错刷题不得通过容底逻辑误判为已完成！");
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenStudentStrugglingWithAccuracy_ProvidesEmpathyScaffoldingNudge()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "bottleneck_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "几何全等三角形证明",
                Subject = "数学",
                Category = "全等三角形",
                TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                TargetCount = 10,
                CompletedCount = 10,
                CorrectCount = 4, // 40% < (80% - 10%)
                TargetAccuracy = 80.0,
                CreatedAt = DateTime.Now
            };

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "几何专项冲刺计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                DailyTargetQuestions = 15,
                TargetAccuracyRate = 80.0,
                Tasks = new List<StudyPlanTask> { task },
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };
            task.StudyPlanId = plan.Id;

            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (message, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(student.Id);

            // Assert
            Assert.NotNull(message);
            Assert.Contains("耐心破局点拨", message);
            Assert.Equal(task.Id, urgentTaskId);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenZeroRecentRecords_DiagnosesStagnantAndExecutionProcrastination()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "procrastinating_student",
                Grade = "初中二年级",
                Role = UserRole.Student,
                CurrentStreak = 0
            };
            _context.Users.Add(student);

            // 10 天前有活跃历史做题记录 (因此前一周 baseline 存在，但近 7 天做题量为 0)
            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "函数",
                Stem = "历史测试题",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(q);

            _context.PracticeRecords.Add(new PracticeRecord
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                QuestionId = q.Id,
                Question = q,
                IsCorrect = true,
                TimeTakenSeconds = 30,
                AnsweredAt = DateTime.Now.AddDays(-10) // 10 天前
            });

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "7天提分计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now.AddDays(-3), // 已启动 3 天
                TargetEndDate = DateTime.Now.AddDays(4),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "攻坚函数",
                        Subject = "数学",
                        Category = "函数",
                        TargetCount = 10,
                        CompletedCount = 0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.False(diagnosis.HasImproved, "7天内0做题学员绝不能被错误判定为有进步！");
            Assert.Equal(ProgressEvaluationStatus.Stagnant, diagnosis.EvaluationStatus);
            Assert.Contains(ProgressFailureReason.ExecutionProcrastination, diagnosis.FailureReasons);
            Assert.Contains(ProgressFailureReason.InsufficientVolume, diagnosis.FailureReasons);
            Assert.Contains("缺乏执行督促与行动拖延", diagnosis.RootCauseDiagnosis);
            Assert.Contains("0 题", diagnosis.RootCauseDiagnosis);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenMismatchedSubject_DoesNotContaminateUnrelatedSubjectTask()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "subject_isolation_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var mathPlan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "数学单科专项突破",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "数学二次函数突破",
                        Subject = "数学",
                        Category = "二次函数",
                        TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                        TargetCount = 10,
                        CompletedCount = 0,
                        CorrectCount = 0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(mathPlan);
            await _context.SaveChangesAsync();

            // Act: 学员练习了“英语 - 完形填空”
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(
                student.Id,
                subject: "英语",
                category: "完形填空",
                isCorrect: true);

            // Assert
            Assert.False(updated, "跨学科练习不应命中不相关的数学专项任务！");
            var task = mathPlan.Tasks.First();
            Assert.Equal(0, task.CompletedCount);
            Assert.Equal(0, task.CorrectCount);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenTwoDaysPassedWithZeroProgress_ProvidesIceBreakingNudge()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "inertial_student",
                Grade = "初中二年级",
                Role = UserRole.Student,
                TodayAnsweredCount = 0
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "物理冲刺计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now.AddDays(-2), // 2 天前创建
                TargetEndDate = DateTime.Now.AddDays(5),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "欧姆定律计算精练",
                        Subject = "物理",
                        Category = "电学与欧姆定律",
                        TargetCount = 10,
                        CompletedCount = 0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (message, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(student.Id);

            // Assert
            Assert.NotNull(message);
            Assert.Contains("破冰起跑", message);
            Assert.Equal("Warning", severity);
            Assert.Equal(plan.Tasks.First().Id, urgentTaskId);
        }

        [Fact]
        public async Task GenerateAdaptivePlanAsync_WhenNoWeakCategories_PopulatesFoundationCurriculumTasks()
        {
            // Arrange: 没有任何做题记录的新注册学员
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "brand_new_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);
            await _context.SaveChangesAsync();

            // Act
            var plan = await _studyPlanService.GenerateAdaptivePlanAsync(student.Id, "数学");

            // Assert: 验证新学员依然能生成涵盖筑底题目的丰富任务矩阵（至少 3 项）
            Assert.NotNull(plan);
            Assert.True(plan.Tasks.Count >= 3, $"新学员计划应至少包含 3 项任务，实际为 {plan.Tasks.Count}");
            Assert.Contains(plan.Tasks, t => t.TaskType == StudyPlanTaskType.WeaknessBreakthrough);
            Assert.Contains(plan.Tasks, t => t.TaskType == StudyPlanTaskType.ComprehensiveSprint);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenIntermittentBingePractice_DiagnosesRhythmImbalance()
        {
            // Arrange: 学员在 5 天前单日突击了 10 道题，但其余 6 天毫无动静（间歇断续突击）
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "intermittent_student",
                Grade = "初中二年级",
                Role = UserRole.Student,
                CurrentStreak = 0
            };
            _context.Users.Add(student);

            var fiveDaysAgo = DateTime.Now.AddDays(-5);
            for (int i = 0; i < 10; i++)
            {
                var q = new Question
                {
                    Id = Guid.NewGuid(),
                    GradeTarget = "初中二年级",
                    Subject = "数学",
                    Category = "一元一次方程",
                    Difficulty = 3
                };
                _context.Questions.Add(q);

                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = i < 6, // 60%
                    TimeTakenSeconds = 30,
                    AnsweredAt = fiveDaysAgo.AddMinutes(i * 3)
                });
            }
            await _context.SaveChangesAsync();

            // Act
            var result = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert
            Assert.NotNull(result);
            Assert.Contains(ProgressFailureReason.ExecutionProcrastination, result.FailureReasons);
            Assert.Contains("练习节律断续失衡", result.RootCauseDiagnosis);
            Assert.Contains("每日匀速微步节律", result.CorrectivePrescription);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenStudentIdleForMultipleDays_ProvidesRhythmRecoveryNudge()
        {
            // Arrange: 学员之前已经开启了计划并完成部分题目，但已连续 3 天未登录练习
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "idle_streak_student",
                Grade = "初中二年级",
                Role = UserRole.Student,
                LastStudyDate = DateTime.Now.AddDays(-3), // 3 天前
                TodayAnsweredCount = 0
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "自适应冲刺计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now.AddDays(-4),
                TargetEndDate = DateTime.Now.AddDays(3),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "二次函数突破",
                        Subject = "数学",
                        Category = "二次函数",
                        TargetCount = 10,
                        CompletedCount = 4, // 已经开始做题，progress > 0
                        CorrectCount = 3,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (message, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(student.Id);

            // Assert
            Assert.NotNull(message);
            Assert.Contains("节律唤醒", message);
            Assert.Equal("Warning", severity);
            Assert.Equal(plan.Tasks.First().Id, urgentTaskId);
        }

        [Fact]
        public async Task GetClosedLoopHistoryAsync_OrderingAndSecurityChecks_WorkAsExpected()
        {
            // Arrange
            var student = new User { Id = Guid.NewGuid(), Username = "history_student", Role = UserRole.Student };
            var stranger = new User { Id = Guid.NewGuid(), Username = "stranger_student", Role = UserRole.Student };
            var parent = new User { Id = Guid.NewGuid(), Username = "bound_parent", Role = UserRole.Parent };
            _context.Users.AddRange(student, stranger, parent);

            _context.StudentParentBindings.Add(new StudentParentBinding
            {
                Id = Guid.NewGuid(),
                ParentUserId = parent.Id,
                StudentUserId = student.Id
            });

            var now = DateTime.Now;
            var h1 = new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                AnalyzedAt = now.AddDays(-3),
                EvaluationStatus = ProgressEvaluationStatus.Stagnant,
                AccuracyDelta = -2.0,
                SpeedDeltaSeconds = 1.0,
                WeaknessOvercomeCount = 0,
                PurifiedErrorsCount = 1
            };
            var h2 = new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                AnalyzedAt = now.AddDays(-1),
                EvaluationStatus = ProgressEvaluationStatus.SteadilyImproving,
                AccuracyDelta = 5.0,
                SpeedDeltaSeconds = 3.0,
                WeaknessOvercomeCount = 2,
                PurifiedErrorsCount = 3
            };
            var h3 = new EvolutionClosedLoopInsight
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                AnalyzedAt = now,
                EvaluationStatus = ProgressEvaluationStatus.Progressing,
                AccuracyDelta = 12.0,
                SpeedDeltaSeconds = 5.0,
                WeaknessOvercomeCount = 4,
                PurifiedErrorsCount = 6
            };
            _context.EvolutionClosedLoopInsights.AddRange(h1, h2, h3);
            await _context.SaveChangesAsync();

            // Act 1: 学生本人查询，获取近 2 期
            var studentHistory = await _studyPlanService.GetClosedLoopHistoryAsync(student.Id, 2, student.Id);
            Assert.Equal(2, studentHistory.Count);
            Assert.Equal(h3.AnalyzedAt, studentHistory[0].AnalyzedAt);
            Assert.Equal(h2.AnalyzedAt, studentHistory[1].AnalyzedAt);
            Assert.True(studentHistory[0].HasImproved);

            // Act 2: 陌生人越权查询 -> 应被拦截返回空列表
            var strangerHistory = await _studyPlanService.GetClosedLoopHistoryAsync(student.Id, 5, stranger.Id);
            Assert.Empty(strangerHistory);

            // Act 3: 绑定的家长合法查询 -> 获取全部历史记录
            var parentHistory = await _studyPlanService.GetClosedLoopHistoryAsync(student.Id, 5, parent.Id);
            Assert.Equal(3, parentHistory.Count);
            Assert.Equal(h3.AnalyzedAt, parentHistory[0].AnalyzedAt);
            Assert.Equal(h2.AnalyzedAt, parentHistory[1].AnalyzedAt);
            Assert.Equal(h1.AnalyzedAt, parentHistory[2].AnalyzedAt);
        }

        [Fact]
        public async Task GenerateAdaptivePlanAsync_CrossSubject_BalancesMultipleSubjects()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "cross_subject_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var qMath = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "一元一次方程",
                Stem = "方程 x + 1 = 3",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            var qPhysics = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "物理",
                Category = "压强与浮力",
                Stem = "液体压强公式",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.AddRange(qMath, qPhysics);

            // 模拟数学考点 4 题 1 对 3 错 (正确率 25%)
            for (int i = 0; i < 4; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = qMath.Id,
                    Question = qMath,
                    IsCorrect = i == 0,
                    TimeTakenSeconds = 30,
                    AnsweredAt = DateTime.Now.AddDays(-1)
                });
            }

            // 模拟物理考点 4 题 1 对 3 错 (正确率 25%)
            for (int i = 0; i < 4; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = qPhysics.Id,
                    Question = qPhysics,
                    IsCorrect = i == 0,
                    TimeTakenSeconds = 30,
                    AnsweredAt = DateTime.Now.AddDays(-1)
                });
            }
            await _context.SaveChangesAsync();

            // Act: 生成全学科/跨学科自适应计划
            var plan = await _studyPlanService.GenerateAdaptivePlanAsync(student.Id, preferredSubject: "全部分科");

            // Assert: 验证生成的突破任务具备跨学科均衡分配，同时涵盖数学与物理任务
            Assert.NotNull(plan);
            Assert.Contains(plan.Tasks, t => t.Subject == "数学");
            Assert.Contains(plan.Tasks, t => t.Subject == "物理");
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenCompletedSpacedRepetitionTask_AwardsSpacedRepetitionDividend()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "spaced_dividend_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "抗遗忘赋能计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now.AddDays(-4),
                TargetEndDate = DateTime.Now.AddDays(3),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "艾宾浩斯抗遗忘唤醒：一元一次方程",
                        Subject = "数学",
                        Category = "一元一次方程",
                        TaskType = StudyPlanTaskType.SpacedRepetition,
                        TargetCount = 5,
                        CompletedCount = 5,
                        CorrectCount = 5,
                        IsCompleted = true, // 圆满完成抗遗忘任务
                        CompletedAt = DateTime.Now.AddDays(-1)
                    }
                }
            };
            _context.StudyPlans.Add(plan);

            // 补充近 7 天做题记录以支撑正向进步判定
            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "一元一次方程",
                Stem = "测试题",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(q);

            for (int i = 0; i < 6; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = true,
                    TimeTakenSeconds = 20,
                    AnsweredAt = DateTime.Now.AddDays(-2)
                });
            }
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert: 验证成功提炼并沉淀了抗遗忘记忆红利经验
            Assert.NotNull(diagnosis);
            Assert.True(diagnosis.HasImproved);
            Assert.Contains(ProgressSuccessExperience.SpacedRepetitionDividend, diagnosis.SuccessExperiences);
            Assert.Contains("科学抗遗忘记忆红利", diagnosis.SuccessExperienceSummary);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_WhenErrorsInRecentRecords_DiagnosesPrerequisiteDeficit()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "recent_error_prereq_student",
                Grade = "初中三年级",
                Role = UserRole.Student,
                CurrentStreak = 1
            };
            _context.Users.Add(student);

            // 三角函数考点的前置考点为“代数方程与函数”
            var q = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "三角函数",
                Stem = "sin 30° = ?",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(q);

            // 历史对照期 (10 天前)
            _context.PracticeRecords.Add(new PracticeRecord
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                QuestionId = q.Id,
                Question = q,
                IsCorrect = true,
                TimeTakenSeconds = 30,
                AnsweredAt = DateTime.Now.AddDays(-10)
            });

            // 近 7 天内出现多次失误 (无 ErrorItem 实体前提下，仅凭 practice records 追溯断层)
            for (int i = 0; i < 5; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = false,
                    TimeTakenSeconds = 35,
                    AnsweredAt = DateTime.Now.AddDays(-2)
                });
            }
            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.False(diagnosis.HasImproved);
            Assert.Contains(ProgressFailureReason.PrerequisiteKnowledgeDeficit, diagnosis.FailureReasons);
            Assert.Contains("前置知识网断层卡点", diagnosis.RootCauseDiagnosis);
            Assert.Contains("代数方程与函数", diagnosis.RootCauseDiagnosis);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenStrugglingWithLowAccuracyAfterExtendedCount_DoesNotPrematurelyCompleteTask()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "struggling_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "重点攻坚计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "二次根式化简",
                        Subject = "数学",
                        Category = "二次根式",
                        TargetCount = 5,
                        TargetAccuracy = 80.0,
                        CompletedCount = 0,
                        CorrectCount = 0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act: 连续作答 10 题 (已超过 TargetCount + 5 = 10 题)，但仅答对 1 题 (正确率 10%)
            for (int i = 0; i < 9; i++)
            {
                await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "二次根式", false);
            }
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(student.Id, "数学", "二次根式", true);

            // Assert: 严禁触发“虚假通关/同情达标”漏洞，正确率远低于目标时任务必须保持未完成！
            Assert.True(updated);
            var task = plan.Tasks.First();
            Assert.Equal(10, task.CompletedCount);
            Assert.Equal(1, task.CorrectCount);
            Assert.Equal(10.0, task.CurrentAccuracyRate);
            Assert.False(task.IsCompleted);
            Assert.Null(task.CompletedAt);
            Assert.Contains("暂未达到 80%", msg ?? "");
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenPracticingAlreadyCompletedPlanTaskId_ReinforcesTaskWithoutContaminatingOtherTasks()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "reinforce_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var taskA = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "一元一次方程攻坚",
                Subject = "数学",
                Category = "一元一次方程",
                TargetCount = 2,
                CompletedCount = 2,
                CorrectCount = 2,
                TargetAccuracy = 80,
                IsCompleted = true,
                CompletedAt = DateTime.Now.AddDays(-1)
            };

            var taskB = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "二元一次方程冲刺",
                Subject = "数学",
                Category = "二元一次方程",
                TargetCount = 5,
                CompletedCount = 0,
                CorrectCount = 0,
                TargetAccuracy = 80,
                IsCompleted = false
            };

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "强化对比计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask> { taskA, taskB }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act: 针对已达标完成的 taskA 发起强化巩固练习
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(
                student.Id, "数学", "一元一次方程", true, planTaskId: taskA.Id);

            // Assert
            Assert.True(updated);
            Assert.Contains("复习巩固强化", msg ?? "");
            Assert.Contains("一元一次方程攻坚", msg ?? "");

            // 验证 taskA 累计次数递增且保持完成状态
            Assert.Equal(3, taskA.CompletedCount);
            Assert.Equal(3, taskA.CorrectCount);
            Assert.True(taskA.IsCompleted);

            // 关键安全验证：严禁回退污染未完成的 taskB！
            Assert.Equal(0, taskB.CompletedCount);
            Assert.Equal(0, taskB.CorrectCount);
            Assert.False(taskB.IsCompleted);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenPlanCompleted_CanStillReinforceTasksInCompletedPlan()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "completed_plan_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "几何全等三角形",
                Subject = "数学",
                Category = "全等三角形",
                TargetCount = 3,
                CompletedCount = 3,
                CorrectCount = 3,
                TargetAccuracy = 80,
                IsCompleted = true,
                CompletedAt = DateTime.Now.AddDays(-1)
            };

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "已结项计划",
                Status = StudyPlanStatus.Completed,
                StartDate = DateTime.Now.AddDays(-5),
                TargetEndDate = DateTime.Now.AddDays(2),
                CompletedDate = DateTime.Now.AddDays(-1),
                Tasks = new List<StudyPlanTask> { task }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act: 学员针对已结项计划中的考点进行再次复习强化
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(
                student.Id, "数学", "全等三角形", true, planTaskId: task.Id);

            // Assert
            Assert.True(updated);
            Assert.Contains("复习巩固强化", msg ?? "");
            Assert.Equal(4, task.CompletedCount);
            Assert.Equal(4, task.CorrectCount);
            Assert.True(task.IsCompleted);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenOneQuestionAwayFromTarget_GeneratesMilestoneSprintNudge()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "milestone_student",
                Grade = "初中二年级",
                Role = UserRole.Student,
                TodayAnsweredCount = 1
            };
            _context.Users.Add(student);

            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "攻坚一元一次不等式",
                Subject = "数学",
                Category = "一元一次不等式",
                TargetCount = 5,
                CompletedCount = 4, // 仅差 1 题达标
                CorrectCount = 4,
                TargetAccuracy = 80.0,
                IsCompleted = false
            };

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "冲刺里程碑计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(5),
                Tasks = new List<StudyPlanTask> { task }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (message, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(student.Id);

            // Assert: 触发临门一脚里程碑冲刺鼓励
            Assert.Contains("临门一脚冲刺", message);
            Assert.Contains("仅差最后 1 题", message);
            Assert.Equal("Success", severity);
            Assert.Equal(task.Id, urgentTaskId);
        }

        [Fact]
        public async Task SuperviseAndNudgeAsync_WhenZeroTodayAnswered_GeneratesTimeAwareContextCoaching()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "time_aware_student",
                Grade = "初中二年级",
                Role = UserRole.Student,
                TodayAnsweredCount = 0,
                DailyTargetQuestions = 15
            };
            _context.Users.Add(student);

            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "平面直角坐标系",
                Subject = "数学",
                Category = "坐标系",
                TargetCount = 10,
                CompletedCount = 0,
                CorrectCount = 0,
                TargetAccuracy = 80.0,
                IsCompleted = false
            };

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "时间感知督促计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask> { task }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act
            var (message, severity, urgentTaskId) = await _studyPlanService.SuperviseAndNudgeAsync(student.Id);

            // Assert: 文案契合时间段智能场景 (晨光 / 午后 / 晚间 / 深夜)
            Assert.Equal("Info", severity);
            Assert.True(
                message.Contains("晨光破冰起跑") ||
                message.Contains("午后能量充能") ||
                message.Contains("晚间复盘冲刺") ||
                message.Contains("深夜温馨提醒"),
                $"实际督促文案并未包含时间感知关键词: {message}");
            Assert.Contains("15", message);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_ComputesCognitivePaceInsightAndMomentumPraiseBadge()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "pacing_student",
                Grade = "初中三年级",
                Role = UserRole.Student,
                CurrentStreak = 4
            };
            _context.Users.Add(student);

            var q = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "反比例函数", Stem = "Q_Inverse", CorrectAnswer = "A" };
            _context.Questions.Add(q);

            var now = DateTime.Now;

            // 历史对照期 (14 ~ 7 天前): 慢且正确率低
            for (int i = 0; i < 5; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = i < 2, // 40%
                    TimeTakenSeconds = 45,
                    AnsweredAt = now.AddDays(-10)
                });
            }

            // 近期做题: 快速且全对 (敏捷心流型: TimeTaken <= 15s)
            for (int i = 0; i < 6; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = q.Id,
                    Question = q,
                    IsCorrect = true, // 100%
                    TimeTakenSeconds = 10,
                    AnsweredAt = now.AddDays(-1)
                });
            }

            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert
            Assert.NotNull(diagnosis);
            Assert.True(diagnosis.HasImproved);
            Assert.Equal("敏捷心流型", diagnosis.DominantPaceStyle);
            Assert.Contains("敏捷心流", diagnosis.CognitivePaceInsight);
            Assert.False(string.IsNullOrWhiteSpace(diagnosis.MomentumPraiseBadge));
            Assert.Contains("高能突破动量", diagnosis.MomentumPraiseBadge);

            // 验证持久化与 DTO 反序列化回传一致性
            var fromDb = await _studyPlanService.GetLatestClosedLoopInsightAsync(student.Id);
            Assert.NotNull(fromDb);
            Assert.Equal("敏捷心流型", fromDb.DominantPaceStyle);
            Assert.Equal(diagnosis.CognitivePaceInsight, fromDb.CognitivePaceInsight);
            Assert.Equal(diagnosis.MomentumPraiseBadge, fromDb.MomentumPraiseBadge);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenPracticingUnrelatedCategoryInSameSubject_DoesNotAdvanceSpecificWeaknessTask()
        {
            // Arrange: 学员专属计划中有针对“二次函数”的专项攻坚任务，无通用综合任务
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "isolation_student",
                Grade = "初中三年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "攻坚突破：二次函数",
                Subject = "数学",
                Category = "二次函数",
                TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                TargetCount = 5,
                CompletedCount = 0,
                CorrectCount = 0,
                TargetAccuracy = 80.0,
                IsCompleted = false
            };

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "单项靶向攻坚计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask> { task }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act: 学员在同学科（数学）下练习完全不相关的考点（三角形内角和）
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(
                student.Id, "数学", "三角形内角和", true);

            // Assert: 严禁考点隔离击穿漏洞！未映射的外部考点练习绝不能误推进二次函数专项攻坚任务
            Assert.False(updated);
            Assert.Null(msg);

            var freshTask = await _context.StudyPlanTasks.FindAsync(task.Id);
            Assert.NotNull(freshTask);
            Assert.Equal(0, freshTask.CompletedCount);
            Assert.Equal(0, freshTask.CorrectCount);
            Assert.False(freshTask.IsCompleted);
        }

        [Fact]
        public async Task RecordPracticeProgressAsync_WhenPracticingComprehensiveSprint_AdvancesSprintTaskWithAnyCategoryInSubject()
        {
            // Arrange: 学员计划中包含中考全真综合冲刺任务 (全部分类)
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "sprint_student",
                Grade = "初中三年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            var sprintTask = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                Title = "中考仿真全卷综合冲刺：【数学】",
                Subject = "数学",
                Category = "全部分类",
                TaskType = StudyPlanTaskType.ComprehensiveSprint,
                TargetCount = 10,
                CompletedCount = 0,
                CorrectCount = 0,
                TargetAccuracy = 80.0,
                IsCompleted = false
            };

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "综合冲刺计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask> { sprintTask }
            };
            _context.StudyPlans.Add(plan);
            await _context.SaveChangesAsync();

            // Act: 练习数学下的任意考点
            var (updated, msg) = await _studyPlanService.RecordPracticeProgressAsync(
                student.Id, "数学", "任意几何综合", true);

            // Assert: 综合冲刺任务应平稳推进
            Assert.True(updated);
            Assert.NotNull(msg);
            Assert.Contains("中考仿真全卷综合冲刺", msg);

            var freshTask = await _context.StudyPlanTasks.FindAsync(sprintTask.Id);
            Assert.NotNull(freshTask);
            Assert.Equal(1, freshTask.CompletedCount);
            Assert.Equal(1, freshTask.CorrectCount);
        }

        [Fact]
        public async Task EvaluateClosedLoopProgressAsync_DistinguishesGenuineWeaknessOvercomeFromConsistentlyMasteredCategories()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "genuine_overcome_student",
                Grade = "初中三年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);

            // 考点A: 真正的历史薄弱考点 (勾股定理，曾有错题)
            var qWeak = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "勾股定理", Stem = "Q_Weak", CorrectAnswer = "A" };
            // 考点B: 始终强项考点 (四则运算，从无错题、无历史低分、未曾列入攻坚)
            var qStrong = new Question { Id = Guid.NewGuid(), Subject = "数学", Category = "四则混合运算", Stem = "Q_Strong", CorrectAnswer = "B" };
            _context.Questions.AddRange(qWeak, qStrong);

            var now = DateTime.Now;

            // 历史错题本记录：勾股定理
            _context.ErrorItems.Add(new ErrorItem
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                QuestionId = qWeak.Id,
                Question = qWeak,
                IsMastered = true,
                LastRevisedAt = now.AddDays(-2)
            });

            // 历史基线 (14 ~ 7 天前): 仅做过勾股定理且错多
            for (int i = 0; i < 4; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = qWeak.Id,
                    Question = qWeak,
                    IsCorrect = i == 0, // 25% 正确率
                    TimeTakenSeconds = 35,
                    AnsweredAt = now.AddDays(-10)
                });
            }

            // 近期做题 (近 7 天内): 两个考点均做了 4 题全对 (100% 正确率)
            for (int i = 0; i < 4; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = qWeak.Id,
                    Question = qWeak,
                    IsCorrect = true,
                    TimeTakenSeconds = 20,
                    AnsweredAt = now.AddDays(-1)
                });
            }
            for (int i = 0; i < 4; i++)
            {
                _context.PracticeRecords.Add(new PracticeRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = student.Id,
                    QuestionId = qStrong.Id,
                    Question = qStrong,
                    IsCorrect = true,
                    TimeTakenSeconds = 15,
                    AnsweredAt = now.AddDays(-1)
                });
            }

            await _context.SaveChangesAsync();

            // Act
            var diagnosis = await _studyPlanService.EvaluateClosedLoopProgressAsync(student.Id);

            // Assert:
            // 只有真正存在薄弱痕迹的“勾股定理”计入 WeaknessOvercomeCount，而从无薄弱痕迹的“四则混合运算”被判定为保持优势，不被虚假计入！
            Assert.NotNull(diagnosis);
            Assert.Equal(1, diagnosis.WeaknessOvercomeCount);
        }
    }
}
