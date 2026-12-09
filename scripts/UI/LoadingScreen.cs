using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;

public partial class LoadingScreen : Control
{
	private ProgressBar _progressBar;
	private Label _statusLabel;
	private Tween _progressTween;

	public override void _Ready()
	{
		_progressBar = GetNode<ProgressBar>("CenterContainer/MainVBox/ProgressBar");
		_statusLabel = GetNode<Label>("CenterContainer/MainVBox/StatusLabel");

		_progressBar.Value = 0;
		_ = RunBootFlowAsync();
	}

	public override void _ExitTree()
	{
		_progressTween?.Kill();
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
		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");

		SetStatus("Đang kết nối máy chủ...");
		AnimateProgressTo(35.0, 0.55);

		if (api != null)
		{
			var bootTask = api.GetBootstrapAsync();
			_ = NotifyIfSlowColdStartAsync(bootTask);

			var bootRes = await bootTask;
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (bootRes.Success && bootRes.Data != null)
			{
				data?.ApplyServerBootstrap(bootRes.Data);
			}
			else if (bootRes.IsNetworkError)
			{
				SetStatus("Chưa kết nối được máy chủ, đang mở màn đăng nhập...");
				AnimateProgressTo(100.0, 0.65);
				await ToSignal(GetTree().CreateTimer(0.75), SceneTreeTimer.SignalName.Timeout);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;
				GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
				return;
			}
		}

		// Nếu máy đã lưu phiên đăng nhập trước đó -> tự kiểm tra / xoay vòng Refresh Token để vào thẳng Sảnh
		if (api != null && api.HasSavedSession)
		{
			SetStatus("Đang khôi phục phiên đăng nhập...");
			AnimateProgressTo(75.0, 0.55);

			var profileRes = await api.GetFullProfileAsync();
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (profileRes.Success && profileRes.Data?.Profile != null)
			{
				data?.ApplyServerProfile(profileRes.Data);
				SetStatus($"Chào mừng trở lại, {data?.PlayerName ?? "Tiểu thương"}!");
				AnimateProgressTo(100.0, 0.40);
				await ToSignal(GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;
				GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
				return;
			}
		}

		SetStatus("Đang chuyển đến màn hình đăng nhập...");
		AnimateProgressTo(100.0, 0.55);
		await ToSignal(GetTree().CreateTimer(0.60), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
	}

	private async Task NotifyIfSlowColdStartAsync(Task bootTask)
	{
		await ToSignal(GetTree().CreateTimer(3.5), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree() || bootTask.IsCompleted) return;
		SetStatus("Máy chủ đang khởi động, vui lòng đợi giây lát...");
		AnimateProgressTo(55.0, 6.0);
	}

	private void SetStatus(string text)
	{
		if (IsInstanceValid(_statusLabel))
		{
			_statusLabel.Text = text;
		}
	}
}
