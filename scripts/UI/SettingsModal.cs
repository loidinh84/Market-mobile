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

	[Signal]
	public delegate void ReplayOnboardingRequestedEventHandler();

	private Control _backdrop;
	private Control _dialogFrame;
	private Button _closeBtn;
	private HSlider _bgmSlider;
	private Label _bgmValueLabel;
	private Button _bgmSwitchBtn;
	private Panel _bgmKnob;
	private HSlider _sfxSlider;
	private Label _sfxValueLabel;
	private Button _sfxSwitchBtn;
	private Panel _sfxKnob;
	private Button _redDotSwitchBtn;
	private Panel _redDotKnob;
	private Button _pushNotifySwitchBtn;
	private Panel _pushNotifyKnob;
	private Button _langBtn;
	private Label _langBtnLabel;
	private Button _logoutBtn;
	private Button _deleteAccountBtn;
	private Button _privacyPolicyBtn;

	// 4-Tab navigation: 0 = Chung, 1 = Cách chơi, 2 = Quyền riêng tư, 3 = Tài khoản
	private readonly Button[] _tabButtons = new Button[4];
	private readonly Control[] _tabPanels = new Control[4];
	private int _activeTabIndex = 0;
	private StyleBoxTexture _tabActiveStyle;
	private StyleBoxTexture _tabInactiveStyle;

	// Tab Cách chơi (Chiến đấu & Điều khiển)
	private ScrollContainer _gameplayScroll;
	private Button _pinModeFightBtn;
	private Button _pinModeSmartBtn;
	private Button _pinModeFocusBtn;
	private Label _pinModeHintLabel;
	private readonly Button[] _gameplaySwitchBtns = new Button[8];
	private readonly Panel[] _gameplaySwitchKnobs = new Panel[8];
	private readonly Tween[] _gameplayKnobTweens = new Tween[8];
	private HSlider _cameraSensSlider;
	private Label _cameraSensValueLabel;
	private HSlider _hudOpacitySlider;
	private Label _hudOpacityValueLabel;

	// Tab Quyền riêng tư (5 công tắc + trạng thái ngắn gọn)
	private readonly Button[] _privacySwitchBtns = new Button[5];
	private readonly Panel[] _privacySwitchKnobs = new Panel[5];
	private readonly Tween[] _privacyKnobTweens = new Tween[5];
	private readonly Control[] _privacyDetailRows = new Control[3];
	private Label _privacyHiddenTagLabel;
	private bool _privPublicProfile = true;
	private bool _privShowMatchHistory = true;
	private bool _privShowRankStats = true;
	private bool _privShowCharacters = true;
	private bool _privAllowFriendRequests = true;

	// Tab Tài khoản summary
	private Label _accountNameLabel;
	private Label _accountMetaLabel;
	private Label _accountLinkBadgeLabel;

	private static readonly Texture2D TexTabActive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_active.png");
	private static readonly Texture2D TexTabInactive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_inactive.png");

	// Popup xác nhận xóa tài khoản 2 bước chuẩn Google Play (căn nửa trên tránh bàn phím Android)
	private Control _deleteConfirmOverlay;
	private Label _deleteWarnLabel;
	private LineEdit _deletePasswordInput;
	private Button _deleteTogglePwdBtn;
	private Label _deleteStatusLabel;
	private Button _deleteCancelBtn;
	private Button _deleteConfirmBtn;
	private bool _isDeletingAccount = false;

	private static Font OrcishFont => MobileUiHelper.DisplayFont;
	private static Font BodyFont => MobileUiHelper.BodyFont;

	private bool _isBgmMuted = false;
	private bool _isSfxMuted = false;
	private bool _showRedDot = true;
	private bool _pushNotifyEnabled = true;
	private int _langIndex = 0; // 0 = Tiếng Việt, 1 = English
	private Tween _bgmKnobTween;
	private Tween _sfxKnobTween;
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
		_bgmSlider = GetNodeOrNull<HSlider>("Center/DialogFrame/BodyRoot/MainVBox/RowBgm/BgmVolumeSlider");
		_bgmValueLabel = GetNodeOrNull<Label>("Center/DialogFrame/BodyRoot/MainVBox/RowBgm/BgmValueLabel");
		_bgmSwitchBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowBgm/BgmSwitchBtn");
		_bgmKnob = GetNodeOrNull<Panel>("Center/DialogFrame/BodyRoot/MainVBox/RowBgm/BgmSwitchBtn/Knob");
		_sfxSlider = GetNodeOrNull<HSlider>("Center/DialogFrame/BodyRoot/MainVBox/RowSfx/SfxVolumeSlider");
		_sfxValueLabel = GetNodeOrNull<Label>("Center/DialogFrame/BodyRoot/MainVBox/RowSfx/SfxValueLabel");
		_sfxSwitchBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowSfx/SfxSwitchBtn");
		_sfxKnob = GetNodeOrNull<Panel>("Center/DialogFrame/BodyRoot/MainVBox/RowSfx/SfxSwitchBtn/Knob");
		_redDotSwitchBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowRedDot/RedDotSwitchBtn");
		_redDotKnob = GetNodeOrNull<Panel>("Center/DialogFrame/BodyRoot/MainVBox/RowRedDot/RedDotSwitchBtn/Knob");
		_pushNotifySwitchBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowPushNotify/PushNotifySwitchBtn");
		_pushNotifyKnob = GetNodeOrNull<Panel>("Center/DialogFrame/BodyRoot/MainVBox/RowPushNotify/PushNotifySwitchBtn/Knob");
		_langBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/RowLanguage/LangBtn");
		_langBtnLabel = GetNodeOrNull<Label>("Center/DialogFrame/BodyRoot/MainVBox/RowLanguage/LangBtn/BtnLabel");
		_logoutBtn = GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/MainVBox/LogoutRow/LogoutBtn")
			?? GetNodeOrNull<Button>("Center/DialogFrame/BodyRoot/LogoutRow/LogoutBtn");

		BuildDeleteAccountUi();
		BuildThreeTabLayout();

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
			AudioManager.SuppressAutoClick(_closeBtn);
			_closeBtn.Pressed += CloseModal;
		}

		if (_bgmSlider != null)
		{
			MobileUiHelper.StyleVolumeSlider(_bgmSlider);
			_bgmSlider.ValueChanged += OnBgmVolumeChanged;
			_bgmSlider.DragEnded += OnBgmSliderDragEnded;
		}

		if (_bgmSwitchBtn != null)
		{
			_bgmSwitchBtn.Pressed += OnBgmSwitchPressed;
		}

		if (_sfxSlider != null)
		{
			MobileUiHelper.StyleVolumeSlider(_sfxSlider);
			_sfxSlider.ValueChanged += OnSfxVolumeChanged;
			_sfxSlider.DragEnded += OnSfxSliderDragEnded;
		}

		if (_sfxSwitchBtn != null)
		{
			AudioManager.SuppressAutoClick(_sfxSwitchBtn);
			_sfxSwitchBtn.Pressed += OnSfxSwitchPressed;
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
		SyncGameplayControls(animate: false);
		SyncPrivacySwitches(animate: false);
		RefreshAccountSummary();
		SelectTab(0);
		UIButtonHelper.AttachToAllButtons(this);
	}

	public override void _ExitTree()
	{
		_bgmKnobTween?.Kill();
		_sfxKnobTween?.Kill();
		_redDotKnobTween?.Kill();
		_pushNotifyKnobTween?.Kill();
		for (int i = 0; i < _gameplayKnobTweens.Length; i++)
		{
			_gameplayKnobTweens[i]?.Kill();
		}
		for (int i = 0; i < _privacyKnobTweens.Length; i++)
		{
			_privacyKnobTweens[i]?.Kill();
		}
		_modalTween?.Kill();
	}

	public void OpenModal()
	{
		SyncFromAudioServer();
		SyncRedDotSwitch(animate: false);
		SyncPushNotifySwitch(animate: false);
		SyncGameplayControls(animate: false);
		SyncPrivacySwitches(animate: false);
		RefreshAccountSummary();
		RefreshDeleteAccountVisibility();
		CloseDeleteConfirmModal();
		if (_gameplayScroll != null) _gameplayScroll.ScrollVertical = 0;
		SelectTab(0);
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
		AudioManager.Instance?.PlayModalCloseSfx();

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
			_isBgmMuted = audio.IsBgmMuted;
			_isSfxMuted = audio.IsSfxMuted;
			if (_bgmSlider != null) _bgmSlider.SetValueNoSignal(audio.BgmVolumePercent);
			if (_bgmValueLabel != null) _bgmValueLabel.Text = $"{audio.BgmVolumePercent}%";
			if (_sfxSlider != null) _sfxSlider.SetValueNoSignal(audio.SfxVolumePercent);
			if (_sfxValueLabel != null) _sfxValueLabel.Text = $"{audio.SfxVolumePercent}%";
		}
		else if (AudioServer.GetBusCount() > 0)
		{
			bool masterMuted = AudioServer.IsBusMute(0);
			float linear = masterMuted ? 0f : Mathf.DbToLinear(AudioServer.GetBusVolumeDb(0));
			int pct = (int)Mathf.Clamp(Mathf.Round(linear * 100f), 0f, 100f);

			_isBgmMuted = masterMuted;
			_isSfxMuted = masterMuted;
			if (_bgmSlider != null) _bgmSlider.SetValueNoSignal(pct);
			if (_bgmValueLabel != null) _bgmValueLabel.Text = $"{pct}%";
			if (_sfxSlider != null) _sfxSlider.SetValueNoSignal(pct);
			if (_sfxValueLabel != null) _sfxValueLabel.Text = $"{pct}%";
		}

		UpdateBgmSwitchVisual(animate: false);
		UpdateSfxSwitchVisual(animate: false);
	}

	private void OnBgmVolumeChanged(double value)
	{
		int pct = (int)Mathf.Round(value);
		if (_bgmValueLabel != null) _bgmValueLabel.Text = $"{pct}%";

		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		if (audio != null)
		{
			bool prevMuted = _isBgmMuted;
			audio.SetBgmVolumePercent(pct, save: false);
			_isBgmMuted = audio.IsBgmMuted;
			if (_isBgmMuted != prevMuted)
			{
				UpdateBgmSwitchVisual(animate: true);
			}
			return;
		}

		int busIdx = AudioServer.GetBusIndex(AudioManager.MusicBusName);
		if (busIdx < 0 && AudioServer.GetBusCount() > 0) busIdx = 0;
		if (busIdx >= 0)
		{
			float linear = Mathf.Clamp(pct / 100f, 0.0001f, 1f);
			AudioServer.SetBusVolumeDb(busIdx, Mathf.LinearToDb(linear));
			bool nowMuted = pct == 0;
			if (nowMuted != _isBgmMuted)
			{
				_isBgmMuted = nowMuted;
				AudioServer.SetBusMute(busIdx, nowMuted);
				UpdateBgmSwitchVisual(animate: true);
			}
		}
	}

	private void OnBgmSliderDragEnded(bool _valueChanged)
	{
		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		audio?.SaveCurrentSettings();
	}

	private void OnBgmSwitchPressed()
	{
		_isBgmMuted = !_isBgmMuted;
		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		if (audio != null)
		{
			audio.SetBgmMuted(_isBgmMuted, save: true);
			_isBgmMuted = audio.IsBgmMuted;
			if (_bgmSlider != null) _bgmSlider.SetValueNoSignal(audio.BgmVolumePercent);
			if (_bgmValueLabel != null) _bgmValueLabel.Text = $"{audio.BgmVolumePercent}%";
		}
		else
		{
			int busIdx = AudioServer.GetBusIndex(AudioManager.MusicBusName);
			if (busIdx < 0 && AudioServer.GetBusCount() > 0) busIdx = 0;
			if (busIdx >= 0) AudioServer.SetBusMute(busIdx, _isBgmMuted);
		}
		UpdateBgmSwitchVisual(animate: true);
	}

	private void UpdateBgmSwitchVisual(bool animate)
	{
		UpdateAudioToggleVisual(_bgmSwitchBtn, _bgmKnob, !_isBgmMuted, animate, ref _bgmKnobTween);
	}

	private void OnSfxVolumeChanged(double value)
	{
		int pct = (int)Mathf.Round(value);
		if (_sfxValueLabel != null) _sfxValueLabel.Text = $"{pct}%";

		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		if (audio != null)
		{
			bool prevMuted = _isSfxMuted;
			audio.SetSfxVolumePercent(pct, save: false);
			_isSfxMuted = audio.IsSfxMuted;
			if (_isSfxMuted != prevMuted)
			{
				UpdateSfxSwitchVisual(animate: true);
			}
			return;
		}

		int busIdx = AudioServer.GetBusIndex(AudioManager.SfxBusName);
		if (busIdx < 0 && AudioServer.GetBusCount() > 0) busIdx = 0;
		if (busIdx >= 0)
		{
			float linear = Mathf.Clamp(pct / 100f, 0.0001f, 1f);
			AudioServer.SetBusVolumeDb(busIdx, Mathf.LinearToDb(linear));
			bool nowMuted = pct == 0;
			if (nowMuted != _isSfxMuted)
			{
				_isSfxMuted = nowMuted;
				AudioServer.SetBusMute(busIdx, nowMuted);
				UpdateSfxSwitchVisual(animate: true);
			}
		}
	}

	private void OnSfxSliderDragEnded(bool _valueChanged)
	{
		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		if (audio == null) return;
		audio.SaveCurrentSettings();
		if (!audio.IsSfxMuted && audio.SfxVolumePercent > 0)
		{
			audio.PlaySliderPing();
		}
	}

	private void OnSfxSwitchPressed()
	{
		_isSfxMuted = !_isSfxMuted;
		var audio = AudioManager.Instance ?? GetNodeOrNull<AudioManager>("/root/AudioManager");
		if (audio != null)
		{
			audio.SetSfxMuted(_isSfxMuted, save: true);
			_isSfxMuted = audio.IsSfxMuted;
			if (_sfxSlider != null) _sfxSlider.SetValueNoSignal(audio.SfxVolumePercent);
			if (_sfxValueLabel != null) _sfxValueLabel.Text = $"{audio.SfxVolumePercent}%";
			if (!_isSfxMuted)
			{
				audio.PlaySliderPing();
			}
		}
		else
		{
			int busIdx = AudioServer.GetBusIndex(AudioManager.SfxBusName);
			if (busIdx < 0 && AudioServer.GetBusCount() > 0) busIdx = 0;
			if (busIdx >= 0) AudioServer.SetBusMute(busIdx, _isSfxMuted);
		}
		UpdateSfxSwitchVisual(animate: true);
	}

	private void UpdateSfxSwitchVisual(bool animate)
	{
		UpdateAudioToggleVisual(_sfxSwitchBtn, _sfxKnob, !_isSfxMuted, animate, ref _sfxKnobTween);
	}

	private void UpdateAudioToggleVisual(Button switchBtn, Panel knob, bool isOn, bool animate, ref Tween knobTween)
	{
		var style = isOn ? StyleSwitchOn : StyleSwitchOff;
		if (switchBtn != null)
		{
			switchBtn.AddThemeStyleboxOverride("normal", style);
			switchBtn.AddThemeStyleboxOverride("hover", style);
			switchBtn.AddThemeStyleboxOverride("pressed", style);
		}

		if (knob != null)
		{
			float targetX = isOn ? KnobOnX : KnobOffX;
			if (animate)
			{
				knobTween?.Kill();
				knobTween = CreateTween();
				knobTween.TweenProperty(knob, "position:x", targetX, 0.16f)
					.SetTrans(Tween.TransitionType.Quad)
					.SetEase(Tween.EaseType.Out);
			}
			else
			{
				knob.Position = new Vector2(targetX, knob.Position.Y);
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

	private void BuildThreeTabLayout()
	{
		var bodyRoot = GetNodeOrNull<PanelContainer>("Center/DialogFrame/BodyRoot");
		var mainVBox = GetNodeOrNull<VBoxContainer>("Center/DialogFrame/BodyRoot/MainVBox");
		if (bodyRoot == null || mainVBox == null) return;

		_tabActiveStyle = TexTabActive != null
			? new StyleBoxTexture
			{
				Texture = TexTabActive,
				TextureMarginLeft = 24,
				TextureMarginTop = 14,
				TextureMarginRight = 24,
				TextureMarginBottom = 14,
				ContentMarginLeft = 24,
				ContentMarginRight = 24,
				ContentMarginTop = 10,
				ContentMarginBottom = 10
			}
			: null;
		_tabInactiveStyle = TexTabInactive != null
			? new StyleBoxTexture
			{
				Texture = TexTabInactive,
				TextureMarginLeft = 24,
				TextureMarginTop = 14,
				TextureMarginRight = 24,
				TextureMarginBottom = 14,
				ContentMarginLeft = 24,
				ContentMarginRight = 24,
				ContentMarginTop = 10,
				ContentMarginBottom = 10
			}
			: null;

		var sep3 = mainVBox.GetNodeOrNull<Control>("Sep3");
		var logoutRow = mainVBox.GetNodeOrNull<Control>("LogoutRow");
		var legalRow = mainVBox.GetNodeOrNull<Control>("LegalLinksRow");

		if (sep3 != null)
		{
			mainVBox.RemoveChild(sep3);
			sep3.QueueFree();
		}
		if (logoutRow != null) mainVBox.RemoveChild(logoutRow);
		if (legalRow != null) mainVBox.RemoveChild(legalRow);

		bodyRoot.RemoveChild(mainVBox);

		var shellVBox = new VBoxContainer
		{
			Name = "SettingsTabShell",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		shellVBox.AddThemeConstantOverride("separation", 18);
		bodyRoot.AddChild(shellVBox);

		var tabBar = new HBoxContainer
		{
			Name = "SettingsTabBar",
			Alignment = BoxContainer.AlignmentMode.Center,
			CustomMinimumSize = new Vector2(0, 68)
		};
		tabBar.AddThemeConstantOverride("separation", 12);
		shellVBox.AddChild(tabBar);

		string[] tabLabels = { "Chung", "Cách chơi", "Quyền riêng tư", "Tài khoản" };
		float[] tabWidths = { 210f, 236f, 276f, 224f };
		for (int i = 0; i < 4; i++)
		{
			int tabIdx = i;
			var btn = new Button
			{
				Name = $"SettingsTabBtn{i}",
				Text = tabLabels[i],
				CustomMinimumSize = new Vector2(tabWidths[i], 64),
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (OrcishFont != null) btn.AddThemeFontOverride("font", OrcishFont);
			btn.AddThemeFontSizeOverride("font_size", 26);
			btn.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.08f, 0.03f, 0.94f));
			btn.AddThemeConstantOverride("outline_size", 4);
			btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			AudioManager.SuppressAutoClick(btn);
			btn.Pressed += () => SelectTab(tabIdx, playSfx: true);
			tabBar.AddChild(btn);
			_tabButtons[i] = btn;
		}

		var headerSep = new HSeparator();
		headerSep.AddThemeStyleboxOverride("separator", new StyleBoxFlat { BgColor = new Color(0.92f, 0.78f, 0.44f, 0.34f) });
		shellVBox.AddChild(headerSep);

		var tabStack = new Control
		{
			Name = "SettingsTabStack",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		shellVBox.AddChild(tabStack);

		// Tab 0: Chung (dùng lại các dòng cấu hình âm thanh, nhắc nhở, thông báo, ngôn ngữ)
		mainVBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		mainVBox.SizeFlagsVertical = SizeFlags.ExpandFill;
		mainVBox.Alignment = BoxContainer.AlignmentMode.Center;
		mainVBox.AddThemeConstantOverride("separation", 14);
		tabStack.AddChild(mainVBox);
		mainVBox.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_tabPanels[0] = mainVBox;

		// Tab 1: Cách chơi (Chiến đấu & Điều khiển)
		var gameplayPanel = BuildGameplayTabPanel();
		tabStack.AddChild(gameplayPanel);
		gameplayPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		gameplayPanel.Visible = false;
		_tabPanels[1] = gameplayPanel;

		// Tab 2: Quyền riêng tư
		var privacyPanel = BuildPrivacyTabPanel();
		tabStack.AddChild(privacyPanel);
		privacyPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		privacyPanel.Visible = false;
		_tabPanels[2] = privacyPanel;

		// Tab 3: Tài khoản
		var accountPanel = BuildAccountTabPanel(logoutRow, legalRow);
		tabStack.AddChild(accountPanel);
		accountPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		accountPanel.Visible = false;
		_tabPanels[3] = accountPanel;
	}

	private Control BuildGameplayTabPanel()
	{
		var scroll = new ScrollContainer
		{
			Name = "GameplayTabScroll",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
		};
		_gameplayScroll = scroll;
		MobileUiHelper.AttachElasticOverscroll(scroll);

		var pad = new MarginContainer
		{
			Name = "GameplayTabMargin",
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		pad.AddThemeConstantOverride("margin_left", 10);
		pad.AddThemeConstantOverride("margin_right", 28);
		pad.AddThemeConstantOverride("margin_top", 12);
		pad.AddThemeConstantOverride("margin_bottom", 22);
		scroll.AddChild(pad);

		var vbox = new VBoxContainer
		{
			Name = "GameplayTabVBox",
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		vbox.AddThemeConstantOverride("separation", 12);
		pad.AddChild(vbox);

		// 1) Hành vi khi ghim mục tiêu (Segmented 3 nút chuẩn MOBA/RTS: Đánh dọc đường | Thông minh | Đâm thẳng)
		var pinBlock = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		pinBlock.AddThemeConstantOverride("separation", 8);
		var pinLbl = new Label
		{
			Text = "Thế đánh khi ghim mục tiêu",
			VerticalAlignment = VerticalAlignment.Center
		};
		if (OrcishFont != null) pinLbl.AddThemeFontOverride("font", OrcishFont);
		pinLbl.AddThemeFontSizeOverride("font_size", 32);
		pinLbl.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.72f, 1f));
		pinLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.90f));
		pinLbl.AddThemeConstantOverride("outline_size", 3);
		pinBlock.AddChild(pinLbl);

		var segWrap = new HBoxContainer
		{
			Name = "GameplayPinModeRow",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 56)
		};
		segWrap.AddThemeConstantOverride("separation", 10);
		_pinModeFightBtn = CreateSegmentChoiceBtn("Đánh dọc đường", 180f, () =>
		{
			var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
			data?.SetPinTargetBehaviorMode(0);
			UpdatePinModeButtonsVisual(0);
		});
		_pinModeSmartBtn = CreateSegmentChoiceBtn("Thông minh", 160f, () =>
		{
			var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
			data?.SetPinTargetBehaviorMode(1);
			UpdatePinModeButtonsVisual(1);
		});
		_pinModeFocusBtn = CreateSegmentChoiceBtn("Đâm thẳng", 160f, () =>
		{
			var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
			data?.SetPinTargetBehaviorMode(2);
			UpdatePinModeButtonsVisual(2);
		});
		_pinModeFightBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_pinModeSmartBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_pinModeFocusBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		segWrap.AddChild(_pinModeFightBtn);
		segWrap.AddChild(_pinModeSmartBtn);
		segWrap.AddChild(_pinModeFocusBtn);
		pinBlock.AddChild(segWrap);

		_pinModeHintLabel = new Label
		{
			Text = "Khuyên dùng: Bỏ qua địch ở rìa đường, chỉ dừng đánh khi bị Tank chặn, địch chắn trực diện, có mục tiêu yếu máu để dứt điểm hoặc tự vệ.",
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		if (BodyFont != null) _pinModeHintLabel.AddThemeFontOverride("font", BodyFont);
		_pinModeHintLabel.AddThemeFontSizeOverride("font_size", 22);
		_pinModeHintLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.90f, 0.90f, 0.88f));
		pinBlock.AddChild(_pinModeHintLabel);

		vbox.AddChild(pinBlock);
		vbox.AddChild(CreateDivider());

		// 2..7) Các công tắc cài đặt chiến đấu & hiển thị
		string[] switchLabels =
		{
			"Kéo thả tự động ghim mục tiêu",
			"Vòng ghim mục tiêu trên sân",
			"Hiển thị số sát thương nổi",
			"Thanh máu & tên quân gọn gàng",
			"Cảnh báo rìa màn hình",
			"Rung phản hồi",
			"Tự động theo dõi giao tranh",
			"Xác nhận 2 chạm khi đầu hàng"
		};
		for (int i = 0; i < switchLabels.Length; i++)
		{
			vbox.AddChild(BuildGameplaySwitchRow(i, switchLabels[i]));
			vbox.AddChild(CreateDivider());
		}

		// 8) Tốc độ kéo camera
		var camRow = new HBoxContainer
		{
			Name = "GameplayCameraSensRow",
			CustomMinimumSize = new Vector2(0, 62),
			Alignment = BoxContainer.AlignmentMode.Center
		};
		camRow.AddThemeConstantOverride("separation", 18);
		var camLbl = new Label
		{
			Text = "Tốc độ kéo camera",
			CustomMinimumSize = new Vector2(310, 0),
			VerticalAlignment = VerticalAlignment.Center
		};
		if (BodyFont != null) camLbl.AddThemeFontOverride("font", BodyFont);
		camLbl.AddThemeFontSizeOverride("font_size", 32);
		camLbl.AddThemeColorOverride("font_color", new Color(0.96f, 0.95f, 0.88f, 1f));
		camLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.90f));
		camLbl.AddThemeConstantOverride("outline_size", 3);
		camRow.AddChild(camLbl);

		_cameraSensSlider = new HSlider
		{
			MinValue = 60,
			MaxValue = 180,
			Step = 10,
			Value = 100,
			CustomMinimumSize = new Vector2(260, 42),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None
		};
		MobileUiHelper.StyleVolumeSlider(_cameraSensSlider);
		_cameraSensSlider.ValueChanged += OnCameraSensChanged;
		_cameraSensSlider.DragEnded += OnCameraSensDragEnded;
		camRow.AddChild(_cameraSensSlider);

		_cameraSensValueLabel = new Label
		{
			Text = "1.0x",
			CustomMinimumSize = new Vector2(90, 0),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (OrcishFont != null) _cameraSensValueLabel.AddThemeFontOverride("font", OrcishFont);
		_cameraSensValueLabel.AddThemeFontSizeOverride("font_size", 30);
		_cameraSensValueLabel.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.62f, 1f));
		camRow.AddChild(_cameraSensValueLabel);
		vbox.AddChild(camRow);
		vbox.AddChild(CreateDivider());

		// 9) Độ rõ nút chiến đấu (55% - 100%)
		var opRow = new HBoxContainer
		{
			Name = "GameplayHudOpacityRow",
			CustomMinimumSize = new Vector2(0, 62),
			Alignment = BoxContainer.AlignmentMode.Center
		};
		opRow.AddThemeConstantOverride("separation", 18);
		var opLbl = new Label
		{
			Text = "Độ rõ nút chiến đấu",
			CustomMinimumSize = new Vector2(310, 0),
			VerticalAlignment = VerticalAlignment.Center
		};
		if (BodyFont != null) opLbl.AddThemeFontOverride("font", BodyFont);
		opLbl.AddThemeFontSizeOverride("font_size", 32);
		opLbl.AddThemeColorOverride("font_color", new Color(0.96f, 0.95f, 0.88f, 1f));
		opLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.90f));
		opLbl.AddThemeConstantOverride("outline_size", 3);
		opRow.AddChild(opLbl);

		_hudOpacitySlider = new HSlider
		{
			MinValue = 55,
			MaxValue = 100,
			Step = 5,
			Value = 100,
			CustomMinimumSize = new Vector2(260, 42),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None
		};
		MobileUiHelper.StyleVolumeSlider(_hudOpacitySlider);
		_hudOpacitySlider.ValueChanged += OnHudOpacityChanged;
		_hudOpacitySlider.DragEnded += OnHudOpacityDragEnded;
		opRow.AddChild(_hudOpacitySlider);

		_hudOpacityValueLabel = new Label
		{
			Text = "100%",
			CustomMinimumSize = new Vector2(90, 0),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (OrcishFont != null) _hudOpacityValueLabel.AddThemeFontOverride("font", OrcishFont);
		_hudOpacityValueLabel.AddThemeFontSizeOverride("font_size", 30);
		_hudOpacityValueLabel.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.62f, 1f));
		opRow.AddChild(_hudOpacityValueLabel);
		vbox.AddChild(opRow);
		vbox.AddChild(CreateDivider());

		// 10) Xem lại hướng dẫn tân thủ (đấu tập 1v1 -> Quà 14 ngày -> Quay rương)
		var tutRow = new HBoxContainer
		{
			Name = "GameplayReplayTutorialRow",
			CustomMinimumSize = new Vector2(0, 64),
			Alignment = BoxContainer.AlignmentMode.Center
		};
		tutRow.AddThemeConstantOverride("separation", 18);
		var tutLbl = new Label
		{
			Text = "Hướng dẫn tân thủ",
			VerticalAlignment = VerticalAlignment.Center
		};
		if (BodyFont != null) tutLbl.AddThemeFontOverride("font", BodyFont);
		tutLbl.AddThemeFontSizeOverride("font_size", 32);
		tutLbl.AddThemeColorOverride("font_color", new Color(0.96f, 0.95f, 0.88f, 1f));
		tutLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.90f));
		tutLbl.AddThemeConstantOverride("outline_size", 3);
		tutRow.AddChild(tutLbl);
		tutRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

		var replayTutBtn = CreateSegmentChoiceBtn("Xem lại", 180f, () =>
		{
			MobileUiHelper.HapticMedium();
			CloseModal();
			EmitSignal(SignalName.ReplayOnboardingRequested);
		});
		replayTutBtn.AddThemeStyleboxOverride("normal", new StyleBoxFlat
		{
			BgColor = new Color(0.18f, 0.56f, 0.34f, 1f),
			BorderColor = new Color(0.76f, 0.96f, 0.64f, 1f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14
		});
		replayTutBtn.AddThemeStyleboxOverride("hover", replayTutBtn.GetThemeStylebox("normal"));
		replayTutBtn.AddThemeStyleboxOverride("pressed", new StyleBoxFlat
		{
			BgColor = new Color(0.13f, 0.44f, 0.26f, 1f),
			BorderColor = new Color(0.76f, 0.96f, 0.64f, 1f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14
		});
		replayTutBtn.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		tutRow.AddChild(replayTutBtn);
		vbox.AddChild(tutRow);

		return scroll;
	}

	private Button CreateSegmentChoiceBtn(string text, float width, System.Action onPressed)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(width, 54),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) btn.AddThemeFontOverride("font", OrcishFont);
		btn.AddThemeFontSizeOverride("font_size", 24);
		btn.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.02f, 0.92f));
		btn.AddThemeConstantOverride("outline_size", 3);
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		btn.Pressed += () => onPressed?.Invoke();
		return btn;
	}

	private Control BuildGameplaySwitchRow(int index, string labelText)
	{
		var row = new HBoxContainer
		{
			Name = $"GameplayRow{index}",
			CustomMinimumSize = new Vector2(0, 60),
			Alignment = BoxContainer.AlignmentMode.Center
		};
		row.AddThemeConstantOverride("separation", 18);

		var label = new Label
		{
			Text = labelText,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (BodyFont != null) label.AddThemeFontOverride("font", BodyFont);
		label.AddThemeFontSizeOverride("font_size", 32);
		label.AddThemeColorOverride("font_color", new Color(0.96f, 0.95f, 0.88f, 1f));
		label.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.90f));
		label.AddThemeConstantOverride("outline_size", 3);
		row.AddChild(label);

		row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

		var switchBtn = new Button
		{
			Name = $"GameplaySwitch{index}",
			CustomMinimumSize = new Vector2(132, 58),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		switchBtn.AddThemeStyleboxOverride("normal", StyleSwitchOn);
		switchBtn.AddThemeStyleboxOverride("hover", StyleSwitchOn);
		switchBtn.AddThemeStyleboxOverride("pressed", StyleSwitchOn);
		switchBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

		var knob = new Panel
		{
			Name = "Knob",
			Position = new Vector2(KnobOnX, 6f),
			Size = new Vector2(58f, 46f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		knob.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(1f, 0.98f, 0.92f, 1f),
			CornerRadiusTopLeft = 23,
			CornerRadiusTopRight = 23,
			CornerRadiusBottomRight = 23,
			CornerRadiusBottomLeft = 23,
			ShadowColor = new Color(0f, 0f, 0f, 0.28f),
			ShadowSize = 3,
			ShadowOffset = new Vector2(0f, 2f)
		});
		switchBtn.AddChild(knob);

		int captured = index;
		switchBtn.Pressed += () => OnGameplaySwitchPressed(captured);
		row.AddChild(switchBtn);
		_gameplaySwitchBtns[index] = switchBtn;
		_gameplaySwitchKnobs[index] = knob;
		return row;
	}

	private void OnGameplaySwitchPressed(int index)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		switch (index)
		{
			case 0: data?.SetDragDeployPinsTarget(!data.DragDeployPinsTarget); break;
			case 1: data?.SetShowPinnedTargetMarker(!data.ShowPinnedTargetMarker); break;
			case 2: data?.SetShowFloatingDamageNumbers(!data.ShowFloatingDamageNumbers); break;
			case 3: data?.SetCompactUnitOverheadUi(!data.CompactUnitOverheadUi); break;
			case 4: data?.SetShowEdgeThreatAlerts(!data.ShowEdgeThreatAlerts); break;
			case 5:
				MobileUiHelper.HapticsEnabled = !MobileUiHelper.HapticsEnabled;
				MobileUiHelper.HapticLight();
				break;
			case 6: data?.SetAutoTrackCombatCamera(!data.AutoTrackCombatCamera); break;
			case 7: data?.SetConfirmSurrenderDoubleTap(!data.ConfirmSurrenderDoubleTap); break;
		}
		SyncGameplayControls(animate: true);
	}

	private void OnCameraSensChanged(double value)
	{
		float sens = Mathf.Clamp((float)value / 100f, 0.6f, 1.8f);
		if (_cameraSensValueLabel != null) _cameraSensValueLabel.Text = $"{sens:0.0}x";
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		data?.SetCameraPanSensitivity(sens, save: false);
	}

	private void OnCameraSensDragEnded(bool _changed)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (data != null) data.SetCameraPanSensitivity(data.CameraPanSensitivity, save: true);
	}

	private void OnHudOpacityChanged(double value)
	{
		int pct = Mathf.Clamp((int)Mathf.Round(value), 55, 100);
		if (_hudOpacityValueLabel != null) _hudOpacityValueLabel.Text = $"{pct}%";
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		data?.SetBattleControlsOpacity(pct / 100f, save: false);
	}

	private void OnHudOpacityDragEnded(bool _changed)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (data != null) data.SetBattleControlsOpacity(data.BattleControlsOpacity, save: true);
	}

	private void SyncGameplayControls(bool animate)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		UpdatePinModeButtonsVisual(data?.PinTargetBehaviorMode ?? 1);

		bool[] states =
		{
			data?.DragDeployPinsTarget ?? false,
			data?.ShowPinnedTargetMarker ?? true,
			data?.ShowFloatingDamageNumbers ?? true,
			data?.CompactUnitOverheadUi ?? false,
			data?.ShowEdgeThreatAlerts ?? true,
			MobileUiHelper.HapticsEnabled,
			data?.AutoTrackCombatCamera ?? false,
			data?.ConfirmSurrenderDoubleTap ?? true
		};
		for (int i = 0; i < states.Length; i++)
		{
			var btn = _gameplaySwitchBtns[i];
			var knob = _gameplaySwitchKnobs[i];
			bool isOn = states[i];
			if (btn != null)
			{
				var style = isOn ? StyleSwitchOn : StyleSwitchOff;
				btn.AddThemeStyleboxOverride("normal", style);
				btn.AddThemeStyleboxOverride("hover", style);
				btn.AddThemeStyleboxOverride("pressed", style);
			}
			if (knob != null)
			{
				float targetX = isOn ? KnobOnX : KnobOffX;
				if (animate)
				{
					_gameplayKnobTweens[i]?.Kill();
					_gameplayKnobTweens[i] = CreateTween();
					_gameplayKnobTweens[i].TweenProperty(knob, "position:x", targetX, 0.16f)
						.SetTrans(Tween.TransitionType.Quad)
						.SetEase(Tween.EaseType.Out);
				}
				else
				{
					knob.Position = new Vector2(targetX, knob.Position.Y);
				}
			}
		}

		float sens = data?.CameraPanSensitivity ?? 1.0f;
		if (_cameraSensSlider != null) _cameraSensSlider.SetValueNoSignal(Mathf.Round(sens * 100f));
		if (_cameraSensValueLabel != null) _cameraSensValueLabel.Text = $"{sens:0.0}x";

		float op = data?.BattleControlsOpacity ?? 1.0f;
		int opPct = Mathf.Clamp((int)Mathf.Round(op * 100f), 55, 100);
		if (_hudOpacitySlider != null) _hudOpacitySlider.SetValueNoSignal(opPct);
		if (_hudOpacityValueLabel != null) _hudOpacityValueLabel.Text = $"{opPct}%";
	}

	private void UpdatePinModeButtonsVisual(int mode)
	{
		int clamped = Mathf.Clamp(mode, 0, 2);
		var fightActive = CreateActionBtnStyle(new Color(0.10f, 0.50f, 0.52f, 1f), new Color(0.56f, 0.96f, 0.90f, 1f));
		var smartActive = CreateActionBtnStyle(new Color(0.18f, 0.56f, 0.30f, 1f), new Color(0.96f, 0.92f, 0.48f, 1f));
		var focusActive = CreateActionBtnStyle(new Color(0.84f, 0.46f, 0.10f, 1f), new Color(1f, 0.88f, 0.44f, 1f));
		var inactiveStyle = CreateActionBtnStyle(new Color(0.06f, 0.24f, 0.30f, 0.92f), new Color(0.42f, 0.62f, 0.66f, 0.70f));

		Button[] btns = { _pinModeFightBtn, _pinModeSmartBtn, _pinModeFocusBtn };
		StyleBoxFlat[] actives = { fightActive, smartActive, focusActive };
		for (int i = 0; i < btns.Length; i++)
		{
			if (btns[i] == null) continue;
			bool isAct = clamped == i;
			var s = isAct ? actives[i] : inactiveStyle;
			btns[i].AddThemeStyleboxOverride("normal", s);
			btns[i].AddThemeStyleboxOverride("hover", s);
			btns[i].AddThemeStyleboxOverride("pressed", s);
			btns[i].AddThemeColorOverride("font_color", isAct ? Colors.White : new Color(0.82f, 0.90f, 0.90f, 0.80f));
		}
		if (_pinModeHintLabel != null)
		{
			_pinModeHintLabel.Text = clamped switch
			{
				0 => "Đánh dọc đường (Attack-Move): Chủ động dọn địch trên hành lang tiến quân có dây xích bám làn (không đuổi lạc sang nhánh khác).",
				2 => "Đâm thẳng (Siege Rush): Ưu tiên khóa 100% Chợ địch & Boss VIP; chỉ đánh phá vây nếu bị Tank chặn cứng sát mặt hoặc bị vây sắp gục ở xa Chợ.",
				_ => "Thông minh (Khuyên dùng): Bỏ qua địch ở rìa/sau lưng, chỉ đánh khi bị Tank chặn, địch chắn trực diện, có địch <34% HP để dứt điểm hoặc tự vệ."
			};
		}
	}

	private Control BuildPrivacyTabPanel()
	{
		var vbox = new VBoxContainer
		{
			Name = "PrivacyTabVBox",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.Center
		};
		vbox.AddThemeConstantOverride("separation", 14);

		// Row 0: Master — Công khai hồ sơ
		var masterRow = BuildPrivacySwitchRow(
			index: 0,
			labelText: "Công khai hồ sơ",
			isMaster: true);
		vbox.AddChild(masterRow);
		vbox.AddChild(CreateDivider());

		// Rows 1..3: Detail toggles (tự mờ khi tắt Công khai hồ sơ)
		string[] detailLabels =
		{
			"Hiện lịch sử đấu",
			"Hiện xếp hạng & tỉ lệ thắng",
			"Hiện nhân vật sở hữu"
		};
		for (int i = 0; i < detailLabels.Length; i++)
		{
			var row = BuildPrivacySwitchRow(index: i + 1, labelText: detailLabels[i], isMaster: false);
			_privacyDetailRows[i] = row;
			vbox.AddChild(row);
			vbox.AddChild(CreateDivider());
		}

		// Row 4: Nhận lời mời kết bạn (độc lập)
		var friendRow = BuildPrivacySwitchRow(
			index: 4,
			labelText: "Nhận lời mời kết bạn",
			isMaster: false);
		vbox.AddChild(friendRow);

		return vbox;
	}

	private Control BuildPrivacySwitchRow(int index, string labelText, bool isMaster)
	{
		var row = new HBoxContainer
		{
			Name = $"PrivacyRow{index}",
			CustomMinimumSize = new Vector2(0, 68),
			Alignment = BoxContainer.AlignmentMode.Center
		};
		row.AddThemeConstantOverride("separation", 18);

		var label = new Label
		{
			Text = labelText,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (BodyFont != null) label.AddThemeFontOverride("font", isMaster && OrcishFont != null ? OrcishFont : BodyFont);
		label.AddThemeFontSizeOverride("font_size", isMaster ? 36 : 34);
		label.AddThemeColorOverride("font_color", isMaster ? new Color(1f, 0.94f, 0.72f, 1f) : new Color(0.96f, 0.95f, 0.88f, 1f));
		label.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.90f));
		label.AddThemeConstantOverride("outline_size", 3);
		row.AddChild(label);

		if (isMaster)
		{
			_privacyHiddenTagLabel = new Label
			{
				Text = "Hồ sơ đang ẩn",
				Visible = false,
				VerticalAlignment = VerticalAlignment.Center
			};
			if (BodyFont != null) _privacyHiddenTagLabel.AddThemeFontOverride("font", BodyFont);
			_privacyHiddenTagLabel.AddThemeFontSizeOverride("font_size", 24);
			_privacyHiddenTagLabel.AddThemeColorOverride("font_color", new Color(1f, 0.62f, 0.46f, 0.98f));
			_privacyHiddenTagLabel.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.04f, 0.04f, 0.85f));
			_privacyHiddenTagLabel.AddThemeConstantOverride("outline_size", 2);
			row.AddChild(_privacyHiddenTagLabel);
		}

		var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		row.AddChild(spacer);

		var switchBtn = new Button
		{
			Name = $"PrivacySwitch{index}",
			CustomMinimumSize = new Vector2(132, 62),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		switchBtn.AddThemeStyleboxOverride("normal", StyleSwitchOn);
		switchBtn.AddThemeStyleboxOverride("hover", StyleSwitchOn);
		switchBtn.AddThemeStyleboxOverride("pressed", StyleSwitchOn);
		switchBtn.AddThemeStyleboxOverride("disabled", StyleSwitchOff);
		switchBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

		var knob = new Panel
		{
			Name = "Knob",
			Position = new Vector2(KnobOnX, 6f),
			Size = new Vector2(60f, 50f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		knob.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(1f, 0.98f, 0.92f, 1f),
			CornerRadiusTopLeft = 25,
			CornerRadiusTopRight = 25,
			CornerRadiusBottomRight = 25,
			CornerRadiusBottomLeft = 25,
			ShadowColor = new Color(0f, 0f, 0f, 0.28f),
			ShadowSize = 3,
			ShadowOffset = new Vector2(0f, 2f)
		});
		switchBtn.AddChild(knob);

		int capturedIndex = index;
		switchBtn.Pressed += () => OnPrivacySwitchPressed(capturedIndex);

		row.AddChild(switchBtn);
		_privacySwitchBtns[index] = switchBtn;
		_privacySwitchKnobs[index] = knob;
		return row;
	}

	private Control BuildAccountTabPanel(Control existingLogoutRow, Control existingLegalRow)
	{
		var vbox = new VBoxContainer
		{
			Name = "AccountTabVBox",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.Center
		};
		vbox.AddThemeConstantOverride("separation", 26);

		// Card tóm tắt tài khoản
		var infoCard = new PanelContainer
		{
			Name = "AccountInfoCard",
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		infoCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.14f, 0.19f, 0.88f),
			BorderColor = new Color(0.86f, 0.72f, 0.36f, 0.52f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18,
			CornerRadiusTopRight = 18,
			CornerRadiusBottomRight = 18,
			CornerRadiusBottomLeft = 18,
			ContentMarginLeft = 28,
			ContentMarginRight = 28,
			ContentMarginTop = 22,
			ContentMarginBottom = 22
		});

		var cardHBox = new HBoxContainer();
		cardHBox.AddThemeConstantOverride("separation", 18);
		infoCard.AddChild(cardHBox);

		var leftCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		leftCol.AddThemeConstantOverride("separation", 6);
		cardHBox.AddChild(leftCol);

		_accountNameLabel = new Label { Text = "Tiểu Thương" };
		if (OrcishFont != null) _accountNameLabel.AddThemeFontOverride("font", OrcishFont);
		_accountNameLabel.AddThemeFontSizeOverride("font_size", 36);
		_accountNameLabel.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.82f, 1f));
		_accountNameLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.12f, 0.16f, 0.92f));
		_accountNameLabel.AddThemeConstantOverride("outline_size", 3);
		leftCol.AddChild(_accountNameLabel);

		_accountMetaLabel = new Label { Text = "ID: #123467" };
		if (BodyFont != null) _accountMetaLabel.AddThemeFontOverride("font", BodyFont);
		_accountMetaLabel.AddThemeFontSizeOverride("font_size", 26);
		_accountMetaLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.90f, 0.92f, 0.92f));
		leftCol.AddChild(_accountMetaLabel);

		var badgeWrap = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
		badgeWrap.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.07f, 0.28f, 0.30f, 0.92f),
			BorderColor = new Color(0.42f, 0.88f, 0.72f, 0.65f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 18,
			ContentMarginRight = 18,
			ContentMarginTop = 8,
			ContentMarginBottom = 8
		});
		_accountLinkBadgeLabel = new Label
		{
			Text = "Tài khoản trực tuyến",
			VerticalAlignment = VerticalAlignment.Center
		};
		if (BodyFont != null) _accountLinkBadgeLabel.AddThemeFontOverride("font", BodyFont);
		_accountLinkBadgeLabel.AddThemeFontSizeOverride("font_size", 24);
		_accountLinkBadgeLabel.AddThemeColorOverride("font_color", new Color(0.66f, 0.98f, 0.82f, 1f));
		badgeWrap.AddChild(_accountLinkBadgeLabel);
		cardHBox.AddChild(badgeWrap);

		vbox.AddChild(infoCard);

		if (existingLegalRow != null)
		{
			vbox.AddChild(existingLegalRow);
		}
		if (existingLogoutRow != null)
		{
			vbox.AddChild(existingLogoutRow);
		}

		return vbox;
	}

	private static HSeparator CreateDivider()
	{
		var sep = new HSeparator();
		sep.AddThemeStyleboxOverride("separator", new StyleBoxFlat { BgColor = new Color(0.92f, 0.78f, 0.44f, 0.26f) });
		return sep;
	}

	private void SelectTab(int index, bool playSfx = false)
	{
		int next = Mathf.Clamp(index, 0, 3);
		if (playSfx && next != _activeTabIndex)
		{
			AudioManager.Instance?.PlayTabSwitchSfx();
		}
		_activeTabIndex = next;
		if (_activeTabIndex == 1 && _gameplayScroll != null)
		{
			_gameplayScroll.ScrollVertical = 0;
		}
		for (int i = 0; i < 4; i++)
		{
			bool active = i == _activeTabIndex;
			if (_tabPanels[i] != null) _tabPanels[i].Visible = active;
			var btn = _tabButtons[i];
			if (btn == null) continue;

			StyleBox style = active
				? (_tabActiveStyle as StyleBox ?? CreateActionBtnStyle(new Color(0.84f, 0.56f, 0.14f, 1f), new Color(1f, 0.88f, 0.44f, 1f)))
				: (_tabInactiveStyle as StyleBox ?? CreateActionBtnStyle(new Color(0.08f, 0.24f, 0.30f, 0.92f), new Color(0.46f, 0.64f, 0.68f, 0.70f)));
			btn.AddThemeStyleboxOverride("normal", style);
			btn.AddThemeStyleboxOverride("hover", style);
			btn.AddThemeStyleboxOverride("pressed", style);
			btn.AddThemeColorOverride("font_color", active ? new Color(1f, 0.98f, 0.90f, 1f) : new Color(0.84f, 0.90f, 0.88f, 0.88f));
			btn.AddThemeColorOverride("font_hover_color", Colors.White);
		}
	}

	private void SyncPrivacySwitches(bool animate)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		_privPublicProfile = data?.PrivacyPublicProfile ?? true;
		_privShowMatchHistory = data?.PrivacyShowMatchHistory ?? true;
		_privShowRankStats = data?.PrivacyShowRankStats ?? true;
		_privShowCharacters = data?.PrivacyShowCharacters ?? true;
		_privAllowFriendRequests = data?.PrivacyAllowFriendRequests ?? true;

		UpdateAllPrivacySwitchVisuals(animate);
	}

	private void OnPrivacySwitchPressed(int index)
	{
		switch (index)
		{
			case 0:
				_privPublicProfile = !_privPublicProfile;
				break;
			case 1:
				if (!_privPublicProfile) return;
				_privShowMatchHistory = !_privShowMatchHistory;
				break;
			case 2:
				if (!_privPublicProfile) return;
				_privShowRankStats = !_privShowRankStats;
				break;
			case 3:
				if (!_privPublicProfile) return;
				_privShowCharacters = !_privShowCharacters;
				break;
			case 4:
				_privAllowFriendRequests = !_privAllowFriendRequests;
				break;
		}

		UpdateAllPrivacySwitchVisuals(animate: true);

		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		data?.SetPrivacySettings(
			_privPublicProfile,
			_privShowMatchHistory,
			_privShowRankStats,
			_privShowCharacters,
			_privAllowFriendRequests,
			syncToServer: true);
	}

	private void UpdateAllPrivacySwitchVisuals(bool animate)
	{
		bool[] states =
		{
			_privPublicProfile,
			_privPublicProfile && _privShowMatchHistory,
			_privPublicProfile && _privShowRankStats,
			_privPublicProfile && _privShowCharacters,
			_privAllowFriendRequests
		};

		for (int i = 0; i < states.Length; i++)
		{
			var btn = _privacySwitchBtns[i];
			var knob = _privacySwitchKnobs[i];
			bool isOn = states[i];

			if (btn != null)
			{
				bool lockedByMaster = i >= 1 && i <= 3 && !_privPublicProfile;
				btn.Disabled = lockedByMaster;
				var style = isOn ? StyleSwitchOn : StyleSwitchOff;
				btn.AddThemeStyleboxOverride("normal", style);
				btn.AddThemeStyleboxOverride("hover", style);
				btn.AddThemeStyleboxOverride("pressed", style);
			}

			if (knob != null)
			{
				float targetX = isOn ? KnobOnX : KnobOffX;
				if (animate)
				{
					_privacyKnobTweens[i]?.Kill();
					_privacyKnobTweens[i] = CreateTween();
					_privacyKnobTweens[i].TweenProperty(knob, "position:x", targetX, 0.16f)
						.SetTrans(Tween.TransitionType.Quad)
						.SetEase(Tween.EaseType.Out);
				}
				else
				{
					knob.Position = new Vector2(targetX, knob.Position.Y);
				}
			}
		}

		for (int i = 0; i < _privacyDetailRows.Length; i++)
		{
			if (_privacyDetailRows[i] != null)
			{
				_privacyDetailRows[i].Modulate = _privPublicProfile
					? Colors.White
					: new Color(0.75f, 0.80f, 0.82f, 0.46f);
			}
		}

		if (_privacyHiddenTagLabel != null)
		{
			_privacyHiddenTagLabel.Visible = !_privPublicProfile;
		}
	}

	private void RefreshAccountSummary()
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		if (_accountNameLabel != null)
		{
			_accountNameLabel.Text = data?.PlayerName ?? "Tiểu Thương";
		}
		if (_accountMetaLabel != null)
		{
			string code = data?.PlayerId ?? "000000";
			int lv = data?.PlayerLevel ?? 1;
			_accountMetaLabel.Text = $"ID: #{code}  ·  Cấp {lv}";
		}
		if (_accountLinkBadgeLabel != null)
		{
			bool online = data?.IsOnlineSession ?? false;
			if (!online)
			{
				_accountLinkBadgeLabel.Text = "Chơi ngoại tuyến";
				_accountLinkBadgeLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.90f, 0.85f));
			}
			else if (api?.CurrentUserHasGoogleLinked == true)
			{
				_accountLinkBadgeLabel.Text = "Đã liên kết Google";
				_accountLinkBadgeLabel.AddThemeColorOverride("font_color", new Color(0.62f, 0.98f, 0.78f, 1f));
			}
			else
			{
				_accountLinkBadgeLabel.Text = "Tài khoản trực tuyến";
				_accountLinkBadgeLabel.AddThemeColorOverride("font_color", new Color(0.68f, 0.92f, 1f, 1f));
			}
		}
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
				CustomMinimumSize = new Vector2(360, 88),
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (OrcishFont != null) _deleteAccountBtn.AddThemeFontOverride("font", OrcishFont);
			_deleteAccountBtn.AddThemeFontSizeOverride("font_size", 33);
			_deleteAccountBtn.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.93f, 1f));
			_deleteAccountBtn.AddThemeColorOverride("font_hover_color", Colors.White);
			_deleteAccountBtn.AddThemeColorOverride("font_pressed_color", Colors.White);
			_deleteAccountBtn.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.04f, 0.06f, 0.94f));
			_deleteAccountBtn.AddThemeConstantOverride("outline_size", 4);

			var delTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
			StyleBox delNormal = delTex != null
				? new StyleBoxTexture
				{
					Texture = delTex,
					TextureMarginLeft = 42,
					TextureMarginTop = 16,
					TextureMarginRight = 42,
					TextureMarginBottom = 16,
					ContentMarginLeft = 28,
					ContentMarginRight = 28,
					ContentMarginTop = 12,
					ContentMarginBottom = 11,
					ModulateColor = new Color(0.84f, 0.70f, 0.74f, 1f)
				}
				: CreateActionBtnStyle(new Color(0.54f, 0.14f, 0.18f, 1f), new Color(0.36f, 0.07f, 0.10f, 1f));
			StyleBox delHover = delTex != null
				? new StyleBoxTexture
				{
					Texture = delTex,
					TextureMarginLeft = 42,
					TextureMarginTop = 16,
					TextureMarginRight = 42,
					TextureMarginBottom = 16,
					ContentMarginLeft = 28,
					ContentMarginRight = 28,
					ContentMarginTop = 12,
					ContentMarginBottom = 11,
					ModulateColor = new Color(0.95f, 0.80f, 0.84f, 1f)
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
				if (BodyFont != null) _privacyPolicyBtn.AddThemeFontOverride("font", BodyFont);
				_privacyPolicyBtn.AddThemeFontSizeOverride("font_size", 30);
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
		card.OffsetLeft = -490f;
		card.OffsetRight = 490f;
		card.OffsetTop = 44f;

		var frameTex = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
		StyleBox cardStyle = frameTex != null
			? new StyleBoxTexture
			{
				Texture = frameTex,
				TextureMarginLeft = 68,
				TextureMarginTop = 68,
				TextureMarginRight = 68,
				TextureMarginBottom = 68,
				ContentMarginLeft = 56,
				ContentMarginRight = 56,
				ContentMarginTop = 46,
				ContentMarginBottom = 42
			}
			: new StyleBoxFlat
			{
				BgColor = new Color(0.04f, 0.16f, 0.21f, 0.98f),
				BorderColor = new Color(0.92f, 0.78f, 0.42f, 0.95f),
				BorderWidthLeft = 3,
				BorderWidthTop = 3,
				BorderWidthRight = 3,
				BorderWidthBottom = 3,
				CornerRadiusTopLeft = 18,
				CornerRadiusTopRight = 18,
				CornerRadiusBottomRight = 18,
				CornerRadiusBottomLeft = 18,
				ContentMarginLeft = 40,
				ContentMarginRight = 40,
				ContentMarginTop = 30,
				ContentMarginBottom = 30
			};
		card.AddThemeStyleboxOverride("panel", cardStyle);

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 18);

		var titleLbl = new Label
		{
			Text = "Xóa Vĩnh Viễn Tài Khoản?",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		if (OrcishFont != null) titleLbl.AddThemeFontOverride("font", OrcishFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 42);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.52f, 0.48f, 1f));
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.03f, 0.04f, 0.92f));
		titleLbl.AddThemeConstantOverride("outline_size", 4);
		vbox.AddChild(titleLbl);

		_deleteWarnLabel = new Label
		{
			Text = "Toàn bộ thông tin cá nhân, danh sách bạn bè và sạp hàng đang mở sẽ bị xóa vĩnh viễn và không thể khôi phục.\nNhập mật khẩu của bạn để xác nhận:",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		if (BodyFont != null) _deleteWarnLabel.AddThemeFontOverride("font", BodyFont);
		_deleteWarnLabel.AddThemeFontSizeOverride("font_size", 28);
		_deleteWarnLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.94f, 0.88f, 0.96f));
		vbox.AddChild(_deleteWarnLabel);

		var pwdRow = new HBoxContainer();
		pwdRow.AddThemeConstantOverride("separation", 14);

		_deletePasswordInput = new LineEdit
		{
			PlaceholderText = "Nhập mật khẩu hiện tại...",
			Secret = true,
			MaxLength = 64,
			ClearButtonEnabled = true,
			CustomMinimumSize = new Vector2(0, 74),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Password
		};
		if (BodyFont != null) _deletePasswordInput.AddThemeFontOverride("font", BodyFont);
		_deletePasswordInput.AddThemeFontSizeOverride("font_size", 32);
		_deletePasswordInput.AddThemeColorOverride("font_color", new Color(0.13f, 0.13f, 0.13f, 1f));
		var inputStyle = new StyleBoxFlat
		{
			BgColor = Colors.White,
			CornerRadiusTopLeft = 12,
			CornerRadiusTopRight = 12,
			CornerRadiusBottomRight = 12,
			CornerRadiusBottomLeft = 12,
			ContentMarginLeft = 18,
			ContentMarginRight = 18,
			ContentMarginTop = 10,
			ContentMarginBottom = 8
		};
		_deletePasswordInput.AddThemeStyleboxOverride("normal", inputStyle);
		_deletePasswordInput.AddThemeStyleboxOverride("focus", inputStyle);
		_deletePasswordInput.TextSubmitted += _ => OnConfirmDeleteAccountPressed();
		pwdRow.AddChild(_deletePasswordInput);

		var tealBtnTex = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/btn_cancel.png");
		var redBtnTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");

		StyleBox MakeUnifiedTexBtn(Texture2D tex, float mx, float my, Color? mod, Color fallbackBg, Color fallbackBorder) => tex != null
			? new StyleBoxTexture
			{
				Texture = tex,
				TextureMarginLeft = mx,
				TextureMarginTop = my,
				TextureMarginRight = mx,
				TextureMarginBottom = my,
				ContentMarginLeft = 24,
				ContentMarginRight = 24,
				ContentMarginTop = 12,
				ContentMarginBottom = 11,
				ModulateColor = mod ?? Colors.White
			}
			: CreateActionBtnStyle(fallbackBg, fallbackBorder);

		_deleteTogglePwdBtn = new Button
		{
			Text = "Hiện",
			CustomMinimumSize = new Vector2(124, 74),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) _deleteTogglePwdBtn.AddThemeFontOverride("font", OrcishFont);
		_deleteTogglePwdBtn.AddThemeFontSizeOverride("font_size", 28);
		_deleteTogglePwdBtn.AddThemeStyleboxOverride("normal", MakeUnifiedTexBtn(tealBtnTex, 32, 20, null, new Color(0.10f, 0.34f, 0.42f, 1f), new Color(0.36f, 0.72f, 0.78f, 1f)));
		_deleteTogglePwdBtn.AddThemeStyleboxOverride("hover", MakeUnifiedTexBtn(tealBtnTex, 32, 20, new Color(1.08f, 1.08f, 1.08f, 1f), new Color(0.14f, 0.42f, 0.50f, 1f), new Color(0.36f, 0.72f, 0.78f, 1f)));
		_deleteTogglePwdBtn.AddThemeStyleboxOverride("pressed", MakeUnifiedTexBtn(tealBtnTex, 32, 20, new Color(0.88f, 0.88f, 0.88f, 1f), new Color(0.08f, 0.28f, 0.36f, 1f), new Color(0.36f, 0.72f, 0.78f, 1f)));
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
		if (BodyFont != null) _deleteStatusLabel.AddThemeFontOverride("font", BodyFont);
		_deleteStatusLabel.AddThemeFontSizeOverride("font_size", 28);
		_deleteStatusLabel.AddThemeColorOverride("font_color", new Color(1f, 0.48f, 0.44f, 1f));
		vbox.AddChild(_deleteStatusLabel);

		var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		btnRow.AddThemeConstantOverride("separation", 24);

		_deleteCancelBtn = new Button
		{
			Text = "Hủy bỏ",
			CustomMinimumSize = new Vector2(276, 80),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) _deleteCancelBtn.AddThemeFontOverride("font", OrcishFont);
		_deleteCancelBtn.AddThemeFontSizeOverride("font_size", 32);
		_deleteCancelBtn.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.94f, 1f));
		_deleteCancelBtn.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.14f, 0.18f, 0.92f));
		_deleteCancelBtn.AddThemeConstantOverride("outline_size", 4);
		_deleteCancelBtn.AddThemeStyleboxOverride("normal", MakeUnifiedTexBtn(tealBtnTex, 32, 20, null, new Color(0.10f, 0.34f, 0.42f, 1f), new Color(0.36f, 0.72f, 0.78f, 1f)));
		_deleteCancelBtn.AddThemeStyleboxOverride("hover", MakeUnifiedTexBtn(tealBtnTex, 32, 20, new Color(1.08f, 1.08f, 1.08f, 1f), new Color(0.14f, 0.42f, 0.50f, 1f), new Color(0.36f, 0.72f, 0.78f, 1f)));
		_deleteCancelBtn.AddThemeStyleboxOverride("pressed", MakeUnifiedTexBtn(tealBtnTex, 32, 20, new Color(0.88f, 0.88f, 0.88f, 1f), new Color(0.08f, 0.28f, 0.36f, 1f), new Color(0.36f, 0.72f, 0.78f, 1f)));
		_deleteCancelBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_deleteCancelBtn.Pressed += () =>
		{
			if (!_isDeletingAccount) CloseDeleteConfirmModal();
		};
		btnRow.AddChild(_deleteCancelBtn);

		_deleteConfirmBtn = new Button
		{
			Text = "Xác nhận xóa",
			CustomMinimumSize = new Vector2(316, 80),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) _deleteConfirmBtn.AddThemeFontOverride("font", OrcishFont);
		_deleteConfirmBtn.AddThemeFontSizeOverride("font_size", 32);
		_deleteConfirmBtn.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.94f, 1f));
		_deleteConfirmBtn.AddThemeColorOverride("font_outline_color", new Color(0.30f, 0.04f, 0.05f, 0.94f));
		_deleteConfirmBtn.AddThemeConstantOverride("outline_size", 4);
		_deleteConfirmBtn.AddThemeStyleboxOverride("normal", MakeUnifiedTexBtn(redBtnTex, 36, 18, null, new Color(0.84f, 0.20f, 0.22f, 1f), new Color(0.50f, 0.08f, 0.10f, 1f)));
		_deleteConfirmBtn.AddThemeStyleboxOverride("hover", MakeUnifiedTexBtn(redBtnTex, 36, 18, new Color(1.08f, 1.08f, 1.08f, 1f), new Color(0.94f, 0.26f, 0.28f, 1f), new Color(0.50f, 0.08f, 0.10f, 1f)));
		_deleteConfirmBtn.AddThemeStyleboxOverride("pressed", MakeUnifiedTexBtn(redBtnTex, 36, 18, new Color(0.86f, 0.86f, 0.86f, 1f), new Color(0.72f, 0.16f, 0.18f, 1f), new Color(0.50f, 0.08f, 0.10f, 1f)));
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
