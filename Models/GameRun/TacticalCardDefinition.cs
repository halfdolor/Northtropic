using System;

namespace Northtropic.Models.GameRun
{
    public enum TacticalCardCategory
    {
        Risk = 0,       // 风险博弈
        Tempo = 1,      // 考场节奏
        AiSupport = 2,  // AI 支援
        Defense = 3     // 容错续航
    }

    public enum TacticalCardRarity
    {
        Common = 0,
        Rare = 1,
        Epic = 2
    }

    /// <summary>
    /// 战术协议卡元数据 (内存注册表模型，不落库；解锁状态落库于 UserUnlockItem)。
    /// </summary>
    public class TacticalCardDefinition
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public TacticalCardCategory Category { get; set; }
        public TacticalCardRarity Rarity { get; set; }
        public string Summary { get; set; } = string.Empty;
        public string ExamSkillTag { get; set; } = string.Empty;
        public int UnlockCostStarDust { get; set; }
        public bool IsDefaultUnlocked { get; set; }
        public string IconGlyph { get; set; } = "◎";
        public string AccentHex { get; set; } = "#38bdf8";

        public string CategoryName => Category switch
        {
            TacticalCardCategory.Risk => "风险博弈",
            TacticalCardCategory.Tempo => "考场节奏",
            TacticalCardCategory.AiSupport => "AI 支援",
            TacticalCardCategory.Defense => "容错续航",
            _ => "未知"
        };

        public string RarityName => Rarity switch
        {
            TacticalCardRarity.Common => "常规",
            TacticalCardRarity.Rare => "精良",
            TacticalCardRarity.Epic => "史诗",
            _ => "常规"
        };
    }
}
