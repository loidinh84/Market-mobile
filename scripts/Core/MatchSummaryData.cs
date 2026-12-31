using System.Collections.Generic;

namespace MarketMobile.Core;

public sealed class MatchSummaryPlayerRow
{
	public string PlayerId { get; set; } = string.Empty;
	public string DisplayName { get; set; } = "Thương lái";
	public int Level { get; set; } = 1;
	public int AvatarStyleIndex { get; set; } = 0;
	public int Team { get; set; } = 1;
	public int UnitsDeployed { get; set; } = 0;
	public int Kills { get; set; } = 0;
	public int Damage { get; set; } = 0;
	public int MarketLevel { get; set; } = 1;
	public int RankPointsDelta { get; set; } = 0;
	public bool IsSelf { get; set; } = false;
	public bool IsAllyTeam { get; set; } = false;
	public bool IsMvp { get; set; } = false;
	public bool IsSvp { get; set; } = false;
}

public sealed class MatchSummaryData
{
	public string MatchId { get; set; } = string.Empty;
	public bool Victory { get; set; } = true;
	public bool IsDraw { get; set; } = false;
	public bool IsRanked { get; set; } = false;
	public bool IsOnlinePvp { get; set; } = false;
	public bool HasDetailedStats { get; set; } = true;
	public string TeamModeLabel { get; set; } = "1v1";
	public string MapName { get; set; } = string.Empty;
	public string PlayTypeLabel { get; set; } = string.Empty;
	public string StartedAtText { get; set; } = string.Empty;
	public int AllyBaseHpPercent { get; set; } = 0;
	public int EnemyBaseHpPercent { get; set; } = 0;
	public int DurationSeconds { get; set; } = 180;

	public MatchSummaryPlayerRow SelfRow { get; set; } = new();
	public MatchSummaryPlayerRow OpponentRow { get; set; } = new();
	public List<MatchSummaryPlayerRow> AllyRows { get; set; } = new();
	public List<MatchSummaryPlayerRow> EnemyRows { get; set; } = new();

	public int CoinsDelta { get; set; } = 0;
	public int RauDelta { get; set; } = 0;
	public int ExpDelta { get; set; } = 0;
	public int RpDelta { get; set; } = 0;
	public int GachaTicketsDelta { get; set; } = 0;
	public string BonusItemId { get; set; } = string.Empty;
	public int BonusItemAmount { get; set; } = 0;
	public int UnlockedCharacterId { get; set; } = -1;
	public bool FirstWinHeroApplied { get; set; } = false;
	public bool FirstWinOfDayApplied { get; set; } = false;
	public bool MilestoneTicketApplied { get; set; } = false;
	public string BonusReasonLabel { get; set; } = string.Empty;
	public bool PartyBonusApplied { get; set; } = false;
	public int PartyBonusCoins { get; set; } = 0;
	public int PartyBonusExp { get; set; } = 0;

	public int RankTierAfter { get; set; } = 0;
	public int RankPointsAfter { get; set; } = 0;
	public int LevelAfter { get; set; } = 1;
	public int ExpAfter { get; set; } = 0;
	public int ExpToNextLevel { get; set; } = 2000;
}
