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
    /// 系统架构与用户体验极致演进自动化测试套件：
    /// 覆盖理化生数公式等价判定（近代物理、电热焦耳、冲量动量、浮力机械能、向心引力）、
    /// 化学方程式反应条件标准化归一、OCR 各类选项前缀解析与智能清洗、系统数据深度自愈实体转换。
    /// </summary>
    public class ArchitectAndUxApexSovereignPerfectionTests
    {
        #region 1. 理科核心物理定律与公式等价判定

        [Theory]
        [InlineData("Ek = hf - W0", "Ek = hν - W0", true)]
        [InlineData("W0 = hν - Ek", "Ek = hν - W0", true)]
        [InlineData("Ek = hc/λ - W0", "Ek = hν - W0", true)]
        [InlineData("Ek + W0 = hν", "Ek = hν - W0", true)]
        public void PhotoelectricEffect_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("λ = h/p", "λ = h/(mv)", true)]
        [InlineData("p = h/λ", "mv = h/λ", true)]
        [InlineData("h = pλ", "λ = h/p", true)]
        [InlineData("h = mvλ", "λ = h/(mv)", true)]
        public void DeBroglieWavelength_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("ΔE = Δm·c²", "E = mc²", true)]
        [InlineData("m = E/c²", "E = mc²", true)]
        [InlineData("Δm = ΔE/c²", "ΔE = Δmc²", true)]
        [InlineData("c² = E/m", "E = mc²", true)]
        public void EinsteinMassEnergy_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("ΔU = W + Q", "ΔU = Q + W", true)]
        [InlineData("Q = ΔU - W", "ΔU = W + Q", true)]
        [InlineData("W = ΔU - Q", "ΔU = W + Q", true)]
        public void ThermodynamicsFirstLaw_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Q = I²Rt", "Q = UIt", true)]
        [InlineData("Q = U²t/R", "Q = I²Rt", true)]
        [InlineData("Q = (U²t)/R", "Q = UIt", true)]
        [InlineData("I²Rt = Q", "Q = I²Rt", true)]
        public void JouleHeat_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Ft = Δp", "Ft = mv2 - mv1", true)]
        [InlineData("I = Δp", "Ft = Δp", true)]
        [InlineData("Ft = p2 - p1", "Ft = Δp", true)]
        [InlineData("Ft = m(v2 - v1)", "Ft = mv2 - mv1", true)]
        public void MomentumTheorem_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("n = V/Vm", "n = m/M", true)]
        [InlineData("n = N/NA", "n = m/M", true)]
        [InlineData("V = nVm", "n = V/Vm", true)]
        [InlineData("m = nM", "n = m/M", true)]
        public void AmountOfSubstance_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("F浮 = ρ液gV排", "F浮 = G排", true)]
        [InlineData("F浮 = m排g", "F浮 = ρ液gV排", true)]
        [InlineData("F浮 = ρgv", "F浮 = ρ液gV排", true)]
        [InlineData("G排 = F浮", "F浮 = G排", true)]
        public void ArchimedesBuoyancy_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Ek1 + Ep1 = Ek2 + Ep2", "ΔEk + ΔEp = 0", true)]
        [InlineData("ΔEk = -ΔEp", "Ek1 + Ep1 = Ek2 + Ep2", true)]
        [InlineData("Ep1 + Ek1 = Ek2 + Ep2", "Ek1 + Ep1 = Ek2 + Ep2", true)]
        public void MechanicalEnergyConservation_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("GMm/r² = mv²/r", "v = √(GM/r)", true)]
        [InlineData("GMm/r² = mω²r", "GMm/r² = mv²/r", true)]
        [InlineData("GM/r = v²", "GMm/r² = mv²/r", true)]
        public void GravitationCentripetal_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        #endregion

        #region 2. 化学方程式反应条件归一与等价判定

        [Theory]
        [InlineData("2H2 + O2 ==点燃== 2H2O", "2H2 + O2 = 2H2O", true)]
        [InlineData("CaCO3 =[高温]= CaO + CO2↑", "CaCO3 = CaO + CO2^", true)]
        [InlineData("2KClO3 ==MnO2,△== 2KCl + 3O2^", "2KClO3 = 2KCl + 3O2↑", true)]
        [InlineData("2H2O ==通电== 2H2↑ + O2↑", "2H2O = 2H2 + O2", true)]
        [InlineData("N2 + 3H2 =[催化剂,高温,高压]= 2NH3", "N2 + 3H2 = 2NH3", true)]
        public void ChemicalReactionWithConditions_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckChemicalEquationEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Fact]
        public void NormalizeElectrochemicalReaction_StripsConditionsAccurately()
        {
            var normalized = PracticeService.NormalizeElectrochemicalReaction("2H2 + O2 ==点燃== 2H2O");
            Assert.Contains("=", normalized);
            Assert.DoesNotContain("点燃", normalized);
        }

        #endregion

        #region 3. 教学反馈与等价原因生成精准度

        [Fact]
        public void GenerateEquivalentMatchReason_ProducesSpecificPedagogicalExplanations()
        {
            var qPhoto = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "Ek = hν - W0" };
            var reasonPhoto = PracticeService.GenerateEquivalentMatchReason(qPhoto, "Ek = hf - W0");
            Assert.Contains("光电效应方程等价", reasonPhoto);

            var qBroglie = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "λ = h/p" };
            var reasonBroglie = PracticeService.GenerateEquivalentMatchReason(qBroglie, "λ = h/(mv)");
            Assert.Contains("德布罗意物质波关系等价", reasonBroglie);

            var qMass = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "E = mc²" };
            var reasonMass = PracticeService.GenerateEquivalentMatchReason(qMass, "ΔE = Δm·c²");
            Assert.Contains("质能方程等价", reasonMass);

            var qJoule = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "Q = I²Rt" };
            var reasonJoule = PracticeService.GenerateEquivalentMatchReason(qJoule, "Q = UIt");
            Assert.Contains("焦耳定律公式等价", reasonJoule);

            var qMom = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "Ft = Δp" };
            var reasonMom = PracticeService.GenerateEquivalentMatchReason(qMom, "Ft = mv2 - mv1");
            Assert.Contains("动量定理公式等价", reasonMom);

            var qBuoy = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "F浮 = ρ液gV排" };
            var reasonBuoy = PracticeService.GenerateEquivalentMatchReason(qBuoy, "F浮 = G排");
            Assert.Contains("阿基米德浮力定律等价", reasonBuoy);

            var qMech = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "Ek1 + Ep1 = Ek2 + Ep2" };
            var reasonMech = PracticeService.GenerateEquivalentMatchReason(qMech, "ΔEk + ΔEp = 0");
            Assert.Contains("机械能守恒定律等价", reasonMech);

            var qGrav = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "GMm/r² = mv²/r" };
            var reasonGrav = PracticeService.GenerateEquivalentMatchReason(qGrav, "v = √(GM/r)");
            Assert.Contains("万有引力与向心力方程等价", reasonGrav);

            var qChem = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "2H2 + O2 = 2H2O" };
            var reasonChem = PracticeService.GenerateEquivalentMatchReason(qChem, "2H2 + O2 ==点燃== 2H2O");
            Assert.Contains("化学反应方程式条件等价", reasonChem);
        }

        #endregion

        #region 4. OCR 选项前缀解析与清洗验证

        [Fact]
        public void ParseLinesToQuestion_RecognizesVariousOcrOptionPrefixes()
        {
            var lines = new List<string>
            {
                "下列关于光的干涉现象描述正确的是：",
                "A．单色光双缝干涉条纹间距与波长成正比",
                "B、白光双缝干涉图样中央为明亮暗条纹",
                "（C）薄膜干涉是光的反射光与透射光叠加形成的",
                "D. 增透膜的厚度通常为光在薄膜中波长的二分之一",
                "答案：A",
                "解析：根据条纹间距公式 Δx = L/d * λ，条纹间距与波长成正比。"
            };

            var question = QuestionImportService.ParseLinesToQuestion(lines, "高中物理", "高三年级", "scan_test.png");

            Assert.NotNull(question);
            Assert.Contains("光的干涉现象", question.Stem);
            Assert.Equal("A", question.CorrectAnswer);

            var options = System.Text.Json.JsonSerializer.Deserialize<List<string>>(question.OptionsJson);
            Assert.NotNull(options);
            Assert.Equal(4, options.Count);
            Assert.StartsWith("A．", options[0]);
            Assert.StartsWith("B、", options[1]);
            Assert.StartsWith("（C）", options[2]);
            Assert.StartsWith("D.", options[3]);

            // 测试 ExtractOptionText 清洗前缀
            var cleanA = QuestionImportService.ExtractOptionText(options, 0);
            var cleanB = QuestionImportService.ExtractOptionText(options, 1);
            var cleanC = QuestionImportService.ExtractOptionText(options, 2);
            var cleanD = QuestionImportService.ExtractOptionText(options, 3);

            Assert.Equal("单色光双缝干涉条纹间距与波长成正比", cleanA);
            Assert.Equal("白光双缝干涉图样中央为明亮暗条纹", cleanB);
            Assert.Equal("薄膜干涉是光的反射光与透射光叠加形成的", cleanC);
            Assert.Equal("增透膜的厚度通常为光在薄膜中波长的二分之一", cleanD);
        }

        [Fact]
        public void ParseLinesToQuestion_HandlesCircledNumbersAndBrackets()
        {
            var lines = new List<string>
            {
                "请选出正确的选项：",
                "① 选项一描述",
                "② 选项二描述",
                "[C] 选项三描述",
                "(D) 选项四描述",
                "答案：C"
            };

            var question = QuestionImportService.ParseLinesToQuestion(lines, "物理", "通用年级", "test.jpg");
            var options = System.Text.Json.JsonSerializer.Deserialize<List<string>>(question.OptionsJson);
            Assert.NotNull(options);
            Assert.Equal(4, options.Count);

            Assert.Equal("选项一描述", QuestionImportService.ExtractOptionText(options, 0));
            Assert.Equal("选项二描述", QuestionImportService.ExtractOptionText(options, 1));
            Assert.Equal("选项三描述", QuestionImportService.ExtractOptionText(options, 2));
            Assert.Equal("选项四描述", QuestionImportService.ExtractOptionText(options, 3));
        }

        #endregion

        #region 5. 系统健康数据自愈深度清洗验证

        [Fact]
        public async Task SystemHealthService_DeepHealSystemDataAsync_CleansInvisibleAndHtmlEntities()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            try
            {
                var q = new Question
                {
                    Id = Guid.NewGuid(),
                    Subject = "初中物理",
                    Category = "力学",
                    GradeTarget = "初中二年级",
                    Type = QuestionType.SingleChoice,
                    Stem = "测试题干&ldquo;带有引号&rdquo;与不可见空格\u00A0以及符号&plusmn;5&deg;",
                    CorrectAnswer = "A",
                    StandardAnalysis = "解析包含&lsquo;单引号&rsquo;与&times;乘号和&divide;除号",
                    OptionsJson = "[\"A. 正确\", \"B. 错误\"]"
                };
                context.Questions.Add(q);
                await context.SaveChangesAsync();

                var healthService = new SystemHealthService(context, null);
                var healedCount = await healthService.HealCorruptedQuestionsAsync();

                Assert.True(healedCount >= 0);
                var healedQ = await context.Questions.FirstAsync(item => item.Id == q.Id);
                Assert.DoesNotContain("&ldquo;", healedQ.Stem);
                Assert.DoesNotContain("&rdquo;", healedQ.Stem);
                Assert.DoesNotContain("&plusmn;", healedQ.Stem);
                Assert.DoesNotContain("&deg;", healedQ.Stem);
                Assert.DoesNotContain("\u00A0", healedQ.Stem);
                Assert.Contains("“带有引号”", healedQ.Stem);
                Assert.Contains("±5°", healedQ.Stem);

                Assert.DoesNotContain("&lsquo;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&rsquo;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&times;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&divide;", healedQ.StandardAnalysis);
                Assert.Contains("‘单引号’", healedQ.StandardAnalysis);
                Assert.Contains("×", healedQ.StandardAnalysis);
                Assert.Contains("÷", healedQ.StandardAnalysis);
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
