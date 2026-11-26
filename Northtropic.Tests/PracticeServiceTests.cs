using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;
using Northtropic.Services;
using Xunit;

namespace Northtropic.Tests
{
    public class PracticeServiceTests : IDisposable
    {
        private readonly AppDbContext _context;
        private readonly Microsoft.Data.Sqlite.SqliteConnection _connection;
        private readonly FakeGamificationService _gamificationService;
        private readonly FakeUserSessionService _userSessionService;
        private readonly FakeAiTutorService _aiTutorService;
        private readonly PracticeService _practiceService;

        public PracticeServiceTests()
        {
            (_context, _connection) = TestDbContextFactory.CreateInMemoryContext();
            _gamificationService = new FakeGamificationService();
            _userSessionService = new FakeUserSessionService();
            _aiTutorService = new FakeAiTutorService();
            _practiceService = new PracticeService(_context, _gamificationService, _userSessionService, _aiTutorService);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        [Fact]
        public async Task SubmitAnswerAsync_WhenOneTaskCompletedButOthersRemain_DoesNotCompletePlan()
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
            _userSessionService.CurrentUserId = student.Id;

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "多任务测试计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>()
            };

            var task1 = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "代数方程突破",
                Subject = "数学",
                Category = "代数方程",
                TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                TargetCount = 1,
                CompletedCount = 0,
                TargetAccuracy = 0,
                IsCompleted = false
            };

            var task2 = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "几何图形突破",
                Subject = "数学",
                Category = "几何图形",
                TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                TargetCount = 5,
                CompletedCount = 0,
                TargetAccuracy = 80,
                IsCompleted = false
            };

            plan.Tasks.Add(task1);
            plan.Tasks.Add(task2);
            _context.StudyPlans.Add(plan);

            var question = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "代数方程",
                Stem = "解方程 x + 1 = 2",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(question);
            await _context.SaveChangesAsync();

            // Act: 提交 task1 的答题，达到目标题量达标
            var result = await _practiceService.SubmitAnswerAsync(
                question,
                userAnswer: "A",
                timeTakenSeconds: 10,
                currentCombo: 0,
                targetUserId: student.Id,
                cancellationToken: CancellationToken.None,
                planTaskId: task1.Id);

            // Assert
            Assert.True(result.IsCorrect);
            Assert.True(task1.IsCompleted);

            // 计划整体仍有 task2 未完成，计划状态必须保持为 Active，不能被错误标记为 Completed！
            var updatedPlan = await _context.StudyPlans.Include(p => p.Tasks).FirstAsync(p => p.Id == plan.Id);
            Assert.Equal(StudyPlanStatus.Active, updatedPlan.Status);
            Assert.Null(updatedPlan.CompletedDate);
        }

        [Fact]
        public async Task SubmitAnswerAsync_WhenAllTasksCompleted_MarksPlanAsCompleted()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "test_student_2",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);
            _userSessionService.CurrentUserId = student.Id;

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "单任务冲刺计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>()
            };

            var singleTask = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "终极冲刺",
                Subject = "数学",
                Category = "全部分类",
                TaskType = StudyPlanTaskType.ComprehensiveSprint,
                TargetCount = 1,
                CompletedCount = 0,
                TargetAccuracy = 0,
                IsCompleted = false
            };

            plan.Tasks.Add(singleTask);
            _context.StudyPlans.Add(plan);

            var question = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "全部分类",
                Stem = "中考综合仿真题",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(question);
            await _context.SaveChangesAsync();

            // Act
            var result = await _practiceService.SubmitAnswerAsync(
                question,
                userAnswer: "A",
                timeTakenSeconds: 10,
                currentCombo: 0,
                targetUserId: student.Id,
                cancellationToken: CancellationToken.None,
                planTaskId: singleTask.Id);

            // Assert
            Assert.True(result.IsCorrect);
            Assert.True(singleTask.IsCompleted);

            // 全部任务均已完成，计划应圆满晋阶为 Completed
            var updatedPlan = await _context.StudyPlans.Include(p => p.Tasks).FirstAsync(p => p.Id == plan.Id);
            Assert.Equal(StudyPlanStatus.Completed, updatedPlan.Status);
            Assert.NotNull(updatedPlan.CompletedDate);
        }

        [Fact]
        public async Task SubmitAnswerAsync_WhenPlanHasEmptyTasks_NeverPrematurelyCompletesPlan()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "test_student_empty",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);
            _userSessionService.CurrentUserId = student.Id;

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "无子任务初始化中计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>() // 0 个任务
            };
            _context.StudyPlans.Add(plan);

            var question = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "函数",
                Stem = "测试题干",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(question);
            await _context.SaveChangesAsync();

            // Act: 提交答题，由于任务集合为空，LINQ All 不能发生空真判定 (Vacuous Truth) 误标完成！
            var result = await _practiceService.SubmitAnswerAsync(
                question,
                userAnswer: "A",
                timeTakenSeconds: 10,
                currentCombo: 0,
                targetUserId: student.Id,
                cancellationToken: CancellationToken.None);

            // Assert
            var updatedPlan = await _context.StudyPlans.Include(p => p.Tasks).FirstAsync(p => p.Id == plan.Id);
            Assert.Equal(StudyPlanStatus.Active, updatedPlan.Status);
            Assert.Null(updatedPlan.CompletedDate);
        }

        [Fact]
        public async Task SubmitAnswerAsync_WhenQuestionSubjectMismatchesPlanTaskSubject_DoesNotContaminateTask()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "isolation_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);
            _userSessionService.CurrentUserId = student.Id;

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "数学单科突破计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>
                {
                    new StudyPlanTask
                    {
                        Id = Guid.NewGuid(),
                        Title = "勾股定理计算",
                        Subject = "数学",
                        Category = "勾股定理",
                        TargetCount = 5,
                        CompletedCount = 0,
                        CorrectCount = 0,
                        IsCompleted = false
                    }
                }
            };
            _context.StudyPlans.Add(plan);

            // 英语题目
            var englishQuestion = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "英语",
                Category = "阅读理解",
                Stem = "English Reading Comprehension",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "B",
                OptionsJson = "[\"A\", \"B\"]"
            };
            _context.Questions.Add(englishQuestion);
            await _context.SaveChangesAsync();

            // Act: 学员在刷题中心提交英语作答
            var result = await _practiceService.SubmitAnswerAsync(
                englishQuestion,
                userAnswer: "B",
                timeTakenSeconds: 15,
                currentCombo: 0,
                targetUserId: student.Id,
                cancellationToken: CancellationToken.None);

            // Assert
            Assert.True(result.IsCorrect);
            var mathTask = await _context.StudyPlanTasks.FindAsync(plan.Tasks.First().Id);
            Assert.NotNull(mathTask);
            Assert.Equal(0, mathTask.CompletedCount);
            Assert.Equal(0, mathTask.CorrectCount);
        }

        [Fact]
        public async Task SubmitAnswerAsync_WhenLowAccuracyAfterExtendedPractice_DoesNotMarkTaskCompleted()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "struggle_practice_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);
            _userSessionService.CurrentUserId = student.Id;

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "严苛达标计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>()
            };

            var task = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "化学化合价突破",
                Subject = "化学",
                Category = "化合价",
                TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                TargetCount = 2,
                CompletedCount = 0,
                CorrectCount = 0,
                TargetAccuracy = 80,
                IsCompleted = false
            };
            plan.Tasks.Add(task);
            _context.StudyPlans.Add(plan);

            var qWrong = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "化学",
                Category = "化合价",
                Stem = "化合物中化合价代数和为？",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"0\", \"1\"]"
            };
            var qRight = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "化学",
                Category = "化合价",
                Stem = "水中氢元素的化合价为？",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"+1\", \"-1\"]"
            };
            _context.Questions.AddRange(qWrong, qRight);
            await _context.SaveChangesAsync();

            // Act: 连续答错 6 题，答对 1 题 (共 7 题 = TargetCount + 5，但正确率仅 1/7 = 14.3%)
            for (int i = 0; i < 6; i++)
            {
                await _practiceService.SubmitAnswerAsync(
                    qWrong,
                    userAnswer: "B",
                    timeTakenSeconds: 15,
                    currentCombo: 0,
                    targetUserId: student.Id,
                    cancellationToken: CancellationToken.None,
                    planTaskId: task.Id);
            }

            var result = await _practiceService.SubmitAnswerAsync(
                qRight,
                userAnswer: "A",
                timeTakenSeconds: 10,
                currentCombo: 0,
                targetUserId: student.Id,
                cancellationToken: CancellationToken.None,
                planTaskId: task.Id);

            // Assert: 即使答题数超过 TargetCount + 5，若正确率未达标，严禁虚假通关
            Assert.True(result.IsCorrect);
            var updatedTask = await _context.StudyPlanTasks.FindAsync(task.Id);
            Assert.NotNull(updatedTask);
            Assert.Equal(7, updatedTask.CompletedCount);
            Assert.Equal(1, updatedTask.CorrectCount);
            Assert.False(updatedTask.IsCompleted);
            Assert.Contains("暂未达到 80%", result.StudyPlanProgressFeedback ?? "");
        }

        [Fact]
        public async Task SubmitAnswerAsync_WhenPracticingCompletedTask_ReinforcesTaskWithoutContaminatingOtherTasks()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "reinforce_practice_student",
                Grade = "初中二年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);
            _userSessionService.CurrentUserId = student.Id;

            var plan = new StudyPlan
            {
                Id = Guid.NewGuid(),
                UserId = student.Id,
                Title = "巩固防污染计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask>()
            };

            var completedTask = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "力学牛顿第一定律",
                Subject = "物理",
                Category = "牛顿定律",
                TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                TargetCount = 2,
                CompletedCount = 2,
                CorrectCount = 2,
                TargetAccuracy = 80,
                IsCompleted = true,
                CompletedAt = DateTime.Now.AddDays(-1)
            };

            var otherTask = new StudyPlanTask
            {
                Id = Guid.NewGuid(),
                StudyPlanId = plan.Id,
                Title = "电学欧姆定律",
                Subject = "物理",
                Category = "欧姆定律",
                TaskType = StudyPlanTaskType.WeaknessBreakthrough,
                TargetCount = 5,
                CompletedCount = 0,
                CorrectCount = 0,
                TargetAccuracy = 80,
                IsCompleted = false
            };

            plan.Tasks.Add(completedTask);
            plan.Tasks.Add(otherTask);
            _context.StudyPlans.Add(plan);

            var physicsQ = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "物理",
                Category = "牛顿定律",
                Stem = "一切物体在没有受到力的作用时，总保持静止或匀速直线运动状态？",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"正确\", \"错误\"]"
            };
            _context.Questions.Add(physicsQ);
            await _context.SaveChangesAsync();

            // Act: 提交已完成任务的强化巩固答题
            var result = await _practiceService.SubmitAnswerAsync(
                physicsQ,
                userAnswer: "A",
                timeTakenSeconds: 12,
                currentCombo: 0,
                targetUserId: student.Id,
                cancellationToken: CancellationToken.None,
                planTaskId: completedTask.Id);

            // Assert
            Assert.True(result.IsCorrect);
            Assert.Contains("复习巩固强化", result.StudyPlanProgressFeedback ?? "");

            var updatedCompleted = await _context.StudyPlanTasks.FindAsync(completedTask.Id);
            Assert.NotNull(updatedCompleted);
            Assert.Equal(3, updatedCompleted.CompletedCount);
            Assert.True(updatedCompleted.IsCompleted);

            var updatedOther = await _context.StudyPlanTasks.FindAsync(otherTask.Id);
            Assert.NotNull(updatedOther);
            Assert.Equal(0, updatedOther.CompletedCount);
            Assert.False(updatedOther.IsCompleted);
        }

        [Fact]
        public async Task SubmitAnswerAsync_WhenCategoryDoesNotMatchSpecificTask_DoesNotBleedIntoUnrelatedTask()
        {
            // Arrange
            var student = new User
            {
                Id = Guid.NewGuid(),
                Username = "practice_isolation_student",
                Grade = "初中三年级",
                Role = UserRole.Student
            };
            _context.Users.Add(student);
            _userSessionService.CurrentUserId = student.Id;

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
                Title = "单项突破计划",
                Status = StudyPlanStatus.Active,
                StartDate = DateTime.Now,
                TargetEndDate = DateTime.Now.AddDays(7),
                Tasks = new List<StudyPlanTask> { task }
            };
            _context.StudyPlans.Add(plan);

            // 练习题目考点为“三角形内角和”（与二次函数无关）
            var question = new Question
            {
                Id = Guid.NewGuid(),
                Subject = "数学",
                Category = "三角形内角和",
                Stem = "三角形内角和是多少度？",
                Type = QuestionType.SingleChoice,
                CorrectAnswer = "A",
                OptionsJson = "[\"180°\", \"360°\"]"
            };
            _context.Questions.Add(question);
            await _context.SaveChangesAsync();

            // Act: 练习该题目（未传 planTaskId，全自动考点匹配）
            var result = await _practiceService.SubmitAnswerAsync(
                question,
                userAnswer: "180°",
                timeTakenSeconds: 15,
                currentCombo: 0,
                targetUserId: student.Id,
                cancellationToken: CancellationToken.None,
                planTaskId: null);

            // Assert: 答题判分正确，但绝不误推进不相干的二次函数专项任务
            Assert.True(result.IsCorrect);
            Assert.Null(result.StudyPlanProgressFeedback);

            var freshTask = await _context.StudyPlanTasks.FindAsync(task.Id);
            Assert.NotNull(freshTask);
            Assert.Equal(0, freshTask.CompletedCount);
            Assert.Equal(0, freshTask.CorrectCount);
            Assert.False(freshTask.IsCompleted);
        }
    }
}
