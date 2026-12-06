using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

namespace MarketMobile.Core;

public sealed class ApiResult<T>
{
	public bool Success { get; init; }
	public int StatusCode { get; init; }
	public string Message { get; init; } = string.Empty;
	public T Data { get; init; }
	public bool IsNetworkError { get; init; }
}

public sealed class AuthUserDto
{
	public string Id { get; set; }
	public string Username { get; set; }
	public string Status { get; set; }
	public string MatchmakingPenaltyUntil { get; set; }
}

public sealed class PlayerProfileDto
{
	public string Id { get; set; }
	public string PlayerCode { get; set; }
	public string DisplayName { get; set; }
	public int AvatarStyleIndex { get; set; }
	public int Level { get; set; }
	public int Exp { get; set; }
	public int ExpToNextLevel { get; set; }
	public long Coins { get; set; }
	public long Rau { get; set; }
	public int GachaTickets { get; set; }
	public int RankTier { get; set; }
	public int RankPoints { get; set; }
	public int HighestRankTier { get; set; }
	public int TotalMatches { get; set; }
	public int TotalWins { get; set; }
	public int SelectedCharacterId { get; set; }
	public string EquippedSkinId { get; set; }
}

public sealed class AuthResponseDataDto
{
	public string AccessToken { get; set; }
	public string RefreshToken { get; set; }
	public AuthUserDto User { get; set; }
	public PlayerProfileDto Player { get; set; }
}

public sealed class PlayerCharacterStateDto
{
	public int CharacterId { get; set; }
	public int DamageLevel { get; set; }
	public int HealthLevel { get; set; }
	public int DefenseLevel { get; set; }
	public string UnlockedAt { get; set; }
}

public sealed class PlayerInventoryItemDto
{
	public string ItemId { get; set; }
	public int Quantity { get; set; }
	public string LastReceivedAt { get; set; }
}

public sealed class MatchPreferencesDto
{
	public string PlayType { get; set; }
	public string TeamMode { get; set; }
	public string MapId { get; set; }
	public string BotDifficulty { get; set; }
	public Dictionary<string, JsonElement> CustomConfig { get; set; }
}

public sealed class SeasonRewardClaimDto
{
	public int SeasonId { get; set; }
	public int Tier { get; set; }
}

public sealed class FullProfileDataDto
{
	public AuthUserDto User { get; set; }
	public PlayerProfileDto Profile { get; set; }
	public List<PlayerCharacterStateDto> Characters { get; set; } = new();
	public List<string> UnlockedSkinIds { get; set; } = new();
	public List<PlayerInventoryItemDto> Inventory { get; set; } = new();
	public MatchPreferencesDto MatchPreferences { get; set; }
	public List<string> OneTimeClaims { get; set; } = new();
	public List<SeasonRewardClaimDto> SeasonRewardClaims { get; set; } = new();
}

public sealed class RenameResultDto
{
	public string DisplayName { get; set; }
	public int RemainingRenameCards { get; set; }
}

public sealed class SelectCharacterResultDto
{
	public int SelectedCharacterId { get; set; }
}

public sealed class BootstrapDataDto
{
	public string ServerTime { get; set; }
	public Dictionary<string, JsonElement> Config { get; set; }
}

/// <summary>
/// Autoload quản lý kết nối REST API với Market-backend (Node.js + Express + Neon PostgreSQL),
/// lưu phiên đăng nhập xuống user://auth_session.json và tự động xoay vòng Refresh Token khi gặp 401.
/// </summary>
public partial class ApiClient : Node
{
	public static ApiClient Instance { get; private set; }

	public const string DefaultBaseUrl = "http://127.0.0.1:3000";
	private const string SessionFilePath = "user://auth_session.json";

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private readonly HttpClient _http = new()
	{
		Timeout = TimeSpan.FromSeconds(10)
	};

	private readonly SemaphoreSlim _refreshLock = new(1, 1);

	public string BaseUrl { get; private set; } = DefaultBaseUrl;
	public string AccessToken { get; private set; } = string.Empty;
	public string RefreshToken { get; private set; } = string.Empty;
	public string CurrentUserId { get; private set; } = string.Empty;
	public string CurrentUsername { get; private set; } = string.Empty;
	public string LastUsername { get; private set; } = string.Empty;

	public bool HasSavedSession => !string.IsNullOrWhiteSpace(RefreshToken) || !string.IsNullOrWhiteSpace(AccessToken);

	private sealed class AuthSessionDto
	{
		public string BaseUrl { get; set; } = DefaultBaseUrl;
		public string AccessToken { get; set; } = string.Empty;
		public string RefreshToken { get; set; } = string.Empty;
		public string UserId { get; set; } = string.Empty;
		public string Username { get; set; } = string.Empty;
		public string LastUsername { get; set; } = string.Empty;
	}

	private sealed class ApiEnvelope<T>
	{
		public bool Success { get; set; }
		public string Message { get; set; }
		public T Data { get; set; }
		public List<FieldErrorDto> Error { get; set; }
		public List<FieldErrorDto> Errors { get; set; }
	}

	private sealed class FieldErrorDto
	{
		public string Field { get; set; }
		public string Message { get; set; }
	}

	public override void _EnterTree()
	{
		Instance = this;
		LoadSessionFromDisk();
	}

	public override void _ExitTree()
	{
		if (Instance == this)
		{
			Instance = null;
		}
		_http.Dispose();
		_refreshLock.Dispose();
	}

	public void SetBaseUrl(string url)
	{
		string cleaned = NormalizeBaseUrl(url);
		if (string.IsNullOrEmpty(cleaned)) return;
		BaseUrl = cleaned;
		SaveSessionToDisk();
	}

	public void ClearSession()
	{
		if (!string.IsNullOrWhiteSpace(CurrentUsername))
		{
			LastUsername = CurrentUsername;
		}
		AccessToken = string.Empty;
		RefreshToken = string.Empty;
		CurrentUserId = string.Empty;
		CurrentUsername = string.Empty;
		SaveSessionToDisk();
	}

	public Task<ApiResult<BootstrapDataDto>> GetBootstrapAsync()
	{
		return SendRawAsync<BootstrapDataDto>(HttpMethod.Get, "/api/system/bootstrap", null, withAuth: false);
	}

	public Task<ApiResult<BootstrapDataDto>> ProbeServerAsync(string candidateUrl)
	{
		string cleaned = NormalizeBaseUrl(candidateUrl);
		if (string.IsNullOrEmpty(cleaned))
		{
			return Task.FromResult(new ApiResult<BootstrapDataDto>
			{
				Success = false,
				StatusCode = 0,
				IsNetworkError = true,
				Message = "Địa chỉ máy chủ không hợp lệ!"
			});
		}
		return SendRawAsync<BootstrapDataDto>(HttpMethod.Get, "/api/system/bootstrap", null, withAuth: false, baseUrlOverride: cleaned);
	}

	public async Task<ApiResult<AuthResponseDataDto>> RegisterAsync(string username, string password, string displayName = null)
	{
		var payload = new Dictionary<string, object>
		{
			["username"] = username,
			["password"] = password
		};
		if (!string.IsNullOrWhiteSpace(displayName))
		{
			payload["displayName"] = displayName.Trim();
		}

		var res = await SendRawAsync<AuthResponseDataDto>(HttpMethod.Post, "/api/auth/register", payload, withAuth: false);
		if (res.Success && res.Data != null)
		{
			ApplyAuthTokens(res.Data);
		}
		return res;
	}

	public async Task<ApiResult<AuthResponseDataDto>> LoginAsync(string username, string password)
	{
		var payload = new { username, password };
		var res = await SendRawAsync<AuthResponseDataDto>(HttpMethod.Post, "/api/auth/login", payload, withAuth: false);
		if (res.Success && res.Data != null)
		{
			ApplyAuthTokens(res.Data);
		}
		return res;
	}

	public async Task LogoutAsync()
	{
		string rt = RefreshToken;
		ClearSession();
		if (string.IsNullOrWhiteSpace(rt)) return;

		try
		{
			await SendRawAsync<object>(HttpMethod.Post, "/api/auth/logout", new { refreshToken = rt }, withAuth: false);
		}
		catch
		{
			// Luôn dọn phiên local kể cả khi mất mạng lúc đăng xuất
		}
	}

	public Task<ApiResult<FullProfileDataDto>> GetFullProfileAsync()
	{
		return SendAuthorizedAsync<FullProfileDataDto>(HttpMethod.Get, "/api/player/profile", null);
	}

	public Task<ApiResult<RenameResultDto>> RenamePlayerAsync(string displayName)
	{
		return SendAuthorizedAsync<RenameResultDto>(HttpMethod.Patch, "/api/player/name", new { displayName });
	}

	public Task<ApiResult<SelectCharacterResultDto>> SelectCharacterAsync(int characterId)
	{
		return SendAuthorizedAsync<SelectCharacterResultDto>(HttpMethod.Patch, "/api/player/selected-character", new { characterId });
	}

	public Task<ApiResult<MatchPreferencesDto>> UpdateMatchPreferencesAsync(
		PlayMatchType playType,
		TeamMode teamMode,
		string mapId,
		BotDifficulty botDifficulty,
		Dictionary<string, object> customConfig = null)
	{
		var body = new
		{
			playType = playType.ToString(),
			teamMode = teamMode == TeamMode.Duo2v2 ? "2v2" : "1v1",
			mapId = string.IsNullOrEmpty(mapId) ? "map_cho_dau_moi" : mapId,
			botDifficulty = botDifficulty.ToString(),
			customConfig = customConfig ?? new Dictionary<string, object>()
		};
		return SendAuthorizedAsync<MatchPreferencesDto>(HttpMethod.Put, "/api/player/match-preferences", body);
	}

	public async Task<bool> TryRefreshTokenAsync()
	{
		if (string.IsNullOrWhiteSpace(RefreshToken)) return false;

		await _refreshLock.WaitAsync();
		try
		{
			if (string.IsNullOrWhiteSpace(RefreshToken)) return false;

			var res = await SendRawAsync<AuthResponseDataDto>(
				HttpMethod.Post,
				"/api/auth/refresh",
				new { refreshToken = RefreshToken },
				withAuth: false);

			if (res.Success && res.Data != null && !string.IsNullOrWhiteSpace(res.Data.AccessToken))
			{
				ApplyAuthTokens(res.Data);
				return true;
			}

			if (res.StatusCode == 401 || res.StatusCode == 403)
			{
				ClearSession();
			}
			return false;
		}
		finally
		{
			_refreshLock.Release();
		}
	}

	private async Task<ApiResult<T>> SendAuthorizedAsync<T>(HttpMethod method, string path, object body)
	{
		if (string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(RefreshToken))
		{
			bool refreshed = await TryRefreshTokenAsync();
			if (!refreshed)
			{
				return new ApiResult<T>
				{
					Success = false,
					StatusCode = 401,
					Message = "Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại!"
				};
			}
		}

		var res = await SendRawAsync<T>(method, path, body, withAuth: true);
		if (res.StatusCode == 401 && !string.IsNullOrWhiteSpace(RefreshToken))
		{
			bool refreshed = await TryRefreshTokenAsync();
			if (refreshed)
			{
				res = await SendRawAsync<T>(method, path, body, withAuth: true);
			}
		}
		return res;
	}

	private async Task<ApiResult<T>> SendRawAsync<T>(HttpMethod method, string path, object body, bool withAuth, string baseUrlOverride = null)
	{
		string effectiveBase = string.IsNullOrWhiteSpace(baseUrlOverride) ? BaseUrl : baseUrlOverride;
		string url = effectiveBase.TrimEnd('/') + path;
		using var request = new HttpRequestMessage(method, url);
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		request.Headers.UserAgent.ParseAdd($"MarketMobile-Godot/{OS.GetName()}");

		if (withAuth && !string.IsNullOrWhiteSpace(AccessToken))
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
		}

		if (body != null)
		{
			string json = JsonSerializer.Serialize(body, JsonOptions);
			request.Content = new StringContent(json, Encoding.UTF8, "application/json");
		}

		try
		{
			using HttpResponseMessage response = await _http.SendAsync(request);
			int statusCode = (int)response.StatusCode;
			string rawText = await response.Content.ReadAsStringAsync();

			ApiEnvelope<T> envelope = null;
			if (!string.IsNullOrWhiteSpace(rawText))
			{
				try
				{
					envelope = JsonSerializer.Deserialize<ApiEnvelope<T>>(rawText, JsonOptions);
				}
				catch (Exception parseEx)
				{
					GD.PushWarning($"[ApiClient] Không parse được JSON từ {path} (HTTP {statusCode}): {parseEx.Message}");
				}
			}

			if (response.IsSuccessStatusCode && envelope != null && envelope.Success)
			{
				return new ApiResult<T>
				{
					Success = true,
					StatusCode = statusCode,
					Message = envelope.Message ?? string.Empty,
					Data = envelope.Data
				};
			}

			string errMsg = ExtractErrorMessage(envelope, statusCode);
			return new ApiResult<T>
			{
				Success = false,
				StatusCode = statusCode,
				Message = errMsg
			};
		}
		catch (TaskCanceledException)
		{
			return new ApiResult<T>
			{
				Success = false,
				StatusCode = 0,
				IsNetworkError = true,
				Message = $"Hết thời gian kết nối tới máy chủ ({effectiveBase})."
			};
		}
		catch (HttpRequestException ex)
		{
			GD.PushWarning($"[ApiClient] Lỗi mạng tới {url}: {ex.Message}");
			return new ApiResult<T>
			{
				Success = false,
				StatusCode = 0,
				IsNetworkError = true,
				Message = $"Không kết nối được tới máy chủ ({effectiveBase}). Kiểm tra BE đang chạy hoặc đổi IP Wi-Fi."
			};
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[ApiClient] Lỗi không mong muốn khi gọi {url}: {ex.Message}");
			return new ApiResult<T>
			{
				Success = false,
				StatusCode = 0,
				IsNetworkError = true,
				Message = "Lỗi kết nối máy chủ, vui lòng thử lại!"
			};
		}
	}

	private static string ExtractErrorMessage<T>(ApiEnvelope<T> envelope, int statusCode)
	{
		if (envelope != null)
		{
			var fieldErrors = envelope.Errors ?? envelope.Error;
			if (fieldErrors != null && fieldErrors.Count > 0 && !string.IsNullOrWhiteSpace(fieldErrors[0].Message))
			{
				return fieldErrors[0].Message;
			}
			if (!string.IsNullOrWhiteSpace(envelope.Message))
			{
				return envelope.Message;
			}
		}

		return statusCode switch
		{
			(int)HttpStatusCode.BadRequest => "Dữ liệu không hợp lệ!",
			(int)HttpStatusCode.Unauthorized => "Phiên đăng nhập không hợp lệ hoặc đã hết hạn!",
			(int)HttpStatusCode.Forbidden => "Tài khoản không có quyền thực hiện thao tác này!",
			(int)HttpStatusCode.Conflict => "Dữ liệu đã tồn tại!",
			_ => $"Lỗi máy chủ (HTTP {statusCode})."
		};
	}

	private void ApplyAuthTokens(AuthResponseDataDto data)
	{
		if (!string.IsNullOrWhiteSpace(data.AccessToken)) AccessToken = data.AccessToken;
		if (!string.IsNullOrWhiteSpace(data.RefreshToken)) RefreshToken = data.RefreshToken;
		if (data.User != null)
		{
			if (!string.IsNullOrWhiteSpace(data.User.Id)) CurrentUserId = data.User.Id;
			if (!string.IsNullOrWhiteSpace(data.User.Username))
			{
				CurrentUsername = data.User.Username;
				LastUsername = data.User.Username;
			}
		}
		SaveSessionToDisk();
	}

	private static string NormalizeBaseUrl(string url)
	{
		string trimmed = (url ?? string.Empty).Trim().TrimEnd('/');
		if (string.IsNullOrEmpty(trimmed)) return string.Empty;
		if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
			&& !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			trimmed = "http://" + trimmed;
		}
		return trimmed;
	}

	private void LoadSessionFromDisk()
	{
		if (!FileAccess.FileExists(SessionFilePath)) return;
		try
		{
			using var file = FileAccess.Open(SessionFilePath, FileAccess.ModeFlags.Read);
			string json = file?.GetAsText();
			if (string.IsNullOrWhiteSpace(json)) return;

			var dto = JsonSerializer.Deserialize<AuthSessionDto>(json, JsonOptions);
			if (dto == null) return;

			string normalized = NormalizeBaseUrl(dto.BaseUrl);
			BaseUrl = string.IsNullOrEmpty(normalized) ? DefaultBaseUrl : normalized;
			AccessToken = dto.AccessToken ?? string.Empty;
			RefreshToken = dto.RefreshToken ?? string.Empty;
			CurrentUserId = dto.UserId ?? string.Empty;
			CurrentUsername = dto.Username ?? string.Empty;
			LastUsername = !string.IsNullOrWhiteSpace(dto.LastUsername) ? dto.LastUsername : CurrentUsername;
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[ApiClient] Không đọc được auth_session.json: {ex.Message}");
		}
	}

	private void SaveSessionToDisk()
	{
		try
		{
			var dto = new AuthSessionDto
			{
				BaseUrl = BaseUrl,
				AccessToken = AccessToken,
				RefreshToken = RefreshToken,
				UserId = CurrentUserId,
				Username = CurrentUsername,
				LastUsername = !string.IsNullOrWhiteSpace(LastUsername) ? LastUsername : CurrentUsername
			};
			string json = JsonSerializer.Serialize(dto, JsonOptions);
			using var file = FileAccess.Open(SessionFilePath, FileAccess.ModeFlags.Write);
			file?.StoreString(json);
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[ApiClient] Không lưu được auth_session.json: {ex.Message}");
		}
	}
}
