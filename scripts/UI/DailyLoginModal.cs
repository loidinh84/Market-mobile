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

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");
	private static readonly Texture2D TexSlotNormal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/slots/slot_inv_normal.png");
	private static readonly Texture2D TexSlotSelected = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/slots/slot_inv_selected.png");
	private static readonly Texture2D TexSlotMilestone = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/panels/slot_reward_box.png");
	private static readonly Texture2D TexCheckGreen = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/icon_check_green.png");

	private sealed class DayCardRefs
	{
		public int Day;
		public PanelContainer Root;
		public PanelContainer DayTagPanel;
		public Label DayLabel;
		public TextureRect IconRect;
		public Label AmountLabel;
		public Label NameLabel;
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
			_closeBtn.Pressed += CloseModal;
		}
		if (_claimBtn != null)
		{
			_claimBtn.Pressed += OnClaimButtonPressed;
		}

		BuildDayCards();
		UIButtonHelper.AttachToAllButtons(this);
		Visible = false;
	}

	public override void _ExitTree()
	{
		_modalTween?.Kill();
		_todayPulseTween?.Kill();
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
			vbox.OffsetBottom = -8f;
			vbox.AddThemeConstantOverride("separation", 4);
			wrapper.AddChild(vbox);

			// Thanh tiêu đề ngày (Ngày 1..14 hoặc nhãn MỐC 7 NGÀY / ĐẠI THƯỞNG)
			var dayTagPanel = new PanelContainer
			{
				MouseFilter = MouseFilterEnum.Ignore,
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			vbox.AddChild(dayTagPanel);

			var dayLabel = new Label
			{
				Text = meta.IsMilestone ? $"Ngày {meta.Day} ★" : $"Ngày {meta.Day}",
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

			// Biểu tượng phần thưởng
			var iconCenter = new CenterContainer
			{
				SizeFlagsVertical = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore
			};
			vbox.AddChild(iconCenter);

			var iconRect = new TextureRect
			{
				CustomMinimumSize = meta.IsMilestone ? new Vector2(90, 90) : new Vector2(80, 80),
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
			amountLabel.AddThemeFontSizeOverride("font_size", meta.IsMilestone ? 24 : 26);
			amountLabel.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.44f));
			amountLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.10f, 0.14f, 0.95f));
			amountLabel.AddThemeConstantOverride("outline_size", 3);
			vbox.AddChild(amountLabel);

			// Tên ngắn gọn
			var nameLabel = new Label
			{
				Text = meta.IsMilestone ? meta.MilestoneTag : ShortRewardName(meta),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				ClipText = true,
				MouseFilter = MouseFilterEnum.Ignore
			};
			nameLabel.AddThemeFontOverride("font", OrcishFont);
			nameLabel.AddThemeFontSizeOverride("font_size", 21);
			nameLabel.AddThemeColorOverride("font_color", meta.IsMilestone ? new Color(1f, 0.86f, 0.42f) : new Color(0.84f, 0.96f, 0.98f));
			nameLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.08f, 0.10f, 0.85f));
			nameLabel.AddThemeConstantOverride("outline_size", 2);
			vbox.AddChild(nameLabel);

			// Nhãn "NHẬN NGAY" khi tới lượt hôm nay
			var todayBadge = new PanelContainer
			{
				Visible = false,
				MouseFilter = MouseFilterEnum.Ignore
			};
			todayBadge.SetAnchorsPreset(LayoutPreset.TopWide);
			todayBadge.OffsetLeft = 10f;
			todayBadge.OffsetTop = -12f;
			todayBadge.OffsetRight = -10f;
			todayBadge.OffsetBottom = 24f;
			todayBadge.AddThemeStyleboxOverride("panel", CreatePillStyle(
				new Color(0.86f, 0.22f, 0.14f, 0.98f),
				new Color(1f, 0.88f, 0.42f, 1f)));
			var todayLbl = new Label
			{
				Text = "NHẬN NGAY",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			todayLbl.AddThemeFontOverride("font", OrcishFont);
			todayLbl.AddThemeFontSizeOverride("font_size", 19);
			todayLbl.AddThemeColorOverride("font_color", Colors.White);
			todayLbl.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.04f, 0.02f, 0.95f));
			todayLbl.AddThemeConstantOverride("outline_size", 2);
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
			clickBtn.Pressed += () => OnDayCardPressed(capturedDay);
			wrapper.AddChild(clickBtn);

			_daysGrid.AddChild(card);
			_cards.Add(new DayCardRefs
			{
				Day = meta.Day,
				Root = card,
				DayTagPanel = dayTagPanel,
				DayLabel = dayLabel,
				IconRect = iconRect,
				AmountLabel = amountLabel,
				NameLabel = nameLabel,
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

			if (isClaimableNow)
			{
				card.Root.AddThemeStyleboxOverride("panel", CreateSlotStyle(TexSlotSelected, new Color(1.06f, 1.04f, 0.96f)));
				card.DayTagPanel.AddThemeStyleboxOverride("panel", CreatePillStyle(
					new Color(0.84f, 0.52f, 0.08f, 0.96f),
					new Color(1f, 0.92f, 0.56f, 1f)));

				card.Root.PivotOffset = new Vector2(88f, 106f);
				_todayPulseTween = CreateTween().SetLoops();
				_todayPulseTween.TweenProperty(card.Root, "scale", new Vector2(1.035f, 1.035f), 0.55f)
					.SetTrans(Tween.TransitionType.Sine)
					.SetEase(Tween.EaseType.InOut);
				_todayPulseTween.TweenProperty(card.Root, "scale", Vector2.One, 0.55f)
					.SetTrans(Tween.TransitionType.Sine)
					.SetEase(Tween.EaseType.InOut);
			}
			else if (meta.IsMilestone)
			{
				Color tint = isClaimed
					? new Color(0.75f, 0.78f, 0.80f)
					: (isInspected ? new Color(1.08f, 1.05f, 0.95f) : Colors.White);
				card.Root.AddThemeStyleboxOverride("panel", CreateSlotStyle(TexSlotMilestone ?? TexSlotSelected, tint));
				card.DayTagPanel.AddThemeStyleboxOverride("panel", CreatePillStyle(
					new Color(0.66f, 0.24f, 0.08f, 0.94f),
					new Color(1f, 0.84f, 0.38f, 0.95f)));
			}
			else
			{
				Color tint = isClaimed
					? new Color(0.74f, 0.80f, 0.82f)
					: (isInspected ? new Color(1.12f, 1.12f, 1.04f) : Colors.White);
				card.Root.AddThemeStyleboxOverride("panel", CreateSlotStyle(isInspected ? TexSlotSelected : TexSlotNormal, tint));
				card.DayTagPanel.AddThemeStyleboxOverride("panel", CreatePillStyle(
					new Color(0.03f, 0.16f, 0.21f, 0.88f),
					new Color(0.78f, 0.72f, 0.48f, 0.55f)));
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
			EmitSignal(SignalName.RewardClaimed, claimedDay, rewardSummary);
		}
		else
		{
			RefreshAll(errorMessage, new Color(1f, 0.56f, 0.52f));
		}
	}

	private static string ShortRewardName(DailyLoginRewardMeta meta)
	{
		if (meta.Coins > 0 && string.IsNullOrEmpty(meta.ItemId)) return "Vàng";
		if (meta.Rau > 0) return "Rau sạch";
		if (meta.GachaTickets > 0 && meta.Coins == 0) return "Vé rương";
		return meta.Title;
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

	private static StyleBoxFlat CreatePillStyle(Color bg, Color border)
	{
		return new StyleBoxFlat
		{
			BgColor = bg,
			BorderColor = border,
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomRight = 10,
			CornerRadiusBottomLeft = 10,
			ContentMarginLeft = 6f,
			ContentMarginTop = 3f,
			ContentMarginRight = 6f,
			ContentMarginBottom = 3f
		};
	}
}
