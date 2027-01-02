using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace MarketMobile.Core;

public enum CurrencyType
{
    Gold,
    Rau
}

public enum GachaRarity
{
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary
}

public sealed class GachaRewardResult
{
    public string Name { get; set; }
    public string AmountText { get; set; }
    public string IconPath { get; set; }
    public Color IconTint { get; set; } = Colors.White;
    public GachaRarity Rarity { get; set; } = GachaRarity.Common;
    public string Note { get; set; } = "";
}

public enum TradeAssetType
{
    Item,
    Gold,
    Rau
}

public enum OnboardingStage
{
    NotStarted = 0,
    BattleDoneNeedDailyLogin = 1,
    DailyLoginDoneNeedGacha = 2,
    Completed = 3
}

public class MarketTradeListing
{
    public string Id { get; set; }
    public string SellerName { get; set; }
    public bool IsPlayerOwned { get; set; }
    public TradeAssetType GiveType { get; set; }
    public string GiveItemId { get; set; }
    public int GiveAmount { get; set; }
    public TradeAssetType ReceiveType { get; set; }
    public string ReceiveItemId { get; set; }
    public int ReceiveAmount { get; set; }
}

public class CharacterProfile
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Role { get; set; }
    public int Damage { get; set; }
    public int Health { get; set; }
    public int Defense { get; set; }
    public int DamageLevel { get; set; } = 0;
    public int HealthLevel { get; set; } = 0;
    public int DefenseLevel { get; set; } = 0;
    public int Price { get; set; }
    public CurrencyType Currency { get; set; } = CurrencyType.Gold;
    public int AltPrice { get; set; } = 0;
    public CurrencyType AltCurrency { get; set; } = CurrencyType.Rau;
    public bool IsUnlocked { get; set; }
    public Color Tint { get; set; } = Colors.White;
    public int RedRadishCost { get; set; } = 0;
    public int WhiteRadishCost { get; set; } = 0;
    public float DeployCooldownSeconds { get; set; } = 2.0f;

    public int UpgradeLevel => 1 + Math.Max(Math.Max(0, DamageLevel), Math.Max(Math.Max(0, HealthLevel), Math.Max(0, DefenseLevel)));
}

/// <summary>
/// Autoload quản lý dữ liệu người chơi dùng chung giữa các màn hình và lưu xuống user://save_data.json.
/// </summary>
public partial class PlayerDataManager : Node
{
    public static PlayerDataManager Instance { get; private set; }

    [Signal]
    public delegate void CurrenciesChangedEventHandler(int coins, int rau);

    [Signal]
    public delegate void SelectedCharacterChangedEventHandler(int charIndex);

    [Signal]
    public delegate void InventoryChangedEventHandler();

    [Signal]
    public delegate void GachaStateChangedEventHandler(int tickets, int pityCount);

    [Signal]
    public delegate void MatchConfigChangedEventHandler();

    [Signal]
    public delegate void ProfileChangedEventHandler(string playerName, int avatarStyleIndex);

    [Signal]
    public delegate void SeasonRewardsChangedEventHandler();

    [Signal]
    public delegate void DailyLoginChangedEventHandler(int claimedDays, bool canClaimToday);

    [Signal]
    public delegate void RedDotSettingChangedEventHandler(bool enabled);

    [Signal]
    public delegate void PushNotificationSettingChangedEventHandler(bool enabled);

    [Signal]
    public delegate void PrivacySettingsChangedEventHandler();

    [Signal]
    public delegate void GameplaySettingsChangedEventHandler();

    [Signal]
    public delegate void OnboardingStageChangedEventHandler(int stage);

    private const string SaveFilePath = "user://save_data.json";
    private const string DefaultPlayerName = "Nguyễn Văn A";
    private const string DefaultPlayerId = "123467";
    private const int DefaultCoins = 123456;
    private const int DefaultRau = 123456;
    private const int DefaultGachaTickets = 5;

    public const string RenameCardItemId = "item_the_doi_ten";
    public const int TicketPriceGold = 300;
    public const int TicketPriceRau = 20;
    public const int GachaPityLimit = 50;
    public const int GachaMilestoneMax = 30;
    public const int DamagePerUpgradeLevel = 5;
    public const int HealthPerUpgradeLevel = 10;
    public const int DefensePerUpgradeLevel = 5;
    public const int MaxCombatStatValue = 100;
    public static readonly int[] GachaMilestoneTargets = { 1, 5, 10, 15, 30 };

    public string PlayerName { get; private set; } = DefaultPlayerName;
    public string PlayerId { get; private set; } = DefaultPlayerId;
    public string ServerUserId { get; private set; } = string.Empty;
    public bool IsOnlineSession { get; private set; } = false;
    public bool HasServerBootstrap { get; private set; } = false;
    public BootstrapDataDto ServerBootstrap { get; private set; }
    public int EffectiveTicketPriceGold { get; private set; } = TicketPriceGold;
    public int EffectiveTicketPriceRau { get; private set; } = TicketPriceRau;
    public int EffectiveGachaPityLimit { get; private set; } = GachaPityLimit;
    public int EffectiveRankRequiredLevel { get; private set; } = RankRequiredLevel;
    public int AvatarStyleIndex { get; private set; } = 0;
    public int AvatarFrameIndex { get; private set; } = 0;
    public int PlayerLevel { get; private set; } = 12;
    public int PlayerExp { get; private set; } = 1450;
    public int PlayerExpToNextLevel => 500 + PlayerLevel * 125;
    public int CurrentSeasonRankIndex { get; private set; } = 3; // 0..6 (mẫu: Ngọc Bích)
    public int CurrentRankPoints { get; private set; } = 1850;
    public int HighestRankIndex { get; private set; } = 6;       // 0..6 (mẫu: Thách Đấu)
    public int TotalMatches { get; private set; } = 48;
    public int TotalWins { get; private set; } = 33;
    public float WinRatePercent => TotalMatches > 0 ? (TotalWins * 100f) / TotalMatches : 0f;
    public int Coins { get; private set; } = DefaultCoins;
    public int Rau { get; private set; } = DefaultRau;
    public int GachaTickets { get; private set; } = DefaultGachaTickets;
    public int GachaPityCount { get; private set; } = 0;
    public int GachaMilestoneProgress { get; private set; } = 0;
    public int SelectedCharacterIndex { get; private set; } = 0;
    public bool IsHatUnlocked { get; private set; } = false;
    public int EquippedSkinIndex { get; private set; } = 0;
    public string EquippedShopSkinId { get; private set; } = "outfit_default";
    public const int RankRequiredLevel = 10;

    public bool HasClaimedStarterShopGift { get; private set; } = false;
    public bool HasReceivedInventoryStarterGift { get; private set; } = false;
    public bool HasReceivedLuckBagGift { get; private set; } = false;
    public bool HasReceivedRenameCardGift { get; private set; } = false;
    public bool HasReceivedBattleBoostersGift { get; private set; } = false;
    public bool HasClaimedFirstWinHero { get; private set; } = false;
    public string LastFirstWinDateKey { get; private set; } = string.Empty;
    public int RenameCardCount => GetItemQuantity(RenameCardItemId);

    /// <summary>
    /// Cờ đánh dấu tài khoản vừa đăng ký cần mở modal đặt tên trong game ngay khi vào Sảnh.
    /// </summary>
    public bool PendingInitialNameSetup { get; set; } = false;
    public bool NeedsInitialNameSetup { get; private set; } = false;
    public bool ShowRedDotReminders { get; private set; } = true;
    public bool PushNotificationsEnabled { get; private set; } = true;
    public bool HasPromptedNotificationPermission { get; private set; } = false;
    public bool PrivacyPublicProfile { get; private set; } = true;
    public bool PrivacyShowMatchHistory { get; private set; } = true;
    public bool PrivacyShowRankStats { get; private set; } = true;
    public bool PrivacyShowCharacters { get; private set; } = true;
    public bool PrivacyAllowFriendRequests { get; private set; } = true;

    // Cài đặt Cách chơi / Chiến đấu (lưu cục bộ user://save_data.json)
    // 0 = Đánh dọc đường (Attack-Move có dây xích bám lane), 1 = Thông minh (mặc định chuẩn MOBA/RTS), 2 = Đâm thẳng (Siege Rush chống chết vô ích)
    public int PinTargetBehaviorMode { get; private set; } = 1;
    public bool PinTargetIgnoreMidRouteEnemies { get; private set; } = false;
    public bool DragDeployPinsTarget { get; private set; } = false;
    public bool ShowPinnedTargetMarker { get; private set; } = true;
    public bool ShowFloatingDamageNumbers { get; private set; } = true;
    public bool CompactUnitOverheadUi { get; private set; } = false;
    public bool ShowEdgeThreatAlerts { get; private set; } = true;
    public float CameraPanSensitivity { get; private set; } = 1.0f;
    public bool AutoTrackCombatCamera { get; private set; } = false;
    public bool ConfirmSurrenderDoubleTap { get; private set; } = true;
    public float BattleControlsOpacity { get; private set; } = 1.0f;

    public void SetAutoTrackCombatCamera(bool enabled)
    {
        if (AutoTrackCombatCamera == enabled) return;
        AutoTrackCombatCamera = enabled;
        SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetConfirmSurrenderDoubleTap(bool enabled)
    {
        if (ConfirmSurrenderDoubleTap == enabled) return;
        ConfirmSurrenderDoubleTap = enabled;
        SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetBattleControlsOpacity(float value, bool save = true)
    {
        float clamped = Mathf.Clamp(value, 0.55f, 1.0f);
        if (Mathf.IsEqualApprox(BattleControlsOpacity, clamped))
        {
            if (save) SaveToDisk();
            return;
        }
        BattleControlsOpacity = clamped;
        if (save) SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetPinTargetBehaviorMode(int mode)
    {
        int clamped = Mathf.Clamp(mode, 0, 2);
        bool ignoreFlag = clamped == 2;
        if (PinTargetBehaviorMode == clamped && PinTargetIgnoreMidRouteEnemies == ignoreFlag) return;
        PinTargetBehaviorMode = clamped;
        PinTargetIgnoreMidRouteEnemies = ignoreFlag;
        SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetPinTargetIgnoreMidRouteEnemies(bool enabled)
    {
        SetPinTargetBehaviorMode(enabled ? 2 : 0);
    }

    public void SetDragDeployPinsTarget(bool enabled)
    {
        if (DragDeployPinsTarget == enabled) return;
        DragDeployPinsTarget = enabled;
        SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetShowPinnedTargetMarker(bool enabled)
    {
        if (ShowPinnedTargetMarker == enabled) return;
        ShowPinnedTargetMarker = enabled;
        SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetShowFloatingDamageNumbers(bool enabled)
    {
        if (ShowFloatingDamageNumbers == enabled) return;
        ShowFloatingDamageNumbers = enabled;
        SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetCompactUnitOverheadUi(bool enabled)
    {
        if (CompactUnitOverheadUi == enabled) return;
        CompactUnitOverheadUi = enabled;
        SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetShowEdgeThreatAlerts(bool enabled)
    {
        if (ShowEdgeThreatAlerts == enabled) return;
        ShowEdgeThreatAlerts = enabled;
        SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public void SetCameraPanSensitivity(float value, bool save = true)
    {
        float clamped = Mathf.Clamp(value, 0.6f, 1.8f);
        if (Mathf.IsEqualApprox(CameraPanSensitivity, clamped))
        {
            if (save) SaveToDisk();
            return;
        }
        CameraPanSensitivity = clamped;
        if (save) SaveToDisk();
        EmitSignal(SignalName.GameplaySettingsChanged);
    }

    public PrivacySettingsDto GetPrivacySettingsDto() => new()
    {
        PublicProfile = PrivacyPublicProfile,
        ShowMatchHistory = PrivacyShowMatchHistory,
        ShowRankStats = PrivacyShowRankStats,
        ShowCharacters = PrivacyShowCharacters,
        AllowFriendRequests = PrivacyAllowFriendRequests
    };

    public void SetPrivacySettings(
        bool publicProfile,
        bool showMatchHistory,
        bool showRankStats,
        bool showCharacters,
        bool allowFriendRequests,
        bool syncToServer = true)
    {
        bool changed =
            PrivacyPublicProfile != publicProfile ||
            PrivacyShowMatchHistory != showMatchHistory ||
            PrivacyShowRankStats != showRankStats ||
            PrivacyShowCharacters != showCharacters ||
            PrivacyAllowFriendRequests != allowFriendRequests;

        PrivacyPublicProfile = publicProfile;
        PrivacyShowMatchHistory = showMatchHistory;
        PrivacyShowRankStats = showRankStats;
        PrivacyShowCharacters = showCharacters;
        PrivacyAllowFriendRequests = allowFriendRequests;

        if (!changed) return;

        SaveToDisk();
        EmitSignal(SignalName.PrivacySettingsChanged);

        if (syncToServer && IsOnlineSession && ApiClient.Instance != null)
        {
            _ = SyncPrivacySettingsToServerAsync(GetPrivacySettingsDto());
        }
    }

    private async Task SyncPrivacySettingsToServerAsync(PrivacySettingsDto dto)
    {
        var api = ApiClient.Instance;
        if (api == null) return;
        var res = await api.UpdatePrivacySettingsAsync(dto);
        if (!res.Success)
        {
            GD.PushWarning($"[PlayerDataManager] Đồng bộ quyền riêng tư thất bại: {res.Message}");
        }
    }

    public void SetShowRedDotReminders(bool enabled)
    {
        if (ShowRedDotReminders == enabled) return;
        ShowRedDotReminders = enabled;
        SaveToDisk();
        EmitSignal(SignalName.RedDotSettingChanged, enabled);
    }

    public void SetPushNotificationsEnabled(bool enabled)
    {
        if (PushNotificationsEnabled == enabled) return;
        PushNotificationsEnabled = enabled;
        SaveToDisk();
        EmitSignal(SignalName.PushNotificationSettingChanged, enabled);
    }

    public void MarkNotificationPermissionPrompted()
    {
        if (HasPromptedNotificationPermission) return;
        HasPromptedNotificationPermission = true;
        SaveToDisk();
    }

    public int GetUnopenedGiftBagCount()
    {
        int total = 0;
        foreach (var bag in GameCatalog.GiftBags)
        {
            total += GetItemQuantity(bag.Id);
        }
        return total;
    }

    /// <summary>
    /// Trạng thái chuỗi điểm danh 14 ngày (theo múi giờ Việt Nam UTC+7).
    /// </summary>
    public int DailyLoginClaimedDays { get; private set; } = 0;
    public string DailyLoginLastClaimDate { get; private set; } = string.Empty;
    public bool CanClaimDailyLoginToday =>
        DailyLoginClaimedDays < DailyLoginCatalog.TotalDays &&
        !string.Equals(DailyLoginLastClaimDate, GetTodayVnDateKey(), StringComparison.Ordinal);
    public int NextDailyLoginDay =>
        DailyLoginClaimedDays < DailyLoginCatalog.TotalDays
            ? DailyLoginClaimedDays + 1
            : DailyLoginCatalog.TotalDays;

    public bool IsRankedUnlocked => PlayerLevel >= EffectiveRankRequiredLevel;
    public bool SquadCharSlot4Claimed { get; private set; } = false;
    public bool SquadCharSlot5Claimed { get; private set; } = false;
    public bool SquadItemSlot4Claimed { get; private set; } = false;

    public bool IsPrepCharSlotUnlocked(int slotIndex0Based)
    {
        if (slotIndex0Based < 3) return true;
        if (slotIndex0Based == 3) return SquadCharSlot4Claimed || PlayerLevel >= 15 || TotalWins >= 10;
        if (slotIndex0Based == 4) return SquadCharSlot5Claimed || Mathf.Max(CurrentSeasonRankIndex, HighestRankIndex) >= 3 || TotalWins >= 25;
        return false;
    }

    public bool IsPrepItemSlotUnlocked(int slotIndex0Based)
    {
        if (slotIndex0Based < 3) return true;
        if (slotIndex0Based == 3) return SquadItemSlot4Claimed || PlayerLevel >= 12 || GetOwnedCharacterCount() >= 4;
        return false;
    }

    public int GetOwnedCharacterCount()
    {
        if (_characters == null) return 0;
        int count = 0;
        for (int i = 0; i < _characters.Length; i++)
        {
            if (_characters[i] != null && _characters[i].IsUnlocked) count++;
        }
        return count;
    }

    public int UnlockedPrepCharSlotCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < 5; i++)
            {
                if (IsPrepCharSlotUnlocked(i)) count++;
            }
            return count;
        }
    }

    public int UnlockedPrepItemSlotCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < 4; i++)
            {
                if (IsPrepItemSlotUnlocked(i)) count++;
            }
            return count;
        }
    }

    public void RefreshSquadSlotUnlocks()
    {
        if (PlayerLevel >= 15 || TotalWins >= 10) SquadCharSlot4Claimed = true;
        if (Mathf.Max(CurrentSeasonRankIndex, HighestRankIndex) >= 3 || TotalWins >= 25) SquadCharSlot5Claimed = true;
        if (PlayerLevel >= 12 || GetOwnedCharacterCount() >= 4) SquadItemSlot4Claimed = true;
    }
    public bool HasPendingDuoRematch { get; private set; } = false;
    public string PendingDuoRematchTeammateId { get; private set; } = string.Empty;
    public string PendingDuoRematchTeammateName { get; private set; } = string.Empty;
    public string PendingDuoRematchMapId { get; private set; } = string.Empty;
    public PlayMatchType PendingDuoRematchPlayType { get; private set; } = PlayMatchType.Normal;

    public PlayMatchType SelectedPlayType { get; private set; } = PlayMatchType.Normal;
    public TeamMode SelectedTeamMode { get; private set; } = TeamMode.Solo1v1;
    public string SelectedMapId { get; private set; } = "map_cho_dau_moi";
    public BotDifficulty SelectedBotDifficulty { get; private set; } = BotDifficulty.Easy;
    public int CustomSpectatorCount { get; private set; } = 2;
    public int CustomMatchMinutes { get; private set; } = 5; // 0 = Không giới hạn
    public int CustomStartingRedRadish { get; private set; } = 0; // -1 = Không giới hạn
    public int CustomStartingWhiteRadish { get; private set; } = 0; // -1 = Không giới hạn
    public bool CustomAllowConsumables { get; private set; } = true;
    public bool CustomIsPrivate { get; private set; } = false;

    public bool CustomUnlimitedRedRadish => CustomStartingRedRadish < 0;
    public bool CustomUnlimitedWhiteRadish => CustomStartingWhiteRadish < 0;

    /// <summary>
    /// Tab đích tạm thời khi chuyển sang shop_screen (0=Nhân vật, 1=Vật phẩm, 2=Trang phục, 3=Chợ phiên).
    /// </summary>
    public int PendingShopTabIndex { get; set; } = -1;

    /// <summary>
    /// Nhân vật cần mở xem trước khi chuyển sang character_screen từ Cửa hàng.
    /// </summary>
    public int PendingPreviewCharacterIndex { get; set; } = -1;

    /// <summary>
    /// Khi true, lobby_screen sẽ tự mở popup Cài đặt ngay khi _Ready().
    /// </summary>
    public bool PendingOpenSettings { get; set; } = false;

    /// <summary>
    /// Khi true, lobby_screen sẽ tự mở tab Túi đồ (tab 4) ngay khi _Ready().
    /// </summary>
    public bool PendingOpenInventory { get; set; } = false;

    /// <summary>
    /// Đánh dấu trận đấu kế tiếp sẽ chạy hướng dẫn thực chiến 1v1 tương tác.
    /// </summary>
    public bool PendingTutorialBattleMatch { get; set; } = false;

    /// <summary>
    /// Cho phép xem lại trọn bộ hướng dẫn từ đầu mà không bị chặn bởi TotalMatches > 0.
    /// </summary>
    public bool IsReplayingOnboarding { get; set; } = false;

    private readonly Dictionary<string, int> _onboardingStagesByAccount = new(StringComparer.OrdinalIgnoreCase);

    private string GetOnboardingAccountKey()
    {
        if (!string.IsNullOrWhiteSpace(ServerUserId)) return $"u:{ServerUserId.Trim()}";
        return $"local:{(string.IsNullOrWhiteSpace(PlayerId) ? DefaultPlayerId : PlayerId.Trim())}";
    }

    public OnboardingStage CurrentOnboardingStage
    {
        get
        {
            string key = GetOnboardingAccountKey();
            if (_onboardingStagesByAccount.TryGetValue(key, out int raw) && Enum.IsDefined(typeof(OnboardingStage), raw))
            {
                return (OnboardingStage)raw;
            }
            // Tài khoản cũ đã có lịch sử đấu (nâng cấp từ V1) mặc định bỏ qua hướng dẫn lần đầu để không làm phiền
            return TotalMatches > 0 ? OnboardingStage.Completed : OnboardingStage.NotStarted;
        }
    }

    public bool NeedsAnyOnboarding => CurrentOnboardingStage != OnboardingStage.Completed;

    public void SetOnboardingStage(OnboardingStage stage, bool save = true)
    {
        string key = GetOnboardingAccountKey();
        int val = (int)stage;
        if (_onboardingStagesByAccount.TryGetValue(key, out int prev) && prev == val)
        {
            if (stage == OnboardingStage.Completed)
            {
                PendingTutorialBattleMatch = false;
                IsReplayingOnboarding = false;
            }
            return;
        }
        _onboardingStagesByAccount[key] = val;
        if (stage == OnboardingStage.Completed)
        {
            PendingTutorialBattleMatch = false;
            IsReplayingOnboarding = false;
        }
        if (save) SaveToDisk();
        EmitSignal(SignalName.OnboardingStageChanged, val);
    }

    public void SkipOnboarding()
    {
        PendingTutorialBattleMatch = false;
        IsReplayingOnboarding = false;
        SetOnboardingStage(OnboardingStage.Completed);
    }

    public void RestartOnboardingFromStart()
    {
        IsReplayingOnboarding = true;
        PendingTutorialBattleMatch = false;
        SetOnboardingStage(OnboardingStage.NotStarted);
    }

    /// <summary>
    /// Chuẩn bị đội hình & cấu hình trận hướng dẫn 1v1 Đấu Bot (Dễ) trên bản đồ Chợ đầu mối (map_1.tscn).
    /// </summary>
    public void PrepareTutorialBattleMatch()
    {
        var charIndices = new List<int>();
        if (_characters != null)
        {
            // Luôn đặt Bà Bảy (Id=0) ở ô đầu tiên để khớp bước 1 hướng dẫn gọi quân
            for (int i = 0; i < _characters.Length; i++)
            {
                if (_characters[i].Id == 0 && _characters[i].IsUnlocked)
                {
                    charIndices.Add(i);
                    break;
                }
            }
            for (int i = 0; i < _characters.Length && charIndices.Count < 3; i++)
            {
                if (_characters[i].IsUnlocked && !charIndices.Contains(i))
                {
                    charIndices.Add(i);
                }
            }
        }
        if (charIndices.Count == 0) charIndices.Add(0);

        var itemIds = new List<string>();
        foreach (var item in GameCatalog.Consumables)
        {
            if (itemIds.Count >= 3) break;
            if (item == null || string.IsNullOrWhiteSpace(item.Id)) continue;
            if (item.Id == RenameCardItemId || item.Id.StartsWith("gift_", StringComparison.OrdinalIgnoreCase)) continue;
            if (GetItemQuantity(item.Id) >= 1)
            {
                itemIds.Add(item.Id);
            }
        }

        SelectedPlayType = PlayMatchType.Bot;
        SelectedTeamMode = TeamMode.Solo1v1;
        SelectedMapId = GameCatalog.Default1v1MapId;
        SelectedBotDifficulty = BotDifficulty.Easy;
        ActiveMatchCharacterIndices = charIndices.ToArray();
        ActiveMatchItemIds = itemIds.ToArray();
        ActiveMatchScenePath = GameCatalog.GetScenePathForMode(GameCatalog.Default1v1MapId, TeamMode.Solo1v1);
        PendingTutorialBattleMatch = true;
        EmitSignal(SignalName.MatchConfigChanged);
        SaveToDisk();
    }

    /// <summary>
    /// Dữ liệu đội hình & bản đồ của trận sắp vào (truyền từ PreMatchPrepScreen sang MatchLoadingScreen và Map).
    /// </summary>
    public int[] ActiveMatchCharacterIndices { get; set; } = new[] { 0 };
    public string[] ActiveMatchItemIds { get; set; } = System.Array.Empty<string>();
    public string ActiveMatchScenePath { get; set; } = "res://scenes/gameplay/map_01_market_village.tscn";
    public string ActiveServerMatchId { get; set; } = string.Empty;

    private CharacterProfile[] _characters;
    private readonly Dictionary<int, BootstrapCharacterDto> _serverCharacterCatalog = new();
    private readonly Dictionary<string, int> _itemQuantities = new();
    private readonly List<string> _recentItemIds = new();
    private readonly HashSet<string> _unlockedExtraSkins = new();
    private readonly HashSet<int> _claimedGachaMilestones = new();
    private readonly HashSet<int> _claimedSeasonRankRewards = new();
    private readonly HashSet<string> _redeemedGiftcodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _preConsumedOnlineMatchItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<MarketTradeListing> _playerMarketListings = new();
    private string _lastAppliedFinishedMatchId = string.Empty;
    private bool _realtimeBattleHooked = false;

    public bool IsMatchItemPreConsumedByServer(string itemId) =>
        !string.IsNullOrEmpty(itemId) && _preConsumedOnlineMatchItems.Contains(itemId);

    public void ClearPreConsumedOnlineMatchItems() => _preConsumedOnlineMatchItems.Clear();

    public void MarkOnlineMatchItemsPreConsumed(IEnumerable<string> itemIds)
    {
        _preConsumedOnlineMatchItems.Clear();
        if (itemIds == null) return;
        bool inventoryChanged = false;
        foreach (string rawId in itemIds)
        {
            if (string.IsNullOrWhiteSpace(rawId)) continue;
            string id = rawId.Trim();
            if (!_preConsumedOnlineMatchItems.Add(id)) continue;
            if (!id.StartsWith("gift_", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(id, RenameCardItemId, StringComparison.OrdinalIgnoreCase)
                && _itemQuantities.TryGetValue(id, out int curQty) && curQty > 0)
            {
                _itemQuantities[id] = curQty - 1;
                inventoryChanged = true;
            }
        }
        if (inventoryChanged)
        {
            EmitSignal(SignalName.InventoryChanged);
        }
    }

    public bool HasClaimedGiftcode(string code) =>
        !string.IsNullOrWhiteSpace(code) && _redeemedGiftcodes.Contains(code.Trim().ToUpperInvariant());
    public CharacterProfile[] Characters => _characters;
    public IReadOnlyList<MarketTradeListing> PlayerMarketListings => _playerMarketListings;
    public IReadOnlyDictionary<string, int> ItemQuantities => _itemQuantities;
    public IReadOnlyList<string> RecentItemIds => _recentItemIds;

    public CharacterProfile ActiveCharacter =>
        _characters != null && SelectedCharacterIndex >= 0 && SelectedCharacterIndex < _characters.Length
            ? _characters[SelectedCharacterIndex]
            : null;

    private class SaveDataDto
    {
        public string PlayerName { get; set; } = DefaultPlayerName;
        public string PlayerId { get; set; } = DefaultPlayerId;
        public int AvatarStyleIndex { get; set; } = 0;
        public int AvatarFrameIndex { get; set; } = 0;
        public int PlayerLevel { get; set; } = 12;
        public int PlayerExp { get; set; } = 1450;
        public int CurrentSeasonRankIndex { get; set; } = 3;
        public int CurrentRankPoints { get; set; } = 1850;
        public int HighestRankIndex { get; set; } = 6;
        public int TotalMatches { get; set; } = 48;
        public int TotalWins { get; set; } = 33;
        public int Coins { get; set; } = DefaultCoins;
        public int Rau { get; set; } = DefaultRau;
        public int GachaTickets { get; set; } = DefaultGachaTickets;
        public int GachaPityCount { get; set; } = 0;
        public int GachaMilestoneProgress { get; set; } = 0;
        public List<int> ClaimedGachaMilestones { get; set; } = new();
        public List<int> ClaimedSeasonRankRewards { get; set; } = new();
        public int SelectedCharacterIndex { get; set; } = 0;
        public bool IsHatUnlocked { get; set; } = false;
        public int EquippedSkinIndex { get; set; } = 0;
        public string EquippedShopSkinId { get; set; } = "outfit_default";
        public bool HasClaimedStarterShopGift { get; set; } = false;
        public bool HasReceivedInventoryStarterGift { get; set; } = false;
        public bool HasReceivedLuckBagGift { get; set; } = false;
        public bool HasReceivedRenameCardGift { get; set; } = false;
        public bool HasReceivedBattleBoostersGift { get; set; } = false;
        public bool HasClaimedFirstWinHero { get; set; } = false;
        public string LastFirstWinDateKey { get; set; } = string.Empty;
        public bool SquadCharSlot4Claimed { get; set; } = false;
        public bool SquadCharSlot5Claimed { get; set; } = false;
        public bool SquadItemSlot4Claimed { get; set; } = false;
        public int DailyLoginClaimedDays { get; set; } = 0;
        public string DailyLoginLastClaimDate { get; set; } = string.Empty;
        public int SelectedPlayType { get; set; } = 0;
        public int SelectedTeamMode { get; set; } = 0;
        public string SelectedMapId { get; set; } = "map_cho_dau_moi";
        public int SelectedBotDifficulty { get; set; } = 0;
        public int CustomSpectatorCount { get; set; } = 2;
        public int CustomMatchMinutes { get; set; } = 5;
        public int CustomStartingRedRadish { get; set; } = 0;
        public int CustomStartingWhiteRadish { get; set; } = 0;
        public bool CustomAllowConsumables { get; set; } = true;
        public bool CustomIsPrivate { get; set; } = false;
        public bool ShowRedDotReminders { get; set; } = true;
        public bool PushNotificationsEnabled { get; set; } = true;
        public bool HasPromptedNotificationPermission { get; set; } = false;
        public bool PrivacyPublicProfile { get; set; } = true;
        public bool PrivacyShowMatchHistory { get; set; } = true;
        public bool PrivacyShowRankStats { get; set; } = true;
        public bool PrivacyShowCharacters { get; set; } = true;
        public bool PrivacyAllowFriendRequests { get; set; } = true;
        public int PinTargetBehaviorMode { get; set; } = -1;
        public bool PinTargetIgnoreMidRouteEnemies { get; set; } = false;
        public bool DragDeployPinsTarget { get; set; } = false;
        public bool ShowPinnedTargetMarker { get; set; } = true;
        public bool ShowFloatingDamageNumbers { get; set; } = true;
        public bool CompactUnitOverheadUi { get; set; } = false;
        public bool ShowEdgeThreatAlerts { get; set; } = true;
        public float CameraPanSensitivity { get; set; } = 1.0f;
        public bool AutoTrackCombatCamera { get; set; } = false;
        public bool ConfirmSurrenderDoubleTap { get; set; } = true;
        public float BattleControlsOpacity { get; set; } = 1.0f;
        public Dictionary<string, int> OnboardingStagesByAccount { get; set; } = new();
        public Dictionary<string, int> Items { get; set; } = new();
        public List<string> RecentItems { get; set; } = new();
        public List<string> UnlockedExtraSkins { get; set; } = new();
        public List<MarketTradeListing> PlayerMarketListings { get; set; } = new();
        public List<CharacterSaveDto> Characters { get; set; } = new();
    }

    private class CharacterSaveDto
    {
        public int Id { get; set; }
        public int Damage { get; set; }
        public int Health { get; set; }
        public int Defense { get; set; }
        public bool IsUnlocked { get; set; }
    }

    public override void _EnterTree()
    {
        Instance = this;
        InitializeDefaults();
        LoadFromDisk();
    }

    public override void _Ready()
    {
        MarketMobile.Utils.MobileUiHelper.InstallGlobalMobileUx(this);
        CallDeferred(MethodName.HookRealtimeBattleEnded);
    }

    public override void _ExitTree()
    {
        UnhookRealtimeBattleEnded();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void HookRealtimeBattleEnded()
    {
        if (_realtimeBattleHooked) return;
        var rt = RealtimeMatchClient.Instance ?? GetNodeOrNull<RealtimeMatchClient>("/root/RealtimeMatchClient");
        if (rt == null) return;
        rt.BattleEnded += OnAutoloadRealtimeBattleEnded;
        _realtimeBattleHooked = true;
    }

    private void UnhookRealtimeBattleEnded()
    {
        if (!_realtimeBattleHooked) return;
        var rt = RealtimeMatchClient.Instance ?? GetNodeOrNull<RealtimeMatchClient>("/root/RealtimeMatchClient");
        if (rt != null)
        {
            rt.BattleEnded -= OnAutoloadRealtimeBattleEnded;
        }
        _realtimeBattleHooked = false;
    }

    private void OnAutoloadRealtimeBattleEnded(RealtimeBattleEndedDto ended)
    {
        if (ended == null) return;
        ApplyServerMatchFinished(ended.ToFinishMatchResultDto());
        var rt = RealtimeMatchClient.Instance;
        if (rt != null && !rt.IsBattleSceneAttached)
        {
            rt.ClearBattleState();
        }
    }

    public async Task SubmitBotMatchFinishAsync(string matchId, string resultStr, object summary = null)
    {
        var api = ApiClient.Instance;
        if (api == null || string.IsNullOrWhiteSpace(matchId)) return;

        var res = await api.FinishMatchAsync(matchId, resultStr, summary);
        if (!IsInstanceValid(this)) return;

        if (res.Success && res.Data != null)
        {
            ApplyServerMatchFinished(res.Data);
        }
        else
        {
            GD.PushWarning($"[PlayerDataManager] Không lưu được kết quả trận Bot {matchId}: {res.Message}");
        }
    }

    public static void GetExpectedMatchRewards(
        PlayMatchType playType,
        string result,
        out int coins,
        out int rau,
        out int exp,
        out int rp)
    {
        rau = 0;
        string key = (result ?? "lose").Trim().ToLowerInvariant();
        switch (playType)
        {
            case PlayMatchType.Bot:
                (coins, rau, exp, rp) = key switch
                {
                    "win" => (80, 3, 90, 0),
                    "draw" => (40, 0, 50, 0),
                    "lose" => (25, 0, 35, 0),
                    _ => (0, 0, 0, 0)
                };
                break;
            case PlayMatchType.Normal:
                (coins, rau, exp, rp) = key switch
                {
                    "win" => (150, 8, 160, 0),
                    "draw" => (75, 2, 80, 0),
                    "lose" => (50, 0, 60, 0),
                    _ => (0, 0, 0, 0)
                };
                break;
            case PlayMatchType.Ranked:
                (coins, rau, exp, rp) = key switch
                {
                    "win" => (220, 15, 220, 35),
                    "draw" => (100, 4, 100, 5),
                    "lose" => (60, 0, 80, -20),
                    "left" => (0, 0, 0, -35),
                    _ => (0, 0, 0, 0)
                };
                break;
            case PlayMatchType.Custom:
            default:
                coins = 0;
                rau = 0;
                exp = 0;
                rp = 0;
                break;
        }
    }

    public void QueueDuoRematch(string teammateId, string teammateName, string mapId, PlayMatchType playType)
    {
        HasPendingDuoRematch = true;
        PendingDuoRematchTeammateId = teammateId?.Trim() ?? string.Empty;
        PendingDuoRematchTeammateName = teammateName?.Trim() ?? string.Empty;
        PendingDuoRematchMapId = mapId?.Trim() ?? string.Empty;
        PendingDuoRematchPlayType = playType;
    }

    public bool TryConsumeDuoRematch(out string teammateId, out string teammateName, out string mapId, out PlayMatchType playType)
    {
        bool hadPending = HasPendingDuoRematch || !string.IsNullOrWhiteSpace(PendingDuoRematchTeammateId);
        teammateId = PendingDuoRematchTeammateId;
        teammateName = PendingDuoRematchTeammateName;
        mapId = PendingDuoRematchMapId;
        playType = PendingDuoRematchPlayType;
        ClearDuoRematch();
        return hadPending;
    }

    private void ClearDuoRematch()
    {
        HasPendingDuoRematch = false;
        PendingDuoRematchTeammateId = string.Empty;
        PendingDuoRematchTeammateName = string.Empty;
        PendingDuoRematchMapId = string.Empty;
        PendingDuoRematchPlayType = PlayMatchType.Normal;
    }

    private void InitializeDefaults()
    {
        PlayerName = DefaultPlayerName;
        PlayerId = DefaultPlayerId;
        AvatarStyleIndex = 0;
        AvatarFrameIndex = 0;
        PlayerAvatarFrameCatalog.SetDynamicUnlockedFrames(Array.Empty<int>());
        ClearDuoRematch();
        PlayerLevel = 12;
        PlayerExp = 1450;
        CurrentSeasonRankIndex = 3;
        CurrentRankPoints = 1850;
        HighestRankIndex = 6;
        TotalMatches = 48;
        TotalWins = 33;
        Coins = DefaultCoins;
        Rau = DefaultRau;
        GachaTickets = DefaultGachaTickets;
        GachaPityCount = 0;
        GachaMilestoneProgress = 0;
        SelectedCharacterIndex = 0;
        IsHatUnlocked = false;
        EquippedSkinIndex = 0;
        EquippedShopSkinId = "outfit_default";
        HasClaimedStarterShopGift = false;
        HasReceivedInventoryStarterGift = true;
        HasReceivedLuckBagGift = true;
        HasReceivedRenameCardGift = true;
        HasReceivedBattleBoostersGift = true;
        HasClaimedFirstWinHero = false;
        LastFirstWinDateKey = string.Empty;
        NeedsInitialNameSetup = false;
        DailyLoginClaimedDays = 0;
        DailyLoginLastClaimDate = string.Empty;
        SelectedPlayType = PlayMatchType.Normal;
        SelectedTeamMode = TeamMode.Solo1v1;
        SelectedMapId = "map_cho_dau_moi";
        SelectedBotDifficulty = BotDifficulty.Easy;
        CustomSpectatorCount = 2;
        CustomMatchMinutes = 5;
        CustomStartingRedRadish = 0;
        CustomStartingWhiteRadish = 0;
        CustomAllowConsumables = true;
        CustomIsPrivate = false;
        PrivacyPublicProfile = true;
        PrivacyShowMatchHistory = true;
        PrivacyShowRankStats = true;
        PrivacyShowCharacters = true;
        PrivacyAllowFriendRequests = true;
        _itemQuantities.Clear();
        _itemQuantities["gift_tan_thu"] = 1;
        _itemQuantities["gift_loc_cho"] = 1;
        _itemQuantities[RenameCardItemId] = 1;
        _itemQuantities["item_boost_ccd"] = 3;
        _itemQuantities["item_boost_cct"] = 3;
        _itemQuantities["item_boost_spawn"] = 3;
        _recentItemIds.Clear();
        _recentItemIds.Add(RenameCardItemId);
        _recentItemIds.Add("gift_loc_cho");
        _recentItemIds.Add("gift_tan_thu");
        _unlockedExtraSkins.Clear();
        _claimedGachaMilestones.Clear();
        _claimedSeasonRankRewards.Clear();
        _redeemedGiftcodes.Clear();
        _preConsumedOnlineMatchItems.Clear();
        _playerMarketListings.Clear();
        _characters = CreateDefaultCharacters();
    }

    public static CharacterProfile[] CreateDefaultCharacters() => new[]
    {
        new CharacterProfile { Id = 0, Name = "Bà Bảy", Role = "Cận chiến", Damage = 15, Health = 250, Defense = 20, Price = 0, IsUnlocked = true, Tint = Colors.White, RedRadishCost = 3, WhiteRadishCost = 0, DeployCooldownSeconds = 2.0f },
        new CharacterProfile { Id = 1, Name = "Chú Tư Bán Cá", Role = "Đỡ đòn", Damage = 10, Health = 420, Defense = 40, Price = 2500, Currency = CurrencyType.Gold, AltPrice = 200, AltCurrency = CurrencyType.Rau, IsUnlocked = false, Tint = new Color(0.9f, 0.95f, 1.0f), RedRadishCost = 0, WhiteRadishCost = 2, DeployCooldownSeconds = 3.5f },
        new CharacterProfile { Id = 2, Name = "Bé Ba Bán Hoa", Role = "Xạ thủ", Damage = 35, Health = 180, Defense = 15, Price = 5000, Currency = CurrencyType.Gold, IsUnlocked = false, Tint = Colors.White, RedRadishCost = 3, WhiteRadishCost = 2, DeployCooldownSeconds = 5.0f },
        new CharacterProfile { Id = 3, Name = "Cậu Năm Shipper", Role = "Sát thủ", Damage = 45, Health = 210, Defense = 10, Price = 500, Currency = CurrencyType.Rau, IsUnlocked = false, Tint = Colors.White, RedRadishCost = 4, WhiteRadishCost = 3, DeployCooldownSeconds = 6.0f },
        new CharacterProfile { Id = 4, Name = "Tý Chuột", Role = "Cướp bóc", Damage = 18, Health = 175, Defense = 10, Price = 3500, Currency = CurrencyType.Gold, AltPrice = 250, AltCurrency = CurrencyType.Rau, IsUnlocked = false, Tint = Colors.White, RedRadishCost = 2, WhiteRadishCost = 2, DeployCooldownSeconds = 7.5f },
        new CharacterProfile { Id = 5, Name = "Ông Chín Bán Kem", Role = "Khống chế", Damage = 22, Health = 230, Defense = 18, Price = 4200, Currency = CurrencyType.Gold, AltPrice = 300, AltCurrency = CurrencyType.Rau, IsUnlocked = false, Tint = Colors.White, RedRadishCost = 2, WhiteRadishCost = 3, DeployCooldownSeconds = 5.5f },
    };

    public int GetBalance(CurrencyType currency) => currency == CurrencyType.Rau ? Rau : Coins;

    public CharacterProfile GetCharacter(int index) =>
        _characters != null && index >= 0 && index < _characters.Length ? _characters[index] : null;

    public void SetBalances(int coins, int rau, bool save = true)
    {
        Coins = Mathf.Max(0, coins);
        Rau = Mathf.Max(0, rau);
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        if (save) SaveToDisk();
    }

    public void AddCurrency(CurrencyType currency, int amount)
    {
        if (amount <= 0) return;

        if (currency == CurrencyType.Rau) Rau += amount;
        else Coins += amount;

        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        SaveToDisk();
    }

    public void AddGachaTickets(int count)
    {
        if (count <= 0) return;
        GachaTickets += count;
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
    }

    public void SetGachaTickets(int value, bool save = true)
    {
        int clamped = Mathf.Max(0, value);
        if (GachaTickets == clamped) return;
        GachaTickets = clamped;
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        EmitSignal(SignalName.InventoryChanged);
        if (save) SaveToDisk();
    }

    public bool TrySpendCurrency(CurrencyType currency, int amount)
    {
        if (amount < 0 || GetBalance(currency) < amount) return false;

        if (currency == CurrencyType.Rau) Rau -= amount;
        else Coins -= amount;

        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        SaveToDisk();
        return true;
    }

    public bool SetSelectedCharacter(int index)
    {
        var character = GetCharacter(index);
        if (character == null || !character.IsUnlocked) return false;

        if (SelectedCharacterIndex == index) return true;
        SelectedCharacterIndex = index;
        EmitSignal(SignalName.SelectedCharacterChanged, index);
        SaveToDisk();

        if (IsOnlineSession && ApiClient.Instance != null)
        {
            _ = ApiClient.Instance.SelectCharacterAsync(character.Id);
        }
        return true;
    }

    public bool TryUnlockCharacter(int index, CurrencyType? chosenCurrency = null, bool autoSelect = false)
    {
        var character = GetCharacter(index);
        if (character == null || character.IsUnlocked) return false;

        int cost;
        CurrencyType currency;
        if (chosenCurrency == null || chosenCurrency == character.Currency)
        {
            cost = character.Price;
            currency = character.Currency;
        }
        else if (character.AltPrice > 0 && chosenCurrency == character.AltCurrency)
        {
            cost = character.AltPrice;
            currency = character.AltCurrency;
        }
        else
        {
            return false;
        }

        if (!TrySpendCurrency(currency, cost)) return false;

        character.IsUnlocked = true;
        if (autoSelect)
        {
            SelectedCharacterIndex = index;
            EmitSignal(SignalName.SelectedCharacterChanged, index);
        }
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    public bool TryUpgradeStats(int index, int addDamage, int addHealth, int addDefense, int totalCost)
    {
        var character = GetCharacter(index);
        if (character == null || !character.IsUnlocked) return false;
        if (!TrySpendCurrency(CurrencyType.Gold, totalCost)) return false;

        character.Damage = Mathf.Min(MaxCombatStatValue, character.Damage + Mathf.Max(0, addDamage));
        character.Health += Mathf.Max(0, addHealth);
        character.Defense = Mathf.Min(MaxCombatStatValue, character.Defense + Mathf.Max(0, addDefense));
        character.DamageLevel += Mathf.Max(0, addDamage) / DamagePerUpgradeLevel;
        character.HealthLevel += Mathf.Max(0, addHealth) / HealthPerUpgradeLevel;
        character.DefenseLevel += Mathf.Max(0, addDefense) / DefensePerUpgradeLevel;
        SaveToDisk();
        return true;
    }

    public bool TryUnlockHat(int price)
    {
        if (IsHatUnlocked) return true;
        if (!TrySpendCurrency(CurrencyType.Gold, price)) return false;

        IsHatUnlocked = true;
        EquippedSkinIndex = 1;
        EquippedShopSkinId = "hat_pink";
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    public void SetEquippedSkin(int skinIndex)
    {
        if (skinIndex == 1 && !IsHatUnlocked) return;
        EquippedSkinIndex = skinIndex == 1 ? 1 : 0;
        EquippedShopSkinId = EquippedSkinIndex == 1 ? "hat_pink" : "outfit_default";
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();

        if (IsOnlineSession && ApiClient.Instance != null)
        {
            _ = ApiClient.Instance.EquipSkinAsync(EquippedShopSkinId);
        }
    }

    public int ConsumePendingShopTabIndex(int fallbackTab = 0)
    {
        int tab = PendingShopTabIndex >= 0 ? PendingShopTabIndex : fallbackTab;
        PendingShopTabIndex = -1;
        return tab;
    }

    public int ConsumePendingPreviewCharacterIndex(int fallbackIndex = 0)
    {
        int index = PendingPreviewCharacterIndex >= 0 ? PendingPreviewCharacterIndex : fallbackIndex;
        PendingPreviewCharacterIndex = -1;
        return index;
    }

    public void SetPlayerLevel(int level)
    {
        PlayerLevel = Mathf.Max(1, level);
        SaveToDisk();
    }

    public void SetMatchConfiguration(
        PlayMatchType playType,
        TeamMode teamMode,
        string mapId,
        BotDifficulty botDifficulty,
        int customSpectatorCount,
        int customMatchMinutes,
        int customStartingRedRadish,
        int customStartingWhiteRadish,
        bool customAllowConsumables,
        bool customIsPrivate,
        bool syncToServer = true)
    {
        if (playType == PlayMatchType.Ranked && !IsRankedUnlocked)
        {
            playType = PlayMatchType.Normal;
        }

        teamMode = GameCatalog.NormalizeAvailableTeamMode(teamMode);
        var map = GameCatalog.ResolveMapForMode(mapId, teamMode, playType);

        SelectedPlayType = playType;
        SelectedTeamMode = teamMode;
        SelectedMapId = map.Id;
        SelectedBotDifficulty = botDifficulty;
        CustomSpectatorCount = GameCatalog.NormalizeSpectatorCount(customSpectatorCount);
        CustomMatchMinutes = customMatchMinutes <= 0 ? 0 : Mathf.Clamp(customMatchMinutes, 1, 99);
        CustomStartingRedRadish = customStartingRedRadish < 0 ? -1 : Mathf.Clamp(customStartingRedRadish, 0, 999);
        CustomStartingWhiteRadish = customStartingWhiteRadish < 0 ? -1 : Mathf.Clamp(customStartingWhiteRadish, 0, 999);
        CustomAllowConsumables = customAllowConsumables;
        CustomIsPrivate = customIsPrivate;

        EmitSignal(SignalName.MatchConfigChanged);
        SaveToDisk();

        if (syncToServer && IsOnlineSession && ApiClient.Instance != null)
        {
            var customCfg = new Dictionary<string, object>
            {
                ["spectatorCount"] = CustomSpectatorCount,
                ["matchMinutes"] = CustomMatchMinutes,
                ["startingRedRadish"] = CustomStartingRedRadish,
                ["startingWhiteRadish"] = CustomStartingWhiteRadish,
                ["allowConsumables"] = CustomAllowConsumables,
                ["isPrivate"] = CustomIsPrivate
            };
            _ = ApiClient.Instance.UpdateMatchPreferencesAsync(
                SelectedPlayType,
                SelectedTeamMode,
                SelectedMapId,
                SelectedBotDifficulty,
                customCfg);
        }
    }

    public int GetItemQuantity(string itemId) =>
        !string.IsNullOrEmpty(itemId) && _itemQuantities.TryGetValue(itemId, out int qty) ? qty : 0;

    public bool TryConsumeItem(string itemId, int quantity = 1)
    {
        if (string.IsNullOrEmpty(itemId) || quantity <= 0) return false;
        int current = GetItemQuantity(itemId);
        if (current < quantity) return false;
        int next = current - quantity;
        if (next <= 0) _itemQuantities.Remove(itemId);
        else _itemQuantities[itemId] = next;
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    private void RecordRecentItem(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return;
        _recentItemIds.Remove(itemId);
        _recentItemIds.Insert(0, itemId);
        if (_recentItemIds.Count > 24)
        {
            _recentItemIds.RemoveRange(24, _recentItemIds.Count - 24);
        }
    }

    public bool TryBuyShopItem(string itemId, int quantity, CurrencyType currency, int totalPrice)
    {
        if (string.IsNullOrEmpty(itemId) || quantity <= 0 || totalPrice < 0) return false;
        if (!TrySpendCurrency(currency, totalPrice)) return false;

        _itemQuantities[itemId] = GetItemQuantity(itemId) + quantity;
        RecordRecentItem(itemId);
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    public sealed class GiftRewardEntry
    {
        public string Name { get; init; }
        public string AmountText { get; init; }
        public string IconPath { get; init; }
        public Color IconTint { get; init; } = Colors.White;
        public Color AccentColor { get; init; } = new Color(1.0f, 0.85f, 0.30f, 1f);
    }

    public bool TryOpenGiftBag(string giftId, out List<GiftRewardEntry> rewards, out string rewardSummary)
    {
        rewards = new List<GiftRewardEntry>();
        rewardSummary = "";
        int qty = GetItemQuantity(giftId);
        if (string.IsNullOrEmpty(giftId) || qty <= 0) return false;

        int nextQty = qty - 1;
        if (nextQty > 0) _itemQuantities[giftId] = nextQty;
        else _itemQuantities.Remove(giftId);

        if (giftId == "gift_tan_thu")
        {
            Coins += 300;
            Rau += 50;
            _itemQuantities["item_tra_da"] = GetItemQuantity("item_tra_da") + 2;
            RecordRecentItem("item_tra_da");

            rewards.Add(new GiftRewardEntry
            {
                Name = "Vàng Chợ",
                AmountText = "+300",
                IconPath = "res://assets/sprites/icons/coin.png",
                AccentColor = new Color(1.0f, 0.84f, 0.25f, 1f)
            });
            rewards.Add(new GiftRewardEntry
            {
                Name = "Rau Sạch",
                AmountText = "+50",
                IconPath = "res://assets/sprites/icons/rau.png",
                AccentColor = new Color(0.45f, 0.94f, 0.45f, 1f)
            });
            rewards.Add(new GiftRewardEntry
            {
                Name = "Bình Trà Thảo Mộc",
                AmountText = "x2",
                IconPath = "res://assets/sprites/icons/battle/icon_item_herbal_tea.png",
                IconTint = Colors.White,
                AccentColor = new Color(0.42f, 0.90f, 1.0f, 1f)
            });
            rewardSummary = "Đã mở Túi Quà Tân Thủ: +300 Vàng · +50 Rau · x2 Bình Trà Thảo Mộc!";
        }
        else
        {
            int rollGold = GD.RandRange(150, 400);
            int rollRau = GD.RandRange(25, 65);
            string[] consumablePool = { "item_tra_da", "item_nuoc_mia", "item_bua_x2", "item_hat_giong" };
            string pickedId = consumablePool[GD.RandRange(0, consumablePool.Length - 1)];
            var pickedMeta = GameCatalog.FindConsumable(pickedId);
            string pickedName = pickedMeta?.Name ?? pickedId;

            Coins += rollGold;
            Rau += rollRau;
            _itemQuantities[pickedId] = GetItemQuantity(pickedId) + 1;
            RecordRecentItem(pickedId);

            rewards.Add(new GiftRewardEntry
            {
                Name = "Vàng Chợ",
                AmountText = $"+{rollGold:N0}",
                IconPath = "res://assets/sprites/icons/coin.png",
                AccentColor = new Color(1.0f, 0.84f, 0.25f, 1f)
            });
            rewards.Add(new GiftRewardEntry
            {
                Name = "Rau Sạch",
                AmountText = $"+{rollRau}",
                IconPath = "res://assets/sprites/icons/rau.png",
                AccentColor = new Color(0.45f, 0.94f, 0.45f, 1f)
            });
            rewards.Add(new GiftRewardEntry
            {
                Name = pickedName,
                AmountText = "x1",
                IconPath = pickedMeta?.IconPath ?? "res://assets/sprites/icons/battle/icon_item_gift_pouch.png",
                IconTint = pickedMeta?.IconTint ?? Colors.White,
                AccentColor = new Color(0.55f, 0.95f, 0.72f, 1f)
            });
            rewardSummary = $"Đã mở Túi Lộc: +{rollGold:N0} Vàng · +{rollRau} Rau · x1 {pickedName}!";
        }

        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    public bool IsSkinUnlocked(string skinId) => skinId switch
    {
        "outfit_default" => true,
        "hat_pink" => IsHatUnlocked,
        _ => !string.IsNullOrEmpty(skinId) && _unlockedExtraSkins.Contains(skinId)
    };

    public bool TryBuyShopSkin(string skinId, CurrencyType currency, int price)
    {
        if (string.IsNullOrEmpty(skinId)) return false;
        if (skinId == "hat_pink") return TryUnlockHat(price);
        if (IsSkinUnlocked(skinId)) return true;
        if (!TrySpendCurrency(currency, price)) return false;

        _unlockedExtraSkins.Add(skinId);
        EquippedShopSkinId = skinId;
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    public bool TryEquipShopSkin(string skinId)
    {
        if (!IsSkinUnlocked(skinId)) return false;

        EquippedShopSkinId = skinId;
        if (skinId == "outfit_default") EquippedSkinIndex = 0;
        else if (skinId == "hat_pink") EquippedSkinIndex = 1;

        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();

        if (IsOnlineSession && ApiClient.Instance != null)
        {
            _ = ApiClient.Instance.EquipSkinAsync(EquippedShopSkinId);
        }
        return true;
    }

    public bool TryExchangeCurrency(CurrencyType costCurrency, int costAmount, int gainCoins, int gainRau, bool isStarterGift = false)
    {
        if (isStarterGift && HasClaimedStarterShopGift) return false;
        if (costAmount > 0 && !TrySpendCurrency(costCurrency, costAmount)) return false;

        if (isStarterGift) HasClaimedStarterShopGift = true;

        int nextCoins = Coins + Mathf.Max(0, gainCoins);
        int nextRau = Rau + Mathf.Max(0, gainRau);
        SetBalances(nextCoins, nextRau, save: true);
        EmitSignal(SignalName.InventoryChanged);
        return true;
    }

    public bool TryExecuteMarketTrade(MarketTradeListing listing)
    {
        if (listing == null || listing.GiveAmount <= 0 || listing.ReceiveAmount <= 0) return false;

        switch (listing.GiveType)
        {
            case TradeAssetType.Item:
                if (string.IsNullOrEmpty(listing.GiveItemId) || GetItemQuantity(listing.GiveItemId) < listing.GiveAmount)
                    return false;
                break;
            case TradeAssetType.Gold:
                if (Coins < listing.GiveAmount) return false;
                break;
            case TradeAssetType.Rau:
                if (Rau < listing.GiveAmount) return false;
                break;
        }

        // Deduct what buyer gives
        int nextCoins = Coins;
        int nextRau = Rau;
        if (listing.GiveType == TradeAssetType.Item)
        {
            int left = GetItemQuantity(listing.GiveItemId) - listing.GiveAmount;
            if (left > 0) _itemQuantities[listing.GiveItemId] = left;
            else _itemQuantities.Remove(listing.GiveItemId);
        }
        else if (listing.GiveType == TradeAssetType.Gold)
        {
            nextCoins -= listing.GiveAmount;
        }
        else
        {
            nextRau -= listing.GiveAmount;
        }

        // Grant what buyer receives
        if (listing.ReceiveType == TradeAssetType.Item && !string.IsNullOrEmpty(listing.ReceiveItemId))
        {
            _itemQuantities[listing.ReceiveItemId] = GetItemQuantity(listing.ReceiveItemId) + listing.ReceiveAmount;
            RecordRecentItem(listing.ReceiveItemId);
        }
        else if (listing.ReceiveType == TradeAssetType.Gold)
        {
            nextCoins += listing.ReceiveAmount;
        }
        else if (listing.ReceiveType == TradeAssetType.Rau)
        {
            nextRau += listing.ReceiveAmount;
        }

        SetBalances(nextCoins, nextRau, save: false);
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    public bool TryPostPlayerMarketListing(string giveItemId, int giveAmount, TradeAssetType receiveType, string receiveItemId, int receiveAmount)
    {
        if (string.IsNullOrEmpty(giveItemId) || giveAmount <= 0 || receiveAmount <= 0) return false;
        if (GetItemQuantity(giveItemId) < giveAmount) return false;
        if (receiveType == TradeAssetType.Item && (string.IsNullOrEmpty(receiveItemId) || receiveItemId == giveItemId)) return false;

        int remaining = GetItemQuantity(giveItemId) - giveAmount;
        if (remaining > 0) _itemQuantities[giveItemId] = remaining;
        else _itemQuantities.Remove(giveItemId);

        _playerMarketListings.Insert(0, new MarketTradeListing
        {
            Id = $"player_trade_{Guid.NewGuid():N}"[..20],
            SellerName = "Sạp của bạn",
            IsPlayerOwned = true,
            GiveType = TradeAssetType.Item,
            GiveItemId = giveItemId,
            GiveAmount = giveAmount,
            ReceiveType = receiveType,
            ReceiveItemId = receiveItemId,
            ReceiveAmount = receiveAmount
        });

        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    public bool TryCancelPlayerMarketListing(string listingId)
    {
        int idx = _playerMarketListings.FindIndex(x => x.Id == listingId);
        if (idx < 0) return false;

        var listing = _playerMarketListings[idx];
        _playerMarketListings.RemoveAt(idx);

        if (listing.GiveType == TradeAssetType.Item && !string.IsNullOrEmpty(listing.GiveItemId) && listing.GiveAmount > 0)
        {
            _itemQuantities[listing.GiveItemId] = GetItemQuantity(listing.GiveItemId) + listing.GiveAmount;
        }

        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
        return true;
    }

    public bool TryBuyGachaTickets(int count, CurrencyType currency)
    {
        if (count <= 0) return false;
        int unitPrice = currency == CurrencyType.Rau ? TicketPriceRau : TicketPriceGold;
        long totalCostLong = (long)unitPrice * count;
        if (GetBalance(currency) < totalCostLong) return false;

        int totalCost = (int)totalCostLong;
        if (currency == CurrencyType.Rau) Rau -= totalCost;
        else Coins -= totalCost;

        long nextTickets = (long)GachaTickets + count;
        GachaTickets = nextTickets > int.MaxValue ? int.MaxValue : (int)nextTickets;
        RecordRecentItem("res_gacha_ticket");
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        SaveToDisk();
        return true;
    }

    public List<GachaRewardResult> LastAutoClaimedMilestones { get; } = new();

    public List<GachaRewardResult> TryExecuteGachaRoll(int count)
    {
        if (count <= 0 || GachaTickets < count) return null;

        GachaTickets -= count;
        LastAutoClaimedMilestones.Clear();

        int cycleProgress = GachaMilestoneProgress + count;
        while (cycleProgress >= GachaMilestoneMax)
        {
            foreach (int target in GachaMilestoneTargets)
            {
                if (!_claimedGachaMilestones.Contains(target))
                {
                    _claimedGachaMilestones.Add(target);
                    LastAutoClaimedMilestones.Add(GrantGachaMilestoneRewardInternal(target));
                }
            }
            _claimedGachaMilestones.Clear();
            cycleProgress -= GachaMilestoneMax;
        }
        GachaMilestoneProgress = cycleProgress;

        var results = new List<GachaRewardResult>(count);
        bool hasUncommonOrBetter = false;

        for (int i = 0; i < count; i++)
        {
            GachaPityCount++;
            bool forceHighTier = GachaPityCount >= GachaPityLimit;
            bool guaranteeLastTen = (count >= 10 && i == count - 1 && !hasUncommonOrBetter);

            GachaRewardResult reward;
            if (forceHighTier)
            {
                reward = GrantHighTierGachaReward(preferCharacter: GD.Randf() < 0.35f);
                GachaPityCount = 0;
            }
            else
            {
                int roll = GD.RandRange(0, 9999);
                if (roll < 100) // 1% Nhân vật
                {
                    reward = GrantCharacterGachaReward();
                    GachaPityCount = 0;
                }
                else if (roll < 400) // 3% Trang phục
                {
                    reward = GrantSkinGachaReward();
                    GachaPityCount = 0;
                }
                else if (roll < 1000) // 6% +2 Vé
                {
                    GachaTickets += 2;
                    RecordRecentItem("res_gacha_ticket");
                    reward = new GachaRewardResult
                    {
                        Name = "Vé Rương May Mắn",
                        AmountText = "x2",
                        IconPath = "res://assets/sprites/icons/ticket.png",
                        Rarity = GachaRarity.Rare,
                        Note = "Hoàn thêm 2 Vé"
                    };
                }
                else if (roll < 3500 || guaranteeLastTen) // 25% Gói Vàng / Rau lớn
                {
                    reward = GrantResourcePackReward(largePack: true);
                }
                else // 65% Vật phẩm & tài nguyên thường
                {
                    reward = GrantCommonGachaReward();
                }
            }

            if (reward.Rarity >= GachaRarity.Uncommon)
            {
                hasUncommonOrBetter = true;
            }
            results.Add(reward);
        }

        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        SaveToDisk();
        return results;
    }

    private GachaRewardResult GrantHighTierGachaReward(bool preferCharacter)
    {
        if (preferCharacter)
        {
            return GrantCharacterGachaReward();
        }
        return GrantSkinGachaReward();
    }

    private GachaRewardResult GrantCharacterGachaReward()
    {
        var lockedChars = new List<CharacterProfile>();
        foreach (var ch in _characters)
        {
            if (!ch.IsUnlocked) lockedChars.Add(ch);
        }

        if (lockedChars.Count > 0)
        {
            var picked = lockedChars[GD.RandRange(0, lockedChars.Count - 1)];
            picked.IsUnlocked = true;
            return new GachaRewardResult
            {
                Name = picked.Name,
                AmountText = "Mở khóa",
                IconPath = "res://assets/sprites/icons/avatar_character.png",
                IconTint = picked.Tint,
                Rarity = GachaRarity.Legendary,
                Note = $"Nhân vật mới ({picked.Role})"
            };
        }

        Coins += 1200;
        return new GachaRewardResult
        {
            Name = "Vàng Quy Đổi",
            AmountText = "+1,200",
            IconPath = "res://assets/sprites/icons/coin.png",
            Rarity = GachaRarity.Legendary,
            Note = "Đã sở hữu hết nhân vật"
        };
    }

    private GachaRewardResult GrantSkinGachaReward()
    {
        (string Id, string Name, string IconPath, Color Tint)[] skinPool =
        {
            ("hat_pink", "Nón Hoa Hồng", "res://assets/sprites/icons/hat_pink.png", Colors.White),
            ("skin_apron_gold", "Áo Dài Hoàng Kim", "res://assets/sprites/icons/ao_dai.png", new Color(1.0f, 0.88f, 0.42f, 1f)),
            ("skin_hat_jade", "Nón Ngọc Bích", "res://assets/sprites/icons/hat_pink.png", new Color(0.55f, 1.0f, 0.85f, 1f)),
            ("skin_night_violet", "Áo Dài Chợ Đêm", "res://assets/sprites/icons/ao_dai.png", new Color(0.75f, 0.58f, 1.0f, 1f))
        };

        var lockedIndices = new List<int>();
        for (int i = 0; i < skinPool.Length; i++)
        {
            if (!IsSkinUnlocked(skinPool[i].Id)) lockedIndices.Add(i);
        }

        if (lockedIndices.Count > 0)
        {
            var picked = skinPool[lockedIndices[GD.RandRange(0, lockedIndices.Count - 1)]];
            if (picked.Id == "hat_pink") IsHatUnlocked = true;
            else _unlockedExtraSkins.Add(picked.Id);

            return new GachaRewardResult
            {
                Name = picked.Name,
                AmountText = "Mở khóa",
                IconPath = picked.IconPath,
                IconTint = picked.Tint,
                Rarity = GachaRarity.Epic,
                Note = "Trang phục hiếm"
            };
        }

        Coins += 800;
        return new GachaRewardResult
        {
            Name = "Vàng Quy Đổi",
            AmountText = "+800",
            IconPath = "res://assets/sprites/icons/coin.png",
            Rarity = GachaRarity.Epic,
            Note = "Đã sở hữu hết trang phục"
        };
    }

    private GachaRewardResult GrantResourcePackReward(bool largePack)
    {
        bool giveRau = GD.Randf() < 0.45f;
        if (giveRau)
        {
            int amount = largePack ? 60 : 20;
            Rau += amount;
            return new GachaRewardResult
            {
                Name = "Rau Sạch",
                AmountText = $"+{amount}",
                IconPath = "res://assets/sprites/icons/rau.png",
                Rarity = largePack ? GachaRarity.Uncommon : GachaRarity.Common,
                Note = largePack ? "Gói lớn" : "Tài nguyên"
            };
        }

        int gold = largePack ? 500 : 150;
        Coins += gold;
        return new GachaRewardResult
        {
            Name = "Vàng Chợ",
            AmountText = $"+{gold:N0}",
            IconPath = "res://assets/sprites/icons/coin.png",
            Rarity = largePack ? GachaRarity.Uncommon : GachaRarity.Common,
            Note = largePack ? "Gói lớn" : "Tài nguyên"
        };
    }

    private GachaRewardResult GrantCommonGachaReward()
    {
        float roll = GD.Randf();
        if (roll < 0.30f)
        {
            return GrantResourcePackReward(largePack: false);
        }
        if (roll < 0.42f)
        {
            _itemQuantities["gift_loc_cho"] = GetItemQuantity("gift_loc_cho") + 1;
            RecordRecentItem("gift_loc_cho");
            return new GachaRewardResult
            {
                Name = "Túi Lộc Phiên Chợ",
                AmountText = "x1",
                IconPath = "res://assets/sprites/icons/battle/icon_item_gift_pouch.png",
                Rarity = GachaRarity.Uncommon,
                Note = "Mở trong Túi đồ -> Túi quà"
            };
        }

        (string Id, string Name, string IconPath, Color Tint)[] items =
        {
            ("item_tra_da", "Bình Trà Thảo Mộc", "res://assets/sprites/icons/battle/icon_item_herbal_tea.png", Colors.White),
            ("item_gio_hang", "Trống Thúc Chợ", "res://assets/sprites/icons/battle/icon_item_market_drum.png", Colors.White),
            ("item_nuoc_mia", "Ớt Hiểm Cay Nồng", "res://assets/sprites/icons/battle/icon_item_chili_fire.png", Colors.White),
            ("item_bua_x2", "Lộc Vàng Thần Tài", "res://assets/sprites/icons/battle/icon_item_lucky_gold.png", Colors.White),
            ("item_hat_giong", "Gánh Bội Thu", "res://assets/sprites/icons/battle/icon_item_harvest_basket.png", Colors.White),
            ("item_giap_noi", "Chiêng Đồng Hộ Chợ", "res://assets/sprites/icons/battle/icon_item_bronze_gong.png", Colors.White)
        };

        var picked = items[GD.RandRange(0, items.Length - 1)];
        _itemQuantities[picked.Id] = GetItemQuantity(picked.Id) + 1;
        RecordRecentItem(picked.Id);
        return new GachaRewardResult
        {
            Name = picked.Name,
            AmountText = "x1",
            IconPath = picked.IconPath,
            IconTint = picked.Tint,
            Rarity = GachaRarity.Common,
            Note = "Vật phẩm chợ"
        };
    }

    public bool IsGachaMilestoneClaimed(int milestoneTurns) => _claimedGachaMilestones.Contains(milestoneTurns);

    public GachaRewardResult TryClaimGachaMilestone(int milestoneTurns)
    {
        if (Array.IndexOf(GachaMilestoneTargets, milestoneTurns) < 0) return null;
        if (GachaMilestoneProgress < milestoneTurns || _claimedGachaMilestones.Contains(milestoneTurns)) return null;

        _claimedGachaMilestones.Add(milestoneTurns);
        GachaRewardResult reward = GrantGachaMilestoneRewardInternal(milestoneTurns);

        if (GachaMilestoneProgress >= GachaMilestoneMax && _claimedGachaMilestones.Count >= GachaMilestoneTargets.Length)
        {
            GachaMilestoneProgress = 0;
            _claimedGachaMilestones.Clear();
        }

        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        SaveToDisk();
        return reward;
    }

    private GachaRewardResult GrantGachaMilestoneRewardInternal(int milestoneTurns)
    {
        switch (milestoneTurns)
        {
            case 1:
                Coins += 150;
                return new GachaRewardResult
                {
                    Name = "Vàng Mốc 1",
                    AmountText = "+150",
                    IconPath = "res://assets/sprites/icons/coin.png",
                    Rarity = GachaRarity.Common,
                    Note = "Quà mốc 1 lượt"
                };
            case 5:
                _itemQuantities["item_tra_da"] = GetItemQuantity("item_tra_da") + 1;
                RecordRecentItem("item_tra_da");
                return new GachaRewardResult
                {
                    Name = "Bình Trà Thảo Mộc",
                    AmountText = "x1",
                    IconPath = "res://assets/sprites/icons/battle/icon_item_herbal_tea.png",
                    IconTint = Colors.White,
                    Rarity = GachaRarity.Uncommon,
                    Note = "Quà mốc 5 lượt"
                };
            case 10:
                Rau += 50;
                return new GachaRewardResult
                {
                    Name = "Rau Sạch",
                    AmountText = "+50",
                    IconPath = "res://assets/sprites/icons/rau.png",
                    Rarity = GachaRarity.Uncommon,
                    Note = "Quà mốc 10 lượt"
                };
            case 15:
                GachaTickets += 2;
                RecordRecentItem("res_gacha_ticket");
                return new GachaRewardResult
                {
                    Name = "Vé Rương May Mắn",
                    AmountText = "+2 Vé",
                    IconPath = "res://assets/sprites/icons/ticket.png",
                    Rarity = GachaRarity.Rare,
                    Note = "Quà mốc 15 lượt"
                };
            default: // 30 lượt
                Coins += 1200;
                Rau += 80;
                return new GachaRewardResult
                {
                    Name = "Túi Lộc Đại Cát",
                    AmountText = "+1,200V · +80R",
                    IconPath = "res://assets/sprites/icons/battle/icon_item_gift_pouch.png",
                    Rarity = GachaRarity.Legendary,
                    Note = "Quà mốc 30 lượt"
                };
        }
    }

    public void ResetGachaMilestones()
    {
        GachaMilestoneProgress = 0;
        _claimedGachaMilestones.Clear();
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        SaveToDisk();
    }

    public void ResetAllData()
    {
        InitializeDefaults();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        EmitSignal(SignalName.SelectedCharacterChanged, SelectedCharacterIndex);
        EmitSignal(SignalName.InventoryChanged);
        SaveToDisk();
    }

    public bool TryRenamePlayer(string newName, out string errorMessage)
    {
        errorMessage = string.Empty;
        string trimmed = (newName ?? string.Empty).Trim();
        if (trimmed.Length < 2 || trimmed.Length > 24)
        {
            errorMessage = "Tên cần từ 2 đến 24 ký tự!";
            return false;
        }

        if (string.Equals(trimmed, PlayerName, StringComparison.Ordinal))
        {
            errorMessage = "Tên mới phải khác tên hiện tại!";
            return false;
        }

        int currentCards = GetItemQuantity(RenameCardItemId);
        if (currentCards < 1)
        {
            errorMessage = "Thiếu Lệnh Bài Đổi Danh (mua ở Cửa hàng)!";
            return false;
        }

        int nextCards = currentCards - 1;
        if (nextCards <= 0)
        {
            _itemQuantities.Remove(RenameCardItemId);
        }
        else
        {
            _itemQuantities[RenameCardItemId] = nextCards;
        }

        PlayerName = trimmed;
        SaveToDisk();
        EmitSignal(SignalName.InventoryChanged);
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
        return true;
    }

    public bool SetPlayerName(string newName)
    {
        string trimmed = (newName ?? string.Empty).Trim();
        if (trimmed.Length < 2 || trimmed.Length > 18)
        {
            return false;
        }

        PlayerName = trimmed;
        SaveToDisk();
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
        return true;
    }

    public void UnlockAvatarFramesFromServer(IEnumerable<int> frameIndices)
    {
        if (frameIndices == null) return;
        foreach (int index in frameIndices)
        {
            PlayerAvatarFrameCatalog.UnlockDynamicFrame(index);
        }
    }

    public void SetAvatarStyle(int styleIndex)
    {
        SetAvatarAndFrame(styleIndex, AvatarFrameIndex);
    }

    public void SetAvatarFrame(int frameIndex)
    {
        SetAvatarAndFrame(AvatarStyleIndex, frameIndex);
    }

    public void SetAvatarAndFrame(int styleIndex, int frameIndex)
    {
        int clampedStyle = PlayerAvatarCatalog.ClampIndex(styleIndex);
        int clampedFrame = PlayerAvatarFrameCatalog.ClampIndex(frameIndex);
        if (!PlayerAvatarFrameCatalog.IsUnlocked(clampedFrame))
        {
            clampedFrame = PlayerAvatarFrameCatalog.IsUnlocked(AvatarFrameIndex) ? AvatarFrameIndex : 0;
        }
        if (AvatarStyleIndex == clampedStyle && AvatarFrameIndex == clampedFrame) return;

        AvatarStyleIndex = clampedStyle;
        AvatarFrameIndex = clampedFrame;
        SaveToDisk();
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);

        if (IsOnlineSession && ApiClient.Instance != null)
        {
            _ = ApiClient.Instance.UpdateAvatarAsync(clampedStyle, clampedFrame);
        }
    }

    public void ApplyServerGiftcodeRedeemed(RedeemGiftcodeResultDto dto)
    {
        if (dto == null) return;
        if (!string.IsNullOrWhiteSpace(dto.Code))
        {
            _redeemedGiftcodes.Add(dto.Code.Trim().ToUpperInvariant());
        }
        if (dto.Balance != null)
        {
            ApplyServerBalance(dto.Balance);
        }
        if (dto.GachaTickets >= 0 && (dto.Reward?.GachaTickets ?? 0) > 0)
        {
            GachaTickets = dto.GachaTickets;
            RecordRecentItem("res_gacha_ticket");
            EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        }
        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
    }

    public void AddPlayerExp(int amount)
    {
        if (amount <= 0) return;
        PlayerExp += amount;
        while (PlayerExp >= PlayerExpToNextLevel)
        {
            PlayerExp -= PlayerExpToNextLevel;
            PlayerLevel++;
        }

        SaveToDisk();
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
    }

    public void SetSeasonRank(int rankIndex, int points)
    {
        CurrentSeasonRankIndex = Mathf.Clamp(rankIndex, 0, 6);
        CurrentRankPoints = Mathf.Max(0, points);
        if (CurrentSeasonRankIndex > HighestRankIndex)
        {
            HighestRankIndex = CurrentSeasonRankIndex;
        }

        SaveToDisk();
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
    }

    public void SetHighestRankForPreview(int rankIndex)
    {
        HighestRankIndex = Mathf.Clamp(rankIndex, 0, 6);
        SaveToDisk();
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
    }

    public MatchSummaryData LastMatchSummary { get; private set; }
    public event Action<MatchSummaryData> MatchSummaryUpdated;

    public void SetLastMatchSummary(MatchSummaryData summary)
    {
        LastMatchSummary = summary;
        if (summary != null)
        {
            MatchSummaryUpdated?.Invoke(summary);
        }
    }

    public void RecordMatchResult(bool isWin)
    {
        TotalMatches++;
        if (isWin) TotalWins++;
        RefreshSquadSlotUnlocks();
        SaveToDisk();
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
    }

    public sealed class MatchBonusRewardOutcome
    {
        public int GachaTicketsDelta { get; set; } = 0;
        public string BonusItemId { get; set; } = string.Empty;
        public int BonusItemAmount { get; set; } = 0;
        public int UnlockedCharacterId { get; set; } = -1;
        public bool FirstWinHeroApplied { get; set; } = false;
        public bool FirstWinOfDayApplied { get; set; } = false;
        public bool MilestoneTicketApplied { get; set; } = false;
        public string BonusReasonLabel { get; set; } = string.Empty;
    }

    public void RecordOfflineMatchResult(bool isWin, out int coinsDelta, out int rauDelta, out int expDelta, out int rpDelta)
    {
        RecordOfflineMatchResult(isWin, out coinsDelta, out rauDelta, out expDelta, out rpDelta, out _);
    }

    public void RecordOfflineMatchResult(
        bool isWin,
        out int coinsDelta,
        out int rauDelta,
        out int expDelta,
        out int rpDelta,
        out MatchBonusRewardOutcome bonusOutcome)
    {
        bonusOutcome = new MatchBonusRewardOutcome();
        GetExpectedMatchRewards(SelectedPlayType, isWin ? "win" : "lose", out coinsDelta, out rauDelta, out expDelta, out rpDelta);

        if (SelectedPlayType != PlayMatchType.Custom)
        {
            TotalMatches++;
            if (isWin) TotalWins++;
        }

        bool gainedTickets = false;
        bool changedInventory = false;
        if (isWin && SelectedPlayType != PlayMatchType.Custom)
        {
            var reasonParts = new List<string>(3);

            // 1. Thắng trận đầu tiên -> Mở khóa tiểu thương đồng hành (Chú Tư Bán Cá, fallback Bé Ba Bán Hoa) + 1 Vé rương
            if (!HasClaimedFirstWinHero)
            {
                HasClaimedFirstWinHero = true;
                bonusOutcome.FirstWinHeroApplied = true;
                int candidateId = -1;
                foreach (int cid in new[] { 1, 2 })
                {
                    var ch = FindCharacterById(cid);
                    if (ch != null && !ch.IsUnlocked)
                    {
                        candidateId = cid;
                        break;
                    }
                }
                if (candidateId >= 0)
                {
                    var ch = FindCharacterById(candidateId);
                    if (ch != null) ch.IsUnlocked = true;
                    bonusOutcome.UnlockedCharacterId = candidateId;
                    bonusOutcome.GachaTicketsDelta += 1;
                    changedInventory = true;
                    reasonParts.Add("Thưởng Thắng Trận Đầu: Tặng tiểu thương mới & +1 Vé rương!");
                }
                else
                {
                    bonusOutcome.GachaTicketsDelta += 2;
                    coinsDelta += 300;
                    reasonParts.Add("Thưởng Thắng Trận Đầu: +2 Vé rương & +300 Vàng!");
                }
            }

            // 2. Thắng trận đầu ngày (giờ Việt Nam UTC+7)
            string todayVnKey = DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");
            if (!string.Equals(LastFirstWinDateKey, todayVnKey, StringComparison.Ordinal))
            {
                LastFirstWinDateKey = todayVnKey;
                bonusOutcome.FirstWinOfDayApplied = true;
                bonusOutcome.GachaTicketsDelta += 1;
                rauDelta += 10;
                coinsDelta += 100;
                reasonParts.Add("Thắng Đầu Ngày (+1 Vé · +10 Rau · +100 Vàng)");
            }

            // 3. Mốc 3 trận thắng -> +1 Vé rương
            if (TotalWins > 0 && TotalWins % 3 == 0 && !bonusOutcome.FirstWinHeroApplied)
            {
                bonusOutcome.MilestoneTicketApplied = true;
                bonusOutcome.GachaTicketsDelta += 1;
                reasonParts.Add($"Mốc {TotalWins} trận thắng (+1 Vé rương)");
            }

            // 4. Mỗi 2 trận thắng -> +1 vật phẩm bổ trợ vào túi đồ
            if (TotalWins > 0 && TotalWins % 2 == 0)
            {
                string[] pool = { "item_tra_da", "item_nuoc_mia", "item_gio_hang" };
                string itemId = pool[((TotalWins / 2) - 1) % pool.Length];
                bonusOutcome.BonusItemId = itemId;
                bonusOutcome.BonusItemAmount = 1;
                _itemQuantities[itemId] = GetItemQuantity(itemId) + 1;
                RecordRecentItem(itemId);
                changedInventory = true;
            }

            if (bonusOutcome.GachaTicketsDelta > 0)
            {
                GachaTickets += bonusOutcome.GachaTicketsDelta;
                RecordRecentItem("res_gacha_ticket");
                gainedTickets = true;
                changedInventory = true;
            }

            bonusOutcome.BonusReasonLabel = string.Join(" · ", reasonParts);
        }

        Coins += coinsDelta;
        Rau += rauDelta;

        PlayerExp += expDelta;
        while (PlayerExp >= PlayerExpToNextLevel)
        {
            PlayerExp -= PlayerExpToNextLevel;
            PlayerLevel++;
        }

        if (SelectedPlayType == PlayMatchType.Ranked)
        {
            CurrentRankPoints = Mathf.Max(0, CurrentRankPoints + rpDelta);
        }
        RefreshSquadSlotUnlocks();
        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        if (gainedTickets) EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        if (changedInventory) EmitSignal(SignalName.InventoryChanged);
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
    }

    private CharacterProfile FindCharacterById(int characterId)
    {
        if (_characters == null) return null;
        for (int i = 0; i < _characters.Length; i++)
        {
            if (_characters[i].Id == characterId) return _characters[i];
        }
        return null;
    }

    public bool IsSeasonRewardClaimed(int rankIndex) => _claimedSeasonRankRewards.Contains(rankIndex);

    public bool CanClaimSeasonReward(int rankIndex)
    {
        int reachedTier = Mathf.Max(CurrentSeasonRankIndex, HighestRankIndex);
        return rankIndex >= 0
            && rankIndex < GameCatalog.RankTiers.Length
            && rankIndex <= reachedTier
            && !_claimedSeasonRankRewards.Contains(rankIndex);
    }

    public int GetClaimableSeasonRewardCount()
    {
        int count = 0;
        for (int i = 0; i < GameCatalog.RankTiers.Length; i++)
        {
            if (CanClaimSeasonReward(i)) count++;
        }
        return count;
    }

    public bool TryClaimSeasonReward(int rankIndex, out string rewardSummary)
    {
        rewardSummary = "";
        if (!CanClaimSeasonReward(rankIndex)) return false;

        var tier = GameCatalog.GetRankTier(rankIndex);
        _claimedSeasonRankRewards.Add(rankIndex);

        Coins += tier.RewardGold;
        Rau += tier.RewardRau;
        if (tier.RewardTickets > 0)
        {
            GachaTickets += tier.RewardTickets;
            RecordRecentItem("res_gacha_ticket");
        }

        var parts = new List<string>(3);
        if (tier.RewardGold > 0) parts.Add($"+{tier.RewardGold:N0} Vàng");
        if (tier.RewardRau > 0) parts.Add($"+{tier.RewardRau:N0} Rau");
        if (tier.RewardTickets > 0) parts.Add($"+{tier.RewardTickets} Vé");
        rewardSummary = string.Join(" · ", parts);

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        if (tier.RewardTickets > 0)
        {
            EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        }
        EmitSignal(SignalName.SeasonRewardsChanged);
        return true;
    }

    public int ClaimAllAvailableSeasonRewards(out string rewardSummary)
    {
        int claimedCount = 0;
        int totalGold = 0;
        int totalRau = 0;
        int totalTickets = 0;

        for (int i = 0; i < GameCatalog.RankTiers.Length; i++)
        {
            if (!CanClaimSeasonReward(i)) continue;
            var tier = GameCatalog.GetRankTier(i);
            _claimedSeasonRankRewards.Add(i);
            totalGold += tier.RewardGold;
            totalRau += tier.RewardRau;
            totalTickets += tier.RewardTickets;
            claimedCount++;
        }

        if (claimedCount == 0)
        {
            rewardSummary = "";
            return 0;
        }

        Coins += totalGold;
        Rau += totalRau;
        if (totalTickets > 0)
        {
            GachaTickets += totalTickets;
            RecordRecentItem("res_gacha_ticket");
        }

        var parts = new List<string>(3);
        if (totalGold > 0) parts.Add($"+{totalGold:N0} Vàng");
        if (totalRau > 0) parts.Add($"+{totalRau:N0} Rau");
        if (totalTickets > 0) parts.Add($"+{totalTickets} Vé");
        rewardSummary = string.Join(" · ", parts);

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        if (totalTickets > 0)
        {
            EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        }
        EmitSignal(SignalName.SeasonRewardsChanged);
        return claimedCount;
    }

    public void ClearOnlineSession()
    {
        IsOnlineSession = false;
        ServerUserId = string.Empty;
        ActiveServerMatchId = string.Empty;
        _lastAppliedFinishedMatchId = string.Empty;
        _preConsumedOnlineMatchItems.Clear();
        _redeemedGiftcodes.Clear();
        _claimedGachaMilestones.Clear();
        _claimedSeasonRankRewards.Clear();
        _unlockedExtraSkins.Clear();
        PlayerAvatarFrameCatalog.SetDynamicUnlockedFrames(Array.Empty<int>());
        ClearDuoRematch();
        HasClaimedStarterShopGift = false;
        HasClaimedFirstWinHero = false;
        LastFirstWinDateKey = string.Empty;
        DailyLoginClaimedDays = 0;
        DailyLoginLastClaimDate = string.Empty;
        PendingTutorialBattleMatch = false;
        IsReplayingOnboarding = false;
        LastMatchSummary = null;
        PendingInitialNameSetup = false;
        NeedsInitialNameSetup = false;
    }

    public static string GetTodayVnDateKey()
    {
        return DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");
    }

    public void ApplyInitialName(string newDisplayName)
    {
        string cleaned = (newDisplayName ?? string.Empty).Trim();
        if (cleaned.Length >= 2)
        {
            PlayerName = cleaned;
        }
        PendingInitialNameSetup = false;
        NeedsInitialNameSetup = false;
        SaveToDisk();
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
    }

    public void ApplyServerDailyLoginClaim(ClaimDailyLoginResultDto dto, out string rewardSummary)
    {
        rewardSummary = string.Empty;
        if (dto == null) return;

        if (dto.Balance != null)
        {
            Coins = (int)Math.Clamp(dto.Balance.Coins, 0L, int.MaxValue);
            Rau = (int)Math.Clamp(dto.Balance.Rau, 0L, int.MaxValue);
            GachaTickets = Mathf.Max(0, dto.Balance.GachaTickets);
        }

        bool inventoryChanged = false;
        if (dto.GrantedItems != null)
        {
            foreach (var item in dto.GrantedItems)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.ItemId)) continue;
                int qty = item.QuantityAfter > 0
                    ? item.QuantityAfter
                    : GetItemQuantity(item.ItemId) + Mathf.Max(1, item.Amount);
                _itemQuantities[item.ItemId] = qty;
                RecordRecentItem(item.ItemId);
                inventoryChanged = true;
            }
        }

        if (dto.DailyLogin != null)
        {
            DailyLoginClaimedDays = Mathf.Clamp(dto.DailyLogin.ClaimedDays, 0, DailyLoginCatalog.TotalDays);
            DailyLoginLastClaimDate = dto.DailyLogin.LastClaimDate ?? GetTodayVnDateKey();
        }
        else
        {
            DailyLoginClaimedDays = Mathf.Clamp(Mathf.Max(DailyLoginClaimedDays + 1, dto.Day), 0, DailyLoginCatalog.TotalDays);
            DailyLoginLastClaimDate = GetTodayVnDateKey();
        }

        var meta = DailyLoginCatalog.GetDay(dto.Day);
        if (meta.GachaTickets > 0)
        {
            RecordRecentItem("res_gacha_ticket");
        }
        rewardSummary = meta.BuildSummaryText();

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        if (inventoryChanged)
        {
            EmitSignal(SignalName.InventoryChanged);
        }
        EmitSignal(SignalName.DailyLoginChanged, DailyLoginClaimedDays, CanClaimDailyLoginToday);
    }

    public bool TryClaimDailyLoginOffline(out DailyLoginRewardMeta claimedReward, out string error)
    {
        claimedReward = null;
        error = string.Empty;

        if (DailyLoginClaimedDays >= DailyLoginCatalog.TotalDays)
        {
            error = "Bạn đã nhận đủ toàn bộ 14 ngày quà đăng nhập!";
            return false;
        }
        if (!CanClaimDailyLoginToday)
        {
            error = "Hôm nay bạn đã điểm danh rồi, hẹn quay lại ngày mai nhé!";
            return false;
        }

        int day = NextDailyLoginDay;
        var reward = DailyLoginCatalog.GetDay(day);
        if (reward.Coins > 0) Coins += reward.Coins;
        if (reward.Rau > 0) Rau += reward.Rau;
        if (reward.GachaTickets > 0)
        {
            GachaTickets += reward.GachaTickets;
            RecordRecentItem("res_gacha_ticket");
        }

        bool inventoryChanged = false;
        if (!string.IsNullOrWhiteSpace(reward.ItemId) && reward.ItemAmount > 0)
        {
            _itemQuantities[reward.ItemId] = GetItemQuantity(reward.ItemId) + reward.ItemAmount;
            RecordRecentItem(reward.ItemId);
            inventoryChanged = true;
        }

        DailyLoginClaimedDays = day;
        DailyLoginLastClaimDate = GetTodayVnDateKey();
        claimedReward = reward;

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        if (inventoryChanged)
        {
            EmitSignal(SignalName.InventoryChanged);
        }
        EmitSignal(SignalName.DailyLoginChanged, DailyLoginClaimedDays, CanClaimDailyLoginToday);
        return true;
    }

    public void ApplyServerBootstrap(BootstrapDataDto dto)
    {
        if (dto == null) return;

        ServerBootstrap = dto;
        HasServerBootstrap = true;
        GameCatalog.ApplyServerBootstrap(dto);

        if (dto.Config != null)
        {
            if (dto.Config.TryGetValue("gacha_ticket_price", out var ticketPriceObj) && ticketPriceObj.ValueKind == JsonValueKind.Object)
            {
                if (TryReadConfigInt(ticketPriceObj, "coins", out int nestedCoins) && nestedCoins > 0)
                {
                    EffectiveTicketPriceGold = Mathf.Max(250, nestedCoins);
                }
                if (TryReadConfigInt(ticketPriceObj, "rau", out int nestedRau) && nestedRau > 0)
                {
                    EffectiveTicketPriceRau = Mathf.Max(15, nestedRau);
                }
            }
            if (TryReadConfigInt(dto.Config, "gacha_ticket_price_coins", out int ticketCoins) && ticketCoins > 0)
            {
                EffectiveTicketPriceGold = Mathf.Max(250, ticketCoins);
            }
            if (TryReadConfigInt(dto.Config, "gacha_ticket_price_rau", out int ticketRau) && ticketRau > 0)
            {
                EffectiveTicketPriceRau = Mathf.Max(15, ticketRau);
            }
            if (TryReadConfigInt(dto.Config, "gacha_pity_limit", out int pityLimit) && pityLimit > 0)
            {
                EffectiveGachaPityLimit = pityLimit;
            }
            if (TryReadConfigInt(dto.Config, "rank_required_level", out int rankReqLv) && rankReqLv > 0)
            {
                EffectiveRankRequiredLevel = rankReqLv;
            }
        }

        _serverCharacterCatalog.Clear();
        if (dto.Catalog?.Characters != null)
        {
            foreach (var c in dto.Catalog.Characters)
            {
                if (c == null) continue;
                _serverCharacterCatalog[c.Id] = c;
            }

            if (_characters != null)
            {
                ApplyCharacterCatalogTemplate(_characters, reapplyUpgradeLevels: IsOnlineSession);
            }
        }
    }

    private void ApplyCharacterCatalogTemplate(CharacterProfile[] characters, bool reapplyUpgradeLevels)
    {
        if (characters == null || _serverCharacterCatalog.Count == 0) return;

        for (int i = 0; i < characters.Length; i++)
        {
            var c = characters[i];
            if (!_serverCharacterCatalog.TryGetValue(c.Id, out var sc)) continue;

            if (!string.IsNullOrWhiteSpace(sc.Name)) c.Name = sc.Name.Trim();
            if (!string.IsNullOrWhiteSpace(sc.Role)) c.Role = sc.Role.Trim();

            int baseDmg = sc.BaseDamage > 0 ? sc.BaseDamage : c.Damage;
            int baseHp = sc.BaseHealth > 0 ? sc.BaseHealth : c.Health;
            int baseDef = sc.BaseDefense >= 0 ? sc.BaseDefense : c.Defense;

            if (reapplyUpgradeLevels)
            {
                c.Damage = Mathf.Min(MaxCombatStatValue, baseDmg + Mathf.Max(0, c.DamageLevel) * DamagePerUpgradeLevel);
                c.Health = baseHp + Mathf.Max(0, c.HealthLevel) * HealthPerUpgradeLevel;
                c.Defense = Mathf.Min(MaxCombatStatValue, baseDef + Mathf.Max(0, c.DefenseLevel) * DefensePerUpgradeLevel);
            }
            else
            {
                c.Damage = baseDmg;
                c.Health = baseHp;
                c.Defense = baseDef;
            }

            c.RedRadishCost = Mathf.Max(0, sc.SpawnCostRed);
            c.WhiteRadishCost = Mathf.Max(0, sc.SpawnCostWhite);
            if (sc.CooldownMs > 0)
            {
                c.DeployCooldownSeconds = sc.CooldownMs / 1000f;
            }

            if (sc.IsDefault)
            {
                c.Price = 0;
                c.AltPrice = 0;
            }
            else if (sc.PriceCoins.HasValue && sc.PriceCoins.Value > 0 && sc.PriceRau.HasValue && sc.PriceRau.Value > 0)
            {
                c.Price = sc.PriceCoins.Value;
                c.Currency = CurrencyType.Gold;
                c.AltPrice = sc.PriceRau.Value;
                c.AltCurrency = CurrencyType.Rau;
            }
            else if (sc.PriceCoins.HasValue && sc.PriceCoins.Value > 0)
            {
                c.Price = sc.PriceCoins.Value;
                c.Currency = CurrencyType.Gold;
                c.AltPrice = 0;
            }
            else if (sc.PriceRau.HasValue && sc.PriceRau.Value > 0)
            {
                c.Price = sc.PriceRau.Value;
                c.Currency = CurrencyType.Rau;
                c.AltPrice = 0;
            }
        }
    }

    private static bool TryReadConfigInt(Dictionary<string, JsonElement> map, string key, out int value)
    {
        value = 0;
        if (map == null || !map.TryGetValue(key, out var el)) return false;
        return TryReadJsonInt(el, out value);
    }

    private static bool TryReadConfigInt(JsonElement obj, string key, out int value)
    {
        value = 0;
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var el)) return false;
        return TryReadJsonInt(el, out value);
    }

    private static bool TryReadJsonInt(JsonElement el, out int value)
    {
        value = 0;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int num))
        {
            value = num;
            return true;
        }
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out int parsed))
        {
            value = parsed;
            return true;
        }
        return false;
    }

    private static bool TryReadConfigBool(Dictionary<string, JsonElement> map, string key, out bool value)
    {
        value = false;
        if (map == null || !map.TryGetValue(key, out var el)) return false;
        if (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False)
        {
            value = el.GetBoolean();
            return true;
        }
        if (el.ValueKind == JsonValueKind.String && bool.TryParse(el.GetString(), out bool parsed))
        {
            value = parsed;
            return true;
        }
        return false;
    }

    public void ApplyServerRename(string newName, int remainingRenameCards)
    {
        if (!string.IsNullOrWhiteSpace(newName))
        {
            PlayerName = newName.Trim();
        }

        if (remainingRenameCards <= 0)
        {
            _itemQuantities.Remove(RenameCardItemId);
        }
        else
        {
            _itemQuantities[RenameCardItemId] = remainingRenameCards;
        }

        SaveToDisk();
        EmitSignal(SignalName.InventoryChanged);
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
    }

    private void ApplyServerBalance(BalanceDto balance, long? fallbackBalanceAfter = null, CurrencyType? fallbackCurrency = null)
    {
        if (balance != null)
        {
            Coins = (int)Math.Clamp(balance.Coins, 0L, int.MaxValue);
            Rau = (int)Math.Clamp(balance.Rau, 0L, int.MaxValue);
            return;
        }

        if (fallbackBalanceAfter.HasValue && fallbackCurrency.HasValue)
        {
            int nextVal = (int)Math.Clamp(fallbackBalanceAfter.Value, 0L, int.MaxValue);
            if (fallbackCurrency.Value == CurrencyType.Rau) Rau = nextVal;
            else Coins = nextVal;
        }
    }

    public void ApplyServerCharacterUnlock(BuyCharacterResultDto dto, CurrencyType spentCurrency, bool autoSelect = false)
    {
        if (dto == null) return;

        ApplyServerBalance(dto.Balance, dto.BalanceAfter, spentCurrency);

        int unlockedIndex = -1;
        if (_characters != null)
        {
            for (int i = 0; i < _characters.Length; i++)
            {
                if (_characters[i].Id != dto.CharacterId) continue;
                _characters[i].IsUnlocked = true;
                unlockedIndex = i;
                break;
            }
        }

        if (autoSelect && unlockedIndex >= 0)
        {
            SelectedCharacterIndex = unlockedIndex;
            if (IsOnlineSession && ApiClient.Instance != null)
            {
                _ = ApiClient.Instance.SelectCharacterAsync(dto.CharacterId);
            }
        }

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        if (autoSelect && unlockedIndex >= 0)
        {
            EmitSignal(SignalName.SelectedCharacterChanged, SelectedCharacterIndex);
        }
        EmitSignal(SignalName.InventoryChanged);
    }

    public void ApplyServerSkinUnlock(BuySkinResultDto dto, CurrencyType spentCurrency, bool autoEquip = true)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.SkinId)) return;

        ApplyServerBalance(dto.Balance, dto.BalanceAfter, spentCurrency);

        string skinId = dto.SkinId.Trim();
        if (skinId == "hat_pink") IsHatUnlocked = true;
        else if (skinId != "outfit_default") _unlockedExtraSkins.Add(skinId);

        if (autoEquip)
        {
            EquippedShopSkinId = skinId;
            if (skinId == "outfit_default") EquippedSkinIndex = 0;
            else if (skinId == "hat_pink") EquippedSkinIndex = 1;

            if (IsOnlineSession && ApiClient.Instance != null)
            {
                _ = ApiClient.Instance.EquipSkinAsync(EquippedShopSkinId);
            }
        }

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
    }

    public void ApplyServerItemBought(BuyItemResultDto dto, CurrencyType spentCurrency)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.ItemId)) return;

        ApplyServerBalance(dto.Balance, dto.BalanceAfter, spentCurrency);

        string itemId = dto.ItemId.Trim();
        if (dto.NewQuantity > 0)
        {
            _itemQuantities[itemId] = dto.NewQuantity;
        }
        else if (dto.QuantityAdded > 0)
        {
            _itemQuantities[itemId] = GetItemQuantity(itemId) + dto.QuantityAdded;
        }
        RecordRecentItem(itemId);

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
    }

    public void ApplyServerCharacterUpgrade(UpgradeCharacterResultDto dto)
    {
        if (dto == null) return;

        ApplyServerBalance(dto.Balance, dto.BalanceAfter, CurrencyType.Gold);

        if (_characters != null)
        {
            for (int i = 0; i < _characters.Length; i++)
            {
                if (_characters[i].Id != dto.CharacterId) continue;
                if (dto.Levels != null)
                {
                    _characters[i].DamageLevel = Mathf.Max(0, dto.Levels.DamageLevel);
                    _characters[i].HealthLevel = Mathf.Max(0, dto.Levels.HealthLevel);
                    _characters[i].DefenseLevel = Mathf.Max(0, dto.Levels.DefenseLevel);
                }
                if (dto.Stats != null)
                {
                    _characters[i].Damage = Mathf.Clamp(dto.Stats.Damage, 0, MaxCombatStatValue);
                    _characters[i].Health = Mathf.Max(1, dto.Stats.Health);
                    _characters[i].Defense = Mathf.Clamp(dto.Stats.Defense, 0, MaxCombatStatValue);
                }
                break;
            }
        }

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
    }

    public void ApplyServerOpenGift(OpenGiftResultDto dto, out List<GiftRewardEntry> rewards, out string rewardSummary)
    {
        rewards = new List<GiftRewardEntry>();
        rewardSummary = string.Empty;
        if (dto == null || string.IsNullOrWhiteSpace(dto.GiftId)) return;

        if (dto.RemainingQuantity > 0)
        {
            _itemQuantities[dto.GiftId] = dto.RemainingQuantity;
        }
        else
        {
            _itemQuantities.Remove(dto.GiftId);
        }

        var payload = dto.Rewards;
        if (dto.Balance != null)
        {
            ApplyServerBalance(dto.Balance);
        }
        else if (payload != null)
        {
            Coins += Mathf.Max(0, payload.Coins);
            Rau += Mathf.Max(0, payload.Rau);
        }

        var summaryParts = new List<string>();
        if (payload != null)
        {
            if (payload.Coins > 0)
            {
                rewards.Add(new GiftRewardEntry
                {
                    Name = "Vàng Chợ",
                    AmountText = $"+{payload.Coins:N0}",
                    IconPath = "res://assets/sprites/icons/coin.png",
                    AccentColor = new Color(1.0f, 0.84f, 0.25f, 1f)
                });
                summaryParts.Add($"+{payload.Coins:N0} Vàng");
            }

            if (payload.Rau > 0)
            {
                rewards.Add(new GiftRewardEntry
                {
                    Name = "Rau Sạch",
                    AmountText = $"+{payload.Rau:N0}",
                    IconPath = "res://assets/sprites/icons/rau.png",
                    AccentColor = new Color(0.45f, 0.94f, 0.45f, 1f)
                });
                summaryParts.Add($"+{payload.Rau:N0} Rau");
            }

            if (payload.Items != null)
            {
                foreach (var item in payload.Items)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.ItemId) || item.Quantity <= 0) continue;
                    _itemQuantities[item.ItemId] = GetItemQuantity(item.ItemId) + item.Quantity;
                    RecordRecentItem(item.ItemId);

                    var meta = GameCatalog.FindConsumable(item.ItemId);
                    string itemName = meta?.Name ?? item.ItemId;
                    rewards.Add(new GiftRewardEntry
                    {
                        Name = itemName,
                        AmountText = $"x{item.Quantity}",
                        IconPath = meta?.IconPath ?? "res://assets/sprites/icons/battle/icon_item_gift_pouch.png",
                        IconTint = meta?.IconTint ?? Colors.White,
                        AccentColor = new Color(0.55f, 0.95f, 0.72f, 1f)
                    });
                    summaryParts.Add($"x{item.Quantity} {itemName}");
                }
            }
        }

        var giftMeta = GameCatalog.FindGiftBag(dto.GiftId);
        string bagName = giftMeta?.Name ?? "Túi Quà";
        rewardSummary = summaryParts.Count > 0
            ? $"Đã mở {bagName}: {string.Join(" · ", summaryParts)}!"
            : $"Đã mở {bagName}!";

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
    }

    public void ApplyServerGachaStatus(GachaStatusDto dto)
    {
        if (dto == null) return;

        if (dto.TicketPrice != null)
        {
            if (dto.TicketPrice.Coins > 0) EffectiveTicketPriceGold = dto.TicketPrice.Coins;
            if (dto.TicketPrice.Rau > 0) EffectiveTicketPriceRau = dto.TicketPrice.Rau;
        }

        if (dto.Banner != null)
        {
            if (dto.Banner.PityMax > 0) EffectiveGachaPityLimit = dto.Banner.PityMax;

            if (dto.Banner.Milestones != null)
            {
                _claimedGachaMilestones.Clear();
                foreach (var m in dto.Banner.Milestones)
                {
                    if (m != null && m.Claimed)
                    {
                        _claimedGachaMilestones.Add(m.PullsRequired);
                    }
                }
            }
        }

        if (dto.PlayerState != null)
        {
            GachaTickets = Mathf.Max(0, dto.PlayerState.GachaTickets);
            GachaPityCount = Mathf.Max(0, dto.PlayerState.PityCount);
            GachaMilestoneProgress = Mathf.Max(0, dto.PlayerState.MilestoneProgress);
            ApplyServerBalance(dto.PlayerState.Balance);
        }

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
    }

    public void ApplyServerBuyGachaTickets(BuyGachaTicketsResultDto dto, CurrencyType spentCurrency)
    {
        if (dto == null) return;

        ApplyServerBalance(dto.Balance, dto.BalanceAfter, spentCurrency);
        if (dto.GachaTickets > 0 || !dto.AlreadyProcessed)
        {
            GachaTickets = Mathf.Max(0, dto.GachaTickets);
        }

        RecordRecentItem("res_gacha_ticket");
        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
    }

    public List<GachaRewardResult> ApplyServerGachaPull(GachaPullResultDto dto)
    {
        var visualResults = new List<GachaRewardResult>();
        if (dto == null) return visualResults;

        LastAutoClaimedMilestones.Clear();

        if (dto.PlayerState != null)
        {
            GachaTickets = Mathf.Max(0, dto.PlayerState.GachaTickets);
            GachaPityCount = Mathf.Max(0, dto.PlayerState.PityCount);
            GachaMilestoneProgress = Mathf.Max(0, dto.PlayerState.MilestoneProgress);
            ApplyServerBalance(dto.PlayerState.Balance);
        }

        if (dto.Results != null)
        {
            foreach (var r in dto.Results)
            {
                if (r == null) continue;
                GachaRarity rarity = ParseGachaRarity(r.Rarity);
                string type = (r.RewardType ?? string.Empty).Trim().ToLowerInvariant();
                string noteSuffix = r.TriggeredPity ? " · Đảm bảo mốc hiếm!" : string.Empty;

                if (type == "coins")
                {
                    visualResults.Add(new GachaRewardResult
                    {
                        Name = "Vàng Chợ",
                        AmountText = $"+{r.Amount:N0}",
                        IconPath = "res://assets/sprites/icons/coin.png",
                        Rarity = rarity,
                        Note = (rarity >= GachaRarity.Uncommon ? "Gói Vàng lớn" : "Tài nguyên") + noteSuffix
                    });
                }
                else if (type == "rau")
                {
                    visualResults.Add(new GachaRewardResult
                    {
                        Name = "Rau Sạch",
                        AmountText = $"+{r.Amount:N0}",
                        IconPath = "res://assets/sprites/icons/rau.png",
                        Rarity = rarity,
                        Note = (rarity >= GachaRarity.Uncommon ? "Gói Rau lớn" : "Tài nguyên") + noteSuffix
                    });
                }
                else if (type == "gacha_ticket")
                {
                    RecordRecentItem("res_gacha_ticket");
                    visualResults.Add(new GachaRewardResult
                    {
                        Name = "Vé Rương May Mắn",
                        AmountText = $"x{r.Amount}",
                        IconPath = "res://assets/sprites/icons/ticket.png",
                        Rarity = rarity,
                        Note = $"Hoàn thêm {r.Amount} Vé" + noteSuffix
                    });
                }
                else if (type == "character")
                {
                    CharacterProfile matchedChar = null;
                    if (int.TryParse(r.RewardRef, out int charId) && _characters != null)
                    {
                        foreach (var c in _characters)
                        {
                            if (c.Id == charId)
                            {
                                matchedChar = c;
                                if (!r.IsDuplicate) c.IsUnlocked = true;
                                break;
                            }
                        }
                    }

                    if (r.IsDuplicate)
                    {
                        visualResults.Add(new GachaRewardResult
                        {
                            Name = matchedChar != null ? $"{matchedChar.Name} (Trùng)" : "Vàng Quy Đổi",
                            AmountText = $"+{r.ConvertedToCoins:N0} Vàng",
                            IconPath = "res://assets/sprites/icons/coin.png",
                            Rarity = rarity,
                            Note = "Đã sở hữu · Quy đổi Vàng" + noteSuffix
                        });
                    }
                    else
                    {
                        visualResults.Add(new GachaRewardResult
                        {
                            Name = matchedChar?.Name ?? $"Nhân vật #{r.RewardRef}",
                            AmountText = "Mở khóa",
                            IconPath = "res://assets/sprites/icons/avatar_character.png",
                            IconTint = matchedChar?.Tint ?? Colors.White,
                            Rarity = rarity,
                            Note = (matchedChar != null ? $"Nhân vật mới ({matchedChar.Role})" : "Nhân vật mới") + noteSuffix
                        });
                    }
                }
                else if (type == "skin")
                {
                    string skinId = r.RewardRef ?? string.Empty;
                    SkinItemMeta skinMeta = FindSkinMeta(skinId);
                    if (!r.IsDuplicate && !string.IsNullOrWhiteSpace(skinId))
                    {
                        if (skinId == "hat_pink") IsHatUnlocked = true;
                        else if (skinId != "outfit_default") _unlockedExtraSkins.Add(skinId);
                    }

                    if (r.IsDuplicate)
                    {
                        visualResults.Add(new GachaRewardResult
                        {
                            Name = skinMeta != null ? $"{skinMeta.Name} (Trùng)" : "Vàng Quy Đổi",
                            AmountText = $"+{r.ConvertedToCoins:N0} Vàng",
                            IconPath = "res://assets/sprites/icons/coin.png",
                            Rarity = rarity,
                            Note = "Đã sở hữu · Quy đổi Vàng" + noteSuffix
                        });
                    }
                    else
                    {
                        visualResults.Add(new GachaRewardResult
                        {
                            Name = skinMeta?.Name ?? skinId,
                            AmountText = "Mở khóa",
                            IconPath = skinMeta?.IconPath ?? "res://assets/sprites/icons/ao_dai.png",
                            IconTint = skinMeta?.IconTint ?? Colors.White,
                            Rarity = rarity,
                            Note = "Trang phục hiếm" + noteSuffix
                        });
                    }
                }
                else
                {
                    // item / gift_bag
                    string itemId = r.RewardRef ?? string.Empty;
                    int qty = Mathf.Max(1, r.Amount);
                    if (!string.IsNullOrWhiteSpace(itemId))
                    {
                        _itemQuantities[itemId] = GetItemQuantity(itemId) + qty;
                        RecordRecentItem(itemId);
                    }

                    var giftMeta = GameCatalog.FindGiftBag(itemId);
                    var consMeta = GameCatalog.FindConsumable(itemId);
                    visualResults.Add(new GachaRewardResult
                    {
                        Name = giftMeta?.Name ?? consMeta?.Name ?? itemId,
                        AmountText = $"x{qty}",
                        IconPath = giftMeta?.IconPath ?? consMeta?.IconPath ?? "res://assets/sprites/icons/battle/icon_item_gift_pouch.png",
                        IconTint = giftMeta?.IconTint ?? consMeta?.IconTint ?? Colors.White,
                        Rarity = rarity,
                        Note = (giftMeta != null ? "Mở trong Túi đồ -> Túi quà" : (consMeta?.Summary ?? "Vật phẩm")) + noteSuffix
                    });
                }
            }
        }

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        return visualResults;
    }

    public GachaRewardResult ApplyServerClaimGachaMilestone(ClaimGachaMilestoneResultDto dto)
    {
        if (dto == null) return null;

        _claimedGachaMilestones.Add(dto.PullsRequired);

        if (dto.PlayerState != null)
        {
            GachaTickets = Mathf.Max(0, dto.PlayerState.GachaTickets);
            ApplyServerBalance(dto.PlayerState.Balance);
        }

        var rw = dto.Reward;
        GachaRewardResult result;
        if (rw != null && !string.IsNullOrWhiteSpace(rw.ItemId) && (rw.Amount ?? 0) > 0)
        {
            int qty = rw.Amount.Value;
            _itemQuantities[rw.ItemId] = GetItemQuantity(rw.ItemId) + qty;
            RecordRecentItem(rw.ItemId);
            var consMeta = GameCatalog.FindConsumable(rw.ItemId);
            var giftMeta = GameCatalog.FindGiftBag(rw.ItemId);
            result = new GachaRewardResult
            {
                Name = giftMeta?.Name ?? consMeta?.Name ?? rw.ItemId,
                AmountText = $"x{qty}",
                IconPath = giftMeta?.IconPath ?? consMeta?.IconPath ?? "res://assets/sprites/icons/battle/icon_item_herbal_tea.png",
                IconTint = giftMeta?.IconTint ?? consMeta?.IconTint ?? Colors.White,
                Rarity = GachaRarity.Uncommon,
                Note = $"Quà mốc {dto.PullsRequired} lượt"
            };
        }
        else if (rw != null && (rw.GachaTickets ?? 0) > 0)
        {
            RecordRecentItem("res_gacha_ticket");
            result = new GachaRewardResult
            {
                Name = "Vé Rương May Mắn",
                AmountText = $"x{rw.GachaTickets.Value}",
                IconPath = "res://assets/sprites/icons/ticket.png",
                Rarity = GachaRarity.Rare,
                Note = $"Quà mốc {dto.PullsRequired} lượt"
            };
        }
        else if (rw != null && (rw.Rau ?? 0) > 0 && (rw.Coins ?? 0) <= 0)
        {
            result = new GachaRewardResult
            {
                Name = "Rau Sạch",
                AmountText = $"+{rw.Rau.Value:N0}",
                IconPath = "res://assets/sprites/icons/rau.png",
                Rarity = GachaRarity.Rare,
                Note = $"Quà mốc {dto.PullsRequired} lượt"
            };
        }
        else
        {
            int coinsVal = rw?.Coins ?? 0;
            int rauVal = rw?.Rau ?? 0;
            string amountText = coinsVal > 0 && rauVal > 0
                ? $"+{coinsVal:N0} Vàng · +{rauVal:N0} Rau"
                : $"+{coinsVal:N0}";
            result = new GachaRewardResult
            {
                Name = dto.PullsRequired >= 30 ? "Lộc Lớn Chợ Phiên" : "Vàng Chợ",
                AmountText = amountText,
                IconPath = "res://assets/sprites/icons/coin.png",
                Rarity = dto.PullsRequired >= 30 ? GachaRarity.Epic : GachaRarity.Common,
                Note = $"Quà mốc {dto.PullsRequired} lượt"
            };
        }

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        return result;
    }

    public static MarketTradeListing MapServerMarketListing(MarketListingDto dto)
    {
        if (dto == null) return null;

        TradeAssetType sellerGiveType = ParseTradeAssetType(dto.GiveType);
        TradeAssetType sellerReceiveType = ParseTradeAssetType(dto.ReceiveType);

        if (dto.IsMine)
        {
            return new MarketTradeListing
            {
                Id = dto.Id,
                SellerName = "Sạp của bạn",
                IsPlayerOwned = true,
                GiveType = sellerGiveType,
                GiveItemId = dto.GiveItemId,
                GiveAmount = dto.GiveAmount,
                ReceiveType = sellerReceiveType,
                ReceiveItemId = dto.ReceiveItemId,
                ReceiveAmount = dto.ReceiveAmount
            };
        }

        // Góc nhìn người mua trên ShopScreen: Give = bạn phải đưa (seller.receive), Receive = bạn nhận về (seller.give)
        return new MarketTradeListing
        {
            Id = dto.Id,
            SellerName = string.IsNullOrWhiteSpace(dto.SellerName) ? "Tiểu thương" : dto.SellerName.Trim(),
            IsPlayerOwned = false,
            GiveType = sellerReceiveType,
            GiveItemId = dto.ReceiveItemId,
            GiveAmount = dto.ReceiveAmount,
            ReceiveType = sellerGiveType,
            ReceiveItemId = dto.GiveItemId,
            ReceiveAmount = dto.GiveAmount
        };
    }

    public void ApplyServerMarketListingCreated(MarketListingDto created)
    {
        if (created == null) return;

        ApplyLocalAssetDelta(created.GiveType, created.GiveItemId, -Mathf.Max(0, created.GiveAmount));
        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
    }

    public void ApplyServerMarketListingCancelled(CancelMarketListingResultDto result)
    {
        if (result?.Refunded == null) return;

        ApplyLocalAssetDelta(result.Refunded.Type, result.Refunded.ItemId, Mathf.Max(0, result.Refunded.Amount));
        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
    }

    public void ApplyServerMarketListingBought(BuyMarketListingResultDto result)
    {
        if (result == null) return;

        if (result.BuyerBalance != null)
        {
            ApplyServerBalance(result.BuyerBalance);
        }

        if (result.Paid != null && string.Equals(result.Paid.Type, "Item", StringComparison.OrdinalIgnoreCase))
        {
            ApplyLocalAssetDelta(result.Paid.Type, result.Paid.ItemId, -Mathf.Max(0, result.Paid.Amount));
        }

        if (result.Received != null && string.Equals(result.Received.Type, "Item", StringComparison.OrdinalIgnoreCase))
        {
            ApplyLocalAssetDelta(result.Received.Type, result.Received.ItemId, Mathf.Max(0, result.Received.Amount));
        }

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.InventoryChanged);
    }

    private void ApplyLocalAssetDelta(string assetType, string itemId, int delta)
    {
        if (delta == 0) return;
        TradeAssetType type = ParseTradeAssetType(assetType);
        switch (type)
        {
            case TradeAssetType.Gold:
                Coins = Mathf.Max(0, Coins + delta);
                break;
            case TradeAssetType.Rau:
                Rau = Mathf.Max(0, Rau + delta);
                break;
            case TradeAssetType.Item:
                if (string.IsNullOrWhiteSpace(itemId)) return;
                int next = GetItemQuantity(itemId) + delta;
                if (next <= 0) _itemQuantities.Remove(itemId);
                else
                {
                    _itemQuantities[itemId] = next;
                    if (delta > 0) RecordRecentItem(itemId);
                }
                break;
        }
    }

    private static TradeAssetType ParseTradeAssetType(string raw)
    {
        if (string.Equals(raw, "Gold", StringComparison.OrdinalIgnoreCase)) return TradeAssetType.Gold;
        if (string.Equals(raw, "Rau", StringComparison.OrdinalIgnoreCase)) return TradeAssetType.Rau;
        return TradeAssetType.Item;
    }

    private static GachaRarity ParseGachaRarity(string raw)
    {
        if (Enum.TryParse<GachaRarity>(raw, ignoreCase: true, out var parsed))
        {
            return parsed;
        }
        return GachaRarity.Common;
    }

    private static SkinItemMeta FindSkinMeta(string skinId)
    {
        if (string.IsNullOrWhiteSpace(skinId)) return null;
        foreach (var s in GameCatalog.Skins)
        {
            if (string.Equals(s.Id, skinId, StringComparison.Ordinal)) return s;
        }
        return null;
    }

    public void ApplyServerClaimSeasonReward(ClaimSeasonRewardResultDto dto, out string rewardSummary)
    {
        rewardSummary = string.Empty;
        if (dto == null) return;

        _claimedSeasonRankRewards.Add(dto.Tier);

        if (dto.PlayerState != null)
        {
            GachaTickets = Mathf.Max(0, dto.PlayerState.GachaTickets);
            ApplyServerBalance(dto.PlayerState.Balance);
        }

        var parts = new List<string>(3);
        if (dto.Reward != null)
        {
            if (dto.Reward.Coins > 0) parts.Add($"+{dto.Reward.Coins:N0} Vàng");
            if (dto.Reward.Rau > 0) parts.Add($"+{dto.Reward.Rau:N0} Rau");
            if (dto.Reward.GachaTickets > 0)
            {
                RecordRecentItem("res_gacha_ticket");
                parts.Add($"+{dto.Reward.GachaTickets} Vé");
            }
        }
        rewardSummary = string.Join(" · ", parts);

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        if ((dto.Reward?.GachaTickets ?? 0) > 0)
        {
            EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        }
        EmitSignal(SignalName.SeasonRewardsChanged);
    }

    public void BuildServerMatchStartPayload(
        out int[] characterIds,
        out string[] battleItemIds,
        out Dictionary<string, object> customConfig)
    {
        var charIds = new List<int>();
        if (_characters != null && ActiveMatchCharacterIndices != null)
        {
            foreach (int idx in ActiveMatchCharacterIndices)
            {
                if (idx >= 0 && idx < _characters.Length && _characters[idx].IsUnlocked && !charIds.Contains(_characters[idx].Id))
                {
                    charIds.Add(_characters[idx].Id);
                }
            }
        }
        if (charIds.Count == 0)
        {
            int fallbackId = ActiveCharacter?.Id ?? 0;
            charIds.Add(fallbackId);
        }
        characterIds = charIds.ToArray();

        var items = new List<string>();
        if (ActiveMatchItemIds != null)
        {
            foreach (string id in ActiveMatchItemIds)
            {
                if (string.IsNullOrWhiteSpace(id) || items.Contains(id)) continue;
                if (id == RenameCardItemId || id.StartsWith("gift_", StringComparison.OrdinalIgnoreCase)) continue;
                if (GetItemQuantity(id) >= 1)
                {
                    items.Add(id);
                }
            }
        }
        battleItemIds = items.ToArray();

        customConfig = SelectedPlayType == PlayMatchType.Custom
            ? new Dictionary<string, object>
            {
                ["spectatorCount"] = CustomSpectatorCount,
                ["matchMinutes"] = CustomMatchMinutes,
                ["startingRedRadish"] = CustomStartingRedRadish,
                ["startingWhiteRadish"] = CustomStartingWhiteRadish,
                ["allowConsumables"] = CustomAllowConsumables,
                ["isPrivate"] = CustomIsPrivate
            }
            : null;
    }

    public void ApplyServerMatchStarted(StartMatchResultDto dto)
    {
        if (dto == null) return;
        ActiveServerMatchId = dto.MatchId ?? string.Empty;
        _preConsumedOnlineMatchItems.Clear();

        bool inventoryChanged = false;
        if (dto.Loadout?.ItemIds != null)
        {
            foreach (string itemId in dto.Loadout.ItemIds)
            {
                if (string.IsNullOrWhiteSpace(itemId)) continue;
                _preConsumedOnlineMatchItems.Add(itemId);
                int next = GetItemQuantity(itemId) - 1;
                if (next <= 0) _itemQuantities.Remove(itemId);
                else _itemQuantities[itemId] = next;
                inventoryChanged = true;
            }
        }

        if (inventoryChanged)
        {
            SaveToDisk();
            EmitSignal(SignalName.InventoryChanged);
        }
    }

    public void ApplyServerMatchFinished(FinishMatchResultDto dto)
    {
        ActiveServerMatchId = string.Empty;
        _preConsumedOnlineMatchItems.Clear();
        if (dto == null) return;

        bool alreadyApplied = !string.IsNullOrWhiteSpace(dto.MatchId)
            && string.Equals(_lastAppliedFinishedMatchId, dto.MatchId, StringComparison.OrdinalIgnoreCase);

        if (!alreadyApplied)
        {
            if (!string.IsNullOrWhiteSpace(dto.MatchId))
            {
                _lastAppliedFinishedMatchId = dto.MatchId;
            }

            ApplyServerBalance(dto.Balance);

            bool ticketChanged = false;
            bool inventoryChanged = false;
            if (dto.Balance?.GachaTickets is int serverTickets && serverTickets >= 0)
            {
                if (serverTickets != GachaTickets)
                {
                    GachaTickets = serverTickets;
                    ticketChanged = true;
                }
            }
            else if ((dto.Rewards?.GachaTicketsDelta ?? 0) > 0)
            {
                GachaTickets += dto.Rewards.GachaTicketsDelta;
                ticketChanged = true;
            }
            if ((dto.Rewards?.GachaTicketsDelta ?? 0) > 0)
            {
                RecordRecentItem("res_gacha_ticket");
                inventoryChanged = true;
            }

            if (dto.Rewards?.UnlockedCharacterId is int unlockedCharId && unlockedCharId >= 0)
            {
                var unlockedCh = FindCharacterById(unlockedCharId);
                if (unlockedCh != null && !unlockedCh.IsUnlocked)
                {
                    unlockedCh.IsUnlocked = true;
                    inventoryChanged = true;
                }
                HasClaimedFirstWinHero = true;
            }
            if (dto.Rewards?.FirstWinHeroApplied == true)
            {
                HasClaimedFirstWinHero = true;
            }
            if (dto.Rewards?.FirstWinOfDayApplied == true)
            {
                LastFirstWinDateKey = DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");
            }

            if (!string.IsNullOrWhiteSpace(dto.Rewards?.BonusItemId) && dto.Rewards.BonusItemAmount > 0)
            {
                string itemId = dto.Rewards.BonusItemId.Trim();
                _itemQuantities[itemId] = GetItemQuantity(itemId) + dto.Rewards.BonusItemAmount;
                RecordRecentItem(itemId);
                inventoryChanged = true;
            }

            if (dto.Progression != null)
            {
                PlayerLevel = Mathf.Max(1, dto.Progression.Level);
                PlayerExp = Mathf.Max(0, dto.Progression.Exp);
                CurrentSeasonRankIndex = Mathf.Clamp(dto.Progression.RankTier, 0, 6);
                CurrentRankPoints = Mathf.Max(0, dto.Progression.RankPoints);
                HighestRankIndex = Mathf.Clamp(Mathf.Max(dto.Progression.HighestRankTier, CurrentSeasonRankIndex), 0, 6);
            }

            if (!string.Equals(dto.PlayType, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                TotalMatches++;
                if (string.Equals(dto.Result, "win", StringComparison.OrdinalIgnoreCase))
                {
                    TotalWins++;
                }
            }

            RefreshSquadSlotUnlocks();
            SaveToDisk();
            EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
            if (ticketChanged) EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
            if (inventoryChanged) EmitSignal(SignalName.InventoryChanged);
            EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
            EmitSignal(SignalName.SeasonRewardsChanged);
        }

        if (dto.NewlyUnlockedFrameIndices != null && dto.NewlyUnlockedFrameIndices.Count > 0)
        {
            UnlockAvatarFramesFromServer(dto.NewlyUnlockedFrameIndices);
        }

        bool summaryMatches = LastMatchSummary != null
            && (string.IsNullOrWhiteSpace(dto.MatchId)
                || string.IsNullOrWhiteSpace(LastMatchSummary.MatchId)
                || string.Equals(LastMatchSummary.MatchId, dto.MatchId, StringComparison.OrdinalIgnoreCase));

        if (summaryMatches)
        {
            if (dto.Rewards != null)
            {
                LastMatchSummary.CoinsDelta = dto.Rewards.CoinsDelta;
                LastMatchSummary.RauDelta = dto.Rewards.RauDelta;
                LastMatchSummary.ExpDelta = dto.Rewards.ExpDelta;
                LastMatchSummary.RpDelta = dto.Rewards.RpDelta;
                LastMatchSummary.GachaTicketsDelta = Mathf.Max(0, dto.Rewards.GachaTicketsDelta);
                LastMatchSummary.BonusItemId = dto.Rewards.BonusItemId?.Trim() ?? string.Empty;
                LastMatchSummary.BonusItemAmount = Mathf.Max(0, dto.Rewards.BonusItemAmount);
                LastMatchSummary.UnlockedCharacterId = dto.Rewards.UnlockedCharacterId ?? -1;
                LastMatchSummary.FirstWinHeroApplied = dto.Rewards.FirstWinHeroApplied;
                LastMatchSummary.FirstWinOfDayApplied = dto.Rewards.FirstWinOfDayApplied;
                LastMatchSummary.MilestoneTicketApplied = dto.Rewards.MilestoneTicketApplied;
                LastMatchSummary.BonusReasonLabel = dto.Rewards.BonusReasonLabel ?? string.Empty;
                LastMatchSummary.PartyBonusApplied = dto.Rewards.PartyBonusApplied;
                LastMatchSummary.PartyBonusCoins = Mathf.Max(0, dto.Rewards.PartyBonusCoins);
                LastMatchSummary.PartyBonusExp = Mathf.Max(0, dto.Rewards.PartyBonusExp);
                if (LastMatchSummary.SelfRow != null)
                {
                    LastMatchSummary.SelfRow.RankPointsDelta = dto.Rewards.RpDelta;
                }
            }
            LastMatchSummary.RankTierAfter = CurrentSeasonRankIndex;
            LastMatchSummary.RankPointsAfter = CurrentRankPoints;
            LastMatchSummary.LevelAfter = PlayerLevel;
            LastMatchSummary.ExpAfter = PlayerExp;
            LastMatchSummary.ExpToNextLevel = dto.Progression?.ExpToNextLevel > 0 ? dto.Progression.ExpToNextLevel : PlayerExpToNextLevel;
            MatchSummaryUpdated?.Invoke(LastMatchSummary);
        }
    }

    public static FriendMeta MapServerFriendPeer(FriendPeerDto dto)
    {
        if (dto == null) return null;
        return new FriendMeta
        {
            Id = dto.PlayerId ?? string.Empty,
            PlayerCode = !string.IsNullOrWhiteSpace(dto.PlayerCode) ? dto.PlayerCode : dto.PlayerId,
            Name = !string.IsNullOrWhiteSpace(dto.DisplayName) ? dto.DisplayName.Trim() : "Tiểu thương",
            AvatarStyleIndex = PlayerAvatarCatalog.ClampIndex(dto.AvatarStyleIndex),
            Level = Mathf.Max(1, dto.Level),
            RankTier = Mathf.Clamp(dto.RankTier, 0, 6),
            RelationshipStatus = !string.IsNullOrWhiteSpace(dto.RelationshipStatus) ? dto.RelationshipStatus : (dto.Status ?? "none"),
            IsOnline = dto.IsOnline ?? false,
            IsInMatch = dto.IsInMatch ?? false,
            AffinityPoints = Mathf.Max(0, dto.AffinityPoints),
            AffinityLevel = Mathf.Max(0, dto.AffinityLevel)
        };
    }

    public void ApplyServerProfile(FullProfileDataDto dto)
    {
        if (dto?.Profile == null) return;

        var p = dto.Profile;
        IsOnlineSession = true;
        ServerUserId = !string.IsNullOrWhiteSpace(p.Id) ? p.Id.Trim() : (dto.User?.Id ?? string.Empty);

        PlayerId = !string.IsNullOrWhiteSpace(p.PlayerCode) ? p.PlayerCode.Trim() : DefaultPlayerId;
        PlayerName = !string.IsNullOrWhiteSpace(p.DisplayName) ? p.DisplayName.Trim() : DefaultPlayerName;
        AvatarStyleIndex = PlayerAvatarCatalog.ClampIndex(p.AvatarStyleIndex);
        AvatarFrameIndex = PlayerAvatarFrameCatalog.ClampIndex(p.AvatarFrameIndex);
        PlayerLevel = Mathf.Max(1, p.Level);
        PlayerExp = Mathf.Max(0, p.Exp);
        Coins = (int)Math.Clamp(p.Coins, 0L, int.MaxValue);
        Rau = (int)Math.Clamp(p.Rau, 0L, int.MaxValue);
        GachaTickets = Mathf.Max(0, p.GachaTickets);
        CurrentSeasonRankIndex = Mathf.Clamp(p.RankTier, 0, 6);
        CurrentRankPoints = Mathf.Max(0, p.RankPoints);
        HighestRankIndex = Mathf.Clamp(Mathf.Max(p.HighestRankTier, CurrentSeasonRankIndex), 0, 6);
        TotalMatches = Mathf.Max(0, p.TotalMatches);
        TotalWins = Mathf.Clamp(p.TotalWins, 0, TotalMatches);

        // Đồng bộ danh sách nhân vật đã mở & chỉ số nâng cấp từ server (khớp Backend: +5 DMG / +10 HP / +5 DEF mỗi cấp)
        _characters = CreateDefaultCharacters();
        ApplyCharacterCatalogTemplate(_characters, reapplyUpgradeLevels: false);
        for (int i = 0; i < _characters.Length; i++)
        {
            _characters[i].IsUnlocked = _characters[i].Id == 0;
        }
        if (dto.Characters != null)
        {
            foreach (var owned in dto.Characters)
            {
                for (int i = 0; i < _characters.Length; i++)
                {
                    if (_characters[i].Id != owned.CharacterId) continue;
                    int dmgLv = Mathf.Max(0, owned.DamageLevel);
                    int hpLv = Mathf.Max(0, owned.HealthLevel);
                    int defLv = Mathf.Max(0, owned.DefenseLevel);
                    _characters[i].IsUnlocked = true;
                    _characters[i].DamageLevel = dmgLv;
                    _characters[i].HealthLevel = hpLv;
                    _characters[i].DefenseLevel = defLv;
                    _characters[i].Damage = Mathf.Min(MaxCombatStatValue, _characters[i].Damage + dmgLv * DamagePerUpgradeLevel);
                    _characters[i].Health += hpLv * HealthPerUpgradeLevel;
                    _characters[i].Defense = Mathf.Min(MaxCombatStatValue, _characters[i].Defense + defLv * DefensePerUpgradeLevel);
                    break;
                }
            }
        }

        int selIndex = 0;
        for (int i = 0; i < _characters.Length; i++)
        {
            if (_characters[i].Id == p.SelectedCharacterId && _characters[i].IsUnlocked)
            {
                selIndex = i;
                break;
            }
        }
        SelectedCharacterIndex = selIndex;

        // Đồng bộ trang phục đã mở & trang phục đang mặc
        IsHatUnlocked = false;
        _unlockedExtraSkins.Clear();
        if (dto.UnlockedSkinIds != null)
        {
            foreach (string skinId in dto.UnlockedSkinIds)
            {
                if (string.IsNullOrWhiteSpace(skinId)) continue;
                if (skinId == "hat_pink") IsHatUnlocked = true;
                else if (skinId != "outfit_default") _unlockedExtraSkins.Add(skinId);
            }
        }
        EquippedShopSkinId = !string.IsNullOrWhiteSpace(p.EquippedSkinId) ? p.EquippedSkinId : "outfit_default";
        EquippedSkinIndex = EquippedShopSkinId == "hat_pink" && IsHatUnlocked ? 1 : 0;

        // Đồng bộ túi đồ từ server
        _itemQuantities.Clear();
        _recentItemIds.Clear();
        if (dto.Inventory != null)
        {
            foreach (var item in dto.Inventory)
            {
                if (string.IsNullOrWhiteSpace(item.ItemId) || item.Quantity <= 0) continue;
                _itemQuantities[item.ItemId] = item.Quantity;
                _recentItemIds.Add(item.ItemId);
            }
        }

        // Đồng bộ cấu hình chế độ chơi gần nhất (bao gồm customConfig)
        if (dto.MatchPreferences != null)
        {
            if (Enum.TryParse<PlayMatchType>(dto.MatchPreferences.PlayType, true, out var pt))
            {
                SelectedPlayType = pt;
            }
            SelectedTeamMode = GameCatalog.NormalizeAvailableTeamMode(
                string.Equals(dto.MatchPreferences.TeamMode, "2v2", StringComparison.OrdinalIgnoreCase)
                    ? TeamMode.Duo2v2
                    : TeamMode.Solo1v1);
            SelectedMapId = GameCatalog.ResolveMapForMode(dto.MatchPreferences.MapId, SelectedTeamMode, SelectedPlayType).Id;
            if (Enum.TryParse<BotDifficulty>(dto.MatchPreferences.BotDifficulty, true, out var diff))
            {
                SelectedBotDifficulty = diff;
            }

            var customCfg = dto.MatchPreferences.CustomConfig;
            if (customCfg != null)
            {
                if (TryReadConfigInt(customCfg, "spectatorCount", out int spec))
                    CustomSpectatorCount = GameCatalog.NormalizeSpectatorCount(spec);
                if (TryReadConfigInt(customCfg, "matchMinutes", out int mins))
                    CustomMatchMinutes = mins <= 0 ? 0 : Mathf.Clamp(mins, 1, 99);
                if (TryReadConfigInt(customCfg, "startingRedRadish", out int red))
                    CustomStartingRedRadish = red < 0 ? -1 : Mathf.Clamp(red, 0, 999);
                if (TryReadConfigInt(customCfg, "startingWhiteRadish", out int white))
                    CustomStartingWhiteRadish = white < 0 ? -1 : Mathf.Clamp(white, 0, 999);
                if (TryReadConfigBool(customCfg, "allowConsumables", out bool allowCons))
                    CustomAllowConsumables = allowCons;
                if (TryReadConfigBool(customCfg, "isPrivate", out bool isPriv))
                    CustomIsPrivate = isPriv;
            }
        }

        // Đồng bộ quà nhận một lần từ server
        _redeemedGiftcodes.Clear();
        const string framePrefix = "avatar_frame_unlock:";
        var unlockedFrames = new List<int>();
        if (dto.OneTimeClaims != null)
        {
            var claims = new HashSet<string>(dto.OneTimeClaims, StringComparer.OrdinalIgnoreCase);
            HasClaimedStarterShopGift = claims.Contains("starter_shop_gift");
            HasReceivedInventoryStarterGift = claims.Contains("inventory_starter_gift") || HasReceivedInventoryStarterGift;
            HasReceivedLuckBagGift = claims.Contains("luck_bag_gift") || HasReceivedLuckBagGift;
            HasReceivedRenameCardGift = claims.Contains("rename_card_gift") || HasReceivedRenameCardGift;
            HasReceivedBattleBoostersGift = claims.Contains("battle_boosters_gift") || HasReceivedBattleBoostersGift;
            HasClaimedFirstWinHero = claims.Contains("milestone:first_win_hero") || HasClaimedFirstWinHero;
            SquadCharSlot4Claimed = claims.Contains("squad_char_slot_4") || SquadCharSlot4Claimed;
            SquadCharSlot5Claimed = claims.Contains("squad_char_slot_5") || SquadCharSlot5Claimed;
            SquadItemSlot4Claimed = claims.Contains("squad_item_slot_4") || SquadItemSlot4Claimed;
            RefreshSquadSlotUnlocks();

            foreach (string key in claims)
            {
                if (string.IsNullOrWhiteSpace(key)) continue;
                if (key.StartsWith(framePrefix, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(key.AsSpan(framePrefix.Length), out int frameIndex))
                {
                    unlockedFrames.Add(frameIndex);
                }
                else if (key.StartsWith("giftcode:", StringComparison.OrdinalIgnoreCase) && key.Length > 9)
                {
                    _redeemedGiftcodes.Add(key.Substring(9).Trim().ToUpperInvariant());
                }
            }
        }

        PlayerAvatarFrameCatalog.SetDynamicUnlockedFrames(unlockedFrames);

        // Đồng bộ trạng thái đặt tên lần đầu & điểm danh 14 ngày từ server
        NeedsInitialNameSetup = dto.NeedsInitialNameSetup || PendingInitialNameSetup;
        if (dto.DailyLogin != null)
        {
            DailyLoginClaimedDays = Mathf.Clamp(dto.DailyLogin.ClaimedDays, 0, DailyLoginCatalog.TotalDays);
            DailyLoginLastClaimDate = dto.DailyLogin.LastClaimDate ?? string.Empty;
        }

        // Đồng bộ mốc thưởng Rank đã nhận
        _claimedSeasonRankRewards.Clear();
        if (dto.SeasonRewardClaims != null)
        {
            foreach (var claim in dto.SeasonRewardClaims)
            {
                _claimedSeasonRankRewards.Add(claim.Tier);
            }
        }

        if (dto.PrivacySettings != null)
        {
            PrivacyPublicProfile = dto.PrivacySettings.PublicProfile;
            PrivacyShowMatchHistory = dto.PrivacySettings.ShowMatchHistory;
            PrivacyShowRankStats = dto.PrivacySettings.ShowRankStats;
            PrivacyShowCharacters = dto.PrivacySettings.ShowCharacters;
            PrivacyAllowFriendRequests = dto.PrivacySettings.AllowFriendRequests;
        }

        SaveToDisk();
        EmitSignal(SignalName.CurrenciesChanged, Coins, Rau);
        EmitSignal(SignalName.SelectedCharacterChanged, SelectedCharacterIndex);
        EmitSignal(SignalName.InventoryChanged);
        EmitSignal(SignalName.GachaStateChanged, GachaTickets, GachaPityCount);
        EmitSignal(SignalName.MatchConfigChanged);
        EmitSignal(SignalName.ProfileChanged, PlayerName, AvatarStyleIndex);
        EmitSignal(SignalName.SeasonRewardsChanged);
        EmitSignal(SignalName.DailyLoginChanged, DailyLoginClaimedDays, CanClaimDailyLoginToday);
        EmitSignal(SignalName.PrivacySettingsChanged);
    }

    public void SaveToDisk()
    {
        try
        {
            var dto = new SaveDataDto
            {
                PlayerName = PlayerName,
                PlayerId = PlayerId,
                AvatarStyleIndex = AvatarStyleIndex,
                AvatarFrameIndex = AvatarFrameIndex,
                PlayerLevel = PlayerLevel,
                PlayerExp = PlayerExp,
                CurrentSeasonRankIndex = CurrentSeasonRankIndex,
                CurrentRankPoints = CurrentRankPoints,
                HighestRankIndex = HighestRankIndex,
                TotalMatches = TotalMatches,
                TotalWins = TotalWins,
                Coins = Coins,
                Rau = Rau,
                GachaTickets = GachaTickets,
                GachaPityCount = GachaPityCount,
                GachaMilestoneProgress = GachaMilestoneProgress,
                ClaimedGachaMilestones = new List<int>(_claimedGachaMilestones),
                ClaimedSeasonRankRewards = new List<int>(_claimedSeasonRankRewards),
                SelectedCharacterIndex = SelectedCharacterIndex,
                IsHatUnlocked = IsHatUnlocked,
                EquippedSkinIndex = EquippedSkinIndex,
                EquippedShopSkinId = EquippedShopSkinId,
                HasClaimedStarterShopGift = HasClaimedStarterShopGift,
                HasReceivedInventoryStarterGift = HasReceivedInventoryStarterGift,
                HasReceivedLuckBagGift = HasReceivedLuckBagGift,
                HasReceivedRenameCardGift = HasReceivedRenameCardGift,
                HasReceivedBattleBoostersGift = HasReceivedBattleBoostersGift,
                HasClaimedFirstWinHero = HasClaimedFirstWinHero,
                LastFirstWinDateKey = LastFirstWinDateKey,
                SquadCharSlot4Claimed = SquadCharSlot4Claimed,
                SquadCharSlot5Claimed = SquadCharSlot5Claimed,
                SquadItemSlot4Claimed = SquadItemSlot4Claimed,
                DailyLoginClaimedDays = DailyLoginClaimedDays,
                DailyLoginLastClaimDate = DailyLoginLastClaimDate,
                SelectedPlayType = (int)SelectedPlayType,
                SelectedTeamMode = (int)SelectedTeamMode,
                SelectedMapId = SelectedMapId,
                SelectedBotDifficulty = (int)SelectedBotDifficulty,
                CustomSpectatorCount = CustomSpectatorCount,
                CustomMatchMinutes = CustomMatchMinutes,
                CustomStartingRedRadish = CustomStartingRedRadish,
                CustomStartingWhiteRadish = CustomStartingWhiteRadish,
                CustomAllowConsumables = CustomAllowConsumables,
                CustomIsPrivate = CustomIsPrivate,
                ShowRedDotReminders = ShowRedDotReminders,
                PushNotificationsEnabled = PushNotificationsEnabled,
                HasPromptedNotificationPermission = HasPromptedNotificationPermission,
                PrivacyPublicProfile = PrivacyPublicProfile,
                PrivacyShowMatchHistory = PrivacyShowMatchHistory,
                PrivacyShowRankStats = PrivacyShowRankStats,
                PrivacyShowCharacters = PrivacyShowCharacters,
                PrivacyAllowFriendRequests = PrivacyAllowFriendRequests,
                PinTargetBehaviorMode = PinTargetBehaviorMode,
                PinTargetIgnoreMidRouteEnemies = PinTargetIgnoreMidRouteEnemies,
                DragDeployPinsTarget = DragDeployPinsTarget,
                ShowPinnedTargetMarker = ShowPinnedTargetMarker,
                ShowFloatingDamageNumbers = ShowFloatingDamageNumbers,
                CompactUnitOverheadUi = CompactUnitOverheadUi,
                ShowEdgeThreatAlerts = ShowEdgeThreatAlerts,
                CameraPanSensitivity = CameraPanSensitivity,
                AutoTrackCombatCamera = AutoTrackCombatCamera,
                ConfirmSurrenderDoubleTap = ConfirmSurrenderDoubleTap,
                BattleControlsOpacity = BattleControlsOpacity,
                OnboardingStagesByAccount = new Dictionary<string, int>(_onboardingStagesByAccount),
                Items = new Dictionary<string, int>(_itemQuantities),
                RecentItems = new List<string>(_recentItemIds),
                UnlockedExtraSkins = new List<string>(_unlockedExtraSkins),
                PlayerMarketListings = new List<MarketTradeListing>(_playerMarketListings),
                Characters = new List<CharacterSaveDto>(_characters.Length)
            };

            foreach (var ch in _characters)
            {
                dto.Characters.Add(new CharacterSaveDto
                {
                    Id = ch.Id,
                    Damage = ch.Damage,
                    Health = ch.Health,
                    Defense = ch.Defense,
                    IsUnlocked = ch.IsUnlocked
                });
            }

            string json = JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true });
            using var file = FileAccess.Open(SaveFilePath, FileAccess.ModeFlags.Write);
            if (file != null)
            {
                file.StoreString(json);
            }
            else
            {
                GD.PrintErr($"[PlayerDataManager] Không thể ghi file save: {FileAccess.GetOpenError()}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[PlayerDataManager] Lỗi lưu dữ liệu: {ex.Message}");
        }
    }

    private void LoadFromDisk()
    {
        if (!FileAccess.FileExists(SaveFilePath)) return;

        try
        {
            using var file = FileAccess.Open(SaveFilePath, FileAccess.ModeFlags.Read);
            if (file == null) return;

            string json = file.GetAsText();
            if (string.IsNullOrWhiteSpace(json)) return;

            var dto = JsonSerializer.Deserialize<SaveDataDto>(json);
            if (dto == null) return;

            if (!string.IsNullOrWhiteSpace(dto.PlayerName))
            {
                PlayerName = dto.PlayerName.Trim();
            }
            if (!string.IsNullOrWhiteSpace(dto.PlayerId))
            {
                PlayerId = dto.PlayerId.Trim();
            }
            AvatarStyleIndex = PlayerAvatarCatalog.ClampIndex(dto.AvatarStyleIndex);
            AvatarFrameIndex = PlayerAvatarFrameCatalog.ClampIndex(dto.AvatarFrameIndex);
            PlayerLevel = Mathf.Max(1, dto.PlayerLevel);
            PlayerExp = Mathf.Max(0, dto.PlayerExp);
            CurrentSeasonRankIndex = Mathf.Clamp(dto.CurrentSeasonRankIndex, 0, 6);
            CurrentRankPoints = Mathf.Max(0, dto.CurrentRankPoints);
            HighestRankIndex = Mathf.Clamp(Mathf.Max(dto.HighestRankIndex, CurrentSeasonRankIndex), 0, 6);
            TotalMatches = Mathf.Max(0, dto.TotalMatches);
            TotalWins = Mathf.Clamp(dto.TotalWins, 0, TotalMatches);
            Coins = Mathf.Max(0, dto.Coins);
            Rau = Mathf.Max(0, dto.Rau);
            GachaTickets = Mathf.Max(0, dto.GachaTickets);
            GachaPityCount = Mathf.Clamp(dto.GachaPityCount, 0, GachaPityLimit - 1);
            GachaMilestoneProgress = Mathf.Clamp(dto.GachaMilestoneProgress, 0, GachaMilestoneMax);
            _claimedGachaMilestones.Clear();
            if (dto.ClaimedGachaMilestones != null)
            {
                foreach (int m in dto.ClaimedGachaMilestones)
                {
                    if (Array.IndexOf(GachaMilestoneTargets, m) >= 0)
                        _claimedGachaMilestones.Add(m);
                }
            }
            _claimedSeasonRankRewards.Clear();
            if (dto.ClaimedSeasonRankRewards != null)
            {
                foreach (int r in dto.ClaimedSeasonRankRewards)
                {
                    if (r >= 0 && r < GameCatalog.RankTiers.Length)
                        _claimedSeasonRankRewards.Add(r);
                }
            }
            IsHatUnlocked = dto.IsHatUnlocked;
            EquippedSkinIndex = (dto.EquippedSkinIndex == 1 && IsHatUnlocked) ? 1 : 0;
            HasClaimedStarterShopGift = dto.HasClaimedStarterShopGift;
            HasReceivedInventoryStarterGift = dto.HasReceivedInventoryStarterGift;
            HasReceivedLuckBagGift = dto.HasReceivedLuckBagGift;
            HasReceivedRenameCardGift = dto.HasReceivedRenameCardGift;
            HasReceivedBattleBoostersGift = dto.HasReceivedBattleBoostersGift;
            HasClaimedFirstWinHero = dto.HasClaimedFirstWinHero;
            LastFirstWinDateKey = dto.LastFirstWinDateKey ?? string.Empty;
            SquadCharSlot4Claimed = dto.SquadCharSlot4Claimed;
            SquadCharSlot5Claimed = dto.SquadCharSlot5Claimed;
            SquadItemSlot4Claimed = dto.SquadItemSlot4Claimed;
            RefreshSquadSlotUnlocks();
            DailyLoginClaimedDays = Mathf.Clamp(dto.DailyLoginClaimedDays, 0, DailyLoginCatalog.TotalDays);
            DailyLoginLastClaimDate = dto.DailyLoginLastClaimDate ?? string.Empty;
            SelectedPlayType = Enum.IsDefined(typeof(PlayMatchType), dto.SelectedPlayType)
                ? (PlayMatchType)dto.SelectedPlayType : PlayMatchType.Normal;
            if (SelectedPlayType == PlayMatchType.Ranked && !IsRankedUnlocked)
            {
                SelectedPlayType = PlayMatchType.Normal;
            }
            SelectedTeamMode = GameCatalog.NormalizeAvailableTeamMode(
                Enum.IsDefined(typeof(TeamMode), dto.SelectedTeamMode)
                    ? (TeamMode)dto.SelectedTeamMode : TeamMode.Solo1v1);
            SelectedMapId = GameCatalog.ResolveMapForMode(dto.SelectedMapId, SelectedTeamMode, SelectedPlayType).Id;
            SelectedBotDifficulty = Enum.IsDefined(typeof(BotDifficulty), dto.SelectedBotDifficulty)
                ? (BotDifficulty)dto.SelectedBotDifficulty : BotDifficulty.Easy;
            CustomSpectatorCount = GameCatalog.NormalizeSpectatorCount(dto.CustomSpectatorCount);
            CustomMatchMinutes = dto.CustomMatchMinutes <= 0 ? 0 : Mathf.Clamp(dto.CustomMatchMinutes, 1, 99);
            CustomStartingRedRadish = dto.CustomStartingRedRadish < 0 ? -1 : Mathf.Clamp(dto.CustomStartingRedRadish, 0, 999);
            CustomStartingWhiteRadish = dto.CustomStartingWhiteRadish < 0 ? -1 : Mathf.Clamp(dto.CustomStartingWhiteRadish, 0, 999);
            CustomAllowConsumables = dto.CustomAllowConsumables;
            CustomIsPrivate = dto.CustomIsPrivate;
            ShowRedDotReminders = dto.ShowRedDotReminders;
            PushNotificationsEnabled = dto.PushNotificationsEnabled;
            HasPromptedNotificationPermission = dto.HasPromptedNotificationPermission;
            PrivacyPublicProfile = dto.PrivacyPublicProfile;
            PrivacyShowMatchHistory = dto.PrivacyShowMatchHistory;
            PrivacyShowRankStats = dto.PrivacyShowRankStats;
            PrivacyShowCharacters = dto.PrivacyShowCharacters;
            PrivacyAllowFriendRequests = dto.PrivacyAllowFriendRequests;
            PinTargetBehaviorMode = dto.PinTargetBehaviorMode >= 0
                ? Mathf.Clamp(dto.PinTargetBehaviorMode, 0, 2)
                : (dto.PinTargetIgnoreMidRouteEnemies ? 2 : 1);
            PinTargetIgnoreMidRouteEnemies = PinTargetBehaviorMode == 2;
            DragDeployPinsTarget = dto.DragDeployPinsTarget;
            ShowPinnedTargetMarker = dto.ShowPinnedTargetMarker;
            ShowFloatingDamageNumbers = dto.ShowFloatingDamageNumbers;
            CompactUnitOverheadUi = dto.CompactUnitOverheadUi;
            ShowEdgeThreatAlerts = dto.ShowEdgeThreatAlerts;
            CameraPanSensitivity = dto.CameraPanSensitivity <= 0.01f
                ? 1.0f
                : Mathf.Clamp(dto.CameraPanSensitivity, 0.6f, 1.8f);
            AutoTrackCombatCamera = dto.AutoTrackCombatCamera;
            ConfirmSurrenderDoubleTap = dto.ConfirmSurrenderDoubleTap;
            BattleControlsOpacity = dto.BattleControlsOpacity <= 0.01f
                ? 1.0f
                : Mathf.Clamp(dto.BattleControlsOpacity, 0.55f, 1.0f);

            _onboardingStagesByAccount.Clear();
            if (dto.OnboardingStagesByAccount != null)
            {
                foreach (var kv in dto.OnboardingStagesByAccount)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Key) && Enum.IsDefined(typeof(OnboardingStage), kv.Value))
                    {
                        _onboardingStagesByAccount[kv.Key] = kv.Value;
                    }
                }
            }

            _itemQuantities.Clear();
            if (dto.Items != null)
            {
                foreach (var kv in dto.Items)
                {
                    if (!string.IsNullOrEmpty(kv.Key) && kv.Value > 0)
                    {
                        _itemQuantities[kv.Key] = kv.Value;
                    }
                }
            }

            if (!HasReceivedInventoryStarterGift)
            {
                HasReceivedInventoryStarterGift = true;
                _itemQuantities["gift_tan_thu"] = GetItemQuantity("gift_tan_thu") + 1;
                RecordRecentItem("gift_tan_thu");
            }
            if (!HasReceivedLuckBagGift)
            {
                HasReceivedLuckBagGift = true;
                _itemQuantities["gift_loc_cho"] = GetItemQuantity("gift_loc_cho") + 1;
                RecordRecentItem("gift_loc_cho");
            }
            if (!HasReceivedRenameCardGift)
            {
                HasReceivedRenameCardGift = true;
                _itemQuantities[RenameCardItemId] = GetItemQuantity(RenameCardItemId) + 1;
                RecordRecentItem(RenameCardItemId);
            }
            if (!HasReceivedBattleBoostersGift)
            {
                HasReceivedBattleBoostersGift = true;
                _itemQuantities["item_boost_ccd"] = GetItemQuantity("item_boost_ccd") + 3;
                _itemQuantities["item_boost_cct"] = GetItemQuantity("item_boost_cct") + 3;
                _itemQuantities["item_boost_spawn"] = GetItemQuantity("item_boost_spawn") + 3;
                RecordRecentItem("item_boost_spawn");
                RecordRecentItem("item_boost_cct");
                RecordRecentItem("item_boost_ccd");
            }

            _unlockedExtraSkins.Clear();
            if (dto.UnlockedExtraSkins != null)
            {
                foreach (var skinId in dto.UnlockedExtraSkins)
                {
                    if (!string.IsNullOrEmpty(skinId))
                    {
                        _unlockedExtraSkins.Add(skinId);
                    }
                }
            }

            _recentItemIds.Clear();
            if (dto.RecentItems != null)
            {
                foreach (var recentId in dto.RecentItems)
                {
                    if (!string.IsNullOrEmpty(recentId) && !_recentItemIds.Contains(recentId))
                    {
                        _recentItemIds.Add(recentId);
                    }
                }
            }

            _playerMarketListings.Clear();
            if (dto.PlayerMarketListings != null)
            {
                foreach (var listing in dto.PlayerMarketListings)
                {
                    if (listing != null && !string.IsNullOrEmpty(listing.Id) && listing.GiveAmount > 0 && listing.ReceiveAmount > 0)
                    {
                        listing.IsPlayerOwned = true;
                        _playerMarketListings.Add(listing);
                    }
                }
            }

            string candidateSkin = dto.EquippedShopSkinId;
            EquippedShopSkinId = !string.IsNullOrEmpty(candidateSkin) && IsSkinUnlocked(candidateSkin)
                ? candidateSkin
                : (EquippedSkinIndex == 1 ? "hat_pink" : "outfit_default");

            if (dto.Characters != null)
            {
                foreach (var saved in dto.Characters)
                {
                    foreach (var ch in _characters)
                    {
                        if (ch.Id == saved.Id)
                        {
                            ch.Damage = Mathf.Clamp(saved.Damage, 0, 100);
                            ch.Health = Mathf.Max(1, saved.Health);
                            ch.Defense = Mathf.Clamp(saved.Defense, 0, 100);
                            ch.IsUnlocked = ch.Id == 0 || saved.IsUnlocked;
                            break;
                        }
                    }
                }
            }

            if (dto.SelectedCharacterIndex >= 0 &&
                dto.SelectedCharacterIndex < _characters.Length &&
                _characters[dto.SelectedCharacterIndex].IsUnlocked)
            {
                SelectedCharacterIndex = dto.SelectedCharacterIndex;
            }
            else
            {
                SelectedCharacterIndex = 0;
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[PlayerDataManager] Lỗi đọc file save, dùng dữ liệu mặc định: {ex.Message}");
            InitializeDefaults();
        }
    }
}
