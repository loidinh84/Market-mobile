using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class FriendChatDrawer : Control
{
    [Export] private PackedScene _chatFriendItemScene;

    private Control _drawer;
    private VBoxContainer _friendsVBox;
    private Control _conversationArea;
    private Label _partnerNameLabel;
    private ScrollContainer _messagesScroll;
    private RichTextLabel _messagesLabel;
    private LineEdit _chatInput;
    private Button _sendBtn;

    private string _activeFriendId;
    private string _activeFriendName;
    private bool _isSending;
    private Tween _drawerTween;
    private Tween _fadeTween;

    private const float DrawerWidth = 1100f;

    private readonly List<ChatFriendItem> _rows = new();
    private readonly Dictionary<string, List<string>> _chatHistory = new();
    private readonly Dictionary<string, string> _conversationIdByFriend = new();
    private readonly HashSet<string> _loadedFriendIds = new();
    private readonly HashSet<string> _seenMessageIds = new();

    private static bool IsOnlineChatMode() =>
        (PlayerDataManager.Instance?.IsOnlineSession ?? false) && ApiClient.Instance != null;

    public override void _Ready()
    {
        _chatFriendItemScene ??= GD.Load<PackedScene>("res://prefabs/ui/chat_friend_item.tscn");

        _drawer = GetNodeOrNull<Control>("ChatDrawer");
        _friendsVBox = GetNodeOrNull<VBoxContainer>("ChatDrawer/ChatFriendsScroll/ChatFriendsVBox");
        _conversationArea = GetNodeOrNull<Control>("ChatDrawer/ConversationArea");
        _partnerNameLabel = GetNodeOrNull<Label>("ChatDrawer/ConversationArea/PartnerHeaderHBox/PartnerNameLabel");
        _messagesScroll = GetNodeOrNull<ScrollContainer>("ChatDrawer/ConversationArea/MessagesScroll");
        _messagesLabel = GetNodeOrNull<RichTextLabel>("ChatDrawer/ConversationArea/MessagesScroll/MessagesLabel");
        _chatInput = GetNodeOrNull<LineEdit>("ChatDrawer/InputHBox/ChatInput");

        var backdrop = GetNodeOrNull<Control>("Backdrop");
        if (backdrop != null) backdrop.GuiInput += OnBackdropInput;

        var collapseBtn = GetNodeOrNull<Button>("ChatDrawer/CollapseBtn");
        if (collapseBtn != null) collapseBtn.Pressed += Close;

        _sendBtn = GetNodeOrNull<Button>("ChatDrawer/InputHBox/SendBtn");
        if (_sendBtn != null) _sendBtn.Pressed += OnSendPressed;

        if (_chatInput != null) _chatInput.TextSubmitted += (_) => OnSendPressed();

        var emojiBtn = GetNodeOrNull<TextureButton>("ChatDrawer/InputHBox/EmojiBtn");
        if (emojiBtn != null) emojiBtn.Pressed += OnEmojiPressed;

        MobileUiHelper.AttachKeyboardAvoidance(_drawer, _chatInput);
        MobileUiHelper.AttachElasticOverscroll(_messagesScroll);

        if (RealtimeMatchClient.Instance != null)
        {
            RealtimeMatchClient.Instance.ChatMessageReceived += OnRealtimeChatMessageReceived;
        }

        Visible = false;
    }

    public override void _ExitTree()
    {
        if (RealtimeMatchClient.Instance != null)
        {
            RealtimeMatchClient.Instance.ChatMessageReceived -= OnRealtimeChatMessageReceived;
        }
        _drawerTween?.Kill();
        _fadeTween?.Kill();
    }

    public void Open(IReadOnlyList<(string Id, string Name)> friends, string selectedId, string selectedName)
    {
        RebuildFriendList(friends);
        SelectFriend(selectedId, selectedName, false);

        if (_drawer == null) return;
        bool wasVisible = Visible;
        Visible = true;

        if (!wasVisible)
        {
            _drawerTween?.Kill();
            _drawer.OffsetLeft = -DrawerWidth;
            _drawer.OffsetRight = 0f;

            _drawerTween = CreateTween().SetParallel(true)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            _drawerTween.TweenProperty(_drawer, "offset_left", 0f, 0.24f);
            _drawerTween.TweenProperty(_drawer, "offset_right", DrawerWidth, 0.24f);
        }

        _chatInput?.GrabFocus();
    }

    public void Close()
    {
        if (_drawer == null) return;

        _drawerTween?.Kill();
        _drawerTween = CreateTween().SetParallel(true)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        _drawerTween.TweenProperty(_drawer, "offset_left", -DrawerWidth, 0.2f);
        _drawerTween.TweenProperty(_drawer, "offset_right", 0f, 0.2f);
        _drawerTween.Chain().TweenCallback(Callable.From(() => Visible = false));
    }

    private void RebuildFriendList(IReadOnlyList<(string Id, string Name)> friends)
    {
        if (_friendsVBox == null || _chatFriendItemScene == null) return;

        _rows.Clear();
        foreach (Node child in _friendsVBox.GetChildren())
            child.QueueFree();

        foreach (var (id, name) in friends)
        {
            var item = _chatFriendItemScene.Instantiate<ChatFriendItem>();
            _friendsVBox.AddChild(item);
            item.Setup(id, name);
            item.Selected += (fId, fName) => SelectFriend(fId, fName, true);
            _rows.Add(item);
        }
    }

    private void SelectFriend(string friendId, string friendName, bool animate)
    {
        if (animate && friendId == _activeFriendId) return;

        _activeFriendId = friendId;
        _activeFriendName = friendName;
        if (!_chatHistory.ContainsKey(friendId))
            _chatHistory[friendId] = new List<string>();

        if (_partnerNameLabel != null)
            _partnerNameLabel.Text = friendName;

        foreach (var row in _rows)
            row.SetSelected(row.FriendId == _activeFriendId, animate);

        RefreshMessages();

        if (IsOnlineChatMode() && !_loadedFriendIds.Contains(friendId))
        {
            _ = LoadHistoryOnlineAsync(friendId, friendName);
        }

        if (animate && _conversationArea != null)
        {
            _fadeTween?.Kill();
            _conversationArea.Modulate = new Color(1, 1, 1, 0.25f);
            _fadeTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            _fadeTween.TweenProperty(_conversationArea, "modulate:a", 1.0f, 0.16f);
        }
    }

    private void OnBackdropInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton btn && btn.Pressed && btn.ButtonIndex == MouseButton.Left)
            Close();
    }

    private void OnEmojiPressed()
    {
        if (_chatInput == null) return;
        _chatInput.Text += ":) ";
        _chatInput.GrabFocus();
        _chatInput.CaretColumn = _chatInput.Text.Length;
    }

    private void OnSendPressed()
    {
        if (_chatInput == null || string.IsNullOrWhiteSpace(_chatInput.Text) || string.IsNullOrEmpty(_activeFriendId))
            return;

        string txt = _chatInput.Text.Trim();
        _chatInput.Text = string.Empty;

        if (IsOnlineChatMode())
        {
            _ = SendOnlineAsync(_activeFriendId, txt);
            return;
        }

        if (!_chatHistory.ContainsKey(_activeFriendId))
            _chatHistory[_activeFriendId] = new List<string>();

        _chatHistory[_activeFriendId].Add($"[b]Bạn:[/b] {EscapeBbCode(txt)}");
        RefreshMessages();
    }

    private async Task LoadHistoryOnlineAsync(string friendId, string friendName)
    {
        var api = ApiClient.Instance;
        if (api == null) return;

        var res = await api.OpenDirectConversationAsync(friendId, limit: 40);
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        if (!res.Success || res.Data == null) return;

        _conversationIdByFriend[friendId] = res.Data.ConversationId;
        _loadedFriendIds.Add(friendId);

        var lines = new List<string>();
        if (res.Data.Messages != null)
        {
            foreach (var m in res.Data.Messages)
            {
                if (!string.IsNullOrEmpty(m.Id)) _seenMessageIds.Add(m.Id);
                lines.Add(FormatMessageLine(m, friendName));
            }
        }
        _chatHistory[friendId] = lines;

        if (_activeFriendId == friendId)
        {
            RefreshMessages();
        }
    }

    private async Task SendOnlineAsync(string friendId, string text)
    {
        var api = ApiClient.Instance;
        if (api == null || _isSending) return;

        _isSending = true;
        if (_sendBtn != null) _sendBtn.Disabled = true;
        try
        {
            var res = await api.SendDirectMessageAsync(friendId, text);
            if (!IsInstanceValid(this) || !IsInsideTree()) return;

            if (!_chatHistory.ContainsKey(friendId))
                _chatHistory[friendId] = new List<string>();

            if (!res.Success || res.Data?.Message == null)
            {
                string err = !string.IsNullOrWhiteSpace(res.Message) ? res.Message : "Không thể gửi tin nhắn!";
                _chatHistory[friendId].Add($"[color=#E05252][Cảnh báo] {EscapeBbCode(err)}[/color]");
                if (_activeFriendId == friendId) RefreshMessages();
                return;
            }

            _conversationIdByFriend[friendId] = res.Data.ConversationId;
            if (!string.IsNullOrEmpty(res.Data.Message.Id)) _seenMessageIds.Add(res.Data.Message.Id);
            _chatHistory[friendId].Add(FormatMessageLine(res.Data.Message, _activeFriendName));

            if (res.Data.Moderated)
            {
                string notice = !string.IsNullOrWhiteSpace(res.Data.ModerationNotice)
                    ? res.Data.ModerationNotice
                    : "Một số từ ngữ không phù hợp đã được hệ thống tự động ẩn đi.";
                _chatHistory[friendId].Add($"[color=#D69E2E][Kiểm duyệt] {EscapeBbCode(notice)}[/color]");
            }

            if (_activeFriendId == friendId) RefreshMessages();
        }
        finally
        {
            _isSending = false;
            if (IsInstanceValid(this) && _sendBtn != null) _sendBtn.Disabled = false;
        }
    }

    private void OnRealtimeChatMessageReceived(RealtimeChatMessageEventDto evt)
    {
        if (!IsInstanceValid(this) || !IsInsideTree() || evt?.Message == null) return;
        if (!string.IsNullOrEmpty(evt.Message.Id) && !_seenMessageIds.Add(evt.Message.Id)) return;

        string friendId = !string.IsNullOrWhiteSpace(evt.FriendId) ? evt.FriendId : evt.Message.SenderId;
        if (string.IsNullOrWhiteSpace(friendId)) return;

        if (!string.IsNullOrWhiteSpace(evt.ConversationId))
            _conversationIdByFriend[friendId] = evt.ConversationId;

        if (!_chatHistory.ContainsKey(friendId))
            _chatHistory[friendId] = new List<string>();

        _chatHistory[friendId].Add(FormatMessageLine(evt.Message, evt.Message.SenderName));

        if (Visible && _activeFriendId == friendId)
        {
            RefreshMessages();
            if (!evt.Message.IsSelf && !string.IsNullOrWhiteSpace(evt.ConversationId))
            {
                _ = ApiClient.Instance?.MarkConversationReadAsync(evt.ConversationId, evt.Message.Id);
            }
        }
    }

    private static string FormatMessageLine(ChatMessageDto m, string fallbackSender)
    {
        string sender = m.IsSelf ? "Bạn" : (!string.IsNullOrWhiteSpace(m.SenderName) ? m.SenderName : fallbackSender);
        string body = !string.IsNullOrEmpty(m.StickerId) ? "[Nhãn dán]" : (m.Text ?? string.Empty);
        return $"[b]{EscapeBbCode(sender)}:[/b] {EscapeBbCode(body)}";
    }

    private static string EscapeBbCode(string raw) => (raw ?? string.Empty).Replace("[", "[lb]");

    private void RefreshMessages()
    {
        if (_messagesLabel == null || string.IsNullOrEmpty(_activeFriendId)) return;

        _messagesLabel.Text = _chatHistory.TryGetValue(_activeFriendId, out var lines)
            ? string.Join("\n", lines)
            : string.Empty;

        if (_messagesScroll != null)
            CallDeferred(MethodName.ScrollToBottom);
    }

    private void ScrollToBottom()
    {
        var vBar = _messagesScroll?.GetVScrollBar();
        if (vBar != null)
            _messagesScroll.ScrollVertical = (int)vBar.MaxValue;
    }
}
