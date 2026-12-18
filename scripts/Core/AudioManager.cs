using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Godot;
using MarketMobile.Utils;

namespace MarketMobile.Core;

/// <summary>
/// Autoload quản lý âm thanh (BGM & SFX) với 2 bus độc lập (Music / SFX thuộc Master),
/// hỗ trợ BGM ducking, tạm dừng sạch khi ẩn app Android, chống kêu nhầm khi vuốt cuộn,
/// và lưu cài đặt âm lượng tương thích ngược xuống đĩa (user://audio_settings.json).
/// </summary>
public partial class AudioManager : Node
{
	public static AudioManager Instance { get; private set; }

	public const string MusicBusName = "Music";
	public const string SfxBusName = "SFX";
	public const string SuppressAutoClickMeta = "audio_suppress_click";

	private const string AutoWiredMeta = "_audio_click_wired";
	private const string SettingsPath = "user://audio_settings.json";
	private const int SfxPoolSize = 10;
	private const int CombatVoices = 4;
	private const int SampleRate = 22050;

	private readonly Dictionary<string, ulong> _nextPlay = new();
	private int _combatCursor;
	private int _sfxCursor;
	private AudioStreamPlayer _bgmPlayer;
	private AudioStreamPlayer _outgoing;
	private Tween _musicFade;
	private Tween _duckTween;
	private float _bgmDuckDb = 0f;
	private bool _isAppSuspended = false;
	private int _musicBusIdx = 0;
	private int _sfxBusIdx = 0;
	private readonly AudioStreamPlayer[] _sfxPool = new AudioStreamPlayer[SfxPoolSize];
	private string _currentBgmKey = string.Empty;

	private readonly Dictionary<string, AudioStream> _streamCache = new(StringComparer.OrdinalIgnoreCase);
	private readonly RandomNumberGenerator _rng = new();

	private sealed class AudioSettingsDto
	{
		// Tương thích ngược với file cũ chỉ có VolumePercent & IsMuted
		public int VolumePercent { get; set; } = 80;
		public bool IsMuted { get; set; } = false;

		// Cài đặt độc lập Nhạc nền (BGM) & Hiệu ứng (SFX)
		public int? BgmVolumePercent { get; set; }
		public bool? IsBgmMuted { get; set; }
		public int? SfxVolumePercent { get; set; }
		public bool? IsSfxMuted { get; set; }
	}

	public int BgmVolumePercent { get; private set; } = 80;
	public bool IsBgmMuted { get; private set; } = false;
	public int SfxVolumePercent { get; private set; } = 80;
	public bool IsSfxMuted { get; private set; } = false;

	/// <summary>Tương thích ngược cho caller cũ đọc âm lượng tổng.</summary>
	public int VolumePercent => Mathf.RoundToInt((BgmVolumePercent + SfxVolumePercent) * 0.5f);

	/// <summary>Tương thích ngược cho caller cũ kiểm tra tắt âm toàn bộ.</summary>
	public bool IsMuted => IsBgmMuted && IsSfxMuted;

	public override void _Ready()
	{
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;
		_rng.Randomize();

		EnsureAudioBuses();

		_bgmPlayer = new AudioStreamPlayer
		{
			Name = "BgmPlayer",
			Bus = MusicBusName,
			VolumeDb = -8f
		};
		AddChild(_bgmPlayer);

		_outgoing = new AudioStreamPlayer
		{
			Name = "MusicTail",
			Bus = MusicBusName
		};
		AddChild(_outgoing);

		for (int i = 0; i < SfxPoolSize; i++)
		{
			var player = new AudioStreamPlayer
			{
				Name = $"SfxPlayer{i}",
				Bus = SfxBusName
			};
			AddChild(player);
			_sfxPool[i] = player;
		}

		GetTree().NodeAdded += WireButton;

		LoadSettings();
		ApplyToAudioServer();
	}

	public override void _ExitTree()
	{
		if (GetTree() != null)
		{
			GetTree().NodeAdded -= WireButton;
		}
		_musicFade?.Kill();
		_duckTween?.Kill();
		Instance = null;
	}

	public override void _Notification(int what)
	{
		if (what == NotificationApplicationPaused
			|| (MobileUiHelper.IsMobilePlatform && what == NotificationApplicationFocusOut))
		{
			if (!_isAppSuspended)
			{
				_isAppSuspended = true;
				ApplyToAudioServer();
			}
		}
		else if (what == NotificationApplicationResumed || what == NotificationApplicationFocusIn)
		{
			if (_isAppSuspended)
			{
				_isAppSuspended = false;
				ApplyToAudioServer();
			}
		}
	}

	/// <summary>
	/// Đánh dấu một nút tự phát SFX riêng (hoặc không muốn kêu ui_click tự động) để tránh chồng âm.
	/// </summary>
	public static void SuppressAutoClick(BaseButton button)
	{
		if (button != null && IsInstanceValid(button))
		{
			button.SetMeta(SuppressAutoClickMeta, true);
		}
	}

	// Gắn vào Pressed thay vì ButtonDown để tránh kêu nhầm khi người chơi vuốt cuộn ScrollContainer trên mobile.
	// Dùng HasMeta chống nối trùng khi node bị reparent.
	private void WireButton(Node node)
	{
		if (node is not BaseButton button) return;
		if (button.HasMeta(AutoWiredMeta)) return;
		button.SetMeta(AutoWiredMeta, true);
		button.Pressed += () => HandleAutoWiredButtonPressed(button);
	}

	private void HandleAutoWiredButtonPressed(BaseButton button)
	{
		if (button == null || !IsInstanceValid(button)) return;
		if (button.Disabled) return;
		if (MobileUiHelper.WasScrollDraggedRecently) return;
		if (button.HasMeta(SuppressAutoClickMeta)) return;
		PlayUiClick();
	}

	public void SetBgmVolumePercent(int percent, bool save = true)
	{
		int clamped = Mathf.Clamp(percent, 0, 100);
		BgmVolumePercent = clamped;
		if (clamped == 0)
		{
			IsBgmMuted = true;
		}
		else if (IsBgmMuted)
		{
			IsBgmMuted = false;
		}

		ApplyToAudioServer();
		if (save) SaveSettings();
	}

	public void SetBgmMuted(bool muted, bool save = true)
	{
		IsBgmMuted = muted;
		if (!muted && BgmVolumePercent <= 0)
		{
			BgmVolumePercent = 50;
		}

		ApplyToAudioServer();
		if (save) SaveSettings();
	}

	public void SetSfxVolumePercent(int percent, bool save = true)
	{
		int clamped = Mathf.Clamp(percent, 0, 100);
		SfxVolumePercent = clamped;
		if (clamped == 0)
		{
			IsSfxMuted = true;
		}
		else if (IsSfxMuted)
		{
			IsSfxMuted = false;
		}

		ApplyToAudioServer();
		if (save) SaveSettings();
	}

	public void SetSfxMuted(bool muted, bool save = true)
	{
		IsSfxMuted = muted;
		if (!muted && SfxVolumePercent <= 0)
		{
			SfxVolumePercent = 50;
		}

		ApplyToAudioServer();
		if (save) SaveSettings();
	}

	/// <summary>Lưu trạng thái cài đặt hiện tại 1 lần (dùng khi người chơi thả tay thanh trượt DragEnded).</summary>
	public void SaveCurrentSettings() => SaveSettings();

	/// <summary>Tương thích ngược: cập nhật đồng thời cả Nhạc nền & Hiệu ứng.</summary>
	public void SetVolumePercent(int percent, bool save = true)
	{
		SetBgmVolumePercent(percent, save: false);
		SetSfxVolumePercent(percent, save: false);
		if (save) SaveSettings();
	}

	/// <summary>Tương thích ngược: tắt/bật đồng thời cả Nhạc nền & Hiệu ứng.</summary>
	public void SetMuted(bool muted, bool save = true)
	{
		SetBgmMuted(muted, save: false);
		SetSfxMuted(muted, save: false);
		if (save) SaveSettings();
	}

	public void PlayBgm(string trackKey, float volumeDb = -10f)
	{
		if (string.IsNullOrWhiteSpace(trackKey)) return;
		if (string.Equals(_currentBgmKey, trackKey, StringComparison.OrdinalIgnoreCase) && _bgmPlayer.Playing)
		{
			return;
		}

		var stream = ResolveAudioStream("music", trackKey, allowFallbackSynth: false);
		if (stream == null) return;

		_musicFade?.Kill();
		(_bgmPlayer, _outgoing) = (_outgoing, _bgmPlayer);
		_bgmPlayer.Stop();
		_currentBgmKey = trackKey;
		_bgmPlayer.Stream = stream;
		_bgmPlayer.VolumeLinear = 0f;
		_bgmPlayer.Play();
		_musicFade = CreateTween().SetParallel();
		_musicFade.TweenProperty(_bgmPlayer, "volume_linear", Mathf.DbToLinear(volumeDb), 0.65);
		_musicFade.TweenProperty(_outgoing, "volume_linear", 0f, 0.45);
		_musicFade.Chain().TweenCallback(Callable.From(_outgoing.Stop));
	}

	public void StopBgm()
	{
		_currentBgmKey = string.Empty;
		_musicFade?.Kill();
		_outgoing.Stop();
		_musicFade = CreateTween();
		_musicFade.TweenProperty(_bgmPlayer, "volume_linear", 0f, 0.28);
		_musicFade.TweenCallback(Callable.From(_bgmPlayer.Stop));
	}

	/// <summary>Hạ êm nhạc nền tạm thời trên bus Music khi nổ fanfare lớn rồi hồi lại mượt.</summary>
	public void DuckBgm(float duckDb = -7.5f, float holdSeconds = 1.0f)
	{
		if (IsBgmMuted || BgmVolumePercent <= 0) return;
		_duckTween?.Kill();
		_duckTween = CreateTween();
		_duckTween.TweenMethod(Callable.From<float>(SetBgmDuckDb), _bgmDuckDb, duckDb, 0.12f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_duckTween.TweenInterval(Mathf.Max(0.15f, holdSeconds));
		_duckTween.TweenMethod(Callable.From<float>(SetBgmDuckDb), duckDb, 0f, 0.55f)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
	}

	private void SetBgmDuckDb(float db)
	{
		_bgmDuckDb = db;
		ApplyMusicBusOnly();
	}

	public void PlayUiClick() => PlaySfx("ui_click", volumeDb: -12f, pitchJitter: 0.05f);
	public void PlaySliderPing() => PlaySfx("slider_ping", volumeDb: -9f, pitchJitter: 0.02f);
	public void PlayTabSwitchSfx() => PlaySfx("tab_switch", volumeDb: -11f, pitchJitter: 0.04f);
	public void PlayModalCloseSfx() => PlaySfx("modal_close", volumeDb: -12f, pitchJitter: 0.03f);
	public void PlayCopyOkSfx() => PlaySfx("copy_ok", volumeDb: -9f, pitchJitter: 0.02f);
	public void PlayRoomJoinSfx() => PlaySfx("room_join", volumeDb: -8f, pitchJitter: 0.02f);
	public void PlayCountdownGoSfx() => PlaySfx("countdown_go", volumeDb: -7f, pitchJitter: 0f);
	public void PlaySpawnSfx() => PlaySfx("spawn", volumeDb: -9f, pitchJitter: 0.06f);
	public void PlayHitSfx() => PlaySfx("hit", volumeDb: -11f, pitchJitter: 0.08f);
	public void PlayVictorySfx() => PlaySfx("victory", volumeDb: -6f, pitchJitter: 0f);
	public void PlayDefeatSfx() => PlaySfx("defeat", volumeDb: -6f, pitchJitter: 0f);

	public void PlaySfx(string sfxKey, float volumeDb = -8f, float pitchJitter = 0.04f)
	{
		if (_isAppSuspended || IsSfxMuted || SfxVolumePercent <= 0 || string.IsNullOrWhiteSpace(sfxKey)) return;

		// A single volley can hit many units on one frame. Limit each sound
		// independently and keep combat from stealing UI and result voices.
		ulong now = Time.GetTicksMsec();
		if (_nextPlay.TryGetValue(sfxKey, out ulong next) && now < next) return;
		ulong gap = sfxKey switch
		{
			"alarm" => 3000,
			"message" => 1200,
			"freeze" or "cash" or "boost" => 550,
			"countdown_go" => 400,
			"poof" => 320,
			"room_join" => 220,
			"hit" or "slash" or "throw" => 135,
			"splat" or "flower" or "ice" or "rustle" or "burst" or "base_hit" => 225,
			"slider_ping" => 120,
			"modal_close" or "copy_ok" => 80,
			"tab_switch" => 55,
			_ => 65
		};
		_nextPlay[sfxKey] = now + gap;

		var stream = ResolveAudioStream("sfx", sfxKey, allowFallbackSynth: true);
		if (stream == null) return;

		// Tự động hạ nhẹ nhạc nền khi phát các hiệu ứng nổi bật
		switch (sfxKey)
		{
			case "unlock":
				DuckBgm(-8.0f, 1.55f);
				break;
			case "chest":
				DuckBgm(-7.0f, 0.95f);
				break;
			case "match":
				DuckBgm(-7.5f, 0.90f);
				break;
			case "reward":
				DuckBgm(-6.0f, 0.70f);
				break;
		}

		int index;
		if (sfxKey is "victory" or "defeat" or "draw" or "unlock")
		{
			index = SfxPoolSize - 1;
		}
		else if (sfxKey is "hit" or "slash" or "throw" or "splat" or "flower"
			or "ice" or "rustle" or "burst" or "base_hit" or "poof")
		{
			index = _combatCursor;
			_combatCursor = (_combatCursor + 1) % CombatVoices;
		}
		else
		{
			index = CombatVoices + _sfxCursor;
			_sfxCursor = (_sfxCursor + 1) % (SfxPoolSize - CombatVoices - 1);
		}
		var player = _sfxPool[index];

		player.Stream = stream;
		player.VolumeDb = volumeDb;
		player.PitchScale = pitchJitter > 0f
			? 1f + _rng.RandfRange(-pitchJitter, pitchJitter)
			: 1f;
		player.Play();
	}

	private AudioStream ResolveAudioStream(string folder, string key, bool allowFallbackSynth)
	{
		string cacheKey = $"{folder}/{key}";
		if (_streamCache.TryGetValue(cacheKey, out var cached))
		{
			return cached;
		}

		string[] exts = { "ogg", "wav", "mp3" };
		foreach (string ext in exts)
		{
			string path = $"res://assets/audio/{folder}/{key}.{ext}";
			if (ResourceLoader.Exists(path))
			{
				var loaded = GD.Load<AudioStream>(path);
				if (loaded != null)
				{
					_streamCache[cacheKey] = loaded;
					return loaded;
				}
			}

			// Khi chạy Debug Desktop trước khi Godot Editor kịp import file .wav mới, tự đọc trực tiếp PCM 16-bit
			if (ext == "wav" && !MobileUiHelper.IsMobilePlatform && (OS.HasFeature("editor") || OS.IsDebugBuild()))
			{
				var rawWav = TryLoadUnimportedPcmWav(path);
				if (rawWav != null)
				{
					_streamCache[cacheKey] = rawWav;
					return rawWav;
				}
			}
		}

		if (!allowFallbackSynth)
		{
			_streamCache[cacheKey] = null;
			return null;
		}

		var synth = BuildFallbackSfx(key);
		_streamCache[cacheKey] = synth;
		return synth;
	}

	private static AudioStreamWav TryLoadUnimportedPcmWav(string resPath)
	{
		try
		{
			string absPath = ProjectSettings.GlobalizePath(resPath);
			if (!System.IO.File.Exists(absPath)) return null;
			byte[] bytes = System.IO.File.ReadAllBytes(absPath);
			if (bytes.Length < 44) return null;
			if (Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE") return null;

			int channels = 1;
			int mixRate = 32000;
			int bitsPerSample = 16;
			byte[] pcmData = null;

			int pos = 12;
			while (pos + 8 <= bytes.Length)
			{
				string chunkId = Encoding.ASCII.GetString(bytes, pos, 4);
				int chunkSize = BitConverter.ToInt32(bytes, pos + 4);
				pos += 8;
				if (chunkSize < 0 || pos + chunkSize > bytes.Length) break;

				if (chunkId == "fmt " && chunkSize >= 16)
				{
					channels = BitConverter.ToInt16(bytes, pos + 2);
					mixRate = BitConverter.ToInt32(bytes, pos + 4);
					bitsPerSample = BitConverter.ToInt16(bytes, pos + 14);
				}
				else if (chunkId == "data")
				{
					pcmData = new byte[chunkSize];
					Buffer.BlockCopy(bytes, pos, pcmData, 0, chunkSize);
					break;
				}
				pos += chunkSize + (chunkSize & 1);
			}

			if (pcmData == null || bitsPerSample != 16) return null;
			return new AudioStreamWav
			{
				Format = AudioStreamWav.FormatEnum.Format16Bits,
				MixRate = mixRate,
				Stereo = channels > 1,
				Data = pcmData
			};
		}
		catch
		{
			return null;
		}
	}

	private static AudioStreamWav BuildFallbackSfx(string key)
	{
		return key.ToLowerInvariant() switch
		{
			"ui_click" => BuildToneSequence(new[] { (680f, 0.032f, 0.28f) }),
			"slider_ping" => BuildToneSequence(new[] { (784f, 0.08f, 0.26f) }),
			"tab_switch" => BuildToneSequence(new[] { (540f, 0.045f, 0.24f) }),
			"modal_close" => BuildToneSequence(new[] { (420f, 0.06f, 0.20f) }),
			"copy_ok" => BuildToneSequence(new[] { (880f, 0.05f, 0.26f), (1318.5f, 0.09f, 0.30f) }),
			"room_join" => BuildToneSequence(new[] { (659.25f, 0.09f, 0.28f), (987.77f, 0.16f, 0.32f) }),
			"countdown_go" => BuildToneSequence(new[] { (587.33f, 0.08f, 0.32f), (880f, 0.20f, 0.36f) }),
			"spawn" => BuildToneSequence(new[] { (420f, 0.045f, 0.30f), (640f, 0.06f, 0.34f) }),
			"hit" => BuildToneSequence(new[] { (210f, 0.045f, 0.35f), (140f, 0.055f, 0.22f) }),
			"victory" => BuildToneSequence(new[]
			{
				(523.25f, 0.09f, 0.36f),
				(659.25f, 0.09f, 0.38f),
				(783.99f, 0.11f, 0.40f),
				(1046.5f, 0.22f, 0.42f)
			}),
			"defeat" => BuildToneSequence(new[]
			{
				(392.0f, 0.12f, 0.34f),
				(349.23f, 0.12f, 0.30f),
				(293.66f, 0.24f, 0.28f)
			}),
			_ => null
		};
	}

	private static AudioStreamWav BuildToneSequence((float FreqHz, float DurationSec, float Amplitude)[] notes)
	{
		int totalSamples = 0;
		for (int i = 0; i < notes.Length; i++)
		{
			totalSamples += Math.Max(1, (int)(notes[i].DurationSec * SampleRate));
		}

		byte[] pcm = new byte[totalSamples * 2];
		int sampleOffset = 0;

		for (int n = 0; n < notes.Length; n++)
		{
			(float freq, float dur, float amp) = notes[n];
			int count = Math.Max(1, (int)(dur * SampleRate));
			for (int i = 0; i < count; i++)
			{
				float t = i / (float)SampleRate;
				float progress = i / (float)count;
				float attack = Mathf.Min(1f, progress * 14f);
				float decay = Mathf.Pow(1f - progress, 1.8f);
				float env = attack * decay;
				float wave = Mathf.Sin(Mathf.Tau * freq * t) * 0.78f
					+ Mathf.Sin(Mathf.Tau * freq * 2f * t) * 0.22f;
				float sample = Mathf.Clamp(wave * env * amp, -1f, 1f);
				short s16 = (short)(sample * 32767f);
				int byteIdx = (sampleOffset + i) * 2;
				pcm[byteIdx] = (byte)(s16 & 0xFF);
				pcm[byteIdx + 1] = (byte)((s16 >> 8) & 0xFF);
			}
			sampleOffset += count;
		}

		return new AudioStreamWav
		{
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = SampleRate,
			Stereo = false,
			Data = pcm
		};
	}

	private void EnsureAudioBuses()
	{
		_musicBusIdx = AudioServer.GetBusIndex(MusicBusName);
		if (_musicBusIdx < 0)
		{
			_musicBusIdx = AudioServer.GetBusCount();
			AudioServer.AddBus(_musicBusIdx);
			AudioServer.SetBusName(_musicBusIdx, MusicBusName);
			AudioServer.SetBusSend(_musicBusIdx, "Master");
		}

		_sfxBusIdx = AudioServer.GetBusIndex(SfxBusName);
		if (_sfxBusIdx < 0)
		{
			_sfxBusIdx = AudioServer.GetBusCount();
			AudioServer.AddBus(_sfxBusIdx);
			AudioServer.SetBusName(_sfxBusIdx, SfxBusName);
			AudioServer.SetBusSend(_sfxBusIdx, "Master");
		}
	}

	private void ApplyMusicBusOnly()
	{
		if (_musicBusIdx < 0 || _musicBusIdx >= AudioServer.GetBusCount()) return;
		float linear = Mathf.Clamp(BgmVolumePercent / 100f, 0.0001f, 1f);
		AudioServer.SetBusVolumeDb(_musicBusIdx, Mathf.LinearToDb(linear) + _bgmDuckDb);
		AudioServer.SetBusMute(_musicBusIdx, _isAppSuspended || IsBgmMuted || BgmVolumePercent <= 0);
	}

	private void ApplyToAudioServer()
	{
		if (AudioServer.GetBusCount() <= 0) return;

		AudioServer.SetBusVolumeDb(0, 0f);
		AudioServer.SetBusMute(0, _isAppSuspended);

		ApplyMusicBusOnly();

		if (_sfxBusIdx >= 0 && _sfxBusIdx < AudioServer.GetBusCount())
		{
			float sfxLinear = Mathf.Clamp(SfxVolumePercent / 100f, 0.0001f, 1f);
			AudioServer.SetBusVolumeDb(_sfxBusIdx, Mathf.LinearToDb(sfxLinear));
			AudioServer.SetBusMute(_sfxBusIdx, _isAppSuspended || IsSfxMuted || SfxVolumePercent <= 0);
		}
	}

	private void LoadSettings()
	{
		if (!FileAccess.FileExists(SettingsPath)) return;
		try
		{
			using var file = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Read);
			if (file == null) return;
			var dto = JsonSerializer.Deserialize<AudioSettingsDto>(file.GetAsText());
			if (dto == null) return;

			int legacyVol = Mathf.Clamp(dto.VolumePercent, 0, 100);
			bool legacyMuted = dto.IsMuted;

			BgmVolumePercent = Mathf.Clamp(dto.BgmVolumePercent ?? legacyVol, 0, 100);
			IsBgmMuted = dto.IsBgmMuted ?? legacyMuted;
			SfxVolumePercent = Mathf.Clamp(dto.SfxVolumePercent ?? legacyVol, 0, 100);
			IsSfxMuted = dto.IsSfxMuted ?? legacyMuted;
		}
		catch (Exception ex)
		{
			GD.PrintErr($"[AudioManager] Lỗi đọc cài đặt âm thanh: {ex.Message}");
		}
	}

	private void SaveSettings()
	{
		try
		{
			var dto = new AudioSettingsDto
			{
				VolumePercent = VolumePercent,
				IsMuted = IsMuted,
				BgmVolumePercent = BgmVolumePercent,
				IsBgmMuted = IsBgmMuted,
				SfxVolumePercent = SfxVolumePercent,
				IsSfxMuted = IsSfxMuted
			};
			string json = JsonSerializer.Serialize(dto);
			using var file = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Write);
			file?.StoreString(json);
		}
		catch (Exception ex)
		{
			GD.PrintErr($"[AudioManager] Lỗi lưu cài đặt âm thanh: {ex.Message}");
		}
	}
}
