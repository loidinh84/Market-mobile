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
    [Export] public Vector2 IconSize { get; set; } = new(76f, 76f);
    [Export] public float PillLeftOffset { get; set; } = -1f;

    private Control _pillBg;
    private Control _hbox;
    private Control _iconOverlay;
    private TextureRect _iconShadowRect;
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

        var bounceTarget = _iconOverlay ?? _iconRect;
        if (bounceTarget != null && IsInstanceValid(bounceTarget))
        {
            bounceTarget.PivotOffset = bounceTarget.Size * 0.5f;
            bounceTarget.Scale = new Vector2(1.14f, 1.14f);
            _pulseTween.TweenProperty(bounceTarget, "scale", Vector2.One, 0.26f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
        }

        Modulate = new Color(1.12f, 1.10f, 1.03f, 1f);
        _pulseTween.TweenProperty(this, "modulate", Colors.White, 0.30f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
    }

    public override void _Ready()
    {
        _pillBg = GetNodeOrNull<Control>("Root/PillBg");
        _hbox = GetNodeOrNull<Control>("Root/HBox");
        _iconOverlay = GetNodeOrNull<Control>("Root/IconOverlay");
        _iconShadowRect = GetNodeOrNull<TextureRect>("Root/IconOverlay/CoinIconShadow");
        _iconRect = GetNodeOrNull<TextureRect>("Root/IconOverlay/CoinIcon")
            ?? GetNodeOrNull<TextureRect>("HBox/CoinIcon");
        _coinNumber = GetNodeOrNull<Label>("Root/HBox/CoinNumber")
            ?? GetNodeOrNull<Label>("HBox/CoinNumber");
        _addCoinBtn = GetNodeOrNull<Button>("Root/HBox/AddCoinBtn")
            ?? GetNodeOrNull<Button>("HBox/AddCoinBtn");

        if (_iconRect != null)
        {
            if (CurrencyIcon != null)
            {
                _iconRect.Texture = CurrencyIcon;
                if (_iconShadowRect != null) _iconShadowRect.Texture = CurrencyIcon;
            }
            if (_iconOverlay == null)
            {
                _iconRect.CustomMinimumSize = IconSize;
            }
        }

        // Thu ngắn cạnh trái khung số khi dùng icon Rau (dáng nghiêng) để khung không bị lòi ra sau thân lá
        if (_pillBg != null)
        {
            string iconPath = (CurrencyIcon?.ResourcePath ?? _iconRect?.Texture?.ResourcePath ?? string.Empty).ToLowerInvariant();
            bool isRauIcon = iconPath.Contains("rau") || Name.ToString().Contains("Rau", System.StringComparison.OrdinalIgnoreCase) || Name.ToString().Contains("Gem", System.StringComparison.OrdinalIgnoreCase);
            float targetLeft = PillLeftOffset >= 0f ? PillLeftOffset : (isRauIcon ? 54f : 38f);
            _pillBg.OffsetLeft = targetLeft;
            if (_hbox != null)
            {
                _hbox.OffsetLeft = isRauIcon ? 90f : 84f;
            }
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

        var bounceTarget = _iconOverlay ?? _iconRect;
        if (gained && bounceTarget != null && IsInstanceValid(bounceTarget))
        {
            bounceTarget.PivotOffset = bounceTarget.Size * 0.5f;
            bounceTarget.Scale = new Vector2(1.12f, 1.12f);
            _coinTween.TweenProperty(bounceTarget, "scale", Vector2.One, 0.30f)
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
