using System.Collections.Generic;
using Godot;

namespace MarketMobile.Core;

/// <summary>
/// Danh mục khung ảnh đại diện dùng chung cho ProfileModal, AvatarPicker, Lobby và PublicProfileModal.
/// Tất cả khung đều sử dụng asset rỗng giữa (transparent center) để hiển thị sắc nét trên mọi ảnh đại diện.
/// </summary>
public static class PlayerAvatarFrameCatalog
{
	public readonly struct AvatarFrameInfo
	{
		public readonly int Index;
		public readonly string Name;
		public readonly string TexturePath;
		public readonly Color Tint;
		public readonly float InsetRatio;
		public readonly bool IsLocked;
		public readonly string CategoryTag;
		public readonly string UnlockHint;
		public readonly Color AccentColor;

		public AvatarFrameInfo(
			int index,
			string name,
			string texturePath,
			Color tint,
			float insetRatio = 0.08f,
			bool isLocked = false,
			string categoryTag = "",
			string unlockHint = "",
			Color? accentColor = null)
		{
			Index = index;
			Name = name;
			TexturePath = texturePath;
			Tint = tint;
			InsetRatio = insetRatio;
			IsLocked = isLocked;
			CategoryTag = categoryTag ?? string.Empty;
			UnlockHint = unlockHint ?? string.Empty;
			AccentColor = accentColor ?? new Color(1f, 0.86f, 0.36f, 1f);
		}
	}

	private const string FramePreview = "res://assets/sprites/ui/avarta_modal_profile/modal_ui/frame_avatar_preview.png";
	private const string FrameGold = "res://assets/sprites/ui/victory_lose/summary/controls/frame_avatar_gold.png";
	private const string FrameSlate = "res://assets/sprites/ui/victory_lose/summary/controls/frame_avatar_slate.png";
	private const string FrameOctagon = "res://assets/sprites/ui/loading/03_SlotsAndHeader/slot_item_frame.png";
	private const string FrameBrightGold = "res://assets/sprites/ui/avarta_modal_profile/modal_ui/frame_avatar_selected.png";

	// Khung Tuyệt phẩm · Nhân vật · Trang phục (đang khóa, kiểu Liên Quân)
	private const string FrameMasterDragon = "res://assets/sprites/ui/avarta_modal_profile/frames/frame_master_dragon.png";
	private const string FrameRankChallenger = "res://assets/sprites/ui/avarta_modal_profile/frames/frame_rank_challenger.png";
	private const string FrameHeroShipper = "res://assets/sprites/ui/avarta_modal_profile/frames/frame_hero_shipper.png";
	private const string FrameHeroFrost = "res://assets/sprites/ui/avarta_modal_profile/frames/frame_hero_frost.png";
	private const string FrameHeroBlossom = "res://assets/sprites/ui/avarta_modal_profile/frames/frame_hero_blossom.png";
	private const string FrameSkinRoyal = "res://assets/sprites/ui/avarta_modal_profile/frames/frame_skin_royal.png";

	public static readonly AvatarFrameInfo[] Frames =
	{
		new(0, "Cổ Điển",       FramePreview,        Colors.White,                       0.075f),
		new(1, "Hoàng Kim",     FrameGold,           Colors.White,                       0.085f),
		new(2, "Thép Xám",      FrameSlate,          Colors.White,                       0.085f),
		new(3, "Bát Giác",      FrameOctagon,        Colors.White,                       0.095f),
		new(4, "Ngọc Bích",     FrameSlate,          new Color(0.55f, 1.24f, 0.92f, 1f), 0.085f),
		new(5, "Băng Lam",      FrameSlate,          new Color(0.64f, 1.14f, 1.36f, 1f), 0.085f),
		new(6, "Tử Ngọc",       FrameSlate,          new Color(1.20f, 0.78f, 1.34f, 1f), 0.085f),
		new(7, "Chu Sa",        FrameGold,           new Color(1.16f, 0.56f, 0.54f, 1f), 0.085f),
		new(8, "Ánh Dương",     FrameBrightGold,     Colors.White,                       0.065f),

		// 6 khung đặc biệt (tạm khóa cho các mùa sự kiện / nhân vật / trang phục sắp mở)
		new(9,  "Long Phụng",    FrameMasterDragon,   Colors.White, 0.112f, isLocked: true, categoryTag: "Tuyệt phẩm", unlockHint: "Sự kiện đặc biệt · Sắp ra mắt",            accentColor: new Color(1.00f, 0.82f, 0.28f, 1f)),
		new(10, "Vương Miện",    FrameRankChallenger, Colors.White, 0.112f, isLocked: true, categoryTag: "Thách Đấu",  unlockHint: "Đạt bậc Thách Đấu mùa giải · Sắp ra mắt",  accentColor: new Color(1.00f, 0.42f, 0.36f, 1f)),
		new(11, "Hỏa Tốc",       FrameHeroShipper,    Colors.White, 0.105f, isLocked: true, categoryTag: "Cậu Năm",    unlockHint: "Khung nhân vật Cậu Năm · Sắp ra mắt",      accentColor: new Color(1.00f, 0.58f, 0.22f, 1f)),
		new(12, "Băng Tâm",      FrameHeroFrost,      Colors.White, 0.145f, isLocked: true, categoryTag: "Ông Chín",   unlockHint: "Khung nhân vật Ông Chín · Sắp ra mắt",     accentColor: new Color(0.46f, 0.90f, 1.00f, 1f)),
		new(13, "Hương Sen",     FrameHeroBlossom,    Colors.White, 0.128f, isLocked: true, categoryTag: "Bé Ba",      unlockHint: "Khung nhân vật Bé Ba · Sắp ra mắt",        accentColor: new Color(1.00f, 0.62f, 0.74f, 1f)),
		new(14, "Lụa Hoàng Gia", FrameSkinRoyal,      Colors.White, 0.115f, isLocked: true, categoryTag: "Trang phục", unlockHint: "Bộ sưu tập Trang phục · Sắp ra mắt",       accentColor: new Color(0.80f, 0.54f, 1.00f, 1f)),
		new(15, "Song Hành", FrameBrightGold, new Color(1.00f, 0.72f, 0.84f, 1f), 0.065f, isLocked: true, categoryTag: "Cặp đôi", unlockHint: "Đạt 50 Điểm Thân Thiết 2v2 để mở khóa", accentColor: new Color(1.00f, 0.52f, 0.74f, 1f)),
		new(16, "Tâm Giao", FrameGold, new Color(1.00f, 0.84f, 0.48f, 1f), 0.085f, isLocked: true, categoryTag: "Cặp đôi", unlockHint: "Đạt 150 Điểm Thân Thiết 2v2 để mở khóa", accentColor: new Color(1.00f, 0.76f, 0.30f, 1f))
	};

	public static int Count => Frames.Length;

	public static int UnlockedCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < Frames.Length; i++)
			{
				if (IsUnlocked(i)) count++;
			}
			return count > 0 ? count : 1;
		}
	}

	private static readonly Dictionary<string, Texture2D> TextureCache = new();

	public static int ClampIndex(int index) =>
		Frames.Length > 0 ? Mathf.Clamp(index, 0, Frames.Length - 1) : 0;

	public static AvatarFrameInfo GetInfo(int index) => Frames[ClampIndex(index)];

	private static readonly HashSet<int> DynamicUnlockedFrames = new();

	public static void SetDynamicUnlockedFrames(IEnumerable<int> frameIndices)
	{
		DynamicUnlockedFrames.Clear();
		if (frameIndices == null) return;
		foreach (int index in frameIndices) UnlockDynamicFrame(index);
	}

	public static void UnlockDynamicFrame(int frameIndex)
	{
		if (frameIndex >= 0 && frameIndex < Count) DynamicUnlockedFrames.Add(frameIndex);
	}

	public static bool IsUnlocked(int index) =>
		!GetInfo(index).IsLocked || DynamicUnlockedFrames.Contains(ClampIndex(index));

	public static Texture2D GetTexture(int index)
	{
		var info = GetInfo(index);
		if (TextureCache.TryGetValue(info.TexturePath, out var cached) && cached != null)
		{
			return cached;
		}

		var tex = GD.Load<Texture2D>(info.TexturePath);
		if (tex != null)
		{
			TextureCache[info.TexturePath] = tex;
		}
		return tex;
	}

	public static void ApplyFrame(TextureRect overlay, int frameIndex)
	{
		if (overlay == null) return;
		var info = GetInfo(frameIndex);
		overlay.Texture = GetTexture(info.Index);
		overlay.Modulate = info.Tint;
		overlay.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
		overlay.StretchMode = TextureRect.StretchModeEnum.Scale;
		overlay.MouseFilter = Control.MouseFilterEnum.Ignore;
		overlay.Visible = overlay.Texture != null;
	}

	/// <summary>
	/// Đảm bảo container avatar có node overlay khung nằm trên ảnh đại diện và dưới các badge phụ (nút bút, chấm online).
	/// </summary>
	public static TextureRect EnsureFrameOverlay(Control container, int frameIndex, Control insertBefore = null, string overlayName = "AvatarFrameOverlay")
	{
		if (container == null) return null;
		var overlay = container.GetNodeOrNull<TextureRect>(overlayName);
		if (overlay == null)
		{
			overlay = new TextureRect
			{
				Name = overlayName,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			container.AddChild(overlay);
			overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		}

		if (insertBefore != null && insertBefore.GetParent() == container)
		{
			int targetIdx = insertBefore.GetIndex();
			if (overlay.GetIndex() > targetIdx)
			{
				container.MoveChild(overlay, targetIdx);
			}
		}

		ApplyFrame(overlay, frameIndex);
		return overlay;
	}
}
