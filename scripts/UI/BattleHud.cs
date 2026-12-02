using System;
using System.Collections.Generic;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public sealed class BattleUpgradeView
{
	public string Id { get; init; }
	public string Title { get; init; }
	public string EffectText { get; init; }
	public string IconPath { get; init; }
	public int Level { get; init; }
	public int MaxLevel { get; init; }
	public int GoldCost { get; init; }
	public bool IsActiveSkill { get; init; }
	public float CooldownRemaining { get; init; }
	public bool CanAfford { get; init; }
	public bool IsMaxed => !IsActiveSkill && Level >= MaxLevel;
}

public sealed class BattleItemView
{
	public int SlotIndex { get; init; }
	public string ItemId { get; init; }
	public string ShortName { get; init; }
	public string IconPath { get; init; }
	public Color IconTint { get; init; } = Colors.White;
	public int InventoryQty { get; init; }
	public int UsesLeft { get; init; }
	public int MaxUses { get; init; }
	public float ActiveRemaining { get; init; }
	public float CooldownRemaining { get; init; }
	public bool Enabled { get; init; }
}

public sealed class BattleBuffView
{
	public string Label { get; init; }
	public float RemainingSeconds { get; init; }
	public Color Accent { get; init; } = new(1f, 0.86f, 0.36f, 1f);
}

/// <summary>
/// Toàn bộ giao diện trong trận đấu (HUD mobile — không dùng hiệu ứng hover):
/// - Góc trên trái: Thanh Tiền Lẻ trong trận (hud_counter_bar + icon_cash_tien_le) đón tờ tiền bay về.
/// - Cạnh trên giữa: Thanh HP Chợ Ta (khung tre) | Bảng đồng hồ gỗ bát giác & Cờ Giữa | Thanh HP Chợ Địch.
/// - Góc trên phải: Nút Cài đặt thuần icon + Minimap tương tác lồng khung tre xanh.
/// - Góc dưới trái: 2 ô Củ cải Đỏ & Trắng (khung tre kem) kèm thanh tiến độ + đếm ngược.
/// - Cạnh dưới giữa: 5 ô triển khai Nhân vật bằng khung tre vàng / đá khóa (tích hợp dải cuộn giá sẵn).
/// - Góc dưới phải: Nút Nâng cấp riêng biệt (không gộp tiền) + 3 huy chương Vật phẩm thoáng nhẹ.
/// </summary>
public partial class BattleHud : CanvasLayer
{
	public event Action<int> CharacterSlotPressed;
	public event Action<int> ItemSlotPressed;
	public event Action<string> UpgradePressed;
	public event Action<Vector2> MinimapWorldRequested;
	public event Action<bool> PauseToggled;
	public event Action RestartRequested;
	public event Action ExitToLobbyRequested;

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");
	private static readonly Shader BillFlutterShader = GD.Load<Shader>("res://assets/shaders/bill_flutter.gdshader");
	private static readonly Texture2D TexRadishRed = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_radish_red.png");
	private static readonly Texture2D TexRadishWhite = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_radish_white.png");
	private static readonly Texture2D TexCashTienLe = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_cash_tien_le.png");
	private static readonly Texture2D TexBillSingle = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_bill_single.png");
	private static readonly Texture2D TexSetting = GD.Load<Texture2D>("res://assets/sprites/icons/icon_setting.png");
	private static readonly Texture2D TexAvatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");

	private static readonly Texture2D TexHudCounterBar = GD.Load<Texture2D>("res://assets/sprites/ui/battle/hud_counter_bar.png");
	private static readonly Texture2D TexBtnUpgradeNormal = GD.Load<Texture2D>("res://assets/sprites/ui/battle/btn_upgrade_normal.png");
	private static readonly Texture2D TexBtnUpgradePressed = GD.Load<Texture2D>("res://assets/sprites/ui/battle/btn_upgrade_pressed.png");
	private static readonly Texture2D TexFrameDeployReady = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_deploy_card_ready.png");
	private static readonly Texture2D TexFrameDeployLocked = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_deploy_card_locked.png");
	private static readonly Texture2D TexFrameRadishSlot = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_radish_slot.png");
	private static readonly Texture2D TexFrameMatchClock = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_match_clock.png");
	private static readonly Texture2D TexFrameHpBar = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_hp_bar.png");
	private static readonly Texture2D TexFrameMinimapBamboo = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_minimap_bamboo.png");

	// Bộ khung & nút vẽ tay đồng bộ cho Khay Nâng Cấp & các Modal Tạm Dừng / Kết Quả
	private static readonly Texture2D TexUpgradeDrawerFrame = GD.Load<Texture2D>("res://assets/sprites/icons/khung_shop_vien_tre_xanh_trong.png");
	private static readonly Texture2D TexModalForm = GD.Load<Texture2D>("res://assets/sprites/icons/modal_form.png");
	private static readonly Texture2D TexCardParchmentFrame = GD.Load<Texture2D>("res://assets/sprites/ui/frames/frame_modal_form.png");
	private static readonly Texture2D TexBtnCloseNormal = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_normal.png");
	private static readonly Texture2D TexBtnClosePressed = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_pressed.png");
	private static readonly Texture2D TexBtnGreen = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_confirm_active.png");
	private static readonly Texture2D TexBtnRed = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_cancel_active.png");
	private static readonly Texture2D TexBtnAmber = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_active.png");
	private static readonly Texture2D TexBtnWood = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_inactive.png");

	private static readonly StyleBoxEmpty EmptyStyle = new();

	private sealed class CharSlotWidgets
	{
		public Button RootBtn;
		public TextureRect Portrait;
		public Label NameLabel;
		public Label HotkeyLabel;
		public HBoxContainer CostRow;
		public ColorRect DimOverlay;
		public ColorRect CooldownFill;
		public Label CooldownLabel;
		public CharacterProfile Profile;
		public bool IsLocked;
	}

	private sealed class ItemSlotWidgets
	{
		public Button RootBtn;
		public TextureRect IconRect;
		public Label QtyLabel;
		public Label UsesLabel;
		public Label NameLabel;
		public Panel CooldownOverlay;
		public Label CooldownLabel;
		public Panel ActiveGlowBorder;
	}

	private sealed class UpgradeCardWidgets
	{
		public string Id;
		public Button RootBtn;
		public TextureRect IconRect;
		public Label TitleLabel;
		public Label LevelLabel;
		public Label EffectLabel;
		public Label PriceLabel;
		public TextureRect PriceIcon;
		public ColorRect CooldownMask;
	}

	private Control _root;
	private Control _fxLayer;

	// Top-left Tiền Lẻ counter
	private Control _cashCounterBox;
	private TextureRect _cashIconRect;
	private Label _cashCountLabel;

	// Top-center match status bar
	private Label _allyBaseTitleLabel;
	private ProgressBar _allyHpBar;
	private Label _allyHpText;
	private Label _enemyBaseTitleLabel;
	private ProgressBar _enemyHpBar;
	private Label _enemyHpText;
	private Label _timerLabel;
	private Label _phaseTagLabel;
	private Label _midControlLabel;

	// Top-right minimap & settings
	private TextureButton _settingsBtn;
	private BattleMinimap _minimap;

	// Banner & active buffs
	private PanelContainer _eventBanner;
	private Label _eventBannerLabel;
	private Tween _bannerTween;
	private HBoxContainer _activeBuffsRow;

	// Bottom-left radish producers
	private Control _redCardRoot;
	private ColorRect _redProgressFill;
	private Label _redCountLabel;
	private Label _redTimerLabel;
	private Control _whiteCardRoot;
	private ColorRect _whiteProgressFill;
	private Label _whiteCountLabel;
	private Label _whiteTimerLabel;
	private int _prevRedCount = -1;
	private int _prevWhiteCount = -1;

	// Bottom-center 5 character slots
	private readonly CharSlotWidgets[] _charSlots = new CharSlotWidgets[5];

	// Bottom-right upgrade button + drawer + 3 item slots
	private Button _upgradeToggleBtn;
	private Panel _upgradeAlertDot;
	private PanelContainer _upgradeDrawer;
	private readonly List<UpgradeCardWidgets> _upgradeCards = new();
	private bool _upgradeDrawerOpen = false;
	private Tween _upgradeDrawerTween;
	private readonly ItemSlotWidgets[] _itemSlots = new ItemSlotWidgets[3];

	// Modals
	private Control _pauseModal;
	private Button _soundToggleBtn;
	private bool _soundMuted = false;
	private Control _resultModal;
	private Label _resultTitleLabel;
	private Label _resultSubtitleLabel;
	private Label _resultStatsLabel;

	private readonly Dictionary<string, Texture2D> _texCache = new();
	private int _cachedRed = 0;
	private int _cachedWhite = 0;
	private bool _cachedUnlimitedRed = false;
	private bool _cachedUnlimitedWhite = false;

	public BattleMinimap Minimap => _minimap;

	public override void _Ready()
	{
		Layer = 10;
		ProcessMode = ProcessModeEnum.Always;
		BuildHudTree();
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (!Visible || @event is not InputEventKey key || !key.Pressed || key.Echo) return;

		if (key.Keycode == Key.Escape)
		{
			if (_resultModal != null && _resultModal.Visible) return;
			if (_upgradeDrawerOpen)
			{
				ToggleUpgradeDrawer(false);
			}
			else
			{
				TogglePauseModal(!(_pauseModal != null && _pauseModal.Visible));
			}
			GetViewport().SetInputAsHandled();
			return;
		}

		if (_pauseModal != null && _pauseModal.Visible) return;
		if (_resultModal != null && _resultModal.Visible) return;

		int charSlot = key.Keycode switch
		{
			Key.Key1 => 0,
			Key.Key2 => 1,
			Key.Key3 => 2,
			Key.Key4 => 3,
			Key.Key5 => 4,
			_ => -1
		};
		if (charSlot >= 0)
		{
			CharacterSlotPressed?.Invoke(charSlot);
			GetViewport().SetInputAsHandled();
			return;
		}

		int itemSlot = key.Keycode switch
		{
			Key.Q => 0,
			Key.W => 1,
			Key.E => 2,
			_ => -1
		};
		if (itemSlot >= 0)
		{
			ItemSlotPressed?.Invoke(itemSlot);
			GetViewport().SetInputAsHandled();
			return;
		}

		if (key.Keycode == Key.U)
		{
			ToggleUpgradeDrawer(!_upgradeDrawerOpen);
			GetViewport().SetInputAsHandled();
		}
	}

	public Vector2 GetCashIconScreenCenter()
	{
		if (_cashIconRect != null && IsInstanceValid(_cashIconRect))
		{
			Rect2 rect = _cashIconRect.GetGlobalRect();
			if (rect.Size.X > 1f && rect.Size.Y > 1f)
			{
				return rect.GetCenter();
			}
		}
		return new Vector2(60f, 50f);
	}

	public void PulseCashCounter()
	{
		PulseControl(_cashCounterBox, 1.10f);
		if (_cashCountLabel != null && IsInstanceValid(_cashCountLabel))
		{
			var tw = _cashCountLabel.CreateTween();
			_cashCountLabel.AddThemeColorOverride("font_color", new Color(0.68f, 1f, 0.56f, 1f));
			tw.TweenInterval(0.14f);
			tw.TweenCallback(Callable.From(() =>
			{
				if (IsInstanceValid(_cashCountLabel))
				{
					_cashCountLabel.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.78f, 1f));
				}
			}));
		}
	}

	/// <summary>
	/// Hiệu ứng tờ Tiền Lẻ rơi từ vị trí địch bị hạ trên map, chạm nảy xuống đất rồi bay cong lượn thẳng vào ví Tiền Lẻ góc trên trái.
	/// </summary>
	public void SpawnFlyingBillFromWorld(Vector2 worldPos, int rewardAmount, bool showRewardPopup = true)
	{
		if (_fxLayer == null || !IsInstanceValid(_fxLayer) || !Visible) return;

		Viewport vp = GetViewport();
		if (vp == null) return;

		Vector2 viewSize = vp.GetVisibleRect().Size;
		Vector2 screenPos = vp.GetCanvasTransform() * worldPos;
		screenPos = new Vector2(
			Mathf.Clamp(screenPos.X, 72f, Mathf.Max(140f, viewSize.X - 72f)),
			Mathf.Clamp(screenPos.Y, 120f, Mathf.Max(220f, viewSize.Y - 190f))
		);

		int billCount = rewardAmount >= 22 ? 2 : 1;
		for (int i = 0; i < billCount; i++)
		{
			float delay = i * 0.16f;
			bool popupThisBill = showRewardPopup && i == 0;
			SpawnSingleBillVisual(screenPos, rewardAmount, delay, popupThisBill);
		}
	}

	private void SpawnSingleBillVisual(Vector2 originScreen, int rewardAmount, float startDelay, bool showPopup)
	{
		const float billSize = 66f;
		var bill = new TextureRect
		{
			Texture = TexBillSingle ?? TexCashTienLe,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Size = new Vector2(billSize, billSize),
			PivotOffset = new Vector2(billSize * 0.5f, billSize * 0.5f),
			Scale = new Vector2(0.28f, 0.28f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};

		ShaderMaterial flutterMat = null;
		if (BillFlutterShader != null)
		{
			flutterMat = new ShaderMaterial { Shader = BillFlutterShader };
			flutterMat.SetShaderParameter("phase_offset", (float)GD.RandRange(0.0, 6.283));
			flutterMat.SetShaderParameter("wave_amp", 0.044f);
			flutterMat.SetShaderParameter("wave_speed", 6.8f);
			flutterMat.SetShaderParameter("twist_amount", 0.085f);
			flutterMat.SetShaderParameter("glint_strength", 0.24f);
			bill.Material = flutterMat;
		}
		_fxLayer.AddChild(bill);

		float swayDir = GD.Randf() >= 0.5f ? 1f : -1f;
		float spreadX = (float)GD.RandRange(-28.0, 28.0);
		float spreadY = (float)GD.RandRange(-8.0, 16.0);
		Vector2 startCenter = originScreen + new Vector2(spreadX * 0.25f, -24f);
		Vector2 apexCenter = originScreen + new Vector2(spreadX * 0.55f + swayDir * 16f, -92f);
		Vector2 landCenter = originScreen + new Vector2(spreadX + swayDir * 20f, 28f + spreadY);
		Vector2 half = new Vector2(billSize * 0.5f, billSize * 0.5f);

		bill.Position = startCenter - half;
		bill.Rotation = -0.35f * swayDir;

		// Tạo điểm uốn cong chữ S tự nhiên cho pha bay về ví
		float lateralArcSign = GD.Randf() >= 0.5f ? 1f : -1f;
		int nextSparkleIdx = 0;

		var tw = bill.CreateTween();
		if (startDelay > 0.001f)
		{
			tw.TweenInterval(startDelay);
		}

		// Pha 1 (0.92s): Tờ tiền bật bung lên khỏi địch rồi rơi lả tả chao đảo chậm rãi như tờ giấy thật trong gió
		tw.TweenMethod(Callable.From<float>(t =>
		{
			if (!IsInstanceValid(bill)) return;

			bill.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(t * 5.0f, 0f, 1f));

			if (t < 0.28f)
			{
				// Bật vồng lên đỉnh
				float u = t / 0.28f;
				float easeOut = 1f - (1f - u) * (1f - u);
				Vector2 pos = startCenter.Lerp(apexCenter, easeOut);
				float sc = Mathf.Lerp(0.28f, 1.08f, easeOut);
				bill.Position = pos - half;
				bill.Scale = new Vector2(sc, sc * (0.90f + 0.12f * Mathf.Sin(u * Mathf.Pi)));
				bill.Rotation = Mathf.Lerp(-0.38f * swayDir, 0.28f * swayDir, easeOut);
			}
			else
			{
				// Rơi chao đảo êm kiểu lá rơi xuống mặt đường
				float u = (t - 0.28f) / 0.72f;
				float fallEase = u * u * (2.15f - 1.15f * u);
				float swayWave = Mathf.Sin(u * Mathf.Pi * 2.1f) * 34f * (1f - u * 0.45f) * swayDir;
				Vector2 basePos = apexCenter.Lerp(landCenter, fallEase);
				Vector2 pos = new Vector2(basePos.X + swayWave, basePos.Y - Mathf.Sin(u * Mathf.Pi * 2.1f) * 5f);

				bill.Position = pos - half;
				bill.Rotation = Mathf.Cos(u * Mathf.Pi * 2.1f) * 0.44f * swayDir * (1f - u * 0.42f);
				float flipSquash = 0.84f + 0.18f * Mathf.Abs(Mathf.Cos(u * Mathf.Pi * 2.1f));
				float baseSc = Mathf.Lerp(1.06f, 0.98f, u);
				bill.Scale = new Vector2(baseSc, baseSc * flipSquash);

				if (flutterMat != null)
				{
					flutterMat.SetShaderParameter("wave_amp", Mathf.Lerp(0.044f, 0.014f, u));
				}
			}
		}), 0f, 1f, 0.92f);

		// Pha 2 (0.22s): Đáp êm trên mặt đường + lóe ánh sáng vàng nhẹ cho người chơi nhìn rõ
		tw.TweenCallback(Callable.From(() =>
		{
			if (flutterMat != null)
			{
				flutterMat.SetShaderParameter("wave_amp", 0.012f);
				flutterMat.SetShaderParameter("glint_strength", 0.58f);
			}
		}));
		tw.TweenInterval(0.22f);

		// Pha 3 (1.15s): Bay uốn lượn hình chữ S khoan thai thẳng vào ví Tiền Lẻ góc trên trái
		tw.TweenCallback(Callable.From(() =>
		{
			if (flutterMat != null)
			{
				flutterMat.SetShaderParameter("wave_amp", 0.050f);
				flutterMat.SetShaderParameter("wave_speed", 9.2f);
				flutterMat.SetShaderParameter("twist_amount", 0.105f);
				flutterMat.SetShaderParameter("glint_strength", 0.42f);
			}
		}));
		tw.TweenMethod(Callable.From<float>(t =>
		{
			if (!IsInstanceValid(bill)) return;

			Vector2 p0 = landCenter;
			Vector2 p3 = GetCashIconScreenCenter();
			Vector2 dir = p3 - p0;
			float dist = Mathf.Max(80f, dir.Length());
			Vector2 fwd = dir / dist;
			Vector2 perp = new Vector2(-fwd.Y, fwd.X);

			// Hai điểm điều khiển tạo đường cong chữ S uốn mềm thay vì đường thẳng cứng
			Vector2 p1 = p0 + fwd * (dist * 0.28f) + new Vector2(0f, -Mathf.Clamp(dist * 0.22f, 70f, 165f)) + perp * (54f * lateralArcSign);
			Vector2 p2 = p0 + fwd * (dist * 0.72f) + new Vector2(0f, -Mathf.Clamp(dist * 0.15f, 40f, 118f)) - perp * (46f * lateralArcSign);
			p1.Y = Mathf.Max(34f, p1.Y);
			p2.Y = Mathf.Max(30f, p2.Y);

			// Gia tốc mượt: khởi bay thong thả rồi uốn hút gọn vào ví
			float e = t * t * (2.6f - 1.6f * t);
			float inv = 1f - e;
			Vector2 cubicPos = (inv * inv * inv * p0)
				+ (3f * inv * inv * e * p1)
				+ (3f * inv * e * e * p2)
				+ (e * e * e * p3);

			float ribbonWave = Mathf.Sin(t * Mathf.Pi * 2.5f) * 24f * (1f - e) * swayDir;
			Vector2 finalPos = cubicPos + perp * ribbonWave;

			Vector2 tangent = (3f * inv * inv * (p1 - p0)) + (6f * inv * e * (p2 - p1)) + (3f * e * e * (p3 - p2));
			float bankAngle = Mathf.Clamp(tangent.Y / Mathf.Max(140f, Mathf.Abs(tangent.X) + 140f), -0.55f, 0.55f);
			float flutterRot = Mathf.Sin(t * Mathf.Pi * 3.4f) * 0.34f * (1f - e * 0.4f);

			bill.Position = finalPos - half;
			bill.Rotation = bankAngle + flutterRot;

			float baseSc = Mathf.Lerp(1.02f, 0.44f, e);
			float wingRoll = 0.78f + 0.22f * Mathf.Abs(Mathf.Cos(t * Mathf.Pi * 3.0f));
			bill.Scale = new Vector2(baseSc, baseSc * wingRoll);

			// Thả 6 hạt lấp lánh vàng-xanh nhỏ dọc đường bay
			if (nextSparkleIdx < 6 && t >= 0.12f + nextSparkleIdx * 0.14f)
			{
				nextSparkleIdx++;
				SpawnBillSparkle(finalPos);
			}
		}), 0f, 1f, 1.15f);

		tw.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(bill)) bill.QueueFree();
			if (!IsInstanceValid(this)) return;
			PulseCashCounter();
			if (showPopup && rewardAmount > 0)
			{
				SpawnCashArrivalPopup(rewardAmount);
			}
		}));
	}

	private void SpawnBillSparkle(Vector2 screenCenter)
	{
		if (_fxLayer == null || !IsInstanceValid(_fxLayer)) return;
		const float sz = 9f;
		var dot = new ColorRect
		{
			Color = GD.Randf() > 0.45f ? new Color(1f, 0.94f, 0.46f, 0.92f) : new Color(0.68f, 1f, 0.56f, 0.90f),
			Size = new Vector2(sz, sz),
			PivotOffset = new Vector2(sz * 0.5f, sz * 0.5f),
			Position = screenCenter - new Vector2(sz * 0.5f, sz * 0.5f) + new Vector2((float)GD.RandRange(-8, 8), (float)GD.RandRange(-8, 8)),
			Rotation = Mathf.Pi * 0.25f,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_fxLayer.AddChild(dot);

		var tw = dot.CreateTween().SetParallel(true);
		tw.TweenProperty(dot, "position:y", dot.Position.Y + 14f, 0.34f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(dot, "scale", Vector2.Zero, 0.34f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.TweenProperty(dot, "modulate:a", 0f, 0.34f);
		tw.Chain().TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(dot)) dot.QueueFree();
		}));
	}

	private void SpawnCashArrivalPopup(int amount)
	{
		if (_fxLayer == null || !IsInstanceValid(_fxLayer)) return;
		Vector2 anchor = GetCashIconScreenCenter() + new Vector2(158f, -8f);
		var lbl = MakeLabel($"+{amount}", new Color(0.64f, 1f, 0.52f, 1f), 26, outline: 5);
		lbl.Position = anchor;
		_fxLayer.AddChild(lbl);

		var tw = lbl.CreateTween().SetParallel(true);
		tw.TweenProperty(lbl, "position:y", anchor.Y - 34f, 0.52f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(lbl, "modulate:a", 0f, 0.30f).SetDelay(0.24f);
		tw.Chain().TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(lbl)) lbl.QueueFree();
		}));
	}

	public void BindCharacterLineup(IReadOnlyList<CharacterProfile> lineup)
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			var slot = _charSlots[i];
			if (slot == null) continue;

			CharacterProfile profile = lineup != null && i < lineup.Count ? lineup[i] : null;
			slot.Profile = profile;
			slot.IsLocked = profile == null;

			foreach (Node c in slot.CostRow.GetChildren()) c.QueueFree();

			if (profile == null)
			{
				slot.Portrait.Visible = false;
				slot.CostRow.Visible = false;
				slot.NameLabel.Visible = false;
				slot.HotkeyLabel.Visible = false;
				slot.DimOverlay.Visible = false;
				slot.CooldownFill.Visible = false;
				slot.CooldownLabel.Visible = false;
				slot.RootBtn.Disabled = true;
				ApplyCharSlotStyle(slot.RootBtn, ready: false, locked: true);
				continue;
			}

			slot.Portrait.Visible = true;
			slot.Portrait.Texture = TexAvatar;
			slot.Portrait.Modulate = profile.Tint;
			slot.CostRow.Visible = true;
			slot.NameLabel.Visible = true;
			slot.HotkeyLabel.Visible = true;
			slot.NameLabel.Text = ShortenCharacterName(profile.Name);
			slot.NameLabel.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
			slot.RootBtn.Disabled = false;

			// Chi phí Củ cải Đỏ / Trắng nằm trực tiếp trong dải cuộn giấy có sẵn dưới chân khung tre
			if (profile.RedRadishCost > 0)
			{
				AddCostPillItem(slot.CostRow, profile.RedRadishCost, TexRadishRed, new Color(0.76f, 0.12f, 0.14f, 1f));
			}
			if (profile.RedRadishCost > 0 && profile.WhiteRadishCost > 0)
			{
				slot.CostRow.AddChild(MakeLabel("/", new Color(0.32f, 0.18f, 0.10f, 0.92f), 17, outline: 0));
			}
			if (profile.WhiteRadishCost > 0)
			{
				AddCostPillItem(slot.CostRow, profile.WhiteRadishCost, TexRadishWhite, new Color(0.14f, 0.34f, 0.56f, 1f));
			}
		}

		RefreshCharacterAffordability();
	}

	public void UpdateRadishState(
		int redCount, int maxRed, float redProgress, float redRemainingSec, bool unlimitedRed, bool redBoosted,
		int whiteCount, int maxWhite, float whiteProgress, float whiteRemainingSec, bool unlimitedWhite, bool whiteBoosted)
	{
		_cachedRed = redCount;
		_cachedWhite = whiteCount;
		_cachedUnlimitedRed = unlimitedRed;
		_cachedUnlimitedWhite = unlimitedWhite;

		if (_redCountLabel != null)
		{
			_redCountLabel.Text = unlimitedRed ? "∞" : $"{redCount}/{maxRed}";
		}
		if (_redTimerLabel != null)
		{
			_redTimerLabel.Text = unlimitedRed ? "Tối đa" : (redCount >= maxRed ? "Đầy" : $"{redRemainingSec:0.0}s");
			_redTimerLabel.AddThemeColorOverride("font_color", redBoosted ? new Color(1f, 0.92f, 0.32f, 1f) : new Color(1f, 0.98f, 0.92f, 1f));
		}
		UpdateVerticalFill(_redProgressFill, redProgress, new Color(0.92f, 0.28f, 0.24f, redBoosted ? 0.38f : 0.24f));

		if (_whiteCountLabel != null)
		{
			_whiteCountLabel.Text = unlimitedWhite ? "∞" : $"{whiteCount}/{maxWhite}";
		}
		if (_whiteTimerLabel != null)
		{
			_whiteTimerLabel.Text = unlimitedWhite ? "Tối đa" : (whiteCount >= maxWhite ? "Đầy" : $"{whiteRemainingSec:0.0}s");
			_whiteTimerLabel.AddThemeColorOverride("font_color", whiteBoosted ? new Color(0.62f, 0.96f, 1f, 1f) : new Color(0.96f, 0.98f, 1f, 1f));
		}
		UpdateVerticalFill(_whiteProgressFill, whiteProgress, new Color(0.46f, 0.84f, 0.98f, whiteBoosted ? 0.38f : 0.22f));

		if (_prevRedCount >= 0 && redCount > _prevRedCount) PulseControl(_redCardRoot);
		if (_prevWhiteCount >= 0 && whiteCount > _prevWhiteCount) PulseControl(_whiteCardRoot);
		_prevRedCount = redCount;
		_prevWhiteCount = whiteCount;

		RefreshCharacterAffordability();
	}

	public void UpdateCharacterCooldown(int charId, float remaining, float total)
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			var slot = _charSlots[i];
			if (slot?.Profile == null || slot.Profile.Id != charId) continue;

			bool onCd = remaining > 0.02f && total > 0.01f;
			slot.CooldownFill.Visible = onCd;
			slot.CooldownLabel.Visible = onCd;
			if (onCd)
			{
				float ratio = Mathf.Clamp(remaining / total, 0f, 1f);
				slot.CooldownFill.AnchorTop = 1f - ratio;
				slot.CooldownLabel.Text = remaining >= 1f ? $"{Mathf.CeilToInt(remaining)}s" : $"{remaining:0.0}s";
			}
			RefreshSingleCharacterStyle(slot);
		}
	}

	public void UpdateMatchHeader(
		int allyHp, int allyMaxHp, int allyMarketLv,
		int enemyHp, int enemyMaxHp, int enemyMarketLv,
		float remainingSeconds, bool isSuddenDeath, int midFlagOwner)
	{
		if (_allyBaseTitleLabel != null) _allyBaseTitleLabel.Text = $"Chợ Ta · Lv{allyMarketLv}";
		if (_allyHpBar != null)
		{
			_allyHpBar.MaxValue = Mathf.Max(1, allyMaxHp);
			_allyHpBar.Value = Mathf.Clamp(allyHp, 0, allyMaxHp);
		}
		if (_allyHpText != null) _allyHpText.Text = $"{Mathf.Max(0, allyHp)}/{allyMaxHp}";

		if (_enemyBaseTitleLabel != null) _enemyBaseTitleLabel.Text = $"Chợ Địch · Lv{enemyMarketLv}";
		if (_enemyHpBar != null)
		{
			_enemyHpBar.MaxValue = Mathf.Max(1, enemyMaxHp);
			_enemyHpBar.Value = Mathf.Clamp(enemyHp, 0, enemyMaxHp);
		}
		if (_enemyHpText != null) _enemyHpText.Text = $"{Mathf.Max(0, enemyHp)}/{enemyMaxHp}";

		if (_timerLabel != null)
		{
			int totalSec = Mathf.Max(0, Mathf.CeilToInt(remainingSeconds));
			int mins = totalSec / 60;
			int secs = totalSec % 60;
			_timerLabel.Text = $"{mins:00}:{secs:00}";
			_timerLabel.AddThemeColorOverride("font_color", isSuddenDeath
				? new Color(1f, 0.88f, 0.24f, 1f)
				: new Color(1f, 0.98f, 0.92f, 1f));
		}

		if (_phaseTagLabel != null)
		{
			_phaseTagLabel.Visible = isSuddenDeath;
		}

		if (_midControlLabel != null)
		{
			(_midControlLabel.Text, Color col) = midFlagOwner switch
			{
				> 0 => ("Cờ: Chợ Ta +20%", new Color(0.45f, 0.90f, 1f, 1f)),
				< 0 => ("Cờ: Chợ Địch", new Color(1f, 0.50f, 0.46f, 1f)),
				_ => ("Cờ Giữa", new Color(1f, 0.92f, 0.56f, 0.98f))
			};
			_midControlLabel.AddThemeColorOverride("font_color", col);
		}
	}

	public void UpdateMatchGoldAndUpgrades(int matchCash, IReadOnlyList<BattleUpgradeView> upgrades)
	{
		if (_cashCountLabel != null)
		{
			_cashCountLabel.Text = matchCash.ToString("N0");
		}

		bool anyAffordable = false;
		if (upgrades != null)
		{
			for (int i = 0; i < upgrades.Count && i < _upgradeCards.Count; i++)
			{
				var data = upgrades[i];
				var card = _upgradeCards[i];
				card.Id = data.Id;
				card.IconRect.Texture = LoadCachedTex(data.IconPath);
				card.TitleLabel.Text = data.Title;
				card.EffectLabel.Text = data.EffectText;

				if (data.IsActiveSkill)
				{
					bool onCd = data.CooldownRemaining > 0.05f;
					card.LevelLabel.Text = onCd ? $"Hồi {Mathf.CeilToInt(data.CooldownRemaining)}s" : "Chiêu Chợ";
					card.LevelLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.16f, 0.14f, 1f));
					card.PriceLabel.Text = onCd ? "Đang hồi" : data.GoldCost.ToString("N0");
					if (card.PriceIcon != null) card.PriceIcon.Visible = !onCd;
					card.CooldownMask.Visible = onCd;
					card.RootBtn.Disabled = onCd || !data.CanAfford;
					if (!onCd && data.CanAfford) anyAffordable = true;
					ApplyUpgradeCardStyle(card.RootBtn, affordable: !onCd && data.CanAfford, maxed: false, isSkill: true);
				}
				else
				{
					card.CooldownMask.Visible = false;
					card.LevelLabel.Text = data.IsMaxed ? "Tối đa" : $"Lv {data.Level}/{data.MaxLevel}";
					card.LevelLabel.AddThemeColorOverride("font_color", new Color(0.14f, 0.50f, 0.24f, 1f));
					card.PriceLabel.Text = data.IsMaxed ? "Tối đa" : data.GoldCost.ToString("N0");
					if (card.PriceIcon != null) card.PriceIcon.Visible = !data.IsMaxed;
					card.RootBtn.Disabled = data.IsMaxed || !data.CanAfford;
					if (!data.IsMaxed && data.CanAfford) anyAffordable = true;
					ApplyUpgradeCardStyle(card.RootBtn, affordable: !data.IsMaxed && data.CanAfford, maxed: data.IsMaxed, isSkill: false);
				}
			}
		}

		if (_upgradeAlertDot != null)
		{
			_upgradeAlertDot.Visible = anyAffordable;
		}
	}

	public void UpdateItemSlots(IReadOnlyList<BattleItemView> items)
	{
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			var slot = _itemSlots[i];
			if (slot == null) continue;

			BattleItemView data = items != null && i < items.Count ? items[i] : null;
			if (data == null || string.IsNullOrEmpty(data.ItemId))
			{
				slot.IconRect.Visible = false;
				slot.QtyLabel.Text = "";
				slot.UsesLabel.Text = "";
				slot.NameLabel.Text = "Trống";
				slot.CooldownOverlay.Visible = false;
				slot.CooldownLabel.Visible = false;
				slot.ActiveGlowBorder.Visible = false;
				slot.RootBtn.Disabled = true;
				ApplyItemSlotStyle(slot.RootBtn);
				continue;
			}

			slot.IconRect.Visible = true;
			slot.IconRect.Texture = LoadCachedTex(data.IconPath);
			slot.IconRect.Modulate = data.IconTint;
			slot.QtyLabel.Text = $"x{data.InventoryQty}";
			slot.UsesLabel.Text = $"{data.UsesLeft}/{data.MaxUses}";
			slot.NameLabel.Text = data.ShortName;

			bool active = data.ActiveRemaining > 0.05f;
			bool onCd = !active && data.CooldownRemaining > 0.05f;
			bool usable = data.Enabled && !active && !onCd && data.InventoryQty > 0 && data.UsesLeft > 0;

			slot.ActiveGlowBorder.Visible = active;
			slot.CooldownOverlay.Visible = onCd || active || !usable;
			if (slot.CooldownOverlay.Visible)
			{
				Color shade = active
					? new Color(1.0f, 0.86f, 0.24f, 0.22f)
					: (onCd ? new Color(0.06f, 0.04f, 0.03f, 0.64f) : new Color(0.06f, 0.04f, 0.03f, 0.48f));
				slot.CooldownOverlay.AddThemeStyleboxOverride("panel", MakeFlatBox(shade, Colors.Transparent, 0, 52, 0, 0));
			}

			slot.CooldownLabel.Visible = active || onCd || data.UsesLeft <= 0 || data.InventoryQty <= 0;
			if (active)
			{
				slot.CooldownLabel.Text = $"{Mathf.CeilToInt(data.ActiveRemaining)}s";
				slot.CooldownLabel.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.36f, 1f));
			}
			else if (onCd)
			{
				slot.CooldownLabel.Text = $"{Mathf.CeilToInt(data.CooldownRemaining)}s";
				slot.CooldownLabel.AddThemeColorOverride("font_color", Colors.White);
			}
			else if (data.UsesLeft <= 0)
			{
				slot.CooldownLabel.Text = "Hết lượt";
				slot.CooldownLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.68f, 0.62f, 0.95f));
			}
			else if (data.InventoryQty <= 0)
			{
				slot.CooldownLabel.Text = "Hết kho";
				slot.CooldownLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.68f, 0.62f, 0.95f));
			}

			slot.RootBtn.Disabled = !usable;
			ApplyItemSlotStyle(slot.RootBtn);
		}
	}

	public void UpdateActiveBuffs(IReadOnlyList<BattleBuffView> buffs)
	{
		if (_activeBuffsRow == null) return;
		foreach (Node c in _activeBuffsRow.GetChildren()) c.QueueFree();
		if (buffs == null || buffs.Count == 0) return;

		for (int i = 0; i < buffs.Count; i++)
		{
			var b = buffs[i];
			var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			pill.AddThemeStyleboxOverride("panel", MakeFlatBox(
				new Color(0.14f, 0.09f, 0.05f, 0.86f),
				b.Accent,
				border: 2, radius: 10, padH: 10, padV: 4));
			pill.AddChild(MakeLabel($"{b.Label} · {Mathf.CeilToInt(b.RemainingSeconds)}s", b.Accent, 15, outline: 3));
			_activeBuffsRow.AddChild(pill);
		}
	}

	public void ShowEventBanner(string message, Color? accentColor = null, float duration = 2.4f)
	{
		if (_eventBanner == null || _eventBannerLabel == null) return;
		_bannerTween?.Kill();

		Color col = accentColor ?? new Color(1f, 0.90f, 0.42f, 1f);
		_eventBannerLabel.Text = message;
		_eventBannerLabel.AddThemeColorOverride("font_color", col);
		_eventBanner.Visible = true;
		_eventBanner.Modulate = new Color(1f, 1f, 1f, 0f);

		_bannerTween = CreateTween();
		_bannerTween.TweenProperty(_eventBanner, "modulate:a", 1f, 0.18f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_bannerTween.TweenInterval(duration);
		_bannerTween.TweenProperty(_eventBanner, "modulate:a", 0f, 0.30f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		_bannerTween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_eventBanner)) _eventBanner.Visible = false;
		}));
	}

	public void ShowMatchResult(bool victory, string subtitle, string statsSummary)
	{
		if (_resultModal == null) return;
		ToggleUpgradeDrawer(false);
		if (_pauseModal != null) _pauseModal.Visible = false;

		_resultTitleLabel.Text = victory ? "Chiến thắng!" : "Thất bại!";
		_resultTitleLabel.AddThemeColorOverride("font_color", victory
			? new Color(1f, 0.92f, 0.36f, 1f)
			: new Color(1f, 0.82f, 0.78f, 1f));
		_resultSubtitleLabel.Text = subtitle;
		_resultStatsLabel.Text = statsSummary;

		_resultModal.Visible = true;
		_resultModal.Modulate = new Color(1f, 1f, 1f, 0f);
		var tw = CreateTween();
		tw.TweenProperty(_resultModal, "modulate:a", 1f, 0.25f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
	}

	public void ToggleUpgradeDrawer(bool open)
	{
		if (_upgradeDrawer == null) return;
		_upgradeDrawerOpen = open;
		_upgradeDrawerTween?.Kill();

		if (open)
		{
			_upgradeDrawer.Visible = true;
			_upgradeDrawer.Modulate = new Color(1f, 1f, 1f, 0f);
			_upgradeDrawer.Scale = new Vector2(0.95f, 0.95f);
			_upgradeDrawer.PivotOffset = new Vector2(_upgradeDrawer.Size.X * 0.5f, _upgradeDrawer.Size.Y);
			_upgradeDrawerTween = CreateTween().SetParallel(true);
			_upgradeDrawerTween.TweenProperty(_upgradeDrawer, "modulate:a", 1f, 0.16f);
			_upgradeDrawerTween.TweenProperty(_upgradeDrawer, "scale", Vector2.One, 0.18f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
		else
		{
			_upgradeDrawerTween = CreateTween().SetParallel(true);
			_upgradeDrawerTween.TweenProperty(_upgradeDrawer, "modulate:a", 0f, 0.12f);
			_upgradeDrawerTween.TweenProperty(_upgradeDrawer, "scale", new Vector2(0.96f, 0.96f), 0.12f);
			_upgradeDrawerTween.Chain().TweenCallback(Callable.From(() =>
			{
				if (IsInstanceValid(_upgradeDrawer)) _upgradeDrawer.Visible = false;
			}));
		}
	}

	private void TogglePauseModal(bool show)
	{
		if (_pauseModal == null) return;
		_pauseModal.Visible = show;
		PauseToggled?.Invoke(show);
	}

	private void RefreshCharacterAffordability()
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			if (_charSlots[i] != null) RefreshSingleCharacterStyle(_charSlots[i]);
		}
	}

	private void RefreshSingleCharacterStyle(CharSlotWidgets slot)
	{
		if (slot.IsLocked || slot.Profile == null) return;
		bool hasRed = _cachedUnlimitedRed || _cachedRed >= slot.Profile.RedRadishCost;
		bool hasWhite = _cachedUnlimitedWhite || _cachedWhite >= slot.Profile.WhiteRadishCost;
		bool onCd = slot.CooldownFill.Visible;
		bool ready = hasRed && hasWhite && !onCd;

		slot.DimOverlay.Visible = !ready && !onCd;
		ApplyCharSlotStyle(slot.RootBtn, ready: ready, locked: false);
	}

	private void BuildHudTree()
	{
		_root = new Control
		{
			Name = "HudRoot",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);

		BuildTopLeftCashCounter();
		BuildTopMatchHeader();
		BuildTopRightMinimapAndSettings();
		BuildEventBannerAndBuffs();
		BuildBottomLeftRadishTray();
		BuildBottomCenterCharacterDock();
		BuildBottomRightUpgradeAndItems();

		// Lớp hiệu ứng nổi (tờ Tiền Lẻ rơi và bay vào ví góc trên trái)
		_fxLayer = new Control
		{
			Name = "HudFxLayer",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_fxLayer.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(_fxLayer);

		BuildPauseModal();
		BuildResultModal();
	}

	private void BuildTopLeftCashCounter()
	{
		// Ô Tiền Lẻ lớn rõ ở góc trên trái (304x84)
		_cashCounterBox = new Control
		{
			Name = "TopLeftCashBar",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_cashCounterBox.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
		_cashCounterBox.OffsetLeft = 20f;
		_cashCounterBox.OffsetTop = 14f;
		_cashCounterBox.OffsetRight = 324f;
		_cashCounterBox.OffsetBottom = 98f;
		_root.AddChild(_cashCounterBox);

		var barBg = new TextureRect
		{
			Texture = TexHudCounterBar,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		barBg.Position = new Vector2(24f, 10f);
		barBg.Size = new Vector2(280f, 64f);
		_cashCounterBox.AddChild(barBg);

		_cashIconRect = new TextureRect
		{
			Texture = TexCashTienLe,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_cashIconRect.Position = new Vector2(0f, 0f);
		_cashIconRect.Size = new Vector2(92f, 82f);
		_cashCounterBox.AddChild(_cashIconRect);

		_cashCountLabel = MakeLabel("0", new Color(1f, 0.96f, 0.78f, 1f), 34, outline: 5);
		_cashCountLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_cashCountLabel.VerticalAlignment = VerticalAlignment.Center;
		_cashCountLabel.Position = new Vector2(88f, 15f);
		_cashCountLabel.Size = new Vector2(180f, 52f);
		_cashCounterBox.AddChild(_cashCountLabel);
	}

	private void BuildTopMatchHeader()
	{
		var hbox = new HBoxContainer
		{
			Name = "TopMatchBar",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		hbox.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		hbox.AnchorLeft = 0.5f;
		hbox.AnchorRight = 0.5f;
		hbox.OffsetLeft = -470f;
		hbox.OffsetRight = 450f;
		hbox.OffsetTop = 10f;
		hbox.OffsetBottom = 144f;
		hbox.AddThemeConstantOverride("separation", 16);
		_root.AddChild(hbox);

		// Cánh trái: Chợ Ta (Xanh) lớn rõ trong khung tre rỗng
		var allyCol = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		allyCol.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(allyCol);

		var allyTop = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		allyCol.AddChild(allyTop);
		_allyBaseTitleLabel = MakeLabel("Chợ Ta · Lv1", new Color(0.54f, 0.90f, 1f, 1f), 23, outline: 4);
		_allyBaseTitleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		allyTop.AddChild(_allyBaseTitleLabel);
		_allyHpText = MakeLabel("1500/1500", Colors.White, 21, outline: 4);
		allyTop.AddChild(_allyHpText);

		(Control allyBarWrap, ProgressBar allyBar) = MakeFramedHpBar(new Color(0.16f, 0.68f, 0.98f, 1f), fillEndToBegin: false);
		_allyHpBar = allyBar;
		allyCol.AddChild(allyBarWrap);

		// Trung tâm: Bảng gỗ đồng hồ lớn (176x98) + dòng trạng thái Cờ Giữa tách thoáng bên dưới
		var centerCol = new VBoxContainer
		{
			CustomMinimumSize = new Vector2(188, 0),
			Alignment = BoxContainer.AlignmentMode.Begin,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		centerCol.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(centerCol);

		var clockPlaque = new Control
		{
			CustomMinimumSize = new Vector2(176, 98),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		centerCol.AddChild(clockPlaque);

		var clockBg = new TextureRect
		{
			Texture = TexFrameMatchClock,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		clockBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		clockPlaque.AddChild(clockBg);

		var clockRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		clockRow.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		clockRow.OffsetLeft = 14f;
		clockRow.OffsetRight = -14f;
		clockRow.OffsetTop = 12f;
		clockRow.OffsetBottom = -12f;
		clockRow.AddThemeConstantOverride("separation", 5);
		clockPlaque.AddChild(clockRow);

		_timerLabel = MakeLabel("05:00", new Color(1f, 0.98f, 0.92f, 1f), 34, outline: 5);
		clockRow.AddChild(_timerLabel);

		_phaseTagLabel = MakeLabel("x2!", new Color(1f, 0.88f, 0.24f, 1f), 22, outline: 4);
		_phaseTagLabel.Visible = false;
		clockRow.AddChild(_phaseTagLabel);

		_midControlLabel = MakeLabel("Cờ Giữa", new Color(1f, 0.92f, 0.56f, 1f), 18, outline: 4);
		_midControlLabel.HorizontalAlignment = HorizontalAlignment.Center;
		centerCol.AddChild(_midControlLabel);

		// Cánh phải: Chợ Địch (Đỏ) lớn rõ trong khung tre rỗng
		var enemyCol = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		enemyCol.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(enemyCol);

		var enemyTop = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		enemyCol.AddChild(enemyTop);
		_enemyHpText = MakeLabel("1500/1500", Colors.White, 21, outline: 4);
		enemyTop.AddChild(_enemyHpText);
		_enemyBaseTitleLabel = MakeLabel("Chợ Địch · Lv1", new Color(1f, 0.48f, 0.44f, 1f), 23, outline: 4);
		_enemyBaseTitleLabel.HorizontalAlignment = HorizontalAlignment.Right;
		_enemyBaseTitleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		enemyTop.AddChild(_enemyBaseTitleLabel);

		(Control enemyBarWrap, ProgressBar enemyBar) = MakeFramedHpBar(new Color(0.96f, 0.26f, 0.28f, 1f), fillEndToBegin: true);
		_enemyHpBar = enemyBar;
		enemyCol.AddChild(enemyBarWrap);
	}

	private void BuildTopRightMinimapAndSettings()
	{
		var cluster = new HBoxContainer
		{
			Name = "TopRightCluster",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		cluster.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		cluster.OffsetLeft = -436f;
		cluster.OffsetRight = -16f;
		cluster.OffsetTop = 14f;
		cluster.OffsetBottom = 204f;
		cluster.AddThemeConstantOverride("separation", 12);
		_root.AddChild(cluster);

		// Nút bánh răng Cài đặt lớn hơn cho mobile (72x72), thuần icon không nền & không hover
		_settingsBtn = new TextureButton
		{
			Name = "SettingsBtn",
			TextureNormal = TexSetting,
			TextureHover = null,
			TexturePressed = null,
			TextureFocused = null,
			IgnoreTextureSize = true,
			StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
			CustomMinimumSize = new Vector2(72, 72),
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			FocusMode = Control.FocusModeEnum.None,
			TooltipText = "Cài đặt / Tạm dừng (Esc)"
		};
		_settingsBtn.Pressed += () => TogglePauseModal(true);
		UIButtonHelper.AttachBounceEffect(_settingsBtn, 0.90f);
		cluster.AddChild(_settingsBtn);

		// Minimap lớn dễ chạm tay lồng khung tre xanh (tỉ lệ 16:9 chuẩn 336x188)
		var mapWrapper = new Control
		{
			Name = "MinimapBambooWrap",
			CustomMinimumSize = new Vector2(336, 188),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		cluster.AddChild(mapWrapper);

		_minimap = new BattleMinimap
		{
			Name = "BattleMinimap"
		};
		_minimap.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_minimap.OffsetLeft = 11f;
		_minimap.OffsetRight = -11f;
		_minimap.OffsetTop = 11f;
		_minimap.OffsetBottom = -11f;
		_minimap.WorldPositionRequested += pos => MinimapWorldRequested?.Invoke(pos);
		mapWrapper.AddChild(_minimap);

		var mapBambooFrame = new TextureRect
		{
			Texture = TexFrameMinimapBamboo,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		mapBambooFrame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		mapWrapper.AddChild(mapBambooFrame);
	}

	private void BuildEventBannerAndBuffs()
	{
		_eventBanner = new PanelContainer
		{
			Name = "EventBanner",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_eventBanner.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		_eventBanner.AnchorLeft = 0.5f;
		_eventBanner.AnchorRight = 0.5f;
		_eventBanner.OffsetLeft = -360f;
		_eventBanner.OffsetRight = 360f;
		_eventBanner.OffsetTop = 152f;
		_eventBanner.OffsetBottom = 212f;
		_eventBanner.AddThemeStyleboxOverride("panel", MakeNinePatchBox(
			TexBtnWood, marginH: 28, marginV: 14, padH: 24, padV: 10,
			modulate: new Color(0.58f, 0.42f, 0.30f, 0.96f)));
		_eventBannerLabel = MakeLabel("", new Color(1f, 0.96f, 0.68f, 1f), 24, outline: 5);
		_eventBannerLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_eventBanner.AddChild(_eventBannerLabel);
		_root.AddChild(_eventBanner);

		_activeBuffsRow = new HBoxContainer
		{
			Name = "ActiveBuffsRow",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_activeBuffsRow.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
		_activeBuffsRow.OffsetLeft = 20f;
		_activeBuffsRow.OffsetRight = 720f;
		_activeBuffsRow.OffsetTop = -224f;
		_activeBuffsRow.OffsetBottom = -182f;
		_activeBuffsRow.AddThemeConstantOverride("separation", 8);
		_root.AddChild(_activeBuffsRow);
	}

	private void BuildBottomLeftRadishTray()
	{
		// 2 ô Củ cải phóng lớn 156x156 thẳng hàng đáy với cụm tướng & vật phẩm
		var hbox = new HBoxContainer
		{
			Name = "RadishTray",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		hbox.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
		hbox.OffsetLeft = 20f;
		hbox.OffsetRight = 344f;
		hbox.OffsetTop = -170f;
		hbox.OffsetBottom = -14f;
		hbox.AddThemeConstantOverride("separation", 12);
		_root.AddChild(hbox);

		(_redCardRoot, _redProgressFill, _redCountLabel, _redTimerLabel) = CreateRadishProducerCard(TexRadishRed);
		hbox.AddChild(_redCardRoot);

		(_whiteCardRoot, _whiteProgressFill, _whiteCountLabel, _whiteTimerLabel) = CreateRadishProducerCard(TexRadishWhite);
		hbox.AddChild(_whiteCardRoot);
	}

	private (Control card, ColorRect fill, Label countLbl, Label timerLbl) CreateRadishProducerCard(Texture2D icon)
	{
		var card = new Control
		{
			CustomMinimumSize = new Vector2(156, 156),
			MouseFilter = Control.MouseFilterEnum.Stop
		};

		var bgTex = new TextureRect
		{
			Texture = TexFrameRadishSlot,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		bgTex.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		card.AddChild(bgTex);

		var innerClip = new Control
		{
			ClipContents = true,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		innerClip.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		innerClip.OffsetLeft = 12f;
		innerClip.OffsetRight = -12f;
		innerClip.OffsetTop = 12f;
		innerClip.OffsetBottom = -12f;
		card.AddChild(innerClip);

		var fill = new ColorRect
		{
			Color = new Color(1f, 1f, 1f, 0.24f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		fill.AnchorLeft = 0f;
		fill.AnchorRight = 1f;
		fill.AnchorTop = 1f;
		fill.AnchorBottom = 1f;
		innerClip.AddChild(fill);

		var iconRect = new TextureRect
		{
			Texture = icon,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		iconRect.SetAnchorsPreset(Control.LayoutPreset.Center);
		iconRect.OffsetLeft = -48f;
		iconRect.OffsetTop = -50f;
		iconRect.OffsetRight = 48f;
		iconRect.OffsetBottom = 46f;
		card.AddChild(iconRect);

		var countLbl = MakeLabel("0/15", Colors.White, 22, outline: 5);
		countLbl.HorizontalAlignment = HorizontalAlignment.Right;
		countLbl.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		countLbl.OffsetLeft = -96f;
		countLbl.OffsetRight = -13f;
		countLbl.OffsetTop = 10f;
		card.AddChild(countLbl);

		var timerLbl = MakeLabel("3.0s", Colors.White, 26, outline: 5);
		timerLbl.HorizontalAlignment = HorizontalAlignment.Center;
		timerLbl.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
		timerLbl.OffsetTop = -44f;
		timerLbl.OffsetBottom = -9f;
		card.AddChild(timerLbl);

		return (card, fill, countLbl, timerLbl);
	}

	private void BuildBottomCenterCharacterDock()
	{
		// 5 ô thẻ nhân vật phóng lớn 166x166, căn cân đối tuyệt đối giữa Củ cải (trái) và 3 Vật phẩm (phải)
		var row = new HBoxContainer
		{
			Name = "CharacterDock",
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		row.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
		row.AnchorLeft = 0.5f;
		row.AnchorRight = 0.5f;
		row.OffsetLeft = -499f;
		row.OffsetRight = 379f;
		row.OffsetTop = -180f;
		row.OffsetBottom = -14f;
		row.AddThemeConstantOverride("separation", 12);
		_root.AddChild(row);

		for (int i = 0; i < _charSlots.Length; i++)
		{
			int slotIndex = i;
			var btn = new Button
			{
				Name = $"CharSlot{i}",
				CustomMinimumSize = new Vector2(166, 166),
				ClipContents = true,
				FocusMode = Control.FocusModeEnum.None
			};

			var body = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			body.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			btn.AddChild(body);

			var portrait = new TextureRect
			{
				Texture = TexAvatar,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			portrait.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			portrait.OffsetLeft = 16f;
			portrait.OffsetRight = -16f;
			portrait.OffsetTop = 26f;
			portrait.OffsetBottom = -38f;
			body.AddChild(portrait);

			var hotkey = MakeLabel((i + 1).ToString(), new Color(1f, 0.94f, 0.58f, 0.92f), 15, outline: 4);
			hotkey.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
			hotkey.OffsetLeft = 14f;
			hotkey.OffsetTop = 13f;
			body.AddChild(hotkey);

			var nameLbl = MakeLabel("", Colors.White, 16, outline: 4);
			nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
			nameLbl.ClipText = true;
			nameLbl.SetAnchorsPreset(Control.LayoutPreset.TopWide);
			nameLbl.OffsetLeft = 28f;
			nameLbl.OffsetRight = -12f;
			nameLbl.OffsetTop = 13f;
			nameLbl.OffsetBottom = 36f;
			body.AddChild(nameLbl);

			var innerShade = new Control
			{
				ClipContents = true,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			innerShade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			innerShade.OffsetLeft = 11f;
			innerShade.OffsetRight = -11f;
			innerShade.OffsetTop = 11f;
			innerShade.OffsetBottom = -11f;
			body.AddChild(innerShade);

			var dimOverlay = new ColorRect
			{
				Visible = false,
				Color = new Color(0.06f, 0.04f, 0.08f, 0.44f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			dimOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			innerShade.AddChild(dimOverlay);

			var cdFill = new ColorRect
			{
				Visible = false,
				Color = new Color(0.04f, 0.03f, 0.08f, 0.66f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			cdFill.AnchorLeft = 0f;
			cdFill.AnchorRight = 1f;
			cdFill.AnchorTop = 0f;
			cdFill.AnchorBottom = 1f;
			innerShade.AddChild(cdFill);

			// Giá Củ cải nằm gọn giữa dải cuộn giấy vẽ sẵn dưới đáy khung tre
			var costRow = new HBoxContainer
			{
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			costRow.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
			costRow.OffsetLeft = 34f;
			costRow.OffsetRight = -34f;
			costRow.OffsetTop = -35f;
			costRow.OffsetBottom = -5f;
			costRow.AddThemeConstantOverride("separation", 4);
			body.AddChild(costRow);

			var cdLabel = MakeLabel("3s", new Color(1f, 0.94f, 0.48f, 1f), 36, outline: 5);
			cdLabel.Visible = false;
			cdLabel.HorizontalAlignment = HorizontalAlignment.Center;
			cdLabel.VerticalAlignment = VerticalAlignment.Center;
			cdLabel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			body.AddChild(cdLabel);

			btn.Pressed += () => CharacterSlotPressed?.Invoke(slotIndex);
			UIButtonHelper.AttachBounceEffect(btn, 0.94f);
			row.AddChild(btn);

			_charSlots[i] = new CharSlotWidgets
			{
				RootBtn = btn,
				Portrait = portrait,
				NameLabel = nameLbl,
				HotkeyLabel = hotkey,
				CostRow = costRow,
				DimOverlay = dimOverlay,
				CooldownFill = cdFill,
				CooldownLabel = cdLabel
			};
		}
	}

	private void BuildBottomRightUpgradeAndItems()
	{
		// Khay Nâng cấp 4 nhánh phóng lớn (1100x336), căn giữa gọn bên trên thanh dưới và chừa lề trong dày để KHÔNG đè viền tre xanh
		_upgradeDrawer = new PanelContainer
		{
			Name = "UpgradeDrawer",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_upgradeDrawer.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
		_upgradeDrawer.AnchorLeft = 0.5f;
		_upgradeDrawer.AnchorRight = 0.5f;
		_upgradeDrawer.OffsetLeft = -550f;
		_upgradeDrawer.OffsetRight = 550f;
		_upgradeDrawer.OffsetTop = -626f;
		_upgradeDrawer.OffsetBottom = -290f;
		_upgradeDrawer.AddThemeStyleboxOverride("panel", MakeNinePatchBox(
			TexUpgradeDrawerFrame, marginH: 38, marginV: 36, padH: 36, padV: 32));
		_root.AddChild(_upgradeDrawer);

		var drawerVBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		drawerVBox.AddThemeConstantOverride("separation", 12);
		_upgradeDrawer.AddChild(drawerVBox);

		var drawerHead = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		drawerVBox.AddChild(drawerHead);
		var dTitle = MakeLabel("Nâng Cấp Phiên Chợ", new Color(0.32f, 0.14f, 0.04f, 1f), 28, outline: 0);
		dTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		dTitle.VerticalAlignment = VerticalAlignment.Center;
		drawerHead.AddChild(dTitle);

		var closeDrawerBtn = new TextureButton
		{
			Name = "CloseUpgradeDrawerBtn",
			TextureNormal = TexBtnCloseNormal,
			TextureHover = null,
			TexturePressed = TexBtnClosePressed ?? TexBtnCloseNormal,
			TextureFocused = null,
			IgnoreTextureSize = true,
			StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
			CustomMinimumSize = new Vector2(46, 46),
			FocusMode = Control.FocusModeEnum.None
		};
		closeDrawerBtn.Pressed += () => ToggleUpgradeDrawer(false);
		UIButtonHelper.AttachBounceEffect(closeDrawerBtn, 0.90f);
		drawerHead.AddChild(closeDrawerBtn);

		var cardsRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		cardsRow.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
		cardsRow.AddThemeConstantOverride("separation", 14);
		drawerVBox.AddChild(cardsRow);

		string[] defaultIds = { "garden", "market", "craft", "sale" };
		for (int i = 0; i < 4; i++)
		{
			var cardWidget = CreateUpgradeCard(defaultIds[i]);
			_upgradeCards.Add(cardWidget);
			cardsRow.AddChild(cardWidget.RootBtn);
		}

		// Cột góc dưới phải: Nút Nâng cấp lớn (384x98) + 3 huy chương Vật phẩm lớn (140x140) thẳng hàng đáy
		var rightCol = new VBoxContainer
		{
			Name = "RightActionColumn",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		rightCol.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
		rightCol.OffsetLeft = -464f;
		rightCol.OffsetRight = -20f;
		rightCol.OffsetTop = -268f;
		rightCol.OffsetBottom = -14f;
		rightCol.AddThemeConstantOverride("separation", 10);
		_root.AddChild(rightCol);

		// Nút Nâng cấp giữ tỉ lệ chuẩn với btn_upgrade_normal.png (974x261 ~ 3.73:1 -> 384x98)
		_upgradeToggleBtn = new Button
		{
			Name = "UpgradeBtn",
			CustomMinimumSize = new Vector2(384, 98),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
			FocusMode = Control.FocusModeEnum.None,
			TooltipText = "Mở bảng Nâng cấp (phím U)"
		};
		StyleBox upNormal = MakeTexBox(TexBtnUpgradeNormal);
		StyleBox upPressed = MakeTexBox(TexBtnUpgradePressed ?? TexBtnUpgradeNormal);
		UIButtonHelper.AttachBounceEffect(_upgradeToggleBtn, 0.95f);
		ApplyNoHoverStyles(_upgradeToggleBtn, upNormal, upPressed);

		// Chữ "Nâng cấp" lớn rõ, căn gọn bên phải mũi tên vàng có sẵn trên nút
		var upTitle = MakeLabel("Nâng cấp", new Color(0.30f, 0.13f, 0.03f, 1f), 34, outline: 0);
		upTitle.HorizontalAlignment = HorizontalAlignment.Center;
		upTitle.VerticalAlignment = VerticalAlignment.Center;
		upTitle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		upTitle.OffsetLeft = 94f;
		upTitle.OffsetRight = -24f;
		upTitle.OffsetTop = 2f;
		upTitle.OffsetBottom = -8f;
		_upgradeToggleBtn.AddChild(upTitle);

		_upgradeAlertDot = new Panel
		{
			Visible = false,
			CustomMinimumSize = new Vector2(20, 20),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_upgradeAlertDot.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		_upgradeAlertDot.OffsetLeft = -16f;
		_upgradeAlertDot.OffsetTop = -4f;
		_upgradeAlertDot.OffsetRight = 4f;
		_upgradeAlertDot.OffsetBottom = 16f;
		_upgradeAlertDot.AddThemeStyleboxOverride("panel", MakeFlatBox(new Color(0.18f, 0.92f, 0.42f, 1f), Colors.White, 2, 10, 0, 0));
		_upgradeToggleBtn.AddChild(_upgradeAlertDot);

		_upgradeToggleBtn.Pressed += () => ToggleUpgradeDrawer(!_upgradeDrawerOpen);
		rightCol.AddChild(_upgradeToggleBtn);

		// 3 huy chương Vật phẩm phóng lớn (140x140) đứng thoáng trực tiếp
		var itemRow = new HBoxContainer
		{
			Name = "ItemRow",
			Alignment = BoxContainer.AlignmentMode.End,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		itemRow.AddThemeConstantOverride("separation", 12);
		rightCol.AddChild(itemRow);

		string[] hotkeys = { "Q", "W", "E" };
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			int idx = i;
			var btn = new Button
			{
				Name = $"ItemSlot{i}",
				CustomMinimumSize = new Vector2(140, 140),
				FocusMode = Control.FocusModeEnum.None,
				TooltipText = $"Dùng vật phẩm ô {i + 1} (phím {hotkeys[i]})"
			};

			var body = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			body.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			btn.AddChild(body);

			var iconRect = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			iconRect.SetAnchorsPreset(Control.LayoutPreset.Center);
			iconRect.OffsetLeft = -52f;
			iconRect.OffsetTop = -60f;
			iconRect.OffsetRight = 52f;
			iconRect.OffsetBottom = 44f;
			body.AddChild(iconRect);

			var activeGlow = new Panel
			{
				Visible = false,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			activeGlow.SetAnchorsPreset(Control.LayoutPreset.Center);
			activeGlow.OffsetLeft = -53f;
			activeGlow.OffsetTop = -61f;
			activeGlow.OffsetRight = 53f;
			activeGlow.OffsetBottom = 45f;
			activeGlow.AddThemeStyleboxOverride("panel", MakeFlatBox(Colors.Transparent, new Color(1f, 0.90f, 0.28f, 1f), 4, 54, 0, 0));
			body.AddChild(activeGlow);

			var cdOverlay = new Panel
			{
				Visible = false,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			cdOverlay.SetAnchorsPreset(Control.LayoutPreset.Center);
			cdOverlay.OffsetLeft = -51f;
			cdOverlay.OffsetTop = -59f;
			cdOverlay.OffsetRight = 51f;
			cdOverlay.OffsetBottom = 43f;
			body.AddChild(cdOverlay);

			var usesLbl = MakeLabel("2/2", new Color(0.76f, 0.98f, 0.80f, 0.98f), 16, outline: 4);
			usesLbl.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
			usesLbl.OffsetLeft = 4f;
			usesLbl.OffsetTop = 2f;
			body.AddChild(usesLbl);

			var qtyLbl = MakeLabel("x3", Colors.White, 22, outline: 5);
			qtyLbl.HorizontalAlignment = HorizontalAlignment.Right;
			qtyLbl.SetAnchorsPreset(Control.LayoutPreset.TopRight);
			qtyLbl.OffsetLeft = -62f;
			qtyLbl.OffsetRight = -4f;
			qtyLbl.OffsetTop = 0f;
			body.AddChild(qtyLbl);

			var nameLbl = MakeLabel("Trống", Colors.White, 17, outline: 4);
			nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
			nameLbl.ClipText = true;
			nameLbl.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
			nameLbl.OffsetLeft = 2f;
			nameLbl.OffsetRight = -2f;
			nameLbl.OffsetTop = -26f;
			nameLbl.OffsetBottom = -1f;
			body.AddChild(nameLbl);

			var cdLbl = MakeLabel("", Colors.White, 28, outline: 5);
			cdLbl.Visible = false;
			cdLbl.HorizontalAlignment = HorizontalAlignment.Center;
			cdLbl.VerticalAlignment = VerticalAlignment.Center;
			cdLbl.SetAnchorsPreset(Control.LayoutPreset.Center);
			cdLbl.OffsetLeft = -52f;
			cdLbl.OffsetTop = -60f;
			cdLbl.OffsetRight = 52f;
			cdLbl.OffsetBottom = 44f;
			body.AddChild(cdLbl);

			btn.Pressed += () => ItemSlotPressed?.Invoke(idx);
			UIButtonHelper.AttachBounceEffect(btn, 0.94f);
			ApplyItemSlotStyle(btn);
			itemRow.AddChild(btn);

			_itemSlots[i] = new ItemSlotWidgets
			{
				RootBtn = btn,
				IconRect = iconRect,
				QtyLabel = qtyLbl,
				UsesLabel = usesLbl,
				NameLabel = nameLbl,
				CooldownOverlay = cdOverlay,
				CooldownLabel = cdLbl,
				ActiveGlowBorder = activeGlow
			};
		}
	}

	private UpgradeCardWidgets CreateUpgradeCard(string id)
	{
		var btn = new Button
		{
			CustomMinimumSize = new Vector2(240, 212),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			ClipContents = true,
			FocusMode = Control.FocusModeEnum.None
		};

		var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vbox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		vbox.OffsetLeft = 16f;
		vbox.OffsetRight = -16f;
		vbox.OffsetTop = 14f;
		vbox.OffsetBottom = -13f;
		vbox.AddThemeConstantOverride("separation", 6);
		btn.AddChild(vbox);

		var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		topRow.AddThemeConstantOverride("separation", 10);
		vbox.AddChild(topRow);

		var iconRect = new TextureRect
		{
			CustomMinimumSize = new Vector2(76, 76),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		topRow.AddChild(iconRect);

		var headerCol = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		headerCol.AddThemeConstantOverride("separation", 2);
		topRow.AddChild(headerCol);

		var titleLbl = MakeLabel("Nâng cấp", new Color(0.28f, 0.13f, 0.04f, 1f), 20, outline: 0);
		titleLbl.ClipText = true;
		headerCol.AddChild(titleLbl);

		var levelLbl = MakeLabel("Lv 0/4", new Color(0.14f, 0.50f, 0.24f, 1f), 17, outline: 0);
		headerCol.AddChild(levelLbl);

		var effectLbl = MakeLabel("+16% tốc sinh", new Color(0.36f, 0.22f, 0.11f, 0.96f), 16, outline: 0);
		effectLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		effectLbl.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
		vbox.AddChild(effectLbl);

		// Giá gọn gàng, to rõ: số + icon Tiền Lẻ
		var priceRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		priceRow.AddThemeConstantOverride("separation", 6);
		vbox.AddChild(priceRow);

		var priceLbl = MakeLabel("50", new Color(0.56f, 0.24f, 0.02f, 1f), 24, outline: 0);
		priceRow.AddChild(priceLbl);

		var priceIcon = new TextureRect
		{
			Texture = TexCashTienLe,
			CustomMinimumSize = new Vector2(30, 30),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		priceRow.AddChild(priceIcon);

		var cdMask = new ColorRect
		{
			Visible = false,
			Color = new Color(0.10f, 0.06f, 0.04f, 0.45f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		cdMask.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		cdMask.OffsetLeft = 8f;
		cdMask.OffsetRight = -8f;
		cdMask.OffsetTop = 8f;
		cdMask.OffsetBottom = -8f;
		btn.AddChild(cdMask);

		var widget = new UpgradeCardWidgets
		{
			Id = id,
			RootBtn = btn,
			IconRect = iconRect,
			TitleLabel = titleLbl,
			LevelLabel = levelLbl,
			EffectLabel = effectLbl,
			PriceLabel = priceLbl,
			PriceIcon = priceIcon,
			CooldownMask = cdMask
		};

		btn.Pressed += () => UpgradePressed?.Invoke(widget.Id);
		UIButtonHelper.AttachBounceEffect(btn, 0.95f);
		return widget;
	}

	private void BuildPauseModal()
	{
		_pauseModal = new Control
		{
			Name = "PauseModal",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_pauseModal.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(_pauseModal);

		var backdrop = new ColorRect
		{
			Color = new Color(0.05f, 0.03f, 0.02f, 0.66f),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_pauseModal.AddChild(backdrop);

		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_pauseModal.AddChild(center);

		// Khung Modal Tạm dừng phóng lớn chuẩn tay bấm điện thoại (620x456)
		var modalWrap = new Control
		{
			CustomMinimumSize = new Vector2(620, 456),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		center.AddChild(modalWrap);

		var modalBg = new TextureRect
		{
			Texture = TexModalForm,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		modalBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		modalWrap.AddChild(modalBg);

		var title = MakeLabel("Tạm dừng", Colors.White, 28, outline: 4);
		title.HorizontalAlignment = HorizontalAlignment.Center;
		title.VerticalAlignment = VerticalAlignment.Center;
		title.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		title.OffsetTop = 4f;
		title.OffsetBottom = 58f;
		modalWrap.AddChild(title);

		var closeBtn = new TextureButton
		{
			TextureNormal = TexBtnCloseNormal,
			TextureHover = null,
			TexturePressed = TexBtnClosePressed ?? TexBtnCloseNormal,
			TextureFocused = null,
			IgnoreTextureSize = true,
			StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
			FocusMode = Control.FocusModeEnum.None
		};
		closeBtn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		closeBtn.OffsetLeft = -62f;
		closeBtn.OffsetRight = -12f;
		closeBtn.OffsetTop = 12f;
		closeBtn.OffsetBottom = 62f;
		closeBtn.Pressed += () => TogglePauseModal(false);
		UIButtonHelper.AttachBounceEffect(closeBtn, 0.90f);
		modalWrap.AddChild(closeBtn);

		var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		col.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		col.OffsetLeft = 66f;
		col.OffsetRight = -66f;
		col.OffsetTop = 84f;
		col.OffsetBottom = -34f;
		col.Alignment = BoxContainer.AlignmentMode.Center;
		col.AddThemeConstantOverride("separation", 14);
		modalWrap.AddChild(col);

		col.AddChild(MakeModalActionBtn("Tiếp tục chiến đấu", TexBtnGreen, () => TogglePauseModal(false)));

		_soundToggleBtn = MakeModalActionBtn("Âm thanh: Đang bật", TexBtnWood, () =>
		{
			_soundMuted = !_soundMuted;
			AudioServer.SetBusMute(0, _soundMuted);
			_soundToggleBtn.Text = _soundMuted ? "Âm thanh: Đang tắt" : "Âm thanh: Đang bật";
		});
		col.AddChild(_soundToggleBtn);

		col.AddChild(MakeModalActionBtn("Chơi lại trận", TexBtnAmber, () =>
		{
			TogglePauseModal(false);
			RestartRequested?.Invoke();
		}));

		col.AddChild(MakeModalActionBtn("Thoát về Sảnh", TexBtnRed, () =>
		{
			TogglePauseModal(false);
			ExitToLobbyRequested?.Invoke();
		}));
	}

	private void BuildResultModal()
	{
		_resultModal = new Control
		{
			Name = "ResultModal",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_resultModal.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(_resultModal);

		var backdrop = new ColorRect
		{
			Color = new Color(0.05f, 0.03f, 0.02f, 0.72f),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_resultModal.AddChild(backdrop);

		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_resultModal.AddChild(center);

		// Khung Modal Kết quả lớn rõ (680x464)
		var modalWrap = new Control
		{
			CustomMinimumSize = new Vector2(680, 464),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		center.AddChild(modalWrap);

		var modalBg = new TextureRect
		{
			Texture = TexModalForm,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		modalBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		modalWrap.AddChild(modalBg);

		_resultTitleLabel = MakeLabel("Chiến thắng!", new Color(1f, 0.92f, 0.36f, 1f), 30, outline: 5);
		_resultTitleLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_resultTitleLabel.VerticalAlignment = VerticalAlignment.Center;
		_resultTitleLabel.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		_resultTitleLabel.OffsetTop = 4f;
		_resultTitleLabel.OffsetBottom = 60f;
		modalWrap.AddChild(_resultTitleLabel);

		var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		col.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		col.OffsetLeft = 52f;
		col.OffsetRight = -52f;
		col.OffsetTop = 88f;
		col.OffsetBottom = -38f;
		col.Alignment = BoxContainer.AlignmentMode.Center;
		col.AddThemeConstantOverride("separation", 18);
		modalWrap.AddChild(col);

		_resultSubtitleLabel = MakeLabel("Bạn đã chiếm trọn phiên chợ!", new Color(0.32f, 0.14f, 0.04f, 1f), 24, outline: 0);
		_resultSubtitleLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_resultSubtitleLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		col.AddChild(_resultSubtitleLabel);

		var statsPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		statsPanel.AddThemeStyleboxOverride("panel", MakeNinePatchBox(
			TexCardParchmentFrame, marginH: 22, marginV: 20, padH: 22, padV: 16,
			modulate: new Color(0.96f, 0.93f, 0.88f, 1f)));
		col.AddChild(statsPanel);

		_resultStatsLabel = MakeLabel("", new Color(0.30f, 0.16f, 0.06f, 1f), 20, outline: 0);
		_resultStatsLabel.HorizontalAlignment = HorizontalAlignment.Center;
		statsPanel.AddChild(_resultStatsLabel);

		var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		btnRow.AddThemeConstantOverride("separation", 20);
		col.AddChild(btnRow);

		var replayBtn = MakeModalActionBtn("Đấu lại", TexBtnGreen, () =>
		{
			_resultModal.Visible = false;
			RestartRequested?.Invoke();
		});
		replayBtn.CustomMinimumSize = new Vector2(240, 64);
		btnRow.AddChild(replayBtn);

		var lobbyBtn = MakeModalActionBtn("Về Sảnh", TexBtnAmber, () =>
		{
			_resultModal.Visible = false;
			ExitToLobbyRequested?.Invoke();
		});
		lobbyBtn.CustomMinimumSize = new Vector2(240, 64);
		btnRow.AddChild(lobbyBtn);
	}

	private Button MakeModalActionBtn(string text, Texture2D bgTex, Action onClick)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(0, 64),
			FocusMode = Control.FocusModeEnum.None
		};
		if (OrcishFont != null) btn.AddThemeFontOverride("font", OrcishFont);
		btn.AddThemeFontSizeOverride("font_size", 24);
		btn.AddThemeColorOverride("font_color", Colors.White);
		btn.AddThemeColorOverride("font_hover_color", Colors.White);
		btn.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
		btn.AddThemeColorOverride("font_pressed_color", Colors.White);
		btn.AddThemeColorOverride("font_focus_color", Colors.White);
		btn.AddThemeColorOverride("font_outline_color", new Color(0.10f, 0.05f, 0.02f, 0.90f));
		btn.AddThemeConstantOverride("outline_size", 4);

		StyleBox norm = MakeNinePatchBox(bgTex, marginH: 26, marginV: 14, padH: 20, padV: 10);
		StyleBox pressed = MakeNinePatchBox(bgTex, marginH: 26, marginV: 14, padH: 20, padV: 10,
			modulate: new Color(0.88f, 0.88f, 0.88f, 1f));
		UIButtonHelper.AttachBounceEffect(btn, 0.95f);
		ApplyNoHoverStyles(btn, norm, pressed);

		btn.Pressed += onClick;
		return btn;
	}

	private void AddCostPillItem(HBoxContainer row, int amount, Texture2D icon, Color textCol)
	{
		row.AddChild(MakeLabel(amount.ToString(), textCol, 20, outline: 0));
		if (icon != null)
		{
			row.AddChild(new TextureRect
			{
				Texture = icon,
				CustomMinimumSize = new Vector2(24, 24),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			});
		}
	}

	private static (Control wrapper, ProgressBar bar) MakeFramedHpBar(Color fillColor, bool fillEndToBegin)
	{
		var wrap = new Control
		{
			CustomMinimumSize = new Vector2(0, 42),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};

		var bar = new ProgressBar
		{
			ShowPercentage = false,
			MinValue = 0,
			MaxValue = 1500,
			Value = 1500,
			FillMode = fillEndToBegin ? (int)ProgressBar.FillModeEnum.EndToBegin : (int)ProgressBar.FillModeEnum.BeginToEnd,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		bar.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		bar.OffsetLeft = 12f;
		bar.OffsetRight = -12f;
		bar.OffsetTop = 7f;
		bar.OffsetBottom = -7f;
		bar.AddThemeStyleboxOverride("background", MakeFlatBox(new Color(0.10f, 0.06f, 0.04f, 0.86f), Colors.Transparent, 0, 5, 0, 0));
		bar.AddThemeStyleboxOverride("fill", MakeFlatBox(fillColor, fillColor.Lightened(0.24f), 1, 5, 0, 0));
		wrap.AddChild(bar);

		// Khung tre rỗng ruột phủ lên trên thanh máu
		var frameTex = new TextureRect
		{
			Texture = TexFrameHpBar,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		frameTex.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		wrap.AddChild(frameTex);

		return (wrap, bar);
	}

	private static void UpdateVerticalFill(ColorRect fill, float progress, Color tint)
	{
		if (fill == null) return;
		fill.AnchorTop = 1f - Mathf.Clamp(progress, 0f, 1f);
		fill.Color = tint;
	}

	private void PulseControl(Control ctrl, float scaleAmount = 1.08f)
	{
		if (ctrl == null || !IsInstanceValid(ctrl)) return;
		ctrl.PivotOffset = ctrl.Size * 0.5f;
		var tw = ctrl.CreateTween();
		tw.TweenProperty(ctrl, "scale", new Vector2(scaleAmount, scaleAmount), 0.08f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(ctrl, "scale", Vector2.One, 0.14f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
	}

	private Texture2D LoadCachedTex(string path)
	{
		if (string.IsNullOrEmpty(path)) return null;
		if (_texCache.TryGetValue(path, out var cached)) return cached;
		var loaded = GD.Load<Texture2D>(path);
		_texCache[path] = loaded;
		return loaded;
	}

	private static string ShortenCharacterName(string fullName)
	{
		if (string.IsNullOrEmpty(fullName)) return "";
		return fullName.Length <= 12 ? fullName : fullName[..11] + "…";
	}

	private static void ApplyNoHoverStyles(Button btn, StyleBox normal, StyleBox pressed = null, StyleBox disabled = null)
	{
		StyleBox pr = pressed ?? normal;
		StyleBox dis = disabled ?? normal;
		btn.AddThemeStyleboxOverride("normal", normal);
		btn.AddThemeStyleboxOverride("hover", normal);
		btn.AddThemeStyleboxOverride("pressed", pr);
		btn.AddThemeStyleboxOverride("hover_pressed", pr);
		btn.AddThemeStyleboxOverride("disabled", dis);
		btn.AddThemeStyleboxOverride("focus", EmptyStyle);
	}

	private static void ApplyCharSlotStyle(Button btn, bool ready, bool locked)
	{
		Texture2D tex = locked ? TexFrameDeployLocked : TexFrameDeployReady;
		StyleBox style = tex != null
			? MakeTexBox(tex, modulate: locked ? Colors.White : (ready ? Colors.White : new Color(0.84f, 0.82f, 0.86f, 0.96f)))
			: MakeFlatBox(new Color(0.24f, 0.20f, 0.34f, 0.88f), new Color(0.84f, 0.72f, 0.36f, 1f), 2, 12, 0, 0);
		ApplyNoHoverStyles(btn, style);
	}

	private static void ApplyItemSlotStyle(Button btn)
	{
		// Thuần huy chương tròn, KHÔNG nền vuông, KHÔNG hiệu ứng hover trên mobile
		ApplyNoHoverStyles(btn, EmptyStyle);
	}

	private static void ApplyUpgradeCardStyle(Button btn, bool affordable, bool maxed, bool isSkill)
	{
		Color tint = maxed
			? new Color(0.88f, 0.98f, 0.88f, 1f)
			: (isSkill
				? (affordable ? new Color(1.0f, 0.94f, 0.84f, 1f) : new Color(0.82f, 0.78f, 0.76f, 0.92f))
				: (affordable ? Colors.White : new Color(0.82f, 0.80f, 0.78f, 0.92f)));

		StyleBox norm = MakeNinePatchBox(TexCardParchmentFrame, marginH: 22, marginV: 20, padH: 0, padV: 0, modulate: tint);
		StyleBox pressed = MakeNinePatchBox(TexCardParchmentFrame, marginH: 22, marginV: 20, padH: 0, padV: 0,
			modulate: tint.Darkened(0.08f));
		ApplyNoHoverStyles(btn, norm, pressed);
	}

	private static StyleBox MakeNinePatchBox(Texture2D tex, float marginH, float marginV, float padH, float padV, Color? modulate = null)
	{
		if (tex == null) return EmptyStyle;
		return new StyleBoxTexture
		{
			Texture = tex,
			TextureMarginLeft = marginH,
			TextureMarginRight = marginH,
			TextureMarginTop = marginV,
			TextureMarginBottom = marginV,
			ContentMarginLeft = padH,
			ContentMarginRight = padH,
			ContentMarginTop = padV,
			ContentMarginBottom = padV,
			ModulateColor = modulate ?? Colors.White
		};
	}

	private static StyleBox MakeTexBox(Texture2D tex, Color? modulate = null)
	{
		if (tex == null) return EmptyStyle;
		return new StyleBoxTexture
		{
			Texture = tex,
			ModulateColor = modulate ?? Colors.White
		};
	}

	private static Label MakeLabel(string text, Color color, int fontSize, int outline)
	{
		var lbl = new Label
		{
			Text = text,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", fontSize);
		lbl.AddThemeColorOverride("font_color", color);
		if (outline > 0)
		{
			lbl.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.02f, 0.90f));
			lbl.AddThemeConstantOverride("outline_size", outline);
		}
		return lbl;
	}

	private static StyleBoxFlat MakeFlatBox(Color bg, Color borderColor, int border, int radius, float padH, float padV) => new()
	{
		BgColor = bg,
		BorderWidthLeft = border,
		BorderWidthTop = border,
		BorderWidthRight = border,
		BorderWidthBottom = border,
		BorderColor = borderColor,
		CornerRadiusTopLeft = radius,
		CornerRadiusTopRight = radius,
		CornerRadiusBottomRight = radius,
		CornerRadiusBottomLeft = radius,
		ContentMarginLeft = padH,
		ContentMarginRight = padH,
		ContentMarginTop = padV,
		ContentMarginBottom = padV
	};
}
