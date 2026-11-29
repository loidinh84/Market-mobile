using Godot;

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

    public const float ActiveWidth = 350f;
    public const float InactiveWidth = 286f;
    public const float TabHeight = 134f;

    private const float InactiveIconCenterX = 118f;
    private const float InactiveIconCenterY = 30f;
    private const float ActiveIconCenterY = 67f;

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
        return new Vector2(96f, 96f);
    }

    public Vector2 GetInactiveIconSize()
    {
        return new Vector2(88f, 88f);
    }

    public Vector2 GetActiveIconPos()
    {
        string t = NormalizedTitle;
        var size = GetActiveIconSize();
        float centerX = 234f;

        if (TabIndex == 0 || t == "Sảnh")
            centerX = 226f;
        else if (TabIndex == 1 || t == "Nhân vật")
            centerX = 244f;
        else if (TabIndex == 2 || t == "Sự kiện")
            centerX = 234f;
        else if (TabIndex == 3 || t == "Cửa hàng")
            centerX = 244f;
        else if (TabIndex == 4 || t == "Túi đồ" || t == "Cài đặt")
            centerX = 230f;

        return new Vector2(centerX - size.X * 0.5f, ActiveIconCenterY - size.Y * 0.5f);
    }

    public Vector2 GetInactiveIconPos()
    {
        var size = GetInactiveIconSize();
        return new Vector2(InactiveIconCenterX - size.X * 0.5f, InactiveIconCenterY - size.Y * 0.5f);
    }

    public Vector2 GetActiveLabelPos()
    {
        string t = NormalizedTitle;
        if (TabIndex == 0 || t == "Sảnh")
            return new Vector2(62f, 37f);
        if (TabIndex == 1 || t == "Nhân vật")
            return new Vector2(36f, 38f);
        if (TabIndex == 2 || t == "Sự kiện")
            return new Vector2(50f, 38f);
        if (TabIndex == 3 || t == "Cửa hàng")
            return new Vector2(34f, 38f);
        if (TabIndex == 4 || t == "Túi đồ" || t == "Cài đặt")
            return new Vector2(60f, 38f);
        return new Vector2(44f, 38f);
    }

    private static readonly Vector2 ActiveLabelSize = new(190f, 56f);
    private static readonly Vector2 InactiveLabelPos = new(0f, 70f);
    private static readonly Vector2 InactiveLabelSize = new(236f, 46f);
    private const int InactiveFontSize = 38;

    private int GetActiveFontSize()
    {
        return (Title != null && Title.Length <= 4) ? 42 : 36;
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
            _clickBtn.ButtonDown += OnPressVisualDown;
            _clickBtn.ButtonUp += OnPressVisualUp;
            _clickBtn.MouseExited += OnPressVisualUp;
        }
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

                _animTween.TweenProperty(this, "custom_minimum_size:x", ActiveWidth, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(this, "size:x", ActiveWidth, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

                _animTween.TweenProperty(_iconRect, "position", activeIconPos, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(_iconRect, "size", activeIconSize, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

                _animTween.TweenProperty(_titleLabel, "position", activeLabelPos, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(_titleLabel, "size", ActiveLabelSize, 0.22f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _animTween.TweenMethod(Callable.From<int>(size => _titleLabel.AddThemeFontSizeOverride("font_size", size)),
                    currentFontSize, targetFontSize, 0.22f);
            }
            else
            {
                CustomMinimumSize = new Vector2(ActiveWidth, TabHeight);
                Size = new Vector2(ActiveWidth, TabHeight);
                _iconRect.Position = activeIconPos;
                _iconRect.Size = activeIconSize;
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

            if (animate && !Engine.IsEditorHint())
            {
                _animTween = CreateTween().SetParallel(true);

                _animTween.TweenProperty(this, "custom_minimum_size:x", InactiveWidth, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(this, "size:x", InactiveWidth, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

                _animTween.TweenProperty(_iconRect, "position", inactiveIconPos, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(_iconRect, "size", inactiveIconSize, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

                _animTween.TweenProperty(_titleLabel, "position", InactiveLabelPos, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _animTween.TweenProperty(_titleLabel, "size", InactiveLabelSize, 0.2f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                _animTween.TweenMethod(Callable.From<int>(size => _titleLabel.AddThemeFontSizeOverride("font_size", size)),
                    currentFontSize, targetFontSize, 0.2f);
            }
            else
            {
                CustomMinimumSize = new Vector2(InactiveWidth, TabHeight);
                Size = new Vector2(InactiveWidth, TabHeight);
                _iconRect.Position = inactiveIconPos;
                _iconRect.Size = inactiveIconSize;
                _titleLabel.Position = InactiveLabelPos;
                _titleLabel.Size = InactiveLabelSize;
                _titleLabel.AddThemeFontSizeOverride("font_size", targetFontSize);
            }
        }
    }
}
