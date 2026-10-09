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
    /// 系统架构与用户体验顶峰飞升自动化测试套件：
    /// 1. 理科核心物理定律与公式等价判定（Groups 70-78：磁场圆周运动、单摆简谐、双缝干涉、理想气体状态方程、薄透镜成像、玻尔跃迁、圆锥曲线离心率、盖斯定律、电功率综合）
    /// 2. 教学反馈与等价原因生成精准度
    /// 3. OCR 扩展选项前缀解析与智能清洗
    /// 4. 系统健康数据自愈深度清洗（希腊字母、数学符号、不等于、无穷、渐近转义实体）
    /// </summary>
    public class ArchitectAndUxOmniSummitAscensionTests
    {
        #region 1. 理科核心物理/数学/化学公式等价判定

        [Theory]
        [InlineData("qvB = mv²/r", "r = mv/(qB)", true)]
        [InlineData("T = 2πm/(qB)", "T = 2πr/v", true)]
        [InlineData("mv = qBr", "r = mv/(qB)", true)]
        [InlineData("r = mv/qb", "r = mv/(qb)", true)]
        public void MagneticCircularMotion_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("T = 2π√(L/g)", "g = 4π²L/T²", true)]
        [InlineData("T² = 4π²L/g", "T = 2π√(L/g)", true)]
        [InlineData("L = gT²/(4π²)", "g = 4π²L/T²", true)]
        [InlineData("4π²l/g = t²", "T² = 4π²L/g", true)]
        public void PendulumPeriod_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Δx = (L/d)λ", "λ = dΔx/L", true)]
        [InlineData("L = dΔx/λ", "d = Lλ/Δx", true)]
        [InlineData("Δx = lλ/d", "Δx = (L/d)λ", true)]
        [InlineData("d = lλ/δx", "λ = dΔx/L", true)]
        public void DoubleSlitInterference_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("pV = nRT", "p = nRT/V", true)]
        [InlineData("n = pV/(RT)", "pV = nRT", true)]
        [InlineData("pV = (m/M)RT", "pV = nRT", true)]
        [InlineData("V = nRT/p", "pV = nRT", true)]
        public void IdealGasClapeyron_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("1/u + 1/v = 1/f", "1/f = 1/u + 1/v", true)]
        [InlineData("1/v + 1/u = 1/f", "1/u + 1/v = 1/f", true)]
        [InlineData("f = uv/(u+v)", "1/u + 1/v = 1/f", true)]
        [InlineData("f = (uv)/(u+v)", "1/f = 1/u + 1/v", true)]
        public void ThinLensGauss_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("hν = Em - En", "hf = Em - En", true)]
        [InlineData("ΔE = Em - En", "hν = Em - En", true)]
        [InlineData("hν = E2 - E1", "hf = E2 - E1", true)]
        [InlineData("Em - En = hν", "hν = Em - En", true)]
        public void BohrEnergyLevelTransition_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("e = c/a", "c = ea", true)]
        [InlineData("a = c/e", "e = c/a", true)]
        [InlineData("e² = 1 - b²/a²", "e = √(1 - b²/a²)", true)]
        [InlineData("e² = 1 + b²/a²", "1 + b²/a² = e²", true)]
        public void ConicEccentricity_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("ΔH = ΔH1 + ΔH2", "ΔH = ΔH2 + ΔH1", true)]
        [InlineData("ΔH - ΔH1 = ΔH2", "ΔH = ΔH1 + ΔH2", true)]
        [InlineData("ΔH1 + ΔH2 = ΔH", "ΔH = ΔH1 + ΔH2", true)]
        public void HessLawEnthalpy_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("P = I²R", "P = U²/R", true)]
        [InlineData("P = UI", "P = I²R", true)]
        [InlineData("U = P/I", "P = UI", true)]
        [InlineData("I = P/U", "P = UI", true)]
        public void ElectricPower_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("T = 2π√(LC)", "f = 1/(2π√(LC))", true)]
        [InlineData("T² = 4π²LC", "T = 2π√(LC)", true)]
        [InlineData("LC = T²/(4π²)", "T² = 4π²LC", true)]
        [InlineData("ω = 1/√(LC)", "T = 2π√(LC)", true)]
        public void LcOscillation_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("U = Um/√2", "Um = √2U", true)]
        [InlineData("U = 0.707Um", "U = Um/√2", true)]
        [InlineData("I = Im/√2", "Im = √2I", true)]
        [InlineData("I = √2/2*Im", "I = Im/√2", true)]
        public void AcEffectivePeak_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("Q = cmΔt", "c = Q/(mΔt)", true)]
        [InlineData("m = Q/(cΔt)", "Q = cmΔt", true)]
        [InlineData("Δt = Q/(cm)", "Q = cmΔt", true)]
        public void HeatCapacityTransfer_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("v = Δc/Δt", "Δc = vΔt", true)]
        [InlineData("Δt = Δc/v", "v = Δc/Δt", true)]
        public void ReactionRate_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("c = 1000ρw/M", "w = cM/(1000ρ)", true)]
        [InlineData("M = 1000ρw/c", "c = 1000ρw/M", true)]
        [InlineData("c = 1000ρω/M", "c = 1000ρw/M", true)]
        public void MolarityMassFraction_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("d = |Ax0+By0+C|/√(A²+B²)", "d = (Ax0+By0+C)/√(A²+B²)", true)]
        public void PointToLineDistance_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("S = 1/2*ab*sinC", "S = 0.5bcsinA", true)]
        [InlineData("S = 0.5acsinB", "S = 1/2*ab*sinC", true)]
        public void TriangleSineArea_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("n = sinθ1/sinθ2", "n1sinθ1 = n2sinθ2", true)]
        [InlineData("n = sini/sinr", "n = sinθ1/sinθ2", true)]
        public void SnellRefraction_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("U = IB/(nqd)", "UH = IB/(nqd)", true)]
        [InlineData("nq = IB/(Ud)", "U = IB/(nqd)", true)]
        public void HallVoltage_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData("E = kQ/r²", "r² = kQ/E", true)]
        [InlineData("r = √(kQ/E)", "E = kQ/r²", true)]
        public void ElectricFieldPointCharge_Equivalence_EvaluatesCorrectly(string user, string correct, bool expected)
        {
            var result = PracticeService.CheckPhysicsFormulaEquivalence(user, correct);
            Assert.Equal(expected, result);
        }

        #endregion

        #region 2. 教学反馈与等价原因生成精准度

        [Fact]
        public void GenerateEquivalentMatchReason_ProducesSpecificPedagogicalExplanations_ForNewGroups()
        {
            var qMagnetic = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "r = mv/(qB)" };
            var reasonMagnetic = PracticeService.GenerateEquivalentMatchReason(qMagnetic, "qvB = mv²/r");
            Assert.Contains("磁场带电粒子圆周运动公式等价", reasonMagnetic);

            var qPendulum = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "T = 2π√(L/g)" };
            var reasonPendulum = PracticeService.GenerateEquivalentMatchReason(qPendulum, "g = 4π²L/T²");
            Assert.Contains("单摆周期与重力加速度公式等价", reasonPendulum);

            var qInterference = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "Δx = (L/d)λ" };
            var reasonInterference = PracticeService.GenerateEquivalentMatchReason(qInterference, "λ = dΔx/L");
            Assert.Contains("双缝干涉条纹间距公式等价", reasonInterference);

            var qGas = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "pV = nRT" };
            var reasonGas = PracticeService.GenerateEquivalentMatchReason(qGas, "p = nRT/V");
            Assert.Contains("理想气体状态方程等价", reasonGas);

            var qLens = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "1/u + 1/v = 1/f" };
            var reasonLens = PracticeService.GenerateEquivalentMatchReason(qLens, "f = uv/(u+v)");
            Assert.Contains("透镜成像公式等价", reasonLens);

            var qBohr = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "hν = Em - En" };
            var reasonBohr = PracticeService.GenerateEquivalentMatchReason(qBohr, "hf = Em - En");
            Assert.Contains("玻尔氢原子能级跃迁公式等价", reasonBohr);

            var qEccentricity = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "e = c/a" };
            var reasonEccentricity = PracticeService.GenerateEquivalentMatchReason(qEccentricity, "c = ea");
            Assert.Contains("圆锥曲线离心率公式等价", reasonEccentricity);

            var qHess = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "ΔH = ΔH1 + ΔH2" };
            var reasonHess = PracticeService.GenerateEquivalentMatchReason(qHess, "ΔH - ΔH1 = ΔH2");
            Assert.Contains("盖斯定律与反应热焓变等价", reasonHess);

            var qPower = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "P = UI" };
            var reasonPower = PracticeService.GenerateEquivalentMatchReason(qPower, "P = I²R");
            Assert.Contains("电功率综合公式等价", reasonPower);

            var qLc = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "T = 2π√(LC)" };
            var reasonLc = PracticeService.GenerateEquivalentMatchReason(qLc, "f = 1/(2π√(LC))");
            Assert.Contains("LC振荡电路周期与频率公式等价", reasonLc);

            var qAc = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "U = Um/√2" };
            var reasonAc = PracticeService.GenerateEquivalentMatchReason(qAc, "Um = √2U");
            Assert.Contains("交变电流有效值与最大值关系等价", reasonAc);

            var qHeat = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "Q = cmΔt" };
            var reasonHeat = PracticeService.GenerateEquivalentMatchReason(qHeat, "c = Q/(mΔt)");
            Assert.Contains("比热容与热量计算公式等价", reasonHeat);

            var qRate = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "v = Δc/Δt" };
            var reasonRate = PracticeService.GenerateEquivalentMatchReason(qRate, "Δc = vΔt");
            Assert.Contains("化学反应速率公式等价", reasonRate);

            var qMolarity = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "c = 1000ρw/M" };
            var reasonMolarity = PracticeService.GenerateEquivalentMatchReason(qMolarity, "w = cM/(1000ρ)");
            Assert.Contains("物质的量浓度与质量分数换算等价", reasonMolarity);

            var qDist = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "d = |Ax0+By0+C|/√(A²+B²)" };
            var reasonDist = PracticeService.GenerateEquivalentMatchReason(qDist, "d = (Ax0+By0+C)/√(A²+B²)");
            Assert.Contains("点到直线距离公式等价", reasonDist);

            var qSineArea = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "S = 1/2*ab*sinC" };
            var reasonSineArea = PracticeService.GenerateEquivalentMatchReason(qSineArea, "S = 0.5bcsinA");
            Assert.Contains("三角形面积正弦公式等价", reasonSineArea);

            var qSnell = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "n = sinθ1/sinθ2" };
            var reasonSnell = PracticeService.GenerateEquivalentMatchReason(qSnell, "n1sinθ1 = n2sinθ2");
            Assert.Contains("光的折射定律等价", reasonSnell);

            var qHall = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "UH = IB/(nqd)" };
            var reasonHall = PracticeService.GenerateEquivalentMatchReason(qHall, "U = IB/(nqd)");
            Assert.Contains("霍尔效应电势差公式等价", reasonHall);

            var qPointField = new Question { Type = QuestionType.FillInBlank, CorrectAnswer = "E = kQ/r²" };
            var reasonPointField = PracticeService.GenerateEquivalentMatchReason(qPointField, "r² = kQ/E");
            Assert.Contains("点电荷电场强度公式等价", reasonPointField);
        }

        #endregion

        #region 3. OCR 扩展选项前缀解析与清洗验证

        [Fact]
        public void ParseLinesToQuestion_RecognizesColonDashBracketsOptionPrefixes()
        {
            var lines = new List<string>
            {
                "下列关于电磁感应的说法正确的是：",
                "A: 感应电流的磁场总是阻碍引起感应电流的磁通量的变化",
                "B：回路中磁通量最大时感应电动势一定最大",
                "C- 自感电动势的方向总是与原电流方向相反",
                "【D】穿过闭合电路的磁通量发生变化时电路中一定有感应电流",
                "答案：A",
                "解析：根据楞次定律，感应电流的磁场总是阻碍引起感应电流的磁通量的变化。"
            };

            var question = QuestionImportService.ParseLinesToQuestion(lines, "高中物理", "高三年级", "ocr_test_prefixes.png");

            Assert.NotNull(question);
            Assert.Contains("电磁感应的说法正确", question.Stem);
            Assert.Equal("A", question.CorrectAnswer);

            var options = System.Text.Json.JsonSerializer.Deserialize<List<string>>(question.OptionsJson);
            Assert.NotNull(options);
            Assert.Equal(4, options.Count);

            // 清洗验证
            Assert.Equal("感应电流的磁场总是阻碍引起感应电流的磁通量的变化", QuestionImportService.ExtractOptionText(options, 0));
            Assert.Equal("回路中磁通量最大时感应电动势一定最大", QuestionImportService.ExtractOptionText(options, 1));
            Assert.Equal("自感电动势的方向总是与原电流方向相反", QuestionImportService.ExtractOptionText(options, 2));
            Assert.Equal("穿过闭合电路的磁通量发生变化时电路中一定有感应电流", QuestionImportService.ExtractOptionText(options, 3));
        }

        [Fact]
        public void ParseLinesToQuestion_RecognizesSingleCloseParenAndNumberedParens()
        {
            var lines = new List<string>
            {
                "下列关于生物学实验的描述正确的是：",
                "A) 斐林试剂与双缩脲试剂所用化学成分完全相同",
                "B）苏丹Ⅲ染液可将花生子叶脂肪颗粒染成橘黄色",
                "(1) 观察质壁分离可选择洋葱鳞片叶外表皮",
                "（2）线粒体染色需使用甲基绿染色剂",
                "答案：B"
            };

            var question = QuestionImportService.ParseLinesToQuestion(lines, "高中生物", "高二年级", "bio_scan.jpg");
            var options = System.Text.Json.JsonSerializer.Deserialize<List<string>>(question.OptionsJson);

            Assert.NotNull(options);
            Assert.Equal(4, options.Count);

            Assert.Equal("斐林试剂与双缩脲试剂所用化学成分完全相同", QuestionImportService.ExtractOptionText(options, 0));
            Assert.Equal("苏丹Ⅲ染液可将花生子叶脂肪颗粒染成橘黄色", QuestionImportService.ExtractOptionText(options, 1));
            Assert.Equal("观察质壁分离可选择洋葱鳞片叶外表皮", QuestionImportService.ExtractOptionText(options, 2));
            Assert.Equal("线粒体染色需使用甲基绿染色剂", QuestionImportService.ExtractOptionText(options, 3));
        }

        [Fact]
        public void ParseLinesToQuestion_RecognizesAdvancedOptionAndAnswerAnalysisPrefixes()
        {
            var lines = new List<string>
            {
                "下列关于近代物理的说法中正确的是：",
                "A> 普朗克提出了量子假说成功解释了黑体辐射规律",
                "选项B：玻尔原子模型完全否定了卢瑟福核式结构学说",
                "C项- 德布罗意首先提出了电子自旋假说",
                "D. 放射性元素的半衰期随外界压强升高而显著变短",
                "【参考答案】A",
                "【详细解答】普朗克在研究黑体辐射时提出能量子假说，奠定了量子论基石；玻尔模型是在卢瑟福核式结构基础上提出的。"
            };

            var question = QuestionImportService.ParseLinesToQuestion(lines, "高中物理", "高三年级", "modern_physics.png");
            Assert.NotNull(question);
            Assert.Equal("A", question.CorrectAnswer);
            Assert.Contains("普朗克在研究黑体辐射时提出能量子假说", question.StandardAnalysis);

            var options = System.Text.Json.JsonSerializer.Deserialize<List<string>>(question.OptionsJson);
            Assert.NotNull(options);
            Assert.Equal(4, options.Count);
            Assert.Equal("普朗克提出了量子假说成功解释了黑体辐射规律", QuestionImportService.ExtractOptionText(options, 0));
            Assert.Equal("玻尔原子模型完全否定了卢瑟福核式结构学说", QuestionImportService.ExtractOptionText(options, 1));
            Assert.Equal("德布罗意首先提出了电子自旋假说", QuestionImportService.ExtractOptionText(options, 2));
            Assert.Equal("放射性元素的半衰期随外界压强升高而显著变短", QuestionImportService.ExtractOptionText(options, 3));
        }

        #endregion

        #region 4. 系统健康数据自愈深度清洗验证

        [Fact]
        public async Task SystemHealthService_DeepHealSystemDataAsync_CleansGreekAndMathEntities()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            try
            {
                var q = new Question
                {
                    Id = Guid.NewGuid(),
                    Subject = "高中数学",
                    Category = "函数与导数",
                    GradeTarget = "高二年级",
                    Type = QuestionType.SingleChoice,
                    Stem = "若不等式&alpha;&le;&beta;&plusmn;&gamma;且x&ne;0，求解区间[&minus;&infin;, &infin;]&hellip;",
                    CorrectAnswer = "A",
                    StandardAnalysis = "解析：当&lambda;&ge;1时，&Delta;&asymp;0，方程有解&mdash;详见推导",
                    OptionsJson = "[\"A. 正确\", \"B. 错误\"]"
                };
                context.Questions.Add(q);
                await context.SaveChangesAsync();

                var healthService = new SystemHealthService(context, null);
                var healedCount = await healthService.HealCorruptedQuestionsAsync();

                Assert.True(healedCount >= 0);
                var healedQ = await context.Questions.FirstAsync(item => item.Id == q.Id);

                // 实体已被转换为纯净 Unicode 字符
                Assert.DoesNotContain("&alpha;", healedQ.Stem);
                Assert.DoesNotContain("&le;", healedQ.Stem);
                Assert.DoesNotContain("&beta;", healedQ.Stem);
                Assert.DoesNotContain("&plusmn;", healedQ.Stem);
                Assert.DoesNotContain("&gamma;", healedQ.Stem);
                Assert.DoesNotContain("&ne;", healedQ.Stem);
                Assert.DoesNotContain("&infin;", healedQ.Stem);
                Assert.DoesNotContain("&hellip;", healedQ.Stem);

                Assert.Contains("α≤β±γ", healedQ.Stem);
                Assert.Contains("≠", healedQ.Stem);
                Assert.Contains("∞", healedQ.Stem);
                Assert.Contains("…", healedQ.Stem);

                Assert.DoesNotContain("&lambda;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&ge;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&Delta;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&asymp;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&mdash;", healedQ.StandardAnalysis);

                Assert.Contains("λ≥1", healedQ.StandardAnalysis);
                Assert.Contains("Δ≈0", healedQ.StandardAnalysis);
                Assert.Contains("—", healedQ.StandardAnalysis);
            }
            finally
            {
                context.Dispose();
                connection.Dispose();
            }
        }

        [Fact]
        public async Task SystemHealthService_DeepHealSystemDataAsync_CleansExtendedScientificEntities()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            try
            {
                var q = new Question
                {
                    Id = Guid.NewGuid(),
                    Subject = "高中物理",
                    Category = "电磁学与近代物理",
                    GradeTarget = "高三年级",
                    Type = QuestionType.SingleChoice,
                    Stem = "计算剪切应力&tau;、光子频率&nu;与电阻率&rho;，求磁通量&phi;与感应电动势&epsilon;之比&#8730;2&#960;，以及级数&#8721;总和：",
                    CorrectAnswer = "A",
                    StandardAnalysis = "详解：由法拉第电磁感应定律与欧姆定律综合推导，积分&#8747;E·dl = -d&Phi;/dt，正比关系为&#8733;常数。",
                    OptionsJson = "[\"A. 正确\", \"B. 错误\"]"
                };
                context.Questions.Add(q);
                await context.SaveChangesAsync();

                var healthService = new SystemHealthService(context, null);
                var healedCount = await healthService.HealCorruptedQuestionsAsync();

                Assert.True(healedCount >= 0);
                var healedQ = await context.Questions.FirstAsync(item => item.Id == q.Id);

                Assert.DoesNotContain("&tau;", healedQ.Stem);
                Assert.DoesNotContain("&nu;", healedQ.Stem);
                Assert.DoesNotContain("&rho;", healedQ.Stem);
                Assert.DoesNotContain("&phi;", healedQ.Stem);
                Assert.DoesNotContain("&epsilon;", healedQ.Stem);
                Assert.DoesNotContain("&#8730;", healedQ.Stem);
                Assert.DoesNotContain("&#960;", healedQ.Stem);
                Assert.DoesNotContain("&#8721;", healedQ.Stem);

                Assert.Contains("τ", healedQ.Stem);
                Assert.Contains("ν", healedQ.Stem);
                Assert.Contains("ρ", healedQ.Stem);
                Assert.Contains("φ", healedQ.Stem);
                Assert.Contains("ε", healedQ.Stem);
                Assert.Contains("√2π", healedQ.Stem);
                Assert.Contains("∑", healedQ.Stem);

                Assert.DoesNotContain("&#8747;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&Phi;", healedQ.StandardAnalysis);
                Assert.DoesNotContain("&#8733;", healedQ.StandardAnalysis);

                Assert.Contains("∫", healedQ.StandardAnalysis);
                Assert.Contains("Φ", healedQ.StandardAnalysis);
                Assert.Contains("∝", healedQ.StandardAnalysis);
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
