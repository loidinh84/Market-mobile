using Godot;

namespace MarketMobile.UI;

public partial class FindFriendItem : VBoxContainer
{
    [Signal]
    public delegate void AddFriendRequestedEventHandler(string playerId);

    public string PlayerId { get; private set; } = string.Empty;
    public string DisplayCode { get; private set; } = string.Empty;
    public string PlayerName { get; private set; } = string.Empty;
    public bool AlreadyFriend { get; private set; }
    private string _customButtonText;
    private bool _forceDisableButton;

    private Label _nameLabel;
    private Label _idLabel;
    private Button _addFriendBtn;

    public override void _Ready()
    {
        _nameLabel = GetNodeOrNull<Label>("RowHBox/InfoVBox/NameLabel");
        _idLabel = GetNodeOrNull<Label>("RowHBox/InfoVBox/IdLabel");
        _addFriendBtn = GetNodeOrNull<Button>("RowHBox/AddFriendBtn");

        if (_addFriendBtn != null)
            _addFriendBtn.Pressed += OnAddFriendPressed;

        ApplyData();
    }

    public void Setup(string playerId, string playerName, bool alreadyFriend, string displayCode = null, string customButtonText = null, bool disableButton = false)
    {
        PlayerId = playerId;
        DisplayCode = !string.IsNullOrWhiteSpace(displayCode) ? displayCode : playerId;
        PlayerName = playerName;
        AlreadyFriend = alreadyFriend;
        _customButtonText = customButtonText;
        _forceDisableButton = disableButton;
        ApplyData();
    }

    private void ApplyData()
    {
        if (_nameLabel != null && !string.IsNullOrEmpty(PlayerName))
            _nameLabel.Text = PlayerName;

        string shownId = !string.IsNullOrWhiteSpace(DisplayCode) ? DisplayCode : PlayerId;
        if (_idLabel != null && !string.IsNullOrEmpty(shownId))
            _idLabel.Text = $"ID: {shownId}";

        if (_addFriendBtn != null)
        {
            bool disabled = AlreadyFriend || _forceDisableButton;
            _addFriendBtn.Text = !string.IsNullOrWhiteSpace(_customButtonText)
                ? _customButtonText
                : (AlreadyFriend ? "Đã kết bạn" : "Kết bạn");
            _addFriendBtn.Disabled = disabled;
            _addFriendBtn.MouseDefaultCursorShape = disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        }
    }

    private void OnAddFriendPressed()
    {
        EmitSignal(SignalName.AddFriendRequested, PlayerId);
    }
}
