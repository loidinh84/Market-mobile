using System.Collections.Generic;
using Godot;

namespace MarketMobile.Core;

public sealed class CharacterVisualSpec
{
	public int CharacterId { get; init; }
	public string SpriteFramesPath { get; init; }
	public string PortraitPath { get; init; }
	/// <summary>SpriteFrames hoạt ảnh đứng chờ (Idle) nhìn thẳng dành riêng cho Sảnh & Tab Nhân vật (ưu tiên cao nhất nếu có).</summary>
	public string StageIdleFramesPath { get; init; }
	/// <summary>Ảnh đơn độ phân giải cao (1024x1024) dáng đứng nhìn thẳng (Idle) cho Sảnh & Tab Nhân vật, đi kèm nhịp thở nhẹ tự nhiên.</summary>
	public string StageIdleTexturePath { get; init; }
	public float StageIdleScaleRatioVsMrs7 { get; init; } = 1.0f;
	public bool NativeFacesRight { get; init; }
	public float ScaleRatioVsMrs7 { get; init; } = 1.0f;
	public Vector2 BattleOffset { get; init; } = Vector2.Zero;
	public bool HasCustomVisual { get; init; }
}

/// <summary>
/// Danh mục quản lý tập trung ngoại hình (SpriteFrames 8 khung + ảnh chân dung) cho từng tiểu thương,
/// đảm bảo đồng bộ chiều cao (~190px trong trận), hướng quay và avatar giữa Trận đấu, Sảnh, Cửa hàng và Nhân vật.
/// </summary>
public static class CharacterVisualCatalog
{
	public const string DefaultSpriteFramesPath = "res://resources/sprite_frames/mrs_7_frames.tres";
	public const string DefaultPortraitPath = "res://assets/sprites/icons/avatar_character.png";

	private static readonly Dictionary<int, CharacterVisualSpec> Specs = new()
	{
		[0] = new CharacterVisualSpec
		{
			CharacterId = 0,
			SpriteFramesPath = DefaultSpriteFramesPath,
			PortraitPath = DefaultPortraitPath,
			StageIdleFramesPath = null,
			StageIdleTexturePath = "res://assets/sprites/characters/Mrs. 7/IdleFront.png",
			StageIdleScaleRatioVsMrs7 = 1.0f,
			NativeFacesRight = false,
			ScaleRatioVsMrs7 = 1.0f,
			BattleOffset = Vector2.Zero,
			HasCustomVisual = true
		},
		[1] = new CharacterVisualSpec
		{
			CharacterId = 1,
			SpriteFramesPath = "res://resources/sprite_frames/chu_tu_frames.tres",
			PortraitPath = "res://assets/sprites/icons/avatar_chu_tu.png",
			StageIdleFramesPath = null, // Dùng trực tiếp ảnh IdleFront.png 1024x1024 gốc để sắc nét tuyệt đối trên Sảnh & Tab Nhân vật
			StageIdleTexturePath = "res://assets/sprites/characters/ChuTuBanCa/IdleFront.png",
			StageIdleScaleRatioVsMrs7 = 1.01f, // Ảnh gốc 1024x1024 khớp tỉ lệ 1:1 với Bà Bảy, Ông Chín & Cậu Năm
			NativeFacesRight = true,
			ScaleRatioVsMrs7 = 2.02f, // Khung 512px (cao ~466px) * 0.404 = ~188px khớp tuyệt đối với đội hình
			BattleOffset = new Vector2(0f, 2f),
			HasCustomVisual = true
		},
		[2] = new CharacterVisualSpec
		{
			CharacterId = 2,
			SpriteFramesPath = "res://resources/sprite_frames/be_ba_frames.tres",
			PortraitPath = "res://assets/sprites/icons/avatar_be_ba.png",
			StageIdleFramesPath = "res://resources/sprite_frames/be_ba_idle_frames.tres",
			StageIdleTexturePath = "res://assets/sprites/characters/BeBaBanHoa/IdleFront.png",
			StageIdleScaleRatioVsMrs7 = 2.02f, // Khung 512px của Idle.png khớp chuẩn tỉ lệ Sảnh/Nhân vật với Bà Bảy (1024px)
			NativeFacesRight = true,
			ScaleRatioVsMrs7 = 2.02f, // Khung 512px (cao ~470px) * 0.404 = ~190px khớp tuyệt đối với Bà Bảy (1024px * 0.2)
			BattleOffset = new Vector2(0f, 2f),
			HasCustomVisual = true
		},
		[3] = new CharacterVisualSpec
		{
			CharacterId = 3,
			SpriteFramesPath = "res://resources/sprite_frames/cau_nam_frames.tres",
			PortraitPath = "res://assets/sprites/icons/avatar_cau_nam.png",
			StageIdleFramesPath = null, // Dùng trực tiếp ảnh IdleFront.png 1024x1024 gốc để sắc nét tuyệt đối trên Sảnh & Tab Nhân vật
			StageIdleTexturePath = "res://assets/sprites/characters/CauNamShipper/IdleFront.png",
			StageIdleScaleRatioVsMrs7 = 1.01f, // Ảnh gốc 1024x1024 khớp tỉ lệ 1:1 với Bà Bảy & Ông Chín
			NativeFacesRight = true,
			ScaleRatioVsMrs7 = 2.02f, // Khung 512px (cao ~466px) * 0.404 = ~188px khớp tuyệt đối với Bà Bảy & Bé Ba
			BattleOffset = new Vector2(0f, 2f),
			HasCustomVisual = true
		},
		[4] = new CharacterVisualSpec
		{
			CharacterId = 4,
			SpriteFramesPath = "res://resources/sprite_frames/ty_chuot_frames.tres",
			PortraitPath = "res://assets/sprites/icons/avatar_ty_chuot.png",
			StageIdleFramesPath = "res://resources/sprite_frames/ty_chuot_idle_frames.tres",
			StageIdleTexturePath = "res://assets/sprites/characters/TyChuot/IdleFront.png",
			StageIdleScaleRatioVsMrs7 = 1.94f, // Khung 512px của Idle.png khớp chuẩn tỉ lệ Sảnh/Nhân vật với Bà Bảy (1024px)
			NativeFacesRight = true,
			ScaleRatioVsMrs7 = 1.94f, // Dáng thiếu niên lanh lẹ ~182px (nhỏ gọn hơn người lớn 190px một chút)
			BattleOffset = new Vector2(0f, 5f),
			HasCustomVisual = true
		},
		[5] = new CharacterVisualSpec
		{
			CharacterId = 5,
			SpriteFramesPath = "res://resources/sprite_frames/ong_chin_frames.tres",
			PortraitPath = "res://assets/sprites/icons/avatar_ong_chin.png",
			StageIdleFramesPath = null, // Dùng trực tiếp ảnh IdleFront.png 1024x1024 gốc để sắc nét tuyệt đối trên Sảnh & Tab Nhân vật
			StageIdleTexturePath = "res://assets/sprites/characters/OngChinBanKem/IdleFront.png",
			StageIdleScaleRatioVsMrs7 = 1.01f, // Ảnh gốc 1024x1024 khớp tỉ lệ 1:1 với Bà Bảy (1024px) — thu nhỏ khi hiển thị nên hoàn toàn không bị mờ
			NativeFacesRight = true,
			ScaleRatioVsMrs7 = 2.02f, // Khung 512px (cao ~467px) * 0.404 = ~190px khớp tuyệt đối với Bà Bảy & Bé Ba
			BattleOffset = new Vector2(0f, 2f),
			HasCustomVisual = true
		}
	};

	private static readonly Dictionary<string, SpriteFrames> FramesCache = new();
	private static readonly Dictionary<string, Texture2D> PortraitCache = new();
	private static readonly Dictionary<string, SpriteFrames> StageIdleFramesCache = new();
	private static readonly Dictionary<ulong, Tween> StageBreathTweens = new();

	public static CharacterVisualSpec GetSpec(int characterId)
	{
		if (Specs.TryGetValue(characterId, out var spec))
		{
			return spec;
		}

		return new CharacterVisualSpec
		{
			CharacterId = characterId,
			SpriteFramesPath = DefaultSpriteFramesPath,
			PortraitPath = DefaultPortraitPath,
			NativeFacesRight = false,
			ScaleRatioVsMrs7 = 1.0f,
			BattleOffset = Vector2.Zero,
			HasCustomVisual = false
		};
	}

	public static bool HasCustomVisual(int characterId) => GetSpec(characterId).HasCustomVisual;

	public static Color GetEffectiveTint(CharacterProfile profile)
	{
		if (profile == null) return Colors.White;
		return HasCustomVisual(profile.Id) ? Colors.White : profile.Tint;
	}

	public static Color GetSkinTint(string skinId) => skinId switch
	{
		"hat_pink" => new Color(1.04f, 0.93f, 0.98f, 1f),
		"skin_apron_gold" => new Color(1.06f, 0.95f, 0.64f, 1f),
		"skin_hat_jade" => new Color(0.82f, 1.05f, 0.95f, 1f),
		"skin_night_violet" => new Color(0.86f, 0.78f, 1.08f, 1f),
		_ => Colors.White
	};

	public static Color GetEffectiveTintWithSkin(CharacterProfile profile, string skinId)
	{
		Color baseTint = GetEffectiveTint(profile);
		Color skinTint = GetSkinTint(skinId);
		return new Color(
			Mathf.Clamp(baseTint.R * skinTint.R, 0f, 1.2f),
			Mathf.Clamp(baseTint.G * skinTint.G, 0f, 1.2f),
			Mathf.Clamp(baseTint.B * skinTint.B, 0f, 1.2f),
			baseTint.A);
	}

	public static string GetPortraitPath(int characterId)
	{
		var spec = GetSpec(characterId);
		return !string.IsNullOrEmpty(spec.PortraitPath) && ResourceLoader.Exists(spec.PortraitPath)
			? spec.PortraitPath
			: DefaultPortraitPath;
	}

	public static Texture2D GetPortraitTexture(int characterId)
	{
		string path = GetPortraitPath(characterId);
		if (PortraitCache.TryGetValue(path, out var cached) && cached != null)
		{
			return cached;
		}
		var tex = GD.Load<Texture2D>(path) ?? GD.Load<Texture2D>(DefaultPortraitPath);
		if (tex != null) PortraitCache[path] = tex;
		return tex;
	}

	public static Texture2D GetStageIdleTexture(int characterId)
	{
		var spec = GetSpec(characterId);
		string path = !string.IsNullOrEmpty(spec.StageIdleTexturePath) && ResourceLoader.Exists(spec.StageIdleTexturePath)
			? spec.StageIdleTexturePath
			: "res://assets/sprites/characters/Mrs. 7/IdleFront.png";
		if (PortraitCache.TryGetValue(path, out var cached) && cached != null)
		{
			return cached;
		}
		var tex = GD.Load<Texture2D>(path) ?? GetPortraitTexture(characterId);
		if (tex != null) PortraitCache[path] = tex;
		return tex;
	}

	public static SpriteFrames GetSpriteFrames(int characterId)
	{
		var spec = GetSpec(characterId);
		string path = !string.IsNullOrEmpty(spec.SpriteFramesPath) && ResourceLoader.Exists(spec.SpriteFramesPath)
			? spec.SpriteFramesPath
			: DefaultSpriteFramesPath;

		if (FramesCache.TryGetValue(path, out var cached) && cached != null)
		{
			return cached;
		}
		var frames = GD.Load<SpriteFrames>(path) ?? GD.Load<SpriteFrames>(DefaultSpriteFramesPath);
		if (frames != null) FramesCache[path] = frames;
		return frames;
	}

	/// <summary>
	/// Áp dụng SpriteFrames, tỉ lệ đồng nhất ~190px và hướng quay chuẩn sang PHẢI (khi Visual.Scale.X = +1) cho đơn vị trong trận.
	/// </summary>
	public static void ApplyToBattleSprite(AnimatedSprite2D sprite, int characterId, float mrs7BaseScale = 0.2f)
	{
		if (sprite == null) return;
		var spec = GetSpec(characterId);
		var frames = GetSpriteFrames(characterId);
		if (frames != null)
		{
			sprite.SpriteFrames = frames;
		}
		float s = mrs7BaseScale * spec.ScaleRatioVsMrs7;
		sprite.Scale = new Vector2(s, s);
		sprite.Position = spec.BattleOffset;
		// Mrs.7 gốc quay trái nên cần FlipH=true để nhìn sang phải; các sprite mới vẽ sẵn quay phải nên FlipH=false.
		sprite.FlipH = !spec.NativeFacesRight;
	}

	/// <summary>
	/// Áp dụng dáng đứng sân khấu cho Sảnh và Tab Nhân vật:
	/// - Nếu nhân vật có bộ Idle nhìn thẳng (StageIdleFramesPath hoặc StageIdleTexturePath), hiển thị dáng đứng Idle nhìn thẳng về trước + nhịp thở nhẹ nhàng.
	/// - Nếu chưa có bộ Idle riêng, dùng tạm bộ SpriteFrames mặc định.
	/// </summary>
	public static void ApplyToStageSprite(AnimatedSprite2D sprite, int characterId, Vector2 mrs7StageBaseScale)
	{
		if (sprite == null) return;
		StopStageBreathTween(sprite);

		var spec = GetSpec(characterId);

		// Ưu tiên 1: SpriteFrames Idle nhìn thẳng khóa pixel (chớp mắt + liếc bát mượt, kết hợp nhịp thở 60 FPS khóa bàn chân)
		if (!string.IsNullOrEmpty(spec.StageIdleFramesPath) && ResourceLoader.Exists(spec.StageIdleFramesPath))
		{
			var idleFrames = GD.Load<SpriteFrames>(spec.StageIdleFramesPath);
			if (idleFrames != null)
			{
				sprite.SpriteFrames = idleFrames;
				Vector2 baseScale = mrs7StageBaseScale * spec.StageIdleScaleRatioVsMrs7;
				sprite.Scale = baseScale;
				sprite.Offset = Vector2.Zero;
				sprite.FlipH = false;
				if (idleFrames.HasAnimation("idle")) sprite.Play("idle");
				StartStageBreathTween(sprite, baseScale, footLocalY: 232f);
				return;
			}
		}

		// Ưu tiên 2: Ảnh IdleFront 1024x1024 nhìn thẳng + hiệu ứng thở nhẹ nhàng sống động
		if (!string.IsNullOrEmpty(spec.StageIdleTexturePath) && ResourceLoader.Exists(spec.StageIdleTexturePath))
		{
			SpriteFrames idleFrames = GetOrCreateSingleIdleFrames(spec.StageIdleTexturePath);
			if (idleFrames != null)
			{
				sprite.SpriteFrames = idleFrames;
				Vector2 baseScale = mrs7StageBaseScale * spec.StageIdleScaleRatioVsMrs7;
				sprite.Scale = baseScale;
				sprite.Offset = Vector2.Zero;
				sprite.FlipH = false;
				sprite.Play("idle");
				StartStageBreathTween(sprite, baseScale, footLocalY: 464f);
				return;
			}
		}

		var frames = GetSpriteFrames(characterId);
		if (frames != null && sprite.SpriteFrames != frames)
		{
			sprite.SpriteFrames = frames;
		}
		sprite.Scale = mrs7StageBaseScale * spec.ScaleRatioVsMrs7;
		sprite.Offset = Vector2.Zero;
		// Trên sân khấu Lobby/Character, Bà Bảy để FlipH=false (nhìn sang trái). Sprite mới quay phải thì FlipH=true để nhìn cùng chiều.
		sprite.FlipH = spec.NativeFacesRight;
		if (sprite.SpriteFrames != null && sprite.SpriteFrames.HasAnimation("idle"))
		{
			sprite.Play("idle");
		}
		else if (sprite.SpriteFrames != null && sprite.SpriteFrames.HasAnimation("walk"))
		{
			sprite.Play("walk");
		}
	}

	private static SpriteFrames GetOrCreateSingleIdleFrames(string texPath)
	{
		if (StageIdleFramesCache.TryGetValue(texPath, out var cached) && cached != null)
		{
			return cached;
		}
		var tex = GD.Load<Texture2D>(texPath);
		if (tex == null) return null;

		var sf = new SpriteFrames();
		sf.AddAnimation("idle");
		sf.SetAnimationLoopMode("idle", SpriteFrames.LoopMode.Linear);
		sf.SetAnimationSpeed("idle", 1.0);
		sf.AddFrame("idle", tex);
		StageIdleFramesCache[texPath] = sf;
		return sf;
	}

	private static void StopStageBreathTween(AnimatedSprite2D sprite)
	{
		ulong id = sprite.GetInstanceId();
		if (StageBreathTweens.TryGetValue(id, out var existing))
		{
			if (existing != null && existing.IsValid()) existing.Kill();
			StageBreathTweens.Remove(id);
		}
		sprite.Offset = Vector2.Zero;
	}

	private static void StartStageBreathTween(AnimatedSprite2D sprite, Vector2 baseScale, float footLocalY = 232f)
	{
		const float breathScaleY = 1.015f;
		const float breathScaleX = 0.994f;
		// Bù Offset.Y chính xác để đôi dép & đầu gậy đứng dính chặt xuống mặt sàn 0px không bị nhấp nhô khi thở
		float footCompOffsetY = -footLocalY * (1f - 1f / breathScaleY);

		var tw = sprite.CreateTween().SetLoops();
		tw.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		tw.TweenProperty(sprite, "scale", new Vector2(baseScale.X * breathScaleX, baseScale.Y * breathScaleY), 1.55f);
		tw.Parallel().TweenProperty(sprite, "offset:y", footCompOffsetY, 1.55f);
		tw.TweenProperty(sprite, "scale", baseScale, 1.55f);
		tw.Parallel().TweenProperty(sprite, "offset:y", 0f, 1.55f);
		StageBreathTweens[sprite.GetInstanceId()] = tw;
	}
}
