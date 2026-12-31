using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

public partial class LoadingScreen : Control
{
	private static readonly Texture2D TexBtnGreen = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexBtnTeal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");

	private VBoxContainer _mainVBox;
	private ProgressBar _progressBar;
	private Label _statusLabel;
	private HBoxContainer _retryActionsRow;
	private Button _retryBtn;
	private Button _goLoginBtn;
	private Control _tipPanel;
	private Label _tipLabel;
	private Tween _progressTween;

	private int _bootRunId = 0;
	private float _tipElapsed = 0f;
	private int _tipStartIndex = 0;
	private int _tipShownIndex = -1;

	public override void _Ready()
	{
		AudioManager.Instance?.PlayBgm("lobby");
		MobileUiHelper.ConfigureMobileBackNavigation(this);
		MobileUiHelper.SetKeepScreenOn(true);

		_mainVBox = GetNode<VBoxContainer>("CenterContainer/MainVBox");
		_progressBar = GetNode<ProgressBar>("CenterContainer/MainVBox/ProgressBar");
		_statusLabel = GetNode<Label>("CenterContainer/MainVBox/StatusLabel");

		BuildRetryControls();
		BuildRotatingTipBanner();
		MobileUiHelper.WatchSafeArea(this, ApplyTipSafeArea);
		ApplyTipSafeArea();

		_progressBar.Value = 0;
		_ = RunBootFlowAsync();
	}

	public override void _ExitTree()
	{
		_bootRunId++;
		_progressTween?.Kill();
	}

	public override void _Notification(int what)
	{
		if (what == (int)NotificationWMGoBackRequest && IsInsideTree() && MobileUiHelper.TryConsumeBackRequest())
		{
			if (MobileUiHelper.TryDismissTopGlobalOverlay(this)) return;
			if (_retryActionsRow != null && _retryActionsRow.Visible)
			{
				GetTree()?.Quit();
			}
		}
	}

	public override void _Process(double delta)
	{
		if (_tipLabel == null || MobileUiHelper.GameplayTips.Length == 0) return;

		_tipElapsed += (float)delta;
		int nextTip = (_tipStartIndex + (int)(_tipElapsed / 4.2f)) % MobileUiHelper.GameplayTips.Length;
		if (nextTip != _tipShownIndex)
		{
			_tipShownIndex = nextTip;
			string tipText = MobileUiHelper.GetGameplayTip(nextTip);
			var tw = _tipLabel.CreateTween();
			tw.TweenProperty(_tipLabel, "modulate:a", 0f, 0.16f);
			tw.TweenCallback(Callable.From(() =>
			{
				if (IsInstanceValid(_tipLabel)) _tipLabel.Text = tipText;
			}));
			tw.TweenProperty(_tipLabel, "modulate:a", 1f, 0.20f);
		}
	}

	private void BuildRetryControls()
	{
		_retryActionsRow = new HBoxContainer
		{
			Name = "RetryActionsRow",
			Alignment = BoxContainer.AlignmentMode.Center,
			Visible = false
		};
		_retryActionsRow.AddThemeConstantOverride("separation", 24);
		_mainVBox.AddChild(_retryActionsRow);

		_retryBtn = CreateActionBtn("Thử lại", TexBtnGreen, new Color(0.16f, 0.56f, 0.30f, 1f), 250f);
		_retryBtn.Pressed += () =>
		{
			_retryActionsRow.Visible = false;
			_progressBar.Value = 0;
			_ = RunBootFlowAsync();
		};
		_retryActionsRow.AddChild(_retryBtn);

		_goLoginBtn = CreateActionBtn("Vào đăng nhập", TexBtnTeal, new Color(0.14f, 0.42f, 0.52f, 1f), 280f);
		_goLoginBtn.Pressed += () =>
		{
			_bootRunId++;
			GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
		};
		_retryActionsRow.AddChild(_goLoginBtn);
	}

	private static Button CreateActionBtn(string text, Texture2D tex, Color fallbackBg, float width)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(width, 72f),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (MobileUiHelper.DisplayFont != null) btn.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
		btn.AddThemeFontSizeOverride("font_size", 28);
		btn.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.92f, 1f));
		btn.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.14f, 0.10f, 0.94f));
		btn.AddThemeConstantOverride("outline_size", 4);
		StyleBox style = tex != null
			? new StyleBoxTexture
			{
				Texture = tex,
				TextureMarginLeft = 36,
				TextureMarginTop = 16,
				TextureMarginRight = 36,
				TextureMarginBottom = 16,
				ContentMarginLeft = 22,
				ContentMarginRight = 22,
				ContentMarginTop = 10,
				ContentMarginBottom = 10
			}
			: new StyleBoxFlat
			{
				BgColor = fallbackBg,
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomRight = 14,
				CornerRadiusBottomLeft = 14
			};
		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", style);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		UIButtonHelper.AttachBounceEffect(btn);
		return btn;
	}

	private void BuildRotatingTipBanner()
	{
		_tipPanel = MobileUiHelper.CreateSoftScrimBanner(
			"BootTipBanner",
			out _tipLabel,
			fontSize: 24,
			padX: 72f,
			padY: 16f);
		AddChild(_tipPanel);
		_tipPanel.SetAnchorsPreset(LayoutPreset.CenterBottom);
		_tipPanel.OffsetLeft = -620f;
		_tipPanel.OffsetRight = 620f;
		_tipPanel.OffsetTop = -98f;
		_tipPanel.OffsetBottom = -18f;

		if (MobileUiHelper.GameplayTips.Length > 0)
		{
			_tipStartIndex = (int)(Time.GetTicksMsec() % (ulong)MobileUiHelper.GameplayTips.Length);
			_tipShownIndex = _tipStartIndex;
			_tipLabel.Text = MobileUiHelper.GetGameplayTip(_tipShownIndex);
		}
	}

	private void ApplyTipSafeArea()
	{
		if (!IsInstanceValid(_tipPanel) || !IsInsideTree()) return;
		Vector4 safe = MobileUiHelper.GetSafeAreaMargins(this);
		float bottomExtra = MobileUiHelper.ComputeExtraInset(safe.W, builtInMargin: 20f, extraGap: 6f, maxExtra: 32f);
		_tipPanel.OffsetBottom = -(18f + bottomExtra);
		_tipPanel.OffsetTop = -(98f + bottomExtra);
	}

	private void AnimateProgressTo(double targetValue, double durationSec)
	{
		if (!IsInstanceValid(_progressBar)) return;
		_progressTween?.Kill();
		_progressTween = CreateTween();
		_progressTween.TweenProperty(_progressBar, "value", targetValue, durationSec)
			.SetTrans(Tween.TransitionType.Cubic)
			.SetEase(Tween.EaseType.Out);
	}

	private async Task RunBootFlowAsync()
	{
		int runId = ++_bootRunId;
		if (_retryActionsRow != null) _retryActionsRow.Visible = false;

		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");

		// 1. Khởi động & tải dữ liệu trò chơi
		SetStatus("Đang khởi động trò chơi...");
		AnimateProgressTo(18.0, 0.35);
		await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
		if (IsCancelled(runId)) return;

		SetStatus("Đang tải dữ liệu trò chơi...");
		AnimateProgressTo(38.0, 0.65);

		if (api != null)
		{
			var bootTask = api.GetBootstrapAsync();
			_ = TrackSlowWarmupAsync(bootTask, runId);

			var bootRes = await bootTask;
			if (IsCancelled(runId)) return;

			if (bootRes.Success && bootRes.Data != null)
			{
				data?.ApplyServerBootstrap(bootRes.Data);
			}
			else if (bootRes.StatusCode == 503)
			{
				SetStatus("Trò chơi đang bảo trì, vui lòng quay lại sau!");
				if (_retryActionsRow != null) _retryActionsRow.Visible = true;
				return;
			}
			else if (bootRes.IsNetworkError)
			{
				SetStatus("Không có kết nối mạng. Vui lòng kiểm tra và thử lại!");
				if (_retryActionsRow != null) _retryActionsRow.Visible = true;
				return;
			}
		}

		// 2. Nếu máy đã lưu phiên đăng nhập trước đó -> kiểm tra và mở thẳng vào Sảnh
		if (api != null && api.HasSavedSession)
		{
			SetStatus("Đang đăng nhập tự động...");
			AnimateProgressTo(78.0, 0.55);

			var profileRes = await api.GetFullProfileAsync();
			if (IsCancelled(runId)) return;

			if (profileRes.Success && profileRes.Data?.Profile != null)
			{
				data?.ApplyServerProfile(profileRes.Data);
				SetStatus($"Chào mừng trở lại, {data?.PlayerName ?? "người chơi"}!");
				AnimateProgressTo(100.0, 0.40);
				await ToSignal(GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
				if (IsCancelled(runId)) return;
				GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
				return;
			}

			if (profileRes.IsNetworkError)
			{
				SetStatus("Kết nối gián đoạn, chưa tải được dữ liệu. Vui lòng thử lại!");
				if (_retryActionsRow != null) _retryActionsRow.Visible = true;
				return;
			}

			SetStatus("Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại...");
			AnimateProgressTo(100.0, 0.55);
			await ToSignal(GetTree().CreateTimer(0.95), SceneTreeTimer.SignalName.Timeout);
			if (IsCancelled(runId)) return;
			GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
			return;
		}

		// 3. Chưa đăng nhập -> chuyển mượt sang màn đăng nhập
		SetStatus("Đang chuyển đến màn hình đăng nhập...");
		AnimateProgressTo(100.0, 0.50);
		await ToSignal(GetTree().CreateTimer(0.55), SceneTreeTimer.SignalName.Timeout);
		if (IsCancelled(runId)) return;
		GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
	}

	private async Task TrackSlowWarmupAsync(Task bootTask, int runId)
	{
		await ToSignal(GetTree().CreateTimer(3.5), SceneTreeTimer.SignalName.Timeout);
		if (IsCancelled(runId) || bootTask.IsCompleted) return;
		SetStatus("Đang kết nối, vui lòng đợi giây lát...");
		AnimateProgressTo(58.0, 7.5);

		await ToSignal(GetTree().CreateTimer(8.5), SceneTreeTimer.SignalName.Timeout);
		if (IsCancelled(runId) || bootTask.IsCompleted) return;
		SetStatus("Đang chuẩn bị dữ liệu, sắp hoàn tất...");
		AnimateProgressTo(74.0, 11.0);

		await ToSignal(GetTree().CreateTimer(12.0), SceneTreeTimer.SignalName.Timeout);
		if (IsCancelled(runId) || bootTask.IsCompleted) return;
		SetStatus("Kết nối hơi chậm, vui lòng chờ thêm chút nữa...");
		AnimateProgressTo(84.0, 14.0);
	}

	private bool IsCancelled(int runId)
	{
		return runId != _bootRunId || !IsInstanceValid(this) || !IsInsideTree();
	}

	private void SetStatus(string text)
	{
		if (IsInstanceValid(_statusLabel))
		{
			_statusLabel.Text = text;
		}
	}
}
