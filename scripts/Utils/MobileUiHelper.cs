using System.Collections.Generic;
using Godot;

namespace MarketMobile.Utils;

/// <summary>
/// Tiện ích hỗ trợ hiển thị chuẩn Android:
/// 1. Tính lề vùng an toàn (DisplaySafeArea) để HUD không bị tai thỏ / camera đục lỗ che khuất.
/// 2. Tự động trượt container lên khi bàn phím ảo bật để không che ô LineEdit đang nhập.
/// </summary>
public static class MobileUiHelper
{
	public static bool IsMobilePlatform =>
		OS.HasFeature("android") || OS.HasFeature("ios") || OS.HasFeature("mobile");

	/// <summary>
	/// Trả về lề vùng an toàn theo tọa độ Viewport: X = Left, Y = Top, Z = Right, W = Bottom.
	/// Trên Desktop luôn trả về Vector4.Zero.
	/// </summary>
	public static Vector4 GetSafeAreaMargins(Node host)
	{
		if (!IsMobilePlatform || host == null) return Vector4.Zero;

		var viewport = host.GetViewport();
		if (viewport == null) return Vector4.Zero;

		Vector2 vpSize = viewport.GetVisibleRect().Size;
		Vector2I winSize = DisplayServer.WindowGetSize();
		if (vpSize.X <= 0f || vpSize.Y <= 0f || winSize.X <= 0 || winSize.Y <= 0)
		{
			return Vector4.Zero;
		}

		Rect2I safe = DisplayServer.GetDisplaySafeArea();
		if (safe.Size.X <= 0 || safe.Size.Y <= 0)
		{
			return Vector4.Zero;
		}

		float scaleX = vpSize.X / winSize.X;
		float scaleY = vpSize.Y / winSize.Y;

		float left = Mathf.Clamp(safe.Position.X * scaleX, 0f, 140f);
		float top = Mathf.Clamp(safe.Position.Y * scaleY, 0f, 64f);
		float right = Mathf.Clamp((winSize.X - safe.End.X) * scaleX, 0f, 140f);
		float bottom = Mathf.Clamp((winSize.Y - safe.End.Y) * scaleY, 0f, 64f);

		return new Vector4(left, top, right, bottom);
	}

	/// <summary>
	/// Gắn bộ trượt né bàn phím ảo cho 1 Control chứa các ô LineEdit.
	/// Khi một trong các LineEdit được focus trên mobile, targetContainer sẽ tự trượt mượt lên trên bàn phím
	/// và tự trả về đúng vị trí gốc khi đóng bàn phím hoặc mất focus.
	/// </summary>
	public static void AttachKeyboardAvoidance(
		Control targetContainer,
		params LineEdit[] trackedInputs)
	{
		if (targetContainer == null || trackedInputs == null || trackedInputs.Length == 0) return;

		var list = new List<LineEdit>(trackedInputs.Length);
		for (int i = 0; i < trackedInputs.Length; i++)
		{
			if (trackedInputs[i] != null) list.Add(trackedInputs[i]);
		}
		if (list.Count == 0) return;

		var controller = new KeyboardAvoidanceController();
		controller.Name = "KeyboardAvoidanceController";
		controller.Configure(targetContainer, list);
		targetContainer.AddChild(controller);
	}
}

internal sealed partial class KeyboardAvoidanceController : Node
{
	private Control _target;
	private List<LineEdit> _inputs;
	private bool _hasObservedNativeKbHeight = false;
	private float _currentShift = 0f;
	private bool _hasCapturedBase = false;
	private float _baseOffsetTop = 0f;
	private float _baseOffsetBottom = 0f;

	public void Configure(Control target, List<LineEdit> inputs)
	{
		_target = target;
		_inputs = inputs;
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_target) || _inputs == null || _inputs.Count == 0) return;
		if (!_target.IsVisibleInTree())
		{
			ResetShiftImmediate();
			return;
		}

		var vp = _target.GetViewport();
		if (vp == null) return;

		LineEdit focused = vp.GuiGetFocusOwner() as LineEdit;
		bool isTrackedFocused = false;
		if (focused != null && IsInstanceValid(focused) && focused.IsVisibleInTree())
		{
			for (int i = 0; i < _inputs.Count; i++)
			{
				if (_inputs[i] == focused)
				{
					isTrackedFocused = true;
					break;
				}
			}
		}

		int kbHeightPx = DisplayServer.VirtualKeyboardGetHeight();
		if (kbHeightPx > 0)
		{
			_hasObservedNativeKbHeight = true;
		}

		Vector2 vpSize = vp.GetVisibleRect().Size;
		Vector2I winSize = DisplayServer.WindowGetSize();

		float kbHeightVp = 0f;
		if (kbHeightPx > 0 && winSize.Y > 0)
		{
			kbHeightVp = kbHeightPx * (vpSize.Y / winSize.Y);
		}
		else if (MobileUiHelper.IsMobilePlatform && isTrackedFocused && !_hasObservedNativeKbHeight)
		{
			// Fallback an toàn cho máy Android (MIUI/HyperOS) chế độ immersive trả về 0 dù bàn phím đang mở
			kbHeightVp = vpSize.Y * 0.50f;
		}

		float desiredShift = 0f;
		if (isTrackedFocused && kbHeightVp > 0f)
		{
			Rect2 rect = focused.GetGlobalRect();
			float unshiftedTop = rect.Position.Y + _currentShift;
			float unshiftedBottom = rect.End.Y + _currentShift;

			float safeBottomY = Mathf.Max(120f, vpSize.Y - kbHeightVp - 40f);
			if (unshiftedBottom > safeBottomY)
			{
				desiredShift = unshiftedBottom - safeBottomY;
			}

			// Không đẩy ô nhập vượt quá mép trên màn hình
			float maxShift = Mathf.Max(0f, unshiftedTop - 36f);
			desiredShift = Mathf.Min(desiredShift, maxShift);
		}

		if (desiredShift <= 0.5f && _currentShift <= 0.5f)
		{
			ResetShiftImmediate();
			return;
		}

		if (!_hasCapturedBase)
		{
			_baseOffsetTop = _target.OffsetTop;
			_baseOffsetBottom = _target.OffsetBottom;
			_hasCapturedBase = true;
		}

		float lerpFactor = Mathf.Min(1f, (float)delta * 15f);
		float nextShift = Mathf.Abs(desiredShift - _currentShift) < 0.5f
			? desiredShift
			: Mathf.Lerp(_currentShift, desiredShift, lerpFactor);

		if (!Mathf.IsEqualApprox(nextShift, _currentShift))
		{
			_currentShift = nextShift;
			_target.OffsetTop = _baseOffsetTop - _currentShift;
			_target.OffsetBottom = _baseOffsetBottom - _currentShift;
		}

		if (_currentShift <= 0.01f && desiredShift <= 0.01f)
		{
			ResetShiftImmediate();
		}
	}

	private void ResetShiftImmediate()
	{
		if (_hasCapturedBase && IsInstanceValid(_target))
		{
			_target.OffsetTop = _baseOffsetTop;
			_target.OffsetBottom = _baseOffsetBottom;
		}
		_currentShift = 0f;
		_hasCapturedBase = false;
	}
}
