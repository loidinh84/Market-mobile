using Godot;
using MarketMobile.Core;

namespace MarketMobile.UI;

public partial class SidebarTab : Control
{
    [Signal]
    public delegate void TabSelectedEventHandler(int tabIndex);

    [Export] public string Title { get; set; } = "";
    [Export] public Texture2D IconTexture { get; set; }
    [Export] public int TabIndex { get; set; } = 0;
    [Export] public bool IsActive { get; set; } = false;

    [Export] private Texture2D _tabBgTexture;

    private static readonly Color ActiveBgTint = Colors.White;
    private static readonly Color InactiveBgTint = new(0.76f, 0.80f, 0.86f, 0.96f);
    private static readonly Color PressedBgTint = new(0.66f, 0.70f, 0.76f, 1.0f);

    private Control _bgTexture;
    private TextureRect _iconRect;
    private Label _titleLabel;
    private Button _clickBtn;
    private Tween _animTween;
    private PanelContainer _notifBadge;
    private Label _notifBadgeLabel;
    private Tween _notifPulseTween;

    public const float ActiveWidth = 366f;
    public const float InactiveWidth = 300f;
    public const float TabHeight = 144f;

    private float _leftSafeInset = 0f;
    private float EffectiveActiveWidth => ActiveWidth + _leftSafeInset;
    private float EffectiveInactiveWidth => InactiveWidth + _leftSafeInset;

    private const float InactiveIconCenterX = 124f;
    private const float InactiveIconCenterY = 32f;
    private const float ActiveIconCenterY = 72f;

    /// <summary>
    /// Đẩy chữ & icon bên trong tab sang phải đúng bằng vùng camera đục lỗ bên trái,
    /// trong khi BgTexture (NinePatchRect) vẫn bám sát mép trái màn hình không tạo khe hở.
    /// </summary>
    public void SetLeftSafeInset(float inset)
    {
        float clamped = Mathf.Max(0f, inset);
        if (Mathf.IsEqualApprox(_leftSafeInset, clamped)) return;
        _leftSafeInset = clamped;
        SetActive(IsActive, animate: false);
    }

    private string NormalizedTitle => Title?.Trim() ?? "";

    private void SetBgTexture(Texture2D tex)
    {
        if (tex == null || _bgTexture == null) return;
        if (_bgTexture is NinePatchRect np)
            np.Texture = tex;
        else if (_bgTexture is TextureRect tr)
            tr.Texture = tex;
    }

    public Vector2 GetActiveIconSize()
    {
        return new Vector2(102f, 102f);
    }

    public Vector2 GetInactiveIconSize()
    {
        return new Vector2(94f, 94f);
    }

    public Vector2 GetActiveIconPos()
    {
        string t = NormalizedTitle;
        var size = GetActiveIconSize();
        float centerX = 246f;

        if (TabIndex == 0 || t == "Sảnh")
            centerX = 238f;
        else if (TabIndex == 1 || t == "Nhân vật")
            centerX = 256f;
        else if (TabIndex == 2 || t == "Sự kiện")
            centerX = 246f;
        else if (TabIndex == 3 || t == "Cửa hàng")
            centerX = 256f;
        else if (TabIndex == 4 || t == "Túi đồ" || t == "Cài đặt")
            centerX = 242f;

        return new Vector2(centerX + _leftSafeInset - size.X * 0.5f, ActiveIconCenterY - size.Y * 0.5f);
    }

    public Vector2 GetInactiveIconPos()
    {
        var size = GetInactiveIconSize();
        return new Vector2(InactiveIconCenterX + _leftSafeInset - size.X * 0.5f, InactiveIconCenterY - size.Y * 0.5f);
    }

    public Vector2 GetActiveLabelPos()
    {
        string t = NormalizedTitle;
        float baseX = 44f;
        float baseY = 44f;
        if (TabIndex == 0 || t == "Sảnh")
        {
            baseX = 62f;
            baseY = 43f;
        }
        else if (TabIndex == 1 || t == "Nhân vật")
            baseX = 34f;
        else if (TabIndex == 2 || t == "Sự kiện")
            baseX = 48f;
        else if (TabIndex == 3 || t == "Cửa hàng")
            baseX = 32f;
        else if (TabIndex == 4 || t == "Túi đồ" || t == "Cài đặt")
            baseX = 58f;
        return new Vector2(baseX + _leftSafeInset, baseY);
    }

    private static readonly Vector2 ActiveLabelSize = new(206f, 60f);
    private static readonly Vector2 InactiveLabelPos = new(0f, 76f);
    private static readonly Vector2 InactiveLabelSize = new(248f, 50f);
    private const int InactiveFontSize = 41;

    private int GetActiveFontSize()
    {
        return (Title != null && Title.Length <= 4) ? 46 : 40;
    }
    public override void _Ready()
    {
        _bgTexture = GetNodeOrNull<Control>("BgTexture");
        _iconRect = GetNodeOrNull<TextureRect>("IconRect");
        _titleLabel = GetNodeOrNull<Label>("TitleLabel");
        _clickBtn = GetNodeOrNull<Button>("ClickBtn");

        _tabBgTexture ??= GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_sidebar.png");
        SetBgTexture(_tabBgTexture);

        if (_iconRect != null && IconTexture != null)
            _iconRect.Texture = IconTexture;

        if (_titleLabel != null)
        {
            if (!string.IsNullOrEmpty(Title))
                _titleLabel.Text = Title;
            else
                Title = _titleLabel.Text;
        }

        if (_clickBtn != null)
        {
            _clickBtn.Pressed += OnClick;
            AudioManager.SuppressAutoClick(_clickBtn);
            _clickBtn.ButtonDown += OnPressVisualDown;
            _clickBtn.ButtonUp += OnPressVisualUp;
            _clickBtn.MouseExited += OnPressVisualUp;
        }
    }

    public override void _ExitTree()
    {
        _animTween?.Kill();
        _notifPulseTween?.Kill();
    }

    /// <summary>
    /// Hiển thị hoặc ẩn chấm đỏ thông báo thông minh bám sát góc trên phải của icon tab
    /// (count <= 0: chấm tròn đỏ thuần gọn đẹp 20x20; count > 0: viên nang đếm số lượng hành động).
    /// </summary>
    public void SetNotificationBadge(bool show, int count = 0)
    {
        if (!show)
        {
            _notifPulseTween?.Kill();
            if (_notifBadge != null && IsInstanceValid(_notifBadge))
            {
                _notifBadge.Visible = false;
            }
            return;
        }

        if (_notifBadge == null || !IsInstanceValid(_notifBadge))
        {
            _notifBadge = new PanelContainer
            {
                Name = "SmartNotifBadge",
                MouseFilter = MouseFilterEnum.Ignore
            };

            _notifBadgeLabel = new Label
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore
            };
            var orcFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");
            if (orcFont != null) _notifBadgeLabel.AddThemeFontOverride("font", orcFont);
            _notifBadgeLabel.AddThemeFontSizeOverride("font_size", 17);
            _notifBadgeLabel.AddThemeColorOverride("font_color", Colors.White);
            _notifBadgeLabel.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.03f, 0.03f, 0.96f));
            _notifBadgeLabel.AddThemeConstantOverride("outline_size", 3);
            _notifBadge.AddChild(_notifBadgeLabel);
            AddChild(_notifBadge);
        }

        bool hasCount = count > 0;
        var badgeStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.91f, 0.17f, 0.19f, 1f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            BorderColor = new Color(1f, 0.95f, 0.74f, 0.98f),
            ShadowColor = new Color(0f, 0f, 0f, 0.42f),
            ShadowSize = 4
        };

        if (hasCount)
        {
            badgeStyle.CornerRadiusTopLeft = 14;
            badgeStyle.CornerRadiusTopRight = 14;
            badgeStyle.CornerRadiusBottomRight = 14;
            badgeStyle.CornerRadiusBottomLeft = 14;
            badgeStyle.ContentMarginLeft = 8;
            badgeStyle.ContentMarginTop = 2;
            badgeStyle.ContentMarginRight = 8;
            badgeStyle.ContentMarginBottom = 3;
            _notifBadge.CustomMinimumSize = new Vector2(28, 28);
            if (_notifBadgeLabel != null)
            {
                _notifBadgeLabel.Visible = true;
                _notifBadgeLabel.Text = count > 99 ? "99+" : count.ToString();
            }
        }
        else
        {
            badgeStyle.CornerRadiusTopLeft = 11;
            badgeStyle.CornerRadiusTopRight = 11;
            badgeStyle.CornerRadiusBottomRight = 11;
            badgeStyle.CornerRadiusBottomLeft = 11;
            badgeStyle.ContentMarginLeft = 0;
            badgeStyle.ContentMarginTop = 0;
            badgeStyle.ContentMarginRight = 0;
            badgeStyle.ContentMarginBottom = 0;
            _notifBadge.CustomMinimumSize = new Vector2(20, 20);
            if (_notifBadgeLabel != null)
            {
                _notifBadgeLabel.Visible = false;
                _notifBadgeLabel.Text = string.Empty;
            }
        }

        _notifBadge.AddThemeStyleboxOverride("panel", badgeStyle);
        _notifBadge.ResetSize();
        _notifBadge.Visible = true;
        _notifBadge.Position = GetTargetNotifBadgePos(IsActive);

        _notifPulseTween?.Kill();
        Vector2 bSize = _notifBadge.GetCombinedMinimumSize();
        _notifBadge.PivotOffset = bSize * 0.5f;
        _notifPulseTween = CreateTween().SetLoops();
        _notifPulseTween.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _notifPulseTween.TweenProperty(_notifBadge, "scale", new Vector2(1.10f, 1.10f), 0.85f);
        _notifPulseTween.TweenProperty(_notifBadge, "scale", Vector2.One, 0.85f);
    }

    private Vector2 GetTargetNotifBadgePos(bool active)
    {
        Vector2 iconPos = active ? GetActiveIconPos() : GetInactiveIconPos();
        Vector2 iconSize = active ? GetActiveIconSize() : GetInactiveIconSize();
        Vector2 badgeSize = (_notifBadge != null && IsInstanceValid(_notifBadge))
            ? _notifBadge.GetCombinedMinimumSize()
            : new Vector2(20f, 20f);
        // Bám gọn vào vai góc trên-phải của biểu tượng tab để không trôi ra cạnh vát chéo
        float bx = iconPos.X + iconSize.X - badgeSize.X * 0.55f;
        float by = Mathf.Max(6f, iconPos.Y - badgeSize.Y * 0.15f);
        return new Vector2(bx, by);
    }

    private void UpdateNotifBadgePosition()
    {
        if (_notifBadge == null || !IsInstanceValid(_notifBadge)) return;
        _notifBadge.Position = GetTargetNotifBadgePos(IsActive);
    }

    private void OnPressVisualDown()
    {
        if (_bgTexture != null)
            _bgTexture.SelfModulate = PressedBgTint;
    }

    private void OnPressVisualUp()
    {
        if (_bgTexture != null)
            _bgTexture.SelfModulate = IsActive ? ActiveBgTint : InactiveBgTint;
    }

    private void OnClick()
    {
        EmitSignal(SignalName.TabSelected, TabIndex);
    }

    public void SetActive(bool active, bool animate = true)
    {
        IsActive = active;

        _bgTexture ??= GetNodeOrNull<Control>("BgTexture");
        _iconRect ??= GetNodeOrNull<TextureRect>("IconRect");
        _titleLabel ??= GetNodeOrNull<Label>("TitleLabel");

        if (_bgTexture == null || _iconRect == null || _titleLabel == null)
            return;

        _animTween?.Kill();

        int targetFontSize = active ? GetActiveFontSize() : InactiveFontSize;
        int currentFontSize = _titleLabel.GetThemeFontSize("font_size");
        if (currentFontSize <= 0) currentFontSize = targetFontSize;

        if (active)
        {
            SetBgTexture(_tabBgTexture);
            _bgTexture.SelfModulate = ActiveBgTint;

            _titleLabel.HorizontalAlignment = HorizontalAlignment.Left;
            var activeIconPos = GetActiveIconPos();
            var activeIconSize = GetActiveIconSize();
            var activeLabelPos = GetActiveLabelPos();

            if (animate && !Engine.IsEditorHint())
            {
                _animTween = CreateTween().SetParallel(true);

                _animTween.TweenProperty(this, "custom_minimum_size:x", EffectiveActiveWidth, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(this, "size:x", EffectiveActiveWidth, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

                _animTween.TweenProperty(_iconRect, "position", activeIconPos, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(_iconRect, "size", activeIconSize, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                if (_notifBadge != null && IsInstanceValid(_notifBadge) && _notifBadge.Visible)
                {
                    _animTween.TweenProperty(_notifBadge, "position", GetTargetNotifBadgePos(true), 0.22f)
                        .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                }

                _animTween.TweenProperty(_titleLabel, "position", activeLabelPos, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(_titleLabel, "size", ActiveLabelSize, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _animTween.TweenMethod(Callable.From<int>(size => _titleLabel.AddThemeFontSizeOverride("font_size", size)),
                    currentFontSize, targetFontSize, 0.22f);
            }
            else
            {
                CustomMinimumSize = new Vector2(EffectiveActiveWidth, TabHeight);
                Size = new Vector2(EffectiveActiveWidth, TabHeight);
                _iconRect.Position = activeIconPos;
                _iconRect.Size = activeIconSize;
                UpdateNotifBadgePosition();
                _titleLabel.Position = activeLabelPos;
                _titleLabel.Size = ActiveLabelSize;
                _titleLabel.AddThemeFontSizeOverride("font_size", targetFontSize);
            }
        }
        else
        {
            SetBgTexture(_tabBgTexture);
            _bgTexture.SelfModulate = InactiveBgTint;

            _titleLabel.HorizontalAlignment = HorizontalAlignment.Center;
            var inactiveIconPos = GetInactiveIconPos();
            var inactiveIconSize = GetInactiveIconSize();
            var inactiveLabelPos = new Vector2(InactiveLabelPos.X + _leftSafeInset, InactiveLabelPos.Y);

            if (animate && !Engine.IsEditorHint())
            {
                _animTween = CreateTween().SetParallel(true);

                _animTween.TweenProperty(this, "custom_minimum_size:x", EffectiveInactiveWidth, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(this, "size:x", EffectiveInactiveWidth, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

                _animTween.TweenProperty(_iconRect, "position", inactiveIconPos, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(_iconRect, "size", inactiveIconSize, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                if (_notifBadge != null && IsInstanceValid(_notifBadge) && _notifBadge.Visible)
                {
                    _animTween.TweenProperty(_notifBadge, "position", GetTargetNotifBadgePos(false), 0.2f)
                        .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                }

                _animTween.TweenProperty(_titleLabel, "position", inactiveLabelPos, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(_titleLabel, "size", InactiveLabelSize, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _animTween.TweenMethod(Callable.From<int>(size => _titleLabel.AddThemeFontSizeOverride("font_size", size)),
                    currentFontSize, targetFontSize, 0.2f);
            }
            else
            {
                CustomMinimumSize = new Vector2(EffectiveInactiveWidth, TabHeight);
                Size = new Vector2(EffectiveInactiveWidth, TabHeight);
                _iconRect.Position = inactiveIconPos;
                _iconRect.Size = inactiveIconSize;
                UpdateNotifBadgePosition();
                _titleLabel.Position = inactiveLabelPos;
                _titleLabel.Size = InactiveLabelSize;
                _titleLabel.AddThemeFontSizeOverride("font_size", targetFontSize);
            }
        }
    }
}
