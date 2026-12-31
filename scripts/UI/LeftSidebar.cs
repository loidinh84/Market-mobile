using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class LeftSidebar : Control
{
    [Signal]
    public delegate void TabSelectedEventHandler(int tabIndex);

    [Signal]
    public delegate void TabReselectedEventHandler(int tabIndex);

    [Signal]
    public delegate void SettingsRequestedEventHandler();

    [Export] public int ActiveTabIndex { get; set; } = 0;

    /// <summary>
    /// Khi true, LeftSidebar thuộc về Shell chính (lobby_screen) nên chuyển tab nội bộ ngay lập tức
    /// thay vì chờ timer rồi gọi ChangeSceneToFile.
    /// </summary>
    public bool IsShellHost { get; set; } = false;

    private SidebarTab[] _tabs;
    private Control _yellowBg;
    private Control _tabsVBox;
    private TextureButton _settingBtn;
    private SettingsModal _localSettingsModal;
    private PlayerDataManager _data;
    private bool _isSwitchingScene = false;

    private float _baseOffsetRight = 356f;
    private float _baseYellowRight = 235f;
    private float _baseTabsRight = 348f;
    private float _baseSettingLeft = 0f;
    private float _baseSettingRight = 0f;

    public override void _Ready()
    {
        _yellowBg = GetNodeOrNull<Control>("YellowBg");
        _tabsVBox = GetNodeOrNull<Control>("TabsVBox");
        _baseOffsetRight = OffsetRight;
        if (_yellowBg != null) _baseYellowRight = _yellowBg.OffsetRight;
        if (_tabsVBox != null) _baseTabsRight = _tabsVBox.OffsetRight;

        _tabs = new SidebarTab[]
        {
            GetNodeOrNull<SidebarTab>("TabsVBox/Tab0_Sanh"),
            GetNodeOrNull<SidebarTab>("TabsVBox/Tab1_NhanVat"),
            GetNodeOrNull<SidebarTab>("TabsVBox/Tab2_SuKien"),
            GetNodeOrNull<SidebarTab>("TabsVBox/Tab3_CuaHang"),
            GetNodeOrNull<SidebarTab>("TabsVBox/Tab4_TuiDo")
        };

        for (int i = 0; i < _tabs.Length; i++)
        {
            if (_tabs[i] != null)
            {
                _tabs[i].TabIndex = i;
                _tabs[i].TabSelected += OnTabClicked;
                _tabs[i].SetActive(i == ActiveTabIndex, false);
            }
        }

        _settingBtn = GetNodeOrNull<TextureButton>("SettingBtn");
        if (_settingBtn != null)
        {
            _baseSettingLeft = _settingBtn.OffsetLeft;
            _baseSettingRight = _settingBtn.OffsetRight;
            _settingBtn.Pressed += OnSettingBtnPressed;
            UIButtonHelper.AttachBounceEffect(_settingBtn);
        }

        ApplyDisplaySafeArea();
        MobileUiHelper.WatchSafeArea(this, ApplyDisplaySafeArea);

        _data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
        if (_data != null)
        {
            _data.CurrenciesChanged += OnSmartBadgeCurrenciesChanged;
            _data.InventoryChanged += RefreshSmartBadges;
            _data.GachaStateChanged += OnSmartBadgeGachaChanged;
            _data.SelectedCharacterChanged += OnSmartBadgeCharChanged;
            _data.DailyLoginChanged += OnSmartBadgeDailyChanged;
            _data.RedDotSettingChanged += OnSmartBadgeRedDotSettingChanged;
            RefreshSmartBadges();
        }
    }

    private void OnSmartBadgeCurrenciesChanged(int coins, int rau) => RefreshSmartBadges();
    private void OnSmartBadgeGachaChanged(int tickets, int pity) => RefreshSmartBadges();
    private void OnSmartBadgeCharChanged(int charIndex) => RefreshSmartBadges();
    private void OnSmartBadgeDailyChanged(int claimedDays, bool canClaimToday) => RefreshSmartBadges();
    private void OnSmartBadgeRedDotSettingChanged(bool enabled) => RefreshSmartBadges();

    /// <summary>
    /// Cập nhật chấm đỏ thông báo thông minh trên các tab (Túi quà chưa mở, Vé/Mốc Rương, Nâng cấp nhân vật).
    /// </summary>
    public void RefreshSmartBadges()
    {
        if (_tabs == null || _data == null) return;

        if (!_data.ShowRedDotReminders)
        {
            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i]?.SetNotificationBadge(false, 0);
            }
            return;
        }

        // Tab 1 (Nhân vật): đồng bộ đúng công thức nâng cấp theo Cấp độ (Lv) của CharacterScreen, tránh chấm đỏ giả
        bool canUpgradeActive = false;
        var active = _data.ActiveCharacter;
        if (active != null && active.IsUnlocked)
        {
            int nextLevelCost = 0;
            if (active.Damage + PlayerDataManager.DamagePerUpgradeLevel <= PlayerDataManager.MaxCombatStatValue)
            {
                nextLevelCost += 500;
            }
            if (active.HealthLevel < 50)
            {
                nextLevelCost += 300;
            }
            if (active.Defense + PlayerDataManager.DefensePerUpgradeLevel <= PlayerDataManager.MaxCombatStatValue)
            {
                nextLevelCost += 800;
            }
            canUpgradeActive = nextLevelCost > 0 && _data.Coins >= nextLevelCost;
        }
        if (_tabs.Length > 1 && _tabs[1] != null)
        {
            _tabs[1].SetNotificationBadge(canUpgradeActive, 0);
        }

        // Tab 2 (Sự kiện): ưu tiên hiện số Mốc thưởng sẵn sàng nhận; nếu chỉ có Vé Rương thì hiện chấm đỏ tròn gọn (không hiện 99+)
        int claimableMilestones = 0;
        foreach (int target in PlayerDataManager.GachaMilestoneTargets)
        {
            if (_data.GachaMilestoneProgress >= target && !_data.IsGachaMilestoneClaimed(target))
            {
                claimableMilestones++;
            }
        }
        bool hasEventAction = claimableMilestones > 0 || _data.GachaTickets > 0;
        if (_tabs.Length > 2 && _tabs[2] != null)
        {
            _tabs[2].SetNotificationBadge(hasEventAction, claimableMilestones);
        }

        // Tab 4 (Túi đồ): có Túi quà chưa mở
        int unopenedGiftBags = 0;
        foreach (var bag in GameCatalog.GiftBags)
        {
            unopenedGiftBags += Mathf.Max(0, _data.GetItemQuantity(bag.Id));
        }
        if (_tabs.Length > 4 && _tabs[4] != null)
        {
            _tabs[4].SetNotificationBadge(unopenedGiftBags > 0, unopenedGiftBags);
        }
    }

    public void ApplyDisplaySafeArea()
    {
        if (!IsInsideTree()) return;
        Vector4 safe = MobileUiHelper.GetSafeAreaMargins(this);
        // Trừ phần lề trái sẵn có (~36px) bên trong mỗi tab để chỉ bù đúng phần camera đục lỗ, không làm thanh menu bị phình to thô
        float leftInset = MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 36f, extraGap: 6f, maxExtra: 64f);

        OffsetRight = _baseOffsetRight + leftInset;
        if (_yellowBg != null) _yellowBg.OffsetRight = _baseYellowRight + leftInset;
        if (_tabsVBox != null) _tabsVBox.OffsetRight = _baseTabsRight + leftInset;
        if (_settingBtn != null)
        {
            _settingBtn.OffsetLeft = _baseSettingLeft + leftInset;
            _settingBtn.OffsetRight = _baseSettingRight + leftInset;
        }

        if (_tabs != null)
        {
            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i]?.SetLeftSafeInset(leftInset);
            }
        }
    }

    public override void _ExitTree()
    {
        if (_settingBtn != null)
        {
            _settingBtn.Pressed -= OnSettingBtnPressed;
        }
        if (_data != null)
        {
            _data.CurrenciesChanged -= OnSmartBadgeCurrenciesChanged;
            _data.InventoryChanged -= RefreshSmartBadges;
            _data.GachaStateChanged -= OnSmartBadgeGachaChanged;
            _data.SelectedCharacterChanged -= OnSmartBadgeCharChanged;
            _data.DailyLoginChanged -= OnSmartBadgeDailyChanged;
            _data.RedDotSettingChanged -= OnSmartBadgeRedDotSettingChanged;
        }
    }

    private void OnSettingBtnPressed()
    {
        if (_settingBtn != null)
        {
            _settingBtn.PivotOffset = _settingBtn.Size / 2f;
            var spinTween = CreateTween();
            spinTween.TweenProperty(_settingBtn, "rotation", Mathf.DegToRad(35f), 0.14f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            spinTween.TweenProperty(_settingBtn, "rotation", 0f, 0.18f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
        }

        if (IsShellHost)
        {
            EmitSignal(SignalName.SettingsRequested);
            return;
        }

        // Mở popup Cài đặt ngay trên scene hiện tại (ví dụ friends_screen) nếu chạy ngoài shell
        var host = GetTree().CurrentScene;
        if (host == null) return;

        if (!IsInstanceValid(_localSettingsModal))
        {
            var packed = ResourceLoader.Load<PackedScene>("res://prefabs/ui/settings_modal.tscn");
            _localSettingsModal = packed?.Instantiate<SettingsModal>();
            if (_localSettingsModal != null)
            {
                _localSettingsModal.LogoutRequested += async () =>
                {
                    var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
                    if (api != null) await api.LogoutAsync();
                    PlayerDataManager.Instance?.ClearOnlineSession();
                    if (!IsInstanceValid(this) || !IsInsideTree()) return;
                    GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
                };
                host.AddChild(_localSettingsModal);
            }
        }

        _localSettingsModal?.OpenModal();
    }

    public void SetSettingButtonVisible(bool visible)
    {
        _settingBtn ??= GetNodeOrNull<TextureButton>("SettingBtn");
        if (_settingBtn != null)
        {
            _settingBtn.Visible = visible;
        }
    }

    /// <summary>
    /// Cập nhật visual active-tab từ bên ngoài mà không kích hoạt điều hướng.
    /// Dùng khi màn hình lobby cần đồng bộ tab Cài đặt qua PendingOpenSettings.
    /// </summary>
    public void SetActiveTabVisual(int index)
    {
        if (_tabs == null) return;
        ActiveTabIndex = index;
        for (int i = 0; i < _tabs.Length; i++)
        {
            if (_tabs[i] != null)
                _tabs[i].SetActive(i == index, false);
        }
    }

    /// <summary>
    /// Chuyển sang tab đích theo luồng click chuẩn (dùng khi nút trong nội dung yêu cầu đổi tab).
    /// </summary>
    public void SelectTab(int index)
    {
        OnTabClicked(index);
    }

    /// <summary>
    /// Vô hiệu hóa LeftSidebar cục bộ của scene con khi được nhúng trong Persistent Shell.
    /// </summary>
    public void DisableAsEmbedded()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Disabled;
    }

    private async void OnTabClicked(int index)
    {
        if (_isSwitchingScene) return;
        if (index == ActiveTabIndex)
        {
            EmitSignal(SignalName.TabReselected, index);
            return;
        }

        int oldIndex = ActiveTabIndex;
        ActiveTabIndex = index;

        // Animate state transition between old tab and new tab smoothly
        if (oldIndex >= 0 && oldIndex < _tabs.Length && _tabs[oldIndex] != null)
            _tabs[oldIndex].SetActive(false, true);

        if (index >= 0 && index < _tabs.Length && _tabs[index] != null)
            _tabs[index].SetActive(true, true);

        EmitSignal(SignalName.TabSelected, index);

        // Trong chế độ Shell, LobbyScreen đã cache sẵn các màn hình nên không đổi scene
        if (IsShellHost)
        {
            if (index == 2)
                GD.Print("[LeftSidebar] Chuyển đến màn hình Sự kiện");
            return;
        }

        string currentScenePath = GetTree().CurrentScene?.SceneFilePath ?? "";

        switch (index)
        {
            case 0:
                if (currentScenePath != "res://scenes/ui/lobby_screen.tscn")
                {
                    _isSwitchingScene = true;
                    // Wait briefly for the tab expansion & icon drop animation to play out
                    await ToSignal(GetTree().CreateTimer(0.24f), SceneTreeTimer.SignalName.Timeout);
                    GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
                }
                break;
            case 1:
                if (currentScenePath != "res://scenes/ui/character_screen.tscn")
                {
                    _isSwitchingScene = true;
                    // Wait briefly for the tab expansion & icon drop animation to play out
                    await ToSignal(GetTree().CreateTimer(0.24f), SceneTreeTimer.SignalName.Timeout);
                    GetTree().ChangeSceneToFile("res://scenes/ui/character_screen.tscn");
                }
                break;
            case 2:
                if (currentScenePath != "res://scenes/ui/events_screen.tscn")
                {
                    _isSwitchingScene = true;
                    await ToSignal(GetTree().CreateTimer(0.24f), SceneTreeTimer.SignalName.Timeout);
                    GetTree().ChangeSceneToFile("res://scenes/ui/events_screen.tscn");
                }
                break;
            case 3:
                if (currentScenePath != "res://scenes/ui/shop_screen.tscn")
                {
                    _isSwitchingScene = true;
                    // Wait briefly for the tab expansion & icon drop animation to play out
                    await ToSignal(GetTree().CreateTimer(0.24f), SceneTreeTimer.SignalName.Timeout);
                    GetTree().ChangeSceneToFile("res://scenes/ui/shop_screen.tscn");
                }
                break;
            case 4:
                GD.Print("[LeftSidebar] Mở Túi đồ");
                if (currentScenePath != "res://scenes/ui/lobby_screen.tscn")
                {
                    _isSwitchingScene = true;
                    var data = GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
                    if (data != null) data.PendingOpenInventory = true;
                    await ToSignal(GetTree().CreateTimer(0.24f), SceneTreeTimer.SignalName.Timeout);
                    GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
                }
                // Nếu đang ở lobby_screen rồi thì LobbyScreen.OnTabSelected(4) sẽ tự xử lý
                break;
        }
    }
}
