using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace MarketMobile.Core;

/// <summary>
/// Autoload quản lý âm thanh (BGM & SFX) và lưu cài đặt âm lượng xuống đĩa (user://audio_settings.json).
/// Ưu tiên nạp file âm thanh thật trong res://assets/audio/(music|sfx)/ nếu có;
/// tự động tạo âm thanh phản hồi nhẹ bằng WAV tổng hợp cho các SFX cơ bản khi chưa có file thu âm.
/// </summary>
public partial class AudioManager : Node
{
	public static AudioManager Instance { get; private set; }

	private const string SettingsPath = "user://audio_settings.json";
	private const int SfxPoolSize = 10;
	private const int CombatVoices = 4;
	private readonly Dictionary<string, ulong> _nextPlay = new();
	private int _combatCursor;
	private AudioStreamPlayer _outgoing;
	private Tween _musicFade;
	private const int SampleRate = 22050;

	private sealed class AudioSettingsDto
	{
		public int VolumePercent { get; set; } = 80;
		public bool IsMuted { get; set; } = false;
	}

	public int VolumePercent { get; private set; } = 80;
	public bool IsMuted { get; private set; } = false;

	private AudioStreamPlayer _bgmPlayer;
	private readonly AudioStreamPlayer[] _sfxPool = new AudioStreamPlayer[SfxPoolSize];
	private int _sfxCursor = 0;
	private string _currentBgmKey = string.Empty;

	private readonly Dictionary<string, AudioStream> _streamCache = new(StringComparer.OrdinalIgnoreCase);
	private readonly RandomNumberGenerator _rng = new();

	public override void _Ready()
	{
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;
		_rng.Randomize();

		_bgmPlayer = new AudioStreamPlayer
		{
			Name = "BgmPlayer",
			Bus = "Master",
			VolumeDb = -8f
		};
		AddChild(_bgmPlayer);
		_outgoing = new AudioStreamPlayer { Name = "MusicTail" };
		AddChild(_outgoing);
		GetTree().NodeAdded += WireButton;

		for (int i = 0; i < SfxPoolSize; i++)
		{
			var player = new AudioStreamPlayer
			{
				Name = $"SfxPlayer{i}",
				Bus = "Master"
			};
			AddChild(player);
			_sfxPool[i] = player;
		}

		LoadSettings();
		ApplyToAudioServer();
	}

	public override void _ExitTree()
	{
		GetTree().NodeAdded -= WireButton;
		Instance = null;
	}

	// Includes dynamically built HUD and dialog buttons, even when reparented.
	private void WireButton(Node node)
	{
		if (node is not BaseButton button) return;
		var click = Callable.From(PlayUiClick);
		if (!button.IsConnected(BaseButton.SignalName.ButtonDown, click))
			button.Connect(BaseButton.SignalName.ButtonDown, click);
	}

	public void SetVolumePercent(int percent, bool save = true)
	{
		int clamped = Mathf.Clamp(percent, 0, 100);
		VolumePercent = clamped;
		if (clamped == 0)
		{
			IsMuted = true;
		}
		else if (IsMuted)
		{
			IsMuted = false;
		}

		ApplyToAudioServer();
		if (save) SaveSettings();
	}

	public void SetMuted(bool muted, bool save = true)
	{
		IsMuted = muted;
		if (!muted && VolumePercent <= 0)
		{
			VolumePercent = 50;
		}

		ApplyToAudioServer();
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

	public void PlayUiClick() => PlaySfx("ui_click", volumeDb: -12f, pitchJitter: 0.05f);
	public void PlaySpawnSfx() => PlaySfx("spawn", volumeDb: -9f, pitchJitter: 0.06f);
	public void PlayHitSfx() => PlaySfx("hit", volumeDb: -11f, pitchJitter: 0.08f);
	public void PlayVictorySfx() => PlaySfx("victory", volumeDb: -6f, pitchJitter: 0f);
	public void PlayDefeatSfx() => PlaySfx("defeat", volumeDb: -6f, pitchJitter: 0f);

	public void PlaySfx(string sfxKey, float volumeDb = -8f, float pitchJitter = 0.04f)
	{
		if (IsMuted || VolumePercent <= 0 || string.IsNullOrWhiteSpace(sfxKey)) return;

		// A single volley can hit many units on one frame. Limit each sound
		// independently and keep combat from stealing UI and result voices.
		ulong now = Time.GetTicksMsec();
		if (_nextPlay.TryGetValue(sfxKey, out ulong next) && now < next) return;
		ulong gap = sfxKey switch
		{
			"alarm" => 3000,
			"message" => 1200,
			"freeze" or "cash" or "boost" => 550,
			"poof" => 320,
			"hit" or "slash" or "throw" => 135,
			"splat" or "flower" or "ice" or "rustle" or "burst" or "base_hit" => 225,
			_ => 65
		};
		_nextPlay[sfxKey] = now + gap;

		var stream = ResolveAudioStream("sfx", sfxKey, allowFallbackSynth: true);
		if (stream == null) return;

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

	private static AudioStreamWav BuildFallbackSfx(string key)
	{
		return key.ToLowerInvariant() switch
		{
			"ui_click" => BuildToneSequence(new[] { (680f, 0.032f, 0.28f) }),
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

	private void ApplyToAudioServer()
	{
		if (AudioServer.GetBusCount() <= 0) return;

		float linear = Mathf.Clamp(VolumePercent / 100f, 0.0001f, 1f);
		AudioServer.SetBusVolumeDb(0, Mathf.LinearToDb(linear));
		AudioServer.SetBusMute(0, IsMuted || VolumePercent <= 0);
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
			VolumePercent = Mathf.Clamp(dto.VolumePercent, 0, 100);
			IsMuted = dto.IsMuted;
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
				IsMuted = IsMuted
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
