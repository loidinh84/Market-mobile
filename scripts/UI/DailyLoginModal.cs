using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Modal Điểm danh 14 ngày ngoài Sảnh Lobby.
/// Quà tăng dần giá trị theo từng ngày, có mốc đặc biệt Ngày 7 & Ngày 14.
/// Đồng bộ server qua ApiClient.ClaimDailyLoginAsync() và hỗ trợ fallback offline.
/// </summary>
public partial class DailyLoginModal : Control
{
	[Signal]
	public delegate void RewardClaimedEventHandler(int day, string rewardSummary);

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");
	private static readonly Texture2D TexSlotNormal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/slots/slot_inv_normal.png");
	private static readonly Texture2D TexSlotSelected = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/slots/slot_inv_selected.png");
	private static readonly Texture2D TexSlotMilestone = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/panels/slot_reward_box.png");
	private static readonly Texture2D TexCheckGreen = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/icon_check_green.png");

	private sealed class DayCardRefs
	{
		public int Day;
		public PanelContainer Root;
		public VBoxContainer ContentVBox;
		public PanelContainer DayTagPanel;
		public Label DayLabel;
		public TextureRect IconRect;
		public Label AmountLabel;
		public Control ClaimedVeil;
		public Control TodayBadge;
		public Button ClickBtn;
	}

	private ColorRect _backdrop;
	private Control _dialogFrame;
	private Button _closeBtn;
	private Label _progressLabel;
	private GridContainer _daysGrid;
	private TextureRect _previewIcon;
	private Label _selectedDayLabel;
	private Label _selectedRewardLabel;
	private Label _statusLabel;
	private Button _claimBtn;

	private PlayerDataManager _data;
	private readonly List<DayCardRefs> _cards = new();
	private int _inspectedDay = 1;
	private bool _isClaiming = false;
	private Tween _modalTween;
	private Tween _todayPulseTween;

	// Trạng thái nhấn giữ vật phẩm để hiện bảng mô tả chi tiết nổi (long-press tooltip)
	private const float HoldPopoverThresholdSec = 0.22f;
	private int _holdingDay = 0;
	private Control _holdingCardRoot;
	private float _holdElapsed = 0f;

	public Button GetTutorialClaimButton() => _claimBtn;
	public Button GetTutorialCloseButton() => _closeBtn;
	private bool _holdPopoverVisible = false;
	private bool _suppressNextClick = false;
	private PanelContainer _holdPopoverPanel;
	private TextureRect _holdPopoverIcon;
	private Label _holdPopoverTitle;
	private Label _holdPopoverReward;
	private Label _holdPopoverDesc;
	private Tween _holdPopoverTween;

	public override void _Ready()
	{
		_backdrop = GetNodeOrNull<ColorRect>("Backdrop");
		_dialogFrame = GetNodeOrNull<Control>("Center/DialogFrame");
		_closeBtn = GetNodeOrNull<Button>("Center/DialogFrame/CloseBtn");
		_progressLabel = GetNodeOrNull<Label>("Center/DialogFrame/ContentVBox/HeaderRow/ProgressBadge/ProgressLabel");
		_daysGrid = GetNodeOrNull<GridContainer>("Center/DialogFrame/ContentVBox/GridTray/DaysGrid");
		_previewIcon = GetNodeOrNull<TextureRect>("Center/DialogFrame/ContentVBox/FooterBar/FooterHBox/PreviewIconWrap/PreviewIcon");
		_selectedDayLabel = GetNodeOrNull<Label>("Center/DialogFrame/ContentVBox/FooterBar/FooterHBox/PreviewTextVBox/SelectedDayLabel");
		_selectedRewardLabel = GetNodeOrNull<Label>("Center/DialogFrame/ContentVBox/FooterBar/FooterHBox/PreviewTextVBox/SelectedRewardLabel");
		_statusLabel = GetNodeOrNull<Label>("Center/DialogFrame/ContentVBox/FooterBar/FooterHBox/PreviewTextVBox/StatusLabel");
		_claimBtn = GetNodeOrNull<Button>("Center/DialogFrame/ContentVBox/FooterBar/FooterHBox/ClaimBtn");

		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (_data != null)
		{
			_data.DailyLoginChanged += OnDailyLoginChanged;
		}

		if (_backdrop != null)
		{
			_backdrop.GuiInput += OnBackdropGuiInput;
		}
		if (_closeBtn != null)
		{
			AudioManager.SuppressAutoClick(_closeBtn);
			_closeBtn.Pressed += CloseModal;
		}
		if (_claimBtn != null)
		{
			_claimBtn.Pressed += OnClaimButtonPressed;
		}

		BuildDayCards();
		BuildHoldPopover();
		UIButtonHelper.AttachToAllButtons(this);
		Visible = false;
	}

	public override void _Process(double delta)
	{
		if (!Visible || _holdingDay <= 0 || _holdPopoverVisible) return;
		_holdElapsed += (float)delta;
		if (_holdElapsed >= HoldPopoverThresholdSec)
		{
			_holdPopoverVisible = true;
			_suppressNextClick = true;
			MobileUiHelper.HapticLight();
			ShowHoldPopover(_holdingDay, _holdingCardRoot);
		}
	}

	public override void _ExitTree()
	{
		_modalTween?.Kill();
		_todayPulseTween?.Kill();
		_holdPopoverTween?.Kill();
		if (_data != null)
		{
			_data.DailyLoginChanged -= OnDailyLoginChanged;
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!Visible) return;
		if (@event.IsActionPressed("ui_cancel"))
		{
			GetViewport().SetInputAsHandled();
			CloseModal();
		}
	}

	public void OpenModal()
	{
		_data ??= PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		_inspectedDay = _data != null ? _data.NextDailyLoginDay : 1;
		RefreshAll(customStatus: null, statusColor: null);

		Visible = true;
		_modalTween?.Kill();
		if (_backdrop != null) _backdrop.Color = new Color(0f, 0f, 0f, 0f);
		if (_dialogFrame != null)
		{
			_dialogFrame.PivotOffset = _dialogFrame.CustomMinimumSize * 0.5f;
			_dialogFrame.Scale = new Vector2(0.90f, 0.90f);
			_dialogFrame.Modulate = new Color(1f, 1f, 1f, 0f);
		}

		_modalTween = CreateTween().SetParallel(true);
		if (_backdrop != null)
		{
			_modalTween.TweenProperty(_backdrop, "color", new Color(0f, 0f, 0f, 0.68f), 0.18f);
		}
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", Vector2.One, 0.24f)
				.SetTrans(Tween.TransitionType.Back)
				.SetEase(Tween.EaseType.Out);
			_modalTween.TweenProperty(_dialogFrame, "modulate:a", 1f, 0.16f);
		}
	}

	public void CloseModal()
	{
		if (!Visible || _isClaiming) return;
		AudioManager.Instance?.PlayModalCloseSfx();
		CancelHoldPopover();
		_todayPulseTween?.Kill();
		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_backdrop != null)
		{
			_modalTween.TweenProperty(_backdrop, "color", new Color(0f, 0f, 0f, 0f), 0.14f);
		}
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", new Vector2(0.92f, 0.92f), 0.14f)
				.SetTrans(Tween.TransitionType.Quad)
				.SetEase(Tween.EaseType.In);
			_modalTween.TweenProperty(_dialogFrame, "modulate:a", 0f, 0.14f);
		}
		_modalTween.Finished += () =>
		{
			if (IsInstanceValid(this)) Visible = false;
		};
	}

	private void OnBackdropGuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
		{
			CloseModal();
		}
	}

	private void OnDailyLoginChanged(int claimedDays, bool canClaimToday)
	{
		if (!Visible) return;
		RefreshAll(customStatus: null, statusColor: null);
	}

	private void BuildDayCards()
	{
		if (_daysGrid == null) return;
		foreach (Node child in _daysGrid.GetChildren())
		{
			child.QueueFree();
		}
		_cards.Clear();

		foreach (var meta in DailyLoginCatalog.Days)
		{
			var card = new PanelContainer
			{
				Name = $"DayCard_{meta.Day:D2}",
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				SizeFlagsVertical = SizeFlags.ExpandFill,
				CustomMinimumSize = new Vector2(0, 236)
			};

			var wrapper = new Control
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				SizeFlagsVertical = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore
			};
			card.AddChild(wrapper);

			var vbox = new VBoxContainer
			{
				MouseFilter = MouseFilterEnum.Ignore
			};
			vbox.SetAnchorsPreset(LayoutPreset.FullRect);
			vbox.OffsetLeft = 8f;
			vbox.OffsetTop = 8f;
			vbox.OffsetRight = -8f;
			vbox.OffsetBottom = -12f;
			vbox.AddThemeConstantOverride("separation", 4);
			wrapper.AddChild(vbox);

			// Thanh tiêu đề ngày gọn ở trên cùng (không bị nút NHẬN NGAY đè lên)
			var dayTagPanel = new PanelContainer
			{
				MouseFilter = MouseFilterEnum.Ignore,
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			vbox.AddChild(dayTagPanel);

			var dayLabel = new Label
			{
				Text = meta.IsMilestone ? $"Mốc Ngày {meta.Day}" : $"Ngày {meta.Day}",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			dayLabel.AddThemeFontOverride("font", OrcishFont);
			dayLabel.AddThemeFontSizeOverride("font_size", meta.IsMilestone ? 24 : 23);
			dayLabel.AddThemeColorOverride("font_color", meta.IsMilestone ? new Color(1f, 0.96f, 0.72f) : new Color(0.95f, 0.98f, 1f));
			dayLabel.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.12f, 0.16f, 0.92f));
			dayLabel.AddThemeConstantOverride("outline_size", 3);
			dayTagPanel.AddChild(dayLabel);

			// Chỉ hiện hình vật phẩm (phóng lớn rõ nét) + số lượng; nhấn giữ để xem tên & mô tả chi tiết
			var iconCenter = new CenterContainer
			{
				SizeFlagsVertical = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore
			};
			vbox.AddChild(iconCenter);

			var iconRect = new TextureRect
			{
				CustomMinimumSize = meta.IsMilestone ? new Vector2(102, 102) : new Vector2(92, 92),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				Texture = ResourceLoader.Load<Texture2D>(meta.IconPath),
				Modulate = meta.IconTint,
				MouseFilter = MouseFilterEnum.Ignore
			};
			iconCenter.AddChild(iconRect);

			// Số lượng / giá trị phần thưởng
			var amountLabel = new Label
			{
				Text = meta.AmountLabel,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			amountLabel.AddThemeFontOverride("font", OrcishFont);
			amountLabel.AddThemeFontSizeOverride("font_size", meta.IsMilestone ? 24 : 28);
			amountLabel.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.48f));
			amountLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.10f, 0.14f, 0.95f));
			amountLabel.AddThemeConstantOverride("outline_size", 4);
			vbox.AddChild(amountLabel);

			// Nhãn "NHẬN NGAY" bo tròn mềm màu hổ phách hài hòa đặt gọn bên dưới (không sắt nhọn hay lấn át modal)
			var todayBadge = new PanelContainer
			{
				Visible = false,
				MouseFilter = MouseFilterEnum.Ignore
			};
			todayBadge.SetAnchorsPreset(LayoutPreset.BottomWide);
			todayBadge.OffsetLeft = 18f;
			todayBadge.OffsetRight = -18f;
			todayBadge.OffsetTop = -36f;
			todayBadge.OffsetBottom = -6f;
			todayBadge.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.78f, 0.42f, 0.08f, 0.94f),
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomRight = 14,
				CornerRadiusBottomLeft = 14,
				ContentMarginLeft = 8f,
				ContentMarginTop = 3f,
				ContentMarginRight = 8f,
				ContentMarginBottom = 3f
			});
			var todayLbl = new Label
			{
				Text = "NHẬN NGAY",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			todayLbl.AddThemeFontOverride("font", OrcishFont);
			todayLbl.AddThemeFontSizeOverride("font_size", 18);
			todayLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f));
			todayLbl.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.12f, 0.02f, 0.92f));
			todayLbl.AddThemeConstantOverride("outline_size", 3);
			todayBadge.AddChild(todayLbl);
			wrapper.AddChild(todayBadge);

			// Lớp phủ "Đã nhận" kèm dấu tích xanh
			var claimedVeil = new ColorRect
			{
				Visible = false,
				Color = new Color(0.02f, 0.11f, 0.14f, 0.56f),
				MouseFilter = MouseFilterEnum.Ignore
			};
			claimedVeil.SetAnchorsPreset(LayoutPreset.FullRect);
			var veilCenter = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
			veilCenter.SetAnchorsPreset(LayoutPreset.FullRect);
			var veilVBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			veilVBox.AddThemeConstantOverride("separation", 4);
			var checkIcon = new TextureRect
			{
				CustomMinimumSize = new Vector2(62, 62),
				Texture = TexCheckGreen,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			var claimedLbl = new Label
			{
				Text = "Đã nhận",
				HorizontalAlignment = HorizontalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			claimedLbl.AddThemeFontOverride("font", OrcishFont);
			claimedLbl.AddThemeFontSizeOverride("font_size", 24);
			claimedLbl.AddThemeColorOverride("font_color", new Color(0.68f, 1f, 0.78f));
			claimedLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.14f, 0.08f, 0.95f));
			claimedLbl.AddThemeConstantOverride("outline_size", 3);
			veilVBox.AddChild(checkIcon);
			veilVBox.AddChild(claimedLbl);
			veilCenter.AddChild(veilVBox);
			claimedVeil.AddChild(veilCenter);
			wrapper.AddChild(claimedVeil);

			// Nút bấm toàn bộ ô ngày
			var clickBtn = new Button
			{
				Flat = true,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			clickBtn.SetAnchorsPreset(LayoutPreset.FullRect);
			var emptyStyle = new StyleBoxEmpty();
			clickBtn.AddThemeStyleboxOverride("normal", emptyStyle);
			clickBtn.AddThemeStyleboxOverride("hover", emptyStyle);
			clickBtn.AddThemeStyleboxOverride("pressed", emptyStyle);
			clickBtn.AddThemeStyleboxOverride("focus", emptyStyle);
			int capturedDay = meta.Day;
			clickBtn.ButtonDown += () => BeginCardHold(capturedDay, card);
			clickBtn.ButtonUp += EndCardHold;
			clickBtn.MouseExited += CancelHoldPopover;
			clickBtn.Pressed += () => OnDayCardPressed(capturedDay);
			wrapper.AddChild(clickBtn);

			_daysGrid.AddChild(card);
			_cards.Add(new DayCardRefs
			{
				Day = meta.Day,
				Root = card,
				ContentVBox = vbox,
				DayTagPanel = dayTagPanel,
				DayLabel = dayLabel,
				IconRect = iconRect,
				AmountLabel = amountLabel,
				ClaimedVeil = claimedVeil,
				TodayBadge = todayBadge,
				ClickBtn = clickBtn
			});
		}
	}

	private void RefreshAll(string customStatus, Color? statusColor)
	{
		int claimedDays = _data?.DailyLoginClaimedDays ?? 0;
		bool canClaimToday = _data?.CanClaimDailyLoginToday ?? true;
		int nextDay = _data?.NextDailyLoginDay ?? 1;

		if (_progressLabel != null)
		{
			_progressLabel.Text = $"Đã nhận: {claimedDays} / {DailyLoginCatalog.TotalDays} ngày";
		}

		_todayPulseTween?.Kill();

		foreach (var card in _cards)
		{
			var meta = DailyLoginCatalog.GetDay(card.Day);
			bool isClaimed = card.Day <= claimedDays;
			bool isClaimableNow = canClaimToday && card.Day == nextDay;
			bool isInspected = card.Day == _inspectedDay;

			card.ClaimedVeil.Visible = isClaimed;
			card.TodayBadge.Visible = isClaimableNow;
			card.Root.Scale = Vector2.One;
			// Lề trong thoáng để chữ Ngày X & số lượng nằm gọn hẳn bên trong lòng thẻ (không đụng mép xanh dưới)
			if (card.ContentVBox != null)
			{
				card.ContentVBox.OffsetLeft = 12f;
				card.ContentVBox.OffsetRight = -12f;
				card.ContentVBox.OffsetTop = 16f;
				card.ContentVBox.OffsetBottom = isClaimableNow ? -44f : -22f;
			}
			card.IconRect.CustomMinimumSize = isClaimableNow
				? new Vector2(78, 78)
				: (meta.IsMilestone ? new Vector2(92, 92) : new Vector2(86, 86));

			// Bỏ khung nền tối sau chữ "Ngày X" để không bị lệch với lòng khung card — đặt chữ trực tiếp sắc nét
			card.DayTagPanel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

			if (isClaimableNow)
			{
				card.Root.AddThemeStyleboxOverride("panel", CreateSlotStyle(TexSlotSelected, new Color(1.04f, 1.02f, 0.96f)));
				card.DayLabel.AddThemeColorOverride("font_color", new Color(0.32f, 0.14f, 0.02f));
				card.DayLabel.AddThemeColorOverride("font_outline_color", new Color(1f, 0.94f, 0.72f, 0.85f));
				card.AmountLabel.AddThemeColorOverride("font_color", new Color(0.28f, 0.12f, 0.02f));
				card.AmountLabel.AddThemeColorOverride("font_outline_color", new Color(1f, 0.95f, 0.78f, 0.85f));

				card.Root.PivotOffset = new Vector2(88f, 106f);
				_todayPulseTween = CreateTween().SetLoops();
				_todayPulseTween.TweenProperty(card.Root, "scale", new Vector2(1.025f, 1.025f), 0.65f)
					.SetTrans(Tween.TransitionType.Sine)
					.SetEase(Tween.EaseType.InOut);
				_todayPulseTween.TweenProperty(card.Root, "scale", Vector2.One, 0.65f)
					.SetTrans(Tween.TransitionType.Sine)
					.SetEase(Tween.EaseType.InOut);
			}
			else if (meta.IsMilestone)
			{
				Color tint = isClaimed
					? new Color(0.75f, 0.78f, 0.80f)
					: (isInspected ? new Color(1.08f, 1.05f, 0.95f) : Colors.White);
				card.Root.AddThemeStyleboxOverride("panel", CreateSlotStyle(TexSlotMilestone ?? TexSlotSelected, tint));
				card.DayLabel.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.44f));
				card.DayLabel.AddThemeColorOverride("font_outline_color", new Color(0.24f, 0.08f, 0.02f, 0.94f));
				card.AmountLabel.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.52f));
				card.AmountLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.10f, 0.14f, 0.95f));
			}
			else
			{
				Color tint = isClaimed
					? new Color(0.74f, 0.80f, 0.82f)
					: (isInspected ? new Color(1.08f, 1.08f, 1.02f) : Colors.White);
				card.Root.AddThemeStyleboxOverride("panel", CreateSlotStyle(isInspected ? TexSlotSelected : TexSlotNormal, tint));
				bool onGoldBg = isInspected;
				card.DayLabel.AddThemeColorOverride("font_color", onGoldBg ? new Color(0.30f, 0.14f, 0.03f) : new Color(0.92f, 0.98f, 1f));
				card.DayLabel.AddThemeColorOverride("font_outline_color", onGoldBg ? new Color(1f, 0.94f, 0.74f, 0.85f) : new Color(0.03f, 0.10f, 0.14f, 0.92f));
				card.AmountLabel.AddThemeColorOverride("font_color", onGoldBg ? new Color(0.28f, 0.12f, 0.02f) : new Color(1f, 0.92f, 0.50f));
				card.AmountLabel.AddThemeColorOverride("font_outline_color", onGoldBg ? new Color(1f, 0.94f, 0.74f, 0.85f) : new Color(0.03f, 0.10f, 0.14f, 0.94f));
			}
		}

		// Cập nhật thanh xem chi tiết phía dưới
		var inspectedMeta = DailyLoginCatalog.GetDay(_inspectedDay);
		if (_previewIcon != null)
		{
			_previewIcon.Texture = ResourceLoader.Load<Texture2D>(inspectedMeta.IconPath);
			_previewIcon.Modulate = inspectedMeta.IconTint;
		}
		if (_selectedDayLabel != null)
		{
			string tagSuffix = inspectedMeta.IsMilestone ? $" [{inspectedMeta.MilestoneTag}]" : string.Empty;
			_selectedDayLabel.Text = $"Ngày {inspectedMeta.Day} · {inspectedMeta.Title}{tagSuffix}";
		}
		if (_selectedRewardLabel != null)
		{
			_selectedRewardLabel.Text = $"Phần thưởng: {inspectedMeta.DetailText}";
		}

		if (_statusLabel != null)
		{
			if (!string.IsNullOrWhiteSpace(customStatus))
			{
				_statusLabel.Text = customStatus;
				_statusLabel.AddThemeColorOverride("font_color", statusColor ?? new Color(0.58f, 0.98f, 0.76f));
			}
			else if (claimedDays >= DailyLoginCatalog.TotalDays)
			{
				_statusLabel.Text = "Chúc mừng! Bạn đã nhận trọn bộ 14 ngày quà đăng nhập!";
				_statusLabel.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.48f));
			}
			else if (canClaimToday)
			{
				_statusLabel.Text = _inspectedDay == nextDay
					? $"Bấm \"Nhận quà Ngày {nextDay}\" để nhận thưởng hôm nay!"
					: $"Đang xem trước Ngày {_inspectedDay} · Hôm nay nhận được quà Ngày {nextDay}!";
				_statusLabel.AddThemeColorOverride("font_color", new Color(0.58f, 0.96f, 0.78f));
			}
			else
			{
				_statusLabel.Text = $"Hôm nay bạn đã điểm danh xong! Quay lại ngày mai để nhận quà Ngày {nextDay}.";
				_statusLabel.AddThemeColorOverride("font_color", new Color(0.86f, 0.92f, 0.95f));
			}
		}

		if (_claimBtn != null)
		{
			if (_isClaiming)
			{
				_claimBtn.Disabled = true;
				_claimBtn.Text = "Đang nhận quà...";
			}
			else if (claimedDays >= DailyLoginCatalog.TotalDays)
			{
				_claimBtn.Disabled = true;
				_claimBtn.Text = "Đã hoàn thành 14 ngày";
			}
			else if (canClaimToday)
			{
				_claimBtn.Disabled = false;
				_claimBtn.Text = $"Nhận quà Ngày {nextDay}";
			}
			else
			{
				_claimBtn.Disabled = true;
				_claimBtn.Text = "Hôm nay đã nhận";
			}
		}
	}

	private void OnDayCardPressed(int day)
	{
		if (_suppressNextClick)
		{
			_suppressNextClick = false;
			return;
		}
		if (_isClaiming) return;
		_inspectedDay = day;

		bool canClaimToday = _data?.CanClaimDailyLoginToday ?? false;
		int nextDay = _data?.NextDailyLoginDay ?? 1;
		if (canClaimToday && day == nextDay)
		{
			_ = ClaimTodayAsync();
			return;
		}

		RefreshAll(customStatus: null, statusColor: null);
	}

	private void BuildHoldPopover()
	{
		if (_dialogFrame == null) return;
		_holdPopoverPanel = new PanelContainer
		{
			Name = "ItemHoldPopover",
			Visible = false,
			ZIndex = 30,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_holdPopoverPanel.AddThemeStyleboxOverride("panel", MobileUiHelper.CreateSoftFrostedStyle(
			new Color(0.02f, 0.10f, 0.14f, 0.94f), padH: 22f, padV: 16f, radius: 20));
		_dialogFrame.AddChild(_holdPopoverPanel);

		var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		hbox.AddThemeConstantOverride("separation", 16);
		_holdPopoverPanel.AddChild(hbox);

		_holdPopoverIcon = new TextureRect
		{
			CustomMinimumSize = new Vector2(72, 72),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		hbox.AddChild(_holdPopoverIcon);

		var textCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
		textCol.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(textCol);

		_holdPopoverTitle = new Label { MouseFilter = MouseFilterEnum.Ignore };
		_holdPopoverTitle.AddThemeFontOverride("font", OrcishFont);
		_holdPopoverTitle.AddThemeFontSizeOverride("font_size", 26);
		_holdPopoverTitle.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.54f, 1f));
		textCol.AddChild(_holdPopoverTitle);

		_holdPopoverReward = new Label { MouseFilter = MouseFilterEnum.Ignore };
		_holdPopoverReward.AddThemeFontOverride("font", OrcishFont);
		_holdPopoverReward.AddThemeFontSizeOverride("font_size", 23);
		_holdPopoverReward.AddThemeColorOverride("font_color", new Color(0.56f, 0.98f, 0.74f, 1f));
		textCol.AddChild(_holdPopoverReward);

		_holdPopoverDesc = new Label
		{
			CustomMinimumSize = new Vector2(360, 0),
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_holdPopoverDesc.AddThemeFontOverride("font", OrcishFont);
		_holdPopoverDesc.AddThemeFontSizeOverride("font_size", 21);
		_holdPopoverDesc.AddThemeColorOverride("font_color", new Color(0.88f, 0.96f, 0.97f, 0.94f));
		textCol.AddChild(_holdPopoverDesc);
	}

	private void BeginCardHold(int day, Control cardRoot)
	{
		_holdingDay = day;
		_holdingCardRoot = cardRoot;
		_holdElapsed = 0f;
		_holdPopoverVisible = false;
		_suppressNextClick = false;
	}

	private void EndCardHold()
	{
		_holdingDay = 0;
		_holdingCardRoot = null;
		_holdElapsed = 0f;
		if (_holdPopoverVisible)
		{
			_holdPopoverVisible = false;
			HideHoldPopover();
		}
	}

	private void CancelHoldPopover()
	{
		_holdingDay = 0;
		_holdingCardRoot = null;
		_holdElapsed = 0f;
		if (_holdPopoverVisible)
		{
			_holdPopoverVisible = false;
			_suppressNextClick = false;
			HideHoldPopover();
		}
	}

	private void ShowHoldPopover(int day, Control anchorCard)
	{
		if (_holdPopoverPanel == null || _dialogFrame == null || anchorCard == null || !IsInstanceValid(anchorCard)) return;
		var meta = DailyLoginCatalog.GetDay(day);
		if (meta == null) return;

		_holdPopoverIcon.Texture = ResourceLoader.Load<Texture2D>(meta.IconPath);
		_holdPopoverIcon.Modulate = meta.IconTint;
		string suffix = meta.IsMilestone ? $" · {meta.MilestoneTag}" : string.Empty;
		_holdPopoverTitle.Text = $"Ngày {meta.Day} · {meta.Title}{suffix}";
		_holdPopoverReward.Text = $"Nhận được: {meta.DetailText}";
		_holdPopoverDesc.Text = ResolveRewardDescription(meta);

		_holdPopoverPanel.ResetSize();
		Vector2 popSize = _holdPopoverPanel.GetCombinedMinimumSize();
		popSize.X = Mathf.Max(popSize.X, 490f);
		popSize.Y = Mathf.Max(popSize.Y, 132f);
		_holdPopoverPanel.Size = popSize;

		Rect2 cardRect = anchorCard.GetGlobalRect();
		Rect2 frameRect = _dialogFrame.GetGlobalRect();
		float localCenterX = (cardRect.Position.X + cardRect.Size.X * 0.5f) - frameRect.Position.X;
		float localTopY = cardRect.Position.Y - frameRect.Position.Y;
		float localBottomY = (cardRect.Position.Y + cardRect.Size.Y) - frameRect.Position.Y;

		float x = Mathf.Clamp(localCenterX - popSize.X * 0.5f, 24f, frameRect.Size.X - popSize.X - 24f);
		// Hàng 1 đặt ngay bên dưới thẻ nếu phía trên chật; hàng 2 đặt ngay phía trên thẻ
		float y = localTopY > popSize.Y + 26f
			? localTopY - popSize.Y - 14f
			: Mathf.Min(localBottomY + 14f, frameRect.Size.Y - popSize.Y - 24f);

		_holdPopoverPanel.Position = new Vector2(x, y);
		_holdPopoverPanel.Visible = true;
		_holdPopoverPanel.MoveToFront();
		_holdPopoverPanel.PivotOffset = popSize * 0.5f;
		_holdPopoverPanel.Scale = new Vector2(0.92f, 0.92f);
		_holdPopoverPanel.Modulate = new Color(1, 1, 1, 0);
		_holdPopoverTween?.Kill();
		_holdPopoverTween = CreateTween().SetParallel(true);
		_holdPopoverTween.TweenProperty(_holdPopoverPanel, "scale", Vector2.One, 0.14f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		_holdPopoverTween.TweenProperty(_holdPopoverPanel, "modulate:a", 1f, 0.12f);
	}

	private void HideHoldPopover()
	{
		if (_holdPopoverPanel == null || !_holdPopoverPanel.Visible) return;
		_holdPopoverTween?.Kill();
		_holdPopoverTween = CreateTween();
		_holdPopoverTween.TweenProperty(_holdPopoverPanel, "modulate:a", 0f, 0.10f);
		_holdPopoverTween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_holdPopoverPanel)) _holdPopoverPanel.Visible = false;
		}));
	}

	private static string ResolveRewardDescription(DailyLoginRewardMeta meta)
	{
		if (!string.IsNullOrWhiteSpace(meta.ItemId))
		{
			var cons = GameCatalog.FindConsumable(meta.ItemId);
			if (cons != null && !string.IsNullOrWhiteSpace(cons.Description)) return cons.Description;
			var bag = GameCatalog.FindGiftBag(meta.ItemId);
			if (bag != null && !string.IsNullOrWhiteSpace(bag.Description)) return bag.Description;
		}
		if (meta.GachaTickets > 0 && meta.Coins > 0)
			return "Phần thưởng mốc lớn gồm Vàng và Vé quay Rương May Mắn để mở khóa vật phẩm & tiểu thương quý!";
		if (meta.GachaTickets > 0)
			return "Dùng để quay Rương May Mắn trong mục Sự kiện, có cơ hội nhận tiểu thương & quà hiếm.";
		if (meta.Rau > 0)
			return "Rau sạch tích lũy dùng để đổi vật phẩm quý và mở khóa tiểu thương tại Cửa hàng.";
		return "Vàng dùng để mua vật phẩm hỗ trợ, nâng cấp chỉ số tiểu thương và mở khóa nội dung mới.";
	}

	private void OnClaimButtonPressed()
	{
		if (_isClaiming) return;
		_ = ClaimTodayAsync();
	}

	private async Task ClaimTodayAsync()
	{
		if (_data == null || _isClaiming) return;
		if (!_data.CanClaimDailyLoginToday)
		{
			RefreshAll("Hôm nay bạn đã điểm danh rồi, hẹn quay lại ngày mai nhé!", new Color(1f, 0.84f, 0.46f));
			return;
		}

		_isClaiming = true;
		_inspectedDay = _data.NextDailyLoginDay;
		RefreshAll("Đang gửi yêu cầu nhận quà điểm danh...", new Color(0.75f, 0.94f, 1f));

		int claimedDay = _data.NextDailyLoginDay;
		string rewardSummary = string.Empty;
		bool success = false;
		string errorMessage = string.Empty;

		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		if (_data.IsOnlineSession && api != null)
		{
			var res = await api.ClaimDailyLoginAsync();
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data != null)
			{
				claimedDay = res.Data.Day > 0 ? res.Data.Day : claimedDay;
				_data.ApplyServerDailyLoginClaim(res.Data, out rewardSummary);
				success = true;
			}
			else if (res.IsNetworkError || res.StatusCode == 404)
			{
				// Fallback mượt nếu máy chủ chưa cập nhật endpoint hoặc mất mạng tạm thời
				if (_data.TryClaimDailyLoginOffline(out var localReward, out errorMessage))
				{
					claimedDay = localReward.Day;
					rewardSummary = localReward.BuildSummaryText();
					success = true;
				}
			}
			else
			{
				errorMessage = string.IsNullOrWhiteSpace(res.Message)
					? "Không thể nhận quà điểm danh lúc này!"
					: res.Message;
			}
		}
		else
		{
			if (_data.TryClaimDailyLoginOffline(out var localReward, out errorMessage))
			{
				claimedDay = localReward.Day;
				rewardSummary = localReward.BuildSummaryText();
				success = true;
			}
		}

		_isClaiming = false;

		if (success)
		{
			MobileUiHelper.HapticMedium();
			_inspectedDay = claimedDay;
			RefreshAll($"Nhận thành công quà Ngày {claimedDay}: {rewardSummary}!", new Color(0.54f, 1f, 0.72f));
			AudioManager.Instance?.PlaySfx("reward", -10f, 0f);
			EmitSignal(SignalName.RewardClaimed, claimedDay, rewardSummary);
		}
		else
		{
			RefreshAll(errorMessage, new Color(1f, 0.56f, 0.52f));
		}
	}

	private static StyleBoxTexture CreateSlotStyle(Texture2D texture, Color modulate)
	{
		return new StyleBoxTexture
		{
			Texture = texture,
			TextureMarginLeft = 18f,
			TextureMarginTop = 18f,
			TextureMarginRight = 18f,
			TextureMarginBottom = 18f,
			ModulateColor = modulate
		};
	}
}
