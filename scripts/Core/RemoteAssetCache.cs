using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Tải và cache hình ảnh vật phẩm động từ Cloudinary (cấu hình trong app_config.item_icons).
/// Luôn có fallback an toàn về ảnh gốc res:// nếu chưa tải xong hoặc mất mạng.
/// </summary>
public static class RemoteAssetCache
{
	public const string RemotePrefix = "remote://";
	private const string CacheDirUser = "user://cache/item_icons";

	private static readonly System.Net.Http.HttpClient Http = new()
	{
		Timeout = TimeSpan.FromSeconds(15)
	};

	private static readonly ConcurrentDictionary<string, string> FallbackPaths = new(StringComparer.Ordinal);
	private static readonly ConcurrentDictionary<string, string> ActiveCacheFiles = new(StringComparer.Ordinal);
	private static readonly ConcurrentDictionary<string, Texture2D> LoadedTextures = new(StringComparer.Ordinal);
	private static readonly ConcurrentDictionary<string, bool> InFlightDownloads = new(StringComparer.Ordinal);

	public static event Action<string> ItemIconReady;

	public static void RegisterFallback(string itemId, string fallbackResPath)
	{
		if (string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(fallbackResPath)) return;
		if (fallbackResPath.StartsWith(RemotePrefix, StringComparison.Ordinal)) return;
		FallbackPaths.TryAdd(itemId, fallbackResPath);
	}

	public static string GetFallbackPath(string itemId)
	{
		return FallbackPaths.TryGetValue(itemId, out var path) ? path : string.Empty;
	}

	/// <summary>
	/// Đồng bộ map item_icons từ /api/system/bootstrap. Trả về tập itemId có cấu hình ảnh từ web.
	/// </summary>
	public static HashSet<string> SyncFromBootstrap(Dictionary<string, JsonElement> config)
	{
		var configuredIds = new HashSet<string>(StringComparer.Ordinal);
		if (config == null || !config.TryGetValue("item_icons", out var iconsEl) || iconsEl.ValueKind != JsonValueKind.Object)
		{
			return configuredIds;
		}

		string cacheDirAbs = ProjectSettings.GlobalizePath(CacheDirUser);
		try { Directory.CreateDirectory(cacheDirAbs); } catch { }

		foreach (var prop in iconsEl.EnumerateObject())
		{
			string itemId = prop.Name?.Trim();
			if (string.IsNullOrEmpty(itemId) || prop.Value.ValueKind != JsonValueKind.Object) continue;

			string url = prop.Value.TryGetProperty("url", out var urlEl) && urlEl.ValueKind == JsonValueKind.String
				? urlEl.GetString()?.Trim()
				: null;
			if (string.IsNullOrEmpty(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;

			int version = 1;
			if (prop.Value.TryGetProperty("v", out var vEl) && vEl.ValueKind == JsonValueKind.Number && vEl.TryGetInt32(out int vParsed))
			{
				version = Math.Max(1, vParsed);
			}

			configuredIds.Add(itemId);
			string ext = GuessExtension(url);
			string safeId = SanitizeFileName(itemId);
			string absFile = Path.Combine(cacheDirAbs, $"{safeId}_v{version}{ext}");

			if (File.Exists(absFile))
			{
				ActiveCacheFiles[itemId] = absFile;
				TryLoadTextureFromFile(itemId, absFile);
			}
			else
			{
				StartBackgroundDownload(itemId, url, absFile);
			}
		}

		return configuredIds;
	}

	/// <summary>
	/// Nạp Texture2D hỗ trợ cả remote://itemId, user://..., và res://... chuẩn Godot.
	/// </summary>
	public static Texture2D LoadTexture(string path)
	{
		if (string.IsNullOrWhiteSpace(path)) return null;

		if (path.StartsWith(RemotePrefix, StringComparison.Ordinal))
		{
			string itemId = path.Substring(RemotePrefix.Length);
			if (LoadedTextures.TryGetValue(itemId, out var memTex) && memTex != null)
				return memTex;

			if (ActiveCacheFiles.TryGetValue(itemId, out var absFile) && File.Exists(absFile))
			{
				var diskTex = TryLoadTextureFromFile(itemId, absFile);
				if (diskTex != null) return diskTex;
			}

			string fallback = GetFallbackPath(itemId);
			return !string.IsNullOrEmpty(fallback) ? ResourceLoader.Load<Texture2D>(fallback) : null;
		}

		if (path.StartsWith("user://", StringComparison.Ordinal))
		{
			string abs = ProjectSettings.GlobalizePath(path);
			var img = new Image();
			if (img.Load(abs) == Error.Ok)
				return ImageTexture.CreateFromImage(img);
			return null;
		}

		return ResourceLoader.Load<Texture2D>(path);
	}

	private static Texture2D TryLoadTextureFromFile(string itemId, string absFile)
	{
		try
		{
			var img = new Image();
			if (img.Load(absFile) != Error.Ok) return null;
			var tex = ImageTexture.CreateFromImage(img);
			if (tex != null) LoadedTextures[itemId] = tex;
			return tex;
		}
		catch
		{
			return null;
		}
	}

	private static void StartBackgroundDownload(string itemId, string url, string absFile)
	{
		if (!InFlightDownloads.TryAdd(absFile, true)) return;

		_ = Task.Run(async () =>
		{
			try
			{
				byte[] bytes = await Http.GetByteArrayAsync(url);
				if (bytes == null || bytes.Length < 32) return;

				string tmpFile = absFile + ".tmp";
				await File.WriteAllBytesAsync(tmpFile, bytes);
				File.Move(tmpFile, absFile, overwrite: true);
				ActiveCacheFiles[itemId] = absFile;

				Callable.From(() =>
				{
					TryLoadTextureFromFile(itemId, absFile);
					ItemIconReady?.Invoke(itemId);
				}).CallDeferred();
			}
			catch (Exception ex)
			{
				GD.PrintErr($"[RemoteAssetCache] Tải ảnh {itemId} thất bại: {ex.Message}");
			}
			finally
			{
				InFlightDownloads.TryRemove(absFile, out _);
			}
		});
	}

	private static string GuessExtension(string url)
	{
		string clean = url.Split('?')[0].ToLowerInvariant();
		if (clean.EndsWith(".webp")) return ".webp";
		if (clean.EndsWith(".jpg") || clean.EndsWith(".jpeg")) return ".jpg";
		return ".png";
	}

	private static string SanitizeFileName(string input)
	{
		char[] chars = input.ToCharArray();
		for (int i = 0; i < chars.Length; i++)
		{
			char c = chars[i];
			if (!char.IsLetterOrDigit(c) && c != '_' && c != '-') chars[i] = '_';
		}
		return new string(chars);
	}
}
