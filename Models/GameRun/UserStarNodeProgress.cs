using System;
using System.ComponentModel.DataAnnotations;

namespace Northtropic.Models.GameRun
{
    /// <summary>
    /// 用户在知识星图上每个节点的通关/精通进度快照 (UserId + Subject + Category 唯一)。
    /// </summary>
    public class UserStarNodeProgress
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid UserId { get; set; }

        [MaxLength(50)]
        public string Subject { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Category { get; set; } = string.Empty;

        public int BossClearsCount { get; set; } = 0;

        // 无伤且平均难度 >= 4 的通关次数 (黄金精通判定依据)
        public int FlawlessHighDiffClears { get; set; } = 0;

        public int BestRunTotalSeconds { get; set; } = 0;

        // 最佳影子 (Ghost) 逐题用时 JSON，如 [28,45,33,51,39]
        public string BestGhostStepsJson { get; set; } = "[]";

        public bool FirstGoldenClaimed { get; set; } = false;

        public DateTime? LastClearedAt { get; set; }
    }
}
