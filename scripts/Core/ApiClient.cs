using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

namespace MarketMobile.Core;

public sealed class ApiResult<T>
{
	public bool Success { get; init; }
	public int StatusCode { get; init; }
	public string Message { get; init; } = string.Empty;
	public T Data { get; init; }
	public bool IsNetworkError { get; init; }
}

public sealed class AuthUserDto
{
	public string Id { get; set; }
	public string Username { get; set; }
	public string Email { get; set; }
	public bool? HasPassword { get; set; }
	public bool? HasGoogleLinked { get; set; }
	public string Status { get; set; }
	public string MatchmakingPenaltyUntil { get; set; }
}

public sealed class PlayerProfileDto
{
	public string Id { get; set; }
	public string PlayerCode { get; set; }
	public string DisplayName { get; set; }
	public int AvatarStyleIndex { get; set; }
	public int AvatarFrameIndex { get; set; }
	public int Level { get; set; }
	public int Exp { get; set; }
	public int ExpToNextLevel { get; set; }
	public long Coins { get; set; }
	public long Rau { get; set; }
	public int GachaTickets { get; set; }
	public int RankTier { get; set; }
	public int RankPoints { get; set; }
	public int HighestRankTier { get; set; }
	public int TotalMatches { get; set; }
	public int TotalWins { get; set; }
	public int SelectedCharacterId { get; set; }
	public string EquippedSkinId { get; set; }
}

public sealed class AuthResponseDataDto
{
	public string AccessToken { get; set; }
	public string RefreshToken { get; set; }
	public bool IsNewUser { get; set; }
	public AuthUserDto User { get; set; }
	public PlayerProfileDto Player { get; set; }
}

public sealed class GoogleOAuthStartResultDto
{
	public string AuthUrl { get; set; }
	public string PollToken { get; set; }
	public int ExpiresInSeconds { get; set; } = 300;
}

public sealed class GoogleOAuthPollResultDto
{
	public string Status { get; set; }
	public string Message { get; set; }
	public AuthResponseDataDto Data { get; set; }
}

public sealed class DeleteAccountResultDto
{
	public bool Deleted { get; set; }
}

public sealed class DeviceTokenRegistrationDto
{
	public bool Registered { get; set; }
	public string Platform { get; set; }
	public bool PushEnabled { get; set; }
	public bool FcmConfigured { get; set; }
}

public sealed class DeviceTokenRemovalDto
{
	public bool Removed { get; set; }
	public int Count { get; set; }
}

public sealed class NotificationSettingsResultDto
{
	public bool PushEnabled { get; set; }
	public int UpdatedDevices { get; set; }
}

public sealed class PlayerCharacterStateDto
{
	public int CharacterId { get; set; }
	public int DamageLevel { get; set; }
	public int HealthLevel { get; set; }
	public int DefenseLevel { get; set; }
	public string UnlockedAt { get; set; }
}

public sealed class PlayerInventoryItemDto
{
	public string ItemId { get; set; }
	public int Quantity { get; set; }
	public string LastReceivedAt { get; set; }
}

public sealed class MatchPreferencesDto
{
	public string PlayType { get; set; }
	public string TeamMode { get; set; }
	public string MapId { get; set; }
	public string BotDifficulty { get; set; }
	public Dictionary<string, JsonElement> CustomConfig { get; set; }
}

public sealed class SeasonRewardClaimDto
{
	public int SeasonId { get; set; }
	public int Tier { get; set; }
}

public sealed class DailyLoginStateDto
{
	public int ClaimedDays { get; set; }
	public int TotalDays { get; set; } = 14;
	public bool CanClaimToday { get; set; }
	public int NextDay { get; set; } = 1;
	public string LastClaimDate { get; set; }
}

public sealed class DailyLoginBalanceDto
{
	public long Coins { get; set; }
	public long Rau { get; set; }
	public int GachaTickets { get; set; }
}

public sealed class DailyLoginGrantedItemDto
{
	public string ItemId { get; set; }
	public int Amount { get; set; }
	public int QuantityAfter { get; set; }
}

public sealed class ClaimDailyLoginResultDto
{
	public int Day { get; set; }
	public DailyLoginBalanceDto Balance { get; set; }
	public List<DailyLoginGrantedItemDto> GrantedItems { get; set; } = new();
	public DailyLoginStateDto DailyLogin { get; set; }
}

public sealed class InitialNameResultDto
{
	public string DisplayName { get; set; }
}

public sealed class PrivacySettingsDto
{
	public bool PublicProfile { get; set; } = true;
	public bool ShowMatchHistory { get; set; } = true;
	public bool ShowRankStats { get; set; } = true;
	public bool ShowCharacters { get; set; } = true;
	public bool AllowFriendRequests { get; set; } = true;
}

public sealed class UpdatePrivacySettingsResultDto
{
	public PrivacySettingsDto PrivacySettings { get; set; }
}

public sealed class PublicProfilePrivacyStateDto
{
	public bool IsProfileHidden { get; set; }
	public bool IsRankHidden { get; set; }
	public bool IsCharactersHidden { get; set; }
	public bool IsHistoryHidden { get; set; }
	public bool AllowFriendRequests { get; set; } = true;
}

public sealed class PublicProfileRankDto
{
	public int RankTier { get; set; }
	public int RankPoints { get; set; }
	public int HighestRankTier { get; set; }
	public int TotalMatches { get; set; }
	public int TotalWins { get; set; }
	public int WinRate { get; set; }
}

public sealed class PublicProfileCharacterDto
{
	public int CharacterId { get; set; }
	public int DamageLevel { get; set; }
	public int HealthLevel { get; set; }
	public int DefenseLevel { get; set; }
}

public sealed class PublicProfileRecentMatchDto
{
	public string MatchId { get; set; }
	public string PlayType { get; set; }
	public string TeamMode { get; set; }
	public string MapId { get; set; }
	public string MapName { get; set; }
	public string Result { get; set; }
	public int RpDelta { get; set; }
	public int? DurationSeconds { get; set; }
	public string OpponentName { get; set; }
	public string StartedAt { get; set; }
}

public sealed class PublicProfileDataDto
{
	public string Id { get; set; }
	public string PlayerCode { get; set; }
	public string DisplayName { get; set; }
	public int AvatarStyleIndex { get; set; }
	public int AvatarFrameIndex { get; set; }
	public int Level { get; set; }
	public bool IsOnline { get; set; }
	public bool IsInMatch { get; set; }
	public bool IsSelf { get; set; }
	public string Relationship { get; set; } = "none";
	public int AffinityPoints { get; set; } = 0;
	public int AffinityLevel { get; set; } = 0;
	public PublicProfilePrivacyStateDto Privacy { get; set; } = new();
	public PublicProfileRankDto Rank { get; set; }
	public int? SelectedCharacterId { get; set; }
	public List<PublicProfileCharacterDto> Characters { get; set; } = new();
	public List<PublicProfileRecentMatchDto> RecentMatches { get; set; } = new();
}

public sealed class FullProfileDataDto
{
	public AuthUserDto User { get; set; }
	public PlayerProfileDto Profile { get; set; }
	public List<PlayerCharacterStateDto> Characters { get; set; } = new();
	public List<string> UnlockedSkinIds { get; set; } = new();
	public List<PlayerInventoryItemDto> Inventory { get; set; } = new();
	public MatchPreferencesDto MatchPreferences { get; set; }
	public List<string> OneTimeClaims { get; set; } = new();
	public int UnlockedCharSlots { get; set; } = 3;
	public int UnlockedItemSlots { get; set; } = 3;
	public bool NeedsInitialNameSetup { get; set; }
	public DailyLoginStateDto DailyLogin { get; set; }
	public List<SeasonRewardClaimDto> SeasonRewardClaims { get; set; } = new();
	public PrivacySettingsDto PrivacySettings { get; set; }
}

public sealed class RenameResultDto
{
	public string DisplayName { get; set; }
	public int RemainingRenameCards { get; set; }
}

public sealed class SelectCharacterResultDto
{
	public int SelectedCharacterId { get; set; }
}

public sealed class EquipSkinResultDto
{
	public string EquippedSkinId { get; set; }
}

public sealed class BalanceDto
{
	public long Coins { get; set; }
	public long Rau { get; set; }
	public int? GachaTickets { get; set; }
}

public sealed class BuyCharacterResultDto
{
	public bool AlreadyProcessed { get; set; }
	public int CharacterId { get; set; }
	public string UnlockedAt { get; set; }
	public string TransactionId { get; set; }
	public BalanceDto Balance { get; set; }
	public long? BalanceAfter { get; set; }
}

public sealed class BuySkinResultDto
{
	public bool AlreadyProcessed { get; set; }
	public string SkinId { get; set; }
	public string AcquiredAt { get; set; }
	public string TransactionId { get; set; }
	public BalanceDto Balance { get; set; }
	public long? BalanceAfter { get; set; }
}

public sealed class BuyItemResultDto
{
	public bool AlreadyProcessed { get; set; }
	public string ItemId { get; set; }
	public int QuantityAdded { get; set; }
	public int NewQuantity { get; set; }
	public int TotalCost { get; set; }
	public string Currency { get; set; }
	public string TransactionId { get; set; }
	public BalanceDto Balance { get; set; }
	public long? BalanceAfter { get; set; }
}

public sealed class CharacterLevelsDto
{
	public int DamageLevel { get; set; }
	public int HealthLevel { get; set; }
	public int DefenseLevel { get; set; }
}

public sealed class CharacterStatsDto
{
	public int Damage { get; set; }
	public int Health { get; set; }
	public int Defense { get; set; }
}

public sealed class UpgradeCharacterResultDto
{
	public bool AlreadyProcessed { get; set; }
	public int CharacterId { get; set; }
	public CharacterLevelsDto Levels { get; set; }
	public CharacterStatsDto Stats { get; set; }
	public int TotalCost { get; set; }
	public string TransactionId { get; set; }
	public BalanceDto Balance { get; set; }
	public long? BalanceAfter { get; set; }
}

public sealed class GiftRewardItemDto
{
	public string ItemId { get; set; }
	public int Quantity { get; set; }
}

public sealed class GiftRewardsPayloadDto
{
	public int Coins { get; set; }
	public int Rau { get; set; }
	public List<GiftRewardItemDto> Items { get; set; } = new();
}

public sealed class OpenGiftResultDto
{
	public bool AlreadyProcessed { get; set; }
	public string GiftId { get; set; }
	public int RemainingQuantity { get; set; }
	public GiftRewardsPayloadDto Rewards { get; set; }
	public BalanceDto Balance { get; set; }
}

public sealed class PaginationDto
{
	public int Page { get; set; }
	public int Limit { get; set; }
	public int Total { get; set; }
	public int TotalPages { get; set; }
	public bool HasMore { get; set; }
}

public sealed class GachaTicketPriceDto
{
	public int Coins { get; set; }
	public int Rau { get; set; }
}

public sealed class GachaBannerRewardDto
{
	public int Id { get; set; }
	public string Rarity { get; set; }
	public string RewardType { get; set; }
	public string RewardRef { get; set; }
	public int Amount { get; set; }
	public double DropRatePercent { get; set; }
}

public sealed class GachaMilestoneRewardDto
{
	public int? Coins { get; set; }
	public int? Rau { get; set; }
	public int? GachaTickets { get; set; }
	public string ItemId { get; set; }
	public int? Amount { get; set; }
}

public sealed class GachaBannerMilestoneDto
{
	public int PullsRequired { get; set; }
	public GachaMilestoneRewardDto Reward { get; set; }
	public bool Claimed { get; set; }
}

public sealed class GachaBannerDto
{
	public int Id { get; set; }
	public string Name { get; set; }
	public int PityMax { get; set; }
	public int MilestoneTarget { get; set; }
	public List<GachaBannerRewardDto> Rewards { get; set; } = new();
	public List<GachaBannerMilestoneDto> Milestones { get; set; } = new();
}

public sealed class GachaPlayerStateDto
{
	public int GachaTickets { get; set; }
	public int PityCount { get; set; }
	public int MilestoneProgress { get; set; }
	public BalanceDto Balance { get; set; }
}

public sealed class GachaStatusDto
{
	public GachaBannerDto Banner { get; set; }
	public GachaTicketPriceDto TicketPrice { get; set; }
	public GachaPlayerStateDto PlayerState { get; set; }
}

public sealed class BuyGachaTicketsResultDto
{
	public bool AlreadyProcessed { get; set; }
	public int Quantity { get; set; }
	public int TotalCost { get; set; }
	public string Currency { get; set; }
	public int GachaTickets { get; set; }
	public string TransactionId { get; set; }
	public BalanceDto Balance { get; set; }
	public long? BalanceAfter { get; set; }
}

public sealed class GachaPullItemDto
{
	public int RewardId { get; set; }
	public string Rarity { get; set; }
	public string RewardType { get; set; }
	public string RewardRef { get; set; }
	public int Amount { get; set; }
	public int PityBefore { get; set; }
	public bool TriggeredPity { get; set; }
	public bool IsDuplicate { get; set; }
	public int ConvertedToCoins { get; set; }
}

public sealed class GachaPullResultDto
{
	public bool AlreadyProcessed { get; set; }
	public string BatchId { get; set; }
	public int BannerId { get; set; }
	public int Count { get; set; }
	public List<GachaPullItemDto> Results { get; set; } = new();
	public GachaPlayerStateDto PlayerState { get; set; }
}

public sealed class ClaimGachaMilestoneResultDto
{
	public int BannerId { get; set; }
	public int PullsRequired { get; set; }
	public GachaMilestoneRewardDto Reward { get; set; }
	public GachaPlayerStateDto PlayerState { get; set; }
}

public sealed class MarketListingDto
{
	public string Id { get; set; }
	public string SellerId { get; set; }
	public string SellerName { get; set; }
	public bool IsMine { get; set; }
	public string GiveType { get; set; }
	public string GiveItemId { get; set; }
	public int GiveAmount { get; set; }
	public string ReceiveType { get; set; }
	public string ReceiveItemId { get; set; }
	public int ReceiveAmount { get; set; }
	public string Status { get; set; }
	public string CreatedAt { get; set; }
}

public sealed class MarketListingsPageDto
{
	public List<MarketListingDto> Items { get; set; } = new();
	public PaginationDto Pagination { get; set; }
}

public sealed class MarketAssetDeltaDto
{
	public string Type { get; set; }
	public string ItemId { get; set; }
	public int Amount { get; set; }
}

public sealed class CancelMarketListingResultDto
{
	public string ListingId { get; set; }
	public string Status { get; set; }
	public MarketAssetDeltaDto Refunded { get; set; }
}

public sealed class BuyMarketListingResultDto
{
	public string ListingId { get; set; }
	public string Status { get; set; }
	public string CompletedAt { get; set; }
	public MarketAssetDeltaDto Paid { get; set; }
	public MarketAssetDeltaDto Received { get; set; }
	public BalanceDto BuyerBalance { get; set; }
}

public sealed class SeasonSummaryDto
{
	public int Id { get; set; }
	public string Name { get; set; }
	public string StartsAt { get; set; }
	public string EndsAt { get; set; }
}

public sealed class LeaderboardEntryDto
{
	public int Rank { get; set; }
	public string PlayerId { get; set; }
	public string PlayerCode { get; set; }
	public string DisplayName { get; set; }
	public int AvatarStyleIndex { get; set; }
	public int Level { get; set; }
	public int RankTier { get; set; }
	public int RankPoints { get; set; }
	public int TotalMatches { get; set; }
	public int TotalWins { get; set; }
	public double WinRatePercent { get; set; }
	public bool IsMe { get; set; }
}

public sealed class MyStandingDto
{
	public int? Rank { get; set; }
	public string PlayerCode { get; set; }
	public string DisplayName { get; set; }
	public int RankTier { get; set; }
	public int RankPoints { get; set; }
	public int HighestRankTier { get; set; }
}

public sealed class LeaderboardPageDto
{
	public SeasonSummaryDto Season { get; set; }
	public List<LeaderboardEntryDto> Items { get; set; } = new();
	public MyStandingDto MyStanding { get; set; }
	public PaginationDto Pagination { get; set; }
}

public sealed class SeasonRewardPayloadDto
{
	public int Coins { get; set; }
	public int Rau { get; set; }
	public int GachaTickets { get; set; }
}

public sealed class ClaimSeasonRewardResultDto
{
	public int SeasonId { get; set; }
	public int Tier { get; set; }
	public string TierName { get; set; }
	public SeasonRewardPayloadDto Reward { get; set; }
	public GachaPlayerStateDto PlayerState { get; set; }
}

public sealed class MatchLoadoutDto
{
	public List<int> CharacterIds { get; set; } = new();
	public List<string> ItemIds { get; set; } = new();
}

public sealed class StartMatchResultDto
{
	public string MatchId { get; set; }
	public string PlayType { get; set; }
	public string TeamMode { get; set; }
	public string MapId { get; set; }
	public string BotDifficulty { get; set; }
	public int? SeasonId { get; set; }
	public string StartedAt { get; set; }
	public MatchLoadoutDto Loadout { get; set; }
}

public sealed class MatchRewardsDto
{
	public int CoinsDelta { get; set; }
	public int RauDelta { get; set; }
	public int ExpDelta { get; set; }
	public int RpDelta { get; set; }
	public int GachaTicketsDelta { get; set; }
	public string BonusItemId { get; set; }
	public int BonusItemAmount { get; set; }
	public int? UnlockedCharacterId { get; set; }
	public bool FirstWinHeroApplied { get; set; }
	public bool FirstWinOfDayApplied { get; set; }
	public bool MilestoneTicketApplied { get; set; }
	public string BonusReasonLabel { get; set; }
	public bool PartyBonusApplied { get; set; }
	public int PartyBonusCoins { get; set; }
	public int PartyBonusExp { get; set; }
}

public sealed class MatchProgressionDto
{
	public int Level { get; set; }
	public bool LeveledUp { get; set; }
	public int Exp { get; set; }
	public int ExpToNextLevel { get; set; }
	public int RankTier { get; set; }
	public int RankPoints { get; set; }
	public int HighestRankTier { get; set; }
}

public sealed class FinishMatchResultDto
{
	public string MatchId { get; set; }
	public string PlayType { get; set; }
	public string Result { get; set; }
	public string EndedAt { get; set; }
	public MatchRewardsDto Rewards { get; set; }
	public MatchProgressionDto Progression { get; set; }
	public BalanceDto Balance { get; set; }
	public List<int> NewlyUnlockedFrameIndices { get; set; } = new();
}

public sealed class UpdateAvatarResultDto
{
	public int AvatarStyleIndex { get; set; }
	public int AvatarFrameIndex { get; set; }
}

public sealed class GiftcodeRewardDto
{
	public int Coins { get; set; }
	public int Rau { get; set; }
	public int GachaTickets { get; set; }
}

public sealed class RedeemGiftcodeResultDto
{
	public string Code { get; set; }
	public string ClaimKey { get; set; }
	public GiftcodeRewardDto Reward { get; set; }
	public BalanceDto Balance { get; set; }
	public int GachaTickets { get; set; }
	public string Message { get; set; }
}

public sealed class MatchHistoryParticipantDto
{
	public string PlayerId { get; set; }
	public string PlayerCode { get; set; }
	public string DisplayName { get; set; }
	public int AvatarStyleIndex { get; set; }
	public int Level { get; set; }
	public int RankTier { get; set; }
	public int Team { get; set; }
	public bool IsSelf { get; set; }
	public string Result { get; set; }
}

public sealed class MatchHistorySummaryRowDto
{
	public string PlayerId { get; set; }
	public string DisplayName { get; set; }
	public int Level { get; set; } = 1;
	public int AvatarStyleIndex { get; set; }
	public int Team { get; set; } = 1;
	public int UnitsDeployed { get; set; }
	public int Kills { get; set; }
	public int Damage { get; set; }
	public int MarketLevel { get; set; } = 1;
	public int RankPointsDelta { get; set; }
	public bool IsMvp { get; set; }
	public bool IsSvp { get; set; }
}

public sealed class MatchHistorySummarySnapshotDto
{
	public int Team1BaseHpPercent { get; set; }
	public int Team2BaseHpPercent { get; set; }
	public int? DurationSeconds { get; set; }
	public List<MatchHistorySummaryRowDto> Rows { get; set; } = new();
}

public sealed class MatchHistoryItemDto
{
	public string MatchId { get; set; }
	public string PlayType { get; set; }
	public string TeamMode { get; set; }
	public string MapId { get; set; }
	public string MapName { get; set; }
	public string BotDifficulty { get; set; }
	public int Team { get; set; }
	public int? WinnerTeam { get; set; }
	public string Result { get; set; }
	public int CoinsDelta { get; set; }
	public int RauDelta { get; set; }
	public int ExpDelta { get; set; }
	public int RpDelta { get; set; }
	public int? DurationSeconds { get; set; }
	public MatchHistorySummarySnapshotDto Summary { get; set; }
	public List<MatchHistoryParticipantDto> Participants { get; set; } = new();
	public List<MatchHistoryParticipantDto> Opponents { get; set; } = new();
	public string StartedAt { get; set; }
	public string EndedAt { get; set; }
}

public sealed class MatchReportResultDto
{
	public string MatchId { get; set; }
	public string TargetPlayerId { get; set; }
	public bool AlreadyReported { get; set; }
	public string Reason { get; set; }
	public string Message { get; set; }
}

public sealed class MatchHistoryPageDto
{
	public List<MatchHistoryItemDto> Items { get; set; } = new();
	public PaginationDto Pagination { get; set; }
}

public sealed class MatchLikeResultDto
{
	public string MatchId { get; set; } = string.Empty;
	public string TargetPlayerId { get; set; } = string.Empty;
	public bool AlreadyLiked { get; set; }
	public int AffinityDelta { get; set; }
	public int AffinityPoints { get; set; }
	public int AffinityLevel { get; set; }
	public List<int> NewlyUnlockedFrameIndices { get; set; } = new();
}

public sealed class FriendPeerDto
{
	public string PlayerId { get; set; }
	public int AffinityPoints { get; set; }
	public int AffinityLevel { get; set; }
	public string PlayerCode { get; set; }
	public string DisplayName { get; set; }
	public int AvatarStyleIndex { get; set; }
	public int Level { get; set; }
	public int RankTier { get; set; }
	public int RankPoints { get; set; }
	public string Status { get; set; }
	public string RelationshipStatus { get; set; }
	public bool? IsOnline { get; set; }
	public bool? IsInMatch { get; set; }
	public string CreatedAt { get; set; }
	public string RespondedAt { get; set; }
}

public sealed class FriendsOverviewDto
{
	public List<FriendPeerDto> Friends { get; set; } = new();
	public List<FriendPeerDto> IncomingRequests { get; set; } = new();
	public List<FriendPeerDto> OutgoingRequests { get; set; } = new();
	public List<FriendPeerDto> Blocked { get; set; } = new();
}

public sealed class FriendActionResultDto
{
	public string TargetPlayerId { get; set; }
	public string Status { get; set; }
	public bool AutoAccepted { get; set; }
	public bool Removed { get; set; }
	public string RespondedAt { get; set; }
}

public sealed class ChatMessageDto
{
	public string Id { get; set; }
	public string ConversationId { get; set; }
	public string SenderId { get; set; }
	public string SenderName { get; set; }
	public string SenderCode { get; set; }
	public int SenderAvatarStyleIndex { get; set; }
	public string Text { get; set; }
	public string StickerId { get; set; }
	public bool IsSelf { get; set; }
	public string CreatedAt { get; set; }
}

public sealed class ChatConversationDto
{
	public string ConversationId { get; set; }
	public FriendPeerDto Friend { get; set; }
	public bool IsPinned { get; set; }
	public int PinnedOrder { get; set; }
	public bool IsHidden { get; set; }
	public string LastReadMessageId { get; set; }
	public int UnreadCount { get; set; }
	public ChatMessageDto LastMessage { get; set; }
	public string UpdatedAt { get; set; }
}

public sealed class OpenDirectChatResultDto
{
	public string ConversationId { get; set; }
	public FriendPeerDto Friend { get; set; }
	public List<ChatMessageDto> Messages { get; set; } = new();
	public bool HasMore { get; set; }
	public string NextBeforeId { get; set; }
}

public sealed class ChatMessagesPageDto
{
	public string ConversationId { get; set; }
	public string FriendId { get; set; }
	public List<ChatMessageDto> Messages { get; set; } = new();
	public bool HasMore { get; set; }
	public string NextBeforeId { get; set; }
}

public sealed class ReportChatAbuseResultDto
{
	public string ReportId { get; set; }
	public bool Blocked { get; set; }
	public string Message { get; set; }
}

public sealed class SendChatMessageResultDto
{
	public string ConversationId { get; set; }
	public string Channel { get; set; }
	public string Scope { get; set; }
	public string RoomCode { get; set; }
	public string FriendId { get; set; }
	public ChatMessageDto Message { get; set; }
	public bool Moderated { get; set; }
	public string ModerationNotice { get; set; }
}

public sealed class WorldChatMessagesPageDto
{
	public string ConversationId { get; set; }
	public string Channel { get; set; }
	public int OnlineCount { get; set; }
	public List<ChatMessageDto> Messages { get; set; } = new();
	public bool HasMore { get; set; }
	public string NextBeforeId { get; set; }
}

public sealed class TeamChatMessagesPageDto
{
	public bool Active { get; set; }
	public string Scope { get; set; }
	public string RoomCode { get; set; }
	public string TeamMode { get; set; }
	public int Team { get; set; }
	public string ConversationId { get; set; }
	public string Channel { get; set; }
	public List<ChatMessageDto> Messages { get; set; } = new();
	public bool HasMore { get; set; }
	public string NextBeforeId { get; set; }
}

public sealed class ChatReadResultDto
{
	public string ConversationId { get; set; }
	public string LastReadMessageId { get; set; }
}

public sealed class ChatPreferencesResultDto
{
	public string ConversationId { get; set; }
	public bool IsPinned { get; set; }
	public int PinnedOrder { get; set; }
	public bool IsHidden { get; set; }
}

public sealed class BootstrapSeasonDto
{
	public int Id { get; set; }
	public string Name { get; set; }
	public string StartAt { get; set; }
	public string EndsAt { get; set; }
}

public sealed class BootstrapCharacterDto
{
	public int Id { get; set; }
	public string Code { get; set; }
	public string Name { get; set; }
	public string Role { get; set; }
	public int BaseDamage { get; set; }
	public int BaseHealth { get; set; }
	public int BaseDefense { get; set; }
	public int SpawnCostRed { get; set; }
	public int SpawnCostWhite { get; set; }
	public int CooldownMs { get; set; }
	public int? PriceCoins { get; set; }
	public int? PriceRau { get; set; }
	public bool IsDefault { get; set; }
}

public sealed class BootstrapSkinDto
{
	public string Id { get; set; }
	public string Name { get; set; }
	public int? PriceCoins { get; set; }
	public int? PriceRau { get; set; }
	public bool IsDefault { get; set; }
}

public sealed class BootstrapItemDto
{
	public string Id { get; set; }
	public string Name { get; set; }
	public string Kind { get; set; }
	public string Description { get; set; }
	public int SortOrder { get; set; }
}

public sealed class BootstrapMapDto
{
	public string Id { get; set; }
	public string Name { get; set; }
	public bool AllowInRanked { get; set; }
	public bool? AllowIn1v1 { get; set; }
	public bool? AllowIn2v2 { get; set; }
	public bool IsComingSoon { get; set; }
	public int SortOrder { get; set; }
}

public sealed class BootstrapRankTierDto
{
	public int Tier { get; set; }
	public string Name { get; set; }
	public int MinRp { get; set; }
	public int RewardCoins { get; set; }
	public int RewardRau { get; set; }
	public int RewardGachaTickets { get; set; }
}

public sealed class BootstrapCatalogDto
{
	public List<BootstrapCharacterDto> Characters { get; set; } = new();
	public List<BootstrapSkinDto> Skins { get; set; } = new();
	public List<BootstrapItemDto> Items { get; set; } = new();
	public List<BootstrapMapDto> Maps { get; set; } = new();
	public List<BootstrapRankTierDto> RankTiers { get; set; } = new();
}

public sealed class BootstrapDataDto
{
	public string ServerTime { get; set; }
	public Dictionary<string, JsonElement> Config { get; set; } = new();
	public BootstrapSeasonDto CurrentSeason { get; set; }
	public BootstrapCatalogDto Catalog { get; set; }
}

/// <summary>
/// Autoload quản lý kết nối REST API với Market-backend (Node.js + Express + Neon PostgreSQL),
/// lưu phiên đăng nhập xuống user://auth_session.json và tự động xoay vòng Refresh Token khi gặp 401.
/// </summary>
public partial class ApiClient : Node
{
	public static ApiClient Instance { get; private set; }
	public static event Action<string> NetworkErrorOccurred;
	public static event Action NetworkRecovered;
	private bool _isCurrentlyOffline = false;

	public const string ProductionBaseUrl = "https://clash-of-turf.onrender.com";
	public const string LocalBaseUrl = "http://127.0.0.1:3000";
	public const string DefaultBaseUrl = ProductionBaseUrl;
	public const int DefaultRequestTimeoutSeconds = 55;
	private const int CurrentUrlConfigVersion = 2;
	private const string SessionFilePath = "user://auth_session.json";

	/// <summary>
	/// Chỉ cho phép cấu hình URL máy chủ tùy chỉnh ở bản Debug (Godot Editor / test nội bộ).
	/// Bản Release phát hành CH Play luôn khóa cứng về máy chủ Cloud chính thức.
	/// </summary>
	public static bool AllowCustomServerConfig => OS.IsDebugBuild();

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private readonly HttpClient _http = new()
	{
		Timeout = Timeout.InfiniteTimeSpan
	};

	private readonly SemaphoreSlim _refreshLock = new(1, 1);

	public string BaseUrl { get; private set; } = DefaultBaseUrl;
	public string EffectiveBaseUrl => (AllowCustomServerConfig ? BaseUrl : ProductionBaseUrl).TrimEnd('/');
	public string PrivacyPolicyUrl => $"{EffectiveBaseUrl}/privacy";
	public string DeleteAccountWebUrl => $"{EffectiveBaseUrl}/delete-account";
	public string AccessToken { get; private set; } = string.Empty;
	public string RefreshToken { get; private set; } = string.Empty;
	public string CurrentUserId { get; private set; } = string.Empty;
	public string CurrentUsername { get; private set; } = string.Empty;
	public string LastUsername { get; private set; } = string.Empty;
	public bool CurrentUserHasPassword { get; private set; } = true;
	public bool CurrentUserHasGoogleLinked { get; private set; } = false;
	public bool IsGoogleAuthEnabled { get; private set; } = false;
	public BootstrapDataDto LastBootstrap { get; private set; }

	public bool HasSavedSession => !string.IsNullOrWhiteSpace(RefreshToken) || !string.IsNullOrWhiteSpace(AccessToken);

	private sealed class AuthSessionDto
	{
		public int UrlConfigVersion { get; set; } = CurrentUrlConfigVersion;
		public string BaseUrl { get; set; } = DefaultBaseUrl;
		public string AccessToken { get; set; } = string.Empty;
		public string RefreshToken { get; set; } = string.Empty;
		public string UserId { get; set; } = string.Empty;
		public string Username { get; set; } = string.Empty;
		public string LastUsername { get; set; } = string.Empty;
		public bool HasPassword { get; set; } = true;
		public bool HasGoogleLinked { get; set; } = false;
	}

	private sealed class ApiEnvelope<T>
	{
		public bool Success { get; set; }
		public string Message { get; set; }
		public T Data { get; set; }
		public List<FieldErrorDto> Error { get; set; }
		public List<FieldErrorDto> Errors { get; set; }
	}

	private sealed class FieldErrorDto
	{
		public string Field { get; set; }
		public string Message { get; set; }
	}

	public override void _EnterTree()
	{
		Instance = this;
		LoadSessionFromDisk();
	}

	public override void _ExitTree()
	{
		if (Instance == this)
		{
			Instance = null;
		}
		_http.Dispose();
		_refreshLock.Dispose();
	}

	public void SetBaseUrl(string url)
	{
		if (!AllowCustomServerConfig) return;
		string cleaned = NormalizeBaseUrl(url);
		if (string.IsNullOrEmpty(cleaned)) return;
		BaseUrl = cleaned;
		SaveSessionToDisk();
	}

	public void ResetToProductionUrl()
	{
		BaseUrl = ProductionBaseUrl;
		SaveSessionToDisk();
	}

	public void ClearSession(bool forgetLastUsername = false)
	{
		if (forgetLastUsername)
		{
			LastUsername = string.Empty;
		}
		else if (!string.IsNullOrWhiteSpace(CurrentUsername))
		{
			LastUsername = CurrentUsername;
		}
		AccessToken = string.Empty;
		RefreshToken = string.Empty;
		CurrentUserId = string.Empty;
		CurrentUsername = string.Empty;
		CurrentUserHasPassword = true;
		CurrentUserHasGoogleLinked = false;
		SaveSessionToDisk();
	}

	public async Task<ApiResult<BootstrapDataDto>> GetBootstrapAsync(int timeoutSeconds = DefaultRequestTimeoutSeconds)
	{
		var res = await SendRawAsync<BootstrapDataDto>(HttpMethod.Get, "/api/system/bootstrap", null, withAuth: false, timeoutSeconds: timeoutSeconds);
		if (res.Success && res.Data != null)
		{
			LastBootstrap = res.Data;
			if (res.Data.Config != null &&
				res.Data.Config.TryGetValue("google_auth_enabled", out var gEl) &&
				(gEl.ValueKind == JsonValueKind.True || gEl.ValueKind == JsonValueKind.False))
			{
				IsGoogleAuthEnabled = gEl.GetBoolean();
			}
		}
		return res;
	}

	public Task<ApiResult<BootstrapDataDto>> ProbeServerAsync(string candidateUrl, int timeoutSeconds = 45)
	{
		string cleaned = NormalizeBaseUrl(candidateUrl);
		if (string.IsNullOrEmpty(cleaned))
		{
			return Task.FromResult(new ApiResult<BootstrapDataDto>
			{
				Success = false,
				StatusCode = 0,
				IsNetworkError = true,
				Message = "Địa chỉ máy chủ không hợp lệ!"
			});
		}
		return SendRawAsync<BootstrapDataDto>(HttpMethod.Get, "/api/system/bootstrap", null, withAuth: false, baseUrlOverride: cleaned, timeoutSeconds: timeoutSeconds);
	}

	public async Task<ApiResult<AuthResponseDataDto>> RegisterAsync(string username, string password, string displayName = null)
	{
		var payload = new Dictionary<string, object>
		{
			["username"] = username,
			["password"] = password
		};
		if (!string.IsNullOrWhiteSpace(displayName))
		{
			payload["displayName"] = displayName.Trim();
		}

		var res = await SendRawAsync<AuthResponseDataDto>(HttpMethod.Post, "/api/auth/register", payload, withAuth: false);
		if (res.Success && res.Data != null)
		{
			ApplyAuthTokens(res.Data);
		}
		return res;
	}

	public async Task<ApiResult<AuthResponseDataDto>> LoginAsync(string username, string password)
	{
		var payload = new { username, password };
		var res = await SendRawAsync<AuthResponseDataDto>(HttpMethod.Post, "/api/auth/login", payload, withAuth: false);
		if (res.Success && res.Data != null)
		{
			ApplyAuthTokens(res.Data);
		}
		return res;
	}

	public async Task<ApiResult<AuthResponseDataDto>> LoginWithGoogleIdTokenAsync(string idToken)
	{
		var res = await SendRawAsync<AuthResponseDataDto>(HttpMethod.Post, "/api/auth/google", new { idToken }, withAuth: false);
		if (res.Success && res.Data != null)
		{
			ApplyAuthTokens(res.Data);
		}
		return res;
	}

	public Task<ApiResult<GoogleOAuthStartResultDto>> StartGoogleOAuthAsync()
	{
		return SendRawAsync<GoogleOAuthStartResultDto>(HttpMethod.Post, "/api/auth/google/start", new { }, withAuth: false);
	}

	public async Task<ApiResult<GoogleOAuthPollResultDto>> PollGoogleOAuthAsync(string pollToken)
	{
		string encoded = Uri.EscapeDataString((pollToken ?? string.Empty).Trim());
		var res = await SendRawAsync<GoogleOAuthPollResultDto>(
			HttpMethod.Get,
			$"/api/auth/google/poll?token={encoded}",
			null,
			withAuth: false,
			timeoutSeconds: 15);
		if (res.Success &&
			res.Data != null &&
			string.Equals(res.Data.Status, "completed", StringComparison.OrdinalIgnoreCase) &&
			res.Data.Data != null)
		{
			ApplyAuthTokens(res.Data.Data);
		}
		return res;
	}

	public async Task LogoutAsync()
	{
		string rt = RefreshToken;
		ClearSession();
		if (string.IsNullOrWhiteSpace(rt)) return;

		try
		{
			await SendRawAsync<object>(HttpMethod.Post, "/api/auth/logout", new { refreshToken = rt }, withAuth: false);
		}
		catch
		{
			// Luôn dọn phiên local kể cả khi mất mạng lúc đăng xuất
		}
	}

	public async Task<ApiResult<DeleteAccountResultDto>> DeleteAccountAsync(string password = null, string confirmText = null)
	{
		var body = new Dictionary<string, object>();
		if (!string.IsNullOrEmpty(password)) body["password"] = password;
		if (!string.IsNullOrWhiteSpace(confirmText)) body["confirmText"] = confirmText.Trim();

		var res = await SendAuthorizedAsync<DeleteAccountResultDto>(
			HttpMethod.Delete,
			"/api/auth/account",
			body);

		if (res.Success)
		{
			ClearSession(forgetLastUsername: true);
		}
		return res;
	}

	public async Task<ApiResult<FullProfileDataDto>> GetFullProfileAsync()
	{
		var res = await SendAuthorizedAsync<FullProfileDataDto>(HttpMethod.Get, "/api/player/profile", null);
		if (res.Success && res.Data?.User != null)
		{
			bool changed = false;
			if (res.Data.User.HasPassword.HasValue && CurrentUserHasPassword != res.Data.User.HasPassword.Value)
			{
				CurrentUserHasPassword = res.Data.User.HasPassword.Value;
				changed = true;
			}
			if (res.Data.User.HasGoogleLinked.HasValue && CurrentUserHasGoogleLinked != res.Data.User.HasGoogleLinked.Value)
			{
				CurrentUserHasGoogleLinked = res.Data.User.HasGoogleLinked.Value;
				changed = true;
			}
			if (changed) SaveSessionToDisk();
		}
		return res;
	}

	public Task<ApiResult<RenameResultDto>> RenamePlayerAsync(string displayName)
	{
		return SendAuthorizedAsync<RenameResultDto>(HttpMethod.Patch, "/api/player/name", new { displayName });
	}

	public Task<ApiResult<UpdateAvatarResultDto>> UpdateAvatarAsync(int avatarStyleIndex, int? avatarFrameIndex = null)
	{
		object payload = avatarFrameIndex.HasValue
			? new { avatarStyleIndex, avatarFrameIndex = avatarFrameIndex.Value }
			: new { avatarStyleIndex };
		return SendAuthorizedAsync<UpdateAvatarResultDto>(HttpMethod.Patch, "/api/player/avatar", payload);
	}

	public Task<ApiResult<RedeemGiftcodeResultDto>> RedeemGiftcodeAsync(string code)
	{
		return SendAuthorizedAsync<RedeemGiftcodeResultDto>(HttpMethod.Post, "/api/player/giftcode", new { code });
	}

	public Task<ApiResult<InitialNameResultDto>> SetInitialNameAsync(string displayName)
	{
		return SendAuthorizedAsync<InitialNameResultDto>(HttpMethod.Post, "/api/player/initial-name", new { displayName });
	}

	public Task<ApiResult<ClaimDailyLoginResultDto>> ClaimDailyLoginAsync()
	{
		return SendAuthorizedAsync<ClaimDailyLoginResultDto>(HttpMethod.Post, "/api/player/daily-login/claim", null);
	}

	public Task<ApiResult<SelectCharacterResultDto>> SelectCharacterAsync(int characterId)
	{
		return SendAuthorizedAsync<SelectCharacterResultDto>(HttpMethod.Patch, "/api/player/selected-character", new { characterId });
	}

	public Task<ApiResult<EquipSkinResultDto>> EquipSkinAsync(string skinId)
	{
		return SendAuthorizedAsync<EquipSkinResultDto>(HttpMethod.Patch, "/api/player/equipped-skin", new { skinId });
	}

	public Task<ApiResult<UpdatePrivacySettingsResultDto>> UpdatePrivacySettingsAsync(PrivacySettingsDto settings)
	{
		return SendAuthorizedAsync<UpdatePrivacySettingsResultDto>(
			HttpMethod.Patch,
			"/api/player/privacy",
			settings ?? new PrivacySettingsDto());
	}

	public Task<ApiResult<PublicProfileDataDto>> GetPublicProfileAsync(string targetIdOrCode)
	{
		string clean = Uri.EscapeDataString((targetIdOrCode ?? string.Empty).Trim());
		return SendAuthorizedAsync<PublicProfileDataDto>(
			HttpMethod.Get,
			$"/api/player/{clean}/public-profile",
			null);
	}

	public Task<ApiResult<BuyCharacterResultDto>> BuyCharacterAsync(int characterId, CurrencyType currency, string idempotencyKey = null)
	{
		string currencyCode = currency == CurrencyType.Rau ? "rau" : "coins";
		string key = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey;
		return SendAuthorizedAsync<BuyCharacterResultDto>(
			HttpMethod.Post,
			"/api/shop/buy-character",
			new { characterId, currency = currencyCode },
			idempotencyKey: key);
	}

	public Task<ApiResult<BuySkinResultDto>> BuySkinAsync(string skinId, CurrencyType currency, string idempotencyKey = null)
	{
		string currencyCode = currency == CurrencyType.Rau ? "rau" : "coins";
		string key = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey;
		return SendAuthorizedAsync<BuySkinResultDto>(
			HttpMethod.Post,
			"/api/shop/buy-skin",
			new { skinId, currency = currencyCode },
			idempotencyKey: key);
	}

	public Task<ApiResult<BuyItemResultDto>> BuyItemAsync(string itemId, CurrencyType currency, int quantity, string idempotencyKey = null)
	{
		string currencyCode = currency == CurrencyType.Rau ? "rau" : "coins";
		string key = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey;
		return SendAuthorizedAsync<BuyItemResultDto>(
			HttpMethod.Post,
			"/api/shop/buy-item",
			new { itemId, currency = currencyCode, quantity },
			idempotencyKey: key);
	}

	public Task<ApiResult<UpgradeCharacterResultDto>> UpgradeCharacterStatsAsync(
		int characterId,
		int addDamageLevels,
		int addHealthLevels,
		int addDefenseLevels,
		string idempotencyKey = null)
	{
		string key = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey;
		return SendAuthorizedAsync<UpgradeCharacterResultDto>(
			HttpMethod.Post,
			$"/api/characters/{characterId}/upgrade",
			new { addDamageLevels, addHealthLevels, addDefenseLevels },
			idempotencyKey: key);
	}

	public Task<ApiResult<OpenGiftResultDto>> OpenGiftAsync(string giftId, string idempotencyKey = null)
	{
		string key = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey;
		return SendAuthorizedAsync<OpenGiftResultDto>(
			HttpMethod.Post,
			"/api/inventory/open-gift",
			new { giftId },
			idempotencyKey: key);
	}

	public Task<ApiResult<GachaStatusDto>> GetGachaStatusAsync()
	{
		return SendAuthorizedAsync<GachaStatusDto>(HttpMethod.Get, "/api/gacha/status", null);
	}

	public Task<ApiResult<BuyGachaTicketsResultDto>> BuyGachaTicketsAsync(CurrencyType currency, int quantity, string idempotencyKey = null)
	{
		string currencyCode = currency == CurrencyType.Rau ? "rau" : "coins";
		string key = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey;
		return SendAuthorizedAsync<BuyGachaTicketsResultDto>(
			HttpMethod.Post,
			"/api/gacha/buy-tickets",
			new { currency = currencyCode, quantity },
			idempotencyKey: key);
	}

	public Task<ApiResult<GachaPullResultDto>> PullGachaAsync(int count, string idempotencyKey = null)
	{
		string key = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey;
		return SendAuthorizedAsync<GachaPullResultDto>(
			HttpMethod.Post,
			"/api/gacha/pull",
			new { count },
			idempotencyKey: key);
	}

	public Task<ApiResult<ClaimGachaMilestoneResultDto>> ClaimGachaMilestoneAsync(int pullsRequired)
	{
		return SendAuthorizedAsync<ClaimGachaMilestoneResultDto>(
			HttpMethod.Post,
			"/api/gacha/claim-milestone",
			new { pullsRequired });
	}

	public Task<ApiResult<MarketListingsPageDto>> GetMarketListingsAsync(bool onlyMine = false, int page = 1, int limit = 50)
	{
		string query = $"/api/market/listings?page={Math.Max(1, page)}&limit={Math.Clamp(limit, 1, 50)}";
		if (onlyMine) query += "&mine=true";
		return SendAuthorizedAsync<MarketListingsPageDto>(HttpMethod.Get, query, null);
	}

	public Task<ApiResult<MarketListingDto>> CreateMarketListingAsync(
		TradeAssetType giveType,
		string giveItemId,
		int giveAmount,
		TradeAssetType receiveType,
		string receiveItemId,
		int receiveAmount)
	{
		var body = new Dictionary<string, object>
		{
			["giveType"] = giveType.ToString(),
			["giveAmount"] = giveAmount,
			["receiveType"] = receiveType.ToString(),
			["receiveAmount"] = receiveAmount
		};
		if (giveType == TradeAssetType.Item && !string.IsNullOrWhiteSpace(giveItemId))
		{
			body["giveItemId"] = giveItemId;
		}
		if (receiveType == TradeAssetType.Item && !string.IsNullOrWhiteSpace(receiveItemId))
		{
			body["receiveItemId"] = receiveItemId;
		}
		return SendAuthorizedAsync<MarketListingDto>(HttpMethod.Post, "/api/market/listings", body);
	}

	public Task<ApiResult<CancelMarketListingResultDto>> CancelMarketListingAsync(string listingId)
	{
		return SendAuthorizedAsync<CancelMarketListingResultDto>(HttpMethod.Delete, $"/api/market/listings/{listingId}", null);
	}

	public Task<ApiResult<BuyMarketListingResultDto>> BuyMarketListingAsync(string listingId)
	{
		return SendAuthorizedAsync<BuyMarketListingResultDto>(HttpMethod.Post, $"/api/market/listings/{listingId}/buy", null);
	}

	public Task<ApiResult<LeaderboardPageDto>> GetSeasonLeaderboardAsync(int page = 1, int limit = 20)
	{
		string path = $"/api/seasons/leaderboard?page={Math.Max(1, page)}&limit={Math.Clamp(limit, 1, 50)}";
		return SendAuthorizedAsync<LeaderboardPageDto>(HttpMethod.Get, path, null);
	}

	public Task<ApiResult<ClaimSeasonRewardResultDto>> ClaimSeasonRewardAsync(int tier)
	{
		return SendAuthorizedAsync<ClaimSeasonRewardResultDto>(HttpMethod.Post, "/api/seasons/claim-reward", new { tier });
	}

	public Task<ApiResult<StartMatchResultDto>> StartMatchAsync(
		PlayMatchType playType,
		TeamMode teamMode,
		string mapId,
		BotDifficulty botDifficulty,
		int[] characterIds,
		string[] itemIds = null,
		Dictionary<string, object> customConfig = null)
	{
		var body = new Dictionary<string, object>
		{
			["playType"] = playType.ToString(),
			["teamMode"] = teamMode == TeamMode.Duo2v2 ? "2v2" : "1v1",
			["mapId"] = string.IsNullOrWhiteSpace(mapId)
				? GameCatalog.GetDefaultMapForMode(teamMode, playType).Id
				: mapId,
			["characterIds"] = characterIds ?? new[] { 0 },
			["itemIds"] = itemIds ?? Array.Empty<string>()
		};
		if (playType == PlayMatchType.Bot)
		{
			body["botDifficulty"] = botDifficulty.ToString();
		}
		if (playType == PlayMatchType.Custom && customConfig != null)
		{
			body["customConfig"] = customConfig;
		}
		return SendAuthorizedAsync<StartMatchResultDto>(HttpMethod.Post, "/api/matches/start", body);
	}

	public Task<ApiResult<FinishMatchResultDto>> FinishMatchAsync(string matchId, string result, object summary = null)
	{
		object payload = summary != null ? new { result, summary } : new { result };
		return SendAuthorizedAsync<FinishMatchResultDto>(HttpMethod.Post, $"/api/matches/{matchId}/finish", payload);
	}

	public Task<ApiResult<MatchLikeResultDto>> LikeMatchPlayerAsync(string matchId, string targetPlayerId)
	{
		return SendAuthorizedAsync<MatchLikeResultDto>(HttpMethod.Post, $"/api/matches/{matchId}/like", new { targetPlayerId });
	}

	public Task<ApiResult<MatchReportResultDto>> ReportMatchPlayerAsync(string matchId, string targetPlayerId, string reason, string note = "")
	{
		return SendAuthorizedAsync<MatchReportResultDto>(
			HttpMethod.Post,
			$"/api/matches/{matchId}/report",
			new { targetPlayerId, reason, note = (note ?? string.Empty).Trim() });
	}

	public Task<ApiResult<MatchHistoryPageDto>> GetMatchHistoryAsync(int page = 1, int limit = 20)
	{
		string path = $"/api/matches/history?page={Math.Max(1, page)}&limit={Math.Clamp(limit, 1, 50)}";
		return SendAuthorizedAsync<MatchHistoryPageDto>(HttpMethod.Get, path, null);
	}

	public Task<ApiResult<FriendsOverviewDto>> GetFriendsOverviewAsync()
	{
		return SendAuthorizedAsync<FriendsOverviewDto>(HttpMethod.Get, "/api/friends", null);
	}

	public Task<ApiResult<List<FriendPeerDto>>> SearchPlayersAsync(string query, int limit = 20)
	{
		string encoded = Uri.EscapeDataString((query ?? string.Empty).Trim());
		string path = $"/api/friends/search?q={encoded}&limit={Math.Clamp(limit, 1, 30)}";
		return SendAuthorizedAsync<List<FriendPeerDto>>(HttpMethod.Get, path, null);
	}

	public Task<ApiResult<FriendActionResultDto>> SendFriendRequestAsync(string targetPlayerId)
	{
		return SendAuthorizedAsync<FriendActionResultDto>(HttpMethod.Post, "/api/friends/request", new { targetPlayerId });
	}

	public Task<ApiResult<FriendActionResultDto>> RespondFriendRequestAsync(string targetPlayerId, bool accept)
	{
		string action = accept ? "accept" : "reject";
		return SendAuthorizedAsync<FriendActionResultDto>(HttpMethod.Post, $"/api/friends/{targetPlayerId}/respond", new { action });
	}

	public Task<ApiResult<FriendActionResultDto>> BlockPlayerAsync(string targetPlayerId)
	{
		return SendAuthorizedAsync<FriendActionResultDto>(HttpMethod.Post, $"/api/friends/{targetPlayerId}/block", null);
	}

	public Task<ApiResult<FriendActionResultDto>> RemoveFriendshipAsync(string targetPlayerId)
	{
		return SendAuthorizedAsync<FriendActionResultDto>(HttpMethod.Delete, $"/api/friends/{targetPlayerId}", null);
	}

	public Task<ApiResult<List<ChatConversationDto>>> GetDirectConversationsAsync()
	{
		return SendAuthorizedAsync<List<ChatConversationDto>>(HttpMethod.Get, "/api/chat/conversations", null);
	}

	public Task<ApiResult<OpenDirectChatResultDto>> OpenDirectConversationAsync(string friendPlayerId, int limit = 40)
	{
		string path = $"/api/chat/direct/{friendPlayerId}?limit={Math.Clamp(limit, 1, 100)}";
		return SendAuthorizedAsync<OpenDirectChatResultDto>(HttpMethod.Post, path, null);
	}

	public Task<ApiResult<ChatMessagesPageDto>> GetConversationMessagesAsync(string conversationId, string beforeId = null, int limit = 40)
	{
		string path = $"/api/chat/conversations/{conversationId}/messages?limit={Math.Clamp(limit, 1, 100)}";
		if (!string.IsNullOrWhiteSpace(beforeId))
		{
			path += $"&beforeId={Uri.EscapeDataString(beforeId)}";
		}
		return SendAuthorizedAsync<ChatMessagesPageDto>(HttpMethod.Get, path, null);
	}

	public Task<ApiResult<SendChatMessageResultDto>> SendDirectMessageAsync(string friendPlayerId, string text = null, string stickerId = null)
	{
		var body = new Dictionary<string, object>();
		if (!string.IsNullOrWhiteSpace(text)) body["text"] = text;
		if (!string.IsNullOrWhiteSpace(stickerId)) body["stickerId"] = stickerId;
		return SendAuthorizedAsync<SendChatMessageResultDto>(HttpMethod.Post, $"/api/chat/direct/{friendPlayerId}/messages", body);
	}

	public Task<ApiResult<ChatReadResultDto>> MarkConversationReadAsync(string conversationId, string lastReadMessageId = null)
	{
		var body = new Dictionary<string, object>();
		if (!string.IsNullOrWhiteSpace(lastReadMessageId)) body["lastReadMessageId"] = lastReadMessageId;
		return SendAuthorizedAsync<ChatReadResultDto>(HttpMethod.Post, $"/api/chat/conversations/{conversationId}/read", body);
	}

	public Task<ApiResult<ChatPreferencesResultDto>> UpdateConversationPreferencesAsync(string conversationId, bool? isPinned = null, bool? isHidden = null)
	{
		var body = new Dictionary<string, object>();
		if (isPinned.HasValue) body["isPinned"] = isPinned.Value;
		if (isHidden.HasValue) body["isHidden"] = isHidden.Value;
		return SendAuthorizedAsync<ChatPreferencesResultDto>(HttpMethod.Patch, $"/api/chat/conversations/{conversationId}/preferences", body);
	}

	public Task<ApiResult<WorldChatMessagesPageDto>> GetWorldMessagesAsync(string beforeId = null, int limit = 40)
	{
		string path = $"/api/chat/world/messages?limit={Math.Clamp(limit, 1, 100)}";
		if (!string.IsNullOrWhiteSpace(beforeId))
		{
			path += $"&beforeId={Uri.EscapeDataString(beforeId)}";
		}
		return SendAuthorizedAsync<WorldChatMessagesPageDto>(HttpMethod.Get, path, null);
	}

	public Task<ApiResult<SendChatMessageResultDto>> SendWorldMessageAsync(string text = null, string stickerId = null)
	{
		var body = new Dictionary<string, object>();
		if (!string.IsNullOrWhiteSpace(text)) body["text"] = text;
		if (!string.IsNullOrWhiteSpace(stickerId)) body["stickerId"] = stickerId;
		return SendAuthorizedAsync<SendChatMessageResultDto>(HttpMethod.Post, "/api/chat/world/messages", body);
	}

	public Task<ApiResult<TeamChatMessagesPageDto>> GetTeamMessagesAsync(string beforeId = null, int limit = 40)
	{
		string path = $"/api/chat/team/messages?limit={Math.Clamp(limit, 1, 100)}";
		if (!string.IsNullOrWhiteSpace(beforeId))
		{
			path += $"&beforeId={Uri.EscapeDataString(beforeId)}";
		}
		return SendAuthorizedAsync<TeamChatMessagesPageDto>(HttpMethod.Get, path, null);
	}

	public Task<ApiResult<SendChatMessageResultDto>> SendTeamMessageAsync(string text = null, string stickerId = null)
	{
		var body = new Dictionary<string, object>();
		if (!string.IsNullOrWhiteSpace(text)) body["text"] = text;
		if (!string.IsNullOrWhiteSpace(stickerId)) body["stickerId"] = stickerId;
		return SendAuthorizedAsync<SendChatMessageResultDto>(HttpMethod.Post, "/api/chat/team/messages", body);
	}

	public Task<ApiResult<ReportChatAbuseResultDto>> ReportChatAbuseAsync(
		string targetPlayerId,
		string messageId = null,
		string channel = "world",
		string reason = "profanity",
		string details = null,
		bool alsoBlock = false)
	{
		var body = new Dictionary<string, object>
		{
			["targetPlayerId"] = targetPlayerId,
			["channel"] = string.IsNullOrWhiteSpace(channel) ? "world" : channel,
			["reason"] = string.IsNullOrWhiteSpace(reason) ? "profanity" : reason,
			["alsoBlock"] = alsoBlock
		};
		if (!string.IsNullOrWhiteSpace(messageId)) body["messageId"] = messageId;
		if (!string.IsNullOrWhiteSpace(details)) body["details"] = details.Trim();
		return SendAuthorizedAsync<ReportChatAbuseResultDto>(HttpMethod.Post, "/api/chat/report", body);
	}

	public Task<ApiResult<MatchPreferencesDto>> UpdateMatchPreferencesAsync(
		PlayMatchType playType,
		TeamMode teamMode,
		string mapId,
		BotDifficulty botDifficulty,
		Dictionary<string, object> customConfig = null)
	{
		var body = new
		{
			playType = playType.ToString(),
			teamMode = teamMode == TeamMode.Duo2v2 ? "2v2" : "1v1",
			mapId = string.IsNullOrWhiteSpace(mapId)
				? GameCatalog.GetDefaultMapForMode(teamMode, playType).Id
				: mapId,
			botDifficulty = botDifficulty.ToString(),
			customConfig = customConfig ?? new Dictionary<string, object>()
		};
		return SendAuthorizedAsync<MatchPreferencesDto>(HttpMethod.Put, "/api/player/match-preferences", body);
	}

	public Task<ApiResult<DeviceTokenRegistrationDto>> RegisterDeviceTokenAsync(
		string token,
		bool pushEnabled = true,
		string platform = "android")
	{
		var body = new
		{
			token = token?.Trim() ?? string.Empty,
			platform = string.IsNullOrWhiteSpace(platform) ? "android" : platform.Trim().ToLowerInvariant(),
			pushEnabled
		};
		return SendAuthorizedAsync<DeviceTokenRegistrationDto>(
			HttpMethod.Post,
			"/api/player/device-token",
			body,
			timeoutSeconds: 10);
	}

	public Task<ApiResult<DeviceTokenRemovalDto>> UnregisterDeviceTokenAsync(string token)
	{
		var body = new
		{
			token = token?.Trim() ?? string.Empty
		};
		return SendAuthorizedAsync<DeviceTokenRemovalDto>(
			HttpMethod.Delete,
			"/api/player/device-token",
			body,
			timeoutSeconds: 6);
	}

	public Task<ApiResult<NotificationSettingsResultDto>> UpdateNotificationSettingsAsync(
		bool pushEnabled,
		string token = null,
		string platform = "android")
	{
		var body = new Dictionary<string, object>
		{
			["pushEnabled"] = pushEnabled,
			["platform"] = string.IsNullOrWhiteSpace(platform) ? "android" : platform.Trim().ToLowerInvariant()
		};
		if (!string.IsNullOrWhiteSpace(token))
		{
			body["token"] = token.Trim();
		}
		return SendAuthorizedAsync<NotificationSettingsResultDto>(
			HttpMethod.Patch,
			"/api/player/notification-settings",
			body,
			timeoutSeconds: 10);
	}

	public async Task<bool> TryRefreshTokenAsync()
	{
		if (string.IsNullOrWhiteSpace(RefreshToken)) return false;

		await _refreshLock.WaitAsync();
		try
		{
			if (string.IsNullOrWhiteSpace(RefreshToken)) return false;

			var res = await SendRawAsync<AuthResponseDataDto>(
				HttpMethod.Post,
				"/api/auth/refresh",
				new { refreshToken = RefreshToken },
				withAuth: false);

			if (res.Success && res.Data != null && !string.IsNullOrWhiteSpace(res.Data.AccessToken))
			{
				ApplyAuthTokens(res.Data);
				return true;
			}

			if (res.StatusCode == 401 || res.StatusCode == 403)
			{
				ClearSession();
			}
			return false;
		}
		finally
		{
			_refreshLock.Release();
		}
	}

	private async Task<ApiResult<T>> SendAuthorizedAsync<T>(
		HttpMethod method,
		string path,
		object body,
		int timeoutSeconds = DefaultRequestTimeoutSeconds,
		string idempotencyKey = null)
	{
		if (string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(RefreshToken))
		{
			bool refreshed = await TryRefreshTokenAsync();
			if (!refreshed)
			{
				return new ApiResult<T>
				{
					Success = false,
					StatusCode = 401,
					Message = "Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại!"
				};
			}
		}

		var res = await SendRawAsync<T>(method, path, body, withAuth: true, timeoutSeconds: timeoutSeconds, idempotencyKey: idempotencyKey);
		if (res.StatusCode == 401 && !string.IsNullOrWhiteSpace(RefreshToken))
		{
			bool refreshed = await TryRefreshTokenAsync();
			if (refreshed)
			{
				res = await SendRawAsync<T>(method, path, body, withAuth: true, timeoutSeconds: timeoutSeconds, idempotencyKey: idempotencyKey);
			}
		}
		return res;
	}

	private async Task<ApiResult<T>> SendRawAsync<T>(
		HttpMethod method,
		string path,
		object body,
		bool withAuth,
		string baseUrlOverride = null,
		int timeoutSeconds = DefaultRequestTimeoutSeconds,
		string idempotencyKey = null)
	{
		string effectiveBase = string.IsNullOrWhiteSpace(baseUrlOverride)
			? (AllowCustomServerConfig ? BaseUrl : ProductionBaseUrl)
			: baseUrlOverride;
		string url = effectiveBase.TrimEnd('/') + path;
		using var request = new HttpRequestMessage(method, url);
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		request.Headers.UserAgent.ParseAdd($"MarketMobile-Godot/{OS.GetName()}");

		if (!string.IsNullOrWhiteSpace(idempotencyKey))
		{
			request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey.Trim());
		}

		if (withAuth && !string.IsNullOrWhiteSpace(AccessToken))
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
		}

		if (body != null)
		{
			string json = JsonSerializer.Serialize(body, JsonOptions);
			request.Content = new StringContent(json, Encoding.UTF8, "application/json");
		}

		try
		{
			using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(5, timeoutSeconds)));
			using HttpResponseMessage response = await _http.SendAsync(request, cts.Token);
			NotifyNetworkReachable();
			int statusCode = (int)response.StatusCode;
			string rawText = await response.Content.ReadAsStringAsync(cts.Token);

			ApiEnvelope<T> envelope = null;
			if (!string.IsNullOrWhiteSpace(rawText))
			{
				try
				{
					envelope = JsonSerializer.Deserialize<ApiEnvelope<T>>(rawText, JsonOptions);
				}
				catch (Exception parseEx)
				{
					GD.PushWarning($"[ApiClient] Không parse được JSON từ {path} (HTTP {statusCode}): {parseEx.Message}");
				}
			}

			if (response.IsSuccessStatusCode && envelope != null && envelope.Success)
			{
				return new ApiResult<T>
				{
					Success = true,
					StatusCode = statusCode,
					Message = envelope.Message ?? string.Empty,
					Data = envelope.Data
				};
			}

			string errMsg = ExtractErrorMessage(envelope, statusCode);
			return new ApiResult<T>
			{
				Success = false,
				StatusCode = statusCode,
				Message = errMsg
			};
		}
		catch (TaskCanceledException)
		{
			string msg = AllowCustomServerConfig
				? $"Hết thời gian kết nối tới máy chủ ({effectiveBase})."
				: "Máy chủ phản hồi chậm hoặc đang khởi động, vui lòng thử lại sau giây lát!";
			NotifyNetworkOffline(msg);
			return new ApiResult<T>
			{
				Success = false,
				StatusCode = 0,
				IsNetworkError = true,
				Message = msg
			};
		}
		catch (HttpRequestException ex)
		{
			GD.PushWarning($"[ApiClient] Lỗi mạng tới {url}: {ex.Message}");
			string msg = AllowCustomServerConfig
				? $"Không kết nối được tới máy chủ ({effectiveBase}). Kiểm tra kết nối mạng hoặc đổi địa chỉ máy chủ."
				: "Không kết nối được tới máy chủ. Vui lòng kiểm tra kết nối Internet và thử lại!";
			NotifyNetworkOffline(msg);
			return new ApiResult<T>
			{
				Success = false,
				StatusCode = 0,
				IsNetworkError = true,
				Message = msg
			};
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[ApiClient] Lỗi không mong muốn khi gọi {url}: {ex.Message}");
			string msg = "Lỗi kết nối máy chủ, vui lòng thử lại!";
			NotifyNetworkOffline(msg);
			return new ApiResult<T>
			{
				Success = false,
				StatusCode = 0,
				IsNetworkError = true,
				Message = msg
			};
		}
	}

	private void NotifyNetworkOffline(string message)
	{
		_isCurrentlyOffline = true;
		CallDeferred(MethodName.EmitNetworkOfflineDeferred, message ?? string.Empty);
	}

	private void NotifyNetworkReachable()
	{
		if (!_isCurrentlyOffline) return;
		_isCurrentlyOffline = false;
		CallDeferred(MethodName.EmitNetworkRecoveredDeferred);
	}

	private void EmitNetworkOfflineDeferred(string message)
	{
		NetworkErrorOccurred?.Invoke(message);
	}

	private void EmitNetworkRecoveredDeferred()
	{
		NetworkRecovered?.Invoke();
	}

	/// <summary>
	/// Kiểm tra nhanh kết nối tới máy chủ khi người chơi bấm nút "Thử lại" trên thanh báo mạng.
	/// </summary>
	public async Task<bool> CheckConnectivityAsync()
	{
		string url = EffectiveBaseUrl + "/health";
		try
		{
			using var request = new HttpRequestMessage(HttpMethod.Get, url);
			using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
			using var response = await _http.SendAsync(request, cts.Token);
			NotifyNetworkReachable();
			return true;
		}
		catch
		{
			NotifyNetworkOffline("Vẫn chưa kết nối được tới máy chủ. Kiểm tra Wi-Fi/4G rồi thử lại!");
			return false;
		}
	}

	private static string ExtractErrorMessage<T>(ApiEnvelope<T> envelope, int statusCode)
	{
		if (envelope != null)
		{
			var fieldErrors = envelope.Errors ?? envelope.Error;
			if (fieldErrors != null && fieldErrors.Count > 0 && !string.IsNullOrWhiteSpace(fieldErrors[0].Message))
			{
				return fieldErrors[0].Message;
			}
			if (!string.IsNullOrWhiteSpace(envelope.Message))
			{
				return envelope.Message;
			}
		}

		return statusCode switch
		{
			(int)HttpStatusCode.BadRequest => "Thông tin chưa hợp lệ!",
			(int)HttpStatusCode.Unauthorized => "Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại!",
			(int)HttpStatusCode.Forbidden => "Tài khoản không có quyền thực hiện thao tác này!",
			(int)HttpStatusCode.NotFound => "Không tìm thấy dữ liệu yêu cầu!",
			(int)HttpStatusCode.Conflict => "Dữ liệu đã tồn tại!",
			(int)HttpStatusCode.TooManyRequests => "Bạn thao tác quá nhanh, vui lòng thử lại sau ít phút!",
			502 or 503 or 504 => "Hệ thống đang bận hoặc bảo trì, vui lòng thử lại sau!",
			_ => "Có trục trặc kết nối tạm thời, vui lòng thử lại!"
		};
	}

	private void ApplyAuthTokens(AuthResponseDataDto data)
	{
		if (!string.IsNullOrWhiteSpace(data.AccessToken)) AccessToken = data.AccessToken;
		if (!string.IsNullOrWhiteSpace(data.RefreshToken)) RefreshToken = data.RefreshToken;
		if (data.User != null)
		{
			if (!string.IsNullOrWhiteSpace(data.User.Id)) CurrentUserId = data.User.Id;
			if (!string.IsNullOrWhiteSpace(data.User.Username))
			{
				CurrentUsername = data.User.Username;
				LastUsername = data.User.Username;
			}
			else if (data.User.HasGoogleLinked == true)
			{
				CurrentUsername = string.Empty;
			}
			if (data.User.HasPassword.HasValue) CurrentUserHasPassword = data.User.HasPassword.Value;
			if (data.User.HasGoogleLinked.HasValue) CurrentUserHasGoogleLinked = data.User.HasGoogleLinked.Value;
		}
		SaveSessionToDisk();
	}

	private static string NormalizeBaseUrl(string url)
	{
		string trimmed = (url ?? string.Empty).Trim().TrimEnd('/');
		if (string.IsNullOrEmpty(trimmed)) return string.Empty;
		if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
			&& !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			bool looksLocal = trimmed.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)
				|| trimmed.StartsWith("127.", StringComparison.Ordinal)
				|| trimmed.StartsWith("192.168.", StringComparison.Ordinal)
				|| trimmed.StartsWith("10.", StringComparison.Ordinal)
				|| trimmed.StartsWith("172.", StringComparison.Ordinal);
			trimmed = (looksLocal ? "http://" : "https://") + trimmed;
		}
		return trimmed;
	}

	private void LoadSessionFromDisk()
	{
		if (!FileAccess.FileExists(SessionFilePath))
		{
			BaseUrl = ProductionBaseUrl;
			return;
		}
		try
		{
			using var file = FileAccess.Open(SessionFilePath, FileAccess.ModeFlags.Read);
			string json = file?.GetAsText();
			if (string.IsNullOrWhiteSpace(json)) return;

			var dto = JsonSerializer.Deserialize<AuthSessionDto>(json, JsonOptions);
			if (dto == null) return;

			bool migratedUrl = false;
			if (!AllowCustomServerConfig)
			{
				BaseUrl = ProductionBaseUrl;
			}
			else if (dto.UrlConfigVersion < CurrentUrlConfigVersion)
			{
				// Di trú 1 lần từ cấu hình local/LAN cũ sang máy chủ Cloud Render mặc định
				BaseUrl = ProductionBaseUrl;
				migratedUrl = true;
			}
			else
			{
				string normalized = NormalizeBaseUrl(dto.BaseUrl);
				BaseUrl = string.IsNullOrEmpty(normalized) ? ProductionBaseUrl : normalized;
			}

			AccessToken = dto.AccessToken ?? string.Empty;
			RefreshToken = dto.RefreshToken ?? string.Empty;
			CurrentUserId = dto.UserId ?? string.Empty;
			CurrentUsername = dto.Username ?? string.Empty;
			LastUsername = !string.IsNullOrWhiteSpace(dto.LastUsername) ? dto.LastUsername : CurrentUsername;
			CurrentUserHasPassword = dto.HasPassword;
			CurrentUserHasGoogleLinked = dto.HasGoogleLinked;

			if (migratedUrl)
			{
				SaveSessionToDisk();
			}
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[ApiClient] Không đọc được auth_session.json: {ex.Message}");
		}
	}

	private void SaveSessionToDisk()
	{
		try
		{
			var dto = new AuthSessionDto
			{
				UrlConfigVersion = CurrentUrlConfigVersion,
				BaseUrl = AllowCustomServerConfig ? BaseUrl : ProductionBaseUrl,
				AccessToken = AccessToken,
				RefreshToken = RefreshToken,
				UserId = CurrentUserId,
				Username = CurrentUsername,
				LastUsername = !string.IsNullOrWhiteSpace(LastUsername) ? LastUsername : CurrentUsername,
				HasPassword = CurrentUserHasPassword,
				HasGoogleLinked = CurrentUserHasGoogleLinked
			};
			string json = JsonSerializer.Serialize(dto, JsonOptions);
			using var file = FileAccess.Open(SessionFilePath, FileAccess.ModeFlags.Write);
			file?.StoreString(json);
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[ApiClient] Không lưu được auth_session.json: {ex.Message}");
		}
	}
}
