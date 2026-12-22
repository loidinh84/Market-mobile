using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Modal đặt tên trong game xuất hiện ngay khi người chơi vừa tạo tài khoản và đăng nhập vào Sảnh lần đầu.
/// Miễn phí lần đầu (không tiêu Thẻ đổi tên) và đồng bộ về POST /api/player/initial-name.
/// </summary>
public partial class FirstTimeNameModal : Control
{
	[Signal]
	public delegate void NameCompletedEventHandler(string displayName);

	private static readonly string[] SuggestedNames =
	{
		"Tiểu Thương Vui Vẻ",
		"Vua Chợ Sớm",
		"Trùm Rau Sạch",
		"Bà Chủ Sạp Vàng",
		"Hai Lúa Miền Tây",
		"Shipper Thần Tốc",
		"Cao Thủ Trả Giá",
		"Sạp Hàng Đắt Khách",
		"Mèo Thần Tài",
		"Ông Hoàng Chợ Đêm",
		"Cô Ba Bến Thành",
		"Cậu Tư Bán Cá"
	};

	private static readonly Color ColorHint = new(0.76f, 0.94f, 0.96f, 0.94f);
	private static readonly Color ColorError = new(1f, 0.52f, 0.48f, 1f);
	private static readonly Color ColorSuccess = new(0.56f, 1f, 0.74f, 1f);

	private ColorRect _backdrop;
	private Control _dialogFrame;
	private TextureRect _avatarIcon;
	private LineEdit _nameInput;
	private Label _charCountLabel;
	private Button _randomBtn;
	private Label _statusLabel;
	private Button _confirmBtn;

	private PlayerDataManager _data;
	private bool _isSubmitting = false;
	private Tween _modalTween;

	public override void _Ready()
	{
		_backdrop = GetNodeOrNull<ColorRect>("Backdrop");
		_dialogFrame = GetNodeOrNull<Control>("Center/DialogFrame");
		_avatarIcon = GetNodeOrNull<TextureRect>("Center/DialogFrame/ContentVBox/WelcomeRow/AvatarWrap/AvatarIcon");
		_nameInput = GetNodeOrNull<LineEdit>("Center/DialogFrame/ContentVBox/InputCard/InputVBox/InputRow/NameInput");
		_charCountLabel = GetNodeOrNull<Label>("Center/DialogFrame/ContentVBox/InputCard/InputVBox/LabelRow/CharCountLabel");
		_randomBtn = GetNodeOrNull<Button>("Center/DialogFrame/ContentVBox/InputCard/InputVBox/InputRow/RandomBtn");
		_statusLabel = GetNodeOrNull<Label>("Center/DialogFrame/ContentVBox/StatusLabel");
		_confirmBtn = GetNodeOrNull<Button>("Center/DialogFrame/ContentVBox/ConfirmCenter/ConfirmBtn");

		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");

		if (_nameInput != null)
		{
			_nameInput.TextChanged += OnNameTextChanged;
			_nameInput.TextSubmitted += _ => OnConfirmPressed();
		}
		if (_randomBtn != null)
		{
			_randomBtn.Pressed += OnRandomPressed;
		}
		if (_confirmBtn != null)
		{
			_confirmBtn.Pressed += OnConfirmPressed;
		}

		UIButtonHelper.AttachToAllButtons(this);
		MobileUiHelper.AttachKeyboardAvoidance(_dialogFrame, _nameInput);
		Visible = false;
	}

	public override void _ExitTree()
	{
		_modalTween?.Kill();
	}

	public void OpenModal()
	{
		_data ??= PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (_avatarIcon != null && _data != null)
		{
			var tex = PlayerAvatarCatalog.GetTexture(_data.AvatarStyleIndex);
			if (tex != null) _avatarIcon.Texture = tex;
		}

		if (_nameInput != null)
		{
			_nameInput.Text = string.Empty;
			_nameInput.Editable = true;
			OnNameTextChanged(string.Empty);
		}
		SetStatus("Bạn vẫn có thể đổi tên sau này bằng Lệnh Bài Đổi Danh trong Hồ sơ.", ColorHint);
		SetBusy(false);

		Visible = true;
		_modalTween?.Kill();
		if (_backdrop != null) _backdrop.Color = new Color(0f, 0f, 0f, 0f);
		if (_dialogFrame != null)
		{
			_dialogFrame.PivotOffset = _dialogFrame.CustomMinimumSize * 0.5f;
			_dialogFrame.Scale = new Vector2(0.88f, 0.88f);
			_dialogFrame.Modulate = new Color(1f, 1f, 1f, 0f);
		}

		_modalTween = CreateTween().SetParallel(true);
		if (_backdrop != null)
		{
			_modalTween.TweenProperty(_backdrop, "color", new Color(0f, 0f, 0f, 0.74f), 0.20f);
		}
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", Vector2.One, 0.26f)
				.SetTrans(Tween.TransitionType.Back)
				.SetEase(Tween.EaseType.Out);
			_modalTween.TweenProperty(_dialogFrame, "modulate:a", 1f, 0.18f);
		}
		_modalTween.Finished += () =>
		{
			if (IsInstanceValid(_nameInput) && Visible)
			{
				_nameInput.GrabFocus();
			}
		};
	}

	private void OnNameTextChanged(string text)
	{
		int len = text?.Trim().Length ?? 0;
		if (_charCountLabel != null)
		{
			_charCountLabel.Text = $"{len} / 24";
			_charCountLabel.AddThemeColorOverride("font_color",
				len >= 2 && len <= 24 ? new Color(0.62f, 0.96f, 0.78f) : new Color(0.76f, 0.92f, 0.94f, 0.9f));
		}
	}

	private void OnRandomPressed()
	{
		if (_isSubmitting || _nameInput == null) return;
		string baseName = SuggestedNames[GD.RandRange(0, SuggestedNames.Length - 1)];
		int suffix = GD.RandRange(10, 99);
		string candidate = $"{baseName} {suffix}";
		if (candidate.Length > 24)
		{
			candidate = baseName;
		}
		_nameInput.Text = candidate;
		_nameInput.CaretColumn = candidate.Length;
		OnNameTextChanged(candidate);
		SetStatus("Đã gợi ý một cái tên ngẫu nhiên, bạn có thể sửa lại tùy thích!", ColorHint);
	}

	private void OnConfirmPressed()
	{
		if (_isSubmitting) return;
		_ = SubmitInitialNameAsync();
	}

	private async Task SubmitInitialNameAsync()
	{
		string desired = _nameInput?.Text.Trim() ?? string.Empty;
		if (desired.Length < 2 || desired.Length > 24)
		{
			SetStatus("Tên trong game cần từ 2 đến 24 ký tự!", ColorError);
			_nameInput?.GrabFocus();
			return;
		}

		SetBusy(true);
		SetStatus("Đang lưu tên thương lái...", ColorHint);

		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		string finalName = desired;

		if (_data != null && _data.IsOnlineSession && api != null)
		{
			var res = await api.SetInitialNameAsync(desired);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success)
			{
				if (!string.IsNullOrWhiteSpace(res.Data?.DisplayName))
				{
					finalName = res.Data.DisplayName.Trim();
				}
			}
			else if (res.IsNetworkError || res.StatusCode == 404)
			{
				// Nếu server tạm mất kết nối hoặc chưa deploy endpoint mới, vẫn lưu cục bộ cho mượt
				finalName = desired;
			}
			else
			{
				SetBusy(false);
				SetStatus(string.IsNullOrWhiteSpace(res.Message) ? "Không thể đặt tên lúc này, vui lòng thử lại!" : res.Message, ColorError);
				return;
			}
		}

		_data?.ApplyInitialName(finalName);
		SetStatus($"Đặt tên thành công! Chào mừng {finalName}!", ColorSuccess);

		await ToSignal(GetTree().CreateTimer(0.28), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		CloseAndFinish(finalName);
	}

	private void CloseAndFinish(string finalName)
	{
		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_backdrop != null)
		{
			_modalTween.TweenProperty(_backdrop, "color", new Color(0f, 0f, 0f, 0f), 0.16f);
		}
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", new Vector2(0.92f, 0.92f), 0.16f)
				.SetTrans(Tween.TransitionType.Quad)
				.SetEase(Tween.EaseType.In);
			_modalTween.TweenProperty(_dialogFrame, "modulate:a", 0f, 0.16f);
		}
		_modalTween.Finished += () =>
		{
			if (!IsInstanceValid(this)) return;
			Visible = false;
			SetBusy(false);
			EmitSignal(SignalName.NameCompleted, finalName);
		};
	}

	private void SetBusy(bool busy)
	{
		_isSubmitting = busy;
		if (_nameInput != null) _nameInput.Editable = !busy;
		if (_randomBtn != null) _randomBtn.Disabled = busy;
		if (_confirmBtn != null)
		{
			_confirmBtn.Disabled = busy;
			_confirmBtn.Text = busy ? "Đang lưu..." : "Xác nhận tên";
		}
	}

	private void SetStatus(string text, Color color)
	{
		if (_statusLabel == null) return;
		_statusLabel.Text = text;
		_statusLabel.AddThemeColorOverride("font_color", color);
	}
}
