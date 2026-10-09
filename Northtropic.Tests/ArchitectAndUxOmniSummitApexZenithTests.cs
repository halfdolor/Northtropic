using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Northtropic.Components.Dialogs;
using Northtropic.Components.Pages;
using Northtropic.Data;
using Northtropic.Models;
using Northtropic.Services;
using Xunit;

namespace Northtropic.Tests
{
    /// <summary>
    /// 系统架构与用户体验天顶极巅演进测试套件（Apex Zenith）：
    /// 1. 理科核心物理定律与公式等价判定（Groups 109-118：玻尔轨道半径、天体环绕速度、向心力角速度与周期、单摆周期测量、磁场粒子轨道半径、导体切割动生电动势、法拉第电磁感应定律、双缝干涉波长间距、热机效率、自感电动势）
    /// 2. 教学微反馈与等价原因生成精准度
    /// 3. OCR 结论性答案前缀解析清洗（故选、故答案为、故答案是、本题选、因此选、综上所述故选、末尾句号过滤）
    /// 4. 系统健康数据自愈深度清洗（平行 ∥、近似 ≈、不等式 ≤/≥/≠、正负 ±、乘除 ×/÷、度数 °、无穷 ∞、点乘 ·、包含 ⊆、异或/直和 ⊕/⊗、实数集 ℝ、逻辑 ∧/∨/¬、希腊字母 κ/ζ/χ/ψ/Ψ/Θ/Λ/Σ/σ）
    /// 5. KaTeX 公式实时渲染判定与交互体验一致性（Practice 与 ReviseErrorDialog 双向统一）
    /// </summary>
    public class ArchitectAndUxOmniSummitApexZenithTests
    {
        #region 1. 理科核心物理/化学公式等价判定 (Groups 109-118)

        [Theory]
        [InlineData("r_n = n^2 r_1", "r_1 = r_n/n^2", true)]
        [InlineData("r_n/r_1 = n^2", "r_n = n^2 r_1", true)]
        [InlineData("rn = n²r1", "r1 = rn/n²", true)]
        [InlineData("rn/r1 = n²", "rn = n²r1", true)]
        [InlineData("r_n = n^2 r_1", "F = ma", false)]
        public void BohrOrbitRadius_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("v = \\sqrt{GM/r}", "v^2 = GM/r", true)]
        [InlineData("GM = v^2 r", "v = √(GM/r)", true)]
        [InlineData("M = v^2 r / G", "v = √(GM/r)", true)]
        [InlineData("r = GM/v^2", "v = √(GM/r)", true)]
        [InlineData("v = √(GM/r)", "p = mv", false)]
        public void CelestialOrbitSpeed_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("M = \\omega^2 r^3 / G", "GM = \\omega^2 r^3", true)]
        [InlineData("\\omega = \\sqrt{GM/r^3}", "M = ω²r³/G", true)]
        [InlineData("T^2 = 4\\pi^2 r^3 / (GM)", "M = 4\\pi^2 r^3 / (GT^2)", true)]
        [InlineData("GMT^2 = 4π²r³", "M = 4π²r³/(GT²)", true)]
        [InlineData("M = 4π²r³/(GT²)", "E = mc²", false)]
        public void CelestialAngularSpeedPeriod_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("T = 2\\pi\\sqrt{L/g}", "T^2 = 4\\pi^2 L/g", true)]
        [InlineData("g = 4\\pi^2 L/T^2", "T = 2π√(L/g)", true)]
        [InlineData("L = gT^2 / (4\\pi^2)", "T = 2π√(L/g)", true)]
        [InlineData("gT^2 = 4π²L", "g = 4π²L/T²", true)]
        [InlineData("T = 2π√(L/g)", "T = 2π√(m/k)", false)]
        public void SimplePendulum_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("R = mv/(qB)", "mv = qBR", true)]
        [InlineData("p = qBR", "R = mv/(qB)", true)]
        [InlineData("v = qBR/m", "R = mv/(qB)", true)]
        [InlineData("B = mv/(qR)", "R = mv/(qB)", true)]
        [InlineData("q = mv/(BR)", "R = mv/(qB)", true)]
        [InlineData("R = mv/(qB)", "U = IR", false)]
        public void MagneticCircularOrbitRadius_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("E = BLv", "v = E/(BL)", true)]
        [InlineData("B = E/(Lv)", "E = BLv", true)]
        [InlineData("L = E/(Bv)", "E = BLv", true)]
        [InlineData("BLv = E", "E = BLv", true)]
        [InlineData("E = BLv\\sin\\theta", "BLvsinθ = E", true)]
        [InlineData("E = BLv", "P = UI", false)]
        public void RodCuttingEmf_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("E = n\\Delta\\Phi/\\Delta t", "\\Delta\\Phi = E\\Delta t/n", true)]
        [InlineData("\\Delta t = n\\Delta\\Phi/E", "E = nΔΦ/Δt", true)]
        [InlineData("E\\Delta t = n\\Delta\\Phi", "E = nΔΦ/Δt", true)]
        [InlineData("E = \\Delta\\Phi/\\Delta t", "ΔΦ = EΔt", true)]
        [InlineData("E = nΔΦ/Δt", "W = qU", false)]
        public void FaradayInductionLaw_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("E = pc", "p = E/c", true)]
        [InlineData("c = E/p", "E = pc", true)]
        [InlineData("p = h\\nu/c", "E = pc", true)]
        [InlineData("pc = E", "p = E/c", true)]
        [InlineData("E = pc", "F = ma", false)]
        public void PhotonMomentumEnergy_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("\\eta = W/Q_1", "W = \\eta Q_1", true)]
        [InlineData("\\eta = (Q_1 - Q_2)/Q_1", "\\eta = 1 - Q_2/Q_1", true)]
        [InlineData("Q_2/Q_1 = 1 - \\eta", "\\eta = 1 - Q_2/Q_1", true)]
        [InlineData("Q_1 = W/\\eta", "\\eta = W/Q_1", true)]
        [InlineData("η = W/Q1", "F = ma", false)]
        public void ThermalEfficiency_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("E = L\\Delta I/\\Delta t", "L = E\\Delta t/\\Delta I", true)]
        [InlineData("\\Delta I = E\\Delta t/L", "E = LΔI/Δt", true)]
        [InlineData("\\Delta t = L\\Delta I/E", "E = LΔI/Δt", true)]
        [InlineData("E\\Delta t = L\\Delta I", "E = LΔI/Δt", true)]
        [InlineData("E = LΔI/Δt", "E = mc²", false)]
        public void SelfInductanceEmf_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        #endregion

        #region 2. 教学微反馈与等价原因生成精准度

        [Fact]
        public void GenerateEquivalentMatchReason_Groups109To118_ProvidesDetailedPedagogicalFeedback()
        {
            var reason109 = PracticeService.GenerateEquivalentMatchReason("r_1 = r_n/n^2", "r_n = n^2 r_1");
            Assert.Contains("玻尔氢原子轨道半径", reason109);

            var reason110 = PracticeService.GenerateEquivalentMatchReason("v^2 = GM/r", "v = \\sqrt{GM/r}");
            Assert.Contains("环绕速度", reason110);

            var reason111 = PracticeService.GenerateEquivalentMatchReason("GM = \\omega^2 r^3", "M = \\omega^2 r^3 / G");
            Assert.Contains("角速度与周期", reason111);

            var reason112 = PracticeService.GenerateEquivalentMatchReason("g = 4\\pi^2 L/T^2", "T = 2\\pi\\sqrt{L/g}");
            Assert.Contains("单摆周期", reason112);

            var reason113 = PracticeService.GenerateEquivalentMatchReason("mv = qBR", "R = mv/(qB)");
            Assert.Contains("圆周运动", reason113);

            var reason114 = PracticeService.GenerateEquivalentMatchReason("v = E/(BL)", "E = BLv");
            Assert.Contains("导体切割磁感线", reason114);

            var reason115 = PracticeService.GenerateEquivalentMatchReason("\\Delta\\Phi = E\\Delta t/n", "E = n\\Delta\\Phi/\\Delta t");
            Assert.Contains("法拉第电磁感应定律", reason115);

            var reason116 = PracticeService.GenerateEquivalentMatchReason("p = E/c", "E = pc");
            Assert.Contains("光子能量与动量", reason116);

            var reason117 = PracticeService.GenerateEquivalentMatchReason("\\eta = 1 - Q_2/Q_1", "\\eta = (Q_1 - Q_2)/Q_1");
            Assert.Contains("热机效率", reason117);

            var reason118 = PracticeService.GenerateEquivalentMatchReason("L = E\\Delta t/\\Delta I", "E = L\\Delta I/\\Delta t");
            Assert.Contains("自感电动势", reason118);
        }

        #endregion

        #region 3. OCR 结论性答案前缀解析清洗

        [Fact]
        public void OcrParser_GuXuanAndPedagogicalConclusions_ParsesAnswerAccurately()
        {
            var lines1 = new List<string>
            {
                "关于玻尔氢原子模型，下列说法正确的是：",
                "A. 轨道半径随量子数增大而减小",
                "B. 轨道半径与量子数平方成正比",
                "C. 能量随量子数增大而减小",
                "D. 电子在基态时辐射电磁波",
                "故选：B"
            };
            var q1 = QuestionImportService.ParseLinesToQuestion(lines1, "物理", "高二", "exam.txt");
            Assert.Equal("B", q1.CorrectAnswer);

            var lines2 = new List<string>
            {
                "题目内容",
                "A. 选项一",
                "B. 选项二",
                "故答案为：A。"
            };
            var q2 = QuestionImportService.ParseLinesToQuestion(lines2, "物理", "高一", "exam.txt");
            Assert.Equal("A", q2.CorrectAnswer);

            var lines3 = new List<string>
            {
                "题目内容",
                "A. 选项一",
                "B. 选项二",
                "【故选】C"
            };
            var q3 = QuestionImportService.ParseLinesToQuestion(lines3, "通用", "初中", "exam.txt");
            Assert.Equal("C", q3.CorrectAnswer);

            var lines4 = new List<string>
            {
                "题目内容",
                "A. 选项一",
                "B. 选项二",
                "本题选：D"
            };
            var q4 = QuestionImportService.ParseLinesToQuestion(lines4, "通用", "初中", "exam.txt");
            Assert.Equal("D", q4.CorrectAnswer);

            var lines5 = new List<string>
            {
                "题目内容",
                "A. 选项一",
                "B. 选项二",
                "综上所述，故选：A"
            };
            var q5 = QuestionImportService.ParseLinesToQuestion(lines5, "通用", "初中", "exam.txt");
            Assert.Equal("A", q5.CorrectAnswer);
        }

        #endregion

        #region 4. 系统健康数据自愈深度清洗 (扩展科学与数学实体)

        [Fact]
        public async Task SystemHealth_ExpandedMathematicalEntitiesHealing_CleansScientifically()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            try
            {
                var q = new Question
                {
                    Id = Guid.NewGuid(),
                    Subject = "数学与物理",
                    Category = "微积分与电磁场",
                    GradeTarget = "高中",
                    Type = QuestionType.SingleChoice,
                    Stem = "若空间向量 a &parallel; b，且 &plusmn;5 &times; 2 &divide; 1 &asymp; 10&deg;，集合 A &sube; &real;：",
                    CorrectAnswer = "x &ne; 0 &and; y &le; 10",
                    OptionsJson = "[\"&kappa; + &zeta; > 0\", \"&psi; &oplus; &otimes; = 0\"]",
                    StandardAnalysis = "由 &not;p &or; q 结论及 &infin; 极限，可得正确结果。"
                };
                context.Questions.Add(q);
                await context.SaveChangesAsync();

                var healthService = new SystemHealthService(context, null);
                var healedCount = await healthService.HealCorruptedQuestionsAsync();

                Assert.True(healedCount >= 0);
                var healedQ = await context.Questions.FirstAsync(item => item.Id == q.Id);

                // 验证实体是否全部替换自愈
                Assert.Contains("∥", healedQ.Stem);
                Assert.Contains("±", healedQ.Stem);
                Assert.Contains("×", healedQ.Stem);
                Assert.Contains("÷", healedQ.Stem);
                Assert.Contains("≈", healedQ.Stem);
                Assert.Contains("°", healedQ.Stem);
                Assert.Contains("⊆", healedQ.Stem);
                Assert.Contains("ℝ", healedQ.Stem);
                Assert.Contains("≠", healedQ.CorrectAnswer);
                Assert.Contains("∧", healedQ.CorrectAnswer);
                Assert.Contains("≤", healedQ.CorrectAnswer);
                Assert.Contains("κ", healedQ.OptionsJson);
                Assert.Contains("ζ", healedQ.OptionsJson);
                Assert.Contains("ψ", healedQ.OptionsJson);
                Assert.Contains("⊕", healedQ.OptionsJson);
                Assert.Contains("⊗", healedQ.OptionsJson);
                Assert.Contains("¬", healedQ.StandardAnalysis);
                Assert.Contains("∨", healedQ.StandardAnalysis);
                Assert.Contains("∞", healedQ.StandardAnalysis);
            }
            finally
            {
                context.Dispose();
                connection.Dispose();
            }
        }

        #endregion

        #region 5. KaTeX 公式实时渲染判定与交互体验一致性

        [Theory]
        [InlineData("x \\in [0, 1]", true)]
        [InlineData("f(x) \\ge 0", true)]
        [InlineData("a \\perp b", true)]
        [InlineData("A \\cup B", true)]
        [InlineData("x^2 + y^2 = 1", true)]
        [InlineData("\\sqrt{2}/2", true)]
        [InlineData("纯文字普通回答", false)]
        public void IsFormulaPreviewNeeded_PracticeAndReviseErrorDialog_Consistent(string input, bool expected)
        {
            var practiceResult = Practice.IsFormulaPreviewNeeded(input);
            var dialogResult = ReviseErrorDialog.IsFormulaPreviewNeeded(input);

            Assert.Equal(expected, practiceResult);
            Assert.Equal(expected, dialogResult);
        }

        #endregion
    }
}
