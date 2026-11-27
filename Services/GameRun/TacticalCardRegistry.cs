using System;
using System.Collections.Generic;
using System.Linq;
using Northtropic.Models.GameRun;

namespace Northtropic.Services.GameRun
{
    public interface ITacticalCardRegistry
    {
        IReadOnlyList<TacticalCardDefinition> GetAll();
        TacticalCardDefinition? GetByCode(string? code);
        IReadOnlyList<string> GetDefaultUnlockedCodes();

        /// <summary>
        /// 从已解锁且本局未激活的协议卡中不重复随机抽取 count 张；候选不足 count 时返回全部候选。
        /// </summary>
        List<TacticalCardDefinition> RollDraftOptions(ISet<string> unlockedCodes, ISet<string> activeCodes, int count = 3);
    }

    public class TacticalCardRegistry : ITacticalCardRegistry
    {
        // 4 个考场能力流派 × 3 张 = 12 张战术协议卡
        private static readonly List<TacticalCardDefinition> Cards = new()
        {
            // ---- 风险博弈 ----
            new TacticalCardDefinition
            {
                Code = TacticalCodes.RiskSniper, Name = "高压狙击", Category = TacticalCardCategory.Risk, Rarity = TacticalCardRarity.Rare,
                Summary = "下题强制升至难度 4~5；答对伤害 ×2，并额外 +6 星尘。",
                ExamSkillTag = "敢啃压轴题", UnlockCostStarDust = 0, IsDefaultUnlocked = true, IconGlyph = "◎", AccentHex = "#f97316"
            },
            new TacticalCardDefinition
            {
                Code = TacticalCodes.RiskAllIn, Name = "孤注一掷", Category = TacticalCardCategory.Risk, Rarity = TacticalCardRarity.Epic,
                Summary = "押注剩余回合全对；达成后通关宝箱品质必升一档，任意答错则对赌失败。",
                ExamSkillTag = "零失误稳定性", UnlockCostStarDust = 50, IsDefaultUnlocked = false, IconGlyph = "✦", AccentHex = "#f59e0b"
            },
            new TacticalCardDefinition
            {
                Code = TacticalCodes.RiskGlass, Name = "玻璃大炮", Category = TacticalCardCategory.Risk, Rarity = TacticalCardRarity.Epic,
                Summary = "护盾上限降为 1 格，但全伤害 +60%，通关星尘产出 +80%。",
                ExamSkillTag = "极限精准度", UnlockCostStarDust = 80, IsDefaultUnlocked = false, IconGlyph = "◈", AccentHex = "#ef4444"
            },
            // ---- 考场节奏 ----
            new TacticalCardDefinition
            {
                Code = TacticalCodes.TimeCollapse, Name = "时间坍缩", Category = TacticalCardCategory.Tempo, Rarity = TacticalCardRarity.Common,
                Summary = "下题开启 60 秒倒计时；限时内答对则回复 1 格护盾。",
                ExamSkillTag = "限时解题速度", UnlockCostStarDust = 0, IsDefaultUnlocked = true, IconGlyph = "⌛", AccentHex = "#38bdf8"
            },
            new TacticalCardDefinition
            {
                Code = TacticalCodes.TimeBlitz, Name = "节奏大师", Category = TacticalCardCategory.Tempo, Rarity = TacticalCardRarity.Rare,
                Summary = "连续 2 题用时 ≤ 35 秒且答对，超频能量直接充满，下题触发暴击。",
                ExamSkillTag = "保持心流节奏", UnlockCostStarDust = 0, IsDefaultUnlocked = true, IconGlyph = "≋", AccentHex = "#22d3ee"
            },
            new TacticalCardDefinition
            {
                Code = TacticalCodes.TimeCalm, Name = "审题冷却", Category = TacticalCardCategory.Tempo, Rarity = TacticalCardRarity.Common,
                Summary = "下题强制审题 8 秒后方可提交；答对额外 +15 算力点。",
                ExamSkillTag = "抑制急躁审题", UnlockCostStarDust = 0, IsDefaultUnlocked = true, IconGlyph = "◔", AccentHex = "#60a5fa"
            },
            // ---- AI 支援 ----
            new TacticalCardDefinition
            {
                Code = TacticalCodes.AiSocrates, Name = "苏格拉底链路", Category = TacticalCardCategory.AiSupport, Rarity = TacticalCardRarity.Common,
                Summary = "本局获得 1 次 AI 分步切入点提示（不给答案），使用不扣护盾。",
                ExamSkillTag = "思路破冰", UnlockCostStarDust = 0, IsDefaultUnlocked = true, IconGlyph = "☍", AccentHex = "#a78bfa"
            },
            new TacticalCardDefinition
            {
                Code = TacticalCodes.AiRadar, Name = "50/50 干扰排除", Category = TacticalCardCategory.AiSupport, Rarity = TacticalCardRarity.Common,
                Summary = "选择题自动屏蔽 2 个干扰项；填空题提示答案结构。",
                ExamSkillTag = "排除法实战", UnlockCostStarDust = 0, IsDefaultUnlocked = true, IconGlyph = "⊘", AccentHex = "#c084fc"
            },
            new TacticalCardDefinition
            {
                Code = TacticalCodes.AiDiagnose, Name = "弱点穿透", Category = TacticalCardCategory.AiSupport, Rarity = TacticalCardRarity.Rare,
                Summary = "优先抽取本学科历史未净化错题作为下题；答对额外 +8 星尘。",
                ExamSkillTag = "针对性清错", UnlockCostStarDust = 40, IsDefaultUnlocked = false, IconGlyph = "⌖", AccentHex = "#8b5cf6"
            },
            // ---- 容错续航 ----
            new TacticalCardDefinition
            {
                Code = TacticalCodes.DefAegis, Name = "稳态偏导盾", Category = TacticalCardCategory.Defense, Rarity = TacticalCardRarity.Common,
                Summary = "抵挡下一次答错伤害，并保留当前连击。",
                ExamSkillTag = "保底容错", UnlockCostStarDust = 0, IsDefaultUnlocked = true, IconGlyph = "⛨", AccentHex = "#34d399"
            },
            new TacticalCardDefinition
            {
                Code = TacticalCodes.DefRepair, Name = "纳米修复", Category = TacticalCardCategory.Defense, Rarity = TacticalCardRarity.Rare,
                Summary = "若已损失护盾，连续答对 2 题自动回复 1 格护盾。",
                ExamSkillTag = "失误后稳心态", UnlockCostStarDust = 0, IsDefaultUnlocked = true, IconGlyph = "✚", AccentHex = "#10b981"
            },
            new TacticalCardDefinition
            {
                Code = TacticalCodes.DefSecond, Name = "复盘再战", Category = TacticalCardCategory.Defense, Rarity = TacticalCardRarity.Epic,
                Summary = "答错时不立即判负，给 1 次“看 AI 线索后重答”的机会。",
                ExamSkillTag = "错题即时内化", UnlockCostStarDust = 60, IsDefaultUnlocked = false, IconGlyph = "↺", AccentHex = "#14b8a6"
            }
        };

        public IReadOnlyList<TacticalCardDefinition> GetAll() => Cards;

        public TacticalCardDefinition? GetByCode(string? code)
            => string.IsNullOrWhiteSpace(code) ? null : Cards.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));

        public IReadOnlyList<string> GetDefaultUnlockedCodes()
            => Cards.Where(c => c.IsDefaultUnlocked).Select(c => c.Code).ToList();

        public List<TacticalCardDefinition> RollDraftOptions(ISet<string> unlockedCodes, ISet<string> activeCodes, int count = 3)
        {
            var candidates = Cards
                .Where(c => unlockedCodes.Contains(c.Code) && !activeCodes.Contains(c.Code))
                .ToList();

            // Fisher-Yates 洗牌
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = Random.Shared.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }
            return candidates.Take(Math.Max(0, count)).ToList();
        }
    }

    public static class TacticalCodes
    {
        public const string RiskSniper = "RISK_SNIPER";
        public const string RiskAllIn = "RISK_ALLIN";
        public const string RiskGlass = "RISK_GLASS";
        public const string TimeCollapse = "TIME_COLLAPSE";
        public const string TimeBlitz = "TIME_BLITZ";
        public const string TimeCalm = "TIME_CALM";
        public const string AiSocrates = "AI_SOCRATES";
        public const string AiRadar = "AI_RADAR";
        public const string AiDiagnose = "AI_DIAGNOSE";
        public const string DefAegis = "DEF_AEGIS";
        public const string DefRepair = "DEF_REPAIR";
        public const string DefSecond = "DEF_SECOND";
    }
}
