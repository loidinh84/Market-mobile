using System;
using Godot;
using MarketMobile.Core;

namespace MarketMobile.Gameplay;

/// <summary>
/// Bộ quản lý tài nguyên trong trận đấu:
/// - Củ cải Đỏ hồi 1 củ mỗi 3s (chịu ảnh hưởng bởi Nâng cấp Vườn, Vật phẩm Tăng tốc CCĐ, Cờ Giữa & Giờ Chợ Tan)
/// - Củ cải Trắng hồi 1 củ mỗi 5s (chịu ảnh hưởng bởi Nâng cấp Vườn, Vật phẩm Tăng tốc CCT, Cờ Giữa & Giờ Chợ Tan)
/// - Vàng trong trận kiếm bằng cách hạ địch (khởi đầu = 0), dùng để Nâng cấp
/// - Hồi chiêu triển khai từng nhân vật chống spam (hỗ trợ Giảm Spawn & Tay Nghề)
/// </summary>
public partial class BattleRadishEconomy : Node
{
	[Signal]
	public delegate void RadishesChangedEventHandler(int redRadish, int whiteRadish, float redProgress, float whiteProgress);

	[Signal]
	public delegate void MatchGoldChangedEventHandler(int matchGold);

	[Signal]
	public delegate void DeployCooldownChangedEventHandler(int characterId, float remainingSeconds, float totalSeconds);

	public int RedRadish { get; private set; }
	public int WhiteRadish { get; private set; }
	public int MaxRedRadish { get; set; } = 15;
	public int MaxWhiteRadish { get; set; } = 10;
	public int MatchGold { get; private set; }
	public bool UnlimitedRedRadish { get; private set; }
	public bool UnlimitedWhiteRadish { get; private set; }
	public bool IsPaused { get; set; } = false;

	public float RedSpeedMultiplier { get; set; } = 1.0f;
	public float WhiteSpeedMultiplier { get; set; } = 1.0f;
	public float CooldownMultiplier { get; set; } = 1.0f;

	public float EffectiveRedInterval => GameCatalog.RedRadishIntervalSeconds / Mathf.Max(0.25f, RedSpeedMultiplier);
	public float EffectiveWhiteInterval => GameCatalog.WhiteRadishIntervalSeconds / Mathf.Max(0.25f, WhiteSpeedMultiplier);

	public float RedProgress => UnlimitedRedRadish || RedRadish >= MaxRedRadish
		? 1f
		: Mathf.Clamp(_redTimer / EffectiveRedInterval, 0f, 1f);

	public float WhiteProgress => UnlimitedWhiteRadish || WhiteRadish >= MaxWhiteRadish
		? 1f
		: Mathf.Clamp(_whiteTimer / EffectiveWhiteInterval, 0f, 1f);

	public float RedRemainingSeconds => UnlimitedRedRadish || RedRadish >= MaxRedRadish
		? 0f
		: Mathf.Max(0f, EffectiveRedInterval - _redTimer);

	public float WhiteRemainingSeconds => UnlimitedWhiteRadish || WhiteRadish >= MaxWhiteRadish
		? 0f
		: Mathf.Max(0f, EffectiveWhiteInterval - _whiteTimer);

	private float _redTimer = 0f;
	private float _whiteTimer = 0f;
	private readonly float[] _cooldowns = new float[8];
	private readonly float[] _maxCooldowns = new float[8];

	public override void _Ready()
	{
		ResetForNewMatch();
	}

	public void ResetForNewMatch()
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		bool isCustom = data != null && data.SelectedPlayType == PlayMatchType.Custom;

		UnlimitedRedRadish = isCustom && data.CustomUnlimitedRedRadish;
		UnlimitedWhiteRadish = isCustom && data.CustomUnlimitedWhiteRadish;

		MaxRedRadish = 15;
		MaxWhiteRadish = 10;
		RedSpeedMultiplier = 1.0f;
		WhiteSpeedMultiplier = 1.0f;
		CooldownMultiplier = 1.0f;
		IsPaused = false;

		// Khởi đầu trận chuẩn có sẵn 3 Củ cải Đỏ + 1 Củ cải Trắng để người chơi có thể gọi quân mở màn ngay
		RedRadish = UnlimitedRedRadish ? 99 : (isCustom ? Mathf.Max(0, data.CustomStartingRedRadish) : 3);
		WhiteRadish = UnlimitedWhiteRadish ? 99 : (isCustom ? Mathf.Max(0, data.CustomStartingWhiteRadish) : 1);
		MatchGold = 0; // Vàng trong trận luôn bắt đầu bằng 0 và tăng khi hạ địch

		_redTimer = 0f;
		_whiteTimer = 0f;
		Array.Clear(_cooldowns, 0, _cooldowns.Length);
		Array.Clear(_maxCooldowns, 0, _maxCooldowns.Length);

		EmitSignal(SignalName.RadishesChanged, RedRadish, WhiteRadish, RedProgress, WhiteProgress);
		EmitSignal(SignalName.MatchGoldChanged, MatchGold);
		for (int i = 0; i < _cooldowns.Length; i++)
		{
			EmitSignal(SignalName.DeployCooldownChanged, i, 0f, 0f);
		}
	}

	public override void _Process(double delta)
	{
		if (IsPaused) return;
		float dt = (float)delta;
		if (dt <= 0f) return;

		bool needNotifyRadish = false;
		if (!UnlimitedRedRadish)
		{
			if (RedRadish < MaxRedRadish)
			{
				float interval = EffectiveRedInterval;
				_redTimer += dt;
				while (_redTimer >= interval && RedRadish < MaxRedRadish)
				{
					_redTimer -= interval;
					RedRadish++;
				}
				if (RedRadish >= MaxRedRadish) _redTimer = 0f;
				needNotifyRadish = true;
			}
			else if (_redTimer > 0f)
			{
				_redTimer = 0f;
				needNotifyRadish = true;
			}
		}

		if (!UnlimitedWhiteRadish)
		{
			if (WhiteRadish < MaxWhiteRadish)
			{
				float interval = EffectiveWhiteInterval;
				_whiteTimer += dt;
				while (_whiteTimer >= interval && WhiteRadish < MaxWhiteRadish)
				{
					_whiteTimer -= interval;
					WhiteRadish++;
				}
				if (WhiteRadish >= MaxWhiteRadish) _whiteTimer = 0f;
				needNotifyRadish = true;
			}
			else if (_whiteTimer > 0f)
			{
				_whiteTimer = 0f;
				needNotifyRadish = true;
			}
		}

		if (needNotifyRadish)
		{
			EmitSignal(SignalName.RadishesChanged, RedRadish, WhiteRadish, RedProgress, WhiteProgress);
		}

		for (int i = 0; i < _cooldowns.Length; i++)
		{
			if (_cooldowns[i] > 0f)
			{
				_cooldowns[i] = Mathf.Max(0f, _cooldowns[i] - dt);
				EmitSignal(SignalName.DeployCooldownChanged, i, _cooldowns[i], _maxCooldowns[i]);
			}
		}
	}

	public float GetRemainingCooldown(int charId) =>
		charId >= 0 && charId < _cooldowns.Length ? _cooldowns[charId] : 0f;

	public float GetMaxCooldown(int charId) =>
		charId >= 0 && charId < _maxCooldowns.Length ? _maxCooldowns[charId] : 0f;

	public bool CanDeployCharacter(CharacterProfile profile)
	{
		if (profile == null || !profile.IsUnlocked || IsPaused) return false;
		if (GetRemainingCooldown(profile.Id) > 0f) return false;

		bool hasRed = UnlimitedRedRadish || RedRadish >= profile.RedRadishCost;
		bool hasWhite = UnlimitedWhiteRadish || WhiteRadish >= profile.WhiteRadishCost;
		return hasRed && hasWhite;
	}

	public bool TryDeployCharacter(CharacterProfile profile)
	{
		if (!CanDeployCharacter(profile)) return false;

		if (!UnlimitedRedRadish) RedRadish = Mathf.Max(0, RedRadish - profile.RedRadishCost);
		if (!UnlimitedWhiteRadish) WhiteRadish = Mathf.Max(0, WhiteRadish - profile.WhiteRadishCost);
		EmitSignal(SignalName.RadishesChanged, RedRadish, WhiteRadish, RedProgress, WhiteProgress);

		if (profile.Id >= 0 && profile.Id < _cooldowns.Length)
		{
			float cd = Mathf.Max(0.35f, profile.DeployCooldownSeconds * Mathf.Clamp(CooldownMultiplier, 0.25f, 1.5f));
			_cooldowns[profile.Id] = cd;
			_maxCooldowns[profile.Id] = cd;
			EmitSignal(SignalName.DeployCooldownChanged, profile.Id, cd, cd);
		}
		return true;
	}

	/// <summary>
	/// Cộng thêm Củ cải Đỏ/Trắng ngay lập tức từ vật phẩm chiến thuật (VD: Túi Hạt Giống Quý).
	/// </summary>
	public void GrantBonusRadishes(int addRed, int addWhite)
	{
		if (addRed <= 0 && addWhite <= 0) return;
		if (!UnlimitedRedRadish && addRed > 0) RedRadish = Mathf.Min(MaxRedRadish, RedRadish + addRed);
		if (!UnlimitedWhiteRadish && addWhite > 0) WhiteRadish = Mathf.Min(MaxWhiteRadish, WhiteRadish + addWhite);
		EmitSignal(SignalName.RadishesChanged, RedRadish, WhiteRadish, RedProgress, WhiteProgress);
	}

	/// <summary>
	/// Cộng Vàng kiếm được trong trận khi hạ địch hoặc giữ Cờ Giữa.
	/// </summary>
	public void AddKillGold(int amount)
	{
		if (amount <= 0) return;
		MatchGold += amount;
		EmitSignal(SignalName.MatchGoldChanged, MatchGold);
	}

	/// <summary>
	/// Tiêu Vàng trong trận cho các nhánh Nâng cấp.
	/// </summary>
	public bool TrySpendMatchGold(int amount)
	{
		if (amount < 0 || MatchGold < amount) return false;
		MatchGold -= amount;
		EmitSignal(SignalName.MatchGoldChanged, MatchGold);
		return true;
	}
}
