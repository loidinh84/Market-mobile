using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Popup Cài đặt dùng nền modal_setting.png, mở từ icon bánh răng góc trên trái.
/// </summary>
public partial class SettingsModal : Control
{
	[Signal]
	public delegate void LogoutRequestedEventHandler();

	[Signal]
	public delegate void ClosedEventHandler();

	private Control _backdrop;
	private Control _dialogFrame;
	private Button _closeBtn;
	private HSlider _volumeSlider;
	private Label _volumeValueLabel;
	private Button _soundSwitchBtn;
	private Panel _knob;
	private Button _redDotSwitchBtn;
	private Panel _redDotKnob;
	private Button _pushNotifySwitchBtn;
	private Panel _pushNotifyKnob;
	private Button _langBtn;
	private Label _langBtnLabel;
	private Button _logoutBtn;
	private Button _deleteAccountBtn;
	private Button _privacyPolicyBtn;

	// Popup xác nhận xóa tài khoản 2 bước chuẩn Google Play (căn nửa trên tránh bàn phím Android)
	private Control _deleteConfirmOverlay;
	private Label _deleteWarnLabel;
	private LineEdit _deletePasswordInput;
	private Button _deleteTogglePwdBtn;
	private Label _deleteStatusLabel;
	private Button _deleteCancelBtn;
	private Button _deleteConfirmBtn;
	private bool _isDeletingAccount = false;

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");

	private bool _isMuted = false;
	private bool _showRedDot = true;
	private bool _pushNotifyEnabled = true;
	private int _langIndex = 0; // 0 = Tiếng Việt, 1 = English
	private Tween _knobTween;
	private Tween _redDotKnobTween;
	private Tween _pushNotifyKnobTween;
	private Tween _modalTween;

	private static readonly StyleBoxFlat StyleSwitchOn = CreateSwitchStyle(new Color(0.20f, 0.68f, 0.36f, 1f));
	private static readonly StyleBoxFlat StyleSwitchOff = CreateSwitchStyle(new Color(0.32f, 0.38f, 0.42f, 1f));

	private const float KnobOnX = 66f;
	private const float KnobOffX = 6f;

	public override void _Ready()
	{
		Visible = false;

		_backdrop = GetNodeOrNull<Control>("Backdrop");
		_dialogFrame = GetNodeOrNull<Control>("Center/DialogFrame");
		_closeBtn = GetNodeOrNull<Button>("Center/DialogFrame/CloseBtn");
		_volumeSlider = GetNodeOrNull<HSlider>("Center/DialogFrame/BodyRoot/MainVBox/RowVolume/VolumeSlider");
		_volumeValueLabel = GetNodeOrNull<Label>("Center/DialogFrame/BodyRoot/MainVBox/RowVolume/VolumeValueLabel");
		_soundSwitchBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowSound/SoundSwitchBtn");
		_knob = GetNodeOrNull<Panel>("Center/DialogFrame/BodyRoot/MainVBox/RowSound/SoundSwitchBtn/Knob");
		_redDotSwitchBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowRedDot/RedDotSwitchBtn");
		_redDotKnob = GetNodeOrNull<Panel>("Center/DialogFrame/BodyRoot/MainVBox/RowRedDot/RedDotSwitchBtn/Knob");
		_pushNotifySwitchBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowPushNotify/PushNotifySwitchBtn");
		_pushNotifyKnob = GetNodeOrNull<Panel>("Center/DialogFrame/BodyRoot/MainVBox/RowPushNotify/PushNotifySwitchBtn/Knob");
		_langBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowLanguage/LangBtn");
		_langBtnLabel = GetNodeOrNull<Label>("Center/DialogFrame/BodyRoot/MainVBox/RowLanguage/LangBtn/BtnLabel");
		_logoutBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/LogoutRow/LogoutBtn")
			?? GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/LogoutRow/LogoutBtn");

		BuildDeleteAccountUi();

		if (_dialogFrame != null)
		{
			_dialogFrame.MouseFilter = MouseFilterEnum.Stop;
			_dialogFrame.PivotOffset = _dialogFrame.CustomMinimumSize / 2f;
		}

		if (_backdrop != null)
		{
			_backdrop.GuiInput += OnBackdropInput;
		}

		if (_closeBtn != null)
		{
			_closeBtn.Pressed += CloseModal;
		}

		if (_volumeSlider != null)
		{
			_volumeSlider.ValueChanged += OnVolumeChanged;
		}

		if (_soundSwitchBtn != null)
		{
			_soundSwitchBtn.Pressed += OnSoundSwitchPressed;
		}

		if (_redDotSwitchBtn != null)
		{
			_redDotSwitchBtn.Pressed += OnRedDotSwitchPressed;
		}

		if (_pushNotifySwitchBtn != null)
		{
			_pushNotifySwitchBtn.Pressed += OnPushNotifySwitchPressed;
		}

		if (_langBtn != null)
		{
			_langBtn.Pressed += OnLanguagePressed;
		}

		if (_logoutBtn != null)
		{
			_logoutBtn.Pressed += OnLogoutBtnPressed;
		}

		SyncFromAudioServer();
		SyncRedDotSwitch(animate: false);
		SyncPushNotifySwitch(animate: false);
		UIButtonHelper.AttachToAllButtons(this);
	}

	public override void _ExitTree()
	{
		_knobTween?.Kill();
		_redDotKnobTween?.Kill();
		_pushNotifyKnobTween?.Kill();
		_modalTween?.Kill();
	}

	public void OpenModal()
	{
		SyncFromAudioServer();
		SyncRedDotSwitch(animate: false);
		SyncPushNotifySwitch(animate: false);
		RefreshDeleteAccountVisibility();
		CloseDeleteConfirmModal();
		Visible = true;
		MoveToFront();

		if (_dialogFrame != null)
		{
			_dialogFrame.PivotOffset = _dialogFrame.Size / 2f;
			_dialogFrame.Scale = new Vector2(0.88f, 0.88f);
			_dialogFrame.Modulate = new Color(1, 1, 1, 0);
		}
		if (_backdrop != null)
		{
			_backdrop.Modulate = new Color(1, 1, 1, 0);
		}

		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_backdrop != null)
		{
			_modalTween.TweenProperty(_backdrop, "modulate:a", 1f, 0.16f);
		}
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", Vector2.One, 0.22f)
				.SetTrans(Tween.TransitionType.Back)
				.SetEase(Tween.EaseType.Out);
			_modalTween.TweenProperty(_dialogFrame, "modulate:a", 1f, 0.16f);
		}
	}

	public void CloseModal()
	{
		if (!Visible) return;

		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_backdrop != null)
		{
			_modalTween.TweenProperty(_backdrop, "modulate:a", 0f, 0.14f);
		}
		if (_dialogFrame != null)
		{
			_dialogFrame.PivotOffset = _dialogFrame.Size / 2f;
			_modalTween.TweenProperty(_dialogFrame, "scale", new Vector2(0.90f, 0.90f), 0.14f)
				.SetTrans(Tween.TransitionType.Quad)
				.SetEase(Tween.EaseType.In);
			_modalTween.TweenProperty(_dialogFrame, "modulate:a", 0f, 0.14f);
		}
		_modalTween.Chain().TweenCallback(Callable.From(() =>
		{
			Visible = false;
			EmitSignal(SignalName.Closed);
		}));
	}

	private void OnBackdropInput(InputEvent @event)
	{
		bool isClick = @event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left;
		bool isTouch = @event is InputEventScreenTouch st && st.Pressed;
		if (isClick || isTouch)
		{
			_backdrop?.AcceptEvent();
			CloseModal();
		}
	}

	private void SyncFromAudioServer()
	{
		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		if (audio != null)
		{
			_isMuted = audio.IsMuted;
			int pct = audio.VolumePercent;
			if (_volumeSlider != null) _volumeSlider.SetValueNoSignal(pct);
			if (_volumeValueLabel != null) _volumeValueLabel.Text = $"{pct}%";
		}
		else if (AudioServer.GetBusCount() > 0)
		{
			_isMuted = AudioServer.IsBusMute(0);
			float db = AudioServer.GetBusVolumeDb(0);
			float linear = _isMuted ? 0f : Mathf.DbToLinear(db);
			float pct = Mathf.Clamp(Mathf.Round(linear * 100f), 0f, 100f);

			if (_volumeSlider != null) _volumeSlider.SetValueNoSignal(pct);
			if (_volumeValueLabel != null) _volumeValueLabel.Text = $"{(int)pct}%";
		}

		UpdateSwitchVisual(animate: false);
	}

	private void OnVolumeChanged(double value)
	{
		int pct = (int)value;
		if (_volumeValueLabel != null)
		{
			_volumeValueLabel.Text = $"{pct}%";
		}

		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		if (audio != null)
		{
			bool prevMuted = _isMuted;
			audio.SetVolumePercent(pct);
			_isMuted = audio.IsMuted;
			if (_isMuted != prevMuted)
			{
				UpdateSwitchVisual(animate: true);
			}
			return;
		}

		if (AudioServer.GetBusCount() > 0)
		{
			float linear = Mathf.Clamp(pct / 100f, 0.0001f, 1f);
			AudioServer.SetBusVolumeDb(0, Mathf.LinearToDb(linear));
			if (pct == 0 && !_isMuted)
			{
				_isMuted = true;
				AudioServer.SetBusMute(0, true);
				UpdateSwitchVisual(animate: true);
			}
			else if (pct > 0 && _isMuted)
			{
				_isMuted = false;
				AudioServer.SetBusMute(0, false);
				UpdateSwitchVisual(animate: true);
			}
		}
	}

	private void OnSoundSwitchPressed()
	{
		_isMuted = !_isMuted;
		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		if (audio != null)
		{
			audio.SetMuted(_isMuted);
			_isMuted = audio.IsMuted;
			if (_volumeSlider != null) _volumeSlider.SetValueNoSignal(audio.VolumePercent);
			if (_volumeValueLabel != null) _volumeValueLabel.Text = $"{audio.VolumePercent}%";
		}
		else if (AudioServer.GetBusCount() > 0)
		{
			AudioServer.SetBusMute(0, _isMuted);
		}
		UpdateSwitchVisual(animate: true);
	}

	private void UpdateSwitchVisual(bool animate)
	{
		var style = _isMuted ? StyleSwitchOff : StyleSwitchOn;
		if (_soundSwitchBtn != null)
		{
			_soundSwitchBtn.AddThemeStyleboxOverride("normal", style);
			_soundSwitchBtn.AddThemeStyleboxOverride("hover", style);
			_soundSwitchBtn.AddThemeStyleboxOverride("pressed", style);
		}

		if (_knob != null)
		{
			float targetX = _isMuted ? KnobOffX : KnobOnX;
			if (animate)
			{
				_knobTween?.Kill();
				_knobTween = CreateTween();
				_knobTween.TweenProperty(_knob, "position:x", targetX, 0.16f)
					.SetTrans(Tween.TransitionType.Quad)
					.SetEase(Tween.EaseType.Out);
			}
			else
			{
				_knob.Position = new Vector2(targetX, _knob.Position.Y);
			}
		}
	}

	private void SyncRedDotSwitch(bool animate)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		_showRedDot = data?.ShowRedDotReminders ?? true;
		UpdateRedDotSwitchVisual(animate);
	}

	private void OnRedDotSwitchPressed()
	{
		_showRedDot = !_showRedDot;
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		data?.SetShowRedDotReminders(_showRedDot);
		UpdateRedDotSwitchVisual(animate: true);
	}

	private void UpdateRedDotSwitchVisual(bool animate)
	{
		var style = _showRedDot ? StyleSwitchOn : StyleSwitchOff;
		if (_redDotSwitchBtn != null)
		{
			_redDotSwitchBtn.AddThemeStyleboxOverride("normal", style);
			_redDotSwitchBtn.AddThemeStyleboxOverride("hover", style);
			_redDotSwitchBtn.AddThemeStyleboxOverride("pressed", style);
		}

		if (_redDotKnob != null)
		{
			float targetX = _showRedDot ? KnobOnX : KnobOffX;
			if (animate)
			{
				_redDotKnobTween?.Kill();
				_redDotKnobTween = CreateTween();
				_redDotKnobTween.TweenProperty(_redDotKnob, "position:x", targetX, 0.16f)
					.SetTrans(Tween.TransitionType.Quad)
					.SetEase(Tween.EaseType.Out);
			}
			else
			{
				_redDotKnob.Position = new Vector2(targetX, _redDotKnob.Position.Y);
			}
		}
	}

	private void SyncPushNotifySwitch(bool animate)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		_pushNotifyEnabled = data?.PushNotificationsEnabled ?? true;
		UpdatePushNotifySwitchVisual(animate);
	}

	private void OnPushNotifySwitchPressed()
	{
		_pushNotifyEnabled = !_pushNotifyEnabled;
		var notifier = NotificationManager.Instance ?? GetNodeOrNull<NotificationManager>("/root/NotificationManager");
		if (notifier != null)
		{
			notifier.SetPushNotificationsEnabled(_pushNotifyEnabled);
		}
		else
		{
			var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
			data?.SetPushNotificationsEnabled(_pushNotifyEnabled);
		}
		UpdatePushNotifySwitchVisual(animate: true);
	}

	private void UpdatePushNotifySwitchVisual(bool animate)
	{
		var style = _pushNotifyEnabled ? StyleSwitchOn : StyleSwitchOff;
		if (_pushNotifySwitchBtn != null)
		{
			_pushNotifySwitchBtn.AddThemeStyleboxOverride("normal", style);
			_pushNotifySwitchBtn.AddThemeStyleboxOverride("hover", style);
			_pushNotifySwitchBtn.AddThemeStyleboxOverride("pressed", style);
		}

		if (_pushNotifyKnob != null)
		{
			float targetX = _pushNotifyEnabled ? KnobOnX : KnobOffX;
			if (animate)
			{
				_pushNotifyKnobTween?.Kill();
				_pushNotifyKnobTween = CreateTween();
				_pushNotifyKnobTween.TweenProperty(_pushNotifyKnob, "position:x", targetX, 0.16f)
					.SetTrans(Tween.TransitionType.Quad)
					.SetEase(Tween.EaseType.Out);
			}
			else
			{
				_pushNotifyKnob.Position = new Vector2(targetX, _pushNotifyKnob.Position.Y);
			}
		}
	}

	private void OnLanguagePressed()
	{
		_langIndex = (_langIndex + 1) % 2;
		if (_langBtnLabel != null)
		{
			_langBtnLabel.Text = _langIndex == 0 ? "Tiếng Việt" : "English";
		}
		GD.Print($"[SettingsModal] Ngôn ngữ: {_langBtnLabel?.Text}");
	}

	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		if (_deleteConfirmOverlay != null && _deleteConfirmOverlay.Visible)
		{
			if (!_isDeletingAccount) CloseDeleteConfirmModal();
			return true;
		}
		CloseModal();
		return true;
	}

	public override void _Notification(int what)
	{
		if (what == (int)NotificationWMGoBackRequest && Visible && MobileUiHelper.TryConsumeBackRequest())
		{
			HandleBackRequest();
		}
	}

	private void OnLogoutBtnPressed()
	{
		if (_isDeletingAccount) return;
		CloseModal();
		EmitSignal(SignalName.LogoutRequested);
	}

	private void BuildDeleteAccountUi()
	{
		var logoutRow = GetNodeOrNull<CenterContainer>("Center/DialogFrame/BodyRoot/MainVBox/LogoutRow");
		if (logoutRow != null && _logoutBtn != null)
		{
			var actionsHBox = new HBoxContainer
			{
				Name = "AccountActionsHBox",
				Alignment = BoxContainer.AlignmentMode.Center
			};
			actionsHBox.AddThemeConstantOverride("separation", 20);

			logoutRow.RemoveChild(_logoutBtn);
			actionsHBox.AddChild(_logoutBtn);

			_deleteAccountBtn = new Button
			{
				Name = "DeleteAccountBtn",
				Text = "Xóa tài khoản",
				CustomMinimumSize = new Vector2(326, 82),
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (OrcishFont != null) _deleteAccountBtn.AddThemeFontOverride("font", OrcishFont);
			_deleteAccountBtn.AddThemeFontSizeOverride("font_size", 28);
			_deleteAccountBtn.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.92f, 1f));
			_deleteAccountBtn.AddThemeColorOverride("font_hover_color", Colors.White);
			_deleteAccountBtn.AddThemeColorOverride("font_pressed_color", Colors.White);
			_deleteAccountBtn.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.04f, 0.06f, 0.9f));
			_deleteAccountBtn.AddThemeConstantOverride("outline_size", 3);

			var delTex = GD.Load<Texture2D>("res://assets/sprites/ui/battle/btn_pill_red_bamboo.png");
			StyleBox delNormal = delTex != null
				? new StyleBoxTexture
				{
					Texture = delTex,
					TextureMarginLeft = 40,
					TextureMarginTop = 18,
					TextureMarginRight = 40,
					TextureMarginBottom = 20,
					ContentMarginLeft = 24,
					ContentMarginRight = 24,
					ContentMarginTop = 14,
					ContentMarginBottom = 20,
					ModulateColor = new Color(0.80f, 0.66f, 0.70f, 1f)
				}
				: CreateActionBtnStyle(new Color(0.54f, 0.14f, 0.18f, 1f), new Color(0.36f, 0.07f, 0.10f, 1f));
			StyleBox delHover = delTex != null
				? new StyleBoxTexture
				{
					Texture = delTex,
					TextureMarginLeft = 40,
					TextureMarginTop = 18,
					TextureMarginRight = 40,
					TextureMarginBottom = 20,
					ContentMarginLeft = 24,
					ContentMarginRight = 24,
					ContentMarginTop = 14,
					ContentMarginBottom = 20,
					ModulateColor = new Color(0.92f, 0.76f, 0.80f, 1f)
				}
				: CreateActionBtnStyle(new Color(0.66f, 0.18f, 0.22f, 1f), new Color(0.36f, 0.07f, 0.10f, 1f));
			_deleteAccountBtn.AddThemeStyleboxOverride("normal", delNormal);
			_deleteAccountBtn.AddThemeStyleboxOverride("hover", delHover);
			_deleteAccountBtn.AddThemeStyleboxOverride("pressed", delNormal);
			_deleteAccountBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			_deleteAccountBtn.Pressed += OpenDeleteConfirmModal;

			actionsHBox.AddChild(_deleteAccountBtn);
			logoutRow.AddChild(actionsHBox);

			var mainVBox = GetNodeOrNull<VBoxContainer>("Center/DialogFrame/BodyRoot/MainVBox");
			if (mainVBox != null)
			{
				var legalRow = new CenterContainer { Name = "LegalLinksRow" };
				_privacyPolicyBtn = new Button
				{
					Name = "PrivacyPolicyBtn",
					Text = "Chính sách quyền riêng tư",
					Flat = true,
					FocusMode = FocusModeEnum.None,
					MouseDefaultCursorShape = CursorShape.PointingHand
				};
				if (OrcishFont != null) _privacyPolicyBtn.AddThemeFontOverride("font", OrcishFont);
				_privacyPolicyBtn.AddThemeFontSizeOverride("font_size", 27);
				_privacyPolicyBtn.AddThemeColorOverride("font_color", new Color(0.95f, 0.89f, 0.72f, 0.92f));
				_privacyPolicyBtn.AddThemeColorOverride("font_hover_color", new Color(1f, 0.96f, 0.82f, 1f));
				_privacyPolicyBtn.AddThemeColorOverride("font_pressed_color", new Color(1f, 0.86f, 0.48f, 1f));
				_privacyPolicyBtn.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.08f, 0.05f, 0.85f));
				_privacyPolicyBtn.AddThemeConstantOverride("outline_size", 3);
				_privacyPolicyBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
				_privacyPolicyBtn.Pressed += OnPrivacyPolicyPressed;
				legalRow.AddChild(_privacyPolicyBtn);
				mainVBox.AddChild(legalRow);
			}
		}

		// Popup xác nhận xóa tài khoản (đặt ở nửa trên màn hình để bàn phím ảo Android không che ô mật khẩu)
		_deleteConfirmOverlay = new Control
		{
			Name = "DeleteAccountOverlay",
			Visible = false
		};
		_deleteConfirmOverlay.SetAnchorsPreset(LayoutPreset.FullRect);

		var dim = new ColorRect
		{
			Color = new Color(0f, 0f, 0f, 0.72f),
			MouseFilter = MouseFilterEnum.Stop
		};
		dim.SetAnchorsPreset(LayoutPreset.FullRect);
		dim.GuiInput += @event =>
		{
			bool isTap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch st && st.Pressed);
			if (!isTap || _isDeletingAccount) return;
			if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
			if (GetViewport()?.GuiGetFocusOwner() is LineEdit focused)
			{
				focused.ReleaseFocus();
				DisplayServer.VirtualKeyboardHide();
			}
			else
			{
				CloseDeleteConfirmModal();
			}
		};
		_deleteConfirmOverlay.AddChild(dim);

		var card = new PanelContainer
		{
			Name = "DeleteAccountCard",
			MouseFilter = MouseFilterEnum.Stop
		};
		card.AnchorLeft = 0.5f;
		card.AnchorRight = 0.5f;
		card.AnchorTop = 0f;
		card.AnchorBottom = 0f;
		card.OffsetLeft = -440f;
		card.OffsetRight = 440f;
		card.OffsetTop = 52f;

		var cardStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.14f, 0.11f, 0.16f, 0.98f),
			BorderColor = new Color(0.92f, 0.34f, 0.34f, 0.95f),
			BorderWidthLeft = 3,
			BorderWidthTop = 3,
			BorderWidthRight = 3,
			BorderWidthBottom = 3,
			CornerRadiusTopLeft = 18,
			CornerRadiusTopRight = 18,
			CornerRadiusBottomRight = 18,
			CornerRadiusBottomLeft = 18,
			ContentMarginLeft = 28,
			ContentMarginRight = 28,
			ContentMarginTop = 22,
			ContentMarginBottom = 24
		};
		card.AddThemeStyleboxOverride("panel", cardStyle);

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 14);

		var titleLbl = new Label
		{
			Text = "Xóa Vĩnh Viễn Tài Khoản?",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		if (OrcishFont != null) titleLbl.AddThemeFontOverride("font", OrcishFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 38);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.45f, 0.42f, 1f));
		vbox.AddChild(titleLbl);

		_deleteWarnLabel = new Label
		{
			Text = "Toàn bộ thông tin cá nhân, danh sách bạn bè và sạp hàng đang mở sẽ bị xóa vĩnh viễn và không thể khôi phục.\nNhập mật khẩu của bạn để xác nhận:",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		_deleteWarnLabel.AddThemeFontSizeOverride("font_size", 26);
		_deleteWarnLabel.AddThemeColorOverride("font_color", new Color(0.94f, 0.90f, 0.92f, 0.95f));
		vbox.AddChild(_deleteWarnLabel);

		var pwdRow = new HBoxContainer();
		pwdRow.AddThemeConstantOverride("separation", 12);

		_deletePasswordInput = new LineEdit
		{
			PlaceholderText = "Nhập mật khẩu hiện tại...",
			Secret = true,
			MaxLength = 64,
			ClearButtonEnabled = true,
			CustomMinimumSize = new Vector2(0, 68),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Password
		};
		_deletePasswordInput.AddThemeFontSizeOverride("font_size", 30);
		_deletePasswordInput.AddThemeColorOverride("font_color", new Color(0.13f, 0.13f, 0.13f, 1f));
		var inputStyle = new StyleBoxFlat
		{
			BgColor = Colors.White,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomRight = 10,
			CornerRadiusBottomLeft = 10,
			ContentMarginLeft = 16,
			ContentMarginRight = 16,
			ContentMarginTop = 8,
			ContentMarginBottom = 8
		};
		_deletePasswordInput.AddThemeStyleboxOverride("normal", inputStyle);
		_deletePasswordInput.AddThemeStyleboxOverride("focus", inputStyle);
		_deletePasswordInput.TextSubmitted += _ => OnConfirmDeleteAccountPressed();
		pwdRow.AddChild(_deletePasswordInput);

		_deleteTogglePwdBtn = new Button
		{
			Text = "Hiện",
			CustomMinimumSize = new Vector2(104, 68),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		_deleteTogglePwdBtn.AddThemeFontSizeOverride("font_size", 26);
		_deleteTogglePwdBtn.AddThemeStyleboxOverride("normal", CreateActionBtnStyle(new Color(0.28f, 0.25f, 0.34f, 1f), new Color(0.45f, 0.40f, 0.54f, 1f)));
		_deleteTogglePwdBtn.AddThemeStyleboxOverride("hover", CreateActionBtnStyle(new Color(0.36f, 0.32f, 0.44f, 1f), new Color(0.45f, 0.40f, 0.54f, 1f)));
		_deleteTogglePwdBtn.AddThemeStyleboxOverride("pressed", CreateActionBtnStyle(new Color(0.24f, 0.21f, 0.30f, 1f), new Color(0.45f, 0.40f, 0.54f, 1f)));
		_deleteTogglePwdBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_deleteTogglePwdBtn.Pressed += () =>
		{
			if (_deletePasswordInput == null) return;
			_deletePasswordInput.Secret = !_deletePasswordInput.Secret;
			_deleteTogglePwdBtn.Text = _deletePasswordInput.Secret ? "Hiện" : "Ẩn";
		};
		pwdRow.AddChild(_deleteTogglePwdBtn);
		vbox.AddChild(pwdRow);

		_deleteStatusLabel = new Label
		{
			Text = string.Empty,
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		_deleteStatusLabel.AddThemeFontSizeOverride("font_size", 26);
		_deleteStatusLabel.AddThemeColorOverride("font_color", new Color(1f, 0.45f, 0.42f, 1f));
		vbox.AddChild(_deleteStatusLabel);

		var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		btnRow.AddThemeConstantOverride("separation", 18);

		_deleteCancelBtn = new Button
		{
			Text = "Hủy bỏ",
			CustomMinimumSize = new Vector2(240, 68),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) _deleteCancelBtn.AddThemeFontOverride("font", OrcishFont);
		_deleteCancelBtn.AddThemeFontSizeOverride("font_size", 30);
		_deleteCancelBtn.AddThemeStyleboxOverride("normal", CreateActionBtnStyle(new Color(0.32f, 0.34f, 0.42f, 1f), new Color(0.20f, 0.22f, 0.28f, 1f)));
		_deleteCancelBtn.AddThemeStyleboxOverride("hover", CreateActionBtnStyle(new Color(0.40f, 0.42f, 0.52f, 1f), new Color(0.20f, 0.22f, 0.28f, 1f)));
		_deleteCancelBtn.AddThemeStyleboxOverride("pressed", CreateActionBtnStyle(new Color(0.28f, 0.30f, 0.38f, 1f), new Color(0.20f, 0.22f, 0.28f, 1f)));
		_deleteCancelBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_deleteCancelBtn.Pressed += () =>
		{
			if (!_isDeletingAccount) CloseDeleteConfirmModal();
		};
		btnRow.AddChild(_deleteCancelBtn);

		_deleteConfirmBtn = new Button
		{
			Text = "Xác nhận xóa",
			CustomMinimumSize = new Vector2(280, 68),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) _deleteConfirmBtn.AddThemeFontOverride("font", OrcishFont);
		_deleteConfirmBtn.AddThemeFontSizeOverride("font_size", 30);
		_deleteConfirmBtn.AddThemeStyleboxOverride("normal", CreateActionBtnStyle(new Color(0.84f, 0.20f, 0.22f, 1f), new Color(0.50f, 0.08f, 0.10f, 1f)));
		_deleteConfirmBtn.AddThemeStyleboxOverride("hover", CreateActionBtnStyle(new Color(0.94f, 0.26f, 0.28f, 1f), new Color(0.50f, 0.08f, 0.10f, 1f)));
		_deleteConfirmBtn.AddThemeStyleboxOverride("pressed", CreateActionBtnStyle(new Color(0.72f, 0.16f, 0.18f, 1f), new Color(0.50f, 0.08f, 0.10f, 1f)));
		_deleteConfirmBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_deleteConfirmBtn.Pressed += OnConfirmDeleteAccountPressed;
		btnRow.AddChild(_deleteConfirmBtn);

		vbox.AddChild(btnRow);
		card.AddChild(vbox);
		_deleteConfirmOverlay.AddChild(card);
		AddChild(_deleteConfirmOverlay);

		RefreshDeleteAccountVisibility();
	}

	private void RefreshDeleteAccountVisibility()
	{
		if (_deleteAccountBtn == null) return;
		bool isOnline = (PlayerDataManager.Instance?.IsOnlineSession ?? false) && ApiClient.Instance != null;
		_deleteAccountBtn.Visible = isOnline;
	}

	private void OpenDeleteConfirmModal()
	{
		if (_deleteConfirmOverlay == null || _isDeletingAccount) return;

		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		bool hasPassword = api?.CurrentUserHasPassword ?? true;

		if (_deleteWarnLabel != null)
		{
			_deleteWarnLabel.Text = hasPassword
				? "Toàn bộ thông tin cá nhân, danh sách bạn bè và sạp hàng đang mở sẽ bị xóa vĩnh viễn và không thể khôi phục.\nNhập mật khẩu của bạn để xác nhận:"
				: "Toàn bộ thông tin cá nhân, danh sách bạn bè và sạp hàng đang mở sẽ bị xóa vĩnh viễn và không thể khôi phục.\nNhập chữ XOA để xác nhận xóa tài khoản Google:";
		}

		if (_deletePasswordInput != null)
		{
			_deletePasswordInput.Text = string.Empty;
			_deletePasswordInput.Editable = true;
			if (hasPassword)
			{
				_deletePasswordInput.PlaceholderText = "Nhập mật khẩu hiện tại...";
				_deletePasswordInput.Secret = true;
				_deletePasswordInput.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Password;
			}
			else
			{
				_deletePasswordInput.PlaceholderText = "Nhập XOA để xác nhận...";
				_deletePasswordInput.Secret = false;
				_deletePasswordInput.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Default;
			}
		}

		if (_deleteTogglePwdBtn != null)
		{
			_deleteTogglePwdBtn.Visible = hasPassword;
			_deleteTogglePwdBtn.Text = "Hiện";
		}

		SetDeleteStatus(string.Empty, new Color(1f, 0.45f, 0.42f, 1f));
		_deleteConfirmOverlay.Visible = true;
		_deleteConfirmOverlay.MoveToFront();
	}

	private void CloseDeleteConfirmModal()
	{
		DisplayServer.VirtualKeyboardHide();
		if (_deleteConfirmOverlay != null) _deleteConfirmOverlay.Visible = false;
	}

	private void OnConfirmDeleteAccountPressed()
	{
		if (_isDeletingAccount) return;

		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		bool hasPassword = api?.CurrentUserHasPassword ?? true;
		string input = _deletePasswordInput?.Text ?? string.Empty;

		if (hasPassword)
		{
			if (string.IsNullOrEmpty(input))
			{
				SetDeleteStatus("Vui lòng nhập mật khẩu để xác nhận xóa tài khoản!", new Color(1f, 0.45f, 0.42f, 1f));
				_deletePasswordInput?.GrabFocus();
				return;
			}

			DisplayServer.VirtualKeyboardHide();
			_ = ExecuteDeleteAccountAsync(password: input, confirmText: null);
		}
		else
		{
			string normalized = input.Trim().ToUpperInvariant();
			if (normalized != "XOA" && normalized != "XÓA" && normalized != "DELETE")
			{
				SetDeleteStatus("Vui lòng nhập chữ XOA để xác nhận xóa tài khoản!", new Color(1f, 0.45f, 0.42f, 1f));
				_deletePasswordInput?.GrabFocus();
				return;
			}

			DisplayServer.VirtualKeyboardHide();
			_ = ExecuteDeleteAccountAsync(password: null, confirmText: normalized);
		}
	}

	private async Task ExecuteDeleteAccountAsync(string password, string confirmText)
	{
		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		if (api == null)
		{
			SetDeleteStatus("Không tìm thấy kết nối máy chủ!", new Color(1f, 0.45f, 0.42f, 1f));
			return;
		}

		_isDeletingAccount = true;
		if (_deletePasswordInput != null) _deletePasswordInput.Editable = false;
		if (_deleteCancelBtn != null) _deleteCancelBtn.Disabled = true;
		if (_deleteConfirmBtn != null)
		{
			_deleteConfirmBtn.Disabled = true;
			_deleteConfirmBtn.Text = "Đang xóa...";
		}
		SetDeleteStatus("Đang xóa tài khoản và dữ liệu cá nhân...", new Color(1f, 0.88f, 0.42f, 1f));

		try
		{
			var res = await api.DeleteAccountAsync(password, confirmText);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success)
			{
				RealtimeMatchClient.Instance?.Disconnect();
				NotificationManager.Instance?.CancelAllLocalReminders();
				PlayerDataManager.Instance?.ResetAllData();
				PlayerDataManager.Instance?.ClearOnlineSession();
				SetDeleteStatus("Tài khoản đã được xóa vĩnh viễn!", new Color(0.48f, 0.96f, 0.68f, 1f));
				await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;
				Visible = false;
				GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
			}
			else
			{
				SetDeleteStatus(
					string.IsNullOrWhiteSpace(res.Message) ? "Không thể xóa tài khoản lúc này!" : res.Message,
					new Color(1f, 0.45f, 0.42f, 1f));
			}
		}
		finally
		{
			_isDeletingAccount = false;
			if (IsInstanceValid(_deletePasswordInput)) _deletePasswordInput.Editable = true;
			if (IsInstanceValid(_deleteCancelBtn)) _deleteCancelBtn.Disabled = false;
			if (IsInstanceValid(_deleteConfirmBtn))
			{
				_deleteConfirmBtn.Disabled = false;
				_deleteConfirmBtn.Text = "Xác nhận xóa";
			}
		}
	}

	private void OnPrivacyPolicyPressed()
	{
		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		string url = api?.PrivacyPolicyUrl ?? $"{ApiClient.ProductionBaseUrl}/privacy";
		OS.ShellOpen(url);
	}

	private void SetDeleteStatus(string text, Color color)
	{
		if (!IsInstanceValid(_deleteStatusLabel)) return;
		_deleteStatusLabel.Text = text;
		_deleteStatusLabel.AddThemeColorOverride("font_color", color);
	}

	private static StyleBoxFlat CreateActionBtnStyle(Color bg, Color border) => new()
	{
		BgColor = bg,
		BorderWidthLeft = 2,
		BorderWidthTop = 2,
		BorderWidthRight = 2,
		BorderWidthBottom = 2,
		BorderColor = border,
		CornerRadiusTopLeft = 12,
		CornerRadiusTopRight = 12,
		CornerRadiusBottomRight = 12,
		CornerRadiusBottomLeft = 12
	};

	private static StyleBoxFlat CreateSwitchStyle(Color bg) => new()
	{
		BgColor = bg,
		BorderWidthLeft = 2,
		BorderWidthTop = 2,
		BorderWidthRight = 2,
		BorderWidthBottom = 2,
		BorderColor = new Color(0.95f, 0.82f, 0.44f, 0.92f),
		CornerRadiusTopLeft = 31,
		CornerRadiusTopRight = 31,
		CornerRadiusBottomRight = 31,
		CornerRadiusBottomLeft = 31
	};
}
