using System;
using System.Collections.Generic;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Màn xuất hiện vinh danh 3 pha khi người chơi mở khóa nhân vật mới (từ Trang Nhân vật hoặc Cửa hàng):
/// Pha 1: Ổ khóa vàng lớn rung lắc, bùng sáng rồi vỡ thành 12 tia sáng.
/// Pha 2: Quầng sáng Trống Đồng mang sắc riêng của nhân vật bung tỏa, nhân vật đáp xuống bục đầy khí thế.
/// Pha 3: Dải ruy-băng "NHÂN VẬT MỚI!", tên + vai trò và 2 nút Trang bị ngay / Đóng (chạm để bỏ qua hoạt ảnh).
/// </summary>
public partial class CharacterUnlockShowcase : CanvasLayer
{
	private static Font DisplayFont => MobileUiHelper.DisplayFont;
	private static Font BodyFont => MobileUiHelper.BodyFont;

	private static readonly Texture2D TexPedestal = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/panels/pedestal_trong_dong.png");
	private static readonly Texture2D TexLock = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/icons/icon_slot_lock.png");
	private static readonly Texture2D TexTitleBanner = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/banner_modal_title.png");
	private static readonly Texture2D TexNameplate = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/tabs_banners/banner_nameplate.png");
	private static readonly Texture2D TexRoleBadge = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/tabs_banners/badge_role_bg.png");
	private static readonly Texture2D TexBtnGreen = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexBtnTeal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");

	private CharacterProfile _character;
	private Action _onEquipNow;
	private Tween _seqTween;
	private bool _revealed;

	private Control _root;
	private ColorRect _backdrop;
	private ColorRect _flashOverlay;
	private TextureRect _lockIcon;
	private TextureRect _radialBurst;
	private TextureRect _pedestal;
	private AnimatedSprite2D _heroSprite;
	private TextureRect _topBanner;
	private Control _infoBlock;
	private HBoxContainer _actionsRow;
	private Label _skipHint;
	private readonly List<Control> _sparks = new();

	public static void Show(Node contextNode, CharacterProfile character, Action onEquipNow = null)
	{
		if (contextNode == null || !contextNode.IsInsideTree() || character == null) return;
		var treeRoot = contextNode.GetTree()?.Root;
		if (treeRoot == null) return;

		treeRoot.GetNodeOrNull("CharacterUnlockShowcaseLayer")?.QueueFree();

		var showcase = new CharacterUnlockShowcase
		{
			Name = "CharacterUnlockShowcaseLayer",
			Layer = 122,
			_character = character,
			_onEquipNow = onEquipNow
		};
		treeRoot.AddChild(showcase);
	}

	public static (Color Core, Color Outer, Color Particle) GetThemePalette(int charId) => charId switch
	{
		1 => (new Color(0.36f, 0.92f, 1.0f, 1f), new Color(0.10f, 0.66f, 0.78f, 1f), new Color(0.70f, 0.97f, 1.0f, 1f)), // Chú Tư - Sóng nước
		2 => (new Color(1.0f, 0.64f, 0.80f, 1f), new Color(1.0f, 0.88f, 0.48f, 1f), new Color(1.0f, 0.80f, 0.90f, 1f)), // Bé Ba - Mùa hoa
		3 => (new Color(1.0f, 0.72f, 0.24f, 1f), new Color(1.0f, 0.94f, 0.46f, 1f), new Color(1.0f, 0.86f, 0.40f, 1f)), // Cậu Năm - Tia chớp
		4 => (new Color(0.30f, 0.92f, 0.56f, 1f), new Color(0.48f, 0.34f, 0.88f, 1f), new Color(0.56f, 1.0f, 0.72f, 1f)), // Tý Chuột - Bóng đêm
		5 => (new Color(0.56f, 0.94f, 1.0f, 1f), new Color(0.84f, 0.98f, 1.0f, 1f), new Color(0.88f, 0.98f, 1.0f, 1f)), // Ông Chín - Sương băng
		_ => (new Color(1.0f, 0.88f, 0.44f, 1f), new Color(0.28f, 0.92f, 0.78f, 1f), new Color(1.0f, 0.95f, 0.66f, 1f))  // Bà Bảy - Trống Đồng
	};

	public override void _Ready()
	{
		if (_character == null)
		{
			QueueFree();
			return;
		}

		Vector2 vp = GetViewport().GetVisibleRect().Size;
		if (vp.X < 100f) vp = new Vector2(1920f, 1080f);
		float cx = vp.X * 0.5f;
		float cy = vp.Y * 0.5f;

		AudioManager.Instance?.PlaySfx("unlock", -7f, 0f);
		var (coreCol, outerCol, sparkCol) = GetThemePalette(_character.Id);
		var addMat = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

		_root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
		AddChild(_root);
		_root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_root.GuiInput += OnBackdropInput;

		_backdrop = new ColorRect
		{
			Color = new Color(0.01f, 0.04f, 0.07f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.AddChild(_backdrop);
		_backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

		// Quầng sáng tròn tỏa sau lưng nhân vật (Alpha -> 0 ở rìa tròn, không bao giờ lộ viền hộp)
		var burstGrad = new Gradient();
		burstGrad.Offsets = new[] { 0.0f, 0.38f, 0.76f, 1.0f };
		burstGrad.Colors = new[]
		{
			new Color(coreCol.R, coreCol.G, coreCol.B, 0.88f),
			new Color(outerCol.R, outerCol.G, outerCol.B, 0.44f),
			new Color(outerCol.R, outerCol.G, outerCol.B, 0.10f),
			new Color(outerCol.R, outerCol.G, outerCol.B, 0.0f)
		};
		var burstTex = new GradientTexture2D
		{
			Gradient = burstGrad,
			Fill = GradientTexture2D.FillEnum.Radial,
			FillFrom = new Vector2(0.5f, 0.5f),
			FillTo = new Vector2(0.5f, 0.0f),
			Width = 256,
			Height = 256
		};
		_radialBurst = new TextureRect
		{
			Texture = burstTex,
			Material = addMat,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			Position = new Vector2(cx - 420f, cy - 420f),
			Size = new Vector2(840f, 840f),
			PivotOffset = new Vector2(420f, 420f),
			Scale = new Vector2(0.12f, 0.12f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.AddChild(_radialBurst);

		// Bục Trống Đồng dưới chân nhân vật
		_pedestal = new TextureRect
		{
			Texture = TexPedestal,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = new Vector2(cx - 220f, cy + 126f),
			Size = new Vector2(440f, 160f),
			PivotOffset = new Vector2(220f, 80f),
			Scale = new Vector2(0.7f, 0.7f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.AddChild(_pedestal);

		// Sprite nhân vật chính
		_heroSprite = new AnimatedSprite2D
		{
			Position = new Vector2(cx, cy - 84f),
			Modulate = new Color(1f, 1f, 1f, 0f)
		};
		_root.AddChild(_heroSprite);
		Vector2 stageBaseScale = new Vector2(0.62f, 0.62f);
		CharacterVisualCatalog.ApplyToStageSprite(_heroSprite, _character.Id, stageBaseScale);
		Vector2 finalHeroScale = _heroSprite.Scale;
		_heroSprite.Scale = finalHeroScale * 0.62f;

		// 12 tia sáng vỡ bung từ ổ khóa
		var sparkGrad = new Gradient();
		sparkGrad.Offsets = new[] { 0.0f, 0.5f, 1.0f };
		sparkGrad.Colors = new[] { Colors.White, sparkCol, new Color(sparkCol.R, sparkCol.G, sparkCol.B, 0f) };
		var sparkTex = new GradientTexture2D
		{
			Gradient = sparkGrad,
			Fill = GradientTexture2D.FillEnum.Radial,
			FillFrom = new Vector2(0.5f, 0.5f),
			FillTo = new Vector2(0.5f, 0.0f),
			Width = 32,
			Height = 32
		};
		for (int i = 0; i < 12; i++)
		{
			var sp = new TextureRect
			{
				Texture = sparkTex,
				Material = addMat,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				Position = new Vector2(cx - 14f, cy - 14f),
				Size = new Vector2(28f, 28f),
				Modulate = new Color(1f, 1f, 1f, 0f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			_root.AddChild(sp);
			_sparks.Add(sp);
		}

		// Ổ khóa lớn Pha 1
		_lockIcon = new TextureRect
		{
			Texture = TexLock,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = new Vector2(cx - 72f, cy - 94f),
			Size = new Vector2(144f, 188f),
			PivotOffset = new Vector2(72f, 94f),
			Scale = new Vector2(0.6f, 0.6f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.AddChild(_lockIcon);

		// Ruy-băng "NHÂN VẬT MỚI!" phía trên
		_topBanner = new TextureRect
		{
			Texture = TexTitleBanner,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = new Vector2(cx - 320f, 36f),
			Size = new Vector2(640f, 114f),
			PivotOffset = new Vector2(320f, 57f),
			Scale = new Vector2(0.8f, 0.8f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.AddChild(_topBanner);

		var bannerLbl = new Label
		{
			Text = "NHÂN VẬT MỚI!",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_topBanner.AddChild(bannerLbl);
		bannerLbl.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		bannerLbl.AddThemeFontOverride("font", DisplayFont);
		bannerLbl.AddThemeFontSizeOverride("font_size", 46);
		bannerLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.88f, 1f));
		bannerLbl.AddThemeColorOverride("font_outline_color", new Color(0.30f, 0.12f, 0.02f, 0.96f));
		bannerLbl.AddThemeConstantOverride("outline_size", 6);

		// Khối tên nhân vật + vai trò phía dưới bục
		var infoVBox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			Position = new Vector2(cx - 300f, cy + 270f),
			Size = new Vector2(600f, 130f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		infoVBox.AddThemeConstantOverride("separation", 10);
		_infoBlock = infoVBox;
		_root.AddChild(infoVBox);

		var nameWrap = new PanelContainer
		{
			CustomMinimumSize = new Vector2(440f, 74f),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		nameWrap.AddThemeStyleboxOverride("panel", new StyleBoxTexture
		{
			Texture = TexNameplate,
			TextureMarginLeft = 54,
			TextureMarginTop = 16,
			TextureMarginRight = 54,
			TextureMarginBottom = 16,
			ContentMarginLeft = 48,
			ContentMarginTop = 12,
			ContentMarginRight = 48,
			ContentMarginBottom = 8
		});
		infoVBox.AddChild(nameWrap);

		var heroNameLbl = new Label
		{
			Text = _character.Name,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		heroNameLbl.AddThemeFontOverride("font", DisplayFont);
		heroNameLbl.AddThemeFontSizeOverride("font_size", 38);
		heroNameLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.88f, 1f));
		heroNameLbl.AddThemeColorOverride("font_outline_color", new Color(0.26f, 0.10f, 0.02f, 0.95f));
		heroNameLbl.AddThemeConstantOverride("outline_size", 5);
		nameWrap.AddChild(heroNameLbl);

		var roleWrap = new PanelContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		roleWrap.AddThemeStyleboxOverride("panel", new StyleBoxTexture
		{
			Texture = TexRoleBadge,
			TextureMarginLeft = 24,
			TextureMarginTop = 10,
			TextureMarginRight = 24,
			TextureMarginBottom = 10,
			ContentMarginLeft = 26,
			ContentMarginTop = 6,
			ContentMarginRight = 26,
			ContentMarginBottom = 6
		});
		infoVBox.AddChild(roleWrap);

		var roleLbl = new Label
		{
			Text = _character.Role,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		roleLbl.AddThemeFontOverride("font", DisplayFont);
		roleLbl.AddThemeFontSizeOverride("font_size", 24);
		roleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.68f, 1f));
		roleWrap.AddChild(roleLbl);

		// Hàng nút Trang bị ngay / Đóng
		_actionsRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			Position = new Vector2(cx - 280f, vp.Y - 122f),
			Size = new Vector2(560f, 80f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			Visible = false
		};
		_actionsRow.AddThemeConstantOverride("separation", 24);
		_root.AddChild(_actionsRow);

		var closeBtn = MakeActionBtn("Đóng", TexBtnTeal, 206f, 74f);
		closeBtn.Pressed += Dismiss;
		_actionsRow.AddChild(closeBtn);

		var equipBtn = MakeActionBtn("Trang bị ngay", TexBtnGreen, 268f, 74f);
		equipBtn.Pressed += () =>
		{
			MobileUiHelper.HapticMedium();
			_onEquipNow?.Invoke();
			Dismiss();
		};
		_actionsRow.AddChild(equipBtn);

		_skipHint = new Label
		{
			Text = "Chạm để bỏ qua",
			HorizontalAlignment = HorizontalAlignment.Center,
			Position = new Vector2(cx - 160f, vp.Y - 64f),
			Size = new Vector2(320f, 36f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_skipHint.AddThemeFontOverride("font", BodyFont);
		_skipHint.AddThemeFontSizeOverride("font_size", 22);
		_skipHint.AddThemeColorOverride("font_color", new Color(0.86f, 0.94f, 0.92f, 0.70f));
		_root.AddChild(_skipHint);

		// Màn chớp sáng chuyển pha
		_flashOverlay = new ColorRect
		{
			Color = new Color(1f, 0.97f, 0.86f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.AddChild(_flashOverlay);
		_flashOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

		UIButtonHelper.AttachToAllButtons(_root);
		PlayRevealSequence(cx, cy, finalHeroScale);
	}

	private void PlayRevealSequence(float cx, float cy, Vector2 finalHeroScale)
	{
		MobileUiHelper.HapticHeavy();
		_seqTween?.Kill();
		_seqTween = CreateTween();

		// Pha 1: Tối sân khấu + Ổ khóa rung mạnh & tích tụ sáng
		_seqTween.TweenProperty(_backdrop, "color:a", 0.86f, 0.20f);
		_seqTween.Parallel().TweenProperty(_lockIcon, "modulate:a", 1f, 0.18f);
		_seqTween.Parallel().TweenProperty(_lockIcon, "scale", Vector2.One, 0.20f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

		_seqTween.TweenProperty(_lockIcon, "rotation", -0.16f, 0.05f);
		_seqTween.TweenProperty(_lockIcon, "rotation", 0.18f, 0.06f);
		_seqTween.TweenProperty(_lockIcon, "rotation", -0.14f, 0.05f);
		_seqTween.TweenProperty(_lockIcon, "rotation", 0.0f, 0.04f);

		// Pha 2: Ổ khóa vỡ bung + chớp sáng + 12 tia lửa + nhân vật đáp xuống bục
		_seqTween.TweenCallback(Callable.From(() =>
		{
			MobileUiHelper.HapticHeavy();
			BurstSparks(cx, cy);
		}));
		_seqTween.TweenProperty(_lockIcon, "scale", new Vector2(1.8f, 1.8f), 0.16f);
		_seqTween.Parallel().TweenProperty(_lockIcon, "modulate:a", 0f, 0.16f);
		_seqTween.Parallel().TweenProperty(_flashOverlay, "color:a", 0.72f, 0.10f);
		_seqTween.Parallel().TweenProperty(_radialBurst, "modulate:a", 0.92f, 0.24f);
		_seqTween.Parallel().TweenProperty(_radialBurst, "scale", Vector2.One, 0.36f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

		_seqTween.TweenProperty(_flashOverlay, "color:a", 0f, 0.30f);
		_seqTween.Parallel().TweenProperty(_pedestal, "modulate:a", 1f, 0.22f);
		_seqTween.Parallel().TweenProperty(_pedestal, "scale", Vector2.One, 0.28f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		_seqTween.Parallel().TweenProperty(_heroSprite, "modulate:a", 1f, 0.22f);
		_seqTween.Parallel().TweenProperty(_heroSprite, "scale", finalHeroScale * 1.07f, 0.26f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

		_seqTween.TweenProperty(_heroSprite, "scale", finalHeroScale, 0.14f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

		// Pha 3: Ruy-băng vinh danh, tên & 2 nút hành động
		_seqTween.TweenCallback(Callable.From(() => ShowFinalControls(finalHeroScale)));
	}

	private void BurstSparks(float cx, float cy)
	{
		for (int i = 0; i < _sparks.Count; i++)
		{
			var sp = _sparks[i];
			if (!IsInstanceValid(sp)) continue;
			float angle = (Mathf.Tau / _sparks.Count) * i + 0.18f;
			float dist = 240f + (i % 3) * 75f;
			Vector2 target = new Vector2(cx - 14f + Mathf.Cos(angle) * dist, cy - 14f + Mathf.Sin(angle) * dist);
			sp.Modulate = Colors.White;
			var stw = sp.CreateTween().SetParallel(true);
			stw.TweenProperty(sp, "position", target, 0.55f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			stw.TweenProperty(sp, "modulate:a", 0f, 0.55f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		}
	}

	private void ShowFinalControls(Vector2 finalHeroScale)
	{
		if (_revealed) return;
		_revealed = true;
		_seqTween?.Kill();

		_backdrop.Color = new Color(0.01f, 0.04f, 0.07f, 0.86f);
		_lockIcon.Modulate = new Color(1f, 1f, 1f, 0f);
		_flashOverlay.Color = new Color(1f, 0.97f, 0.86f, 0f);
		_radialBurst.Modulate = new Color(1f, 1f, 1f, 0.85f);
		_radialBurst.Scale = Vector2.One;
		_pedestal.Modulate = Colors.White;
		_pedestal.Scale = Vector2.One;
		_heroSprite.Modulate = Colors.White;
		_heroSprite.Scale = finalHeroScale;
		_skipHint.Visible = false;

		_actionsRow.Visible = true;
		var tw = CreateTween().SetParallel(true);
		tw.TweenProperty(_topBanner, "modulate:a", 1f, 0.22f);
		tw.TweenProperty(_topBanner, "scale", Vector2.One, 0.26f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(_infoBlock, "modulate:a", 1f, 0.24f);
		tw.TweenProperty(_actionsRow, "modulate:a", 1f, 0.26f);

		// Nhịp thở ánh sáng nền dịu nhẹ sau khi xuất hiện xong
		var pulse = CreateTween().SetLoops();
		pulse.TweenProperty(_radialBurst, "modulate:a", 0.60f, 1.6f).SetTrans(Tween.TransitionType.Sine);
		pulse.TweenProperty(_radialBurst, "modulate:a", 0.90f, 1.6f).SetTrans(Tween.TransitionType.Sine);
	}

	private void OnBackdropInput(InputEvent @event)
	{
		bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
			|| (@event is InputEventScreenTouch st && st.Pressed);
		if (!tap) return;

		if (!_revealed)
		{
			Vector2 stageBaseScale = new Vector2(0.62f, 0.62f);
			var spec = CharacterVisualCatalog.GetSpec(_character.Id);
			Vector2 finalScale = !string.IsNullOrEmpty(spec.StageIdleTexturePath)
				? stageBaseScale * spec.StageIdleScaleRatioVsMrs7
				: stageBaseScale * spec.ScaleRatioVsMrs7;
			ShowFinalControls(finalScale);
		}
	}

	private void Dismiss()
	{
		_seqTween?.Kill();
		var tw = CreateTween();
		tw.TweenProperty(_root, "modulate:a", 0f, 0.16f);
		tw.TweenCallback(Callable.From(QueueFree));
	}

	private static Button MakeActionBtn(string text, Texture2D tex, float minW, float minH)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(minW, minH),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		btn.AddThemeFontOverride("font", DisplayFont);
		btn.AddThemeFontSizeOverride("font_size", 30);
		btn.AddThemeColorOverride("font_color", Colors.White);
		btn.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.16f, 0.10f, 0.92f));
		btn.AddThemeConstantOverride("outline_size", 4);
		var style = new StyleBoxTexture
		{
			Texture = tex,
			TextureMarginLeft = 36,
			TextureMarginTop = 18,
			TextureMarginRight = 36,
			TextureMarginBottom = 18,
			ContentMarginLeft = 24,
			ContentMarginTop = 12,
			ContentMarginRight = 24,
			ContentMarginBottom = 12
		};
		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", style);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("focus", style);
		return btn;
	}
}
