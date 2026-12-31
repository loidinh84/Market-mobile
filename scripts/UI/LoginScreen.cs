using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

public partial class LoginScreen : Control
{
	private CenterContainer _centerContainer;
	private VBoxContainer _mainVBox;
	private Label _titleLabel;
	private Label _modeSubtitleLabel;
	private LineEdit _accountInput;
	private LineEdit _passwordInput;
	private VBoxContainer _buttonsVBox;
	private Button _loginButton;
	private Button _registerButton;
	private Button _googleButton;
	private Button _togglePasswordButton;

	// Các thành phần UX mở rộng
	private Button _clearAccountBtn;
	private HBoxContainer _confirmPasswordRow;
	private LineEdit _confirmPasswordInput;
	private Button _toggleConfirmPasswordBtn;
	private HBoxContainer _displayNameRow;
	private LineEdit _displayNameInput;
	private Button _clearDisplayNameBtn;
	private Label _statusLabel;

	// Nút cấu hình máy chủ gọn ở góc trên phải + Popup cài đặt IP (nằm ở nửa trên tránh bàn phím)
	private PanelContainer _serverChipPanel;
	private Button _serverChipBtn;
	private ColorRect _serverStatusDot;
	private Label _serverChipLabel;
	private Control _serverModalOverlay;
	private LineEdit _serverUrlInput;
	private Button _clearServerUrlBtn;
	private Label _serverModalStatusLabel;
	private Button _serverTestBtn;
	private Button _serverSaveBtn;
	private Button _serverCloudPresetBtn;
	private Button _serverUsbPresetBtn;

	// StyleBox mẫu để tô viền đỏ khi ô nhập sai & khôi phục lại ngay khi gõ
	private StyleBoxFlat _normalInputStyle;
	private StyleBoxFlat _focusInputStyle;
	private StyleBoxFlat _errorInputStyle;
	private StyleBoxFlat _normalPasswordStyle;
	private StyleBoxFlat _focusPasswordStyle;
	private StyleBoxFlat _errorPasswordStyle;

	private bool _isRegisterMode = false;
	private bool _isBusy = false;
	private bool _isTestingServer = false;
	private bool _isGooglePolling = false;
	private bool _hasBootstrapChecked = false;
	private string _defaultGoogleButtonText = "Đăng nhập bằng Google";
	private CancellationTokenSource _googleOAuthCts;
	private TaskCompletionSource<bool> _googleFocusSignal;

	// Xử lý tự đẩy form tránh bàn phím ảo trên Android màn hình ngang
	private bool _isMobile = false;
	private bool _hasObservedNativeKeyboardHeight = false;
	private float _currentKeyboardShift = 0f;
	private ulong _lastBackPressMs = 0;

	private const float LabelColumnWidth = 260f;
	private const float InputHeight = 66f;

	private static readonly Color ColorGold = new(1.0f, 0.78f, 0.17f, 1f);
	private static readonly Color ColorDarkText = new(0.13f, 0.13f, 0.13f, 1f);
	private static readonly Color ColorInfo = new(1.0f, 0.88f, 0.42f, 1f);
	private static readonly Color ColorError = new(1.0f, 0.45f, 0.42f, 1f);
	private static readonly Color ColorSuccess = new(0.48f, 0.96f, 0.68f, 1f);
	private static readonly Color ColorDotPending = new(1.0f, 0.82f, 0.28f, 1f);
	private static readonly Color ColorDotOnline = new(0.32f, 0.92f, 0.56f, 1f);
	private static readonly Color ColorDotOffline = new(1.0f, 0.38f, 0.36f, 1f);

	public override void _Ready()
	{
		AudioManager.Instance?.PlayBgm("lobby");
		_isMobile = OS.HasFeature("android") || OS.HasFeature("ios") || OS.HasFeature("mobile");

		_centerContainer = GetNode<CenterContainer>("CenterContainer");
		_mainVBox = GetNode<VBoxContainer>("CenterContainer/MainVBox");
		_titleLabel = GetNode<Label>("CenterContainer/MainVBox/Title");
		_accountInput = GetNode<LineEdit>("CenterContainer/MainVBox/AccountBox/AccountInput");
		_passwordInput = GetNode<LineEdit>("CenterContainer/MainVBox/PasswordBox/PasswordInput");
		_buttonsVBox = GetNode<VBoxContainer>("CenterContainer/MainVBox/ButtonsRow/ButtonsVBox");
		_loginButton = GetNode<Button>("CenterContainer/MainVBox/ButtonsRow/ButtonsVBox/Login");
		_registerButton = GetNode<Button>("CenterContainer/MainVBox/ButtonsRow/ButtonsVBox/Register");
		_googleButton = GetNode<Button>("CenterContainer/MainVBox/ButtonsRow/ButtonsVBox/LoginWithGoogle");
		if (!string.IsNullOrWhiteSpace(_googleButton.Text))
		{
			_defaultGoogleButtonText = _googleButton.Text;
		}
		_togglePasswordButton = GetNodeOrNull<Button>("CenterContainer/MainVBox/PasswordBox/PasswordInput/TogglePasswordButton");

		PrepareInputStyles();
		ConfigureBaseInputs();
		BuildDynamicFormUi();
		if (ApiClient.AllowCustomServerConfig)
		{
			BuildServerConfigUi();
		}

		_loginButton.Pressed += OnLoginButtonPressed;
		_registerButton.Pressed += OnRegisterButtonPressed;
		_googleButton.Pressed += OnGoogleButtonPressed;

		_accountInput.TextSubmitted += _ => _passwordInput.GrabFocus();
		_passwordInput.TextSubmitted += _ =>
		{
			if (_isRegisterMode && _confirmPasswordInput != null)
				_confirmPasswordInput.GrabFocus();
			else
				OnEnterSubmitted();
		};
		_accountInput.TextChanged += _ =>
		{
			ClearFieldError(_accountInput, isPasswordField: false);
			UpdateClearButtonVisibility(_accountInput, _clearAccountBtn);
		};
		_passwordInput.TextChanged += _ =>
		{
			ClearFieldError(_passwordInput, isPasswordField: true);
			ValidateConfirmPasswordLive();
		};

		if (_togglePasswordButton != null)
		{
			_togglePasswordButton.FocusMode = FocusModeEnum.None;
			_togglePasswordButton.Text = _passwordInput.Secret ? "Hiện" : "Ẩn";
			_togglePasswordButton.Pressed += OnTogglePasswordPressed;
		}

		// Chạm vùng nền trống để tự hạ bàn phím ảo
		_centerContainer.GuiInput += OnBackgroundGuiInput;

		var api = GetApiClient();
		string rememberedUser = !string.IsNullOrWhiteSpace(api?.CurrentUsername)
			? api.CurrentUsername
			: api?.LastUsername;
		if (!string.IsNullOrWhiteSpace(rememberedUser))
		{
			_accountInput.Text = rememberedUser;
		}
		UpdateClearButtonVisibility(_accountInput, _clearAccountBtn);

		MobileUiHelper.ConfigureMobileBackNavigation(this);
		MobileUiHelper.SetKeepScreenOn(false);
		ApplyLoginSafeArea();
		MobileUiHelper.WatchSafeArea(this, ApplyLoginSafeArea);
		UpdateModeUi();
		_ = ProbeInitialServerStatusAsync();
	}

	public override void _Process(double delta)
	{
		UpdateKeyboardAvoidance((float)delta);
	}

	public override void _GuiInput(InputEvent @event)
	{
		OnBackgroundGuiInput(@event);
	}

	public override void _ExitTree()
	{
		CancelGoogleOAuthInternal();
	}

	public override void _Notification(int what)
	{
		if (what == (int)MainLoop.NotificationApplicationFocusIn)
		{
			if (_isGooglePolling)
			{
				_googleFocusSignal?.TrySetResult(true);
			}
			return;
		}

		if (what == (int)NotificationWMGoBackRequest && MobileUiHelper.TryConsumeBackRequest())
		{
			if (_serverModalOverlay != null && _serverModalOverlay.Visible)
			{
				CloseServerModal();
				return;
			}

			if (GetViewport()?.GuiGetFocusOwner() is LineEdit)
			{
				DismissKeyboard();
				return;
			}

			if (_isGooglePolling)
			{
				CancelGoogleOAuth("Đã hủy đăng nhập Google.");
				return;
			}

			if (_isRegisterMode && !_isBusy)
			{
				SwitchMode(registerMode: false);
				return;
			}

			ulong now = Time.GetTicksMsec();
			if (_lastBackPressMs > 0 && now >= _lastBackPressMs && now - _lastBackPressMs <= 2200)
			{
				GetTree().Quit();
			}
			else
			{
				_lastBackPressMs = now;
				MobileUiHelper.HapticLight();
				if (_statusLabel != null)
				{
					_statusLabel.Text = "Bấm Quay lại lần nữa để thoát game";
					_statusLabel.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.56f, 1f));
				}
			}
		}
	}

	private void OnBackgroundGuiInput(InputEvent @event)
	{
		bool isTap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
			|| (@event is InputEventScreenTouch st && st.Pressed);
		if (!isTap) return;

		if (GetViewport()?.GuiGetFocusOwner() is LineEdit)
		{
			DismissKeyboard();
		}
	}

	private void DismissKeyboard()
	{
		if (GetViewport()?.GuiGetFocusOwner() is Control focused)
		{
			focused.ReleaseFocus();
		}
		DisplayServer.VirtualKeyboardHide();
	}

	private float _keyboardUnfocusHoldTimer = 0f;

	private void UpdateKeyboardAvoidance(float delta)
	{
		if (_centerContainer == null) return;

		bool modalOpen = _serverModalOverlay != null && _serverModalOverlay.Visible;
		var focused = GetViewport()?.GuiGetFocusOwner() as LineEdit;
		bool trackingMainForm = !modalOpen && focused != null && IsMainFormInput(focused);

		int kbHeightPx = DisplayServer.VirtualKeyboardGetHeight();
		if (kbHeightPx > 0)
		{
			_hasObservedNativeKeyboardHeight = true;
		}

		Vector2 vpSize = GetViewportRect().Size;
		Vector2I winSize = DisplayServer.WindowGetSize();

		float kbHeightVp = 0f;
		if (kbHeightPx > 0 && winSize.Y > 0)
		{
			kbHeightVp = kbHeightPx * (vpSize.Y / winSize.Y);
		}
		else if (_isMobile && trackingMainForm && !_hasObservedNativeKeyboardHeight)
		{
			// Fallback an toàn cho máy Android (MIUI/HyperOS) chạy immersive fullscreen trả về 0 dù bàn phím đang bật
			kbHeightVp = vpSize.Y * 0.52f;
		}

		float desiredShift = 0f;
		if (trackingMainForm && kbHeightVp > 0f)
		{
			_keyboardUnfocusHoldTimer = 0.24f;
			Rect2 rect = focused.GetGlobalRect();
			float unshiftedTop = rect.Position.Y + _currentKeyboardShift;
			float unshiftedBottom = rect.End.Y + _currentKeyboardShift;

			float safeBottomY = Mathf.Max(140f, vpSize.Y - kbHeightVp - 56f);
			if (unshiftedBottom > safeBottomY)
			{
				desiredShift = unshiftedBottom - safeBottomY;
			}

			// Giữ ô đang nhập cách mép trên ít nhất 44px để không bao giờ bị cắt chữ
			float maxShiftForTop = Mathf.Max(0f, unshiftedTop - 44f);
			desiredShift = Mathf.Min(desiredShift, maxShiftForTop);
		}
		else if (_currentKeyboardShift > 0.5f && _keyboardUnfocusHoldTimer > 0f)
		{
			_keyboardUnfocusHoldTimer = Mathf.Max(0f, _keyboardUnfocusHoldTimer - delta);
			desiredShift = _currentKeyboardShift;
		}

		float lerpFactor = Mathf.Min(1f, delta * 14f);
		float nextShift = Mathf.Abs(desiredShift - _currentKeyboardShift) < 0.5f
			? desiredShift
			: Mathf.Lerp(_currentKeyboardShift, desiredShift, lerpFactor);

		if (!Mathf.IsEqualApprox(nextShift, _currentKeyboardShift))
		{
			_currentKeyboardShift = nextShift;
			_centerContainer.OffsetTop = -_currentKeyboardShift;
			_centerContainer.OffsetBottom = -_currentKeyboardShift;

			if (_titleLabel != null)
			{
				float alpha = Mathf.Clamp(1f - (_currentKeyboardShift - 60f) / 140f, 0.12f, 1f);
				_titleLabel.Modulate = new Color(1f, 1f, 1f, alpha);
			}
		}
	}

	private bool IsMainFormInput(LineEdit edit)
	{
		return edit == _accountInput
			|| edit == _passwordInput
			|| edit == _confirmPasswordInput
			|| edit == _displayNameInput;
	}

	private void PrepareInputStyles()
	{
		_normalInputStyle = CloneStyleBox(_accountInput.GetThemeStylebox("normal"), contentMarginRight: 64f);
		_focusInputStyle = CloneStyleBox(_accountInput.GetThemeStylebox("focus"), contentMarginRight: 64f);
		_errorInputStyle = CloneStyleBox(_normalInputStyle, contentMarginRight: 64f, borderColor: ColorError, borderWidth: 3);

		_normalPasswordStyle = CloneStyleBox(_passwordInput.GetThemeStylebox("normal"), contentMarginRight: 95f);
		_focusPasswordStyle = CloneStyleBox(_passwordInput.GetThemeStylebox("focus"), contentMarginRight: 95f);
		_errorPasswordStyle = CloneStyleBox(_normalPasswordStyle, contentMarginRight: 95f, borderColor: ColorError, borderWidth: 3);
	}

	private static StyleBoxFlat CloneStyleBox(StyleBox source, float contentMarginRight, Color? borderColor = null, int? borderWidth = null)
	{
		StyleBoxFlat style = source is StyleBoxFlat flat
			? (StyleBoxFlat)flat.Duplicate()
			: new StyleBoxFlat
			{
				BgColor = Colors.White,
				CornerRadiusTopLeft = 12,
				CornerRadiusTopRight = 12,
				CornerRadiusBottomRight = 12,
				CornerRadiusBottomLeft = 12,
				ContentMarginLeft = 20f,
				ContentMarginTop = 10f,
				ContentMarginBottom = 10f
			};

		style.ContentMarginRight = contentMarginRight;
		if (borderColor.HasValue) style.BorderColor = borderColor.Value;
		if (borderWidth.HasValue)
		{
			style.BorderWidthLeft = borderWidth.Value;
			style.BorderWidthTop = borderWidth.Value;
			style.BorderWidthRight = borderWidth.Value;
			style.BorderWidthBottom = borderWidth.Value;
		}
		return style;
	}

	private void ConfigureBaseInputs()
	{
		// Đồng bộ độ rộng cột nhãn bên trái để mọi ô nhập thẳng hàng tuyệt đối
		if (GetNodeOrNull<Label>("CenterContainer/MainVBox/AccountBox/Label") is { } accLabel)
		{
			accLabel.CustomMinimumSize = new Vector2(LabelColumnWidth, 0);
			accLabel.AddThemeFontSizeOverride("font_size", 34);
		}
		if (GetNodeOrNull<Label>("CenterContainer/MainVBox/PasswordBox/Label") is { } passLabel)
		{
			passLabel.CustomMinimumSize = new Vector2(LabelColumnWidth, 0);
			passLabel.AddThemeFontSizeOverride("font_size", 34);
		}
		if (GetNodeOrNull<Control>("CenterContainer/MainVBox/ButtonsRow/Spacer") is { } spacer)
		{
			spacer.CustomMinimumSize = new Vector2(LabelColumnWidth, 0);
		}

		_accountInput.CustomMinimumSize = new Vector2(0, InputHeight);
		_accountInput.MaxLength = 32;
		_accountInput.PlaceholderText = "Nhập tên tài khoản (3-32 ký tự)";
		_accountInput.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Default;
		ApplyInputStyle(_accountInput, isPasswordField: false, hasError: false);
		_clearAccountBtn = AttachClearButton(_accountInput, () =>
		{
			_accountInput.Text = string.Empty;
			ClearFieldError(_accountInput, isPasswordField: false);
			UpdateClearButtonVisibility(_accountInput, _clearAccountBtn);
			_accountInput.GrabFocus();
		});

		_passwordInput.CustomMinimumSize = new Vector2(0, InputHeight);
		_passwordInput.MaxLength = 64;
		_passwordInput.PlaceholderText = "Nhập mật khẩu (tối thiểu 4 ký tự)";
		_passwordInput.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Password;
		ApplyInputStyle(_passwordInput, isPasswordField: true, hasError: false);

		_loginButton.CustomMinimumSize = new Vector2(0, InputHeight);
		_registerButton.CustomMinimumSize = new Vector2(0, InputHeight);
		_googleButton.CustomMinimumSize = new Vector2(0, InputHeight);
	}

	private void BuildDynamicFormUi()
	{
		// 0. Dòng phụ đề nhỏ cho chế độ Đăng ký (ngay dưới Title)
		_modeSubtitleLabel = new Label
		{
			Name = "ModeSubtitle",
			Text = "Tạo tài khoản tiểu thương mới",
			HorizontalAlignment = HorizontalAlignment.Center,
			Visible = false
		};
		_modeSubtitleLabel.AddThemeFontSizeOverride("font_size", 26);
		_modeSubtitleLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.93f, 0.84f, 0.95f));
		_modeSubtitleLabel.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.78f));
		_modeSubtitleLabel.AddThemeConstantOverride("outline_size", 4);
		_mainVBox.AddChild(_modeSubtitleLabel);
		_mainVBox.MoveChild(_modeSubtitleLabel, _titleLabel.GetIndex() + 1);

		// 1. Hàng "Nhập lại MK" (chỉ hiện ở chế độ Tạo tài khoản mới)
		_confirmPasswordRow = new HBoxContainer
		{
			Name = "ConfirmPasswordBox",
			Visible = false
		};
		var confirmLabel = CreateFieldLabel("Nhập lại MK:");
		_confirmPasswordInput = new LineEdit
		{
			PlaceholderText = "Nhập lại mật khẩu để xác nhận",
			CustomMinimumSize = new Vector2(0, InputHeight),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			Secret = true,
			MaxLength = 64,
			VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Password
		};
		_confirmPasswordInput.AddThemeColorOverride("font_color", ColorDarkText);
		_confirmPasswordInput.AddThemeFontSizeOverride("font_size", 32);
		ApplyInputStyle(_confirmPasswordInput, isPasswordField: true, hasError: false);

		_toggleConfirmPasswordBtn = CreateInnerActionButton("Hiện", width: 80f, rightInset: 15f, fontSize: 24, textColor: ColorGold);
		_toggleConfirmPasswordBtn.Pressed += OnToggleConfirmPasswordPressed;
		_confirmPasswordInput.AddChild(_toggleConfirmPasswordBtn);

		_confirmPasswordInput.TextSubmitted += _ =>
		{
			if (_displayNameInput != null && _displayNameRow.Visible)
				_displayNameInput.GrabFocus();
			else
				OnEnterSubmitted();
		};
		_confirmPasswordInput.TextChanged += _ => ValidateConfirmPasswordLive();

		_confirmPasswordRow.AddChild(confirmLabel);
		_confirmPasswordRow.AddChild(_confirmPasswordInput);

		// 2. Hàng "Tên hiển thị" (tùy chọn, chỉ hiện ở chế độ Tạo tài khoản mới)
		_displayNameRow = new HBoxContainer
		{
			Name = "DisplayNameBox",
			Visible = false
		};
		var dnLabel = CreateFieldLabel("Tên hiển thị:");
		_displayNameInput = new LineEdit
		{
			PlaceholderText = "Tùy chọn (2 - 24 ký tự)",
			CustomMinimumSize = new Vector2(0, InputHeight),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MaxLength = 24,
			VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Default
		};
		_displayNameInput.AddThemeColorOverride("font_color", ColorDarkText);
		_displayNameInput.AddThemeFontSizeOverride("font_size", 32);
		ApplyInputStyle(_displayNameInput, isPasswordField: false, hasError: false);

		_clearDisplayNameBtn = AttachClearButton(_displayNameInput, () =>
		{
			_displayNameInput.Text = string.Empty;
			ClearFieldError(_displayNameInput, isPasswordField: false);
			UpdateClearButtonVisibility(_displayNameInput, _clearDisplayNameBtn);
			_displayNameInput.GrabFocus();
		});
		_displayNameInput.TextSubmitted += _ => OnEnterSubmitted();
		_displayNameInput.TextChanged += _ =>
		{
			ClearFieldError(_displayNameInput, isPasswordField: false);
			UpdateClearButtonVisibility(_displayNameInput, _clearDisplayNameBtn);
		};

		_displayNameRow.AddChild(dnLabel);
		_displayNameRow.AddChild(_displayNameInput);

		int passwordIdx = GetNode("CenterContainer/MainVBox/PasswordBox").GetIndex();
		_mainVBox.AddChild(_confirmPasswordRow);
		_mainVBox.MoveChild(_confirmPasswordRow, passwordIdx + 1);
		_mainVBox.AddChild(_displayNameRow);
		_mainVBox.MoveChild(_displayNameRow, passwordIdx + 2);

		// 3. Nhãn trạng thái / thông báo lỗi ngay bên dưới cụm nút bấm
		var statusRow = new HBoxContainer { Name = "StatusRow" };
		statusRow.AddChild(new Control { CustomMinimumSize = new Vector2(LabelColumnWidth, 0) });

		_statusLabel = new Label
		{
			Text = string.Empty,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		_statusLabel.AddThemeFontSizeOverride("font_size", 26);
		_statusLabel.AddThemeColorOverride("font_color", ColorInfo);
		_statusLabel.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
		_statusLabel.AddThemeConstantOverride("outline_size", 4);
		statusRow.AddChild(_statusLabel);
		_mainVBox.AddChild(statusRow);

		// 4. Liên kết Chính sách quyền riêng tư gọn ở góc dưới phải (chuẩn Google Play)
		var privacyBtn = new Button
		{
			Name = "PrivacyPolicyLinkBtn",
			Text = "Chính sách quyền riêng tư",
			Flat = true,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		privacyBtn.AnchorLeft = 1f;
		privacyBtn.AnchorRight = 1f;
		privacyBtn.AnchorTop = 1f;
		privacyBtn.AnchorBottom = 1f;
		privacyBtn.OffsetLeft = -340f;
		privacyBtn.OffsetRight = -24f;
		privacyBtn.OffsetTop = -58f;
		privacyBtn.OffsetBottom = -14f;
		privacyBtn.AddThemeFontSizeOverride("font_size", 22);
		privacyBtn.AddThemeColorOverride("font_color", new Color(0.96f, 0.92f, 0.80f, 0.92f));
		privacyBtn.AddThemeColorOverride("font_hover_color", ColorGold);
		privacyBtn.AddThemeColorOverride("font_pressed_color", ColorGold);
		privacyBtn.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
		privacyBtn.AddThemeConstantOverride("outline_size", 4);
		privacyBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		privacyBtn.Pressed += OnPrivacyPolicyLinkPressed;
		AddChild(privacyBtn);
	}

	private void BuildServerConfigUi()
	{
		// 1. Nút chip gọn ở góc trên bên phải (chấm màu trạng thái + "Máy chủ ⚙")
		var chipPanel = new PanelContainer
		{
			Name = "ServerChip",
			MouseFilter = MouseFilterEnum.Ignore
		};
		_serverChipPanel = chipPanel;
		chipPanel.AnchorLeft = 1f;
		chipPanel.AnchorRight = 1f;
		chipPanel.AnchorTop = 0f;
		chipPanel.AnchorBottom = 0f;
		chipPanel.OffsetLeft = -236f;
		chipPanel.OffsetRight = -24f;
		chipPanel.OffsetTop = 20f;
		chipPanel.OffsetBottom = 72f;

		var chipBg = new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.09f, 0.14f, 0.72f),
			BorderColor = new Color(1f, 0.84f, 0.38f, 0.45f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 24,
			CornerRadiusTopRight = 24,
			CornerRadiusBottomRight = 24,
			CornerRadiusBottomLeft = 24,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 6,
			ContentMarginBottom = 6
		};
		chipPanel.AddThemeStyleboxOverride("panel", chipBg);

		var chipContent = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		chipContent.AddThemeConstantOverride("separation", 10);

		var dotWrap = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		_serverStatusDot = new ColorRect
		{
			CustomMinimumSize = new Vector2(14, 14),
			Color = ColorDotPending,
			MouseFilter = MouseFilterEnum.Ignore
		};
		dotWrap.AddChild(_serverStatusDot);

		_serverChipLabel = new Label
		{
			Text = "Máy chủ",
			MouseFilter = MouseFilterEnum.Ignore
		};
		_serverChipLabel.AddThemeFontSizeOverride("font_size", 22);
		_serverChipLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.95f, 0.98f, 0.95f));

		chipContent.AddChild(dotWrap);
		chipContent.AddChild(_serverChipLabel);
		chipPanel.AddChild(chipContent);

		_serverChipBtn = new Button
		{
			Name = "ServerChipHitBtn",
			Flat = true,
			FocusMode = FocusModeEnum.None
		};
		_serverChipBtn.SetAnchorsPreset(LayoutPreset.FullRect);
		_serverChipBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_serverChipBtn.Pressed += OpenServerModal;
		chipPanel.AddChild(_serverChipBtn);
		AddChild(chipPanel);

		// 2. Popup cấu hình IP (căn phía TRÊN màn hình nên bàn phím ảo Android không bao giờ che mất ô nhập IP)
		_serverModalOverlay = new Control
		{
			Name = "ServerConfigModal",
			Visible = false
		};
		_serverModalOverlay.SetAnchorsPreset(LayoutPreset.FullRect);

		var backdrop = new ColorRect
		{
			Color = new Color(0f, 0f, 0f, 0.62f),
			MouseFilter = MouseFilterEnum.Stop
		};
		backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
		backdrop.GuiInput += @event =>
		{
			bool isTap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch st && st.Pressed);
			if (!isTap) return;
			if (GetViewport()?.GuiGetFocusOwner() is LineEdit)
				DismissKeyboard();
			else
				CloseServerModal();
		};
		_serverModalOverlay.AddChild(backdrop);

		var card = new PanelContainer
		{
			Name = "ServerCard",
			MouseFilter = MouseFilterEnum.Stop
		};
		card.AnchorLeft = 0.5f;
		card.AnchorRight = 0.5f;
		card.AnchorTop = 0f;
		card.AnchorBottom = 0f;
		card.OffsetLeft = -460f;
		card.OffsetRight = 460f;
		card.OffsetTop = 44f;

		var cardStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.11f, 0.13f, 0.20f, 0.97f),
			BorderColor = ColorGold,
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

		var cardVBox = new VBoxContainer();
		cardVBox.AddThemeConstantOverride("separation", 14);

		// Header của popup
		var headerRow = new HBoxContainer();
		var modalTitle = new Label
		{
			Text = "Cấu hình Máy chủ (Dev)",
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		modalTitle.AddThemeFontSizeOverride("font_size", 32);
		modalTitle.AddThemeColorOverride("font_color", ColorGold);

		var closeBtn = new Button
		{
			Text = "Đóng",
			Flat = true,
			FocusMode = FocusModeEnum.None,
			CustomMinimumSize = new Vector2(88, 44)
		};
		closeBtn.AddThemeFontSizeOverride("font_size", 28);
		closeBtn.AddThemeColorOverride("font_color", new Color(0.92f, 0.92f, 0.95f, 0.9f));
		closeBtn.Pressed += CloseServerModal;

		headerRow.AddChild(modalTitle);
		headerRow.AddChild(closeBtn);
		cardVBox.AddChild(headerRow);

		var hintLabel = new Label
		{
			Text = "• Cloud (Mặc định): https://clash-of-turf.onrender.com (chơi qua 4G/Wi-Fi mọi nơi)\n• Dev nội bộ: http://<IP-Laptop>:3000 (Wi-Fi LAN) hoặc http://127.0.0.1:3000 (USB adb reverse)",
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		hintLabel.AddThemeFontSizeOverride("font_size", 21);
		hintLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.94f, 0.9f));
		cardVBox.AddChild(hintLabel);

		_serverUrlInput = new LineEdit
		{
			PlaceholderText = "VD: https://clash-of-turf.onrender.com",
			CustomMinimumSize = new Vector2(0, 62),
			VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Url
		};
		_serverUrlInput.AddThemeColorOverride("font_color", ColorDarkText);
		_serverUrlInput.AddThemeFontSizeOverride("font_size", 28);
		ApplyInputStyle(_serverUrlInput, isPasswordField: false, hasError: false);

		_clearServerUrlBtn = AttachClearButton(_serverUrlInput, () =>
		{
			_serverUrlInput.Text = string.Empty;
			UpdateClearButtonVisibility(_serverUrlInput, _clearServerUrlBtn);
			_serverUrlInput.GrabFocus();
		});
		_serverUrlInput.TextChanged += _ => UpdateClearButtonVisibility(_serverUrlInput, _clearServerUrlBtn);
		_serverUrlInput.TextSubmitted += _ => OnSaveServerUrlPressed();
		cardVBox.AddChild(_serverUrlInput);

		_serverModalStatusLabel = new Label
		{
			Text = string.Empty,
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		_serverModalStatusLabel.AddThemeFontSizeOverride("font_size", 22);
		_serverModalStatusLabel.AddThemeColorOverride("font_color", ColorInfo);
		cardVBox.AddChild(_serverModalStatusLabel);

		var actionsRow = new HBoxContainer();
		actionsRow.AddThemeConstantOverride("separation", 12);

		_serverCloudPresetBtn = CreateModalButton("Cloud (Render)", new Color(0.28f, 0.42f, 0.72f, 1f), Colors.White);
		_serverCloudPresetBtn.Pressed += () =>
		{
			_serverUrlInput.Text = ApiClient.ProductionBaseUrl;
			UpdateClearButtonVisibility(_serverUrlInput, _clearServerUrlBtn);
			SetModalStatus("Đã điền địa chỉ máy chủ Cloud Render.", ColorInfo);
		};

		_serverUsbPresetBtn = CreateModalButton("Local (127.0.0.1)", new Color(0.24f, 0.28f, 0.38f, 1f), Colors.White);
		_serverUsbPresetBtn.Pressed += () =>
		{
			_serverUrlInput.Text = ApiClient.LocalBaseUrl;
			UpdateClearButtonVisibility(_serverUrlInput, _clearServerUrlBtn);
			SetModalStatus("Đã điền địa chỉ Local mặc định.", ColorInfo);
		};

		_serverTestBtn = CreateModalButton("Kiểm tra", new Color(0.25f, 0.52f, 0.78f, 1f), Colors.White);
		_serverTestBtn.Pressed += () => _ = TestServerUrlAsync();

		_serverSaveBtn = CreateModalButton("Lưu & Đóng", new Color(0.32f, 0.80f, 0.58f, 1f), ColorDarkText);
		_serverSaveBtn.Pressed += OnSaveServerUrlPressed;

		actionsRow.AddChild(_serverCloudPresetBtn);
		actionsRow.AddChild(_serverUsbPresetBtn);
		actionsRow.AddChild(_serverTestBtn);
		actionsRow.AddChild(_serverSaveBtn);
		cardVBox.AddChild(actionsRow);

		card.AddChild(cardVBox);
		_serverModalOverlay.AddChild(card);
		AddChild(_serverModalOverlay);
	}

	private static Label CreateFieldLabel(string text)
	{
		var lbl = new Label
		{
			Text = text,
			CustomMinimumSize = new Vector2(LabelColumnWidth, 0)
		};
		lbl.AddThemeColorOverride("font_color", ColorGold);
		lbl.AddThemeFontSizeOverride("font_size", 34);
		return lbl;
	}

	private static Button CreateInnerActionButton(string text, float width, float rightInset, int fontSize, Color textColor)
	{
		var btn = new Button
		{
			Text = text,
			Flat = true,
			FocusMode = FocusModeEnum.None,
			CustomMinimumSize = new Vector2(width, 46)
		};
		btn.AnchorLeft = 1f;
		btn.AnchorRight = 1f;
		btn.AnchorTop = 0.5f;
		btn.AnchorBottom = 0.5f;
		btn.OffsetLeft = -(width + rightInset);
		btn.OffsetRight = -rightInset;
		btn.OffsetTop = -23f;
		btn.OffsetBottom = 23f;
		btn.AddThemeFontSizeOverride("font_size", fontSize);
		btn.AddThemeColorOverride("font_color", textColor);
		btn.AddThemeColorOverride("font_hover_color", new Color(0.25f, 0.15f, 0.38f, 1f));
		btn.AddThemeColorOverride("font_pressed_color", new Color(0.2f, 0.1f, 0.3f, 1f));
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		return btn;
	}

	private static Button AttachClearButton(LineEdit input, Action onClear)
	{
		var btn = CreateInnerActionButton("×", width: 46f, rightInset: 10f, fontSize: 34, textColor: new Color(0.45f, 0.45f, 0.50f, 0.9f));
		btn.Visible = false;
		btn.Pressed += onClear;
		input.AddChild(btn);
		return btn;
	}

	private static Button CreateModalButton(string text, Color bgColor, Color textColor)
	{
		var btn = new Button
		{
			Text = text,
			FocusMode = FocusModeEnum.None,
			CustomMinimumSize = new Vector2(0, 56),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		var normal = new StyleBoxFlat
		{
			BgColor = bgColor,
			CornerRadiusTopLeft = 12,
			CornerRadiusTopRight = 12,
			CornerRadiusBottomRight = 12,
			CornerRadiusBottomLeft = 12
		};
		var pressed = (StyleBoxFlat)normal.Duplicate();
		pressed.BgColor = bgColor.Darkened(0.16f);
		var hover = (StyleBoxFlat)normal.Duplicate();
		hover.BgColor = bgColor.Lightened(0.08f);

		btn.AddThemeStyleboxOverride("normal", normal);
		btn.AddThemeStyleboxOverride("pressed", pressed);
		btn.AddThemeStyleboxOverride("hover", hover);
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		btn.AddThemeFontSizeOverride("font_size", 24);
		btn.AddThemeColorOverride("font_color", textColor);
		btn.AddThemeColorOverride("font_hover_color", textColor);
		btn.AddThemeColorOverride("font_pressed_color", textColor);
		return btn;
	}

	private static void UpdateClearButtonVisibility(LineEdit input, Button clearBtn)
	{
		if (input == null || clearBtn == null) return;
		clearBtn.Visible = input.Editable && !string.IsNullOrEmpty(input.Text);
	}

	private void ApplyInputStyle(LineEdit input, bool isPasswordField, bool hasError)
	{
		if (input == null) return;
		var normal = hasError
			? (isPasswordField ? _errorPasswordStyle : _errorInputStyle)
			: (isPasswordField ? _normalPasswordStyle : _normalInputStyle);
		var focus = hasError
			? (isPasswordField ? _errorPasswordStyle : _errorInputStyle)
			: (isPasswordField ? _focusPasswordStyle : _focusInputStyle);

		if (normal != null) input.AddThemeStyleboxOverride("normal", normal);
		if (focus != null) input.AddThemeStyleboxOverride("focus", focus);
	}

	private void ClearFieldError(LineEdit input, bool isPasswordField)
	{
		ApplyInputStyle(input, isPasswordField, hasError: false);
	}

	private void MarkFieldError(LineEdit input, bool isPasswordField, string message)
	{
		ApplyInputStyle(input, isPasswordField, hasError: true);
		ShowStatus(message, ColorError);
		input?.GrabFocus();
	}

	private void ValidateConfirmPasswordLive()
	{
		if (!_isRegisterMode || _confirmPasswordInput == null) return;
		string confirm = _confirmPasswordInput.Text;
		if (string.IsNullOrEmpty(confirm))
		{
			ClearFieldError(_confirmPasswordInput, isPasswordField: true);
			return;
		}

		if (confirm != _passwordInput.Text)
		{
			ApplyInputStyle(_confirmPasswordInput, isPasswordField: true, hasError: true);
			ShowStatus("Mật khẩu nhập lại chưa khớp!", ColorError);
		}
		else
		{
			ClearFieldError(_confirmPasswordInput, isPasswordField: true);
			ShowStatus("Mật khẩu khớp.", ColorSuccess);
		}
	}

	private void ApplyLoginSafeArea()
	{
		Vector4 safe = MobileUiHelper.GetSafeAreaMargins(this);
		float leftExtra = MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 24f, extraGap: 6f, maxExtra: 64f);
		float rightExtra = MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 24f, extraGap: 6f, maxExtra: 64f);
		float topExtra = safe.Y > 14f ? MobileUiHelper.ComputeExtraInset(safe.Y, builtInMargin: 16f, extraGap: 4f, maxExtra: 28f) : 0f;
		if (_centerContainer != null && IsInstanceValid(_centerContainer))
		{
			_centerContainer.OffsetLeft = leftExtra;
			_centerContainer.OffsetRight = -rightExtra;
		}
		if (_serverChipPanel != null && IsInstanceValid(_serverChipPanel))
		{
			_serverChipPanel.OffsetLeft = -236f - rightExtra;
			_serverChipPanel.OffsetRight = -24f - rightExtra;
			_serverChipPanel.OffsetTop = 20f + topExtra;
			_serverChipPanel.OffsetBottom = 72f + topExtra;
		}
	}

	private void OpenServerModal()
	{
		if (_serverModalOverlay == null) return;
		DismissKeyboard();
		var api = GetApiClient();
		string currentUrl = api?.BaseUrl ?? ApiClient.DefaultBaseUrl;
		_serverUrlInput.Text = currentUrl;
		UpdateClearButtonVisibility(_serverUrlInput, _clearServerUrlBtn);
		SetModalStatus($"Hiện tại: {currentUrl}", ColorInfo);
		_serverModalOverlay.Visible = true;
		_serverModalOverlay.MoveToFront();
	}

	private void CloseServerModal()
	{
		DismissKeyboard();
		if (_serverModalOverlay != null)
		{
			_serverModalOverlay.Visible = false;
		}
	}

	private async Task TestServerUrlAsync()
	{
		if (_isTestingServer) return;
		string candidate = _serverUrlInput?.Text.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(candidate))
		{
			SetModalStatus("Vui lòng nhập địa chỉ máy chủ trước khi kiểm tra!", ColorError);
			return;
		}

		var api = GetApiClient();
		if (api == null) return;

		_isTestingServer = true;
		if (_serverTestBtn != null) _serverTestBtn.Disabled = true;
		SetModalStatus("Đang kiểm tra kết nối...", ColorInfo);

		var res = await api.ProbeServerAsync(candidate);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		_isTestingServer = false;
		if (_serverTestBtn != null) _serverTestBtn.Disabled = false;

		if (res.Success)
		{
			SetModalStatus("Kết nối máy chủ thành công! Hãy bấm 'Lưu & Đóng'.", ColorSuccess);
		}
		else
		{
			SetModalStatus(res.Message, ColorError);
		}
	}

	private void OnSaveServerUrlPressed()
	{
		string candidate = _serverUrlInput?.Text.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(candidate))
		{
			SetModalStatus("Vui lòng nhập địa chỉ máy chủ hợp lệ!", ColorError);
			return;
		}

		var api = GetApiClient();
		api?.SetBaseUrl(candidate);
		CloseServerModal();
		ShowStatus($"Đã lưu máy chủ: {api?.BaseUrl}", ColorSuccess);
		_ = ProbeInitialServerStatusAsync();
	}

	private async Task ProbeInitialServerStatusAsync()
	{
		var api = GetApiClient();
		if (api == null) return;

		SetServerDotColor(ColorDotPending);
		var res = await api.GetBootstrapAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		if (res.Success && res.Data != null)
		{
			var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
			data?.ApplyServerBootstrap(res.Data);
			_hasBootstrapChecked = true;
		}
		SetServerDotColor(res.Success ? ColorDotOnline : ColorDotOffline);
		UpdateGoogleButtonState();
	}

	private void SetServerDotColor(Color color)
	{
		if (IsInstanceValid(_serverStatusDot))
		{
			_serverStatusDot.Color = color;
		}
	}

	private void SetModalStatus(string message, Color color)
	{
		if (!IsInstanceValid(_serverModalStatusLabel)) return;
		_serverModalStatusLabel.Text = message;
		_serverModalStatusLabel.AddThemeColorOverride("font_color", color);
	}

	private void OnTogglePasswordPressed()
	{
		_passwordInput.Secret = !_passwordInput.Secret;
		if (_togglePasswordButton != null)
		{
			_togglePasswordButton.Text = _passwordInput.Secret ? "Hiện" : "Ẩn";
		}
	}

	private void OnToggleConfirmPasswordPressed()
	{
		if (_confirmPasswordInput == null) return;
		_confirmPasswordInput.Secret = !_confirmPasswordInput.Secret;
		if (_toggleConfirmPasswordBtn != null)
		{
			_toggleConfirmPasswordBtn.Text = _confirmPasswordInput.Secret ? "Hiện" : "Ẩn";
		}
	}

	private void OnEnterSubmitted()
	{
		if (_isBusy) return;
		DismissKeyboard();
		if (_isRegisterMode)
			_ = SubmitRegisterAsync();
		else
			_ = SubmitLoginAsync();
	}

	private void OnLoginButtonPressed()
	{
		if (_isBusy) return;
		DismissKeyboard();

		if (_isRegisterMode)
		{
			SwitchMode(registerMode: false);
			return;
		}

		_ = SubmitLoginAsync();
	}

	private void OnRegisterButtonPressed()
	{
		if (_isBusy) return;
		DismissKeyboard();

		if (!_isRegisterMode)
		{
			SwitchMode(registerMode: true);
			return;
		}

		_ = SubmitRegisterAsync();
	}

	private void SwitchMode(bool registerMode)
	{
		_isRegisterMode = registerMode;
		ClearAllFieldErrors();
		if (!registerMode && _confirmPasswordInput != null)
		{
			_confirmPasswordInput.Text = string.Empty;
		}
		UpdateModeUi();
		ShowStatus(
			registerMode ? "Điền thông tin để tạo tài khoản tiểu thương mới." : string.Empty,
			ColorInfo);
	}

	private void OnPrivacyPolicyLinkPressed()
	{
		var api = GetApiClient();
		string url = api?.PrivacyPolicyUrl ?? $"{ApiClient.ProductionBaseUrl}/privacy";
		OS.ShellOpen(url);
	}

	private void OnGoogleButtonPressed()
	{
		if (_isGooglePolling)
		{
			CancelGoogleOAuth("Đã hủy đăng nhập Google.");
			return;
		}

		if (_isBusy) return;
		DismissKeyboard();
		_ = SubmitGoogleLoginAsync();
	}

	private void CancelGoogleOAuthInternal()
	{
		_isGooglePolling = false;
		var cts = _googleOAuthCts;
		_googleOAuthCts = null;
		if (cts != null)
		{
			try { cts.Cancel(); } catch { }
			try { cts.Dispose(); } catch { }
		}
		_googleFocusSignal?.TrySetResult(false);
		_googleFocusSignal = null;
	}

	private void CancelGoogleOAuth(string message)
	{
		CancelGoogleOAuthInternal();
		SetBusy(false, message, ColorInfo);
	}

	private async Task SubmitGoogleLoginAsync()
	{
		ClearAllFieldErrors();
		var api = GetApiClient();
		if (api == null)
		{
			ShowStatus("Không thể khởi động kết nối, vui lòng mở lại game!", ColorError);
			return;
		}

		SetBusy(true, "Đang khởi tạo đăng nhập Google...");
		var startRes = await api.StartGoogleOAuthAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		if (!startRes.Success || string.IsNullOrWhiteSpace(startRes.Data?.AuthUrl) || string.IsNullOrWhiteSpace(startRes.Data?.PollToken))
		{
			if (startRes.IsNetworkError)
			{
				SetServerDotColor(ColorDotOffline);
				SetBusy(false, FormatNetworkErrorMessage(startRes.Message), ColorError);
			}
			else
			{
				SetServerDotColor(ColorDotOnline);
				SetBusy(
					false,
					string.IsNullOrWhiteSpace(startRes.Message)
						? "Không thể khởi tạo đăng nhập Google lúc này!"
						: startRes.Message,
					ColorError);
			}
			return;
		}

		SetServerDotColor(ColorDotOnline);

		Error openErr = OS.ShellOpen(startRes.Data.AuthUrl);
		if (openErr != Error.Ok)
		{
			SetBusy(false, "Không mở được trình duyệt để đăng nhập Google!", ColorError);
			return;
		}

		CancelGoogleOAuthInternal();
		var cts = new CancellationTokenSource();
		_googleOAuthCts = cts;
		_isGooglePolling = true;
		UpdateGoogleButtonState();
		ShowStatus("Đã mở trình duyệt Google. Hãy chọn tài khoản rồi quay lại game!", ColorInfo);

		int expiresIn = Mathf.Clamp(startRes.Data.ExpiresInSeconds > 0 ? startRes.Data.ExpiresInSeconds : 300, 60, 300);
		DateTime deadline = DateTime.UtcNow.AddSeconds(expiresIn);
		string pollToken = startRes.Data.PollToken;

		try
		{
			while (!cts.IsCancellationRequested && DateTime.UtcNow < deadline)
			{
				var focusSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				_googleFocusSignal = focusSignal;
				using (var waitCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
				{
					try
					{
						Task delayTask = Task.Delay(1800, waitCts.Token);
						await Task.WhenAny(delayTask, focusSignal.Task);
						waitCts.Cancel();
					}
					catch (OperationCanceledException)
					{
						return;
					}
					finally
					{
						if (_googleFocusSignal == focusSignal)
						{
							_googleFocusSignal = null;
						}
					}
				}

				if (cts.IsCancellationRequested || !IsInstanceValid(this) || !IsInsideTree()) return;

				var pollRes = await api.PollGoogleOAuthAsync(pollToken);
				if (cts.IsCancellationRequested || !IsInstanceValid(this) || !IsInsideTree()) return;

				if (pollRes.Success && pollRes.Data != null)
				{
					string status = (pollRes.Data.Status ?? string.Empty).Trim().ToLowerInvariant();
					if (status == "completed")
					{
						CancelGoogleOAuthInternal();
						if (pollRes.Data.Data?.IsNewUser == true)
						{
							var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
							if (data != null)
							{
								data.PendingInitialNameSetup = true;
							}
						}
						SetBusy(true, "Đã xác thực Google! Đang tải hồ sơ...");
						await FetchProfileAndEnterLobbyAsync(api);
						return;
					}

					if (status == "error")
					{
						CancelGoogleOAuthInternal();
						SetBusy(
							false,
							string.IsNullOrWhiteSpace(pollRes.Data.Message)
								? "Đăng nhập Google thất bại!"
								: pollRes.Data.Message,
							ColorError);
						return;
					}

					if (status == "expired")
					{
						CancelGoogleOAuthInternal();
						SetBusy(false, "Phiên đăng nhập Google đã hết hạn. Vui lòng thử lại!", ColorError);
						return;
					}

					continue;
				}

				if (!pollRes.Success && !pollRes.IsNetworkError)
				{
					CancelGoogleOAuthInternal();
					SetBusy(
						false,
						string.IsNullOrWhiteSpace(pollRes.Message)
							? "Không thể kiểm tra trạng thái đăng nhập Google!"
							: pollRes.Message,
						ColorError);
					return;
				}
			}

			if (!cts.IsCancellationRequested && IsInstanceValid(this) && IsInsideTree())
			{
				CancelGoogleOAuthInternal();
				SetBusy(false, "Hết thời gian chờ đăng nhập Google. Vui lòng thử lại!", ColorError);
			}
		}
		catch (OperationCanceledException)
		{
			// Người dùng bấm Hủy hoặc thoát màn hình
		}
	}

	private async Task SubmitLoginAsync()
	{
		ClearAllFieldErrors();
		string username = _accountInput.Text.Trim();
		string password = _passwordInput.Text;

		if (string.IsNullOrEmpty(username))
		{
			MarkFieldError(_accountInput, isPasswordField: false, "Vui lòng nhập tên tài khoản!");
			return;
		}
		if (string.IsNullOrEmpty(password))
		{
			MarkFieldError(_passwordInput, isPasswordField: true, "Vui lòng nhập mật khẩu!");
			return;
		}

		var api = GetApiClient();
		if (api == null)
		{
			ShowStatus("Không thể khởi động kết nối, vui lòng mở lại game!", ColorError);
			return;
		}

		SetBusy(true, "Đang đăng nhập...");
		var loginRes = await api.LoginAsync(username, password);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		if (!loginRes.Success)
		{
			if (loginRes.IsNetworkError)
			{
				SetServerDotColor(ColorDotOffline);
				SetBusy(false, FormatNetworkErrorMessage(loginRes.Message), ColorError);
			}
			else
			{
				SetServerDotColor(ColorDotOnline);
				SetBusy(false, loginRes.Message, ColorError);
			}
			return;
		}

		SetServerDotColor(ColorDotOnline);
		await FetchProfileAndEnterLobbyAsync(api);
	}

	private async Task SubmitRegisterAsync()
	{
		ClearAllFieldErrors();
		string username = _accountInput.Text.Trim();
		string password = _passwordInput.Text;
		string confirmPassword = _confirmPasswordInput?.Text ?? string.Empty;

		if (username.Length < 3 || username.Length > 32)
		{
			MarkFieldError(_accountInput, isPasswordField: false, "Tên tài khoản cần từ 3 đến 32 ký tự!");
			return;
		}
		if (password.Length < 4 || password.Length > 64)
		{
			MarkFieldError(_passwordInput, isPasswordField: true, "Mật khẩu phải có từ 4 đến 64 ký tự!");
			return;
		}
		if (confirmPassword != password)
		{
			MarkFieldError(_confirmPasswordInput, isPasswordField: true, "Mật khẩu nhập lại không khớp!");
			return;
		}

		var api = GetApiClient();
		if (api == null)
		{
			ShowStatus("Không thể khởi động kết nối, vui lòng mở lại game!", ColorError);
			return;
		}

		SetBusy(true, "Đang tạo tài khoản mới...");
		var regRes = await api.RegisterAsync(username, password, null);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		if (!regRes.Success)
		{
			if (regRes.IsNetworkError)
			{
				SetServerDotColor(ColorDotOffline);
				SetBusy(false, FormatNetworkErrorMessage(regRes.Message), ColorError);
			}
			else
			{
				SetServerDotColor(ColorDotOnline);
				SetBusy(false, regRes.Message, ColorError);
			}
			return;
		}

		SetServerDotColor(ColorDotOnline);
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (data != null)
		{
			data.PendingInitialNameSetup = true;
		}
		await FetchProfileAndEnterLobbyAsync(api);
	}

	private static string FormatNetworkErrorMessage(string fallbackMessage)
	{
		if (ApiClient.AllowCustomServerConfig)
		{
			return "Không kết nối được máy chủ! Bấm 'Máy chủ' góc trên phải để kiểm tra hoặc đổi địa chỉ.";
		}
		return string.IsNullOrWhiteSpace(fallbackMessage)
			? "Không kết nối được mạng! Kiểm tra Wi-Fi/4G rồi thử lại nhé."
			: fallbackMessage;
	}

	private async Task FetchProfileAndEnterLobbyAsync(ApiClient api)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (data != null && !data.HasServerBootstrap)
		{
			if (api.LastBootstrap != null)
			{
				data.ApplyServerBootstrap(api.LastBootstrap);
			}
			else
			{
				var bootRes = await api.GetBootstrapAsync();
				if (!IsInstanceValid(this) || !IsInsideTree()) return;
				if (bootRes.Success && bootRes.Data != null)
				{
					data.ApplyServerBootstrap(bootRes.Data);
				}
			}
		}

		ShowStatus("Đang tải hồ sơ tiểu thương...", ColorInfo);
		var profileRes = await api.GetFullProfileAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		if (!profileRes.Success || profileRes.Data?.Profile == null)
		{
			SetBusy(false, profileRes.Message ?? "Không tải được hồ sơ người chơi!", ColorError);
			return;
		}

		data?.ApplyServerProfile(profileRes.Data);

		ShowStatus($"Đăng nhập thành công! Chào mừng {data?.PlayerName}!", ColorSuccess);
		await ToSignal(GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
	}

	private void ClearAllFieldErrors()
	{
		ClearFieldError(_accountInput, isPasswordField: false);
		ClearFieldError(_passwordInput, isPasswordField: true);
		ClearFieldError(_confirmPasswordInput, isPasswordField: true);
		ClearFieldError(_displayNameInput, isPasswordField: false);
	}

	private void UpdateModeUi()
	{
		if (_titleLabel != null)
		{
			_titleLabel.Text = _isRegisterMode ? "Clash of Turf" : "Clash of\nTurf";
			_titleLabel.AddThemeFontSizeOverride("font_size", _isRegisterMode ? 86 : 152);
		}
		if (_modeSubtitleLabel != null)
		{
			_modeSubtitleLabel.Visible = _isRegisterMode;
		}
		if (_mainVBox != null)
		{
			_mainVBox.AddThemeConstantOverride("separation", _isRegisterMode ? 14 : 22);
		}

		if (_confirmPasswordRow != null) _confirmPasswordRow.Visible = _isRegisterMode;
		// Tên trong game sẽ được đặt qua modal riêng ngay khi vừa tạo tài khoản và vào Sảnh
		if (_displayNameRow != null) _displayNameRow.Visible = false;

		if (_isRegisterMode)
		{
			// Đưa nút hành động chính "Xác nhận tạo tài khoản" lên đầu cụm nút
			_buttonsVBox?.MoveChild(_registerButton, 0);
			_buttonsVBox?.MoveChild(_loginButton, 1);
			_registerButton.Text = "Xác nhận tạo tài khoản";
			_loginButton.Text = "← Đã có tài khoản? Quay lại đăng nhập";
		}
		else
		{
			_buttonsVBox?.MoveChild(_loginButton, 0);
			_buttonsVBox?.MoveChild(_registerButton, 1);
			_loginButton.Text = "Đăng nhập";
			_registerButton.Text = "Tạo tài khoản mới";
		}

		UpdateGoogleButtonState();
	}

	private void UpdateGoogleButtonState()
	{
		if (!IsInstanceValid(_googleButton)) return;

		if (_isRegisterMode)
		{
			_googleButton.Visible = false;
			return;
		}

		if (_isGooglePolling)
		{
			_googleButton.Visible = true;
			_googleButton.Disabled = false;
			_googleButton.Text = "Hủy đăng nhập Google";
			return;
		}

		bool googleEnabled = GetApiClient()?.IsGoogleAuthEnabled ?? false;
		bool shouldShow = googleEnabled || OS.IsDebugBuild() || !_hasBootstrapChecked;
		_googleButton.Visible = shouldShow;
		_googleButton.Disabled = _isBusy;
		_googleButton.Text = _defaultGoogleButtonText;
	}

	private void SetBusy(bool busy, string message = null, Color? color = null)
	{
		_isBusy = busy;
		if (_loginButton != null) _loginButton.Disabled = busy;
		if (_registerButton != null) _registerButton.Disabled = busy;
		if (_accountInput != null) _accountInput.Editable = !busy;
		if (_passwordInput != null) _passwordInput.Editable = !busy;
		if (_confirmPasswordInput != null) _confirmPasswordInput.Editable = !busy;
		if (_displayNameInput != null) _displayNameInput.Editable = !busy;

		UpdateGoogleButtonState();
		UpdateClearButtonVisibility(_accountInput, _clearAccountBtn);
		UpdateClearButtonVisibility(_displayNameInput, _clearDisplayNameBtn);

		if (message != null)
		{
			ShowStatus(message, color ?? ColorInfo);
		}
	}

	private void ShowStatus(string message, Color color)
	{
		if (!IsInstanceValid(_statusLabel)) return;
		_statusLabel.Text = message;
		_statusLabel.AddThemeColorOverride("font_color", color);
	}

	private ApiClient GetApiClient()
	{
		return ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
	}
}
