using System;
using System.ComponentModel.DataAnnotations;

namespace Northtropic.Models.GameRun
{
    public enum GameRunMode
    {
        BossRun = 0,    // 专题 Boss 突围
        RiftPurge = 1,  // 错题裂隙清剿
        Blitz = 2       // 60s 极速闪电战 (M2.2)
    }

    public enum GameRunStatus
    {
        InitialDraft = 0,  // 开局战术协议三选一
        InProgress = 1,    // 对局进行中
        MidRunDraft = 2,   // 局中战术协议三选一
        Victory = 3,       // 通关
        Defeat = 4,        // 护盾归零
        Abandoned = 5      // 主动放弃 / 被新对局替换
    }

    public enum VaultTier
    {
        None = 0,
        Common = 1,  // 标准加密箱
        Rare = 2,    // 高密数据箱
        Epic = 3     // 极境奇点箱
    }

    /// <summary>
    /// Boss 突围 / 裂隙清剿 / 闪电战 对局的持久化状态机快照 (每题结算即落库，支持断点续战)。
    /// </summary>
    public class GameRunSession
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid UserId { get; set; }

        public GameRunMode Mode { get; set; } = GameRunMode.BossRun;

        [MaxLength(50)]
        public string Subject { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Category { get; set; } = string.Empty;

        [MaxLength(64)]
        public string BossCode { get; set; } = string.Empty;

        [MaxLength(100)]
        public string BossName { get; set; } = string.Empty;

        [MaxLength(200)]
        public string BossImagePath { get; set; } = string.Empty;

        public GameRunStatus Status { get; set; } = GameRunStatus.InitialDraft;

        // 玩家状态
        public int PlayerHp { get; set; } = 3;
        public int PlayerMaxHp { get; set; } = 3;
        public int OverclockCharge { get; set; } = 0;
        public int CurrentCombo { get; set; } = 0;
        public int MaxCombo { get; set; } = 0;

        // Boss 状态
        public int BossHp { get; set; } = 100;
        public int BossMaxHp { get; set; } = 100;

        // 回合进度: CurrentTurn = 已结算回合数 (0-based 当前题索引)
        public int CurrentTurn { get; set; } = 0;
        public int TotalTurns { get; set; } = 5;
        public int CorrectCount { get; set; } = 0;
        public int AnsweredCount { get; set; } = 0;

        // JSON 序列化的结构化状态
        public string QuestionIdsJson { get; set; } = "[]";
        public string ActiveProtocolCodesJson { get; set; } = "[]";
        public string PendingDraftOptionsJson { get; set; } = "[]";
        public string StepElapsedSecondsJson { get; set; } = "[]";

        // 战术协议即时 Buff 状态
        public bool AllInBetActive { get; set; } = false;
        public bool AllInBetFailed { get; set; } = false;
        public bool NextTurnSnipeActive { get; set; } = false;
        public int NextTurnTimeLimitSeconds { get; set; } = 0;
        public int NextTurnCalmSeconds { get; set; } = 0;
        public int AegisShieldCharges { get; set; } = 0;
        public int SocratesCharges { get; set; } = 0;
        public int RadarCharges { get; set; } = 0;
        public int SecondChanceCharges { get; set; } = 0;
        public int NanoRepairStreak { get; set; } = 0;
        public int FastStreakCount { get; set; } = 0;

        // 结算
        public int EarnedCredits { get; set; } = 0;
        public int EarnedStarDust { get; set; } = 0;
        public VaultTier VaultTier { get; set; } = VaultTier.None;
        public bool VaultClaimed { get; set; } = false;

        public DateTime StartedAt { get; set; } = DateTime.Now;
        public DateTime? CompletedAt { get; set; }
    }
}
