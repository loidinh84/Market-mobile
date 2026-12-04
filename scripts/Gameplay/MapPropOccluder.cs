using System.Collections.Generic;
using Godot;

namespace MarketMobile.Gameplay;

/// <summary>
/// Tự động làm mờ (bán trong suốt, không biến mất) vật thể/nhà/cây/đá trên bản đồ
/// khi có nhân vật đi qua phía sau hoặc chồng lên hình ảnh vật thể, rồi hiện rõ lại mượt mà khi nhân vật đi qua hết.
/// </summary>
public partial class MapPropOccluder : StaticBody2D
{
	private static readonly List<Node2D> ActiveCharacters = new();
	private static readonly Dictionary<Rid, Rect2> TextureContentRectCache = new();

	[ExportGroup("Occlusion Fade")]
	[Export] public bool EnableOcclusionFade { get; set; } = false;
	[Export(PropertyHint.Range, "0.15,0.9,0.05")] public float OccludedAlpha { get; set; } = 0.40f;
	[Export(PropertyHint.Range, "1.0,25.0,0.5")] public float FadeSpeed { get; set; } = 10.0f;
	[Export] public Vector2 DetectionPadding { get; set; } = new Vector2(20f, 18f);
	[Export] public Rect2 ContentPixelRect { get; set; } = new Rect2(0, 0, 0, 0);

	private Sprite2D _sprite;
	private float _baseAlpha = 1.0f;
	private float _currentAlpha = 1.0f;
	private Rect2 _resolvedPixelRect;
	private Vector2 _textureSize;
	private bool _hasSpriteBounds;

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
		if (!EnableOcclusionFade)
		{
			SetProcess(false);
			return;
		}

		_sprite = GetNodeOrNull<Sprite2D>("Sprite2D")
			?? GetNodeOrNull<Sprite2D>("Visual/Sprite2D")
			?? FindSpriteRecursive(this);

		if (_sprite == null || _sprite.Texture == null)
		{
			SetProcess(false);
			return;
		}

		_baseAlpha = _sprite.Modulate.A > 0.01f ? _sprite.Modulate.A : 1.0f;
		_currentAlpha = _baseAlpha;
		ResolvePixelRect();
	}

	public override void _Process(double delta)
	{
		if (_sprite == null || !_hasSpriteBounds) return;

		float dt = (float)delta;
		if (dt <= 0f) return;

		bool occluded = IsAnyCharacterOverlapping();
		float targetAlpha = occluded ? Mathf.Clamp(OccludedAlpha, 0.12f, _baseAlpha) : _baseAlpha;

		if (!Mathf.IsEqualApprox(_currentAlpha, targetAlpha))
		{
			_currentAlpha = Mathf.MoveToward(_currentAlpha, targetAlpha, FadeSpeed * dt);
			Color mod = _sprite.Modulate;
			_sprite.Modulate = new Color(mod.R, mod.G, mod.B, _currentAlpha);
		}
	}

	private bool IsAnyCharacterOverlapping()
	{
		if (ActiveCharacters.Count == 0) return false;

		Rect2 propRect = GetWorldVisualRect();
		if (propRect.Size.X <= 0f || propRect.Size.Y <= 0f) return false;

		propRect = propRect.GrowIndividual(DetectionPadding.X, DetectionPadding.Y, DetectionPadding.X, DetectionPadding.Y);

		for (int i = ActiveCharacters.Count - 1; i >= 0; i--)
		{
			Node2D character = ActiveCharacters[i];
			if (character == null || !IsInstanceValid(character) || !character.IsInsideTree())
			{
				ActiveCharacters.RemoveAt(i);
				continue;
			}

			if (!character.Visible) continue;
			if (character is BattleUnit battleUnit && battleUnit.IsDead) continue;

			// Khung thân nhân vật (~64x180 quanh tâm nhân vật Mrs7 / BattleUnit)
			Vector2 cPos = character.GlobalPosition;
			Rect2 charRect = new Rect2(cPos.X - 32f, cPos.Y - 92f, 64f, 184f);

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
