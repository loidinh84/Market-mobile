using System;
using Godot;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Lớp phủ hướng dẫn tân thủ đa năng (Spotlight 4 mảng cắt lỗ bấm xuyên thật + Khung thoại Bà Bảy + Mũi tên chỉ + Nút Bỏ qua).
/// - Hỗ trợ 3 chế độ:
///   1) CardOnly: nền mờ chặn nền, người chơi bấm nút chính/phụ trên thẻ thoại Bà Bảy.
///   2) HoleAction: cắt lỗ đúng kích thước nút thật để người chơi bấm trực tiếp vào nút đó.
///   3) FullPassThrough: không chặn chạm toàn màn hình (dùng cho bước vuốt kéo camera / Minimap).
/// </summary>
public partial class TutorialSpotlightOverlay : CanvasLayer
{
	public enum DisplayMode
	{
		CardOnly = 0,
		HoleAction = 1,
		FullPassThrough = 2
	}

	private static readonly Texture2D TexMrs7Avatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");
	private static readonly Texture2D TexDialogFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
	private static readonly Texture2D TexPortraitFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/frame_avatar_selected.png");
	private static readonly Texture2D TexBadgePill = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/badge_selected_pill.png");
	private static readonly Texture2D TexBtnPrimary = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexBtnSecondary = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");
	private static readonly Texture2D TexBtnSkip = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png");
	private static readonly Color ScrimColor = new(0.03f, 0.06f, 0.09f, 0.72f);

	private Control _root;
	private ColorRect _scrimTop;
	private ColorRect _scrimBottom;
	private ColorRect _scrimLeft;
	private ColorRect _scrimRight;
	private ColorRect _fullScrim;

	private Panel _highlightFrame;
	private Label _pointerArrow;
	private Button _skipBtn;

	private PanelContainer _dialogCard;
	private Label _badgeLabel;
	private Label _titleLabel;
	private Label _bodyLabel;
	private HBoxContainer _actionsRow;
	private Button _primaryBtn;
	private Button _secondaryBtn;

	private Control _targetControl;
	private Rect2 _manualHoleRect;
	private bool _useManualHole;
	private float _holePadding = 10f;
	private DisplayMode _mode = DisplayMode.CardOnly;

	private Action _onPrimary;
	private Action _onSecondary;
	private Action _onSkip;

	private float _pulseTime = 0f;
	private bool _isShowing = false;
	private Tween _entryTween;

	public bool IsShowing => _isShowing && Visible;

	public override void _Ready()
	{
		Layer = 85;
		ProcessMode = ProcessModeEnum.Always;
		BuildTree();
		Visible = false;
	}

	public override void _ExitTree()
	{
		_entryTween?.Kill();
	}

	public override void _Process(double delta)
	{
		if (!_isShowing || !Visible) return;
		float dt = Mathf.Min((float)delta, 0.05f);
		_pulseTime += dt;

		UpdateSpotlightGeometry();
		AnimateHighlightVisuals();
	}

	private void BuildTree()
	{
		_root = new Control
		{
			Name = "TutorialOverlayRoot",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);

		_fullScrim = new ColorRect
		{
			Name = "FullScrim",
			Color = ScrimColor,
			MouseFilter = Control.MouseFilterEnum.Stop,
			Visible = false
		};
		_fullScrim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(_fullScrim);

		_scrimTop = CreateScrimRect("ScrimTop");
		_scrimBottom = CreateScrimRect("ScrimBottom");
		_scrimLeft = CreateScrimRect("ScrimLeft");
		_scrimRight = CreateScrimRect("ScrimRight");

		// Viền vàng phát sáng bao quanh vùng khoét sáng
		_highlightFrame = new Panel
		{
			Name = "SpotlightFrame",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false
		};
		var frameStyle = new StyleBoxFlat
		{
			BgColor = new Color(1f, 0.92f, 0.45f, 0.08f),
			BorderColor = new Color(1f, 0.88f, 0.30f, 0.98f),
			BorderWidthLeft = 5,
			BorderWidthTop = 5,
			BorderWidthRight = 5,
			BorderWidthBottom = 5,
			CornerRadiusTopLeft = 18,
			CornerRadiusTopRight = 18,
			CornerRadiusBottomRight = 18,
			CornerRadiusBottomLeft = 18,
			ShadowColor = new Color(1f, 0.80f, 0.16f, 0.45f),
			ShadowSize = 14
		};
		_highlightFrame.AddThemeStyleboxOverride("panel", frameStyle);
		_root.AddChild(_highlightFrame);

		// Mũi tên chỉ động (nhấp nhô về phía nút cần chạm)
		_pointerArrow = new Label
		{
			Name = "PointerArrow",
			Text = "▼",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			CustomMinimumSize = new Vector2(56, 56),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false
		};
		if (MobileUiHelper.DisplayFont != null) _pointerArrow.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
		_pointerArrow.AddThemeFontSizeOverride("font_size", 42);
		_pointerArrow.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.32f, 1f));
		_pointerArrow.AddThemeColorOverride("font_outline_color", new Color(0.22f, 0.09f, 0.02f, 0.96f));
		_pointerArrow.AddThemeConstantOverride("outline_size", 7);
		_root.AddChild(_pointerArrow);

		// Khung thoại nhân vật Bà Bảy (dùng asset khung đồng bộ toàn game + cỡ chữ lớn dễ đọc trên điện thoại)
		_dialogCard = new PanelContainer
		{
			Name = "DialogCard",
			CustomMinimumSize = new Vector2(780, 210),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		StyleBox cardStyle = TexDialogFrame != null
			? new StyleBoxTexture
			{
				Texture = TexDialogFrame,
				TextureMarginLeft = 42,
				TextureMarginTop = 42,
				TextureMarginRight = 42,
				TextureMarginBottom = 42,
				ContentMarginLeft = 36,
				ContentMarginRight = 38,
				ContentMarginTop = 30,
				ContentMarginBottom = 30
			}
			: new StyleBoxFlat
			{
				BgColor = new Color(0.08f, 0.20f, 0.24f, 0.98f),
				BorderColor = new Color(0.95f, 0.78f, 0.38f, 0.96f),
				BorderWidthLeft = 4,
				BorderWidthTop = 4,
				BorderWidthRight = 4,
				BorderWidthBottom = 4,
				CornerRadiusTopLeft = 22,
				CornerRadiusTopRight = 22,
				CornerRadiusBottomRight = 22,
				CornerRadiusBottomLeft = 22,
				ContentMarginLeft = 30,
				ContentMarginRight = 32,
				ContentMarginTop = 26,
				ContentMarginBottom = 26,
				ShadowColor = new Color(0f, 0f, 0f, 0.55f),
				ShadowSize = 18
			};
		_dialogCard.AddThemeStyleboxOverride("panel", cardStyle);
		_root.AddChild(_dialogCard);

		var hbox = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		hbox.AddThemeConstantOverride("separation", 24);
		_dialogCard.AddChild(hbox);

		// Khung chân dung Bà Bảy dùng asset viền đồng bộ
		var portraitFrame = new PanelContainer
		{
			CustomMinimumSize = new Vector2(142, 142),
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		StyleBox portraitStyle = TexPortraitFrame != null
			? new StyleBoxTexture
			{
				Texture = TexPortraitFrame,
				TextureMarginLeft = 18,
				TextureMarginTop = 18,
				TextureMarginRight = 18,
				TextureMarginBottom = 18,
				ContentMarginLeft = 10,
				ContentMarginRight = 10,
				ContentMarginTop = 10,
				ContentMarginBottom = 10
			}
			: new StyleBoxFlat
			{
				BgColor = new Color(0.98f, 0.92f, 0.78f, 1f),
				BorderColor = new Color(0.96f, 0.78f, 0.32f, 1f),
				BorderWidthLeft = 4,
				BorderWidthTop = 4,
				BorderWidthRight = 4,
				BorderWidthBottom = 4,
				CornerRadiusTopLeft = 18,
				CornerRadiusTopRight = 18,
				CornerRadiusBottomRight = 18,
				CornerRadiusBottomLeft = 18,
				ContentMarginLeft = 6,
				ContentMarginRight = 6,
				ContentMarginTop = 6,
				ContentMarginBottom = 6
			};
		portraitFrame.AddThemeStyleboxOverride("panel", portraitStyle);
		hbox.AddChild(portraitFrame);

		var portrait = new TextureRect
		{
			Texture = TexMrs7Avatar,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		portraitFrame.AddChild(portrait);

		var textCol = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		textCol.AddThemeConstantOverride("separation", 10);
		hbox.AddChild(textCol);

		// Nhãn tiến độ bước dùng asset pill đồng bộ
		var badgeWrap = new PanelContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		StyleBox badgeStyle = TexBadgePill != null
			? new StyleBoxTexture
			{
				Texture = TexBadgePill,
				TextureMarginLeft = 18,
				TextureMarginTop = 8,
				TextureMarginRight = 18,
				TextureMarginBottom = 8,
				ContentMarginLeft = 18,
				ContentMarginRight = 18,
				ContentMarginTop = 5,
				ContentMarginBottom = 5
			}
			: new StyleBoxFlat
			{
				BgColor = new Color(0.86f, 0.56f, 0.14f, 0.95f),
				CornerRadiusTopLeft = 12,
				CornerRadiusTopRight = 12,
				CornerRadiusBottomRight = 12,
				CornerRadiusBottomLeft = 12,
				ContentMarginLeft = 14,
				ContentMarginRight = 14,
				ContentMarginTop = 5,
				ContentMarginBottom = 5
			};
		badgeWrap.AddThemeStyleboxOverride("panel", badgeStyle);
		textCol.AddChild(badgeWrap);

		_badgeLabel = new Label
		{
			Text = "HƯỚNG DẪN TÂN THỦ",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (MobileUiHelper.DisplayFont != null) _badgeLabel.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
		_badgeLabel.AddThemeFontSizeOverride("font_size", 22);
		_badgeLabel.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		_badgeLabel.AddThemeColorOverride("font_outline_color", new Color(0.16f, 0.08f, 0.02f, 0.92f));
		_badgeLabel.AddThemeConstantOverride("outline_size", 3);
		badgeWrap.AddChild(_badgeLabel);

		_titleLabel = new Label
		{
			Text = "Chào mừng thủ lĩnh mới!",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (MobileUiHelper.DisplayFont != null) _titleLabel.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
		_titleLabel.AddThemeFontSizeOverride("font_size", 34);
		_titleLabel.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.62f, 1f));
		_titleLabel.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.04f, 0.02f, 0.95f));
		_titleLabel.AddThemeConstantOverride("outline_size", 5);
		textCol.AddChild(_titleLabel);

		_bodyLabel = new Label
		{
			Text = "",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (MobileUiHelper.BodyFont != null) _bodyLabel.AddThemeFontOverride("font", MobileUiHelper.BodyFont);
		_bodyLabel.AddThemeFontSizeOverride("font_size", 28);
		_bodyLabel.AddThemeConstantOverride("line_spacing", 4);
		_bodyLabel.AddThemeColorOverride("font_color", new Color(0.97f, 0.99f, 0.98f, 0.99f));
		_bodyLabel.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.08f, 0.10f, 0.82f));
		_bodyLabel.AddThemeConstantOverride("outline_size", 2);
		textCol.AddChild(_bodyLabel);

		_actionsRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.End,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_actionsRow.AddThemeConstantOverride("separation", 18);
		textCol.AddChild(_actionsRow);

		_secondaryBtn = CreateActionButton("Bỏ qua", isPrimary: false);
		_secondaryBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			_onSecondary?.Invoke();
		};
		_actionsRow.AddChild(_secondaryBtn);

		_primaryBtn = CreateActionButton("Tiếp tục", isPrimary: true);
		_primaryBtn.Pressed += () =>
		{
			MobileUiHelper.HapticMedium();
			_onPrimary?.Invoke();
		};
		_actionsRow.AddChild(_primaryBtn);

		// Nút Bỏ qua dùng asset nút đồng bộ ở góc trên phải
		_skipBtn = new Button
		{
			Name = "SkipTutorialBtn",
			Text = "Bỏ qua hướng dẫn",
			CustomMinimumSize = new Vector2(256, 62),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		if (MobileUiHelper.DisplayFont != null) _skipBtn.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
		_skipBtn.AddThemeFontSizeOverride("font_size", 24);
		_skipBtn.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.86f, 1f));
		_skipBtn.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.06f, 0.02f, 0.94f));
		_skipBtn.AddThemeConstantOverride("outline_size", 4);
		StyleBox skipNormal = TexBtnSkip != null
			? new StyleBoxTexture
			{
				Texture = TexBtnSkip,
				TextureMarginLeft = 26,
				TextureMarginTop = 16,
				TextureMarginRight = 26,
				TextureMarginBottom = 16,
				ContentMarginLeft = 24,
				ContentMarginRight = 24,
				ContentMarginTop = 10,
				ContentMarginBottom = 10
			}
			: new StyleBoxFlat
			{
				BgColor = new Color(0.24f, 0.16f, 0.10f, 0.92f),
				BorderColor = new Color(0.95f, 0.78f, 0.42f, 0.92f),
				BorderWidthLeft = 2,
				BorderWidthTop = 2,
				BorderWidthRight = 2,
				BorderWidthBottom = 2,
				CornerRadiusTopLeft = 16,
				CornerRadiusTopRight = 16,
				CornerRadiusBottomRight = 16,
				CornerRadiusBottomLeft = 16,
				ContentMarginLeft = 22,
				ContentMarginRight = 22,
				ContentMarginTop = 10,
				ContentMarginBottom = 10
			};
		StyleBox skipPressed = (StyleBox)skipNormal.Duplicate();
		if (skipPressed is StyleBoxTexture sbtSkip) sbtSkip.ModulateColor = new Color(0.86f, 0.82f, 0.78f, 1f);
		else if (skipPressed is StyleBoxFlat sbfSkip) sbfSkip.BgColor = new Color(0.32f, 0.22f, 0.14f, 0.98f);
		_skipBtn.AddThemeStyleboxOverride("normal", skipNormal);
		_skipBtn.AddThemeStyleboxOverride("hover", skipNormal);
		_skipBtn.AddThemeStyleboxOverride("pressed", skipPressed);
		_skipBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_skipBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			_onSkip?.Invoke();
		};
		_root.AddChild(_skipBtn);

		UIButtonHelper.AttachBounceEffect(_primaryBtn, 0.95f);
		UIButtonHelper.AttachBounceEffect(_secondaryBtn, 0.95f);
		UIButtonHelper.AttachBounceEffect(_skipBtn, 0.95f);
	}

	private ColorRect CreateScrimRect(string name)
	{
		var rect = new ColorRect
		{
			Name = name,
			Color = ScrimColor,
			MouseFilter = Control.MouseFilterEnum.Stop,
			Visible = false
		};
		_root.AddChild(rect);
		return rect;
	}

	private static Button CreateActionButton(string text, bool isPrimary)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(isPrimary ? 250 : 176, 66),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		if (MobileUiHelper.DisplayFont != null) btn.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
		btn.AddThemeFontSizeOverride("font_size", 27);
		btn.AddThemeColorOverride("font_color", isPrimary ? new Color(1f, 0.99f, 0.92f, 1f) : new Color(0.94f, 0.97f, 0.96f, 1f));
		btn.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.02f, 0.94f));
		btn.AddThemeConstantOverride("outline_size", 4);

		Texture2D tex = isPrimary ? TexBtnPrimary : TexBtnSecondary;
		StyleBox normal = tex != null
			? new StyleBoxTexture
			{
				Texture = tex,
				TextureMarginLeft = 32,
				TextureMarginTop = 18,
				TextureMarginRight = 32,
				TextureMarginBottom = 18,
				ContentMarginLeft = 28,
				ContentMarginRight = 28,
				ContentMarginTop = 12,
				ContentMarginBottom = 12
			}
			: new StyleBoxFlat
			{
				BgColor = isPrimary ? new Color(0.18f, 0.62f, 0.34f, 1f) : new Color(0.12f, 0.36f, 0.42f, 0.94f),
				BorderColor = isPrimary ? new Color(0.76f, 0.98f, 0.62f, 1f) : new Color(0.68f, 0.86f, 0.88f, 0.84f),
				BorderWidthLeft = 3,
				BorderWidthTop = 3,
				BorderWidthRight = 3,
				BorderWidthBottom = 3,
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomRight = 14,
				CornerRadiusBottomLeft = 14,
				ContentMarginLeft = 24,
				ContentMarginRight = 24,
				ContentMarginTop = 10,
				ContentMarginBottom = 10
			};
		StyleBox pressed = (StyleBox)normal.Duplicate();
		if (pressed is StyleBoxTexture sbt) sbt.ModulateColor = new Color(0.86f, 0.84f, 0.80f, 1f);
		else if (pressed is StyleBoxFlat sbf) sbf.BgColor = isPrimary ? new Color(0.13f, 0.48f, 0.26f, 1f) : new Color(0.08f, 0.26f, 0.32f, 0.98f);
		btn.AddThemeStyleboxOverride("normal", normal);
		btn.AddThemeStyleboxOverride("hover", normal);
		btn.AddThemeStyleboxOverride("pressed", pressed);
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		return btn;
	}

	public void ShowStep(
		string badge,
		string title,
		string body,
		DisplayMode mode,
		Control targetControl = null,
		float holePadding = 10f,
		string primaryText = null,
		Action onPrimary = null,
		string secondaryText = null,
		Action onSecondary = null,
		Action onSkip = null,
		bool showSkipButton = true,
		Rect2? manualHoleRect = null)
	{
		_mode = mode;
		_targetControl = targetControl;
		_holePadding = holePadding;
		_useManualHole = manualHoleRect.HasValue;
		_manualHoleRect = manualHoleRect ?? new Rect2();
		_onPrimary = onPrimary;
		_onSecondary = onSecondary;
		_onSkip = onSkip;

		if (_badgeLabel != null) _badgeLabel.Text = string.IsNullOrWhiteSpace(badge) ? "HƯỚNG DẪN TÂN THỦ" : badge;
		if (_titleLabel != null) _titleLabel.Text = title ?? string.Empty;
		if (_bodyLabel != null) _bodyLabel.Text = body ?? string.Empty;

		bool hasPrimary = !string.IsNullOrWhiteSpace(primaryText);
		bool hasSecondary = !string.IsNullOrWhiteSpace(secondaryText);
		if (_primaryBtn != null)
		{
			_primaryBtn.Visible = hasPrimary;
			if (hasPrimary) _primaryBtn.Text = primaryText;
		}
		if (_secondaryBtn != null)
		{
			_secondaryBtn.Visible = hasSecondary;
			if (hasSecondary) _secondaryBtn.Text = secondaryText;
		}
		if (_actionsRow != null) _actionsRow.Visible = hasPrimary || hasSecondary;
		if (_skipBtn != null) _skipBtn.Visible = showSkipButton && onSkip != null;

		_isShowing = true;
		Visible = true;
		_pulseTime = 0f;

		UpdateSpotlightGeometry();
		PlayDialogEntrance();
	}

	public void HideOverlay()
	{
		_isShowing = false;
		_targetControl = null;
		_useManualHole = false;
		_entryTween?.Kill();
		Visible = false;
	}

	private void PlayDialogEntrance()
	{
		if (_dialogCard == null) return;
		_entryTween?.Kill();
		_dialogCard.Modulate = new Color(1f, 1f, 1f, 0f);
		_dialogCard.Scale = new Vector2(0.93f, 0.93f);
		_dialogCard.PivotOffset = _dialogCard.Size * 0.5f;
		_entryTween = CreateTween().SetParallel(true);
		_entryTween.TweenProperty(_dialogCard, "modulate:a", 1f, 0.18f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_entryTween.TweenProperty(_dialogCard, "scale", Vector2.One, 0.22f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	private void UpdateSpotlightGeometry()
	{
		Vector2 vpSize = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1920f, 1080f);
		if (vpSize.X <= 1f || vpSize.Y <= 1f) return;

		// Đặt nút Bỏ qua gọn ở góc trên phải (tránh vùng tai thỏ)
		if (_skipBtn != null && _skipBtn.Visible)
		{
			Vector4 safe = MobileUiHelper.GetSafeAreaMargins(_root);
			float rightPad = Mathf.Max(26f, safe.Z + 14f);
			float topPad = Mathf.Max(20f, safe.Y + 10f);
			Vector2 skipSize = _skipBtn.GetCombinedMinimumSize();
			_skipBtn.Position = new Vector2(vpSize.X - skipSize.X - rightPad, topPad);
			_skipBtn.Size = skipSize;
		}

		bool hasValidHole = TryResolveHoleRect(vpSize, out Rect2 hole);

		if (_mode == DisplayMode.FullPassThrough)
		{
			_fullScrim.Visible = false;
			_scrimTop.Visible = false;
			_scrimBottom.Visible = false;
			_scrimLeft.Visible = false;
			_scrimRight.Visible = false;
		}
		else if (_mode == DisplayMode.HoleAction && hasValidHole)
		{
			_fullScrim.Visible = false;
			_scrimTop.Visible = true;
			_scrimBottom.Visible = true;
			_scrimLeft.Visible = true;
			_scrimRight.Visible = true;

			float x0 = Mathf.Clamp(hole.Position.X, 0f, vpSize.X);
			float y0 = Mathf.Clamp(hole.Position.Y, 0f, vpSize.Y);
			float x1 = Mathf.Clamp(hole.End.X, x0, vpSize.X);
			float y1 = Mathf.Clamp(hole.End.Y, y0, vpSize.Y);

			_scrimTop.Position = Vector2.Zero;
			_scrimTop.Size = new Vector2(vpSize.X, y0);

			_scrimBottom.Position = new Vector2(0f, y1);
			_scrimBottom.Size = new Vector2(vpSize.X, Mathf.Max(0f, vpSize.Y - y1));

			_scrimLeft.Position = new Vector2(0f, y0);
			_scrimLeft.Size = new Vector2(x0, Mathf.Max(0f, y1 - y0));

			_scrimRight.Position = new Vector2(x1, y0);
			_scrimRight.Size = new Vector2(Mathf.Max(0f, vpSize.X - x1), Mathf.Max(0f, y1 - y0));
		}
		else
		{
			_fullScrim.Visible = true;
			_scrimTop.Visible = false;
			_scrimBottom.Visible = false;
			_scrimLeft.Visible = false;
			_scrimRight.Visible = false;
		}

		if (hasValidHole && (_mode == DisplayMode.HoleAction || _mode == DisplayMode.FullPassThrough || _mode == DisplayMode.CardOnly))
		{
			_highlightFrame.Visible = true;
			_highlightFrame.Position = hole.Position;
			_highlightFrame.Size = hole.Size;

			_pointerArrow.Visible = true;
			bool placeArrowAbove = hole.Position.Y > 82f;
			_pointerArrow.Text = placeArrowAbove ? "▼" : "▲";
			float bounce = Mathf.Sin(_pulseTime * 6.5f) * 8f;
			float arrowX = Mathf.Clamp(hole.GetCenter().X - 28f, 16f, vpSize.X - 72f);
			float arrowY = placeArrowAbove
				? (hole.Position.Y - 62f + bounce)
				: (hole.End.Y + 8f - bounce);
			_pointerArrow.Position = new Vector2(arrowX, arrowY);
		}
		else
		{
			_highlightFrame.Visible = false;
			_pointerArrow.Visible = false;
		}

		PositionDialogCard(vpSize, hasValidHole, hole);
	}

	private bool TryResolveHoleRect(Vector2 vpSize, out Rect2 hole)
	{
		if (_useManualHole && _manualHoleRect.Size.X > 4f && _manualHoleRect.Size.Y > 4f)
		{
			hole = _manualHoleRect.Grow(_holePadding);
			return true;
		}
		if (_targetControl != null && IsInstanceValid(_targetControl) && _targetControl.IsVisibleInTree())
		{
			Rect2 gr = _targetControl.GetGlobalRect();
			if (gr.Size.X > 4f && gr.Size.Y > 4f)
			{
				hole = gr.Grow(_holePadding);
				hole.Position = new Vector2(
					Mathf.Clamp(hole.Position.X, 4f, vpSize.X - 8f),
					Mathf.Clamp(hole.Position.Y, 4f, vpSize.Y - 8f));
				return true;
			}
		}
		hole = new Rect2();
		return false;
	}

	private static float SafeClamp(float value, float min, float max)
	{
		if (min > max) return min;
		return Mathf.Clamp(value, min, max);
	}

	private void PositionDialogCard(Vector2 vpSize, bool hasHole, Rect2 hole)
	{
		if (_dialogCard == null) return;
		Vector4 safe = MobileUiHelper.GetSafeAreaMargins(_root);
		float safeLeft = Mathf.Max(32f, safe.X + 18f);
		float safeRight = Mathf.Max(32f, safe.Z + 18f);
		float maxCardW = Mathf.Max(360f, vpSize.X - safeLeft - safeRight);
		float cardW = SafeClamp(vpSize.X * 0.56f, Mathf.Min(760f, maxCardW), Mathf.Min(980f, maxCardW));
		_dialogCard.CustomMinimumSize = new Vector2(cardW, 210f);
		// Khóa đúng chiều rộng cardW để Label autowrap tính đúng chiều cao thay vì bung 1 dòng dài
		_dialogCard.Size = new Vector2(cardW, _dialogCard.Size.Y);
		float measuredH = _dialogCard.GetCombinedMinimumSize().Y;
		float cardH = SafeClamp(measuredH, 216f, Mathf.Max(260f, vpSize.Y * 0.56f));
		Vector2 cardSize = new(cardW, cardH);
		_dialogCard.Size = cardSize;

		if (!hasHole)
		{
			_dialogCard.Position = (vpSize - cardSize) * 0.5f;
			return;
		}

		// Tự chọn vị trí đối xứng tránh che vùng khoét sáng và nút Bỏ qua
		float holeCenterY = hole.GetCenter().Y;
		float holeCenterX = hole.GetCenter().X;
		float targetX = (vpSize.X - cardSize.X) * 0.5f;
		float targetY;

		if (holeCenterY > vpSize.Y * 0.52f)
		{
			// Mục tiêu ở nửa dưới -> đặt hộp thoại ở khoảng giữa-trên (tránh chạm nút Bỏ qua)
			targetY = SafeClamp(hole.Position.Y - cardSize.Y - 76f, 88f, Mathf.Max(88f, vpSize.Y * 0.44f));
		}
		else if (holeCenterY < vpSize.Y * 0.36f)
		{
			// Mục tiêu ở nửa trên -> đặt hộp thoại ở nửa dưới
			targetY = SafeClamp(hole.End.Y + 72f, vpSize.Y * 0.40f, Mathf.Max(88f, vpSize.Y - cardSize.Y - 40f));
		}
		else
		{
			// Mục tiêu ở giữa màn hình -> đẩy sang bên đối diện theo chiều ngang
			float maxRightX = Mathf.Max(safeLeft, vpSize.X - cardSize.X - safeRight);
			targetX = holeCenterX < vpSize.X * 0.5f
				? SafeClamp(hole.End.X + 40f, safeLeft, maxRightX)
				: SafeClamp(hole.Position.X - cardSize.X - 40f, safeLeft, maxRightX);
			targetY = SafeClamp((vpSize.Y - cardSize.Y) * 0.5f, 88f, Mathf.Max(88f, vpSize.Y - cardSize.Y - 36f));
		}

		// Đảm bảo không tràn mép màn hình hay dính vùng camera đục lỗ
		targetX = SafeClamp(targetX, safeLeft, Mathf.Max(safeLeft, vpSize.X - cardSize.X - safeRight));
		targetY = SafeClamp(targetY, 84f, Mathf.Max(84f, vpSize.Y - cardSize.Y - 28f));

		// Kiểm tra thêm tránh chồng lấn lên hole (nếu vẫn chạm thì đẩy sang lề đối diện)
		Rect2 candidate = new(targetX, targetY, cardSize.X, cardSize.Y);
		if (candidate.Intersects(hole.Grow(12f)))
		{
			float altY = holeCenterY > vpSize.Y * 0.5f ? 92f : (vpSize.Y - cardSize.Y - 32f);
			targetY = SafeClamp(altY, 84f, Mathf.Max(84f, vpSize.Y - cardSize.Y - 28f));
		}

		_dialogCard.Position = new Vector2(targetX, targetY);
	}

	private void AnimateHighlightVisuals()
	{
		if (_highlightFrame != null && _highlightFrame.Visible)
		{
			float pulse = 0.72f + 0.28f * Mathf.Sin(_pulseTime * 5.2f);
			_highlightFrame.Modulate = new Color(1f, 1f, 1f, pulse);
		}
	}
}
