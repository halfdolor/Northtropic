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
    /// <summary>
    /// 系统架构与用户体验顶峰极巅演进测试套件：
    /// 1. 理科核心物理定律与公式等价判定（Groups 89-98：库仑定律全变式、平行板电容器决定式、动能与动量转换、重力势能高度移项、平抛自由落体运动、闭合电路欧姆定律、磁通量投射面积、波动方程与周期波速、回旋加速器频率、玻意耳等温变化）
    /// 2. 教学微反馈与等价原因生成精准度
    /// 3. OCR 扩展选项前缀 (A-F、六种括注、序号) 与高阶答案前缀解析清洗
    /// 4. 系统健康数据自愈深度清洗（加减、恒等、几何角、垂直、因果逻辑、集合论关系、微观物理希腊符号）
    /// </summary>
    public class ArchitectAndUxOmniSummitZenithEvolutionTests
    {
        #region 1. 理科核心物理/数学公式等价判定 (Groups 89-98)

        [Theory]
        [InlineData("F = kq1q2/r²", "r² = kq1q2/F", true)]
        [InlineData("kq1q2 = Fr²", "r = √(kq1q2/F)", true)]
        [InlineData("r² = kq1q2/f", "F = kq1q2/r^2", true)]
        [InlineData("r = √(kqq/f)", "F = kqq/r²", true)]
        [InlineData("F = kq1q2/r²", "F = ma", false)]
        public void CoulombLawComplete_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("C = εrS/(4πkd)", "d = εrS/(4πkC)", true)]
        [InlineData("S = 4πkdC/εr", "C = εrS/(4πkd)", true)]
        [InlineData("C = εs/(4πkd)", "d = εs/(4πkC)", true)]
        [InlineData("4πkdc = εrs", "C = εrS/(4πkd)", true)]
        public void ParallelCapacitor_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Ek = 0.5mv²", "v = √(2Ek/m)", true)]
        [InlineData("v² = 2Ek/m", "Ek = 1/2mv²", true)]
        [InlineData("Ek = p²/(2m)", "p = √(2mEk)", true)]
        [InlineData("p² = 2mEk", "Ek = p²/(2m)", true)]
        [InlineData("2mek = p²", "p = √(2mek)", true)]
        public void KineticEnergyAndMomentum_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Ep = mgh", "h = Ep/(mg)", true)]
        [InlineData("m = Ep/(gh)", "Ep = mgh", true)]
        [InlineData("mg = Ep/h", "h = Ep/(mg)", true)]
        [InlineData("h = ep/mg", "m = ep/gh", true)]
        public void PotentialEnergy_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("h = 0.5gt²", "t = √(2h/g)", true)]
        [InlineData("y = 1/2gt²", "t = √(2y/g)", true)]
        [InlineData("t² = 2h/g", "h = 1/2gt²", true)]
        [InlineData("√(2h/g) = t", "h = 0.5gt²", true)]
        public void ProjectileMotion_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("I = E/(R+r)", "E = I(R+r)", true)]
        [InlineData("U = E - Ir", "E = U + Ir", true)]
        [InlineData("Ir = E - U", "r = (E-U)/I", true)]
        [InlineData("e-ir = u", "u+ir = e", true)]
        public void ClosedCircuitOhm_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Φ = BS", "B = Φ/S", true)]
        [InlineData("S = Φ/B", "Φ = BS", true)]
        [InlineData("Φ = BScosθ", "BScosθ = Φ", true)]
        [InlineData("Φ = BSsinθ", "BSsinθ = Φ", true)]
        public void MagneticFlux_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("v = λf", "v = λ/T", true)]
        [InlineData("λ = vT", "v = λf", true)]
        [InlineData("f = v/λ", "T = λ/v", true)]
        [InlineData("λ = v/f", "v = λf", true)]
        public void WaveSpeedAndPeriod_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("T = 2πm/(qB)", "f = qB/(2πm)", true)]
        [InlineData("ω = qB/m", "qB = mω", true)]
        [InlineData("qB = 2πmf", "f = qB/(2πm)", true)]
        [InlineData("2πm/(qb) = t", "t = 2πm/qb", true)]
        public void CyclotronFrequency_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("p1V1 = p2V2", "pV = C", true)]
        [InlineData("p1/p2 = V2/V1", "p1V1 = p2V2", true)]
        [InlineData("p = C/V", "V = C/p", true)]
        [InlineData("pv = c", "p1v1 = p2v2", true)]
        public void BoyleLaw_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        #endregion

        #region 2. 教学微反馈与等价原因生成精准度

        [Fact]
        public void GenerateEquivalentMatchReason_GeneratesSpecificReason_ForGroups89To98()
        {
            // Group 89: 库仑定律
            var r89 = PracticeService.GenerateEquivalentMatchReason("r = √(kq1q2/F)", "F = kq1q2/r²");
            Assert.Contains("库仑定律", r89);

            // Group 90: 平行板电容器
            var r90 = PracticeService.GenerateEquivalentMatchReason("d = εrS/(4πkC)", "C = εrS/(4πkd)");
            Assert.Contains("平行板电容器", r90);

            // Group 91: 动能与动量
            var r91 = PracticeService.GenerateEquivalentMatchReason("p = √(2mEk)", "Ek = p²/(2m)");
            Assert.Contains("动能公式", r91);

            // Group 92: 重力势能
            var r92 = PracticeService.GenerateEquivalentMatchReason("h = Ep/(mg)", "Ep = mgh");
            Assert.Contains("重力势能", r92);

            // Group 93: 平抛运动
            var r93 = PracticeService.GenerateEquivalentMatchReason("t = √(2h/g)", "h = 1/2gt²");
            Assert.Contains("平抛运动", r93);

            // Group 94: 闭合电路欧姆定律
            var r94 = PracticeService.GenerateEquivalentMatchReason("U = E - Ir", "I = E/(R+r)");
            Assert.Contains("闭合电路欧姆定律", r94);

            // Group 95: 磁通量
            var r95 = PracticeService.GenerateEquivalentMatchReason("B = Φ/S", "Φ = BS");
            Assert.Contains("磁通量", r95);

            // Group 96: 波动方程
            var r96 = PracticeService.GenerateEquivalentMatchReason("v = λ/T", "v = λf");
            Assert.Contains("机械波波速", r96);

            // Group 97: 回旋加速器
            var r97 = PracticeService.GenerateEquivalentMatchReason("f = qB/(2πm)", "T = 2πm/(qB)");
            Assert.Contains("回旋加速器", r97);

            // Group 98: 玻意耳定律
            var r98 = PracticeService.GenerateEquivalentMatchReason("p1/p2 = V2/V1", "p1V1 = p2V2");
            Assert.Contains("玻意耳", r98);
        }

        #endregion

        #region 3. OCR 扩展选项前缀与高阶答案前缀解析清洗

        [Fact]
        public void ParseLinesToQuestion_RecognizesOptionF_AndVariousBrackets()
        {
            var lines = new List<string>
            {
                "下列关于近代物理的说法中正确的是：",
                "A. 光电效应证实了光的波动性",
                "B. 德布罗意提出了物质波假说",
                "C. 氢原子能级跃迁辐射连续光谱",
                "D. 玻尔理论彻底推翻了卢瑟福模型",
                "E. 结合能越大的原子核越不稳定",
                "F. 天然放射现象揭示了原子核具有复杂结构",
                "【正确选项】: B",
                "【详细解答】: 详解：德布罗意在爱因斯坦光子理论启发下提出物质波假说。"
            };

            var q = QuestionImportService.ParseLinesToQuestion(lines, "高中物理", "高三年级", "test_exam.txt");

            Assert.Equal("B", q.CorrectAnswer);
            Assert.NotNull(q.Options);
            Assert.Equal(6, q.Options.Count);
            Assert.StartsWith("F.", q.Options[5]);

            var cleanF = QuestionImportService.ExtractOptionText(q.Options, 5);
            Assert.Equal("天然放射现象揭示了原子核具有复杂结构", cleanF);
        }

        [Theory]
        [InlineData("〔A〕 速率增大", "速率增大")]
        [InlineData("《B》 动能守恒", "动能守恒")]
        [InlineData("<C> 电势升高", "电势升高")]
        [InlineData("【F】 聚变反应", "聚变反应")]
        [InlineData("第F项: 质量亏损", "质量亏损")]
        [InlineData("F项. 链式反应", "链式反应")]
        public void ExtractOptionText_CleansCustomBracketsAndFOptions(string rawOption, string expectedClean)
        {
            var options = new List<string> { rawOption };
            var result = QuestionImportService.ExtractOptionText(options, 0);
            Assert.Equal(expectedClean, result);
        }

        [Theory]
        [InlineData("正确选项: C", "C")]
        [InlineData("【正确选项】: D", "D")]
        [InlineData("参考选项: A", "A")]
        [InlineData("【参考选项】: B", "B")]
        [InlineData("答案及解析: E", "E")]
        [InlineData("【答案及解析】: F", "F")]
        [InlineData("答案与解析: A", "A")]
        [InlineData("【答案与解析】: C", "C")]
        public void ParseLinesToQuestion_RecognizesExpandedAnswerPrefixes(string answerLine, string expectedAnswer)
        {
            var lines = new List<string>
            {
                "单项选择题：下列选项正确的是：",
                "A. 选项A内容",
                "B. 选项B内容",
                "C. 选项C内容",
                "D. 选项D内容",
                "E. 选项E内容",
                "F. 选项F内容",
                answerLine
            };

            var q = QuestionImportService.ParseLinesToQuestion(lines, "化学", "高一年级", "quiz.txt");
            Assert.Equal(expectedAnswer, q.CorrectAnswer);
        }

        #endregion

        #region 4. 系统健康数据自愈深度清洗（符号实体与希腊字母）

        [Fact]
        public async Task SystemHealthService_DeepHealSystemDataAsync_CleansNewMathAndGreekEntities()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            try
            {
                var q = new Question
                {
                    Id = Guid.NewGuid(),
                    Subject = "高中数学与物理综合",
                    Category = "微积分与电磁场",
                    GradeTarget = "高三年级",
                    Type = QuestionType.SingleChoice,
                    Stem = "向量夹角为&ang;A，两直线满足&perp;垂直条件，函数恒等式为f(x)&equiv;0，且x&isin;R且y&notin;&empty;，集合关系为A&sub;B且C&sup;D，交集与并集分别为&cap;和&cup;；",
                    CorrectAnswer = "&plus;1",
                    StandardAnalysis = "详解：由&because;已知条件，&there4;结论成立；电荷微扰为&theta;、&delta;、&phi;、&rho;、&eta;、&nu;、&tau;、&epsilon;，算式差值&#8722;5与&#43;3满足&#8801;同余关系。",
                    OptionsJson = "[\"A. &plus;1\", \"B. &minus;1\"]"
                };
                context.Questions.Add(q);
                await context.SaveChangesAsync();

                var healthService = new SystemHealthService(context, null);
                var healedCount = await healthService.HealCorruptedQuestionsAsync();

                Assert.True(healedCount >= 0);
                var healedQ = await context.Questions.FirstAsync(item => item.Id == q.Id);

                // 检验 Stem 中实体清洗
                Assert.DoesNotContain("&ang;", healedQ.Stem);
                Assert.DoesNotContain("&perp;", healedQ.Stem);
                Assert.DoesNotContain("&equiv;", healedQ.Stem);
                Assert.DoesNotContain("&isin;", healedQ.Stem);
                Assert.DoesNotContain("&notin;", healedQ.Stem);
                Assert.DoesNotContain("&empty;", healedQ.Stem);
                Assert.DoesNotContain("&sub;", healedQ.Stem);
                Assert.DoesNotContain("&sup;", healedQ.Stem);
                Assert.DoesNotContain("&cap;", healedQ.Stem);
                Assert.DoesNotContain("&cup;", healedQ.Stem);

                Assert.Contains("∠", healedQ.Stem);
                Assert.Contains("⊥", healedQ.Stem);
                Assert.Contains("≡", healedQ.Stem);
                Assert.Contains("∈", healedQ.Stem);
                Assert.Contains("∉", healedQ.Stem);
                Assert.Contains("∅", healedQ.Stem);
                Assert.Contains("⊂", healedQ.Stem);
                Assert.Contains("⊃", healedQ.Stem);
                Assert.Contains("∩", healedQ.Stem);
                Assert.Contains("∪", healedQ.Stem);

                // 检验 CorrectAnswer
                Assert.DoesNotContain("&plus;", healedQ.CorrectAnswer);
                Assert.Contains("+1", healedQ.CorrectAnswer);

                // 检验 OptionsJson
                Assert.DoesNotContain("&plus;", healedQ.OptionsJson);
                Assert.DoesNotContain("&minus;", healedQ.OptionsJson);
                Assert.Contains("+1", healedQ.OptionsJson);
                Assert.Contains("-1", healedQ.OptionsJson);

                // 检验 StandardAnalysis
                Assert.DoesNotContain("&because;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&there4;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&theta;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&delta;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&phi;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&rho;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&eta;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&nu;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&tau;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&epsilon;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&#8722;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&#43;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&#8801;", healedQ.StandardAnalysis);

                Assert.Contains("∵", healedQ.StandardAnalysis);
                Assert.Contains("∴", healedQ.StandardAnalysis);
                Assert.Contains("θ", healedQ.StandardAnalysis);
                Assert.Contains("δ", healedQ.StandardAnalysis);
                Assert.Contains("φ", healedQ.StandardAnalysis);
                Assert.Contains("ρ", healedQ.StandardAnalysis);
                Assert.Contains("η", healedQ.StandardAnalysis);
                Assert.Contains("ν", healedQ.StandardAnalysis);
                Assert.Contains("τ", healedQ.StandardAnalysis);
                Assert.Contains("ε", healedQ.StandardAnalysis);
                Assert.Contains("-5", healedQ.StandardAnalysis);
                Assert.Contains("+3", healedQ.StandardAnalysis);
                Assert.Contains("≡", healedQ.StandardAnalysis);
            }
            finally
            {
                context.Dispose();
                connection.Dispose();
            }
        }

        #endregion
    }
}
