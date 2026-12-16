using Godot;

namespace MarketMobile.UI;

/// <summary>
/// Component thanh hiển thị Vàng dùng chung giữa các màn hình (Sảnh, Nhân vật, Cửa hàng...).
/// </summary>
public partial class CoinBar : PanelContainer
{
    [Signal]
    public delegate void AddCoinPressedEventHandler();

    [Export] public int InitialCoins { get; set; } = 123456;
    [Export] public bool ShowAddButton { get; set; } = false;
    [Export] public Texture2D CurrencyIcon { get; set; }
    [Export] public Vector2 IconSize { get; set; } = new(42f, 42f);

    private TextureRect _iconRect;
    private Label _coinNumber;
    private Button _addCoinBtn;
    private Tween _coinTween;
    private Tween _pulseTween;
    private int _displayedCoins;
    private int _targetCoins;
    private bool _hasExplicitValue = false;

    public int Coins => _targetCoins;

    public Vector2 GetIconGlobalCenter()
    {
        if (_iconRect != null && IsInstanceValid(_iconRect))
        {
            var r = _iconRect.GetGlobalRect();
            return r.Position + r.Size * 0.5f;
        }
        var selfRect = GetGlobalRect();
        return selfRect.Position + new Vector2(36f, selfRect.Size.Y * 0.5f);
    }

    /// <summary>
    /// Nhảy nhẹ icon + sáng nhẹ thanh tiền tệ khi có đồng vàng / rau bay tới.
    /// </summary>
    public void PlayReceivePulse()
    {
        if (!IsInsideTree()) return;
        _pulseTween?.Kill();
        _pulseTween = CreateTween().SetParallel(true);

        if (_iconRect != null && IsInstanceValid(_iconRect))
        {
            _iconRect.PivotOffset = _iconRect.Size * 0.5f;
            _iconRect.Scale = new Vector2(1.26f, 1.26f);
            _pulseTween.TweenProperty(_iconRect, "scale", Vector2.One, 0.28f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
        }

        Modulate = new Color(1.16f, 1.14f, 1.04f, 1f);
        _pulseTween.TweenProperty(this, "modulate", Colors.White, 0.30f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    public override void _Ready()
    {
        _iconRect = GetNodeOrNull<TextureRect>("HBox/CoinIcon");
        _coinNumber = GetNodeOrNull<Label>("HBox/CoinNumber");
        _addCoinBtn = GetNodeOrNull<Button>("HBox/AddCoinBtn");

        if (_iconRect != null)
        {
            if (CurrencyIcon != null) _iconRect.Texture = CurrencyIcon;
            _iconRect.CustomMinimumSize = IconSize;
        }

        if (_addCoinBtn != null)
        {
            _addCoinBtn.Visible = ShowAddButton;
            _addCoinBtn.Pressed += () => EmitSignal(SignalName.AddCoinPressed);
        }

        if (!_hasExplicitValue)
        {
            _targetCoins = Mathf.Max(0, InitialCoins);
            _displayedCoins = _targetCoins;
        }

        UpdateCoinLabel(_displayedCoins);
    }

    /// <summary>
    /// Bật hoặc tắt nút dấu (+) trên thanh tiền tệ (chỉ dùng cho thanh Vé Quay).
    /// </summary>
    public void SetShowAddButton(bool show)
    {
        ShowAddButton = show;
        if (_addCoinBtn != null)
        {
            _addCoinBtn.Visible = show;
        }
    }

    /// <summary>
    /// Cập nhật số vàng hiển thị, hỗ trợ hiệu ứng nhảy số mượt và nháy nhẹ khi thay đổi.
    /// </summary>
    public void SetCoins(int amount, bool animate = true)
    {
        int clamped = Mathf.Max(0, amount);
        _hasExplicitValue = true;

        if (clamped == _targetCoins && _coinNumber != null)
        {
            UpdateCoinLabel(clamped);
            return;
        }

        int previousCoins = _displayedCoins;
        _targetCoins = clamped;

        if (_coinNumber == null || !animate || !IsInsideTree())
        {
            _displayedCoins = clamped;
            UpdateCoinLabel(clamped);
            return;
        }

        _coinTween?.Kill();
        _coinTween = CreateTween().SetParallel(true);
        _coinTween.TweenMethod(Callable.From<int>(val =>
        {
            _displayedCoins = val;
            UpdateCoinLabel(val);
        }), previousCoins, clamped, 0.42f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

        // Hiệu ứng nháy màu + nhún icon để người chơi nhận biết số dư vừa thay đổi rõ ràng
        bool gained = clamped > previousCoins;
        Color flashColor = gained
            ? new Color(0.58f, 1f, 0.68f, 1f)
            : new Color(1f, 0.68f, 0.48f, 1f);
        _coinNumber.Modulate = flashColor;
        _coinTween.TweenProperty(_coinNumber, "modulate", Colors.White, 0.42f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

        if (gained && _iconRect != null && IsInstanceValid(_iconRect))
        {
            _iconRect.PivotOffset = _iconRect.Size * 0.5f;
            _iconRect.Scale = new Vector2(1.22f, 1.22f);
            _coinTween.TweenProperty(_iconRect, "scale", Vector2.One, 0.34f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }

    private void UpdateCoinLabel(int value)
    {
        if (_coinNumber != null)
        {
            _coinNumber.Text = $"{value:N0}";
        }
    }
}
