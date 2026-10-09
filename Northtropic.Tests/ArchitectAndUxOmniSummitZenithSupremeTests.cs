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
    /// 系统架构与用户体验顶峰极巅演进测试套件（Supreme）：
    /// 1. 理科核心物理定律与公式等价判定（Groups 99-108：查理定律、盖-吕萨克定律、理想气体状态方程、光电效应方程、德布罗意波长、第一宇宙速度、弹簧振子周期、机械能守恒、介质折射率光速、洛伦兹力）
    /// 2. 教学微反馈与等价原因生成精准度
    /// 3. OCR 扩展全角选项 (Ａ-Ｆ)、带圈字符 (①-⑥, Ⓐ-Ⓕ)、罗马序号 (Ⅰ-Ⅵ) 及解答前缀 (解：, 答：, 【解答】) 解析清洗
    /// 4. 系统健康数据自愈深度清洗（全等 ≌、梯度算子 ∇、偏微分 ∂、累乘 ∏、上标幂次、箭头推导、全称/存在量词、导数撇记号）
    /// </summary>
    public class ArchitectAndUxOmniSummitZenithSupremeTests
    {
        #region 1. 理科核心物理/化学公式等价判定 (Groups 99-108)

        [Theory]
        [InlineData("p1/T1 = p2/T2", "p/T = C", true)]
        [InlineData("p1T2 = p2T1", "p1/T1 = p2/T2", true)]
        [InlineData("p = CT", "p1/T1 = p2/T2", true)]
        [InlineData("p1/p2 = T1/T2", "p1/T1 = p2/T2", true)]
        [InlineData("p1/T1 = p2/T2", "V1/T1 = V2/T2", false)]
        public void CharlesLaw_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("V1/T1 = V2/T2", "V/T = C", true)]
        [InlineData("V1T2 = V2T1", "V1/T1 = V2/T2", true)]
        [InlineData("V = CT", "V1/T1 = V2/T2", true)]
        [InlineData("V1/V2 = T1/T2", "V1/T1 = V2/T2", true)]
        [InlineData("V1/T1 = V2/T2", "p1V1 = p2V2", false)]
        public void GayLussacLaw_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("pV = nRT", "p = nRT/V", true)]
        [InlineData("V = nRT/p", "pV = nRT", true)]
        [InlineData("n = pV/(RT)", "pV = nRT", true)]
        [InlineData("T = pV/(nR)", "pV = nRT", true)]
        [InlineData("pV/T = nR", "pV = nRT", true)]
        [InlineData("p1V1/T1 = p2V2/T2", "pV = nRT", true)]
        [InlineData("pV = nRT", "F = ma", false)]
        public void IdealGasLaw_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Ek = h\\nu - W_0", "h\\nu = W_0 + Ek", true)]
        [InlineData("W_0 = hν - Ek", "Ek = hν - W0", true)]
        [InlineData("eU_c = hν - W_0", "Ek = hν - W0", true)]
        [InlineData("Ek = eU_c", "eUc = Ek", true)]
        [InlineData("E_k = hν - W0", "E_{km} = hν - W_0", true)]
        [InlineData("Ek = hν - W0", "F = Eq", false)]
        public void PhotoelectricEquation_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("\\lambda = h/p", "p = h/\\lambda", true)]
        [InlineData("λ = h/(mv)", "λ = h/p", true)]
        [InlineData("λp = h", "λ = h/p", true)]
        [InlineData("h = λmv", "λ = h/(mv)", true)]
        [InlineData("λ = h/p", "v = λf", false)]
        public void DeBroglieWavelength_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("v = \\sqrt{gR}", "v^2 = gR", true)]
        [InlineData("g = v²/R", "v = √(gR)", true)]
        [InlineData("R = v²/g", "v = √(gR)", true)]
        [InlineData("v = \\sqrt{GM/R}", "v^2 = GM/R", true)]
        [InlineData("GM = v²R", "v = √(GM/R)", true)]
        [InlineData("v = √(gR)", "F = ma", false)]
        public void FirstCosmicVelocity_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("T = 2\\pi\\sqrt{m/k}", "T^2 = 4\\pi^2 m/k", true)]
        [InlineData("k = 4π²m/T²", "T = 2π√(m/k)", true)]
        [InlineData("m = kT²/(4π²)", "T = 2π√(m/k)", true)]
        [InlineData("T² = 4π²m/k", "k = 4π²m/T²", true)]
        [InlineData("T = 2π√(m/k)", "T = 2π√(LC)", false)]
        public void SpringOscillator_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Ek1 + Ep1 = Ek2 + Ep2", "Ek2 + Ep2 = Ek1 + Ep1", true)]
        [InlineData("ΔEk = -ΔEp", "-ΔEp = ΔEk", true)]
        [InlineData("ΔEk + ΔEp = 0", "0 = ΔEk + ΔEp", true)]
        [InlineData("1/2mv1² + mgh1 = 1/2mv2² + mgh2", "Ek1 + Ep1 = Ek2 + Ep2", true)]
        [InlineData("Ek1 + Ep1 = Ek2 + Ep2", "F = Eq", false)]
        public void MechanicalEnergyConservation_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("n = c/v", "v = c/n", true)]
        [InlineData("c = nv", "n = c/v", true)]
        [InlineData("n = \\lambda_0/\\lambda", "n = c/v", true)]
        [InlineData("λ0/λ = n", "c = nv", true)]
        [InlineData("n = c/v", "v = gt", false)]
        public void LightRefractionSpeed_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("F = qvB", "B = F/(qv)", true)]
        [InlineData("v = F/(qB)", "F = qvB", true)]
        [InlineData("q = F/(vB)", "F = qvB", true)]
        [InlineData("F = qvB\\sin\\theta", "F = qvBsinθ", true)]
        [InlineData("F = qvB", "F = ma", false)]
        public void LorentzForce_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        #endregion

        #region 2. 教学微反馈与等价原因生成精准度

        [Fact]
        public void GenerateEquivalentMatchReason_CharlesAndGayLussac_GeneratesPedagogicalReason()
        {
            var reasonCharles = PracticeService.GenerateEquivalentMatchReason("p1T2 = p2T1", "p1/T1 = p2/T2");
            Assert.Contains("查理", reasonCharles);

            var reasonGayLussac = PracticeService.GenerateEquivalentMatchReason("V1T2 = V2T1", "V1/T1 = V2/T2");
            Assert.Contains("盖-吕萨克", reasonGayLussac);
        }

        [Fact]
        public void GenerateEquivalentMatchReason_IdealGasAndPhotoelectric_GeneratesPedagogicalReason()
        {
            var reasonGas = PracticeService.GenerateEquivalentMatchReason("p = nRT/V", "pV = nRT");
            Assert.Contains("理想气体状态方程", reasonGas);

            var reasonPhoto = PracticeService.GenerateEquivalentMatchReason("hν = W0 + Ek", "Ek = hν - W0");
            Assert.Contains("光电效应方程", reasonPhoto);
        }

        [Fact]
        public void GenerateEquivalentMatchReason_CosmicAndConservation_GeneratesPedagogicalReason()
        {
            var reasonCosmic = PracticeService.GenerateEquivalentMatchReason("v² = gR", "v = √(gR)");
            Assert.Contains("第一宇宙速度", reasonCosmic);

            var reasonEnergy = PracticeService.GenerateEquivalentMatchReason("ΔEk = -ΔEp", "Ek1 + Ep1 = Ek2 + Ep2");
            Assert.Contains("机械能守恒定律", reasonEnergy);

            var reasonSpring = PracticeService.GenerateEquivalentMatchReason("k = 4π²m/T²", "T = 2π√(m/k)");
            Assert.Contains("弹簧振子周期公式", reasonSpring);

            var reasonLorentz = PracticeService.GenerateEquivalentMatchReason("B = F/(qv)", "F = qvB");
            Assert.Contains("洛伦兹力公式", reasonLorentz);
        }

        #endregion

        #region 3. OCR 扩展选项前缀与高阶解答前缀解析清洗

        [Fact]
        public void OcrParser_FullWidthAndCircledOptions_ParsesOptionsCorrectly()
        {
            var lines = new List<string>
            {
                "下列关于简谐运动的叙述正确的是：",
                "Ａ. 单摆周期与振幅无关",
                "Ｂ. 弹簧振子周期与重力加速度有关",
                "Ｃ. 振子通过平衡位置时加速度最大",
                "Ｄ. 振幅越大周期越长",
                "解：A",
                "解析：根据单摆周期公式 T=2π√(L/g)，在摆角很小时周期与振幅无关。"
            };

            var q = QuestionImportService.ParseLinesToQuestion(lines, "物理", "高一", "test_exam.txt");
            Assert.NotNull(q.Options);
            Assert.Equal(4, q.Options.Count);
            Assert.Equal("单摆周期与振幅无关", QuestionImportService.ExtractOptionText(q.Options, 0));
            Assert.Equal("弹簧振子周期与重力加速度有关", QuestionImportService.ExtractOptionText(q.Options, 1));
            Assert.Equal("A", q.CorrectAnswer);
        }

        [Fact]
        public void OcrParser_CircledAndRomanOptions_ParsesOptionsCorrectly()
        {
            var lines = new List<string>
            {
                "关于理想气体状态方程，下列说法正确的是：",
                "① 压强与体积成反比",
                "② 温度升高体积必定增大",
                "③ 一定质量的理想气体满足 pV/T = C",
                "④ 摩尔气体常量与气体种类有关",
                "【解答】C",
                "【详解】根据克拉伯龙方程 pV = nRT，一定质量的理想气体 pV/T 为恒量。"
            };

            var q = QuestionImportService.ParseLinesToQuestion(lines, "物理", "高二", "gas_law.txt");
            Assert.NotNull(q.Options);
            Assert.Equal(4, q.Options.Count);
            Assert.Equal("压强与体积成反比", QuestionImportService.ExtractOptionText(q.Options, 0));
            Assert.Equal("一定质量的理想气体满足 pV/T = C", QuestionImportService.ExtractOptionText(q.Options, 2));
            Assert.Equal("C", q.CorrectAnswer);
        }

        [Fact]
        public void OcrParser_VariousAnswerPrefixes_CleansCorrectly()
        {
            var lines1 = new List<string> { "题目", "A. 正确", "B. 错误", "答：A" };
            var q1 = QuestionImportService.ParseLinesToQuestion(lines1, "通用", "初中", "test.txt");
            Assert.Equal("A", q1.CorrectAnswer);

            var lines2 = new List<string> { "题目", "A. 选项1", "B. 选项2", "参考答案及解析：B" };
            var q2 = QuestionImportService.ParseLinesToQuestion(lines2, "通用", "初中", "test.txt");
            Assert.Equal("B", q2.CorrectAnswer);
        }

        #endregion

        #region 4. 系统健康数据自愈深度清洗 (HTML 科学实体)

        [Fact]
        public async Task SystemHealth_ExpandedHtmlEntitiesHealing_CleansScientifically()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            try
            {
                var q = new Question
                {
                    Id = Guid.NewGuid(),
                    Subject = "数学",
                    Category = "立体几何与极限",
                    GradeTarget = "高三年级",
                    Type = QuestionType.SingleChoice,
                    Stem = "在△ABC中，若AB &cong; AC，且梯度 &nabla;f 与偏导数 &part;z/&part;x 存在，积分 &int; 与累乘 &prod; 满足条件：",
                    CorrectAnswer = "x&sup2; + y&sup2; &rarr; 1",
                    OptionsJson = "[\"&forall;x &isin; R, f(x)&prime; > 0\", \"&exist;x, &frac12;x < 0\"]",
                    StandardAnalysis = "利用全等性质及导数记号 &prime;，可知极限成立。"
                };
                context.Questions.Add(q);
                await context.SaveChangesAsync();

                var healthService = new SystemHealthService(context, null);
                var healedCount = await healthService.HealCorruptedQuestionsAsync();

                Assert.True(healedCount >= 0);
                var healedQ = await context.Questions.FirstAsync(item => item.Id == q.Id);

                // 验证科学实体是否自愈
                Assert.Contains("≌", healedQ.Stem);
                Assert.Contains("∇", healedQ.Stem);
                Assert.Contains("∂", healedQ.Stem);
                Assert.Contains("∏", healedQ.Stem);
                Assert.Contains("²", healedQ.CorrectAnswer);
                Assert.Contains("→", healedQ.CorrectAnswer);
                Assert.Contains("∀", healedQ.OptionsJson);
                Assert.Contains("½", healedQ.OptionsJson);
                Assert.Contains("′", healedQ.StandardAnalysis);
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
