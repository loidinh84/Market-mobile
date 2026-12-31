using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class FriendsScreen : Control
{
    [Export] private PackedScene _friendItemScene;
    [Export] private PackedScene _findFriendItemScene;
    [Export] private PackedScene _friendRequestItemScene;

    private ColorRect _slidingHighlight;
    private ShaderMaterial _slidingHighlightMat;
    private ColorRect[] _tabHoverBgs;
    private Label[] _tabLabels;
    private Control[] _tabPanels;

    private Control _requestBadge;
    private Label _requestBadgeLabel;

    private VBoxContainer _friendsVBox;
    private Label _emptyLabel;

    private LineEdit _searchInput;
    private VBoxContainer _resultVBox;
    private Label _findEmptyLabel;

    private VBoxContainer _requestsVBox;
    private Label _requestsEmptyLabel;

    private Control _confirmDeleteOverlay;
    private Label _confirmDeleteLabel;
    private FriendChatDrawer _chatDrawer;

    private Tween _tabSlideTween;
    private Tween _tabSweepTween;
    private Tween _panelFadeTween;

    private int _currentTab;
    private string _pendingDeleteId;
    private bool _isOnlineMode;
    private bool _isFriendApiBusy;

    private const float TabStepY = 134f; // TabHeight (118) + Separation (16)

    private readonly List<(string Id, string Name)> _friends = GameCatalog.SampleFriends
        .Select(f => (f.Id, f.Name))
        .ToList();

    private readonly List<(string Id, string Name)> _searchablePlayers = GameCatalog.SearchablePlayers
        .Select(p => (p.Id, p.Name))
        .ToList();

    private readonly List<(string Id, string Name)> _friendRequests = GameCatalog.SampleFriendRequests
        .Select(r => (r.Id, r.Name))
        .ToList();

    private readonly List<FriendMeta> _onlineSearchResults = new();
    private readonly Dictionary<string, string> _playerCodeById = new();
    private readonly HashSet<string> _outgoingRequestIds = new();

    public override void _Ready()
    {
        MobileUiHelper.ConfigureMobileBackNavigation(this);
        _friendItemScene ??= GD.Load<PackedScene>("res://prefabs/ui/friend_item.tscn");
        _findFriendItemScene ??= GD.Load<PackedScene>("res://prefabs/ui/find_friend_item.tscn");
        _friendRequestItemScene ??= GD.Load<PackedScene>("res://prefabs/ui/friend_request_item.tscn");

        _slidingHighlight = GetNodeOrNull<ColorRect>("LeftTabsArea/SlidingHighlight");
        _slidingHighlightMat = _slidingHighlight?.Material as ShaderMaterial;

        string[] tabNodes = { "TabFriends", "TabFind", "TabRequests" };
        _tabHoverBgs = tabNodes.Select(n => GetNodeOrNull<ColorRect>($"LeftTabsArea/LeftTabsVBox/{n}/HoverBg")).ToArray();
        _tabLabels = tabNodes.Select(n => GetNodeOrNull<Label>($"LeftTabsArea/LeftTabsVBox/{n}/Label")).ToArray();
        _tabPanels = new[]
        {
            GetNodeOrNull<Control>("RightContent/FriendsListPanel"),
            GetNodeOrNull<Control>("RightContent/FindFriendPanel"),
            GetNodeOrNull<Control>("RightContent/RequestsPanel")
        };

        _requestBadge = GetNodeOrNull<Control>("LeftTabsArea/LeftTabsVBox/TabRequests/Badge");
        _requestBadgeLabel = GetNodeOrNull<Label>("LeftTabsArea/LeftTabsVBox/TabRequests/Badge/CountLabel");

        _friendsVBox = GetNodeOrNull<VBoxContainer>("RightContent/FriendsListPanel/FriendsScroll/ContentMargin/FriendsVBox");
        _emptyLabel = GetNodeOrNull<Label>("RightContent/FriendsListPanel/EmptyLabel");
        var friendsScroll = GetNodeOrNull<ScrollContainer>("RightContent/FriendsListPanel/FriendsScroll");
        MobileUiHelper.AttachElasticOverscroll(friendsScroll, 104f, LoadServerFriendsOverviewAsync);

        _searchInput = GetNodeOrNull<LineEdit>("RightContent/FindFriendPanel/SearchHBox/SearchInput");
        _resultVBox = GetNodeOrNull<VBoxContainer>("RightContent/FindFriendPanel/ResultScroll/ContentMargin/ResultVBox");
        _findEmptyLabel = GetNodeOrNull<Label>("RightContent/FindFriendPanel/FindEmptyLabel");
        var resultScroll = GetNodeOrNull<ScrollContainer>("RightContent/FindFriendPanel/ResultScroll");
        MobileUiHelper.AttachElasticOverscroll(resultScroll);

        _requestsVBox = GetNodeOrNull<VBoxContainer>("RightContent/RequestsPanel/RequestsScroll/ContentMargin/RequestsVBox");
        _requestsEmptyLabel = GetNodeOrNull<Label>("RightContent/RequestsPanel/RequestsEmptyLabel");
        var requestsScroll = GetNodeOrNull<ScrollContainer>("RightContent/RequestsPanel/RequestsScroll");
        MobileUiHelper.AttachElasticOverscroll(requestsScroll, 104f, LoadServerFriendsOverviewAsync);

        _confirmDeleteOverlay = GetNodeOrNull<Control>("ConfirmDeleteOverlay");
        _confirmDeleteLabel = GetNodeOrNull<Label>("ConfirmDeleteOverlay/DialogPanel/VBox/MessageLabel");
        _chatDrawer = GetNodeOrNull<FriendChatDrawer>("ChatOverlay");

        var backBtn = GetNodeOrNull<TextureButton>("HeaderHBox/BackBtn");
        if (backBtn != null)
            backBtn.Pressed += () => GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");

        for (int i = 0; i < tabNodes.Length; i++)
        {
            int idx = i;
            var btn = GetNodeOrNull<Button>($"LeftTabsArea/LeftTabsVBox/{tabNodes[i]}/ClickBtn");
            if (btn == null) continue;
            btn.Pressed += () => SwitchTab(idx, true);
            btn.MouseEntered += () => AnimateHoverBg(_tabHoverBgs[idx], _currentTab != idx);
            btn.MouseExited += () => AnimateHoverBg(_tabHoverBgs[idx], false);
        }

        var searchBtn = GetNodeOrNull<Button>("RightContent/FindFriendPanel/SearchHBox/SearchBtn");
        if (searchBtn != null) searchBtn.Pressed += RefreshSearch;
        if (_searchInput != null) _searchInput.TextSubmitted += (_) => RefreshSearch();
        var rightContent = GetNodeOrNull<Control>("RightContent");
        MobileUiHelper.AttachKeyboardAvoidance(rightContent, _searchInput);

        var headerHBox = GetNodeOrNull<Control>("HeaderHBox");
        var leftTabsArea = GetNodeOrNull<Control>("LeftTabsArea");
        var slidingHighlight = GetNodeOrNull<Control>("LeftTabsArea/SlidingHighlight");
        var leftTabsVBox = GetNodeOrNull<Control>("LeftTabsArea/LeftTabsVBox");
        var vertDivider = GetNodeOrNull<Control>("VerticalDivider");
        void ApplyFriendsSafeArea()
        {
            if (!IsInsideTree()) return;
            Vector4 safe = MobileUiHelper.GetSafeAreaMargins(this);
            float headerExtra = MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 48f, extraGap: 6f, maxExtra: 72f);
            float tabExtra = MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 28f, extraGap: 6f, maxExtra: 72f);
            float rightExtra = MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 60f, extraGap: 6f, maxExtra: 72f);
            if (IsInstanceValid(headerHBox))
            {
                headerHBox.OffsetLeft = 48f + headerExtra;
                headerHBox.OffsetRight = 620f + headerExtra;
            }
            if (IsInstanceValid(leftTabsArea))
            {
                // Giữ vùng nền tab áp sát mép trái (x=0), chỉ dịch danh sách chữ tab vào trong để né camera
                leftTabsArea.OffsetLeft = 0f;
                leftTabsArea.OffsetRight = 410f + tabExtra;
            }
            if (IsInstanceValid(slidingHighlight))
            {
                slidingHighlight.OffsetLeft = 0f;
                slidingHighlight.OffsetRight = 410f + tabExtra;
            }
            if (IsInstanceValid(leftTabsVBox))
            {
                leftTabsVBox.OffsetLeft = tabExtra;
            }
            if (IsInstanceValid(vertDivider))
            {
                vertDivider.OffsetLeft = 410f + tabExtra;
                vertDivider.OffsetRight = 414f + tabExtra;
            }
            if (IsInstanceValid(rightContent))
            {
                rightContent.OffsetLeft = 414f + tabExtra;
                rightContent.OffsetRight = -(75f + rightExtra);
            }
        }
        ApplyFriendsSafeArea();
        MobileUiHelper.WatchSafeArea(this, ApplyFriendsSafeArea);

        var cancelDelBtn = GetNodeOrNull<Button>("ConfirmDeleteOverlay/DialogPanel/VBox/ButtonsHBox/CancelBtn");
        var confirmDelBtn = GetNodeOrNull<Button>("ConfirmDeleteOverlay/DialogPanel/VBox/ButtonsHBox/ConfirmBtn");
        if (cancelDelBtn != null) cancelDelBtn.Pressed += CloseDeleteDialog;
        if (confirmDelBtn != null) confirmDelBtn.Pressed += OnConfirmDeletePressed;

        if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.Visible = false;

        _isOnlineMode = (PlayerDataManager.Instance?.IsOnlineSession ?? false) && ApiClient.Instance != null;
        if (_isOnlineMode)
        {
            _friends.Clear();
            _friendRequests.Clear();
            _searchablePlayers.Clear();
        }

        SwitchTab(0, false);
        RebuildFriendsList();
        RefreshSearch();
        RebuildRequestsList();

        if (_isOnlineMode)
        {
            _ = LoadServerFriendsOverviewAsync();
        }
    }

    private void AnimateHoverBg(ColorRect hoverBg, bool show)
    {
        if (hoverBg == null) return;
        var tween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(hoverBg, "color:a", show ? 0.10f : 0.0f, 0.14f);
    }

    private void SwitchTab(int tabIndex, bool animate)
    {
        if (animate && tabIndex == _currentTab) return;

        _currentTab = tabIndex;

        for (int i = 0; i < _tabHoverBgs.Length; i++)
            AnimateHoverBg(_tabHoverBgs[i], false);

        float targetY = tabIndex * TabStepY;
        if (_slidingHighlight != null)
        {
            _tabSlideTween?.Kill();
            if (!animate)
            {
                _slidingHighlight.Position = new Vector2(0f, targetY);
            }
            else
            {
                _tabSlideTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                _tabSlideTween.TweenProperty(_slidingHighlight, "position:y", targetY, 0.22f);
                TriggerTabSweep();
            }
        }

        for (int i = 0; i < _tabLabels.Length; i++)
            ApplyTabLabelState(_tabLabels[i], i == tabIndex, animate);

        for (int i = 0; i < _tabPanels.Length; i++)
        {
            var panel = _tabPanels[i];
            if (panel == null) continue;

            bool isActive = i == tabIndex;
            panel.Visible = isActive;
            if (!isActive) continue;

            if (animate)
            {
                _panelFadeTween?.Kill();
                panel.Modulate = new Color(1, 1, 1, 0);
                _panelFadeTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _panelFadeTween.TweenProperty(panel, "modulate:a", 1.0f, 0.18f);
            }
            else
            {
                panel.Modulate = Colors.White;
            }
        }

        if (tabIndex == 1) RefreshSearch();
        else if (tabIndex == 2) RebuildRequestsList();
    }

    private void TriggerTabSweep()
    {
        if (_slidingHighlightMat == null) return;
        _tabSweepTween?.Kill();
        _slidingHighlightMat.SetShaderParameter("sweep_pos", -0.35f);
        _tabSweepTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _tabSweepTween.TweenMethod(
            Callable.From<float>(v => _slidingHighlightMat.SetShaderParameter("sweep_pos", v)),
            -0.35f,
            1.35f,
            0.38f
        );
    }

    private void ApplyTabLabelState(Label label, bool isActive, bool animate)
    {
        if (label == null) return;

        float alpha = isActive ? 1.0f : 0.72f;
        float offsetX = isActive ? 8f : 0f;
        Vector2 scale = isActive ? new Vector2(1.05f, 1.05f) : Vector2.One;

        if (!animate)
        {
            label.Modulate = new Color(1, 1, 1, alpha);
            label.OffsetLeft = offsetX;
            label.OffsetRight = offsetX;
            label.Scale = scale;
            return;
        }

        var tween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(label, "modulate:a", alpha, 0.20f);
        tween.TweenProperty(label, "offset_left", offsetX, 0.20f);
        tween.TweenProperty(label, "offset_right", offsetX, 0.20f);
        tween.TweenProperty(label, "scale", scale, 0.20f);
    }

    private void RebuildFriendsList()
    {
        ClearChildren(_friendsVBox);
        if (_emptyLabel != null) _emptyLabel.Visible = _friends.Count == 0;
        if (_friendsVBox == null || _friendItemScene == null) return;

        foreach (var (id, name) in _friends)
        {
            var item = _friendItemScene.Instantiate<FriendItem>();
            _friendsVBox.AddChild(item);
            item.Setup(id, name);
            item.ChatRequested += (fId, fName) => _chatDrawer?.Open(_friends, fId, fName);
            item.DeleteRequested += OnFriendDeleteRequested;
        }
    }

    private void RefreshSearch()
    {
        if (_isOnlineMode)
        {
            string q = (_searchInput?.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(q))
            {
                _onlineSearchResults.Clear();
                RenderOnlineSearchResults("Nhập tên hoặc mã 6 số để tìm người chơi!");
                return;
            }
            _ = SearchPlayersOnlineAsync(q);
            return;
        }

        ClearChildren(_resultVBox);
        string query = (_searchInput?.Text ?? string.Empty).Trim();

        var matches = _searchablePlayers.Where(p =>
            string.IsNullOrEmpty(query) ||
            p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            p.Id.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        if (_findEmptyLabel != null) _findEmptyLabel.Visible = matches.Count == 0;
        if (_resultVBox == null || _findFriendItemScene == null) return;

        foreach (var (id, name) in matches)
        {
            var item = _findFriendItemScene.Instantiate<FindFriendItem>();
            _resultVBox.AddChild(item);
            item.Setup(id, name, _friends.Any(f => f.Id == id));
            item.AddFriendRequested += OnAddFriendRequested;
        }
    }

    private void RenderOnlineSearchResults(string emptyText = "Không tìm thấy người chơi phù hợp.")
    {
        ClearChildren(_resultVBox);
        if (_findEmptyLabel != null)
        {
            _findEmptyLabel.Text = emptyText;
            _findEmptyLabel.Visible = _onlineSearchResults.Count == 0;
        }
        if (_resultVBox == null || _findFriendItemScene == null) return;

        foreach (var p in _onlineSearchResults)
        {
            bool isFriend = p.RelationshipStatus == "accepted" || _friends.Any(f => f.Id == p.Id);
            bool isSent = p.RelationshipStatus == "pending_sent" || _outgoingRequestIds.Contains(p.Id);
            string btnText = isFriend ? "Đã kết bạn" : (isSent ? "Đã gửi" : "Kết bạn");

            var item = _findFriendItemScene.Instantiate<FindFriendItem>();
            _resultVBox.AddChild(item);
            item.Setup(p.Id, p.Name, isFriend, displayCode: p.DisplayCode, customButtonText: btnText, disableButton: isFriend || isSent);
            item.AddFriendRequested += OnAddFriendRequested;
        }
    }

    private async Task LoadServerFriendsOverviewAsync()
    {
        var api = ApiClient.Instance;
        if (api == null) return;

        if (_friends.Count == 0 && _friendsVBox != null)
        {
            ClearChildren(_friendsVBox);
            if (_emptyLabel != null) _emptyLabel.Visible = false;
            _friendsVBox.AddChild(MobileUiHelper.CreateShimmerSkeletonList(4, new Vector2(0, 88), columns: 1, separation: 12));
        }

        var res = await api.GetFriendsOverviewAsync();
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        if (!res.Success || res.Data == null)
        {
            RebuildFriendsList();
            return;
        }

        _friends.Clear();
        _friendRequests.Clear();
        _outgoingRequestIds.Clear();

        if (res.Data.Friends != null)
        {
            foreach (var f in res.Data.Friends)
            {
                var mapped = PlayerDataManager.MapServerFriendPeer(f);
                if (mapped == null) continue;
                _playerCodeById[mapped.Id] = mapped.DisplayCode;
                _friends.Add((mapped.Id, mapped.Name));
            }
        }
        if (res.Data.IncomingRequests != null)
        {
            foreach (var r in res.Data.IncomingRequests)
            {
                var mapped = PlayerDataManager.MapServerFriendPeer(r);
                if (mapped == null) continue;
                _playerCodeById[mapped.Id] = mapped.DisplayCode;
                _friendRequests.Add((mapped.Id, mapped.Name));
            }
        }
        if (res.Data.OutgoingRequests != null)
        {
            foreach (var o in res.Data.OutgoingRequests)
            {
                if (!string.IsNullOrWhiteSpace(o?.PlayerId)) _outgoingRequestIds.Add(o.PlayerId);
            }
        }

        RebuildFriendsList();
        RebuildRequestsList();
        if (_currentTab == 1) RenderOnlineSearchResults();
    }

    private async Task SearchPlayersOnlineAsync(string query)
    {
        var api = ApiClient.Instance;
        if (api == null) return;

        RenderOnlineSearchResults("Đang tìm người chơi...");
        var res = await api.SearchPlayersAsync(query);
        if (!IsInstanceValid(this) || !IsInsideTree()) return;

        _onlineSearchResults.Clear();
        if (res.Success && res.Data != null)
        {
            foreach (var dto in res.Data)
            {
                var mapped = PlayerDataManager.MapServerFriendPeer(dto);
                if (mapped != null) _onlineSearchResults.Add(mapped);
            }
        }
        RenderOnlineSearchResults();
    }

    private void RebuildRequestsList()
    {
        ClearChildren(_requestsVBox);
        UpdateRequestBadge();

        if (_requestsEmptyLabel != null) _requestsEmptyLabel.Visible = _friendRequests.Count == 0;
        if (_requestsVBox == null || _friendRequestItemScene == null) return;

        foreach (var (id, name) in _friendRequests)
        {
            var item = _friendRequestItemScene.Instantiate<FriendRequestItem>();
            _requestsVBox.AddChild(item);
            item.Setup(id, name);
            item.Accepted += OnRequestAccepted;
            item.Declined += OnRequestDeclined;
        }
    }

    private void UpdateRequestBadge()
    {
        if (_requestBadge != null) _requestBadge.Visible = _friendRequests.Count > 0;
        if (_requestBadgeLabel != null) _requestBadgeLabel.Text = _friendRequests.Count.ToString();
    }

    private void OnRequestAccepted(string playerId)
    {
        if (_isOnlineMode)
        {
            if (!_isFriendApiBusy) _ = RespondRequestOnlineAsync(playerId, accept: true);
            return;
        }

        int idx = _friendRequests.FindIndex(r => r.Id == playerId);
        if (idx < 0) return;

        var req = _friendRequests[idx];
        _friendRequests.RemoveAt(idx);

        if (!_friends.Any(f => f.Id == req.Id))
        {
            _friends.Insert(0, req);
            RebuildFriendsList();
        }
        RebuildRequestsList();
    }

    private void OnRequestDeclined(string playerId)
    {
        if (_isOnlineMode)
        {
            if (!_isFriendApiBusy) _ = RespondRequestOnlineAsync(playerId, accept: false);
            return;
        }

        int idx = _friendRequests.FindIndex(r => r.Id == playerId);
        if (idx < 0) return;

        _friendRequests.RemoveAt(idx);
        RebuildRequestsList();
    }

    private void OnAddFriendRequested(string playerId)
    {
        if (_isOnlineMode)
        {
            if (!_isFriendApiBusy) _ = SendFriendRequestOnlineAsync(playerId);
            return;
        }

        var player = _searchablePlayers.FirstOrDefault(p => p.Id == playerId);
        if (string.IsNullOrEmpty(player.Id)) return;

        if (!_friends.Any(f => f.Id == player.Id))
        {
            _friends.Add(player);
            RebuildFriendsList();
        }
        RefreshSearch();
    }

    private void OnFriendDeleteRequested(string friendId, string friendName)
    {
        _pendingDeleteId = friendId;
        if (_confirmDeleteLabel != null)
            _confirmDeleteLabel.Text = $"Xóa {friendName} khỏi danh sách bạn bè?";
        if (_confirmDeleteOverlay != null)
            _confirmDeleteOverlay.Visible = true;
    }

    private void OnConfirmDeletePressed()
    {
        string targetId = _pendingDeleteId;
        CloseDeleteDialog();
        if (string.IsNullOrEmpty(targetId)) return;

        if (_isOnlineMode)
        {
            if (!_isFriendApiBusy) _ = RemoveFriendOnlineAsync(targetId);
            return;
        }

        int idx = _friends.FindIndex(f => f.Id == targetId);
        if (idx >= 0)
        {
            _friends.RemoveAt(idx);
            RebuildFriendsList();
        }
    }

    private async Task SendFriendRequestOnlineAsync(string targetPlayerId)
    {
        var api = ApiClient.Instance;
        if (api == null) return;
        _isFriendApiBusy = true;
        try
        {
            var res = await api.SendFriendRequestAsync(targetPlayerId);
            if (!IsInstanceValid(this) || !IsInsideTree()) return;
            if (res.Success)
            {
                _outgoingRequestIds.Add(targetPlayerId);
                await LoadServerFriendsOverviewAsync();
            }
        }
        finally
        {
            _isFriendApiBusy = false;
        }
    }

    private async Task RespondRequestOnlineAsync(string targetPlayerId, bool accept)
    {
        var api = ApiClient.Instance;
        if (api == null) return;
        _isFriendApiBusy = true;
        try
        {
            var res = await api.RespondFriendRequestAsync(targetPlayerId, accept);
            if (!IsInstanceValid(this) || !IsInsideTree()) return;
            if (res.Success)
            {
                await LoadServerFriendsOverviewAsync();
            }
        }
        finally
        {
            _isFriendApiBusy = false;
        }
    }

    private async Task RemoveFriendOnlineAsync(string targetPlayerId)
    {
        var api = ApiClient.Instance;
        if (api == null) return;
        _isFriendApiBusy = true;
        try
        {
            var res = await api.RemoveFriendshipAsync(targetPlayerId);
            if (!IsInstanceValid(this) || !IsInsideTree()) return;
            if (res.Success)
            {
                await LoadServerFriendsOverviewAsync();
            }
        }
        finally
        {
            _isFriendApiBusy = false;
        }
    }

    public override void _Notification(int what)
    {
        if (what != (int)NotificationWMGoBackRequest || !IsInsideTree()) return;
        if (!MobileUiHelper.TryConsumeBackRequest()) return;

        if (_confirmDeleteOverlay != null && _confirmDeleteOverlay.Visible)
        {
            CloseDeleteDialog();
            return;
        }
        if (_chatDrawer != null && _chatDrawer.Visible)
        {
            _chatDrawer.Close();
            return;
        }
        GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
    }

    private void CloseDeleteDialog()
    {
        _pendingDeleteId = null;
        if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.Visible = false;
    }

    private static void ClearChildren(Node parent)
    {
        if (parent == null) return;
        foreach (Node child in parent.GetChildren())
            child.QueueFree();
    }
}
