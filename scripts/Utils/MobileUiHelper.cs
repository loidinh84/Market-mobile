using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;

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

	private static ulong _lastHapticMs = 0;
	private static ulong _lastBackConsumedFrame = ulong.MaxValue;
	private static ulong _lastKeyboardDismissFrame = ulong.MaxValue;
	private static ulong _lastScrollDragMs = 0;

	/// <summary>
	/// Cho biết trong đúng frame hiện tại có vừa ẩn bàn phím / bỏ focus ô nhập do chạm vùng trống hay không,
	/// giúp backdrop của modal không đóng nhầm hộp thoại ngay lần chạm đầu tiên dùng để tắt bàn phím.
	/// </summary>
	public static bool WasKeyboardDismissedThisFrame => _lastKeyboardDismissFrame == Engine.GetProcessFrames();

	/// <summary>
	/// Cho biết người chơi vừa thực hiện thao tác kéo/lướt danh sách (kể cả kéo đàn hồi khi chỉ có 1 vật phẩm)
	/// trong vòng 120ms gần nhất, giúp các nút con bên trong ScrollContainer không bị nhận nhầm thành click.
	/// </summary>
	public static bool WasScrollDraggedRecently
	{
		get
		{
			ulong now = Time.GetTicksMsec();
			return _lastScrollDragMs > 0 && now >= _lastScrollDragMs && (now - _lastScrollDragMs) <= 120;
		}
	}

	internal static void MarkScrollDraggedNow()
	{
		_lastScrollDragMs = Time.GetTicksMsec();
	}

	internal static void MarkKeyboardDismissedThisFrame()
	{
		_lastKeyboardDismissFrame = Engine.GetProcessFrames();
	}

	/// <summary>
	/// Tắt hành vi tự thoát app khi bấm nút Back trên Android để từng màn hình tự xử lý điều hướng mượt mà.
	/// </summary>
	public static void ConfigureMobileBackNavigation(Node owner)
	{
		var tree = owner?.GetTree();
		if (tree != null)
		{
			tree.QuitOnGoBack = false;
		}
	}

	/// <summary>
	/// Đảm bảo mỗi lần bấm nút Back trên Android chỉ được xử lý đúng 1 lần trong cùng 1 frame
	/// (tránh trường hợp cả modal con lẫn màn hình cha cùng phản hồi NotificationWMGoBackRequest).
	/// </summary>
	public static bool TryConsumeBackRequest()
	{
		ulong frame = Engine.GetProcessFrames();
		if (_lastBackConsumedFrame == frame) return false;
		_lastBackConsumedFrame = frame;
		return true;
	}

	/// <summary>
	/// Phản hồi rung nhẹ khi chạm nút trên thiết bị di động (có debounce 35ms để tránh rung dồn).
	/// </summary>
	public static void HapticLight() => TriggerHaptic(14);

	/// <summary>
	/// Phản hồi rung vừa cho các hành động quan trọng (nhận quà, xác nhận, nâng cấp).
	/// </summary>
	public static void HapticMedium() => TriggerHaptic(28);

	/// <summary>
	/// Phản hồi rung mạnh cho sự kiện đặc biệt (tìm thấy trận, thắng/thua, cảnh báo).
	/// </summary>
	public static void HapticHeavy() => TriggerHaptic(45);

	private static void TriggerHaptic(int durationMs)
	{
		if (!IsMobilePlatform) return;
		ulong now = Time.GetTicksMsec();
		if (now >= _lastHapticMs && now - _lastHapticMs < 35) return;
		_lastHapticMs = now;
		try
		{
			Input.VibrateHandheld(durationMs);
		}
		catch
		{
			// Bỏ qua nếu thiết bị không có motor rung hoặc thiếu quyền
		}
	}

	/// <summary>
	/// Giữ màn hình luôn sáng trong trận đấu để điện thoại không tự tắt giữa trận.
	/// </summary>
	public static void SetKeepScreenOn(bool keepOn)
	{
		if (!IsMobilePlatform) return;
		try
		{
			DisplayServer.ScreenSetKeepOn(keepOn);
		}
		catch
		{
			// An toàn trên mọi nền tảng
		}
	}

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

		float left = Mathf.Clamp(safe.Position.X * scaleX, 0f, 120f);
		float top = Mathf.Clamp(safe.Position.Y * scaleY, 0f, 48f);
		float right = Mathf.Clamp((winSize.X - safe.End.X) * scaleX, 0f, 120f);
		float bottom = Mathf.Clamp((winSize.Y - safe.End.Y) * scaleY, 0f, 48f);

		return new Vector4(left, top, right, bottom);
	}

	/// <summary>
	/// Tính phần bù thêm thực sự cần thiết sau khi đã trừ lề trống sẵn có của UI
	/// để không bị cộng dồn khoảng trống quá rộng / thô.
	/// </summary>
	public static float ComputeExtraInset(float safeMargin, float builtInMargin, float extraGap = 6f, float maxExtra = 80f)
	{
		if (safeMargin <= 0.5f) return 0f;
		return Mathf.Clamp(safeMargin + extraGap - builtInMargin, 0f, maxExtra);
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

	/// <summary>
	/// Theo dõi thay đổi vùng an toàn (DisplaySafeArea) trên mobile:
	/// xử lý cả trường hợp Android trả về SafeArea trễ sau frame đầu tiên lẫn khi xoay ngang 180° (Size không đổi nhưng camera đổi bên).
	/// </summary>
	public static void WatchSafeArea(Node owner, Action onSafeAreaChanged)
	{
		if (!IsMobilePlatform || owner == null || onSafeAreaChanged == null) return;

		var watcher = new SafeAreaWatcher();
		watcher.Name = "SafeAreaWatcher";
		watcher.Configure(onSafeAreaChanged);
		owner.AddChild(watcher);
	}

	/// <summary>
	/// Cài đặt bộ điều khiển UX di động toàn cục (gắn vào Autoload):
	/// - Chạm vào bất kỳ vùng trống nào ngoài ô LineEdit/TextEdit đang nhập sẽ lập tức bỏ focus và ẩn bàn phím ảo (không gây nháy khi chuyển giữa 2 ô nhập).
	/// - Nhấn phím Esc khi đang nhập cũng bỏ focus gọn gàng.
	/// </summary>
	public static void InstallGlobalMobileUx(Node host)
	{
		if (host == null) return;
		if (host.GetNodeOrNull("GlobalMobileUxController") != null) return;

		var controller = new GlobalMobileUxController
		{
			Name = "GlobalMobileUxController",
			ProcessMode = Node.ProcessModeEnum.Always
		};
		host.AddChild(controller);
	}

	private static readonly Font SharedOrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");
	private static readonly Texture2D TexConfirmFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
	private static readonly Texture2D TexConfirmBanner = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/banner_detail_title.png");
	private static readonly Texture2D TexConfirmGreenBtn = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");

	public static readonly string[] GameplayTips =
	{
		"Mẹo: Nâng cấp Vườn Củ Cải sớm giúp bạn gọi tiểu thương liên tục áp đảo giữa trận!",
		"Mẹo: Chú Tư Bán Cá chịu đòn rất trâu — hãy gọi đi đầu chắn sát thương cho Bé Ba Bán Hoa!",
		"Mẹo: Tý Chuột có thể ẩn nấp vào bụi cỏ để lén qua Quân Thủ Chợ và móc Tiền Lẻ!",
		"Mẹo: Mang theo Trà Đá Hồi Sức hoặc Nước Mía Tăng Lực trong Túi đồ để lật kèo giao tranh!",
		"Mẹo: Dùng Bùa X2 Doanh Thu trước trận để nhân đôi Vàng thưởng khi giành chiến thắng!",
		"Mẹo: Kéo xuống để làm mới nhanh danh sách sạp Chợ phiên, Bạn bè và Lịch sử đấu!",
		"Mẹo: Ở tab Nhân vật, bạn có thể vuốt ngang trực tiếp trên sân khấu để đổi tiểu thương nhanh!",
		"Mẹo: Nâng cấp Sát thương & Máu cho nhân vật chủ lực trước khi vào đấu Xếp hạng!",
		"Mẹo: Điểm danh đủ 14 ngày liên tiếp ngoài Sảnh để nhận rương quà mốc Ngày 7 và Ngày 14!",
		"Mẹo: Rút Rương May Mắn tích điểm bảo hiểm — mở càng nhiều càng nhanh chạm mốc thưởng lớn!"
	};

	public static string GetGameplayTip(int index)
	{
		if (GameplayTips.Length == 0) return string.Empty;
		int safeIdx = ((index % GameplayTips.Length) + GameplayTips.Length) % GameplayTips.Length;
		return GameplayTips[safeIdx];
	}

	/// <summary>
	/// Gắn hiệu ứng lướt đàn hồi kiểu di động (Elastic Rubber-Band Overscroll + quán tính mượt) cho ScrollContainer:
	/// ngay cả khi danh sách chỉ còn 1 vật phẩm (hoặc đã chạm mép trên/dưới), người chơi vẫn kéo lên/xuống có lực đàn hồi
	/// và thả tay sẽ tự nảy êm về đúng vị trí ban đầu. Hỗ trợ tùy chọn kéo xuống để làm mới (Pull-to-Refresh).
	/// </summary>
	public static void AttachElasticOverscroll(ScrollContainer scroll, float maxPull = 104f, Func<Task> onPullRefresh = null)
	{
		if (scroll == null) return;
		if (scroll.GetNodeOrNull<ElasticOverscrollController>("ElasticOverscrollController") is ElasticOverscrollController existing)
		{
			if (onPullRefresh != null) existing.SetPullRefreshCallback(onPullRefresh);
			return;
		}

		var controller = new ElasticOverscrollController
		{
			Name = "ElasticOverscrollController"
		};
		controller.Configure(scroll, maxPull, onPullRefresh);
		scroll.AddChild(controller);
	}

	/// <summary>
	/// Gắn hoặc ẩn chấm đỏ chỉ dẫn chuẩn (chấm tròn đều 18x18 hoặc viên nang chữ gọn) lên góc trên phải của nút / tab mục tiêu
	/// để người chơi nhìn thấy ngay đúng hành động mà badge ngoài menu đang báo.
	/// </summary>
	public static void SetControlRedDot(Control host, bool show, int count = 0, string textOverride = null, Vector2? offsetFromTopRight = null)
	{
		if (host == null || !GodotObject.IsInstanceValid(host)) return;
		if (show && PlayerDataManager.Instance != null && !PlayerDataManager.Instance.ShowRedDotReminders)
		{
			show = false;
		}
		var existing = host.GetNodeOrNull<PanelContainer>("SmartBreadcrumbDot");
		if (!show)
		{
			if (existing != null) existing.Visible = false;
			return;
		}

		bool hasText = !string.IsNullOrWhiteSpace(textOverride) || count > 0;
		string displayText = !string.IsNullOrWhiteSpace(textOverride)
			? textOverride
			: (count > 99 ? "99+" : (count > 0 ? count.ToString() : string.Empty));

		if (existing == null)
		{
			existing = new PanelContainer
			{
				Name = "SmartBreadcrumbDot",
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			existing.SetAnchorsPreset(Control.LayoutPreset.TopRight);

			var lbl = new Label
			{
				Name = "DotLabel",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			if (SharedOrcishFont != null) lbl.AddThemeFontOverride("font", SharedOrcishFont);
			lbl.AddThemeFontSizeOverride("font_size", 18);
			lbl.AddThemeColorOverride("font_color", Colors.White);
			lbl.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.03f, 0.03f, 0.96f));
			lbl.AddThemeConstantOverride("outline_size", 3);
			existing.AddChild(lbl);
			host.AddChild(existing);
		}

		var dotLabel = existing.GetNodeOrNull<Label>("DotLabel");
		if (dotLabel != null)
		{
			dotLabel.Visible = hasText;
			dotLabel.Text = displayText;
		}

		var style = new StyleBoxFlat
		{
			BgColor = new Color(0.91f, 0.17f, 0.19f, 1f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = new Color(1f, 0.95f, 0.74f, 0.98f),
			ShadowColor = new Color(0f, 0f, 0f, 0.42f),
			ShadowSize = 4
		};

		if (hasText)
		{
			style.CornerRadiusTopLeft = 14;
			style.CornerRadiusTopRight = 14;
			style.CornerRadiusBottomRight = 14;
			style.CornerRadiusBottomLeft = 14;
			style.ContentMarginLeft = 9;
			style.ContentMarginTop = 2;
			style.ContentMarginRight = 9;
			style.ContentMarginBottom = 3;
			existing.CustomMinimumSize = new Vector2(28, 28);
		}
		else
		{
			style.CornerRadiusTopLeft = 11;
			style.CornerRadiusTopRight = 11;
			style.CornerRadiusBottomRight = 11;
			style.CornerRadiusBottomLeft = 11;
			style.ContentMarginLeft = 0;
			style.ContentMarginTop = 0;
			style.ContentMarginRight = 0;
			style.ContentMarginBottom = 0;
			existing.CustomMinimumSize = new Vector2(20, 20);
		}
		existing.AddThemeStyleboxOverride("panel", style);
		existing.ResetSize();

		Vector2 size = existing.GetCombinedMinimumSize();
		Vector2 extra = offsetFromTopRight ?? new Vector2(6f, -6f);
		existing.OffsetRight = extra.X;
		existing.OffsetLeft = extra.X - size.X;
		existing.OffsetTop = extra.Y;
		existing.OffsetBottom = extra.Y + size.Y;
		existing.Visible = true;
	}

	/// <summary>
	/// Gắn cơ chế nhấn giữ tăng tốc dần cho nút tăng/giảm số lượng (+/-):
	/// chạm 1 cái sẽ gọi ngay onStep, giữ tay quá 0.34s sẽ tự động lặp tăng tốc dần đến 22 bước/giây.
	/// </summary>
	public static void AttachHoldRepeat(Button button, Action onStep)
	{
		if (button == null || onStep == null) return;
		var old = button.GetNodeOrNull("HoldRepeatController");
		old?.QueueFree();

		var controller = new HoldRepeatController { Name = "HoldRepeatController" };
		controller.Configure(button, onStep);
		button.AddChild(controller);
	}

	/// <summary>
	/// Hiệu ứng bay icon Vàng / Rau theo đường cong Bezier từ vị trí nhận quà lên thẳng thanh CoinBar / RauBar.
	/// </summary>
	public static void PlayCurrencyFlyEffect(
		Node contextNode,
		string iconPath,
		Vector2 startGlobalPos,
		Vector2 targetGlobalPos,
		int count = 6,
		Action onFirstArrive = null)
	{
		if (contextNode == null || !contextNode.IsInsideTree()) return;
		var root = contextNode.GetTree()?.Root;
		if (root == null) return;

		var tex = ResourceLoader.Load<Texture2D>(iconPath);
		if (tex == null) return;

		int clampedCount = Mathf.Clamp(count, 3, 12);
		var layer = new CanvasLayer
		{
			Name = "CurrencyFlyLayer",
			Layer = 122
		};
		root.AddChild(layer);

		var holder = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		holder.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(holder);

		bool firstArrived = false;
		var rng = new RandomNumberGenerator();
		rng.Randomize();

		float maxDuration = 0f;
		for (int i = 0; i < clampedCount; i++)
		{
			var icon = new TextureRect
			{
				Texture = tex,
				CustomMinimumSize = new Vector2(44, 44),
				Size = new Vector2(44, 44),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore,
				PivotOffset = new Vector2(22, 22),
				Scale = new Vector2(0.4f, 0.4f),
				Modulate = new Color(1, 1, 1, 0)
			};
			Vector2 spawnCenter = startGlobalPos - new Vector2(22, 22);
			icon.Position = spawnCenter;
			holder.AddChild(icon);

			float angle = rng.RandfRange(0f, Mathf.Tau);
			float spread = rng.RandfRange(34f, 82f);
			Vector2 burstPos = spawnCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * spread;
			Vector2 endPos = targetGlobalPos - new Vector2(22, 22);
			Vector2 midControl = (burstPos + endPos) * 0.5f + new Vector2(rng.RandfRange(-90f, 90f), rng.RandfRange(-120f, -40f));

			float delay = i * 0.048f;
			float burstDur = 0.16f;
			float flyDur = rng.RandfRange(0.44f, 0.58f);
			maxDuration = Mathf.Max(maxDuration, delay + burstDur + flyDur + 0.12f);

			var tw = icon.CreateTween();
			tw.TweenInterval(delay);
			tw.TweenProperty(icon, "modulate:a", 1f, 0.08f);
			tw.Parallel().TweenProperty(icon, "scale", new Vector2(1.12f, 1.12f), burstDur)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			tw.Parallel().TweenProperty(icon, "position", burstPos, burstDur)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

			tw.TweenMethod(Callable.From<float>(t =>
			{
				if (!GodotObject.IsInstanceValid(icon)) return;
				float u = 1f - t;
				Vector2 p = (u * u * burstPos) + (2f * u * t * midControl) + (t * t * endPos);
				icon.Position = p;
				float s = Mathf.Lerp(1.12f, 0.62f, t * t);
				icon.Scale = new Vector2(s, s);
			}), 0f, 1f, flyDur).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);

			tw.TweenCallback(Callable.From(() =>
			{
				if (!firstArrived)
				{
					firstArrived = true;
					HapticLight();
					onFirstArrive?.Invoke();
				}
				if (GodotObject.IsInstanceValid(icon))
				{
					icon.QueueFree();
				}
			}));
		}

		var cleanup = layer.CreateTween();
		cleanup.TweenInterval(maxDuration + 0.15f);
		cleanup.TweenCallback(Callable.From(() =>
		{
			if (GodotObject.IsInstanceValid(layer)) layer.QueueFree();
		}));
	}

	/// <summary>
	/// Tạo nhóm khung giả lập nhấp nháy (Shimmer Skeleton) khi chờ API tải dữ liệu (Chợ phiên, Lịch sử đấu, Bạn bè).
	/// </summary>
	public static Control CreateShimmerSkeletonList(int count, Vector2 cardSize, int columns = 1, int separation = 16)
	{
		Container container;
		if (columns > 1)
		{
			var grid = new GridContainer
			{
				Name = "ShimmerSkeletonGrid",
				Columns = columns,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			grid.AddThemeConstantOverride("h_separation", separation);
			grid.AddThemeConstantOverride("v_separation", separation);
			container = grid;
		}
		else
		{
			var vbox = new VBoxContainer
			{
				Name = "ShimmerSkeletonVBox",
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			vbox.AddThemeConstantOverride("separation", separation);
			container = vbox;
		}

		var cardStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.05f, 0.21f, 0.26f, 0.86f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = new Color(0.84f, 0.72f, 0.36f, 0.42f),
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 18,
			ContentMarginTop = 14,
			ContentMarginRight = 18,
			ContentMarginBottom = 14
		};
		var barStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.24f, 0.50f, 0.54f, 0.42f),
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomRight = 8,
			CornerRadiusBottomLeft = 8
		};

		for (int i = 0; i < count; i++)
		{
			var card = new PanelContainer
			{
				CustomMinimumSize = cardSize,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			card.AddThemeStyleboxOverride("panel", cardStyle);

			if (columns > 1)
			{
				var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
				v.AddThemeConstantOverride("separation", 12);
				card.AddChild(v);

				var topBar = new Panel { CustomMinimumSize = new Vector2(0, 26), MouseFilter = Control.MouseFilterEnum.Ignore };
				topBar.AddThemeStyleboxOverride("panel", barStyle);
				v.AddChild(topBar);

				var imgBox = new Panel
				{
					CustomMinimumSize = new Vector2(0, Mathf.Max(70f, cardSize.Y * 0.40f)),
					SizeFlagsVertical = Control.SizeFlags.ExpandFill,
					MouseFilter = Control.MouseFilterEnum.Ignore
				};
				imgBox.AddThemeStyleboxOverride("panel", barStyle);
				v.AddChild(imgBox);

				var btnBar = new Panel { CustomMinimumSize = new Vector2(0, 44), MouseFilter = Control.MouseFilterEnum.Ignore };
				btnBar.AddThemeStyleboxOverride("panel", barStyle);
				v.AddChild(btnBar);
			}
			else
			{
				var h = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
				h.AddThemeConstantOverride("separation", 16);
				card.AddChild(h);

				float avatarSize = Mathf.Clamp(cardSize.Y - 28f, 48f, 76f);
				var avatar = new Panel
				{
					CustomMinimumSize = new Vector2(avatarSize, avatarSize),
					SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
					MouseFilter = Control.MouseFilterEnum.Ignore
				};
				avatar.AddThemeStyleboxOverride("panel", barStyle);
				h.AddChild(avatar);

				var col = new VBoxContainer
				{
					SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
					SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
					MouseFilter = Control.MouseFilterEnum.Ignore
				};
				col.AddThemeConstantOverride("separation", 10);
				h.AddChild(col);

				var line1 = new Panel { CustomMinimumSize = new Vector2(0, 24), MouseFilter = Control.MouseFilterEnum.Ignore };
				line1.AddThemeStyleboxOverride("panel", barStyle);
				col.AddChild(line1);

				var line2 = new Panel { CustomMinimumSize = new Vector2(0, 18), MouseFilter = Control.MouseFilterEnum.Ignore };
				line2.AddThemeStyleboxOverride("panel", barStyle);
				col.AddChild(line2);
			}

			container.AddChild(card);

			var tw = card.CreateTween().SetLoops();
			tw.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			tw.TweenInterval(i * 0.08f);
			tw.TweenProperty(card, "modulate:a", 0.46f, 0.55f);
			tw.TweenProperty(card, "modulate:a", 0.96f, 0.55f);
		}

		return container;
	}

	/// <summary>
	/// Hiện hộp thoại xác nhận phong cách tre vàng cho các giao dịch giá trị cao (tiêu Rau, mua tướng/trang phục, đăng sạp).
	/// </summary>
	public static void ShowConfirmDialog(
		Node contextNode,
		string title,
		string message,
		string confirmText,
		Action onConfirm,
		string cancelText = "Hủy",
		Texture2D icon = null)
	{
		if (contextNode == null || !contextNode.IsInsideTree()) return;
		var root = contextNode.GetTree()?.Root;
		if (root == null) return;

		var existing = root.GetNodeOrNull("GlobalConfirmDialogLayer");
		existing?.QueueFree();

		var layer = new CanvasLayer
		{
			Name = "GlobalConfirmDialogLayer",
			Layer = 118
		};
		root.AddChild(layer);

		var overlay = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
		overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(overlay);

		var dim = new ColorRect
		{
			Color = new Color(0.01f, 0.04f, 0.06f, 0f),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		overlay.AddChild(dim);

		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		overlay.AddChild(center);

		var dialog = new Control
		{
			CustomMinimumSize = new Vector2(720, 400),
			MouseFilter = Control.MouseFilterEnum.Stop,
			PivotOffset = new Vector2(360, 200),
			Scale = new Vector2(0.88f, 0.88f),
			Modulate = new Color(1, 1, 1, 0)
		};
		center.AddChild(dialog);

		var frameBg = new Panel { MouseFilter = Control.MouseFilterEnum.Stop };
		frameBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		frameBg.OffsetTop = 26f;
		if (TexConfirmFrame != null)
		{
			frameBg.AddThemeStyleboxOverride("panel", new StyleBoxTexture
			{
				Texture = TexConfirmFrame,
				TextureMarginLeft = 64,
				TextureMarginTop = 64,
				TextureMarginRight = 64,
				TextureMarginBottom = 64
			});
		}
		else
		{
			frameBg.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.06f, 0.24f, 0.29f, 0.98f),
				BorderWidthLeft = 3,
				BorderWidthTop = 3,
				BorderWidthRight = 3,
				BorderWidthBottom = 3,
				BorderColor = new Color(0.96f, 0.78f, 0.34f, 1f),
				CornerRadiusTopLeft = 18,
				CornerRadiusTopRight = 18,
				CornerRadiusBottomRight = 18,
				CornerRadiusBottomLeft = 18
			});
		}
		dialog.AddChild(frameBg);

		var banner = new TextureRect
		{
			Texture = TexConfirmBanner,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		banner.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		banner.OffsetLeft = -246f;
		banner.OffsetTop = -8f;
		banner.OffsetRight = 246f;
		banner.OffsetBottom = 74f;
		dialog.AddChild(banner);

		var titleLbl = new Label
		{
			Text = string.IsNullOrWhiteSpace(title) ? "Xác nhận giao dịch" : title,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		titleLbl.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		titleLbl.OffsetLeft = 48f;
		titleLbl.OffsetRight = -48f;
		titleLbl.OffsetBottom = -6f;
		if (SharedOrcishFont != null) titleLbl.AddThemeFontOverride("font", SharedOrcishFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 32);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.92f, 1f));
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.11f, 0.01f, 0.98f));
		titleLbl.AddThemeConstantOverride("outline_size", 5);
		banner.AddChild(titleLbl);

		var bodyVBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		bodyVBox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		bodyVBox.OffsetLeft = 56f;
		bodyVBox.OffsetTop = 94f;
		bodyVBox.OffsetRight = -56f;
		bodyVBox.OffsetBottom = -42f;
		bodyVBox.AddThemeConstantOverride("separation", 20);
		dialog.AddChild(bodyVBox);

		var msgRow = new HBoxContainer
		{
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		msgRow.AddThemeConstantOverride("separation", 18);
		bodyVBox.AddChild(msgRow);

		if (icon != null)
		{
			var iconBadge = new PanelContainer
			{
				CustomMinimumSize = new Vector2(88, 88),
				SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			iconBadge.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.03f, 0.15f, 0.19f, 0.92f),
				BorderWidthLeft = 2,
				BorderWidthTop = 2,
				BorderWidthRight = 2,
				BorderWidthBottom = 2,
				BorderColor = new Color(0.96f, 0.80f, 0.36f, 0.85f),
				CornerRadiusTopLeft = 18,
				CornerRadiusTopRight = 18,
				CornerRadiusBottomRight = 18,
				CornerRadiusBottomLeft = 18,
				ContentMarginLeft = 10,
				ContentMarginTop = 10,
				ContentMarginRight = 10,
				ContentMarginBottom = 10
			});
			var iconTex = new TextureRect
			{
				Texture = icon,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			iconBadge.AddChild(iconTex);
			msgRow.AddChild(iconBadge);
		}

		var msgLbl = new Label
		{
			Text = message,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			HorizontalAlignment = icon != null ? HorizontalAlignment.Left : HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (SharedOrcishFont != null) msgLbl.AddThemeFontOverride("font", SharedOrcishFont);
		msgLbl.AddThemeFontSizeOverride("font_size", 27);
		msgLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.99f, 0.97f, 0.98f));
		msgLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.11f, 0.14f, 0.92f));
		msgLbl.AddThemeConstantOverride("outline_size", 3);
		msgRow.AddChild(msgLbl);

		var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		btnRow.AddThemeConstantOverride("separation", 24);
		bodyVBox.AddChild(btnRow);

		bool closed = false;
		void Dismiss()
		{
			if (closed) return;
			closed = true;
			var outTw = layer.CreateTween().SetParallel(true);
			outTw.TweenProperty(dim, "color:a", 0f, 0.13f);
			outTw.TweenProperty(dialog, "scale", new Vector2(0.90f, 0.90f), 0.13f);
			outTw.TweenProperty(dialog, "modulate:a", 0f, 0.13f);
			outTw.Chain().TweenCallback(Callable.From(() =>
			{
				if (GodotObject.IsInstanceValid(layer)) layer.QueueFree();
			}));
		}

		var cancelBtn = new Button
		{
			Text = string.IsNullOrWhiteSpace(cancelText) ? "Hủy" : cancelText,
			CustomMinimumSize = new Vector2(210, 66),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		if (SharedOrcishFont != null) cancelBtn.AddThemeFontOverride("font", SharedOrcishFont);
		cancelBtn.AddThemeFontSizeOverride("font_size", 28);
		cancelBtn.AddThemeColorOverride("font_color", new Color(1f, 0.97f, 0.94f, 1f));
		cancelBtn.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.04f, 0.04f, 0.98f));
		cancelBtn.AddThemeConstantOverride("outline_size", 4);
		var cancelStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.66f, 0.17f, 0.19f, 0.98f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = new Color(1f, 0.78f, 0.62f, 0.92f),
			CornerRadiusTopLeft = 16,
			CornerRadiusTopRight = 16,
			CornerRadiusBottomRight = 16,
			CornerRadiusBottomLeft = 16
		};
		cancelBtn.AddThemeStyleboxOverride("normal", cancelStyle);
		cancelBtn.AddThemeStyleboxOverride("hover", cancelStyle);
		cancelBtn.AddThemeStyleboxOverride("pressed", cancelStyle);
		cancelBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		cancelBtn.Pressed += Dismiss;
		UIButtonHelper.AttachBounceEffect(cancelBtn);
		btnRow.AddChild(cancelBtn);

		var confirmBtn = new Button
		{
			Text = string.IsNullOrWhiteSpace(confirmText) ? "Xác nhận" : confirmText,
			CustomMinimumSize = new Vector2(236, 66),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		if (SharedOrcishFont != null) confirmBtn.AddThemeFontOverride("font", SharedOrcishFont);
		confirmBtn.AddThemeFontSizeOverride("font_size", 28);
		confirmBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.95f, 1f));
		confirmBtn.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.22f, 0.06f, 0.98f));
		confirmBtn.AddThemeConstantOverride("outline_size", 5);
		if (TexConfirmGreenBtn != null)
		{
			var okStyle = new StyleBoxTexture
			{
				Texture = TexConfirmGreenBtn,
				TextureMarginLeft = 36,
				TextureMarginTop = 18,
				TextureMarginRight = 36,
				TextureMarginBottom = 18
			};
			confirmBtn.AddThemeStyleboxOverride("normal", okStyle);
			confirmBtn.AddThemeStyleboxOverride("hover", okStyle);
			confirmBtn.AddThemeStyleboxOverride("pressed", okStyle);
		}
		confirmBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		confirmBtn.Pressed += () =>
		{
			HapticMedium();
			Dismiss();
			onConfirm?.Invoke();
		};
		UIButtonHelper.AttachBounceEffect(confirmBtn);
		btnRow.AddChild(confirmBtn);

		dim.GuiInput += ev =>
		{
			bool tap = (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (ev is InputEventScreenTouch st && st.Pressed);
			if (tap)
			{
				dim.AcceptEvent();
				Dismiss();
			}
		};

		var inTw = layer.CreateTween().SetParallel(true);
		inTw.TweenProperty(dim, "color:a", 0.72f, 0.16f);
		inTw.TweenProperty(dialog, "scale", Vector2.One, 0.22f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		inTw.TweenProperty(dialog, "modulate:a", 1f, 0.16f);
	}
}

internal sealed partial class HoldRepeatController : Node
{
	private Button _btn;
	private Action _onStep;
	private bool _holding = false;
	private float _heldSec = 0f;
	private float _repeatCooldown = 0f;

	public void Configure(Button btn, Action onStep)
	{
		_btn = btn;
		_onStep = onStep;
	}

	public override void _Ready()
	{
		if (_btn == null) return;
		_btn.ButtonDown += OnDown;
		_btn.ButtonUp += OnUp;
		_btn.MouseExited += OnUp;
	}

	public override void _ExitTree()
	{
		if (_btn != null && IsInstanceValid(_btn))
		{
			_btn.ButtonDown -= OnDown;
			_btn.ButtonUp -= OnUp;
			_btn.MouseExited -= OnUp;
		}
	}

	private void OnDown()
	{
		if (_btn == null || _btn.Disabled) return;
		_holding = true;
		_heldSec = 0f;
		_repeatCooldown = 0.34f;
		MobileUiHelper.HapticLight();
		_onStep?.Invoke();
	}

	private void OnUp()
	{
		_holding = false;
	}

	public override void _Process(double delta)
	{
		if (!_holding || !IsInstanceValid(_btn) || _btn.Disabled || !_btn.IsVisibleInTree())
		{
			_holding = false;
			return;
		}

		float dt = (float)delta;
		_heldSec += dt;
		_repeatCooldown -= dt;
		if (_repeatCooldown <= 0f)
		{
			MobileUiHelper.HapticLight();
			_onStep?.Invoke();
			// Tăng tốc dần theo thời gian nhấn giữ (0.13s -> 0.045s)
			float accel = Mathf.Clamp((_heldSec - 0.34f) / 1.8f, 0f, 1f);
			_repeatCooldown = Mathf.Lerp(0.13f, 0.045f, accel);
		}
	}
}

internal sealed partial class ElasticOverscrollController : Node
{
	private static readonly Font PullOrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");

	private ScrollContainer _scroll;
	private Control _content;
	private float _maxPull = 104f;
	private Func<Task> _onPullRefresh;
	private PanelContainer _refreshPill;
	private Label _refreshLabel;
	private bool _isRefreshing = false;
	private bool _crossedRefreshThreshold = false;

	private const float Resistance = 170f;
	private const float DragDeadzonePx = 9f;
	private const float RefreshTriggerPullPx = 66f;

	private bool _pointerActive = false;
	private bool _usingTouch = false;
	private int _activeTouchIndex = -1;
	private bool _dragEngaged = false;
	private Vector2 _pressPos;
	private Vector2 _lastPos;
	private float _rawPullY = 0f;
	private float _overscrollY = 0f;
	private float _springVelY = 0f;
	private float _inertiaVelY = 0f;
	private float _scrollExactY = 0f;
	private bool _isSpringingBack = false;
	private bool _appliedNonZeroOffset = false;

	public void Configure(ScrollContainer scroll, float maxPull, Func<Task> onPullRefresh = null)
	{
		_scroll = scroll;
		_maxPull = Mathf.Clamp(maxPull, 48f, 180f);
		_onPullRefresh = onPullRefresh;
	}

	public void SetPullRefreshCallback(Func<Task> onPullRefresh)
	{
		_onPullRefresh = onPullRefresh;
	}

	private void EnsureRefreshPill()
	{
		if (_refreshPill != null && IsInstanceValid(_refreshPill)) return;
		if (!IsInstanceValid(_scroll) || _scroll.GetParent() is not Control parentCtrl) return;

		_refreshPill = new PanelContainer
		{
			Name = "PullRefreshIndicator",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_refreshPill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.16f, 0.21f, 0.94f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = new Color(0.96f, 0.80f, 0.36f, 0.88f),
			CornerRadiusTopLeft = 20,
			CornerRadiusTopRight = 20,
			CornerRadiusBottomRight = 20,
			CornerRadiusBottomLeft = 20,
			ContentMarginLeft = 20,
			ContentMarginTop = 7,
			ContentMarginRight = 20,
			ContentMarginBottom = 7
		});

		_refreshLabel = new Label
		{
			Text = "↓ Kéo xuống để làm mới",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (PullOrcishFont != null) _refreshLabel.AddThemeFontOverride("font", PullOrcishFont);
		_refreshLabel.AddThemeFontSizeOverride("font_size", 23);
		_refreshLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.98f, 0.96f, 1f));
		_refreshPill.AddChild(_refreshLabel);
		parentCtrl.AddChild(_refreshPill);
	}

	private void UpdateRefreshIndicatorVisual()
	{
		if (_onPullRefresh == null) return;
		if (_isRefreshing)
		{
			EnsureRefreshPill();
			if (_refreshPill == null || !IsInstanceValid(_refreshPill)) return;
			_refreshPill.Visible = true;
			_refreshPill.Modulate = Colors.White;
			if (_refreshLabel != null)
			{
				_refreshLabel.Text = "↻ Đang tải lại dữ liệu...";
				_refreshLabel.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.48f, 1f));
			}
			PositionRefreshPill(14f);
			return;
		}

		if (_overscrollY > 20f && _pointerActive)
		{
			EnsureRefreshPill();
			if (_refreshPill == null || !IsInstanceValid(_refreshPill)) return;

			bool ready = _overscrollY >= RefreshTriggerPullPx;
			if (ready && !_crossedRefreshThreshold)
			{
				_crossedRefreshThreshold = true;
				MobileUiHelper.HapticLight();
			}
			else if (!ready)
			{
				_crossedRefreshThreshold = false;
			}

			_refreshPill.Visible = true;
			float alpha = Mathf.Clamp((_overscrollY - 20f) / 36f, 0f, 1f);
			_refreshPill.Modulate = new Color(1f, 1f, 1f, alpha);
			if (_refreshLabel != null)
			{
				_refreshLabel.Text = ready ? "↻ Thả tay để làm mới!" : "↓ Kéo xuống để làm mới";
				_refreshLabel.AddThemeColorOverride("font_color", ready
					? new Color(1f, 0.92f, 0.46f, 1f)
					: new Color(0.86f, 0.96f, 0.95f, 0.95f));
			}
			PositionRefreshPill(Mathf.Min(18f, _overscrollY * 0.25f));
		}
		else if (_refreshPill != null && IsInstanceValid(_refreshPill) && _refreshPill.Visible)
		{
			_refreshPill.Visible = false;
			_crossedRefreshThreshold = false;
		}
	}

	private void PositionRefreshPill(float yOffset)
	{
		if (_refreshPill == null || !IsInstanceValid(_refreshPill) || !IsInstanceValid(_scroll)) return;
		Vector2 pillSize = _refreshPill.GetCombinedMinimumSize();
		float cx = _scroll.Position.X + (_scroll.Size.X - pillSize.X) * 0.5f;
		float topY = _scroll.Position.Y + yOffset;
		_refreshPill.Position = new Vector2(cx, topY);
	}

	private async Task TriggerPullRefreshAsync()
	{
		if (_isRefreshing || _onPullRefresh == null) return;
		_isRefreshing = true;
		MobileUiHelper.HapticMedium();
		UpdateRefreshIndicatorVisual();
		try
		{
			var task = _onPullRefresh();
			if (task != null) await task;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				await ToSignal(GetTree().CreateTimer(0.32f), SceneTreeTimer.SignalName.Timeout);
			}
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[PullToRefresh] Lỗi làm mới: {ex.Message}");
		}
		finally
		{
			_isRefreshing = false;
			_crossedRefreshThreshold = false;
			if (IsInstanceValid(_refreshPill))
			{
				_refreshPill.Visible = false;
			}
		}
	}

	private Control ResolveContent()
	{
		if (IsInstanceValid(_content) && _content.GetParent() == _scroll) return _content;
		_content = null;
		if (!IsInstanceValid(_scroll)) return null;

		int count = _scroll.GetChildCount();
		for (int i = 0; i < count; i++)
		{
			if (_scroll.GetChild(i) is Control c && c is not ScrollBar)
			{
				_content = c;
				break;
			}
		}
		return _content;
	}

	private bool IsPointInsideScrollAndUnblocked(Vector2 vpPos)
	{
		if (!IsInstanceValid(_scroll) || !_scroll.IsVisibleInTree()) return false;
		Vector2 localPos = _scroll.GetGlobalTransformWithCanvas().AffineInverse() * vpPos;
		if (!new Rect2(Vector2.Zero, _scroll.Size).HasPoint(localPos)) return false;

		var hovered = _scroll.GetViewport()?.GuiGetHoveredControl();
		if (hovered != null && hovered != _scroll && !_scroll.IsAncestorOf(hovered))
		{
			return false;
		}
		return true;
	}

	public override void _Input(InputEvent @event)
	{
		if (!IsInstanceValid(_scroll) || !_scroll.IsVisibleInTree())
		{
			ResetGesture();
			return;
		}

		var content = ResolveContent();
		if (content == null) return;

		if (@event is InputEventScreenTouch st)
		{
			if (st.Pressed)
			{
				if (!_pointerActive && IsPointInsideScrollAndUnblocked(st.Position))
				{
					BeginPointer(st.Position, isTouch: true, touchIndex: st.Index);
				}
			}
			else if (_pointerActive && _usingTouch && st.Index == _activeTouchIndex)
			{
				EndPointer();
			}
			return;
		}

		if (@event is InputEventScreenDrag sd)
		{
			if (_pointerActive && _usingTouch && sd.Index == _activeTouchIndex)
			{
				HandleDrag(sd.Position, isTouch: true);
			}
			return;
		}

		// Tránh xử lý trùng sự kiện chuột giả lập khi đang kéo bằng cảm ứng trên thiết bị di động
		if (_pointerActive && _usingTouch) return;

		if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
		{
			if (mb.Pressed)
			{
				if (!_pointerActive && IsPointInsideScrollAndUnblocked(mb.Position))
				{
					BeginPointer(mb.Position, isTouch: false, touchIndex: -1);
				}
			}
			else if (_pointerActive && !_usingTouch)
			{
				EndPointer();
			}
			return;
		}

		if (@event is InputEventMouseMotion mm && _pointerActive && !_usingTouch)
		{
			if ((mm.ButtonMask & MouseButtonMask.Left) == 0)
			{
				EndPointer();
				return;
			}
			HandleDrag(mm.Position, isTouch: false);
		}
	}

	private void BeginPointer(Vector2 pos, bool isTouch, int touchIndex)
	{
		_pointerActive = true;
		_usingTouch = isTouch;
		_activeTouchIndex = touchIndex;
		_dragEngaged = false;
		_pressPos = pos;
		_lastPos = pos;
		_isSpringingBack = false;
		_springVelY = 0f;
		_inertiaVelY = 0f;
		_scrollExactY = _scroll.ScrollVertical;

		// Nếu người chơi chạm lại ngay lúc đang đàn hồi về, giữ tiếp độ kéo hiện tại cho mượt
		if (Mathf.Abs(_overscrollY) > 0.5f)
		{
			float ratio = Mathf.Clamp(Mathf.Abs(_overscrollY) / _maxPull, 0f, 0.94f);
			_rawPullY = Mathf.Sign(_overscrollY) * Resistance * (ratio / (1f - ratio));
		}
		else
		{
			_rawPullY = 0f;
		}
	}

	private void HandleDrag(Vector2 pos, bool isTouch)
	{
		var content = ResolveContent();
		if (content == null) return;

		float dy = pos.Y - _lastPos.Y;
		_lastPos = pos;
		if (Mathf.Abs(dy) < 0.01f) return;

		if (!_dragEngaged)
		{
			Vector2 total = pos - _pressPos;
			if (Mathf.Abs(total.Y) < DragDeadzonePx) return;
			if (Mathf.Abs(total.X) > Mathf.Abs(total.Y) * 1.15f)
			{
				// Vuốt ngang -> không chặn cử chỉ ngang
				ResetGesture();
				return;
			}
			_dragEngaged = true;
			dy = total.Y;
		}

		MobileUiHelper.MarkScrollDraggedNow();

		float dt = Mathf.Max(0.008f, (float)GetProcessDeltaTime());
		_inertiaVelY = Mathf.Lerp(_inertiaVelY, dy / dt, 0.45f);

		float maxScroll = Mathf.Max(0f, content.Size.Y - _scroll.Size.Y);
		bool atTop = _scroll.ScrollVertical <= 0;
		bool atBottom = _scroll.ScrollVertical >= Mathf.FloorToInt(maxScroll);
		bool alreadyOver = Mathf.Abs(_rawPullY) > 0.5f;

		if (alreadyOver || (atTop && dy > 0f) || (atBottom && dy < 0f))
		{
			float prevRaw = _rawPullY;
			_rawPullY += dy;

			// Nếu kéo ngược lại qua mốc 0 vào vùng cuộn bình thường khi nội dung dài hơn khung
			if (maxScroll > 1f && ((prevRaw > 0f && _rawPullY < 0f) || (prevRaw < 0f && _rawPullY > 0f)))
			{
				float leftover = _rawPullY;
				_rawPullY = 0f;
				_overscrollY = 0f;
				if (!isTouch)
				{
					_scrollExactY = Mathf.Clamp(_scroll.ScrollVertical - leftover, 0f, maxScroll);
					_scroll.ScrollVertical = Mathf.RoundToInt(_scrollExactY);
				}
			}
			else
			{
				float absPull = Mathf.Abs(_rawPullY);
				_overscrollY = Mathf.Sign(_rawPullY) * _maxPull * (1f - 1f / (1f + absPull / Resistance));
			}
		}
		else if (!isTouch && maxScroll > 1f)
		{
			// Trên desktop, cho phép kéo chuột cuộn mượt như màn hình cảm ứng
			_scrollExactY = Mathf.Clamp(_scrollExactY - dy, 0f, maxScroll);
			_scroll.ScrollVertical = Mathf.RoundToInt(_scrollExactY);
		}
	}

	private void EndPointer()
	{
		bool wasEngaged = _dragEngaged;
		bool wasTouch = _usingTouch;
		_pointerActive = false;
		_usingTouch = false;
		_activeTouchIndex = -1;
		_dragEngaged = false;

		if (!wasEngaged) return;

		if (Mathf.Abs(_overscrollY) > 0.5f)
		{
			if (_onPullRefresh != null && _overscrollY >= RefreshTriggerPullPx && !_isRefreshing)
			{
				_ = TriggerPullRefreshAsync();
			}
			else if (Mathf.Abs(_overscrollY) > 54f)
			{
				MobileUiHelper.HapticLight();
			}
			_isSpringingBack = true;
			_springVelY = 0f;
			_inertiaVelY = 0f;
			_rawPullY = 0f;
		}
		else if (wasTouch)
		{
			// Trên mobile, ScrollContainer tự xử lý quán tính khi ở giữa danh sách
			_inertiaVelY = 0f;
		}
	}

	private void ResetGesture()
	{
		_pointerActive = false;
		_usingTouch = false;
		_activeTouchIndex = -1;
		_dragEngaged = false;
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_scroll) || !_scroll.IsVisibleInTree())
		{
			if (_appliedNonZeroOffset)
			{
				_overscrollY = 0f;
				_rawPullY = 0f;
				_isSpringingBack = false;
				_inertiaVelY = 0f;
				_appliedNonZeroOffset = false;
			}
			return;
		}

		var content = ResolveContent();
		if (content == null) return;

		float dt = Mathf.Min(0.05f, (float)delta);

		// 1. Quán tính cuộn (desktop mouse fling) + tự bật nhẹ khi chạm biên
		if (!_pointerActive && !_isSpringingBack && Mathf.Abs(_inertiaVelY) > 25f)
		{
			float maxScroll = Mathf.Max(0f, content.Size.Y - _scroll.Size.Y);
			if (maxScroll <= 1f)
			{
				_inertiaVelY = 0f;
			}
			else
			{
				float nextY = _scrollExactY - _inertiaVelY * dt;
				if (nextY < 0f)
				{
					_scrollExactY = 0f;
					_scroll.ScrollVertical = 0;
					_overscrollY = Mathf.Clamp(-nextY * 0.45f, 0f, _maxPull * 0.45f);
					_isSpringingBack = true;
					_springVelY = 0f;
					_inertiaVelY = 0f;
				}
				else if (nextY > maxScroll)
				{
					_scrollExactY = maxScroll;
					_scroll.ScrollVertical = Mathf.RoundToInt(maxScroll);
					_overscrollY = -Mathf.Clamp((nextY - maxScroll) * 0.45f, 0f, _maxPull * 0.45f);
					_isSpringingBack = true;
					_springVelY = 0f;
					_inertiaVelY = 0f;
				}
				else
				{
					_scrollExactY = nextY;
					_scroll.ScrollVertical = Mathf.RoundToInt(_scrollExactY);
					_inertiaVelY *= Mathf.Exp(-6.8f * dt);
				}
			}
		}

		// 2. Đàn hồi lò xo (damped spring) trả về vị trí 0 êm ái khi thả tay
		if (_isSpringingBack)
		{
			const float stiffness = 210f;
			const float damping = 26f;
			float accel = -stiffness * _overscrollY - damping * _springVelY;
			_springVelY += accel * dt;
			_overscrollY += _springVelY * dt;

			if (Mathf.Abs(_overscrollY) < 0.35f && Mathf.Abs(_springVelY) < 2.5f)
			{
				_overscrollY = 0f;
				_springVelY = 0f;
				_isSpringingBack = false;
			}
		}

		// 3. Áp dụng độ dịch thị giác lên nội dung bên trong ScrollContainer
		if (Mathf.Abs(_overscrollY) > 0.05f)
		{
			content.Position = new Vector2(content.Position.X, -_scroll.ScrollVertical + _overscrollY);
			_appliedNonZeroOffset = true;
		}
		else if (_appliedNonZeroOffset)
		{
			content.Position = new Vector2(content.Position.X, -_scroll.ScrollVertical);
			_appliedNonZeroOffset = false;
		}

		UpdateRefreshIndicatorVisual();
	}
}

internal sealed partial class GlobalMobileUxController : Node
{
	private static readonly Font BannerFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");
	private CanvasLayer _netLayer;
	private PanelContainer _netBanner;
	private Label _netLabel;
	private Button _netRetryBtn;
	private StyleBoxFlat _netOfflineStyle;
	private StyleBoxFlat _netOnlineStyle;
	private Tween _netTween;
	private bool _isRetrying = false;

	public override void _Ready()
	{
		ApiClient.NetworkErrorOccurred += OnNetworkOffline;
		ApiClient.NetworkRecovered += OnNetworkRecovered;
	}

	public override void _ExitTree()
	{
		ApiClient.NetworkErrorOccurred -= OnNetworkOffline;
		ApiClient.NetworkRecovered -= OnNetworkRecovered;
		if (IsInstanceValid(_netLayer)) _netLayer.QueueFree();
	}

	private void EnsureNetworkBanner()
	{
		if (IsInstanceValid(_netBanner)) return;
		var root = GetTree()?.Root;
		if (root == null) return;

		_netLayer = new CanvasLayer { Name = "GlobalNetworkStatusLayer", Layer = 130 };
		root.AddChild(_netLayer);

		_netOfflineStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.58f, 0.14f, 0.14f, 0.96f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = new Color(1f, 0.76f, 0.42f, 0.95f),
			CornerRadiusTopLeft = 16,
			CornerRadiusTopRight = 16,
			CornerRadiusBottomRight = 16,
			CornerRadiusBottomLeft = 16,
			ContentMarginLeft = 20,
			ContentMarginTop = 10,
			ContentMarginRight = 14,
			ContentMarginBottom = 10
		};
		_netOnlineStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.10f, 0.44f, 0.24f, 0.96f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = new Color(0.68f, 1f, 0.76f, 0.95f),
			CornerRadiusTopLeft = 16,
			CornerRadiusTopRight = 16,
			CornerRadiusBottomRight = 16,
			CornerRadiusBottomLeft = 16,
			ContentMarginLeft = 22,
			ContentMarginTop = 10,
			ContentMarginRight = 22,
			ContentMarginBottom = 10
		};

		_netBanner = new PanelContainer
		{
			Name = "NetworkStatusBanner",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_netBanner.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_netBanner.OffsetLeft = -420f;
		_netBanner.OffsetRight = 420f;
		_netBanner.OffsetTop = 16f;
		_netBanner.OffsetBottom = 78f;
		_netBanner.AddThemeStyleboxOverride("panel", _netOfflineStyle);
		_netLayer.AddChild(_netBanner);

		var hbox = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hbox.AddThemeConstantOverride("separation", 14);
		_netBanner.AddChild(hbox);

		_netLabel = new Label
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			Text = "⚠ Mất kết nối máy chủ — kiểm tra mạng rồi thử lại"
		};
		if (BannerFont != null) _netLabel.AddThemeFontOverride("font", BannerFont);
		_netLabel.AddThemeFontSizeOverride("font_size", 24);
		_netLabel.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.94f, 1f));
		hbox.AddChild(_netLabel);

		_netRetryBtn = new Button
		{
			Text = "Thử lại",
			CustomMinimumSize = new Vector2(126, 44),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		if (BannerFont != null) _netRetryBtn.AddThemeFontOverride("font", BannerFont);
		_netRetryBtn.AddThemeFontSizeOverride("font_size", 23);
		_netRetryBtn.AddThemeColorOverride("font_color", new Color(0.20f, 0.10f, 0.02f, 1f));
		var retryStyle = new StyleBoxFlat
		{
			BgColor = new Color(1f, 0.84f, 0.34f, 1f),
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomRight = 10,
			CornerRadiusBottomLeft = 10,
			ContentMarginLeft = 12,
			ContentMarginRight = 12
		};
		_netRetryBtn.AddThemeStyleboxOverride("normal", retryStyle);
		_netRetryBtn.AddThemeStyleboxOverride("hover", retryStyle);
		_netRetryBtn.AddThemeStyleboxOverride("pressed", retryStyle);
		_netRetryBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_netRetryBtn.Pressed += OnRetryPressed;
		hbox.AddChild(_netRetryBtn);
	}

	private void OnNetworkOffline(string message)
	{
		if (!IsInsideTree()) return;
		EnsureNetworkBanner();
		if (!IsInstanceValid(_netBanner)) return;

		_netTween?.Kill();
		_netBanner.AddThemeStyleboxOverride("panel", _netOfflineStyle);
		if (_netLabel != null)
		{
			_netLabel.HorizontalAlignment = HorizontalAlignment.Left;
			_netLabel.Text = "⚠ Mất kết nối máy chủ — kiểm tra mạng rồi thử lại";
		}
		if (_netRetryBtn != null)
		{
			_netRetryBtn.Visible = true;
			_netRetryBtn.Disabled = false;
			_netRetryBtn.Text = "Thử lại";
		}
		_netBanner.Visible = true;
		_netBanner.Modulate = new Color(1, 1, 1, 0);
		_netBanner.OffsetTop = -40f;
		_netBanner.OffsetBottom = 22f;

		_netTween = CreateTween().SetParallel(true);
		_netTween.TweenProperty(_netBanner, "modulate:a", 1f, 0.22f);
		_netTween.TweenProperty(_netBanner, "offset_top", 16f, 0.24f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		_netTween.TweenProperty(_netBanner, "offset_bottom", 78f, 0.24f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	private void OnNetworkRecovered()
	{
		if (!IsInsideTree() || !IsInstanceValid(_netBanner) || !_netBanner.Visible) return;
		_netTween?.Kill();
		_netBanner.AddThemeStyleboxOverride("panel", _netOnlineStyle);
		if (_netLabel != null)
		{
			_netLabel.HorizontalAlignment = HorizontalAlignment.Center;
			_netLabel.Text = "✓ Đã khôi phục kết nối máy chủ!";
		}
		if (_netRetryBtn != null) _netRetryBtn.Visible = false;

		_netTween = CreateTween();
		_netTween.TweenInterval(2.0f);
		_netTween.TweenProperty(_netBanner, "modulate:a", 0f, 0.28f);
		_netTween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_netBanner)) _netBanner.Visible = false;
		}));
	}

	private async void OnRetryPressed()
	{
		if (_isRetrying) return;
		var api = ApiClient.Instance;
		if (api == null) return;
		_isRetrying = true;
		MobileUiHelper.HapticLight();
		if (IsInstanceValid(_netRetryBtn))
		{
			_netRetryBtn.Disabled = true;
			_netRetryBtn.Text = "Đang thử...";
		}
		bool ok = await api.CheckConnectivityAsync();
		_isRetrying = false;
		if (!ok && IsInstanceValid(_netRetryBtn))
		{
			_netRetryBtn.Disabled = false;
			_netRetryBtn.Text = "Thử lại";
		}
	}
	public override void _Input(InputEvent @event)
	{
		var vp = GetViewport();
		if (vp == null) return;

		Control focusOwner = vp.GuiGetFocusOwner();
		if (focusOwner == null || !IsInstanceValid(focusOwner)) return;
		if (focusOwner is not LineEdit && focusOwner is not TextEdit) return;

		if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
		{
			focusOwner.ReleaseFocus();
			DisplayServer.VirtualKeyboardHide();
			vp.SetInputAsHandled();
			return;
		}

		Vector2 tapPos;
		if (@event is InputEventScreenTouch st && st.Pressed)
		{
			tapPos = st.Position;
		}
		else if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
		{
			tapPos = mb.Position;
		}
		else
		{
			return;
		}

		Vector2 localPos = focusOwner.GetGlobalTransformWithCanvas().AffineInverse() * tapPos;
		bool insideFocusedInput = new Rect2(Vector2.Zero, focusOwner.Size).HasPoint(localPos);
		if (!insideFocusedInput)
		{
			MobileUiHelper.MarkKeyboardDismissedThisFrame();
			focusOwner.ReleaseFocus();
			CallDeferred(MethodName.HideKeyboardIfNoTextInputFocused);
		}
	}

	private void HideKeyboardIfNoTextInputFocused()
	{
		var vp = GetViewport();
		var currentFocus = vp?.GuiGetFocusOwner();
		if (currentFocus is LineEdit || currentFocus is TextEdit) return;
		DisplayServer.VirtualKeyboardHide();
	}
}

internal sealed partial class SafeAreaWatcher : Node
{
	private Action _onChanged;
	private Rect2I _lastSafeArea = new(-1, -1, -1, -1);
	private Vector2I _lastWindowSize = new(-1, -1);
	private double _accum = 0.0;

	public void Configure(Action onChanged)
	{
		_onChanged = onChanged;
	}

	public override void _Ready()
	{
		CheckAndNotify();
	}

	public override void _Process(double delta)
	{
		_accum += delta;
		if (_accum < 0.30) return;
		_accum = 0.0;
		CheckAndNotify();
	}

	private void CheckAndNotify()
	{
		Rect2I currentSafe = DisplayServer.GetDisplaySafeArea();
		Vector2I currentWin = DisplayServer.WindowGetSize();
		if (currentSafe != _lastSafeArea || currentWin != _lastWindowSize)
		{
			_lastSafeArea = currentSafe;
			_lastWindowSize = currentWin;
			_onChanged?.Invoke();
		}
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
