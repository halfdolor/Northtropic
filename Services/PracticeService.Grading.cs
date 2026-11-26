using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;

namespace Northtropic.Services
{
    public partial class PracticeService : IPracticeService
    {
        public static string GenerateEquivalentMatchReason(string user, string correct, QuestionType type = QuestionType.FillInBlank)
        {
            var q = new Question { CorrectAnswer = correct, Type = type };
            return GenerateEquivalentMatchReason(q, user);
        }

        public static string GenerateEquivalentMatchReason(Question question, string rawUserAnswer)
        {
            var user = (rawUserAnswer ?? "").Trim();
            var correct = (question.CorrectAnswer ?? "").Trim();

            if (question.Type == QuestionType.SingleChoice)
            {
                return $"选项映射等价：已将您的作答 [{user}] 自动规范识别为标准选项 [{correct}]";
            }
            if (question.Type == QuestionType.MultipleChoice)
            {
                return $"多选格式等价：已自动识别选项组合与无序表达，对应标准选项 [{correct}]";
            }
            if (question.Type == QuestionType.FillInBlank)
            {
                if (TryNormalizeJudgement(user, out _) && TryNormalizeJudgement(correct, out _))
                {
                    return "判断题判定等价：已自动识别对错真假判定逻辑与标准答案一致";
                }

                var normU = user.Replace(" ", "").ToLowerInvariant();
                var normC = correct.Replace(" ", "").ToLowerInvariant();

                // 物理与理化核心经典定律与公式等价 (优先于泛用向量代数与粗粒度正则匹配)
                if (CheckPhysicsFormulaEquivalence(user, correct) || CheckPhysicsFormulaEquivalence(normU, normC))
                {
                    var cleanU = normU.Replace("·", "").Replace("\\cdot", "").Replace("\\times", "").Replace("*", "").Replace("（", "(").Replace("）", ")").Replace("＝", "=");
                    cleanU = System.Text.RegularExpressions.Regex.Replace(cleanU, @"\\frac\{([^}]+)\}\{([^}]+)\}", "$1/$2");
                    cleanU = cleanU.Replace("^2", "²").Replace("^{2}", "²").Replace("^3", "³").Replace("^{3}", "³")
                                   .Replace("Δ", "δ").Replace("\\delta", "δ").Replace("\\Delta", "δ")
                                   .Replace("\\omega", "ω").Replace("\\pi", "π").Replace("\\lambda", "λ")
                                   .Replace("\\theta", "θ").Replace("\\mu", "μ").Replace("\\rho", "ρ")
                                   .Replace("\\phi", "φ").Replace("\\Phi", "φ").Replace("\\eta", "η")
                                   .Replace("\\nu", "ν").Replace("\\tau", "τ").Replace("\\epsilon", "ε")
                                   .Replace("\\sqrt", "√").Replace("sqrt", "√");
                    cleanU = cleanU.Replace("r_{n}", "rn").Replace("r_n", "rn").Replace("r_{1}", "r1").Replace("r_1", "r1")
                                   .Replace("v_{0}", "v0").Replace("v_0", "v0").Replace("t_{1}", "t1").Replace("t_1", "t1")
                                   .Replace("p_{1}", "p1").Replace("p_1", "p1").Replace("v_{1}", "v1").Replace("v_1", "v1")
                                   .Replace("q_{1}", "q1").Replace("q_1", "q1").Replace("q_{2}", "q2").Replace("q_2", "q2");
                    var cleanC = normC.Replace("·", "").Replace("\\cdot", "").Replace("\\times", "").Replace("*", "").Replace("（", "(").Replace("）", ")").Replace("＝", "=");
                    cleanC = System.Text.RegularExpressions.Regex.Replace(cleanC, @"\\frac\{([^}]+)\}\{([^}]+)\}", "$1/$2");
                    cleanC = cleanC.Replace("^2", "²").Replace("^{2}", "²").Replace("^3", "³").Replace("^{3}", "³")
                                   .Replace("Δ", "δ").Replace("\\delta", "δ").Replace("\\Delta", "δ")
                                   .Replace("\\omega", "ω").Replace("\\pi", "π").Replace("\\lambda", "λ")
                                   .Replace("\\theta", "θ").Replace("\\mu", "μ").Replace("\\rho", "ρ")
                                   .Replace("\\phi", "φ").Replace("\\Phi", "φ").Replace("\\eta", "η")
                                   .Replace("\\nu", "ν").Replace("\\tau", "τ").Replace("\\epsilon", "ε")
                                   .Replace("\\sqrt", "√").Replace("sqrt", "√");
                    cleanC = cleanC.Replace("r_{n}", "rn").Replace("r_n", "rn").Replace("r_{1}", "r1").Replace("r_1", "r1")
                                   .Replace("v_{0}", "v0").Replace("v_0", "v0").Replace("t_{1}", "t1").Replace("t_1", "t1")
                                   .Replace("p_{1}", "p1").Replace("p_1", "p1").Replace("v_{1}", "v1").Replace("v_1", "v1")
                                   .Replace("q_{1}", "q1").Replace("q_1", "q1").Replace("q_{2}", "q2").Replace("q_2", "q2");

                    if (cleanU.Contains("u=ed") || cleanC.Contains("u=ed") || cleanU.Contains("e=u/d") || cleanC.Contains("e=u/d") || cleanU.Contains("d=u/e") || cleanC.Contains("d=u/e") ||
                        cleanU.Contains("u=de") || cleanC.Contains("u=de") || cleanU.Contains("ed=u") || cleanC.Contains("ed=u") || cleanU.Contains("de=u") || cleanC.Contains("de=u"))
                    {
                        return $"电场电势差与场强关系等价：已自动识别匀强电场 U=Ed 与 E=U/d 代数变形等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("f=qe") || cleanC.Contains("f=qe") || cleanU.Contains("e=f/q") || cleanC.Contains("e=f/q") || cleanU.Contains("q=f/e") || cleanC.Contains("q=f/e") ||
                        cleanU.Contains("f=eq") || cleanC.Contains("f=eq") || cleanU.Contains("qe=f") || cleanC.Contains("qe=f") || cleanU.Contains("eq=f") || cleanC.Contains("eq=f"))
                    {
                        return $"电场力公式等价：已自动识别静电场力 F=qE 与 E=F/q 代数变形等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("q/m") || cleanC.Contains("q/m") || cleanU.Contains("q/q") || cleanC.Contains("q/q") ||
                        cleanU.Contains("q/v") || cleanC.Contains("q/v") || cleanU.Contains("q=mq") || cleanC.Contains("q=mq") ||
                        cleanU.Contains("q=qm") || cleanC.Contains("q=qm") || cleanU.Contains("q=vq") || cleanC.Contains("q=vq") ||
                        cleanU.Contains("q=qv") || cleanC.Contains("q=qv") || cleanU.Contains("mq=q") || cleanC.Contains("mq=q") ||
                        cleanU.Contains("vq=q") || cleanC.Contains("vq=q"))
                    {
                        return $"燃料热值公式等价：已自动识别热学热值 Q=mq 或 Q=Vq 的参数移项等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("g=mg") || cleanC.Contains("g=mg") || cleanU.Contains("mg=g") || cleanC.Contains("mg=g") ||
                        cleanU.Contains("m=g/g") || cleanC.Contains("m=g/g") || cleanU.Contains("g=g/m") || cleanC.Contains("g=g/m"))
                    {
                        return $"重力公式等价：已自动识别重力与质量关系 G=mg 及其移项等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("p1/t1") || cleanC.Contains("p1/t1") || cleanU.Contains("p1v1") || cleanC.Contains("p1v1") ||
                        cleanU.Contains("v1/t1") || cleanC.Contains("v1/t1") || cleanU.Contains("p1/p2") || cleanC.Contains("p1/p2") ||
                        cleanU.Contains("v1/v2") || cleanC.Contains("v1/v2") || cleanU.Contains("t1/t2") || cleanC.Contains("t1/t2") ||
                        cleanU.Contains("pv=c") || cleanC.Contains("pv=c") || cleanU.Contains("p/t=c") || cleanC.Contains("p/t=c") ||
                        cleanU.Contains("v/t=c") || cleanC.Contains("v/t=c") || cleanU.Contains("p1v1/t1") || cleanC.Contains("p1v1/t1") ||
                        cleanU.Contains("p1v1t2") || cleanC.Contains("p1v1t2"))
                    {
                        return $"理想气体状态与实验定律等价：已自动识别理想气体分态状态方程或玻意耳/查理/盖-吕萨克定律等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("(x-h)") || cleanC.Contains("(x-h)") || cleanU.Contains("-b/(2a)") || cleanC.Contains("-b/(2a)") || cleanU.Contains("-b/2a") || cleanC.Contains("-b/2a"))
                    {
                        return $"二次函数顶点与对称轴等价：已自动识别二次函数顶点式 y=a(x-h)²+k 或对称轴 x=-b/(2a) 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if ((cleanU.Contains("(x-a)") || cleanC.Contains("(x-a)") || cleanU.Contains("(x-x0)") || cleanC.Contains("(x-x0)")) &&
                        (cleanU.Contains("r²") || cleanC.Contains("r²") || cleanU.Contains("r^2") || cleanC.Contains("r^2")))
                    {
                        return $"圆的标准方程等价：已自动识别解析几何圆的标准方程 (x-a)²+(y-b)²=r² 平方项次序与移项等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("kw") || cleanC.Contains("kw") ||
                        cleanU.Contains("10^-14") || cleanC.Contains("10^-14") ||
                        (cleanU.Contains("[h+]") && cleanU.Contains("[oh-]")) || (cleanC.Contains("[h+]") && cleanC.Contains("[oh-]")) ||
                        (cleanU.Contains("c(h+)") && cleanU.Contains("c(oh-)")) || (cleanC.Contains("c(h+)") && cleanC.Contains("c(oh-)")))
                    {
                        return $"水的离子积常数等价：已自动识别水的离子积 Kw=[H+][OH-] 及其常数值 1.0×10^-14 表达等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("em-en") || cleanC.Contains("em-en") || cleanU.Contains("e2-e1") || cleanC.Contains("e2-e1"))
                    {
                        return $"玻尔氢原子能级跃迁公式等价：已自动识别能级跃迁吸收/辐射光子能量 hν=Em-En 与普朗克频率关系等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("hν") || cleanC.Contains("hν") || cleanU.Contains("ek=hf") || cleanC.Contains("ek=hf") || cleanU.Contains("ek=hν") || cleanC.Contains("ek=hν") || cleanU.Contains("ek=hc/λ") || cleanC.Contains("ek=hc/λ") || cleanU.Contains("hf-w0") || cleanC.Contains("hf-w0"))
                    {
                        return $"光电效应方程等价：已自动识别爱因斯坦光电效应方程 Ek=hν-W0 及其极限波长与代数变形等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("λ=h/p") || cleanC.Contains("λ=h/p") || cleanU.Contains("p=h/λ") || cleanC.Contains("p=h/λ") || cleanU.Contains("h=pλ") || cleanC.Contains("h=pλ") || cleanU.Contains("λ=h/(mv)") || cleanC.Contains("λ=h/(mv)") || cleanU.Contains("mv=h/λ") || cleanC.Contains("mv=h/λ"))
                    {
                        return $"德布罗意物质波关系等价：已自动识别物质波长 λ=h/p 及动量转换代数等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("e=mc²") || cleanC.Contains("e=mc²") || cleanU.Contains("mc²=e") || cleanC.Contains("mc²=e") || cleanU.Contains("m=e/c²") || cleanC.Contains("m=e/c²") || cleanU.Contains("δe=δmc²") || cleanC.Contains("δe=δmc²") || cleanU.Contains("δm=δe/c²") || cleanC.Contains("δm=δe/c²"))
                    {
                        return $"质能方程等价：已自动识别爱因斯坦质能守恒方程 E=mc² 及其静质量/释放能量变体等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("δu=w+q") || cleanC.Contains("δu=w+q") || cleanU.Contains("δu=q+w") || cleanC.Contains("δu=q+w") || cleanU.Contains("w+q=δu") || cleanC.Contains("w+q=δu") || cleanU.Contains("q=δu-w") || cleanC.Contains("q=δu-w") || cleanU.Contains("w=δu-q") || cleanC.Contains("w=δu-q"))
                    {
                        return $"热力学第一定律等价：已自动识别热力学第一定律 ΔU=W+Q 内能增量、做功与吸收热量等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("i²rt") || cleanC.Contains("i²rt") || cleanU.Contains("q=i²rt") || cleanC.Contains("q=i²rt") || cleanU.Contains("u²t/r") || cleanC.Contains("u²t/r") || cleanU.Contains("(u²t)/r") || cleanC.Contains("(u²t)/r") || cleanU.Contains("q=uit") || cleanC.Contains("q=uit"))
                    {
                        return $"焦耳定律公式等价：已自动识别电热公式 Q=I²Rt、Q=UIt 与 Q=U²t/R 参数移项等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("ft=δp") || cleanC.Contains("ft=δp") || cleanU.Contains("δp=ft") || cleanC.Contains("δp=ft") || cleanU.Contains("i=δp") || cleanC.Contains("i=δp") || cleanU.Contains("ft=mv2-mv1") || cleanC.Contains("ft=mv2-mv1") || cleanU.Contains("ft=p2-p1") || cleanC.Contains("ft=p2-p1"))
                    {
                        return $"动量定理公式等价：已自动识别冲量与动量定理 Ft=Δp 及其分量代数等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("n=v/vm") || cleanC.Contains("n=v/vm") || cleanU.Contains("v=nvm") || cleanC.Contains("v=nvm") || cleanU.Contains("vm=v/n") || cleanC.Contains("vm=v/n") || cleanU.Contains("n=m/m") || cleanC.Contains("n=m/m") || cleanU.Contains("m=nm") || cleanC.Contains("m=nm") || cleanU.Contains("n=n/na") || cleanC.Contains("n=n/na"))
                    {
                        return $"物质的量与摩尔量公式等价：已自动识别物质的量基本转化关系 n=V/Vm 与 n=m/M 等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("f浮=ρ液gv排") || cleanC.Contains("f浮=ρ液gv排") || cleanU.Contains("f浮=ρgv") || cleanC.Contains("f浮=ρgv") || cleanU.Contains("f浮=g排") || cleanC.Contains("f浮=g排") || cleanU.Contains("f浮=m排g") || cleanC.Contains("f浮=m排g"))
                    {
                        return $"阿基米德浮力定律等价：已自动识别浮力原理 F浮=ρ液gV排 与 F浮=G排 符号参数等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("ek1+ep1") || cleanC.Contains("ek1+ep1") || cleanU.Contains("ek2+ep2") || cleanC.Contains("ek2+ep2") || cleanU.Contains("δek+δep=0") || cleanC.Contains("δek+δep=0") || cleanU.Contains("δek=-δep") || cleanC.Contains("δek=-δep"))
                    {
                        return $"机械能守恒定律等价：已自动识别动能与势能守恒关系 Ek1+Ep1=Ek2+Ep2 或 ΔEk+ΔEp=0 等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("qb/(2πm)") || cleanC.Contains("qb/(2πm)") || cleanU.Contains("qb/2πm") || cleanC.Contains("qb/2πm") || cleanU.Contains("2πmf") || cleanC.Contains("2πmf") || cleanU.Contains("ω=qb/m") || cleanC.Contains("ω=qb/m"))
                    {
                        return $"回旋加速器回旋频率与周期等价：已自动识别带电粒子磁场回旋周期 T=2πm/(qB) 与回旋频率 f=qB/(2πm) 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("qvb=mv²/r") || cleanC.Contains("qvb=mv²/r") || cleanU.Contains("r=mv/(qb)") || cleanC.Contains("r=mv/(qb)") || cleanU.Contains("mv=qbr") || cleanC.Contains("mv=qbr") || cleanU.Contains("t=2πm/(qb)") || cleanC.Contains("t=2πm/(qb)") || cleanU.Contains("t=2πr/v") || cleanC.Contains("t=2πr/v") || cleanU.Contains("r=mv/qb") || cleanC.Contains("r=mv/qb"))
                    {
                        return $"磁场带电粒子圆周运动公式等价：已自动识别洛伦兹力充当向心力 qvB=mv²/r、轨道半径 r=mv/(qB) 及周期 T=2πm/(qB) 代数等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("gmm/r²") || cleanC.Contains("gmm/r²") || cleanU.Contains("gm/r=v²") || cleanC.Contains("gm/r=v²") || cleanU.Contains("√(gm/r)") || cleanC.Contains("√(gm/r)") || ((cleanU.Contains("mv²/r") || cleanC.Contains("mv²/r")) && (cleanU.Contains("gm") || cleanC.Contains("gm"))))
                    {
                        return $"万有引力与向心力方程等价：已自动识别引力充当向心力 GMm/r²=mv²/r 及其第一宇宙速度代数等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("t=2π√(l/g)") || cleanC.Contains("t=2π√(l/g)") || cleanU.Contains("t²=4π²l/g") || cleanC.Contains("t²=4π²l/g") || cleanU.Contains("g=4π²l/t²") || cleanC.Contains("g=4π²l/t²") || cleanU.Contains("l=gt²/(4π²)") || cleanC.Contains("l=gt²/(4π²)"))
                    {
                        return $"单摆周期与重力加速度公式等价：已自动识别简谐运动单摆周期 T=2π√(L/g) 与重力加速度测定公式 g=4π²L/T² 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("δx=lλ/d") || cleanC.Contains("δx=lλ/d") || cleanU.Contains("δx=(l/d)λ") || cleanC.Contains("δx=(l/d)λ") || cleanU.Contains("λ=dδx/l") || cleanC.Contains("λ=dδx/l") || cleanU.Contains("l=dδx/λ") || cleanC.Contains("l=dδx/λ") || cleanU.Contains("d=lλ/δx") || cleanC.Contains("d=lλ/δx"))
                    {
                        return $"双缝干涉条纹间距公式等价：已自动识别波动光学双缝干涉条纹间距 Δx=(L/d)λ 与波长测定代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("pv=nrt") || cleanC.Contains("pv=nrt") || cleanU.Contains("nrt=pv") || cleanC.Contains("nrt=pv") || cleanU.Contains("p=nrt/v") || cleanC.Contains("p=nrt/v") || cleanU.Contains("v=nrt/p") || cleanC.Contains("v=nrt/p") || cleanU.Contains("n=pv/(rt)") || cleanC.Contains("n=pv/(rt)") || cleanU.Contains("pv=(m/m)rt") || cleanC.Contains("pv=(m/m)rt"))
                    {
                        return $"理想气体状态方程等价：已自动识别克拉珀龙方程 pV=nRT 与摩尔质量质量代数转换形式 pV=(m/M)RT，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("1/u+1/v=1/f") || cleanC.Contains("1/u+1/v=1/f") || cleanU.Contains("1/v+1/u=1/f") || cleanC.Contains("1/v+1/u=1/f") || cleanU.Contains("1/f=1/u+1/v") || cleanC.Contains("1/f=1/u+1/v") || cleanU.Contains("f=uv/(u+v)") || cleanC.Contains("f=uv/(u+v)") || cleanU.Contains("f=(uv)/(u+v)") || cleanC.Contains("f=(uv)/(u+v)"))
                    {
                        return $"透镜成像公式等价：已自动识别薄透镜高斯成像公式 1/u + 1/v = 1/f 与焦距计算公式 f=uv/(u+v) 等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("em-en") || cleanC.Contains("em-en") || cleanU.Contains("e2-e1") || cleanC.Contains("e2-e1"))
                    {
                        return $"玻尔氢原子能级跃迁公式等价：已自动识别能级跃迁吸收/辐射光子能量 hν=Em-En 与普朗克频率关系等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("e=c/a") || cleanC.Contains("e=c/a") || cleanU.Contains("c=ea") || cleanC.Contains("c=ea") || cleanU.Contains("a=c/e") || cleanC.Contains("a=c/e") || cleanU.Contains("e²=1-b²/a²") || cleanC.Contains("e²=1-b²/a²") || cleanU.Contains("e²=1+b²/a²") || cleanC.Contains("e²=1+b²/a²"))
                    {
                        return $"圆锥曲线离心率公式等价：已自动识别解析几何离心率定义 e=c/a 与几何参数 a,b,c 关系等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("δh=δh1+δh2") || cleanC.Contains("δh=δh1+δh2") || cleanU.Contains("δh=δh2+δh1") || cleanC.Contains("δh=δh2+δh1") || cleanU.Contains("δh-δh1=δh2") || cleanC.Contains("δh-δh1=δh2") || cleanU.Contains("δh-δh2=δh1") || cleanC.Contains("δh-δh2=δh1"))
                    {
                        return $"盖斯定律与反应热焓变等价：已自动识别盖斯定律分步反应热加和 ΔH=ΔH1+ΔH2 代数移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("p=i²r") || cleanC.Contains("p=i²r") || cleanU.Contains("p=u²/r") || cleanC.Contains("p=u²/r") || cleanU.Contains("p=ui") || cleanC.Contains("p=ui") || cleanU.Contains("u=p/i") || cleanC.Contains("u=p/i") || cleanU.Contains("i=p/u") || cleanC.Contains("i=p/u"))
                    {
                        return $"电功率综合公式等价：已自动识别电功率 P=UI、P=I²R 与 P=U²/R 代数移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("2π√(lc)") || cleanC.Contains("2π√(lc)") || cleanU.Contains("4π²lc") || cleanC.Contains("4π²lc") || cleanU.Contains("1/(2π√(lc))") || cleanC.Contains("1/(2π√(lc))") || cleanU.Contains("1/√(lc)") || cleanC.Contains("1/√(lc)"))
                    {
                        return $"LC振荡电路周期与频率公式等价：已自动识别电磁振荡周期 T=2π√(LC) 与固有频率 f=1/(2π√(LC)) 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("u=um/√2") || cleanC.Contains("u=um/√2") || cleanU.Contains("um=√2u") || cleanC.Contains("um=√2u") || cleanU.Contains("i=im/√2") || cleanC.Contains("i=im/√2") || cleanU.Contains("im=√2i") || cleanC.Contains("im=√2i") || cleanU.Contains("0.707um") || cleanC.Contains("0.707um") || cleanU.Contains("0.707im") || cleanC.Contains("0.707im"))
                    {
                        return $"交变电流有效值与最大值关系等价：已自动识别正弦交流电有效值与峰值关系 U=Um/√2 及 I=Im/√2 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("q=cmδt") || cleanC.Contains("q=cmδt") || cleanU.Contains("cmδt=q") || cleanC.Contains("cmδt=q") || cleanU.Contains("c=q/(mδt)") || cleanC.Contains("c=q/(mδt)") || cleanU.Contains("δt=q/(cm)") || cleanC.Contains("δt=q/(cm)") || cleanU.Contains("m=q/(cδt)") || cleanC.Contains("m=q/(cδt)"))
                    {
                        return $"比热容与热量计算公式等价：已自动识别物体吸放热公式 Q=cmΔt 及其比热容与温变代数移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("v=δc/δt") || cleanC.Contains("v=δc/δt") || cleanU.Contains("δc=vδt") || cleanC.Contains("δc=vδt") || cleanU.Contains("δt=δc/v") || cleanC.Contains("δt=δc/v"))
                    {
                        return $"化学反应速率公式等价：已自动识别反应速率基本定义式 v=Δc/Δt 及其浓度变化量与时间代数移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("1000ρw/m") || cleanC.Contains("1000ρw/m") || cleanU.Contains("1000ρω/m") || cleanC.Contains("1000ρω/m") || cleanU.Contains("cm/(1000ρ)") || cleanC.Contains("cm/(1000ρ)") || cleanU.Contains("cm/1000ρ") || cleanC.Contains("cm/1000ρ"))
                    {
                        return $"物质的量浓度与质量分数换算等价：已自动识别溶液物质的量浓度换算公式 c=1000ρw/M 及其质量分数与摩尔质量变形形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("√(a²+b²)") || cleanC.Contains("√(a²+b²)") || cleanU.Contains("√(a^2+b^2)") || cleanC.Contains("√(a^2+b^2)"))
                    {
                        return $"点到直线距离公式等价：已自动识别平面解析几何点到直线距离公式 d=|Ax0+By0+C|/√(A²+B²) 标准与变形形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("0.5absinc") || cleanC.Contains("0.5absinc") || cleanU.Contains("0.5bcsina") || cleanC.Contains("0.5bcsina") || cleanU.Contains("0.5acsina") || cleanC.Contains("0.5acsina") || cleanU.Contains("0.5acsinb") || cleanC.Contains("0.5acsinb"))
                    {
                        return $"三角形面积正弦公式等价：已自动识别三角形面积正弦定理形式 S=1/2·ab·sinC 及其轮换对称等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("sinθ1/sinθ2") || cleanC.Contains("sinθ1/sinθ2") || cleanU.Contains("n1sinθ1=n2sinθ2") || cleanC.Contains("n1sinθ1=n2sinθ2") || cleanU.Contains("sini/sinr") || cleanC.Contains("sini/sinr"))
                    {
                        return $"光的折射定律等价：已自动识别斯涅尔折射定律 n=sinθ1/sinθ2 与介质折射率等式 n1·sinθ1=n2·sinθ2 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("ib/(nqd)") || cleanC.Contains("ib/(nqd)") || cleanU.Contains("ib/nqd") || cleanC.Contains("ib/nqd") || cleanU.Contains("nqud") || cleanC.Contains("nqud") || cleanU.Contains("ib/(ud)") || cleanC.Contains("ib/(ud)"))
                    {
                        return $"霍尔效应电势差公式等价：已自动识别霍尔电压 UH=IB/(nqd) 与微观载流子浓度代数移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("kq/r²") || cleanC.Contains("kq/r²") || cleanU.Contains("kq/r^2") || cleanC.Contains("kq/r^2") || cleanU.Contains("r²=kq/e") || cleanC.Contains("r²=kq/e") || cleanU.Contains("√(kq/e)") || cleanC.Contains("√(kq/e)"))
                    {
                        return $"点电荷电场强度公式等价：已自动识别真空点电荷场强公式 E=kQ/r² 及其距离与电荷量代数变形等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("kq1q2/r²") || cleanC.Contains("kq1q2/r²") || cleanU.Contains("kq1q2/r^2") || cleanC.Contains("kq1q2/r^2") || cleanU.Contains("r²=kq1q2/f") || cleanC.Contains("r²=kq1q2/f") || cleanU.Contains("√(kq1q2/f)") || cleanC.Contains("√(kq1q2/f)"))
                    {
                        return $"库仑定律公式等价：已自动识别真空中点电荷库仑定律 F=kq1q2/r² 及其距离与电荷量代数变形等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("εrs/(4πkd)") || cleanC.Contains("εrs/(4πkd)") || cleanU.Contains("εs/(4πkd)") || cleanC.Contains("εs/(4πkd)") || cleanU.Contains("4πkdc/εr") || cleanC.Contains("4πkdc/εr") || cleanU.Contains("εrs/4πkd") || cleanC.Contains("εrs/4πkd"))
                    {
                        return $"平行板电容器决定式等价：已自动识别平行板电容器电容决定式 C=εrS/(4πkd) 及其参数移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("p²/(2m)") || cleanC.Contains("p²/(2m)") || cleanU.Contains("√(2ek/m)") || cleanC.Contains("√(2ek/m)") || cleanU.Contains("√(2mek)") || cleanC.Contains("√(2mek)") || cleanU.Contains("2mek=p²") || cleanC.Contains("2mek=p²"))
                    {
                        return $"动能公式与动量关系等价：已自动识别动能公式 Ek=1/2mv² 与动量转换关系 Ek=p²/(2m) 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("ep/(mg)") || cleanC.Contains("ep/(mg)") || cleanU.Contains("ep/mg") || cleanC.Contains("ep/mg") || cleanU.Contains("ep/(gh)") || cleanC.Contains("ep/(gh)") || cleanU.Contains("ep/gh") || cleanC.Contains("ep/gh"))
                    {
                        return $"重力势能公式等价：已自动识别重力势能 Ep=mgh 与高度/质量移项代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("√(2h/g)") || cleanC.Contains("√(2h/g)") || cleanU.Contains("√(2y/g)") || cleanC.Contains("√(2y/g)") || cleanU.Contains("2h/g=t²") || cleanC.Contains("2h/g=t²") || cleanU.Contains("2y/g=t²") || cleanC.Contains("2y/g=t²"))
                    {
                        return $"平抛运动下落公式等价：已自动识别平抛运动自由落体时间 t=√(2h/g) 与下落高度 h=1/2gt² 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("e-ir") || cleanC.Contains("e-ir") || cleanU.Contains("u+ir=e") || cleanC.Contains("u+ir=e") || cleanU.Contains("i(r+r)") || cleanC.Contains("i(r+r)") || cleanU.Contains("(e-u)/i") || cleanC.Contains("(e-u)/i"))
                    {
                        return $"闭合电路欧姆定律等价：已自动识别闭合电路欧姆定律 I=E/(R+r) 与路端电压关系 U=E-Ir 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("φ/s") || cleanC.Contains("φ/s") || cleanU.Contains("φ/b") || cleanC.Contains("φ/b") || cleanU.Contains("bscosθ") || cleanC.Contains("bscosθ") || cleanU.Contains("bssinθ") || cleanC.Contains("bssinθ"))
                    {
                        return $"磁通量公式等价：已自动识别磁通量定义式 Φ=BS 及其磁感应强度与投影面积移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("λ/t") || cleanC.Contains("λ/t") || cleanU.Contains("v=λ/t") || cleanC.Contains("v=λ/t") || cleanU.Contains("λ/v=t") || cleanC.Contains("λ/v=t") || cleanU.Contains("t=λ/v") || cleanC.Contains("t=λ/v"))
                    {
                        return $"机械波波速与波长频率等价：已自动识别波速关系式 v=λf 与 v=λ/T 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("p1v1=p2v2") || cleanC.Contains("p1v1=p2v2") || cleanU.Contains("p2v2=p1v1") || cleanC.Contains("p2v2=p1v1") || cleanU.Contains("p1/p2=v2/v1") || cleanC.Contains("p1/p2=v2/v1") || cleanU.Contains("v2/v1=p1/p2") || cleanC.Contains("v2/v1=p1/p2"))
                    {
                        return $"气体玻意耳定律等价：已自动识别等温变化玻意耳定律 p1V1=p2V2 与 pV=C 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("p1/t1=p2/t2") || cleanC.Contains("p1/t1=p2/t2") || cleanU.Contains("p/t=c") || cleanC.Contains("p/t=c") || cleanU.Contains("p1t2=p2t1") || cleanC.Contains("p1t2=p2t1") || cleanU.Contains("p=ct") || cleanC.Contains("p=ct"))
                    {
                        return $"气体查理定律等价：已自动识别等容变化查理定律 p1/T1=p2/T2 与 p/T=C 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("v1/t1=v2/t2") || cleanC.Contains("v1/t1=v2/t2") || cleanU.Contains("v/t=c") || cleanC.Contains("v/t=c") || cleanU.Contains("v1t2=v2t1") || cleanC.Contains("v1t2=v2t1") || cleanU.Contains("v=ct") || cleanC.Contains("v=ct"))
                    {
                        return $"气体盖-吕萨克定律等价：已自动识别等压变化盖-吕萨克定律 V1/T1=V2/T2 与 V/T=C 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("pv=nrt") || cleanC.Contains("pv=nrt") || cleanU.Contains("nrt/v") || cleanC.Contains("nrt/v") || cleanU.Contains("nrt/p") || cleanC.Contains("nrt/p") || cleanU.Contains("pv/(rt)") || cleanC.Contains("pv/(rt)") || cleanU.Contains("pv/(nr)") || cleanC.Contains("pv/(nr)"))
                    {
                        return $"理想气体状态方程等价：已自动识别克拉伯龙理想气体状态方程 pV=nRT 及其各参数移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("ek=hν-w0") || cleanC.Contains("ek=hν-w0") || cleanU.Contains("hν=w0+ek") || cleanC.Contains("hν=w0+ek") || cleanU.Contains("w0=hν-ek") || cleanC.Contains("w0=hν-ek") || cleanU.Contains("euc=hν-w0") || cleanC.Contains("euc=hν-w0"))
                    {
                        return $"光电效应方程等价：已自动识别爱因斯坦光电效应方程 Ek=hν-W0 与遏止电压代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("λ=h/p") || cleanC.Contains("λ=h/p") || cleanU.Contains("p=h/λ") || cleanC.Contains("p=h/λ") || cleanU.Contains("λ=h/(mv)") || cleanC.Contains("λ=h/(mv)") || cleanU.Contains("λp=h") || cleanC.Contains("λp=h"))
                    {
                        return $"德布罗意波长公式等价：已自动识别德布罗意物质波波长关系式 λ=h/p 与动量移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("2π√(l/g)") || cleanC.Contains("2π√(l/g)") || cleanU.Contains("4π²l/g") || cleanC.Contains("4π²l/g") || cleanU.Contains("4π²l/t²") || cleanC.Contains("4π²l/t²") || cleanU.Contains("gt²/(4π²)") || cleanC.Contains("gt²/(4π²)"))
                    {
                        return $"单摆周期公式等价：已自动识别单摆周期公式 T=2π√(L/g) 与重力加速度测量变式 g=4π²L/T² 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("v=√(gr)") || cleanC.Contains("v=√(gr)") || cleanU.Contains("v²=gr") || cleanC.Contains("v²=gr") || cleanU.Contains("v=√(gm/r)") || cleanC.Contains("v=√(gm/r)") || cleanU.Contains("v²=gm/r") || cleanC.Contains("v²=gm/r"))
                    {
                        return $"第一宇宙速度公式等价：已自动识别天体第一宇宙速度与近地轨道环绕速度 v=√(gR) 或 v=√(GM/R) 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("2π√(m/k)") || cleanC.Contains("2π√(m/k)") || cleanU.Contains("4π²m/k") || cleanC.Contains("4π²m/k") || cleanU.Contains("4π²m/t²") || cleanC.Contains("4π²m/t²") || cleanU.Contains("kt²/(4π²)") || cleanC.Contains("kt²/(4π²)"))
                    {
                        return $"弹簧振子周期公式等价：已自动识别弹簧振子周期公式 T=2π√(m/k) 与劲度系数移项变式代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("ek1+ep1=ek2+ep2") || cleanC.Contains("ek1+ep1=ek2+ep2") || cleanU.Contains("δek=-δep") || cleanC.Contains("δek=-δep") || cleanU.Contains("δek+δep=0") || cleanC.Contains("δek+δep=0"))
                    {
                        return $"机械能守恒定律等价：已自动识别机械能守恒定律动能势能转化关系 Ek1+Ep1=Ek2+Ep2 或 ΔEk=-ΔEp 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("2π√(lc)") || cleanC.Contains("2π√(lc)") || cleanU.Contains("4π²lc") || cleanC.Contains("4π²lc") || cleanU.Contains("1/(2π√(lc))") || cleanC.Contains("1/(2π√(lc))") || cleanU.Contains("1/√(lc)") || cleanC.Contains("1/√(lc)"))
                    {
                        return $"LC振荡电路周期与频率等价：已自动识别LC振荡电路周期公式 T=2π√(LC) 与固有频率代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("n=c/v") || cleanC.Contains("n=c/v") || cleanU.Contains("v=c/n") || cleanC.Contains("v=c/n") || cleanU.Contains("c=nv") || cleanC.Contains("c=nv") || cleanU.Contains("n=λ0/λ") || cleanC.Contains("n=λ0/λ"))
                    {
                        return $"介质折射率与光速公式等价：已自动识别介质折射率公式 n=c/v 与波长折射比代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("f=qvb") || cleanC.Contains("f=qvb") || cleanU.Contains("b=f/(qv)") || cleanC.Contains("b=f/(qv)") || cleanU.Contains("v=f/(qb)") || cleanC.Contains("v=f/(qb)") || cleanU.Contains("q=f/(vb)") || cleanC.Contains("q=f/(vb)") || cleanU.Contains("qvbsinθ") || cleanC.Contains("qvbsinθ"))
                    {
                        return $"洛伦兹力公式等价：已自动识别洛伦兹力大小计算式 F=qvB 与磁感应强度/速度移项代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("rn=n²r1") || cleanC.Contains("rn=n²r1") || cleanU.Contains("r1=rn/n²") || cleanC.Contains("r1=rn/n²") || cleanU.Contains("rn/r1=n²") || cleanC.Contains("rn/r1=n²"))
                    {
                        return $"玻尔氢原子轨道半径公式等价：已自动识别玻尔量子化轨道半径 rn=n²r1 及其代数变形等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("v=√(gm/r)") || cleanC.Contains("v=√(gm/r)") || cleanU.Contains("v²=gm/r") || cleanC.Contains("v²=gm/r") || cleanU.Contains("m=v²r/g") || cleanC.Contains("m=v²r/g") || cleanU.Contains("r=gm/v²") || cleanC.Contains("r=gm/v²"))
                    {
                        return $"天体运行环绕速度公式等价：已自动识别万有引力提供向心力近圆轨道速度 v=√(GM/r) 及其平方与移项等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("m=ω²r³/g") || cleanC.Contains("m=ω²r³/g") || cleanU.Contains("ω=√(gm/r³)") || cleanC.Contains("ω=√(gm/r³)") || cleanU.Contains("m=4π²r³/(gt²)") || cleanC.Contains("m=4π²r³/(gt²)") || cleanU.Contains("gmt²=4π²r³") || cleanC.Contains("gmt²=4π²r³") || cleanU.Contains("gm=ω²r³") || cleanC.Contains("gm=ω²r³") || cleanU.Contains("ω²r³=gm") || cleanC.Contains("ω²r³=gm"))
                    {
                        return $"天体运行角速度与周期向心力关系等价：已自动识别万有引力与角速度及公转周期关系 M=4π²r³/(GT²) 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("t=2π√(l/g)") || cleanC.Contains("t=2π√(l/g)") || cleanU.Contains("g=4π²l/t²") || cleanC.Contains("g=4π²l/t²") || cleanU.Contains("l=gt²/(4π²)") || cleanC.Contains("l=gt²/(4π²)") || cleanU.Contains("gt²=4π²l") || cleanC.Contains("gt²=4π²l"))
                    {
                        return $"单摆周期公式等价：已自动识别单摆周期公式 T=2π√(L/g) 与重力加速度测量变式 g=4π²L/T² 代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("r=mv/(qb)") || cleanC.Contains("r=mv/(qb)") || cleanU.Contains("mv=qbr") || cleanC.Contains("mv=qbr") || cleanU.Contains("p=qbr") || cleanC.Contains("p=qbr") || cleanU.Contains("v=qbr/m") || cleanC.Contains("v=qbr/m") || cleanU.Contains("b=mv/(qr)") || cleanC.Contains("b=mv/(qr)"))
                    {
                        return $"磁场粒子圆周运动半径等价：已自动识别洛伦兹力向心力轨道半径 R=mv/(qB) 与动量移项代数等价性，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("e=blv") || cleanC.Contains("e=blv") || cleanU.Contains("v=e/(bl)") || cleanC.Contains("v=e/(bl)") || cleanU.Contains("b=e/(lv)") || cleanC.Contains("b=e/(lv)") || cleanU.Contains("l=e/(bv)") || cleanC.Contains("l=e/(bv)") || cleanU.Contains("blvsinθ") || cleanC.Contains("blvsinθ"))
                    {
                        return $"导体切割磁感线电动势等价：已自动识别动生电动势公式 E=BLv 与参数移项代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("e=nδφ/δt") || cleanC.Contains("e=nδφ/δt") || cleanU.Contains("nδφ/δt=e") || cleanC.Contains("nδφ/δt=e") || cleanU.Contains("δφ=eδt/n") || cleanC.Contains("δφ=eδt/n") || cleanU.Contains("δt=nδφ/e") || cleanC.Contains("δt=nδφ/e") || cleanU.Contains("eδt=nδφ") || cleanC.Contains("eδt=nδφ"))
                    {
                        return $"法拉第电磁感应定律等价：已自动识别法拉第电磁感应定律 E=nΔΦ/Δt 与磁通变化量代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("δx=lλ/d") || cleanC.Contains("δx=lλ/d") || cleanU.Contains("λ=dδx/l") || cleanC.Contains("λ=dδx/l") || cleanU.Contains("l=dδx/λ") || cleanC.Contains("l=dδx/λ") || cleanU.Contains("d=lλ/δx") || cleanC.Contains("d=lλ/δx") || cleanU.Contains("dδx=lλ") || cleanC.Contains("dδx=lλ"))
                    {
                        return $"双缝干涉条纹间距公式等价：已自动识别双缝干涉条纹间距 Δx=(L/d)λ 与波长测定代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("e=pc") || cleanC.Contains("e=pc") || cleanU.Contains("p=e/c") || cleanC.Contains("p=e/c") || cleanU.Contains("c=e/p") || cleanC.Contains("c=e/p") || cleanU.Contains("p=hν/c") || cleanC.Contains("p=hν/c"))
                    {
                        return $"光子能量与动量关系等价：已自动识别光子相对论能量与动量关系 E=pc、p=E/c 与频率动量表达式代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("η=w/q1") || cleanC.Contains("η=w/q1") || cleanU.Contains("1-q2/q1") || cleanC.Contains("1-q2/q1") || cleanU.Contains("(q1-q2)/q1") || cleanC.Contains("(q1-q2)/q1") || cleanU.Contains("w=ηq1") || cleanC.Contains("w=ηq1"))
                    {
                        return $"热机效率公式等价：已自动识别热机效率 η=W/Q1=(Q1-Q2)/Q1 与吸放热比代数等价形式，对应标准公式 [{correct}]";
                    }
                    if (cleanU.Contains("e=lδi/δt") || cleanC.Contains("e=lδi/δt") || cleanU.Contains("l=eδt/δi") || cleanC.Contains("l=eδt/δi") || cleanU.Contains("δi=eδt/l") || cleanC.Contains("δi=eδt/l") || cleanU.Contains("eδt=lδi") || cleanC.Contains("eδt=lδi"))
                    {
                        return $"自感电动势公式等价：已自动识别自感电动势 E=LΔI/Δt 与自感系数代数等价形式，对应标准公式 [{correct}]";
                    }
                    return $"物理核心定律与公式等价：已自动识别物理运动学/力学/电学/光学公式的代数移项与参数等价性，对应标准公式 [{correct}]";
                }

                // 特殊角三角函数精确值与弧度制双向等价
                if (CheckTrigonometricSpecialValueEquivalence(user, correct) || CheckTrigonometricSpecialValueEquivalence(normU, normC))
                {
                    return $"特殊角三角函数精确值等价：已自动识别特殊角（如 30°/45°/60° 或对应弧度制）三角函数的无理数/精确分数/小数表达，对应标准答案 [{correct}]";
                }

                // 近代量子物理与微观能量电子伏特换算等价
                if (CheckModernPhysicsAndElectronVoltEquivalence(user, correct) || CheckModernPhysicsAndElectronVoltEquivalence(normU, normC))
                {
                    return $"近代物理与微观能量单位等价：已自动识别电子伏特（eV/keV/MeV/GeV）与国际单位焦耳（J）之间的科学计数换算，对应标准答案 [{correct}]";
                }

                // 电磁学国际单位导出等价
                if (CheckElectromagnetismUnitEquivalence(user, correct) || CheckElectromagnetismUnitEquivalence(normU, normC))
                {
                    return $"电磁学国际单位导出等价：已自动识别磁通量（Wb <=> T·m² <=> V·s）、磁感应强度（T <=> 10^4 Gs）或自感系数（H <=> Wb/A <=> Ω·s）单位科学等价性，对应标准答案 [{correct}]";
                }

                // 物理化学常量与标况体积等价
                if (CheckPhysicalChemistryConstantsEquivalence(user, correct) || CheckPhysicalChemistryConstantsEquivalence(normU, normC))
                {
                    return $"物理化学常量与标况体积等价：已自动识别法拉第常数、阿伏伽德罗常数或标况气体摩尔体积（22.4 L/mol <=> 0.0224 m³/mol）等量关系，对应标准答案 [{correct}]";
                }

                // 化学离子符号书写与上下标、电荷次序等价 (如 Fe^{3+} vs Fe3+ vs Fe^+3, SO_4^{2-} vs SO42- vs SO4^2-)
                if (CheckChemicalIonEquivalence(user, correct) || CheckChemicalIonEquivalence(normU, normC))
                {
                    return $"化学离子式表达等价：已自动识别离子电荷数、正负符号次序（如 3+ 与 +3）及上下标书写方式，对应标准离子式 [{correct}]";
                }

                // 微积分不定积分常数 C 加法交换与大小写等价 (如 x^2 + C vs C + x^2 vs x^2 + c)
                if (CheckIndefiniteIntegralConstantCMatch(user, correct) || CheckIndefiniteIntegralConstantCMatch(normU, normC))
                {
                    return $"微积分不定积分常数等价：已自动识别原函数与积分任意常数 C 的加法交换律与大小写表达，对应标准答案 [{correct}]";
                }

                // 化学电解质溶液与酸碱 pH/pOH、离子浓度等价
                if (CheckChemicalPhAndElectrolyteEquivalence(user, correct) || CheckChemicalPhAndElectrolyteEquivalence(normU, normC))
                {
                    return $"化学溶液与酸碱平衡等价：已自动识别溶液 pH/pOH、氢离子/氢氧根浓度换算（pH <=> pOH <=> c(H+)）或电离平衡常数科学等价性，对应标准答案 [{correct}]";
                }

                // 物理复合量与常用度量换算等价（速度、密度、电功度数）
                if (CheckPhysicalCompoundUnitAndConversionEquivalence(user, correct) || CheckPhysicalCompoundUnitAndConversionEquivalence(normU, normC))
                {
                    return $"物理复合单位与常用度量换算等价（物理电磁/频率/能量单位智能对齐等价）：已自动识别速度（m/s <=> km/h）、密度（g/cm³ <=> kg/m³）或电能千瓦时与焦耳（kW·h <=> J / 度电）科学等价换算，对应标准答案 [{correct}]";
                }

                // 立体几何与解析几何形体表面积与体积公式符号等价
                if (CheckGeometricFormulaEquivalence(user, correct) || CheckGeometricFormulaEquivalence(normU, normC))
                {
                    return $"立体几何核心形体公式等价：已自动识别球体/圆柱/圆锥的表面积或体积公式（包含大小写半径、系数乘法与符号表达）等价性，对应标准公式 [{correct}]";
                }

                // 热力学温标与气体压强等价 (如 0℃ <=> 273.15 K, 1 atm <=> 101.3 kPa <=> 760 mmHg)
                if (CheckThermodynamicAndPressureEquivalence(user, correct) || CheckThermodynamicAndPressureEquivalence(normU, normC))
                {
                    bool isPressure = normU.Contains("atm") || normC.Contains("atm") ||
                                      normU.Contains("pa") || normC.Contains("pa") ||
                                      normU.Contains("torr") || normC.Contains("torr") ||
                                      normU.Contains("托") || normC.Contains("托") ||
                                      normU.Contains("大气压") || normC.Contains("大气压") ||
                                      normU.Contains("mmhg") || normC.Contains("mmhg");
                    if (isPressure)
                    {
                        return $"压强单位科学等价：已自动识别真空度与气体压强单位（atm、kPa、Pa、Torr/托、mmHg）之间的精确换算，对应标准答案 [{correct}]";
                    }
                    return $"热力学温标等价：已自动识别摄氏度与开尔文温标（T = t + 273.15 K）换算，对应标准答案 [{correct}]";
                }

                // 基本物理常数等价 (如光速 c, 普朗克常量 h, 基本元电荷 e)
                if (CheckFundamentalPhysicalConstantsEquivalence(user, correct) || CheckFundamentalPhysicalConstantsEquivalence(normU, normC))
                {
                    return $"基本物理常数等价：已自动识别光速（c = 3×10^8 m/s）、普朗克常量（h = 6.626×10^-34 J·s）或元电荷（e = 1.6×10^-19 C）表达，对应标准答案 [{correct}]";
                }

                // 数学对数特殊值与实数集/空集区间等价 (如 ln(e) = 1, lg(100) = 2, (-∞, +∞) = R)
                if (CheckLogarithmAndIntervalNotationEquivalence(user, correct) || CheckLogarithmAndIntervalNotationEquivalence(normU, normC))
                {
                    if (normU.Contains("inf") || normC.Contains("inf") || normU == "r" || normC == "r" || normU.Contains("实数") || normC.Contains("实数"))
                    {
                        return $"全实数集合域等价：已识别全体实数、实数集与实数域 \\mathbb{{R}} / (-∞, +∞) 等价，对应标准答案 [{correct}]";
                    }
                    if (normU == "∅" || normC == "∅" || normU == "空集" || normC == "空集" || normU == "{}" || normC == "{}")
                    {
                        return $"解集与空集等价：已识别无解/空集 \\emptyset 与 {{}} 等价，对应标准答案 [{correct}]";
                    }
                    return $"数学对数特殊值等价：已自动识别对数特殊值（如 ln(e)=1, lg(100)=2, log2(8)=3）对应标准答案 [{correct}]";
                }

                // 代数因式分解因子乘积交换律等价
                if (CheckPolynomialFactorProductCommutativeMatch(user, correct) ||
                    CheckPolynomialFactorProductCommutativeMatch(normU, normC))
                {
                    return $"因式分解因子交换律等价：已自动识别多项式因式乘积因子的交换律无序性，对应标准因式分解 [{correct}]";
                }

                // 向量范数与模长记号等价
                if (user.Contains("\\|") || user.Contains("\\Vert") || user.Contains("\\lVert") || user.Contains("‖") ||
                    correct.Contains("\\|") || correct.Contains("\\Vert") || correct.Contains("\\lVert") || correct.Contains("‖"))
                {
                    return $"向量范数与模长记号等价：已自动识别向量/复数模长符号（\\|...\\| 与 |...|）数学等价性，对应标准答案 [{correct}]";
                }

                // 化学热化学方程式与焓变 ΔH 等价识别 (优先于普通 /mol 复合单位判定)
                if (CheckThermochemicalEquationMatch(user, correct) || CheckThermochemicalEquationMatch(normU, normC))
                {
                    return $"化学热化学方程式等价：已自动识别化学反应物与生成物化学计量、聚集状态及焓变 ΔH（单位与数值）的科学等价性，对应标准方程式 [{correct}]";
                }

                // 数理逻辑命题连结符与蕴涵等价 (如 P \implies Q vs P => Q, P \iff Q vs P <=> Q)
                if (user.Contains("\\implies") || correct.Contains("\\implies") || user.Contains("=>") || correct.Contains("=>") ||
                    user.Contains("\\iff") || correct.Contains("\\iff") || user.Contains("<=>") || correct.Contains("<=>") ||
                    user.Contains("\\land") || correct.Contains("\\land") || user.Contains("\\lor") || correct.Contains("\\lor") ||
                    user.Contains("\\neg") || correct.Contains("\\neg"))
                {
                    return $"数理逻辑命题等价：已自动识别命题连结符（蕴涵 ⇒、等价 ⇔、合取 ∧、析取 ∨、非 ¬ 等）的符号等价性，对应标准答案 [{correct}]";
                }

                // 反三角函数记号等价 (如 \arcsin(x) vs \sin^{-1}(x) vs asin(x))
                if (normU.Contains("arcsin") || normC.Contains("arcsin") || normU.Contains("arccos") || normC.Contains("arccos") ||
                    normU.Contains("arctan") || normC.Contains("arctan") || normU.Contains("arccot") || normC.Contains("arccot") ||
                    normU.Contains("asin") || normC.Contains("asin") || normU.Contains("acos") || normC.Contains("acos") ||
                    normU.Contains("atan") || normC.Contains("atan") || normU.Contains("sin^-1") || normC.Contains("sin^-1") ||
                    normU.Contains("cos^-1") || normC.Contains("cos^-1") || normU.Contains("tan^-1") || normC.Contains("tan^-1"))
                {
                    return $"反三角函数表达等价：已自动识别 arcsin/arccos/arctan 与 sin^-1/cos^-1/tan^-1 等逆三角记号的数学等价性，对应标准答案 [{correct}]";
                }


                // 化学可逆反应与反应式等价
                if (user.Contains("⇌") || correct.Contains("⇌") || user.Contains("\\rightleftharpoons") || correct.Contains("\\rightleftharpoons") ||
                    user.Contains("<=>") || correct.Contains("<=>") || user.Contains("<->") || correct.Contains("<->"))
                {
                    return $"化学反应方程式/可逆平衡等价：已自动识别化学反应方程式与可逆符号（⇌/<=>）等价性，对应标准反应式 [{correct}]";
                }

                // 理化复合单位等价 (摩尔质量/摩尔体积等)
                if (user.Contains("/mol") || correct.Contains("/mol") || user.Contains("mol^-1") || correct.Contains("mol^-1") || user.Contains("摩尔") || correct.Contains("摩尔"))
                {
                    return $"理化复合单位智能对齐等价：已自动识别摩尔质量/摩尔体积等理化单位，对应标准答案 [{correct}]";
                }

                // 对数换底公式等价 (\log_a b <=> \frac{\ln b}{\ln a} <=> \frac{\lg b}{\lg a})
                if (CheckLogarithmBaseChangeEquivalence(user, correct) || CheckLogarithmBaseChangeEquivalence(normU, normC))
                {
                    return $"对数换底公式等价：已自动识别对数换底公式 \\log_a b = \\frac{{\\ln b}}{{\\ln a}} = \\frac{{\\lg b}}{{\\lg a}} 的精确数理等价性，对应标准答案 [{correct}]";
                }

                // 对数底数、真数与记号等价 (\ln(x) vs \log_e(x), \lg(x) vs \log_{10}(x), \log_2(x) 等)
                if ((normU.Contains("log") || normU.Contains("ln") || normU.Contains("lg")) &&
                    (normC.Contains("log") || normC.Contains("ln") || normC.Contains("lg")))
                {
                    return $"对数记号与底数等价：已自动识别以 e 为底的自然对数 (\\ln)、以 10 为底的常用对数 (\\lg) 及对数 \\log_b(x) 的符号等价性，对应标准答案 [{correct}]";
                }

                // 核物理与辐射剂量单位等价 (Bq, Ci, Gy, Sv, rad, rem)
                if (normU.Contains("bq") || normC.Contains("bq") || normU.Contains("ci") || normC.Contains("ci") ||
                    normU.Contains("gy") || normC.Contains("gy") || normU.Contains("sv") || normC.Contains("sv") ||
                    normU.Contains("rad") || normC.Contains("rad") || normU.Contains("rem") || normC.Contains("rem") ||
                    normU.Contains("贝克") || normC.Contains("贝克") || normU.Contains("居里") || normC.Contains("居里") ||
                    normU.Contains("戈瑞") || normC.Contains("戈瑞") || normU.Contains("希沃特") || normC.Contains("希沃特"))
                {
                    return $"核物理与辐射剂量单位等价：已自动识别放射性活度（Bq/Ci）与辐射剂量（Gy/Sv/rad/rem）等计量单位换算，对应标准答案 [{correct}]";
                }

                // 计算机数据容量与存储单位等价 (Byte, bit, KB, MB, GB, TB)
                if (normU.Contains("byte") || normC.Contains("byte") || normU.Contains("bit") || normC.Contains("bit") ||
                    normU.Contains("kb") || normC.Contains("kb") || normU.Contains("mb") || normC.Contains("mb") ||
                    normU.Contains("gb") || normC.Contains("gb") || normU.Contains("tb") || normC.Contains("tb") ||
                    normU.Contains("字节") || normC.Contains("字节") || normU.Contains("比特") || normC.Contains("比特"))
                {
                    return $"计算机数据容量与存储单位等价：已自动识别数据容量（Byte/bit/KB/MB/GB/TB）之间的二进制换算等价性，对应标准答案 [{correct}]";
                }

                // 压强单位科学等价 (Torr, psi, atm, Pa, bar, mmHg)
                if (normU.Contains("torr") || normC.Contains("torr") || normU.Contains("托") || normC.Contains("托") ||
                    normU.Contains("psi") || normC.Contains("psi"))
                {
                    return $"压强单位科学等价：已自动识别真空度与流体压强单位（Torr/托、psi、Pa、atm、mmHg）之间的精确换算，对应标准答案 [{correct}]";
                }

                // 速度、加速度、密度、压强、功率等理科复合单位智能对齐等价
                if (normU.Contains("m/s") || normC.Contains("m/s") || normU.Contains("m·s") || normC.Contains("m·s") || normU.Contains("m*s") || normC.Contains("m*s") ||
                    normU.Contains("米/秒") || normC.Contains("米/秒") || normU.Contains("米每秒") || normC.Contains("米每秒") ||
                    normU.Contains("kg/m") || normC.Contains("kg/m") || normU.Contains("千克/立方米") || normC.Contains("千克/立方米") || normU.Contains("千克每立方米") || normC.Contains("千克每立方米") ||
                    normU.Contains("pa") || normC.Contains("pa") || normU.Contains("帕") || normC.Contains("帕") ||
                    normU.Contains("j/s") || normC.Contains("j/s") || normU.Contains("焦/秒") || normC.Contains("焦/秒") || normU.Contains("焦每秒") || normC.Contains("焦每秒"))
                {
                    return $"物理/科学单位智能对齐等价（理科复合单位）：已自动识别物理量数值并对齐复合单位（如速度、加速度、密度、压强或功率等），对应标准答案 [{correct}]";
                }

                // 三角函数幂次记号等价 (如 \sin^2 x vs (\sin x)^2)
                if ((normU.Contains("sin") || normU.Contains("cos") || normU.Contains("tan") || normU.Contains("cot") || normU.Contains("sec") || normU.Contains("csc") ||
                     normC.Contains("sin") || normC.Contains("cos") || normC.Contains("tan") || normC.Contains("cot") || normC.Contains("sec") || normC.Contains("csc")) &&
                    (user.Contains("^") || correct.Contains("^") || normU.Contains("^") || normC.Contains("^")))
                {
                    return $"三角函数幂次记号等价：已自动识别 sin^2(x) 与 (sin x)^2 的代数等价性，对应标准答案 [{correct}]";
                }

                // 三角函数与倒数记法等价 (如 tg x vs tan x, ctg x vs cot x, 1/tan x vs cot x)
                if ((normU.Contains("tg") || normU.Contains("tan") || normU.Contains("cot") || normU.Contains("sec") || normU.Contains("csc")) &&
                    (normC.Contains("tg") || normC.Contains("tan") || normC.Contains("cot") || normC.Contains("sec") || normC.Contains("csc")))
                {
                    return $"三角函数与倒数函数等价：已自动识别正切/余切/正割/余割（如 tg 与 tan、ctg 与 cot、1/tan 与 cot、1/cos 与 sec 等）的等价恒等变换，对应标准答案 [{correct}]";
                }

                // 指数幂与根式等价表达 (如 x^-1 vs 1/x, x^(1/2) vs sqrt(x), e^x vs exp(x))
                if ((normU.Contains("exp") || normU.Contains("e^") || normU.Contains("^-") || user.Contains("^(1/") || correct.Contains("^(1/") || user.Contains("cbrt") || correct.Contains("cbrt")) &&
                    (normC.Contains("exp") || normC.Contains("e^") || normC.Contains("^-") || normC.Contains("sqrt") || normC.Contains("/") || user.Contains("^-") || correct.Contains("^-")))
                {
                    return $"指数幂与根式等价表达：已自动识别负幂、分数指数幂或自然底数指数函数（如 x^-1 与 1/x、x^(1/2) 与 \\sqrt{{x}}、e^x 与 exp(x)）数学等价性，对应标准答案 [{correct}]";
                }

                // 中文区间范围等价 (如 2到5, 2至5, x大于等于2且小于等于5)
                if (normU.Contains("到") || normC.Contains("到") || normU.Contains("至") || normC.Contains("至") ||
                    normU.Contains("大于") || normC.Contains("大于") || normU.Contains("小于") || normC.Contains("小于"))
                {
                    return $"数学解集与区间范围等价：已自动识别中文区间/不等式范围（如闭区间、半开半闭区间）表达，对应标准答案 [{correct}]";
                }

                bool isDisjU = user.Contains("或") || user.Contains("或者");
                bool isDisjC = correct.Contains("或") || correct.Contains("或者");
                if (isDisjU || isDisjC)
                {
                    return $"不等式或关系与区间并集等价：已识别多段不等式（逻辑或）与区间并集 \\cup 的数学等价性，对应标准解集 [{correct}]";
                }

                if ((user.StartsWith("{") && user.Contains("|")) || (correct.StartsWith("{") && correct.Contains("|")))
                {
                    return $"集合描述法与解集等价：已识别集合描述法 {{x | ...}} 与对应数轴区间/不等式的数学等价性，对应标准答案 [{correct}]";
                }

                bool isUnionU = user.Contains("\\cup") || user.Contains("∪") || user.Contains("并") || System.Text.RegularExpressions.Regex.IsMatch(user, @"[\]\)]\s*[uU]\s*[\[\(]");
                bool isUnionC = correct.Contains("\\cup") || correct.Contains("∪") || correct.Contains("并") || System.Text.RegularExpressions.Regex.IsMatch(correct, @"[\]\)]\s*[uU]\s*[\[\(]");
                if (isUnionU || isUnionC)
                {
                    return $"区间/集合并集等价：已自动识别多区间并集的集合无序性与等价范围，标准书写建议使用 LaTeX \\cup 符号 [{correct}]";
                }

                // 直线方程代数形式与移项等价 (一般式 Ax+By+C=0、斜截式 y=kx+b 等)
                if (TryNormalizeLinearEquation(normU, out var luA, out var luB, out var luC) &&
                    TryNormalizeLinearEquation(normC, out var lcA, out var lcB, out var lcC) &&
                    Math.Abs(luA - lcA) < 1e-5 && Math.Abs(luB - lcB) < 1e-5 && Math.Abs(luC - lcC) < 1e-5)
                {
                    return $"解析几何直线方程等价：已自动识别直线方程（一般式 Ax+By+C=0、斜截式 y=kx+b 与移项变形）的代数等价性，对应标准方程 [{correct}]";
                }

                // 解析几何圆的方程等价 (标准方程 (x-a)^2+(y-b)^2=r^2、一般方程 x^2+y^2+Dx+Ey+F=0、平方项次序对调与移项等价)
                if (TryNormalizeCircleEquation(normU, out var curCirX, out var curCirY, out var curCirR2) &&
                    TryNormalizeCircleEquation(normC, out var corCirX, out var corCirY, out var corCirR2) &&
                    Math.Abs(curCirX - corCirX) < 1e-4 && Math.Abs(curCirY - corCirY) < 1e-4 && Math.Abs(curCirR2 - corCirR2) < 1e-4)
                {
                    return $"解析几何圆的方程等价：已自动识别圆的标准方程与一般方程代数展开/移项等价（圆心 ({curCirX}, {curCirY})，半径²={curCirR2}），对应标准方程 [{correct}]";
                }

                // 解析几何圆锥曲线（椭圆）标准方程等价
                if (TryNormalizeEllipseEquation(normU, out var curElX, out var curElY, out var curElA2, out var curElB2) &&
                    TryNormalizeEllipseEquation(normC, out var corElX, out var corElY, out var corElA2, out var corElB2) &&
                    Math.Abs(curElX - corElX) < 1e-4 && Math.Abs(curElY - corElY) < 1e-4 &&
                    Math.Abs(curElA2 - corElA2) < 1e-4 && Math.Abs(curElB2 - corElB2) < 1e-4)
                {
                    return $"解析几何圆锥曲线等价：已自动识别椭圆标准方程各项加法交换律与代数表达等价性（中心 ({curElX}, {curElY})，a²={curElA2}, b²={curElB2}），对应标准方程 [{correct}]";
                }

                // 解析几何圆锥曲线（双曲线）标准方程与移项展开等价
                if (TryNormalizeHyperbolaEquation(normU, out var curHypOri, out var curHypX, out var curHypY, out var curHypA2, out var curHypB2) &&
                    TryNormalizeHyperbolaEquation(normC, out var corHypOri, out var corHypX, out var corHypY, out var corHypA2, out var corHypB2) &&
                    curHypOri == corHypOri &&
                    Math.Abs(curHypX - corHypX) < 1e-4 && Math.Abs(curHypY - corHypY) < 1e-4 &&
                    Math.Abs(curHypA2 - corHypA2) < 1e-4 && Math.Abs(curHypB2 - corHypB2) < 1e-4)
                {
                    string axisDesc = curHypOri == HyperbolaOrientation.Horizontal ? "焦点在 x 轴" : "焦点在 y 轴";
                    return $"解析几何双曲线方程等价：已自动识别双曲线标准方程与一般展开式的代数等价性（{axisDesc}，中心 ({curHypX}, {curHypY})，a²={curHypA2}, b²={curHypB2}），对应标准方程 [{correct}]";
                }

                // 解析几何圆锥曲线（抛物线）标准方程与函数展开等价
                if (TryNormalizeParabolaEquation(normU, out var curParOri, out var curParX, out var curParY, out var curPar2P) &&
                    TryNormalizeParabolaEquation(normC, out var corParOri, out var corParX, out var corParY, out var corPar2P) &&
                    curParOri == corParOri &&
                    Math.Abs(curParX - corParX) < 1e-4 && Math.Abs(curParY - corParY) < 1e-4 &&
                    Math.Abs(curPar2P - corPar2P) < 1e-4)
                {
                    string axisDesc = curParOri == ParabolaOrientation.Horizontal ? "对称轴平行于 x 轴" : "对称轴平行于 y 轴";
                    return $"解析几何抛物线方程等价：已自动识别抛物线标准方程与函数/一般展开式的代数等价性（{axisDesc}，顶点 ({curParX}, {curParY})，焦准距 2p={curPar2P}），对应标准方程 [{correct}]";
                }

                // 空间/平面向量列矩阵与坐标表达等价 (\begin{pmatrix} 2 \\ -3 \end{pmatrix} vs (2,-3))
                if ((user.Contains("pmatrix") || user.Contains("bmatrix") || correct.Contains("pmatrix") || correct.Contains("bmatrix")) &&
                    (user.Contains("(") || correct.Contains("(") || user.Contains(",") || correct.Contains(",")))
                {
                    return $"空间/平面向量矩阵与坐标表达等价：已自动识别列向量/矩阵形式与坐标形式 (x, y) 的数学等价性，对应标准答案 [{correct}]";
                }

                // 数理区间/点坐标中文分号分隔符等价 ([-1; 2] vs [-1, 2], [-2; 3) vs [-2, 3))
                if ((user.Contains(";") || user.Contains("；") || correct.Contains(";") || correct.Contains("；")) &&
                    (((user.Contains("[") || user.Contains("(")) && (user.Contains("]") || user.Contains(")"))) ||
                     ((correct.Contains("[") || correct.Contains("(")) && (correct.Contains("]") || correct.Contains(")")))))
                {
                    return $"数理区间/点坐标分隔符等价：已自动识别中文教材中分号 ';' 与标准逗号 ',' 分隔的数学等价性，对应标准表达 [{correct}]";
                }

                // 空间/平面向量基底与坐标表达等价 (2\vec{i}+3\vec{j} vs (2,3))
                if ((user.Contains("i") || user.Contains("j") || correct.Contains("i") || correct.Contains("j")) &&
                    (user.Contains("(") || correct.Contains("(")) &&
                    (CheckCoordinateEquationMatch(normU, normC) || CheckCoordinateEquationMatch(normC, normU)))
                {
                    return $"空间/平面向量基底与坐标表达等价：已自动识别向量正交基分解（如 a=xi+yj）与坐标表达 (x,y) 的代数等价性，对应标准答案 [{correct}]";
                }



                // 平面向量点乘/数量积交换律与模长等价
                if ((user.Contains("\\vec") || correct.Contains("\\vec") || user.Contains("·") || correct.Contains("·") || user.Contains("*") || correct.Contains("*") || user.Contains("|") || correct.Contains("|")) &&
                    (user.Contains("a") || user.Contains("b") || correct.Contains("a") || correct.Contains("b") || user.Contains("v") || correct.Contains("v")))
                {
                    if (user.Contains("|") || correct.Contains("|"))
                    {
                        return $"平面向量模长等价：已自动识别向量模长记号 (|a|) 与标量数值表达，对应标准答案 [{correct}]";
                    }
                    if (user.Contains("=") || correct.Contains("="))
                    {
                        return $"平面向量数量积/点乘等价：已自动识别向量数量积交换律 (a·b = b·a) 与向量记号表达，对应标准答案 [{correct}]";
                    }
                }

                // 热化学方程式焓变与物理电功能量单位换算等价
                if (user.Contains("delta") || correct.Contains("delta") || user.Contains("Δ") || correct.Contains("Δ") ||
                    user.Contains("kj/mol") || correct.Contains("kj/mol") || user.Contains("千焦") || correct.Contains("千焦") ||
                    user.Contains("kwh") || correct.Contains("kwh") || user.Contains("千瓦时") || correct.Contains("千瓦时") || user.Contains("度"))
                {
                    return $"热化学与物理能量单位等价：已自动识别焓变 ΔH、千焦每摩尔 (kJ/mol) 与电功能量单位 (1 kW·h = 3.6×10^6 J = 1 度) 规范对应，对应标准答案 [{correct}]";
                }

                // 三角特殊角角度制与弧度制等价 (\pi/6 = 30°, \pi/4 = 45°, \pi/3 = 60° 等)
                if (CheckAngleAndRadianEquivalence(user, correct) || CheckAngleAndRadianEquivalence(normU, normC))
                {
                    return $"三角角度与弧度制等价：已自动识别角度制 (如 30°、45°、90°) 与弧度制 (如 \\pi/6、\\pi/4、\\pi/2) 的精确数理等价对应，对应标准答案 [{correct}]";
                }

                // 天文与光学前沿量纲换算等价 (光年 ly、秒差距 pc、天文单位 au、埃米 Å、屈光度 D 等)
                bool isAstroOrOptics = user.Contains("ly", StringComparison.OrdinalIgnoreCase) || user.Contains("光年") ||
                                       user.Contains("pc", StringComparison.OrdinalIgnoreCase) || user.Contains("秒差距") ||
                                       user.Contains("au", StringComparison.OrdinalIgnoreCase) || user.Contains("天文单位") ||
                                       user.Contains("埃") || user.Contains("Å") || user.Contains("å") || user.Contains("屈光度") ||
                                       user.Contains("lx", StringComparison.OrdinalIgnoreCase) || user.Contains("勒克斯") ||
                                       correct.Contains("ly", StringComparison.OrdinalIgnoreCase) || correct.Contains("光年") ||
                                       correct.Contains("pc", StringComparison.OrdinalIgnoreCase) || correct.Contains("秒差距") ||
                                       correct.Contains("au", StringComparison.OrdinalIgnoreCase) || correct.Contains("天文单位") ||
                                       correct.Contains("埃") || correct.Contains("Å") || correct.Contains("å") || correct.Contains("屈光度") ||
                                       correct.Contains("lx", StringComparison.OrdinalIgnoreCase) || correct.Contains("勒克斯");

                if (isAstroOrOptics &&
                    (CheckScientificUnitMultiplierEquivalence(user, correct) || CheckScientificUnitMultiplierEquivalence(normU, normC)))
                {
                    return $"天文与光学工程量纲等价：已自动对齐宏观天文距离（光年 ly、秒差距 pc、天文单位 AU）与微观光学（埃米 Å、纳米 nm、照度 lx、屈光度 D）工程量纲换算及科学容差，对应标准表达 [{correct}]";
                }

                // 国际单位制科学词头换算等价 (如 A与mA、kWh与度与J、h与min与s、kHz与Hz、kJ与J、kΩ与Ω、L与mL、mol/L与mmol/L、g/cm³与kg/m³等) 与物理工程量纲
                if (CheckScientificUnitMultiplierEquivalence(user, correct) || CheckScientificUnitMultiplierEquivalence(normU, normC))
                {
                    return $"国际单位制科学词头换算等价（物理与工程量纲、理化科学量纲与单位换算等价、物理电磁/频率/能量单位智能对齐等价、化学量纲智能换算）：已自动对齐特斯拉 (T <=> Wb/m²)、频率 (Hz <=> s⁻¹)、电能 (kWh <=> J)、电子伏能级 (eV <=> J)、体积容积（L/mL/m³/dm³）、物质的量浓度（mol/L与mmol/L）、密度（g/cm³与kg/m³）、热学比热容与潜热、磁感应强度与电场强度、磁通量（Wb/Mx）、电感（H/mH）、电导（S/mS）、电流（A/mA/μA）、电能度数（kWh/度/J）、时间（h/min/s）、频率（Hz/kHz/MHz）、电容（F/uF/nF/pF）、速度（km/h与m/s）、功率（W/kW/MW）、压强（Pa/kPa/MPa）、电压、阻抗或力学等理化工程量纲智能换算，对应标准答案 [{correct}]";
                }

                // 生物遗传学基因型等位基因与基因座置换等价 (如 AaBb <=> BbAa <=> aAbB, AaBbCc <=> CcBbAa, X^B X^b <=> X^b X^B, I^A I^B <=> I^B I^A)
                if ((CheckGenotypeEquivalence(user, correct) || CheckGenotypeEquivalence(normU, normC)) && normU != normC)
                {
                    return $"生物遗传学基因型等价：已自动识别孟德尔遗传规律、ABO血型或伴性遗传等位基因显隐性排序与因式置换等价性（如 {user} 与 {correct}），对应标准答案 [{correct}]";
                }

                // 数学排列组合符号记号等价 (C_n^m / \binom{n}{m} / A_n^m / P_n^m 等)
                if (CheckCombinatoricsEquivalence(user, correct) || CheckCombinatoricsEquivalence(normU, normC))
                {
                    return $"数学排列组合记号等价：已自动识别排列组合记号（C/A/P/组合数展开）的数理等价性，对应标准表达 [{correct}]";
                }

                // 复数代数形式等价 (z = a + bi, bi + a, 0 + bi 等，需包含虚数单位 i 或工程虚数单位 j)
                if ((normU.Contains("i") || normC.Contains("i") || normU.Contains("j") || normC.Contains("j")) &&
                    TryParseComplex(normU, out var cruR, out var cruI) &&
                    TryParseComplex(normC, out var crcR, out var crcI) &&
                    AreNumbersClose(cruR, crcR) && AreNumbersClose(cruI, crcI) && normU != normC)
                {
                    return $"复数代数形式等价：已自动识别复数 z=a+bi 的实部、虚部与加法交换律表达（支持 a+bi <=> bi+a、纯虚数与工程虚数单位 j/i 容错），对应标准答案 [{correct}]";
                }

                // 空间直角坐标/基底向量/零向量等价 ((x,y,z) vs 方程组 vs 向量)
                if ((user.Contains("\\vec") || correct.Contains("\\vec") || normU.Count(c => c == ',') == 2 || normC.Count(c => c == ',') == 2 || user.Contains("(0,") || correct.Contains("(0,")) &&
                    (CheckCoordinateEquationMatch(normU, normC) || CheckCoordinateEquationMatch(normC, normU)))
                {
                    return $"空间直角坐标/向量等价：已自动识别空间直角坐标 (x,y,z) 与基底向量、零向量及方程组记号的几何等价性，对应标准答案 [{correct}]";
                }

                // 1. 方程组与多元解集等价 (包含逗号或换行分隔的多元方程、cases环境、或二维坐标点)
                bool isCoordU = System.Text.RegularExpressions.Regex.IsMatch(user.Trim(), @"^\([+-]?\d+(?:\.\d+)?\s*,\s*[+-]?\d+(?:\.\d+)?\)$") || user.Contains("(x,") || user.Contains("(x,y)");
                bool isCoordC = System.Text.RegularExpressions.Regex.IsMatch(correct.Trim(), @"^\([+-]?\d+(?:\.\d+)?\s*,\s*[+-]?\d+(?:\.\d+)?\)$") || correct.Contains("(x,") || correct.Contains("(x,y)");
                bool hasMultiVarsU = (normU.Contains("x") && normU.Contains("y")) || (normU.Contains("y") && normU.Contains("z")) || user.Contains("cases") || isCoordU;
                bool hasMultiVarsC = (normC.Contains("x") && normC.Contains("y")) || (normC.Contains("y") && normC.Contains("z")) || correct.Contains("cases") || isCoordC;
                bool isEqSystemU = (user.Contains(",") && user.Contains("=") && hasMultiVarsU) || user.Contains("cases") || isCoordU;
                bool isEqSystemC = (correct.Contains(",") && correct.Contains("=")) || correct.Contains("cases") || isCoordC;
                if ((isEqSystemU || isEqSystemC) && (hasMultiVarsU || hasMultiVarsC))
                {
                    return $"方程组与多元解集等价：已识别未知数解集的无序/坐标表达，对应标准解 [{correct}]";
                }

                // 方程多根解集表达等价 (如 x_1=1, x_2=-2 与 {1, -2}、x=1或x=-2 等)
                bool hasRootVarU = normU.Contains("x_1") || normU.Contains("x_2") || normU.Contains("x=");
                bool hasRootVarC = normC.Contains("x_1") || normC.Contains("x_2") || normC.Contains("x=");
                if ((hasRootVarU || hasRootVarC) && !normU.Contains("|") && !normC.Contains("|") && !user.Contains("u") && !user.Contains("∪"))
                {
                    return $"方程根解集等价：已识别方程各根的集合/或关系表达与根下标无序对应，对应标准解 [{correct}]";
                }

                // 2. 电极反应半反应式电子转移移项等价 (优先于普通方程式匹配，提供精准教学反馈)
                if ((normU.Contains("e-") || normC.Contains("e-") || normU.Contains("e^-") || normC.Contains("e^-") || normU.Contains("电子")) &&
                    (normU.Contains("=") || normU.Contains("->") || normC.Contains("=") || normC.Contains("->")))
                {
                    return $"电极反应式与电子转移等价：已识别电极反应半反应式中的电子转移项移项等价性，对应标准反应式 [{correct}]";
                }

                // 4. 有机化学烃类通式与反应焓变等价
                if (CheckOrganicGeneralFormulaEquivalence(user, correct) || CheckOrganicGeneralFormulaEquivalence(normU, normC))
                {
                    return $"有机化学通式等价：已自动识别有机烃类（烷/烯/炔/芳香烃）或衍生物通式及焓变吸放热符号的规范表达，对应标准通式 [{correct}]";
                }

                // 5. 概率统计与随机变量记号等价
                if (CheckProbabilityStatisticsEquivalence(user, correct) || CheckProbabilityStatisticsEquivalence(normU, normC))
                {
                    return $"概率统计记号等价：已自动识别正态分布 N(μ,σ^2)、期望 E(X)/EX 或方差 D(X)/Var(X) 的数学符号等价性，对应标准答案 [{correct}]";
                }

                // 6. 化学方程式反应项等价 (需包含反应物生成物加号或特征反应箭头)
                if (CheckChemicalEquationEquivalence(user, correct) || CheckChemicalEquationEquivalence(normU, normC) ||
                    (((normU.Contains("=") && normU.Contains("+")) || normU.Contains("->") || normU.Contains("<=>")) &&
                     ((normC.Contains("=") && normC.Contains("+")) || normC.Contains("->") || normC.Contains("<=>"))))
                {
                    if (user.Contains("overset") || correct.Contains("overset") || user.Contains("stackrel") || correct.Contains("stackrel") || user.Contains("点燃") || user.Contains("加热") || user.Contains("高温") || user.Contains("催化剂") || user.Contains("通电") || user.Contains("电解") || user.Contains("高压"))
                    {
                        return $"化学反应方程式条件等价：已自动识别反应条件标注（如点燃、加热、催化剂、通电、电解等）与标准方程式等价对应 [{correct}]";
                    }
                    return $"化学方程式反应项等价：已识别反应物与生成物项无序书写、状态沉淀气标容错与反应箭头规范，对应标准方程式 [{correct}]";
                }

                // 7. 有机化学结构简式与分子式等价
                if (IsOrganicStructureEquivalent(user, correct) || IsOrganicStructureEquivalent(normU, normC))
                {
                    return $"有机化学结构简式与分子式等价：已识别结构简式、示性式与分子式（如 CH2=CH2 与 C2H4，CH3CH2OH 与 C2H5OH，CH3COOH 与 C2H4O2，(CH3)2CO 与 C3H6O）的化学等价性，对应标准答案 [{correct}]";
                }

                // 8. 比例与比值形式等价 (如 3:4 vs 3比4 vs 3/4)
                if ((user.Contains(':') || correct.Contains(':') || user.Contains("比") || correct.Contains("比") || user.Contains('：') || correct.Contains('：')) &&
                    (CheckRatioFractionEquivalence(user, correct) || CheckRatioFractionEquivalence(normU, normC)))
                {
                    return $"比值与比率智能等价：已识别比例书写形式（如 A:B、A比B 与最简分数）的数学等价性，对应标准答案 [{correct}]";
                }

                bool hasIneqU = user.Contains("<") || user.Contains(">") || user.Contains("≤") || user.Contains("≥");
                bool hasIneqC = correct.Contains("<") || correct.Contains(">") || correct.Contains("≤") || correct.Contains("≥");
                if ((hasIneqU || hasIneqC) && (user.Contains("[") || user.Contains("(") || correct.Contains("[") || correct.Contains("(")))
                {
                    return $"不等式与实数区间解集等价：已识别不等式与区间的相互转化表达，对应标准表达 [{correct}]";
                }

                if (StripCommonUnits(normU) == StripCommonUnits(normC) && normU != normC)
                {
                    return $"物理/科学单位智能对齐等价：已自动识别数值并对齐复合单位，对应标准答案 [{correct}]";
                }

                // 三角函数幂次记号等价 (如 \sin^2 x vs (\sin x)^2)
                if ((normU.Contains("sin") || normU.Contains("cos") || normU.Contains("tan") || normU.Contains("cot") || normC.Contains("sin") || normC.Contains("cos") || normC.Contains("tan")) &&
                    (normU.Contains("^") || normC.Contains("^") || user.Contains("^") || correct.Contains("^")))
                {
                    return $"三角函数幂次记号等价：已自动识别 sin^2(x) 与 (sin x)^2 的代数等价性，对应标准答案 [{correct}]";
                }

                // 命题逻辑充分必要条件等价
                if (normC == "充要条件" || normC == "充分不必要条件" || normC == "必要不充分条件" || normC == "既不充分也不必要条件" ||
                    normU == "充要条件" || normU == "充分不必要条件" || normU == "必要不充分条件" || normU == "既不充分也不必要条件")
                {
                    return $"命题充分必要条件等价：已自动识别逻辑命题充分必要条件的规范等价性，对应标准答案 [{correct}]";
                }

                // 函数单调性与奇偶性表述等价
                if (normC == "单调递增" || normC == "单调递减" || normC == "偶函数" || normC == "奇函数" ||
                    normU == "单调递增" || normU == "单调递减" || normU == "偶函数" || normU == "奇函数")
                {
                    return $"函数单调性/奇偶性表述等价：已自动识别函数增减性或奇偶性质的数学等价性，对应标准答案 [{correct}]";
                }

                // 方程正负号 ± 复合解等价
                if ((normU.Contains("+-") || normC.Contains("+-") || user.Contains("±") || correct.Contains("±")) &&
                    (normU.Contains("x_") || normC.Contains("x_") || normU.Contains("x=") || normC.Contains("x=") || normU.Contains("{") || normC.Contains("{") || normU.Contains("或") || normC.Contains("或") || normU.Contains(",") || normC.Contains(",")))
                {
                    return $"方程正负解/共轭根等价：已自动识别 ± 正负号复合表达式与两实根列表的数学等价性，对应标准解 [{correct}]";
                }

                // 化学式、可逆符号与离子电荷等价
                if ((user.Contains("3+") || user.Contains("2+") || user.Contains("3-") || user.Contains("2-") || user.Contains("³⁺") || user.Contains("²⁺") || user.Contains("⁻") || user.Contains("⁺") || user.Contains("⇌") || correct.Contains("⇌")) &&
                    (correct.Contains("3+") || correct.Contains("2+") || correct.Contains("3-") || correct.Contains("2-") || correct.Contains("³⁺") || correct.Contains("²⁺") || correct.Contains("⁻") || correct.Contains("⁺") || correct.Contains("<=>") || user.Contains("<=>")))
                {
                    return $"化学式与离子电荷等价：已自动识别化学式角标、可逆符号与离子化合价符号等价性，对应标准答案 [{correct}]";
                }

                if (normU.StartsWith("{") && normU.EndsWith("}") && normC.StartsWith("{") && normC.EndsWith("}"))
                {
                    return $"有限集合元素等价：已识别集合元素的无序等价性，标准表达建议按元素升序书写 [{correct}]";
                }

                if (user.Contains("10^") || correct.Contains("10^") || user.Contains("e") || correct.Contains("e") || user.Contains("E") || correct.Contains("E") || user.Contains("×") || user.Contains("\\times"))
                {
                    return $"科学记数法等价：您输入的 [{user}] 与标准答案数值一致，考试建议书写标准 a×10^n 形式 [{correct}]";
                }

                if (IsChemicalNomenclatureEquivalent(user, correct))
                {
                    return $"化学品名称与化学式智能等价：已自动识别化学品俗名/中文名与标准化学式对应关系 [{user}] 对应 [{correct}]";
                }

                if ((normU == "r" || normU == "全体实数" || normU == "实数集") && (normC == "r" || normC == "全体实数" || normC == "实数集" || normC.Contains("inf")))
                {
                    return $"全实数集合域等价：已识别全体实数、实数集与实数域 \\mathbb{{R}} / (-∞, +∞) 等价，对应标准答案 [{correct}]";
                }

                if ((normU == "∅" || normU == "空集" || normU == "无解" || normU == "不存在") && (normC == "∅" || normC == "空集" || normC == "无解" || normC == "不存在" || normC.Contains("emptyset")))
                {
                    return $"解集与空集等价：已识别无解/无实数解与空集 \\emptyset 的集合论等价性，对应标准答案 [{correct}]";
                }

                // 多空填空无序组合等价 (如 氧气；氢气 <=> 氢气、氧气)
                if (CheckMultiItemSetEquivalence(user, correct))
                {
                    return $"多空填空无序组合等价：已自动识别并匹配多个填空项的无序对应关系，对应标准答案 [{correct}]";
                }

                if ((user.Contains("sqrt") || correct.Contains("sqrt") || user.Contains("\\sqrt") || correct.Contains("\\sqrt")) &&
                    (user.Contains("/") || correct.Contains("/") || user.Contains("\\frac") || correct.Contains("\\frac")))
                {
                    return $"分母有理化与根式数值等价：您输入的 [{user}] 与标准答案 [{correct}] 数值完全等价，已通过精准数学求值判定";
                }

                if (user.Contains('/') || correct.Contains('/') || user.Contains("\\frac") || correct.Contains("\\frac") || user.Contains('.') || correct.Contains('.'))
                {
                    return $"数值运算等价：您输入的 [{user}] 与标准答案 [{correct}] 数值完全一致，数学考试建议优先书写最简分数";
                }

                if (user.Contains("±") || correct.Contains("±") || user.Contains("+-") || correct.Contains("+-") || user.Contains("或") || correct.Contains("或"))
                {
                    return $"方程解集展开等价：已识别多解枚举/正负号展开逻辑与标准答案一致";
                }

                return $"智能表达式规范化等价：已自动对齐符号、排版与规范格式，对应标准答案 [{correct}]";
            }

            return $"智能等价认可：已自动识别并采纳您的作答表达";
        }

        public static bool CheckAnswerCorrectness(Question question, string userAnswer)
        {
            if (string.IsNullOrWhiteSpace(userAnswer)) return false;

            var cleanUser = userAnswer.Trim();
            var cleanCorrect = (question.CorrectAnswer ?? "").Trim();

            static char NormalizeChoiceKey(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return ' ';
                string trimmed = raw.Trim();
                string extracted = Northtropic.Helpers.QuestionShuffleHelper.ExtractChoicePrefix(trimmed);
                if (!string.IsNullOrEmpty(extracted) && extracted.Length == 1 && char.IsLetter(extracted[0]))
                {
                    return char.ToUpperInvariant(extracted[0]);
                }
                char c = char.ToUpperInvariant(trimmed[0]);
                if (trimmed.Length == 1 && c >= '1' && c <= '9')
                {
                    return (char)('A' + (c - '1'));
                }
                return c;
            }

            if (question.Type == QuestionType.SingleChoice)
            {
                // 1. 选项前缀键比对 (支持 1->A, 2->B 映射以及 (A), ①, [A] 规范化映射)
                if (cleanUser.Length > 0 && cleanCorrect.Length > 0)
                {
                    char uKey = NormalizeChoiceKey(cleanUser);
                    char cKey = NormalizeChoiceKey(cleanCorrect);
                    if (uKey >= 'A' && uKey <= 'Z' && cKey >= 'A' && cKey <= 'Z' && uKey == cKey)
                    {
                        return true;
                    }
                }

                // 2. 完整字符串忽略大小写比对
                if (string.Equals(cleanUser, cleanCorrect, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                // 3. 题干选项文本回退比对 (例如用户输入了具体选项内容，或 CorrectAnswer 为具体选项文本)
                if (!string.IsNullOrWhiteSpace(question.OptionsJson))
                {
                    try
                    {
                        var options = System.Text.Json.JsonSerializer.Deserialize<List<string>>(question.OptionsJson);
                        if (options != null && options.Count > 0)
                        {
                            int correctIdx = -1;
                            if (cleanCorrect.Length > 0)
                            {
                                char cKey = NormalizeChoiceKey(cleanCorrect);
                                if (cKey >= 'A' && cKey <= 'Z')
                                {
                                    correctIdx = cKey - 'A';
                                }
                            }
                            if (correctIdx == -1)
                            {
                                correctIdx = options.FindIndex(o => string.Equals(o.Trim(), cleanCorrect, StringComparison.OrdinalIgnoreCase) || o.Trim().StartsWith(cleanCorrect, StringComparison.OrdinalIgnoreCase));
                            }

                            if (correctIdx >= 0 && correctIdx < options.Count)
                            {
                                var correctOptText = options[correctIdx].Trim();
                                if (string.Equals(cleanUser, correctOptText, StringComparison.OrdinalIgnoreCase)) return true;
                                var strippedOpt = System.Text.RegularExpressions.Regex.Replace(correctOptText, @"^[A-Za-z0-9][\.\、\s]+", "").Trim();
                                var strippedUser = System.Text.RegularExpressions.Regex.Replace(cleanUser, @"^[A-Za-z0-9][\.\、\s]+", "").Trim();
                                if (!string.IsNullOrEmpty(strippedOpt) && string.Equals(strippedUser, strippedOpt, StringComparison.OrdinalIgnoreCase))
                                {
                                    return true;
                                }
                            }
                        }
                    }
                    catch { }
                }

                return false;
            }
            if (question.Type == QuestionType.MultipleChoice)
            {
                // 多选题支持组合逗号/空格分隔比较，以及直接键入连写字母 (如 "ABD" 或 "124")
                static IEnumerable<char> ExtractChoiceLetters(string raw)
                {
                    var tokens = raw.ToUpperInvariant()
                        .Split(new[] { ',', ' ', '、', '，', ';', '；', '|' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(t => t.Trim())
                        .Where(t => !string.IsNullOrEmpty(t));

                    foreach (var token in tokens)
                    {
                        if (token.Length > 1 && token.All(c => (c >= 'A' && c <= 'Z') || (c >= '1' && c <= '9')))
                        {
                            foreach (var c in token)
                            {
                                char norm = (c >= '1' && c <= '9') ? (char)('A' + (c - '1')) : c;
                                yield return norm;
                            }
                        }
                        else
                        {
                            yield return NormalizeChoiceKey(token);
                        }
                    }
                }

                var userKeys = ExtractChoiceLetters(cleanUser).Where(c => c >= 'A' && c <= 'Z').OrderBy(k => k).Distinct();
                var correctKeys = ExtractChoiceLetters(cleanCorrect).Where(c => c >= 'A' && c <= 'Z').OrderBy(k => k).Distinct();

                return string.Join("", userKeys) == string.Join("", correctKeys);
            }
            if (question.Type == QuestionType.FillInBlank)
            {
                return CheckFillInBlankMatch(cleanUser, cleanCorrect);
            }

            // 主观题只要用户提交非空内容即视为完成（后续由 AI 进行深度智能评分）
            return cleanUser.Length >= 5;
        }

        public static bool TryNormalizeJudgement(string s, out bool val)
        {
            if (string.IsNullOrWhiteSpace(s))
            {
                val = false;
                return false;
            }
            s = s.Trim();
            // 去除常见的选项编号前缀，如 "A. 正确", "A、对", "(A) 正确", "[B] 错误", "B: 错" 等
            if (s.Length >= 3 && ((s[0] >= 'a' && s[0] <= 'e') || (s[0] >= 'A' && s[0] <= 'E')))
            {
                char sep = s[1];
                if (sep == '.' || sep == '、' || sep == ':' || sep == '：' || sep == ' ' || sep == ')' || sep == '）' || sep == ']' || sep == '】')
                {
                    s = s.Substring(2).Trim();
                }
            }
            else if (s.Length >= 4 && (s[0] == '(' || s[0] == '（' || s[0] == '[' || s[0] == '【') && ((s[1] >= 'a' && s[1] <= 'e') || (s[1] >= 'A' && s[1] <= 'E')))
            {
                char sep = s[2];
                if (sep == ')' || sep == '）' || sep == ']' || sep == '】' || sep == '.' || sep == ' ')
                {
                    s = s.Substring(3).Trim();
                }
            }

            s = s.ToLowerInvariant().Trim('.', '。', '!', '！', ' ', '(', ')', '（', '）', '[', ']', '【', '】');
            if (s == "对" || s == "正确" || s == "√" || s == "v" || s == "true" || s == "t" || s == "yes" || s == "y" || s == "是" || s == "right" || s == "r" || s == "1")
            {
                val = true;
                return true;
            }
            if (s == "错" || s == "错误" || s == "×" || s == "x" || s == "false" || s == "f" || s == "no" || s == "n" || s == "否" || s == "wrong" || s == "w" || s == "0")
            {
                val = false;
                return true;
            }
            val = false;
            return false;
        }

        public static bool AreNumbersClose(double a, double b)
        {
            if (double.IsNaN(a) || double.IsNaN(b)) return false;
            if (double.IsInfinity(a) || double.IsInfinity(b)) return a == b;
            if (a == b) return true;
            double diff = Math.Abs(a - b);
            if (a == 0 || b == 0)
            {
                return diff < 1e-6;
            }
            double maxVal = Math.Max(Math.Abs(a), Math.Abs(b));
            return (diff / maxVal) < 1e-4;
        }

        public static bool TryParseFractionOrDouble(string s, out double val)
        {
            val = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim().Trim('(', ')').Replace("−", "-").Replace("－", "-").Replace("＋", "+").Replace("％", "%").Replace("\\%", "%");
            if (string.IsNullOrEmpty(s)) return false;

            // 1. 百分比智能识别 (例如 25% -> 0.25, 0.5% -> 0.005)
            if (s.EndsWith("%"))
            {
                var pctPart = s.Substring(0, s.Length - 1).Trim();
                if (TryParseFractionOrDouble(pctPart, out var pctVal))
                {
                    val = pctVal / 100.0;
                    return true;
                }
            }

            // 2. LaTeX 分式解析 (支持 \frac{a}{b}, \dfrac{a}{b}, \tfrac{a}{b} 以及带符号如 -\frac{1}{2})
            var fracMatch = System.Text.RegularExpressions.Regex.Match(s, @"^([+-]?)\s*\\(?:frac|dfrac|tfrac)\s*\{([^}]+)\}\s*\{([^}]+)\}$");
            if (fracMatch.Success)
            {
                double sign = fracMatch.Groups[1].Value == "-" ? -1.0 : 1.0;
                var numStr = fracMatch.Groups[2].Value.Trim();
                var denStr = fracMatch.Groups[3].Value.Trim();
                if (TryParseFractionOrDouble(numStr, out double num) &&
                    TryParseFractionOrDouble(denStr, out double den) &&
                    Math.Abs(den) > 1e-9)
                {
                    val = sign * (num / den);
                    return true;
                }
            }

            // 3. 常规浮点数解析
            if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out val))
            {
                return true;
            }

            // 4. 标准斜杠分式解析 (如 a/b, 3/4, -1/2)
            var slashIdx = s.IndexOf('/');
            if (slashIdx > 0 && slashIdx < s.Length - 1)
            {
                var numStr = s.Substring(0, slashIdx).Trim().Trim('(', ')');
                var denStr = s.Substring(slashIdx + 1).Trim().Trim('(', ')');
                if (double.TryParse(numStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double num) &&
                    double.TryParse(denStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double den) &&
                    Math.Abs(den) > 1e-9)
                {
                    val = num / den;
                    return true;
                }
            }

            return false;
        }

        private static (char v1, char v2) DetectVariables(string eq)
        {
            var letters = new List<char>();
            foreach (char ch in eq)
            {
                if (char.IsLetter(ch))
                {
                    char lower = char.ToLowerInvariant(ch);
                    if (lower != 'e' && lower != 'i' && !letters.Contains(lower))
                    {
                        letters.Add(lower);
                    }
                }
            }

            // 若包含平面直角坐标常用变量 x 或 y，则基底变量严格固定为 (x, y)，保证 x 与 y 不被混淆
            if (letters.Contains('x') || letters.Contains('y') || letters.Count == 0)
            {
                return ('x', 'y');
            }

            char v1 = letters[0];
            char v2 = letters.Count > 1 ? letters[1] : (v1 == 'a' ? 'b' : 'a');
            return (v1, v2);
        }

        private static bool TryParseLinearExpression(string expr, char var1, char var2, out double a, out double b, out double c)
        {
            a = 0; b = 0; c = 0;
            if (string.IsNullOrWhiteSpace(expr)) return false;

            expr = expr.Trim().Replace(" ", "").Replace("（", "(").Replace("）", ")");
            expr = System.Text.RegularExpressions.Regex.Replace(expr, @"\\frac\{([^}]+)\}\{([^}]+)\}", "(($1)/($2))");

            // 规范化截距式负分母/负分子 (例如 x/(-4) 或 +y/(-5) 或 -y/(-5))
            expr = System.Text.RegularExpressions.Regex.Replace(expr, @"(?<=^|[+])\s*\(?([a-zA-Z0-9]+)\)?/\(\s*-\s*(\d+(?:\.\d+)?)\s*\)", "-$1/$2");
            expr = System.Text.RegularExpressions.Regex.Replace(expr, @"-\s*\(?([a-zA-Z0-9]+)\)?/\(\s*-\s*(\d+(?:\.\d+)?)\s*\)", "+$1/$2");
            expr = System.Text.RegularExpressions.Regex.Replace(expr, @"(?<=^|[+])\s*\(\s*-\s*([a-zA-Z0-9]+)\s*\)/(\d+(?:\.\d+)?)", "-$1/$2");
            expr = System.Text.RegularExpressions.Regex.Replace(expr, @"-\s*\(\s*-\s*([a-zA-Z0-9]+)\s*\)/(\d+(?:\.\d+)?)", "+$1/$2");

            expr = System.Text.RegularExpressions.Regex.Replace(expr, @"(?<=^|[+-])-\(([^()]+)\)", "-1*($1)");
            expr = System.Text.RegularExpressions.Regex.Replace(expr, @"(?<=^|[+-])\+\(([^()]+)\)", "+1*($1)");
            expr = System.Text.RegularExpressions.Regex.Replace(expr, @"(?<=^|[+-])\(([^()]+)\)", "1*($1)");

            var parenPattern = @"([+-]?\d+(?:\.\d+)?)\s*\*?\s*\(\s*([^()]+)\s*\)";
            int maxUnfold = 5;
            while (maxUnfold-- > 0 && System.Text.RegularExpressions.Regex.IsMatch(expr, parenPattern))
            {
                expr = System.Text.RegularExpressions.Regex.Replace(expr, parenPattern, match =>
                {
                    double factor = double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                    string inner = match.Groups[2].Value;
                    var innerMatches = System.Text.RegularExpressions.Regex.Matches(inner, @"([+-]?)([^+-]+)");
                    var expanded = new System.Text.StringBuilder();
                    foreach (System.Text.RegularExpressions.Match im in innerMatches)
                    {
                        double sign = im.Groups[1].Value == "-" ? -1.0 : 1.0;
                        string term = im.Groups[2].Value.Trim();
                        if (string.IsNullOrEmpty(term)) continue;

                        if (term.Contains(var1))
                        {
                            string rest = term.Replace(var1.ToString(), "").Replace("*", "");
                            double coef = string.IsNullOrEmpty(rest) ? 1.0 : (double.TryParse(rest, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cv) ? cv : 1.0);
                            double res = factor * sign * coef;
                            expanded.Append(res >= 0 ? $"+{res}{var1}" : $"{res}{var1}");
                        }
                        else if (term.Contains(var2))
                        {
                            string rest = term.Replace(var2.ToString(), "").Replace("*", "");
                            double coef = string.IsNullOrEmpty(rest) ? 1.0 : (double.TryParse(rest, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cv) ? cv : 1.0);
                            double res = factor * sign * coef;
                            expanded.Append(res >= 0 ? $"+{res}{var2}" : $"{res}{var2}");
                        }
                        else
                        {
                            if (double.TryParse(term, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var constVal))
                            {
                                double res = factor * sign * constVal;
                                expanded.Append(res >= 0 ? $"+{res}" : $"{res}");
                            }
                        }
                    }
                    return expanded.ToString();
                });
            }

            var matches = System.Text.RegularExpressions.Regex.Matches(expr, @"([+-]?)([^+-]+)");
            if (matches.Count == 0) return false;

            double sumA = 0;
            double sumB = 0;
            double sumC = 0;

            foreach (System.Text.RegularExpressions.Match m in matches)
            {
                var signStr = m.Groups[1].Value;
                double sign = signStr == "-" ? -1.0 : 1.0;
                var term = m.Groups[2].Value.Trim();
                if (string.IsNullOrEmpty(term)) continue;

                if (var1 != var2 && term.Contains(var1) && term.Contains(var2))
                {
                    return false;
                }

                if (term.Contains(var1))
                {
                    if (term.Contains("^")) return false;
                    string rest = term.Replace(var1.ToString(), "").Replace("*", "").Replace("(", "").Replace(")", "").Trim();
                    double coef;
                    if (string.IsNullOrEmpty(rest))
                    {
                        coef = 1.0;
                    }
                    else if (rest.StartsWith("/"))
                    {
                        if (!TryParseFractionOrDouble(rest.Substring(1), out double denom) || Math.Abs(denom) < 1e-9)
                            return false;
                        coef = 1.0 / denom;
                    }
                    else if (!TryParseFractionOrDouble(rest, out coef))
                    {
                        return false;
                    }
                    sumA += sign * coef;
                }
                else if (term.Contains(var2))
                {
                    if (term.Contains("^")) return false;
                    string rest = term.Replace(var2.ToString(), "").Replace("*", "").Replace("(", "").Replace(")", "").Trim();
                    double coef;
                    if (string.IsNullOrEmpty(rest))
                    {
                        coef = 1.0;
                    }
                    else if (rest.StartsWith("/"))
                    {
                        if (!TryParseFractionOrDouble(rest.Substring(1), out double denom) || Math.Abs(denom) < 1e-9)
                            return false;
                        coef = 1.0 / denom;
                    }
                    else if (!TryParseFractionOrDouble(rest, out coef))
                    {
                        return false;
                    }
                    sumB += sign * coef;
                }
                else
                {
                    if (!TryParseFractionOrDouble(term, out double cVal))
                    {
                        return false;
                    }
                    sumC += sign * cVal;
                }
            }

            a = sumA;
            b = sumB;
            c = sumC;
            return true;
        }

        public static bool TryNormalizeLinearEquation(string eq, out double normA, out double normB, out double normC)
        {
            normA = 0; normB = 0; normC = 0;
            if (string.IsNullOrWhiteSpace(eq)) return false;

            var parts = eq.Split('=');
            if (parts.Length != 2) return false;

            string left = parts[0].Trim();
            string right = parts[1].Trim();

            var (v1, v2) = DetectVariables(eq);

            if (!TryParseLinearExpression(left, v1, v2, out double lA, out double lB, out double lC) ||
                !TryParseLinearExpression(right, v1, v2, out double rA, out double rB, out double rC))
            {
                return false;
            }

            double A = lA - rA;
            double B = lB - rB;
            double C = lC - rC;

            if (Math.Abs(A) < 1e-7 && Math.Abs(B) < 1e-7)
            {
                return false;
            }

            if (Math.Abs(A) > 1e-7)
            {
                if (A < 0)
                {
                    A = -A;
                    B = -B;
                    C = -C;
                }
                normA = 1.0;
                normB = Math.Round(B / A, 6);
                normC = Math.Round(C / A, 6);
                if (normB == 0.0) normB = 0.0;
                if (normC == 0.0) normC = 0.0;
                return true;
            }
            else
            {
                if (B < 0)
                {
                    B = -B;
                    C = -C;
                }
                normA = 0.0;
                normB = 1.0;
                normC = Math.Round(C / B, 6);
                if (normC == 0.0) normC = 0.0;
                return true;
            }
        }

        public static bool TryNormalizeHyperbolaEquation(
            string eq,
            out HyperbolaOrientation orientation,
            out double centerX,
            out double centerY,
            out double aSquared,
            out double bSquared)
        {
            orientation = HyperbolaOrientation.Horizontal;
            centerX = 0; centerY = 0; aSquared = 0; bSquared = 0;
            if (string.IsNullOrWhiteSpace(eq)) return false;

            string clean = eq.Trim().Replace(" ", "").Replace("（", "(").Replace("）", ")")
                             .Replace("^{2}", "^2").Replace("^{02}", "^2");

            var parts = clean.Split('=');
            if (parts.Length != 2) return false;

            double cx2 = 0, cy2 = 0, cxy = 0, cx = 0, cy = 0, c0 = 0;

            if (!TryParseCircleSide(parts[0], ref cx2, ref cy2, ref cxy, ref cx, ref cy, ref c0, sign: 1.0))
                return false;

            if (!TryParseCircleSide(parts[1], ref cx2, ref cy2, ref cxy, ref cx, ref cy, ref c0, sign: -1.0))
                return false;

            // 双曲线代数特征：无交叉项 cxy == 0, 二次项系数严格异号 cx2 * cy2 < 0
            if (Math.Abs(cxy) > 1e-5) return false;
            if (cx2 * cy2 >= -1e-6) return false;

            // cx2 * (x - x0)^2 + cy2 * (y - y0)^2 = cRhs
            double x0 = -cx / (2.0 * cx2);
            double y0 = -cy / (2.0 * cy2);
            double cRhs = cx2 * x0 * x0 + cy2 * y0 * y0 - c0;

            if (Math.Abs(cRhs) <= 1e-5) return false; // 排除相交渐近线退化形式

            double qx = cRhs / cx2;
            double qy = cRhs / cy2;

            if (qx > 1e-5 && qy < -1e-5)
            {
                // (x - x0)^2 / a^2 - (y - y0)^2 / b^2 = 1 (焦点在水平轴 / 对应 x)
                orientation = HyperbolaOrientation.Horizontal;
                centerX = Math.Round(x0, 4);
                centerY = Math.Round(y0, 4);
                aSquared = Math.Round(qx, 4);
                bSquared = Math.Round(-qy, 4);
                if (centerX == 0.0) centerX = 0.0;
                if (centerY == 0.0) centerY = 0.0;
                return true;
            }
            else if (qy > 1e-5 && qx < -1e-5)
            {
                // (y - y0)^2 / a^2 - (x - x0)^2 / b^2 = 1 (焦点在垂直轴 / 对应 y)
                orientation = HyperbolaOrientation.Vertical;
                centerX = Math.Round(x0, 4);
                centerY = Math.Round(y0, 4);
                aSquared = Math.Round(qy, 4);
                bSquared = Math.Round(-qx, 4);
                if (centerX == 0.0) centerX = 0.0;
                if (centerY == 0.0) centerY = 0.0;
                return true;
            }

            return false;
        }

        public static bool TryNormalizeParabolaEquation(
            string eq,
            out ParabolaOrientation orientation,
            out double vertexX,
            out double vertexY,
            out double twoP)
        {
            orientation = ParabolaOrientation.Horizontal;
            vertexX = 0; vertexY = 0; twoP = 0;
            if (string.IsNullOrWhiteSpace(eq)) return false;

            string clean = eq.Trim().Replace(" ", "").Replace("（", "(").Replace("）", ")")
                             .Replace("^{2}", "^2").Replace("^{02}", "^2");

            var parts = clean.Split('=');
            if (parts.Length != 2) return false;

            double cx2 = 0, cy2 = 0, cxy = 0, cx = 0, cy = 0, c0 = 0;

            if (!TryParseCircleSide(parts[0], ref cx2, ref cy2, ref cxy, ref cx, ref cy, ref c0, sign: 1.0))
                return false;

            if (!TryParseCircleSide(parts[1], ref cx2, ref cy2, ref cxy, ref cx, ref cy, ref c0, sign: -1.0))
                return false;

            // 抛物线代数特征：无交叉项 cxy == 0, 且恰好只有一个二次项非零
            if (Math.Abs(cxy) > 1e-5) return false;

            bool hasY2 = Math.Abs(cy2) > 1e-5 && Math.Abs(cx2) <= 1e-5;
            bool hasX2 = Math.Abs(cx2) > 1e-5 && Math.Abs(cy2) <= 1e-5;

            if (!hasY2 && !hasX2) return false;

            if (hasY2)
            {
                // 对称轴平行于 x 轴: (y - y0)^2 = 2p * (x - x0)
                // 展开: cy2*y^2 + cy*y + cx*x + c0 = 0
                // 必须含 x 的一次项 (cx 非零)
                if (Math.Abs(cx) <= 1e-5) return false;

                double y0 = -cy / (2.0 * cy2);
                // cy2 * (y - y0)^2 = -cx * x - (c0 - cy2 * y0^2) = -cx * (x - x0)
                // 其中 x0 = (cy2 * y0^2 - c0) / cx
                double x0 = (cy2 * y0 * y0 - c0) / cx;
                double p2 = -cx / cy2;

                orientation = ParabolaOrientation.Horizontal;
                vertexX = Math.Round(x0, 4);
                vertexY = Math.Round(y0, 4);
                twoP = Math.Round(p2, 4);
                if (vertexX == 0.0) vertexX = 0.0;
                if (vertexY == 0.0) vertexY = 0.0;
                if (twoP == 0.0) twoP = 0.0;
                return true;
            }
            else
            {
                // 对称轴平行于 y 轴: (x - x0)^2 = 2p * (y - y0)
                // 展开: cx2*x^2 + cx*x + cy*y + c0 = 0
                // 必须含 y 的一次项 (cy 非零)
                if (Math.Abs(cy) <= 1e-5) return false;

                double x0 = -cx / (2.0 * cx2);
                // cx2 * (x - x0)^2 = -cy * y - (c0 - cx2 * x0^2) = -cy * (y - y0)
                // 其中 y0 = (cx2 * x0^2 - c0) / cy
                double y0 = (cx2 * x0 * x0 - c0) / cy;
                double p2 = -cy / cx2;

                orientation = ParabolaOrientation.Vertical;
                vertexX = Math.Round(x0, 4);
                vertexY = Math.Round(y0, 4);
                twoP = Math.Round(p2, 4);
                if (vertexX == 0.0) vertexX = 0.0;
                if (vertexY == 0.0) vertexY = 0.0;
                if (twoP == 0.0) twoP = 0.0;
                return true;
            }
        }

        public static bool TryNormalizeEllipseEquation(string eq, out double centerX, out double centerY, out double aSquared, out double bSquared)
        {
            centerX = 0; centerY = 0; aSquared = 0; bSquared = 0;
            if (string.IsNullOrWhiteSpace(eq)) return false;

            string clean = eq.Trim().Replace(" ", "").Replace("（", "(").Replace("）", ")")
                             .Replace("^{2}", "^2").Replace("^{02}", "^2");

            var parts = clean.Split('=');
            if (parts.Length != 2) return false;

            double cx2 = 0, cy2 = 0, cxy = 0, cx = 0, cy = 0, c0 = 0;

            if (!TryParseCircleSide(parts[0], ref cx2, ref cy2, ref cxy, ref cx, ref cy, ref c0, sign: 1.0))
                return false;

            if (!TryParseCircleSide(parts[1], ref cx2, ref cy2, ref cxy, ref cx, ref cy, ref c0, sign: -1.0))
                return false;

            // 椭圆代数特征：无交叉项 cxy == 0, 二次项系数同号严格正数 (若同负则同乘 -1)
            if (Math.Abs(cxy) > 1e-5) return false;

            if (cx2 < 0 && cy2 < 0 && c0 > 0)
            {
                cx2 = -cx2;
                cy2 = -cy2;
                cx = -cx;
                cy = -cy;
                c0 = -c0;
            }

            if (cx2 <= 1e-5 || cy2 <= 1e-5) return false;

            // cx2 * (x - x0)^2 + cy2 * (y - y0)^2 = C_rhs
            double x0 = -cx / (2.0 * cx2);
            double y0 = -cy / (2.0 * cy2);
            double cRhs = cx2 * x0 * x0 + cy2 * y0 * y0 - c0;

            if (cRhs <= 1e-5) return false;

            double aSq = cRhs / cx2;
            double bSq = cRhs / cy2;

            centerX = Math.Round(x0, 4);
            centerY = Math.Round(y0, 4);
            aSquared = Math.Round(aSq, 4);
            bSquared = Math.Round(bSq, 4);
            if (centerX == 0.0) centerX = 0.0;
            if (centerY == 0.0) centerY = 0.0;
            return true;
        }

        public static bool TryNormalizeCircleEquation(string eq, out double centerX, out double centerY, out double rSquared)
        {
            centerX = 0; centerY = 0; rSquared = 0;
            if (string.IsNullOrWhiteSpace(eq)) return false;

            // 预处理：消除空格，统一中英文括号与上标
            string clean = eq.Trim().Replace(" ", "").Replace("（", "(").Replace("）", ")")
                             .Replace("^{2}", "^2").Replace("^{02}", "^2");

            var parts = clean.Split('=');
            if (parts.Length != 2) return false;

            double cx2 = 0, cy2 = 0, cxy = 0, cx = 0, cy = 0, c0 = 0;

            if (!TryParseCircleSide(parts[0], ref cx2, ref cy2, ref cxy, ref cx, ref cy, ref c0, sign: 1.0))
                return false;

            if (!TryParseCircleSide(parts[1], ref cx2, ref cy2, ref cxy, ref cx, ref cy, ref c0, sign: -1.0))
                return false;

            // 圆方程代数特征：无交叉项 xy (cxy == 0), 且二次项系数 cx2 == cy2 > 0 (若同负则同乘 -1)
            if (Math.Abs(cxy) > 1e-5) return false;

            if (cx2 < 0 && cy2 < 0)
            {
                cx2 = -cx2;
                cy2 = -cy2;
                cx = -cx;
                cy = -cy;
                c0 = -c0;
            }

            if (cx2 <= 1e-5 || Math.Abs(cx2 - cy2) > 1e-5) return false;

            // 归一化二次项系数为 1
            double A = cx2;
            double D = cx / A;
            double E = cy / A;
            double F = c0 / A;

            // 标准圆方程: (x - x0)^2 + (y - y0)^2 = r^2
            // 展开式: x^2 + y^2 - 2x0*x - 2y0*y + (x0^2 + y0^2 - r^2) = 0
            // 对应: D = -2x0 => x0 = -D/2
            //       E = -2y0 => y0 = -E/2
            //       F = x0^2 + y0^2 - r^2 => r^2 = x0^2 + y0^2 - F
            double x0 = -D / 2.0;
            double y0 = -E / 2.0;
            double rSq = x0 * x0 + y0 * y0 - F;

            if (rSq <= 1e-5) return false; // 半径平方必须为正数（排除点圆与虚圆）

            centerX = Math.Round(x0, 4);
            centerY = Math.Round(y0, 4);
            rSquared = Math.Round(rSq, 4);
            if (centerX == 0.0) centerX = 0.0;
            if (centerY == 0.0) centerY = 0.0;
            return true;
        }

        private static bool TryParseCircleSide(string side, ref double cx2, ref double cy2, ref double cxy, ref double cx, ref double cy, ref double c0, double sign)
        {
            if (string.IsNullOrWhiteSpace(side)) return false;
            if (side == "0") return true;

            var terms = SplitCircleAlgebraicTerms(side);
            if (terms.Count == 0) return false;

            foreach (var term in terms)
            {
                if (string.IsNullOrWhiteSpace(term)) continue;

                double termSign = 1.0;
                string t = term.Trim();
                if (t.StartsWith("+"))
                {
                    t = t.Substring(1).Trim();
                }
                else if (t.StartsWith("-"))
                {
                    termSign = -1.0;
                    t = t.Substring(1).Trim();
                }

                // 1. ( ... )^2 项, 例如 (x-1)^2, (y+2)^2, (1-x)^2, 2*(x-1)^2, (x-1)^2/9, (y+2)^2/4
                var squareBracketMatch = System.Text.RegularExpressions.Regex.Match(t, @"^(?:([+-]?\d+(?:\.\d+)?)\*?)?\(([^)]+)\)\^2(?:\/([+-]?\d+(?:\.\d+)?))?$");
                if (squareBracketMatch.Success)
                {
                    double outerCoeff = 1.0;
                    if (!string.IsNullOrEmpty(squareBracketMatch.Groups[1].Value))
                    {
                        if (!double.TryParse(squareBracketMatch.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out outerCoeff))
                            return false;
                    }
                    if (!string.IsNullOrEmpty(squareBracketMatch.Groups[3].Value))
                    {
                        if (double.TryParse(squareBracketMatch.Groups[3].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double den) && Math.Abs(den) > 1e-9)
                        {
                            outerCoeff /= den;
                        }
                    }
                    outerCoeff *= termSign * sign;
                    string inner = squareBracketMatch.Groups[2].Value.Trim();

                    if (!TryParseCircleLinearInner(inner, out char varChar, out double aCoeff, out double bConst))
                        return false;

                    // (a*v + b)^2 = a^2 * v^2 + 2*a*b * v + b^2
                    if (varChar == 'x')
                    {
                        cx2 += outerCoeff * aCoeff * aCoeff;
                        cx += outerCoeff * 2.0 * aCoeff * bConst;
                        c0 += outerCoeff * bConst * bConst;
                    }
                    else if (varChar == 'y')
                    {
                        cy2 += outerCoeff * aCoeff * aCoeff;
                        cy += outerCoeff * 2.0 * aCoeff * bConst;
                        c0 += outerCoeff * bConst * bConst;
                    }
                    else
                    {
                        return false;
                    }
                    continue;
                }

                // 1.5 一次带括号项, 例如 4(x+2), -2(y-1), (x+2), 4*(x+2), (x-3)/2
                var linearBracketMatch = System.Text.RegularExpressions.Regex.Match(t, @"^(?:([+-]?\d+(?:\.\d+)?)\*?)?\(([^)]+)\)(?:\/([+-]?\d+(?:\.\d+)?))?$");
                if (linearBracketMatch.Success && !t.Contains("^"))
                {
                    double outerCoeff = 1.0;
                    if (!string.IsNullOrEmpty(linearBracketMatch.Groups[1].Value))
                    {
                        if (!double.TryParse(linearBracketMatch.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out outerCoeff))
                            return false;
                    }
                    if (!string.IsNullOrEmpty(linearBracketMatch.Groups[3].Value))
                    {
                        if (double.TryParse(linearBracketMatch.Groups[3].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double den) && Math.Abs(den) > 1e-9)
                        {
                            outerCoeff /= den;
                        }
                    }
                    outerCoeff *= termSign * sign;
                    string inner = linearBracketMatch.Groups[2].Value.Trim();

                    if (!TryParseCircleLinearInner(inner, out char varChar, out double aCoeff, out double bConst))
                        return false;

                    // outerCoeff * (a*v + b) = outerCoeff * a * v + outerCoeff * b
                    if (varChar == 'x')
                    {
                        cx += outerCoeff * aCoeff;
                        c0 += outerCoeff * bConst;
                    }
                    else if (varChar == 'y')
                    {
                        cy += outerCoeff * aCoeff;
                        c0 += outerCoeff * bConst;
                    }
                    else
                    {
                        return false;
                    }
                    continue;
                }

                // 2. 二次单项: k*x^2 或 k*y^2 或 x^2/9 或 y^2/4
                var quadMatch = System.Text.RegularExpressions.Regex.Match(t, @"^(?:([+-]?\d+(?:\.\d+)?(?:\/\d+)?)\*?)?([xy])\^2(?:\/([+-]?\d+(?:\.\d+)?))?$");
                if (quadMatch.Success)
                {
                    double coeff = 1.0;
                    string cStr = quadMatch.Groups[1].Value;
                    if (!string.IsNullOrEmpty(cStr))
                    {
                        if (!TryParseFractionOrDouble(cStr, out coeff)) return false;
                    }
                    if (!string.IsNullOrEmpty(quadMatch.Groups[3].Value))
                    {
                        if (double.TryParse(quadMatch.Groups[3].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double den) && Math.Abs(den) > 1e-9)
                        {
                            coeff /= den;
                        }
                    }
                    coeff *= termSign * sign;
                    char v = quadMatch.Groups[2].Value[0];
                    if (v == 'x') cx2 += coeff;
                    else if (v == 'y') cy2 += coeff;
                    continue;
                }

                // 3. 一次单项: k*x 或 k*y
                var linearMatch = System.Text.RegularExpressions.Regex.Match(t, @"^(?:([+-]?\d+(?:\.\d+)?(?:\/\d+)?)\*?)?([xy])$");
                if (linearMatch.Success)
                {
                    double coeff = 1.0;
                    string cStr = linearMatch.Groups[1].Value;
                    if (!string.IsNullOrEmpty(cStr))
                    {
                        if (!TryParseFractionOrDouble(cStr, out coeff)) return false;
                    }
                    coeff *= termSign * sign;
                    char v = linearMatch.Groups[2].Value[0];
                    if (v == 'x') cx += coeff;
                    else if (v == 'y') cy += coeff;
                    continue;
                }

                // 4. 常数项平方 (如 3^2, 4^2)
                var constSquareMatch = System.Text.RegularExpressions.Regex.Match(t, @"^([+-]?\d+(?:\.\d+)?)\^2$");
                if (constSquareMatch.Success)
                {
                    if (double.TryParse(constSquareMatch.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double baseVal))
                    {
                        c0 += baseVal * baseVal * termSign * sign;
                        continue;
                    }
                }

                // 5. 普通数值或分数常数 (如 9, 4, 16, 25/4)
                if (TryParseFractionOrDouble(t, out double constVal))
                {
                    c0 += constVal * termSign * sign;
                    continue;
                }

                return false;
            }

            return true;
        }

        private static bool TryParseCircleLinearInner(string inner, out char varChar, out double aCoeff, out double bConst)
        {
            varChar = ' '; aCoeff = 0; bConst = 0;
            if (string.IsNullOrWhiteSpace(inner)) return false;

            inner = inner.Replace(" ", "");
            var terms = SplitCircleAlgebraicTerms(inner);
            if (terms.Count == 0 || terms.Count > 2) return false;

            foreach (var term in terms)
            {
                double sign = 1.0;
                string t = term.Trim();
                if (t.StartsWith("+")) t = t.Substring(1).Trim();
                else if (t.StartsWith("-")) { sign = -1.0; t = t.Substring(1).Trim(); }

                if (t == "x" || t == "y")
                {
                    varChar = t[0];
                    aCoeff += 1.0 * sign;
                }
                else if (t.EndsWith("x") || t.EndsWith("y"))
                {
                    char v = t[t.Length - 1];
                    string numPart = t.Substring(0, t.Length - 1).Trim('*');
                    if (double.TryParse(numPart, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double numVal))
                    {
                        varChar = v;
                        aCoeff += numVal * sign;
                    }
                    else return false;
                }
                else if (TryParseFractionOrDouble(t, out double cVal))
                {
                    bConst += cVal * sign;
                }
                else return false;
            }

            return varChar == 'x' || varChar == 'y';
        }

        private static List<string> SplitCircleAlgebraicTerms(string s)
        {
            var terms = new List<string>();
            int depth = 0;
            int start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (depth == 0 && i > 0 && (c == '+' || c == '-'))
                {
                    char prev = s[i - 1];
                    if (prev != '+' && prev != '-' && prev != '*' && prev != '/' && prev != '^')
                    {
                        var term = s.Substring(start, i - start).Trim();
                        if (!string.IsNullOrEmpty(term)) terms.Add(term);
                        start = i;
                    }
                }
            }
            if (start < s.Length)
            {
                var term = s.Substring(start).Trim();
                if (!string.IsNullOrEmpty(term)) terms.Add(term);
            }
            return terms;
        }

        public static bool TryParseComplex(string s, out double real, out double imag)
        {
            real = 0; imag = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;

            s = s.Trim().Replace(" ", "").Replace("（", "(").Replace("）", ")");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"^[zZ]\s*=\s*", "");
            if (s.Contains('=') || s.Contains('[') || s.Contains(']') || s.Contains('{') || s.Contains('}'))
            {
                return false;
            }

            s = s.Replace("\\mathrm{i}", "i").Replace("\\text{i}", "i").Replace("\\mathbf{i}", "i").Replace("\\hat{i}", "i")
                 .Replace("\\mathrm{j}", "j").Replace("\\text{j}", "j").Replace("\\mathbf{j}", "j").Replace("\\hat{j}", "j");

            // 工程电工学与复数虚数单位 j <=> i 容错 (非向量环境下)
            if (!s.Contains('k') && !s.Contains("\\vec") && !s.Contains("\\mathbf") && !(s.Contains('i') && s.Contains('j')))
            {
                s = s.Replace("j", "i");
            }

            s = s.Replace("i*", "i").Replace("*i", "i");
            bool hasI = System.Text.RegularExpressions.Regex.IsMatch(s, @"(?<![a-zA-Z])i(?![a-zA-Z])");

            if (!hasI)
            {
                if (TryParseFractionOrDouble(s, out double rVal))
                {
                    real = rVal;
                    imag = 0;
                    return true;
                }
                return false;
            }

            var matches = System.Text.RegularExpressions.Regex.Matches(s, @"([+-]?)([^+-]+)");
            if (matches.Count == 0) return false;

            double sumReal = 0;
            double sumImag = 0;
            bool foundAny = false;

            foreach (System.Text.RegularExpressions.Match m in matches)
            {
                var signStr = m.Groups[1].Value;
                double sign = signStr == "-" ? -1.0 : 1.0;
                var term = m.Groups[2].Value.Trim();
                if (string.IsNullOrEmpty(term)) continue;

                if (term.Contains("i"))
                {
                    string rest = term.Replace("i", "").Trim('(', ')');
                    double coef;
                    if (string.IsNullOrEmpty(rest))
                    {
                        coef = 1.0;
                    }
                    else if (!TryParseFractionOrDouble(rest, out coef))
                    {
                        return false;
                    }
                    sumImag += sign * coef;
                    foundAny = true;
                }
                else
                {
                    string rest = term.Trim('(', ')');
                    if (!TryParseFractionOrDouble(rest, out double rPart))
                    {
                        return false;
                    }
                    sumReal += sign * rPart;
                    foundAny = true;
                }
            }

            if (!foundAny) return false;

            real = Math.Round(sumReal, 6);
            imag = Math.Round(sumImag, 6);
            if (real == 0.0) real = 0.0;
            if (imag == 0.0) imag = 0.0;
            return true;
        }

        public static bool CheckThermochemicalEquationMatch(string u, string c)
        {
            if (string.IsNullOrWhiteSpace(u) || string.IsNullOrWhiteSpace(c)) return false;

            // 快速前置过滤：热化学方程式必须包含焓变记号
            bool hasDeltaU = u.Contains("Delta", StringComparison.OrdinalIgnoreCase) || u.Contains("Δ") || u.Contains("delta", StringComparison.OrdinalIgnoreCase);
            bool hasDeltaC = c.Contains("Delta", StringComparison.OrdinalIgnoreCase) || c.Contains("Δ") || c.Contains("delta", StringComparison.OrdinalIgnoreCase);
            if (!hasDeltaU || !hasDeltaC) return false;

            static bool TryParseThermochemical(string input, out string reaction, out double deltaH, out string unit)
            {
                reaction = string.Empty;
                deltaH = 0;
                unit = string.Empty;
                if (string.IsNullOrWhiteSpace(input)) return false;

                // 匹配热化学焓变特征: \Delta H / ΔH / deltaH / \delta H / delta H
                // 允许标态上标如 ^\theta, ^\circ, ^o, ^0, 或下标如 \Delta_r H_m 等
                var pattern = @"(?i)(?:\\?(?:Delta|delta)|Δ)(?:_[a-zA-Z0-9]+)?\s*[hH](?:(?:\^|_)?(?:\\circ|\\theta|\theta|0|o|θ|[a-zA-Z0-9]+))?\s*=\s*([+-]?\s*\d+(?:\.\d+)?)\s*([a-zA-Z0-9·*^/\\{}\s+-]*)";
                var match = System.Text.RegularExpressions.Regex.Match(input, pattern);
                if (!match.Success) return false;

                string valStr = match.Groups[1].Value.Replace(" ", "");
                if (!double.TryParse(valStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out deltaH))
                {
                    return false;
                }

                unit = match.Groups[2].Value.Trim();

                // 提取反应方程式主体部分 (支持 ΔH 在末尾，或在开头通过逗号/分号隔开)
                if (match.Index > 0)
                {
                    reaction = input.Substring(0, match.Index).Trim().TrimEnd(';', '；', ',', '，');
                }
                else
                {
                    reaction = input.Substring(match.Index + match.Length).Trim().TrimStart(';', '；', ',', '，');
                }

                return !string.IsNullOrWhiteSpace(reaction);
            }

            if (!TryParseThermochemical(u, out var uRxn, out var uDeltaH, out var uUnit) ||
                !TryParseThermochemical(c, out var cRxn, out var cDeltaH, out var cUnit))
            {
                return false;
            }

            // 1. 检验反应方程式主体
            bool rxnMatch = CheckFillInBlankMatch(uRxn, cRxn);

            if (!rxnMatch) return false;

            // 2. 检验焓变单位与数值
            static string NormalizeDeltaHUnit(string rawUnit)
            {
                rawUnit = rawUnit.ToLowerInvariant().Replace(" ", "").Replace("~", "").Replace("$", "")
                    .Replace("\\text{", "").Replace("\\mathrm{", "").Replace("}", "")
                    .Replace("\\cdot", "").Replace("·", "").Replace("*", "");

                if (rawUnit.Contains("kj") && rawUnit.Contains("mol")) return "kj/mol";
                if (rawUnit.Contains("j") && rawUnit.Contains("mol")) return "j/mol";
                return rawUnit;
            }

            string normUUnit = NormalizeDeltaHUnit(uUnit);
            string normCUnit = NormalizeDeltaHUnit(cUnit);

            if (normUUnit == normCUnit || string.IsNullOrEmpty(normUUnit) || string.IsNullOrEmpty(normCUnit))
            {
                return AreNumbersClose(uDeltaH, cDeltaH);
            }
            else if (normUUnit == "j/mol" && normCUnit == "kj/mol")
            {
                return AreNumbersClose(uDeltaH, cDeltaH * 1000.0);
            }
            else if (normUUnit == "kj/mol" && normCUnit == "j/mol")
            {
                return AreNumbersClose(uDeltaH * 1000.0, cDeltaH);
            }

            return false;
        }

        public static bool CheckCoordinateEquationMatch(string u, string c)
        {
            if (string.IsNullOrWhiteSpace(u) || string.IsNullOrWhiteSpace(c)) return false;

            static string StripPrefix(string s)
            {
                s = s.Trim();
                s = System.Text.RegularExpressions.Regex.Replace(s, @"^(?:点\s*[a-zA-Z]?\s*|[a-zA-Z]\s*(?=\()|\\vec\{[a-zA-Z]\}\s*=\s*|[a-zA-Z]\s*=\s*(?=\()|\([xyzXYZ]\s*,\s*[xyzXYZ](?:\s*,\s*[xyzXYZ])?\)\s*=\s*)", "");
                if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^(?:点\s*)?[a-zA-Z]?\s*\("))
                {
                    int openParen = s.IndexOf('(');
                    if (openParen >= 0)
                    {
                        s = s.Substring(openParen).Trim();
                    }
                }
                return s.Trim();
            }

            u = StripPrefix(u);
            c = StripPrefix(c);

            // 排除含有方括号的区间表示或包含集合并集运算符的表达式
            if (u.Contains("[") || u.Contains("]") || c.Contains("[") || c.Contains("]")) return false;
            if (u.Contains("∪") || u.Contains("\\cup") || u.Contains("并") || c.Contains("∪") || c.Contains("\\cup") || c.Contains("并")) return false;

            // 零向量记号等价: \vec{0} <=> \mathbf{0} <=> 0 <=> (0,0) <=> (0,0,0) <=> 零向量
            bool uIsZero = u == "\\vec{0}" || u == "\\mathbf{0}" || u == "0" || u == "零向量" || u == "(0,0)" || u == "(0,0,0)" || u == "(0, 0)" || u == "(0, 0, 0)";
            bool cIsZero = c == "\\vec{0}" || c == "\\mathbf{0}" || c == "0" || c == "零向量" || c == "(0,0)" || c == "(0,0,0)" || c == "(0, 0)" || c == "(0, 0, 0)";
            if (uIsZero && cIsZero) return true;

            // 至少有一方必须是坐标元组形式 (a, b) 或 (a, b, c)
            bool uIsTuple = u.StartsWith("(") && u.EndsWith(")");
            bool cIsTuple = c.StartsWith("(") && c.EndsWith(")");
            if (!uIsTuple && !cIsTuple) return false;

            if (string.Equals(u, c, StringComparison.OrdinalIgnoreCase)) return true;

            // 1. 2D 坐标与基底向量或变量方程匹配
            bool TryMatch2D(string tupleStr, string otherStr)
            {
                var m = System.Text.RegularExpressions.Regex.Match(tupleStr, @"^\(\s*([^,()]+)\s*,\s*([^,()]+)\s*\)$");
                if (!m.Success) return false;
                string a = m.Groups[1].Value.Trim();
                string b = m.Groups[2].Value.Trim();

                var otherM = System.Text.RegularExpressions.Regex.Match(otherStr, @"^\(\s*([^,()]+)\s*,\s*([^,()]+)\s*\)$");
                if (otherM.Success)
                {
                    // 双方均为二维元组，严格保序比对各分量
                    string oA = otherM.Groups[1].Value.Trim();
                    string oB = otherM.Groups[2].Value.Trim();
                    if ((a == oA || CheckFillInBlankMatch(a, oA)) && (b == oB || CheckFillInBlankMatch(b, oB)))
                        return true;
                    if (TryParseFractionOrDouble(a, out double valA) && TryParseFractionOrDouble(b, out double valB) &&
                        TryParseFractionOrDouble(oA, out double valOA) && TryParseFractionOrDouble(oB, out double valOB))
                    {
                        if (AreNumbersClose(valA, valOA) && AreNumbersClose(valB, valOB)) return true;
                    }
                    return false;
                }

                if (CheckFillInBlankMatch($"x={a},y={b}", otherStr) || CheckFillInBlankMatch($"y={b},x={a}", otherStr))
                {
                    return true;
                }

                if (TryParseBasisVector(otherStr, out double oX, out double oY))
                {
                    if (TryParseFractionOrDouble(a, out double uA) && TryParseFractionOrDouble(b, out double uB))
                    {
                        if (AreNumbersClose(uA, oX) && AreNumbersClose(uB, oY)) return true;
                    }
                }

                return false;
            }

            // 2. 3D 空间坐标与三维基底向量或变量方程匹配
            bool TryMatch3D(string tupleStr, string otherStr)
            {
                var m = System.Text.RegularExpressions.Regex.Match(tupleStr, @"^\(\s*([^,()]+)\s*,\s*([^,()]+)\s*,\s*([^,()]+)\s*\)$");
                if (!m.Success) return false;
                string a = m.Groups[1].Value.Trim();
                string b = m.Groups[2].Value.Trim();
                string d = m.Groups[3].Value.Trim();

                var otherM = System.Text.RegularExpressions.Regex.Match(otherStr, @"^\(\s*([^,()]+)\s*,\s*([^,()]+)\s*,\s*([^,()]+)\s*\)$");
                if (otherM.Success)
                {
                    // 双方均为三维空间元组，严格保序比对各分量
                    string oA = otherM.Groups[1].Value.Trim();
                    string oB = otherM.Groups[2].Value.Trim();
                    string oD = otherM.Groups[3].Value.Trim();
                    if ((a == oA || CheckFillInBlankMatch(a, oA)) &&
                        (b == oB || CheckFillInBlankMatch(b, oB)) &&
                        (d == oD || CheckFillInBlankMatch(d, oD)))
                        return true;
                    if (TryParseFractionOrDouble(a, out double valA) && TryParseFractionOrDouble(b, out double valB) && TryParseFractionOrDouble(d, out double valD) &&
                        TryParseFractionOrDouble(oA, out double valOA) && TryParseFractionOrDouble(oB, out double valOB) && TryParseFractionOrDouble(oD, out double valOD))
                    {
                        if (AreNumbersClose(valA, valOA) && AreNumbersClose(valB, valOB) && AreNumbersClose(valD, valOD)) return true;
                    }
                    return false;
                }

                if (CheckFillInBlankMatch($"x={a},y={b},z={d}", otherStr))
                {
                    return true;
                }

                if (TryParseBasisVector3D(otherStr, out double oX, out double oY, out double oZ))
                {
                    if (TryParseFractionOrDouble(a, out double uA) &&
                        TryParseFractionOrDouble(b, out double uB) &&
                        TryParseFractionOrDouble(d, out double uD))
                    {
                        if (AreNumbersClose(uA, oX) && AreNumbersClose(uB, oY) && AreNumbersClose(uD, oZ)) return true;
                    }
                }

                return false;
            }

            if (TryMatch2D(u, c) || TryMatch2D(c, u)) return true;
            if (TryMatch3D(u, c) || TryMatch3D(c, u)) return true;

            return false;
        }

        public static bool TryParseBasisVector(string s, out double x, out double y)
        {
            if (TryParseBasisVectorGeneral(s, out x, out y, out double z) && Math.Abs(z) < 1e-9)
            {
                return true;
            }
            return false;
        }

        public static bool TryParseBasisVector3D(string s, out double x, out double y, out double z)
        {
            return TryParseBasisVectorGeneral(s, out x, out y, out z);
        }

        private static bool TryParseBasisVectorGeneral(string s, out double x, out double y, out double z)
        {
            x = 0; y = 0; z = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim();
            s = System.Text.RegularExpressions.Regex.Replace(s, @"^(?:\\vec\{[a-zA-Z]\}\s*=\s*|[a-zA-Z]\s*=\s*)", "").Trim();
            s = s.Replace("\\vec{i}", "i").Replace("\\vec{j}", "j").Replace("\\vec{k}", "k")
                 .Replace("\\mathbf{i}", "i").Replace("\\mathbf{j}", "j").Replace("\\mathbf{k}", "k")
                 .Replace("\\vec i", "i").Replace("\\vec j", "j").Replace("\\vec k", "k")
                 .Replace(" ", "");

            if (!s.Contains("i") && !s.Contains("j") && !s.Contains("k")) return false;

            s = s.Replace("i*", "i").Replace("*i", "i")
                 .Replace("j*", "j").Replace("*j", "j")
                 .Replace("k*", "k").Replace("*k", "k");

            var matches = System.Text.RegularExpressions.Regex.Matches(s, @"([+-]?)([^+-]+)");
            if (matches.Count == 0) return false;

            double sumX = 0, sumY = 0, sumZ = 0;
            bool foundAny = false;

            foreach (System.Text.RegularExpressions.Match m in matches)
            {
                var signStr = m.Groups[1].Value;
                double sign = signStr == "-" ? -1.0 : 1.0;
                var term = m.Groups[2].Value.Trim();
                if (string.IsNullOrEmpty(term)) continue;

                if (term.EndsWith("i"))
                {
                    string rest = term.Substring(0, term.Length - 1).Trim('(', ')');
                    double coef = 1.0;
                    if (string.IsNullOrEmpty(rest) || rest == "+") coef = 1.0;
                    else if (rest == "-") coef = -1.0;
                    else if (!TryParseFractionOrDouble(rest, out coef)) return false;
                    sumX += sign * coef;
                    foundAny = true;
                }
                else if (term.EndsWith("j"))
                {
                    string rest = term.Substring(0, term.Length - 1).Trim('(', ')');
                    double coef = 1.0;
                    if (string.IsNullOrEmpty(rest) || rest == "+") coef = 1.0;
                    else if (rest == "-") coef = -1.0;
                    else if (!TryParseFractionOrDouble(rest, out coef)) return false;
                    sumY += sign * coef;
                    foundAny = true;
                }
                else if (term.EndsWith("k"))
                {
                    string rest = term.Substring(0, term.Length - 1).Trim('(', ')');
                    double coef = 1.0;
                    if (string.IsNullOrEmpty(rest) || rest == "+") coef = 1.0;
                    else if (rest == "-") coef = -1.0;
                    else if (!TryParseFractionOrDouble(rest, out coef)) return false;
                    sumZ += sign * coef;
                    foundAny = true;
                }
                else
                {
                    return false;
                }
            }

            if (!foundAny) return false;
            x = Math.Round(sumX, 6);
            y = Math.Round(sumY, 6);
            z = Math.Round(sumZ, 6);
            return true;
        }

        public static string StripCommonUnits(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            s = s.Trim();
            var unitPattern = @"(?<=\d|\d\.\d+|\})\s*(\\mu m|\\mu s|\\mu a|\\mu c|\\mu f|\\mu v|\\mu h|\\mu t|\\mu mol|mu m|mu s|mu a|mu c|mu f|mu v|mu h|mu t|mu mol|mum|mus|mua|muc|muf|muv|muh|mut|mumol|μm|μs|μa|μc|μf|μv|μh|μt|μmol|um|us|ua|uc|uf|uv|uh|ut|umol|nm|pm|ns|ps|pf|nf|mt|mh|kj/mol|j/mol|kj\*mol\^\{-1\}|kj\*mol\^-1|kj·mol\^-1|kj·mol\^\{-1\}|j\*mol\^\{-1\}|j\*mol\^-1|j·mol\^-1|千焦/摩尔|千焦每摩尔|焦/摩尔|焦每摩尔|g/mol|g\*mol\^\{-1\}|g\*mol\^-1|g·mol\^-1|g·mol\^\{-1\}|l/mol|l\*mol\^\{-1\}|l\*mol\^-1|l·mol\^-1|l·mol\^\{-1\}|mol\^\{-1\}|mol\^-1|/mol|克/摩尔|克每摩尔|升/摩尔|升每摩尔|mol/l|mol·l\^\{-1\}|mol\*l\^\{-1\}|mol·l\^-1|mol\*l\^-1|mol·l\{-1\}|mol/L|摩尔/升|摩尔每升|g/ml|g/l|g/mL|克/毫升|克/升|克每升|克每毫升|m\*s\^\{-?[12]\}|m\*s\^-?[12]|m·s\^\{-?[12]\}|m·s\^-?[12]|m/s\^2|m/s²|m/s2|m/s|km/h|km\*h\^\{-1\}|km\*h\^-1|km/时|公里/小时|公里每小时|千米/小时|千米每小时|千米/时|mol|cm\^3|m\^3|dm\^3|mm\^3|cm³|m³|dm³|mm³|立方厘米|立方分米|立方毫米|立方米|cm\^2|m\^2|dm\^2|mm\^2|km\^2|cm²|m²|dm²|mm²|km²|平方厘米|平方分米|平方毫米|平方米|平方千米|平方公里|kg\*m/s\^2|n\*m|n·m|牛·米|牛\*米|牛顿·米|牛顿\*米|牛米|牛顿米|g/cm\^3|g/cm³|g/cm3|g·cm\^\{-?3\}|g·cm\^-?3|g\*cm\^\{-?3\}|g\*cm\^-?3|kg/m\^3|kg/m³|kg/m3|kg·m\^\{-?3\}|kg·m\^-?3|kg\*m\^\{-?3\}|kg\*m\^-?3|kw\*h|kw·h|kwh|j/\(kg\*℃\)|j/\(kg·℃\)|j/\(kg\*c\)|j/\(kg·c\)|j/\(kg\*k\)|j/\(kg·k\)|j/kg\*k|j/kg\*c|n/kg|n\*kg\^\{-1\}|n\*kg\^-1|n/m\^2|n/m²|n/m2|n\*m\^\{-?2\}|n\*m\^-?2|n·m\^\{-?2\}|n·m\^-?2|j/s|j\*s\^\{-?1\}|j\*s\^-?1|j·s\^\{-?1\}|j·s\^-?1|v/m|n/c|pa\*s|pa·s|pa|kpa|mpa|hpa|千帕|兆帕|百帕|atm|mmhg|hz|khz|mhz|ghz|kg|mg|cm|mm|dm|km|t|ml|v|kv|mv|a|ma|w|kw|mw|gw|千瓦|兆瓦|j|kj|mj|gj|千焦|兆焦|kn|n|c|ev|kev|mev|gev|wb|h|komega|momega|gomega|kohm|mohm|gohm|kω|mω|gω|ω|kΩ|mΩ|gΩ|Ω|千欧|兆欧|ohm|omega|bar|mbar|°c|deg|l|g|kb|mb|gb|tb|rad/s|rad|db|微米|纳米|皮米|微秒|纳秒|毫秒|微安|毫安|微法|纳法|皮法|微库|毫库|微伏|毫伏|毫特|微特|毫亨|微亨|bq|kbq|mbq|gbq|ci|mci|uci|μci|gy|kgy|mgy|sv|msv|usv|μsv|torr|psi|bit|bits|byte|bytes|贝克|居里|戈瑞|希沃特|雷姆|拉德|托|比特|牛顿?|焦耳?/\(千克[\*·]?(?:摄氏度|℃|度)\)|焦/\(千克[\*·]?(?:摄氏度|℃|度)\)|焦耳?/\(千克·摄氏度\)|焦/\(千克·摄氏度\)|焦/\(千克·度\)|焦/\(千克·℃\)|焦/\(千克\*℃\)|焦每千克摄氏度|焦耳?|瓦特?|帕斯卡?|帕·秒|帕\*秒|帕秒|帕|牛/千克|牛每千克|牛顿每千克|牛/平方米|牛每平方米|焦/秒|焦每秒|伏/米|伏每米|牛/库仑?|牛每库仑?|标准大气压|毫米汞柱|米/秒²|米/秒\^2|米每秒二次方|米每二次方秒|米每秒的平方|米/秒|米每秒|千瓦时|千瓦·时|千瓦\*时|度|摄氏度|℃|开尔文|k|厘米|毫米|分米|千米|米|克/立方厘米|克每立方厘米|千克/立方米|千克每立方米|克|千克|公斤|吨|升|毫升|摩尔|伏特?|伏|安培?|安|欧姆|欧|库仑?|库|特斯拉?|韦伯?|亨利?|电子伏特?|电子伏|字节|弧度|分贝|种|个|条|类|只|支|组|份|位|次|倍|对|双|根|颗|粒|株|块|幅|门|项|节|题|道|把|套)$";
            return System.Text.RegularExpressions.Regex.Replace(s, unitPattern, "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        }
    }
}
