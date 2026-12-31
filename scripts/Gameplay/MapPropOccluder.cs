using System.Collections.Generic;
using Godot;

namespace MarketMobile.Gameplay;

/// <summary>
/// Quản lý chiều sâu 2.5D thống nhất theo toạ độ chân mặt đất (Y) cho toàn bộ vật thể bản đồ
/// (tảng đá, bụi tre, sạp hàng, nhà chợ, cổng chợ) và tự động làm mờ bán trong suốt
/// khi có nhân vật hoặc Đoàn VIP đi khuất phía SAU vật thể, giúp nhân vật KHÔNG BAO GIỜ bị đè khuất.
/// </summary>
public partial class MapPropOccluder : StaticBody2D
{
	private static readonly List<Node2D> ActiveCharacters = new();
	private static readonly Dictionary<Rid, Rect2> TextureContentRectCache = new();

	/// <summary>
	/// Quy đổi toạ độ chân chạm đất (World Y ∈ [-2600..+2600]) sang ZIndex tuyệt đối [20..2620]
	/// (độ phân giải 2px/tầng, luôn nằm trên mặt đất/cầu Z=0..10 và dưới đạn/VFX/UI đầu nhân vật Z=2780..3020).
	/// </summary>
	public static int ComputeDepthZ(float groundFootY)
	{
		return 20 + Mathf.Clamp(Mathf.RoundToInt((groundFootY + 2600f) * 0.5f), 0, 2600);
	}

	[ExportGroup("Occlusion Fade")]
	[Export] public bool EnableOcclusionFade { get; set; } = true;
	[Export(PropertyHint.Range, "0.15,0.9,0.05")] public float OccludedAlpha { get; set; } = 0.44f;
	[Export(PropertyHint.Range, "1.0,25.0,0.5")] public float FadeSpeed { get; set; } = 10.0f;
	[Export] public Vector2 DetectionPadding { get; set; } = new Vector2(6f, 6f);
	[Export] public Rect2 ContentPixelRect { get; set; } = new Rect2(0, 0, 0, 0);

	private Sprite2D _sprite;
	private float _baseAlpha = 1.0f;
	private float _currentAlpha = 1.0f;
	private Rect2 _resolvedPixelRect;
	private Rect2 _cachedWorldVisualRect;
	private Vector2 _cachedPropGlobalPos;
	private Vector2 _textureSize;
	private bool _hasSpriteBounds;
	private float _occlusionCheckTimer;
	private bool _cachedOccluded;
	private const float OcclusionCheckInterval = 0.08f;

	public static void RegisterCharacter(Node2D character)
	{
		if (character == null || !IsInstanceValid(character)) return;
		if (!ActiveCharacters.Contains(character))
		{
			ActiveCharacters.Add(character);
		}
	}

	public static void UnregisterCharacter(Node2D character)
	{
		if (character == null) return;
		ActiveCharacters.Remove(character);
	}

	public override void _Ready()
	{
		_sprite = GetNodeOrNull<Sprite2D>("Sprite2D")
			?? GetNodeOrNull<Sprite2D>("Visual/Sprite2D")
			?? FindSpriteRecursive(this);

		// Ghi đè toàn bộ z_index = 20 cũ trong các prefab đá/tre/nhà chợ sang chiều sâu 2.5D chính xác theo chân mặt đất!
		ZAsRelative = false;
		ZIndex = ComputeDepthZ(GlobalPosition.Y);
		ResetChildSpritesToRelativeZero(this);

		if (!EnableOcclusionFade || _sprite == null || _sprite.Texture == null)
		{
			SetProcess(false);
			return;
		}

		_baseAlpha = _sprite.Modulate.A > 0.01f ? _sprite.Modulate.A : 1.0f;
		_currentAlpha = _baseAlpha;
		// Rải pha quét giữa các vật thể để tránh toàn bộ 50+ prop quét trùng cùng 1 frame trên Android
		_occlusionCheckTimer = (GetInstanceId() % 5) * 0.016f;
		ResolvePixelRect();
		RefreshCachedWorldVisualRect();
	}

	private static void ResetChildSpritesToRelativeZero(Node root)
	{
		int count = root.GetChildCount();
		for (int i = 0; i < count; i++)
		{
			Node child = root.GetChild(i);
			if (child is Sprite2D s)
			{
				s.ZAsRelative = true;
				s.ZIndex = 0;
			}
			if (child.GetChildCount() > 0 && child is not Control)
			{
				ResetChildSpritesToRelativeZero(child);
			}
		}
	}

	public override void _Process(double delta)
	{
		if (_sprite == null || !_hasSpriteBounds) return;

		float dt = (float)delta;
		if (dt <= 0f) return;

		// Nếu vật thể bị di chuyển vị trí sau _Ready (ví dụ nhà chợ spawn bằng code), cập nhật lại ZIndex & vùng nhìn
		if (GlobalPosition.DistanceSquaredTo(_cachedPropGlobalPos) > 1f)
		{
			ZIndex = ComputeDepthZ(GlobalPosition.Y);
			RefreshCachedWorldVisualRect();
			_occlusionCheckTimer = 0f;
		}

		_occlusionCheckTimer -= dt;
		if (_occlusionCheckTimer <= 0f)
		{
			_occlusionCheckTimer = OcclusionCheckInterval;
			_cachedOccluded = IsAnyCharacterOverlapping();
		}
		float targetAlpha = _cachedOccluded ? Mathf.Clamp(OccludedAlpha, 0.15f, _baseAlpha) : _baseAlpha;

		if (!Mathf.IsEqualApprox(_currentAlpha, targetAlpha))
		{
			_currentAlpha = Mathf.MoveToward(_currentAlpha, targetAlpha, FadeSpeed * dt);
			Color mod = _sprite.Modulate;
			_sprite.Modulate = new Color(mod.R, mod.G, mod.B, _currentAlpha);
		}
	}

	private void RefreshCachedWorldVisualRect()
	{
		_cachedPropGlobalPos = GlobalPosition;
		if (!_hasSpriteBounds) return;
		_cachedWorldVisualRect = GetWorldVisualRect()
			.GrowIndividual(DetectionPadding.X, DetectionPadding.Y, DetectionPadding.X, DetectionPadding.Y);
	}

	private bool IsAnyCharacterOverlapping()
	{
		if (ActiveCharacters.Count == 0) return false;

		Rect2 propRect = _cachedWorldVisualRect;
		if (propRect.Size.X <= 0f || propRect.Size.Y <= 0f) return false;
		float propBaseY = GlobalPosition.Y;

		for (int i = ActiveCharacters.Count - 1; i >= 0; i--)
		{
			Node2D character = ActiveCharacters[i];
			if (character == null || !IsInstanceValid(character) || !character.IsInsideTree())
			{
				ActiveCharacters.RemoveAt(i);
				continue;
			}

			if (!character.Visible) continue;

			float charFootY;
			Rect2 charRect;
			if (character is BattleUnit battleUnit)
			{
				if (battleUnit.IsDead) continue;
				Vector2 cPos = battleUnit.GlobalPosition;
				charFootY = battleUnit.FootGlobalPosition.Y + battleUnit.CrowdSepOffsetY;
				charRect = new Rect2(cPos.X - 30f, charFootY - 176f, 60f, 176f);
			}
			else
			{
				// Đoàn VIP / NPC khác có gốc tọa độ đặt ngay tại bàn chân
				Vector2 cPos = character.GlobalPosition;
				charFootY = cPos.Y;
				charRect = new Rect2(cPos.X - 42f, charFootY - 210f, 84f, 210f);
			}

			// CHỈ làm mờ vật thể khi nhân vật đang thực sự đi KHUẤT PHÍA SAU vật thể (chân nhân vật cao hơn chân vật thể);
			// còn khi nhân vật đứng phía TRƯỚC vật thể, nhân vật đã vẽ đè tự nhiên lên trước nhờ ComputeDepthZ!
			if (charFootY >= propBaseY - 4f) continue;

			if (propRect.Intersects(charRect))
			{
				return true;
			}
		}

		return false;
	}

	private void ResolvePixelRect()
	{
		Texture2D tex = _sprite.Texture;
		if (tex == null)
		{
			_hasSpriteBounds = false;
			return;
		}

		_textureSize = tex.GetSize();
		if (_textureSize.X <= 0f || _textureSize.Y <= 0f)
		{
			_hasSpriteBounds = false;
			return;
		}

		if (ContentPixelRect.Size.X > 1f && ContentPixelRect.Size.Y > 1f)
		{
			_resolvedPixelRect = ContentPixelRect;
			_hasSpriteBounds = true;
			return;
		}

		Rid rid = tex.GetRid();
		if (TextureContentRectCache.TryGetValue(rid, out Rect2 cached))
		{
			_resolvedPixelRect = cached;
			_hasSpriteBounds = true;
			return;
		}

		Rect2 fallback = new Rect2(Vector2.Zero, _textureSize);
		Image img = tex.GetImage();
		if (img != null && !img.IsCompressed())
		{
			Rect2I used = img.GetUsedRect();
			if (used.Size.X > 0 && used.Size.Y > 0)
			{
				fallback = new Rect2(used.Position.X, used.Position.Y, used.Size.X, used.Size.Y);
			}
		}

		TextureContentRectCache[rid] = fallback;
		_resolvedPixelRect = fallback;
		_hasSpriteBounds = true;
	}

	private Rect2 GetWorldVisualRect()
	{
		Vector2 originOffset = _sprite.Centered ? -(_textureSize * 0.5f) : Vector2.Zero;
		originOffset += _sprite.Offset;

		float x0 = _resolvedPixelRect.Position.X;
		float x1 = _resolvedPixelRect.End.X;
		float y0 = _resolvedPixelRect.Position.Y;
		float y1 = _resolvedPixelRect.End.Y;

		if (_sprite.FlipH)
		{
			float nx0 = _textureSize.X - x1;
			float nx1 = _textureSize.X - x0;
			x0 = nx0;
			x1 = nx1;
		}

		if (_sprite.FlipV)
		{
			float ny0 = _textureSize.Y - y1;
			float ny1 = _textureSize.Y - y0;
			y0 = ny0;
			y1 = ny1;
		}

		Vector2 l0 = new Vector2(x0, y0) + originOffset;
		Vector2 l1 = new Vector2(x1, y0) + originOffset;
		Vector2 l2 = new Vector2(x1, y1) + originOffset;
		Vector2 l3 = new Vector2(x0, y1) + originOffset;

		Transform2D xf = _sprite.GlobalTransform;
		Vector2 w0 = xf * l0;
		Vector2 w1 = xf * l1;
		Vector2 w2 = xf * l2;
		Vector2 w3 = xf * l3;

		float minX = Mathf.Min(Mathf.Min(w0.X, w1.X), Mathf.Min(w2.X, w3.X));
		float maxX = Mathf.Max(Mathf.Max(w0.X, w1.X), Mathf.Max(w2.X, w3.X));
		float minY = Mathf.Min(Mathf.Min(w0.Y, w1.Y), Mathf.Min(w2.Y, w3.Y));
		float maxY = Mathf.Max(Mathf.Max(w0.Y, w1.Y), Mathf.Max(w2.Y, w3.Y));

		return new Rect2(minX, minY, maxX - minX, maxY - minY);
	}

	private static Sprite2D FindSpriteRecursive(Node root)
	{
		int count = root.GetChildCount();
		for (int i = 0; i < count; i++)
		{
			Node child = root.GetChild(i);
			if (child is Sprite2D s) return s;
			Sprite2D nested = FindSpriteRecursive(child);
			if (nested != null) return nested;
		}
		return null;
	}
}
