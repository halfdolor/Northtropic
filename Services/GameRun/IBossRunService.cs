using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Northtropic.Models;
using Northtropic.Models.GameRun;

namespace Northtropic.Services.GameRun
{
    /// <summary>对局中下发给前端的题目视图 (严禁包含 CorrectAnswer / StandardAnalysis)。</summary>
    public class QuestionViewDto
    {
        public Guid Id { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Stem { get; set; } = string.Empty;
        public QuestionType Type { get; set; }
        public string TypeName { get; set; } = string.Empty;
        public List<string> Options { get; set; } = new();
        public int Difficulty { get; set; }
    }

    public class BossMissionPreviewDto
    {
        public string Subject { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public GameRunMode Mode { get; set; } = GameRunMode.BossRun;
        public string BossCode { get; set; } = string.Empty;
        public string BossName { get; set; } = string.Empty;
        public string BossImagePath { get; set; } = string.Empty;
        public int QuestionCount { get; set; }
        public int PoolSize { get; set; }
        public int UnmasteredErrors { get; set; }
        public int EstimatedMinutes { get; set; }
        public int StarDustBonusPercent { get; set; }
        public bool IsRiftPurge => Mode == GameRunMode.RiftPurge;
    }

    public class BossRunStateDto
    {
        public Guid RunId { get; set; }
        public GameRunMode Mode { get; set; }
        public GameRunStatus Status { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string BossName { get; set; } = string.Empty;
        public string BossImagePath { get; set; } = string.Empty;

        public int PlayerHp { get; set; }
        public int PlayerMaxHp { get; set; }
        public int OverclockCharge { get; set; }
        public int CurrentCombo { get; set; }
        public int MaxCombo { get; set; }
        public int BossHp { get; set; }
        public int BossMaxHp { get; set; }
        public int CurrentTurn { get; set; }
        public int TotalTurns { get; set; }
        public int CorrectCount { get; set; }

        public QuestionViewDto? CurrentQuestion { get; set; }
        public List<TacticalCardDefinition> ActiveCards { get; set; } = new();
        public List<TacticalCardDefinition> DraftOptions { get; set; } = new();

        public int NextTurnTimeLimitSeconds { get; set; }
        public int NextTurnCalmSeconds { get; set; }
        public bool NextTurnSnipeActive { get; set; }
        public bool AllInBetActive { get; set; }
        public int SocratesCharges { get; set; }
        public int RadarCharges { get; set; }
        public int SecondChanceCharges { get; set; }
        public int AegisShieldCharges { get; set; }

        public int EarnedCredits { get; set; }
        public int EarnedStarDust { get; set; }
        public VaultTier VaultTier { get; set; }
        public bool VaultClaimed { get; set; }
        public string Grade { get; set; } = string.Empty;

        /// <summary>领航员当前情绪立绘 (vega_idle / vega_hint / vega_combo / vega_victory)。</summary>
        public string NavigatorMood { get; set; } = "idle";
        public string NavigatorImagePath { get; set; } = string.Empty;
    }

    public class BossTurnResolutionDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public bool IsCorrect { get; set; }
        public bool SecondChanceAvailable { get; set; }
        public int Damage { get; set; }
        public bool OverclockCrit { get; set; }
        public bool ShieldBlocked { get; set; }
        public bool ShieldLost { get; set; }
        public bool ShieldRepaired { get; set; }
        public int TurnStarDust { get; set; }
        public int TurnCredits { get; set; }
        public string StandardAnswer { get; set; } = string.Empty;
        public string Analysis { get; set; } = string.Empty;
        public BossRunStateDto? State { get; set; }
    }

    public class BossSupportResultDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string SupportType { get; set; } = string.Empty;
        public string HintText { get; set; } = string.Empty;
        public List<int> DisabledOptionIndexes { get; set; } = new();
        public BossRunStateDto? State { get; set; }
    }

    public class VaultClaimResultDto
    {
        public bool Success { get; set; }
        public bool AlreadyClaimed { get; set; }
        public string Message { get; set; } = string.Empty;
        public VaultTier Tier { get; set; }
        public int Credits { get; set; }
        public int StarDust { get; set; }
        public int Exp { get; set; }
        public bool LeveledUp { get; set; }
        public int NewLevel { get; set; }
    }

    public class ProtocolCodexEntryDto
    {
        public TacticalCardDefinition Card { get; set; } = new();
        public bool Unlocked { get; set; }
    }

    public class ObservatoryDashboardDto
    {
        public Guid UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public int Level { get; set; }
        public int Credits { get; set; }
        public int StarDust { get; set; }
        public int Streak { get; set; }
        public int UnmasteredErrors { get; set; }
        public BossRunStateDto? ActiveRun { get; set; }
        public BossMissionPreviewDto? RecommendedMission { get; set; }
        public string NavigatorLine { get; set; } = string.Empty;
        public string NavigatorImagePath { get; set; } = "/assets/ip/navigators/vega_idle.jpg";
    }

    public interface IBossRunService
    {
        Task<ObservatoryDashboardDto> GetObservatoryDashboardAsync(Guid userId);
        Task<List<BossMissionPreviewDto>> GetBossCatalogAsync(Guid userId, string? subjectFilter = null);
        Task<(bool Success, string Message, BossRunStateDto? State)> StartBossRunAsync(Guid userId, string subject, string category, GameRunMode mode = GameRunMode.BossRun, int totalTurns = 5);
        Task<BossRunStateDto?> GetRunStateAsync(Guid runId, Guid userId);
        Task<BossRunStateDto?> GetActiveRunAsync(Guid userId);
        Task<(bool Success, string Message, BossRunStateDto? State)> SelectTacticalCardAsync(Guid runId, Guid userId, string cardCode);
        Task<BossSupportResultDto> UseAiSupportAsync(Guid runId, Guid userId, string supportType);
        Task<BossTurnResolutionDto> SubmitTurnAnswerAsync(Guid runId, Guid userId, string userAnswer, int elapsedSeconds, bool isSecondChanceRetry = false);
        Task<VaultClaimResultDto> ClaimVictoryVaultAsync(Guid runId, Guid userId);
        Task<bool> AbandonRunAsync(Guid runId, Guid userId);
        Task<(bool Success, string Message)> UnlockProtocolAsync(Guid userId, string cardCode);
        Task<HashSet<string>> GetUnlockedProtocolCodesAsync(Guid userId);
        Task<List<ProtocolCodexEntryDto>> GetProtocolCodexAsync(Guid userId);
    }
}
