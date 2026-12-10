// AudioDirector.cs
// Swift 正本からの忠実移植: Services/AudioManager.swift。
// Swift の二重構成 (BeatEngine=メトロノーム / bgmPlayer=楽曲) を Unity では
//   - 拍タイミングの正 = Conductor (dspTime クロック、楽曲は鳴らさない)
//   - 音の再生 = 本クラス (BGM 用 AudioSource + SFX 用 AudioSource)
// に分離して再現する。メトロノームのチック音は Swift BeatEngine と同じ
// プログラム生成トーン (880Hz / アクセント 1320Hz、指数減衰) を使う。
//
// ゲーム中の曲は、階の BPM に合わせて速さを変える (Swift 998fd33)。AudioSource.pitch で速さを変えると音の高さも変わるので、
// BgmMixer の Pitch Shifter で高さだけ戻す (2026-12-07 持ち主の判断)。メニューとリザルトの曲はミキサーを通さない。
//
// 音量・ON/OFF は PlayerState に永続化 (Swift: UserDefaults "bgmVolume"/"seVolume" 等)。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using EscapeNine.Core;

namespace EscapeNine.Runtime
{
    public sealed class AudioDirector : MonoBehaviour
    {
        // MARK: - Resources パス
        private const string BgmPath = "Sounds/BGM/";
        private const string SfxPath = "Sounds/SFX/";

        // MARK: - 音の高さを戻すミキサー (Resources/Sounds/BgmMixer.mixer: Master > Bgm に Pitch Shifter を 1 つ)
        // .meta は git に入らないので GUID では参照せず、Resources.Load と名前で引く。
        private const string MixerPath = "Sounds/BgmMixer";
        private const string MixerGroupName = "Bgm";
        private const string MixerPitchParam = "BgmPitch"; // 高さの倍率 (0.5〜2.0)

        /// <summary>BgmMixer の Pitch Shifter の FFT size。変えるときはミキサーと両方変える。
        /// 音はちょうどこのサンプル数だけ遅れて出る (2026-12-08 実測)。512 と 1024 は低音が濁り、4096 はドラムがぼやける。</summary>
        private const int PitchShifterFftSize = 2048;

        // MARK: - 内部状態
        private AudioSource _bgmSource;       // 楽曲 (ループ/単発)
        private AudioSource _sfxSource;       // 効果音 + メトロノームチック (PlayOneShot)
        private AudioSource _heartbeatSource; // 心拍ループ (Swift: heartbeatPlayer と同じく独立経路)
        private PlayerState _player;
        private string _currentBgmName;       // Swift: currentBGMType (同一 BGM 再生中の no-op 判定用)
        private double? _musicTargetBpm;      // 今の階の BPM。Swift: musicTargetBPM
        private AudioMixer _mixer;
        private AudioMixerGroup _musicGroup;  // 音の高さを戻すグループ (ゲーム中の曲だけ通す)

        private readonly Dictionary<string, AudioClip> _sfxCache = new Dictionary<string, AudioClip>();

        // メトロノームチック (Swift BeatEngine: tick=880Hz/0.05s/0.3, accent=1320Hz/0.06s/0.5)
        private AudioClip _tickClip;
        private AudioClip _accentClip;

        private void Awake()
        {
            EnsureSources();
        }

        /// <summary>
        /// AudioSource / 生成クリップの遅延初期化。
        /// 本コンポーネントがシーンに事前配置されている場合、同一 GameObject 上の
        /// App.Awake → Init() が本クラスの Awake より先に走る可能性がある
        /// (Unity はコンポーネント間の Awake 順序を保証しない) ため、
        /// Awake と Init の両方から呼べる冪等な初期化に分離している。
        /// </summary>
        private void EnsureSources()
        {
            if (_bgmSource != null) return; // 初期化済み

            // AudioSource は役割ごとに分離 (BGM の音量変更が SFX に影響しないように)
            _bgmSource = gameObject.AddComponent<AudioSource>();
            _bgmSource.playOnAwake = false;

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.volume = 1f; // 個別音量は PlayOneShot の volumeScale で渡す

            _heartbeatSource = gameObject.AddComponent<AudioSource>();
            _heartbeatSource.playOnAwake = false;
            _heartbeatSource.loop = true;

            _tickClip = GenerateTickClip("metronome_tick", 880.0, 0.05, 0.3f);
            _accentClip = GenerateTickClip("metronome_accent", 1320.0, 0.06, 0.5f);
        }

        /// <summary>App が PlayerState を生成した後に呼ぶ初期化。音量設定を反映する。</summary>
        public void Init(PlayerState player)
        {
            EnsureSources(); // Awake より先に呼ばれても安全にする
            _player = player;
            ApplyBgmSourceVolume();
        }

        // MARK: - Volume (固定契約: get/set → PlayerState 永続化)

        public float BgmVolume
        {
            get => _player != null ? _player.BgmVolume : (float)GameConfig.DefaultVolume;
            set
            {
                if (_player == null) return;
                _player.BgmVolume = Mathf.Clamp01(value);
                _player.Save(); // Swift: setBGMVolume → saveUserPreferences
                ApplyBgmSourceVolume();
            }
        }

        public float SfxVolume
        {
            get => _player != null ? _player.SfxVolume : (float)GameConfig.DefaultVolume;
            set
            {
                if (_player == null) return;
                _player.SfxVolume = Mathf.Clamp01(value);
                _player.Save(); // Swift: setSFXVolume → saveUserPreferences
                _heartbeatSource.volume = _player.SfxVolume;
            }
        }

        /// <summary>BGM 有効フラグ。無効でも Conductor (拍) は止めない (Swift と同じ設計)。</summary>
        public bool IsBgmEnabled
        {
            get => _player == null || _player.IsBgmEnabled;
            set
            {
                if (_player == null) return;
                _player.IsBgmEnabled = value;
                _player.Save();
                ApplyBgmSourceVolume();
            }
        }

        public bool IsSfxEnabled
        {
            get => _player == null || _player.IsSfxEnabled;
            set
            {
                if (_player == null) return;
                _player.IsSfxEnabled = value;
                _player.Save();
            }
        }

        private void ApplyBgmSourceVolume()
        {
            // Swift: bgmPlayer.volume = isBGMEnabled ? bgmVolume : 0.0
            _bgmSource.volume = IsBgmEnabled ? BgmVolume : 0f;
        }

        // MARK: - SFX (固定契約)

        /// <summary>
        /// 効果音を再生する。name は拡張子なしのファイル名
        /// (button_tap / countdown / move / skill / game_start / warning / floor_clear / gameover / heartbeat)。
        /// Swift: playSoundEffect(_:)
        /// </summary>
        public void PlaySfx(string name)
        {
            if (!IsSfxEnabled) return;

            var clip = LoadSfxClip(name);
            if (clip == null) return;
            _sfxSource.PlayOneShot(clip, SfxVolume);
        }

        private AudioClip LoadSfxClip(string name)
        {
            if (_sfxCache.TryGetValue(name, out var cached)) return cached;

            var clip = Resources.Load<AudioClip>(SfxPath + name);
            if (clip == null)
            {
                // Swift 同様、ファイル欠損は警告のみで落とさない (スケルトン段階でも動くように)
                Debug.LogWarning($"[AudioDirector] 効果音が見つかりません: {SfxPath}{name}");
            }
            _sfxCache[name] = clip; // null もキャッシュして毎フレーム Load を防ぐ
            return clip;
        }

        // MARK: - Metronome Tick (Swift: BeatEngine.playTick(accent:))

        /// <summary>
        /// ターンカウントダウンのチック音。accent=true は締切拍 (turnCountdown==0)。
        /// Swift 同様、メトロノームは「BGM 経路」の音量に従う (BGM 無効時は無音、拍自体は止めない)。
        /// </summary>
        public void PlayCountdownTick(bool accent)
        {
            float volume = IsBgmEnabled ? BgmVolume : 0f;
            if (volume <= 0f) return;

            var clip = accent ? _accentClip : _tickClip;
            if (clip == null) return;
            _sfxSource.PlayOneShot(clip, volume);
        }

        /// <summary>正弦波 + 指数減衰エンベロープのチック音を生成。Swift: generateTickBuffer と同一式。</summary>
        private static AudioClip GenerateTickClip(string name, double frequency, double duration, float amplitude)
        {
            const int sampleRate = 44100;
            int frameCount = (int)(sampleRate * duration);
            var samples = new float[frameCount];

            for (int frame = 0; frame < frameCount; frame++)
            {
                double time = (double)frame / sampleRate;
                float envelope = amplitude * Mathf.Exp((float)(-time * 60.0));
                samples[frame] = envelope * Mathf.Sin((float)(2.0 * Mathf.PI * frequency * time));
            }

            var clip = AudioClip.Create(name, frameCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // MARK: - BGM (固定契約 + 補助)

        /// <summary>今の曲の名前。止まっているときは null。</summary>
        public string CurrentBgmName => _currentBgmName;

        /// <summary>今の曲の再生の速さ (1 = 等速)。</summary>
        public double MusicRate { get; private set; } = 1.0;

        /// <summary>今の曲がミキサーを通って、音の高さを戻しているか。</summary>
        public bool IsMusicPitchCorrected { get; private set; }

        /// <summary>StartGameMusicFromTop が曲を鳴らし始める時刻として予約した DSP 時刻 (まだなら負)。</summary>
        public double MusicStartDspTime { get; private set; } = -1.0;

        /// <summary>BGM の AudioSource を鳴らし始めた回数。テストで鳴らし直しを見分けるための数。動きには使わない。</summary>
        public int BgmStartCount { get; private set; }

        /// <summary>音の高さを戻すミキサーを通ると、音がこの秒数だけ遅れて出る。</summary>
        public static double PitchShifterLatency => (double)PitchShifterFftSize / AudioSettings.outputSampleRate;

        /// <summary>
        /// ゲーム中の曲を読み込んでおく。開始カウントの前に呼ぶ
        /// (鳴らす瞬間に読み込むと画面が止まり、予約した拍の頭に間に合わない)。
        /// </summary>
        public void PrepareGameMusic(int floor)
        {
            AudioClip clip = LoadBgmClip(BgmNameForFloor(floor));
            if (clip != null) clip.LoadAudioData();
        }

        /// <summary>
        /// ゲーム中の曲を頭から鳴らす。beatDspTime (拍 0 の DSP 時刻) に曲の 1 拍目が聞こえるよう、ミキサーの遅れのぶん早く鳴らし始める。
        /// Swift: startGameMusicFromTop(_:bpm:)
        /// </summary>
        public void StartGameMusicFromTop(int floor, double bpm, double beatDspTime)
        {
            StopBgm();
            _musicTargetBpm = bpm;
            if (!SetBgm(BgmNameForFloor(floor), loop: true)) return;
            MusicStartDspTime = beatDspTime - (IsMusicPitchCorrected ? PitchShifterLatency : 0.0);
            _bgmSource.PlayScheduled(MusicStartDspTime);
            BgmStartCount++;
        }

        /// <summary>
        /// 次の階へ進んだ。曲の速さを新しい階の BPM に合わせる (曲は頭に戻さない)。曲が変わる階では、新しい曲に切り替える。
        /// Swift: setMusicTempo(bpm:) + playBGMMusic(.forFloor)
        /// </summary>
        public void ContinueGameMusic(int floor, double bpm)
        {
            _musicTargetBpm = bpm;
            ApplyMusicRate();
            PlayBgm(BgmNameForFloor(floor), loop: true);
        }

        /// <summary>
        /// 鳴っているゲーム中の曲の、次の拍の頭が聞こえる DSP 時刻。曲が鳴っていなければ null。
        /// 2 階からと一時停止のあとは曲を頭に戻さないので、拍のほうをこの時刻に合わせる (Swift は合わせない。2026-12-08 持ち主の判断)。
        /// </summary>
        public double? NextMusicBeatDspTime()
        {
            double? songBpm = SongBpm(_currentBgmName);
            if (!songBpm.HasValue || !_bgmSource.isPlaying) return null;
            double latency = IsMusicPitchCorrected ? PitchShifterLatency : 0.0;
            double heardSeconds = (double)_bgmSource.timeSamples / _bgmSource.clip.frequency - latency * MusicRate;
            double songBeatsPerSecond = songBpm.Value / 60.0;
            return AudioSettings.dspTime
                + MusicTempo.SecondsToNextBeat(heardSeconds * songBeatsPerSecond, songBeatsPerSecond * MusicRate);
        }

        /// <summary>曲の速さと、音の高さを戻す量を、今の曲と階の BPM に合わせる。</summary>
        private void ApplyMusicRate()
        {
            double? songBpm = SongBpm(_currentBgmName);
            MusicRate = MusicTempo.PlaybackRate(songBpm, _musicTargetBpm);
            _bgmSource.pitch = (float)MusicRate;

            // ゲーム中の曲だけミキサーを通す。ほかの曲は等速なので通さない (遅れも音質の変化も無い)。
            // AudioMixer.SetFloat は Awake 中は効かないが、ゲーム中の曲は必ずそのあとに鳴る。
            IsMusicPitchCorrected = songBpm.HasValue && EnsureMixer();
            _bgmSource.outputAudioMixerGroup = IsMusicPitchCorrected ? _musicGroup : null;
            if (IsMusicPitchCorrected) _mixer.SetFloat(MixerPitchParam, (float)(1.0 / MusicRate));
        }

        private bool EnsureMixer()
        {
            if (_musicGroup != null) return true;
            _mixer = Resources.Load<AudioMixer>(MixerPath);
            AudioMixerGroup[] groups = _mixer != null ? _mixer.FindMatchingGroups(MixerGroupName) : null;
            if (groups == null || groups.Length == 0 || !_mixer.GetFloat(MixerPitchParam, out _))
            {
                Debug.LogWarning($"[AudioDirector] ミキサーが使えません (音の高さを戻せない): {MixerPath}");
                return false;
            }
            _musicGroup = groups[0];
            return true;
        }

        /// <summary>曲そのもののテンポ。ゲーム中の曲だけが持つ。Swift: BGMType.baseBPM</summary>
        private static double? SongBpm(string bgmName)
        {
            switch (bgmName)
            {
                case "bgm_early": return GameConfig.BgmEarlyBaseBPM;
                case "bgm_late": return GameConfig.BgmLateBaseBPM;
                default: return null;
            }
        }

        public void PlayMenuBgm()
        {
            PlayBgm("bgm_menu", loop: true);
        }

        /// <summary>リザルト BGM (クリア/ゲームオーバー、非ループ)。Swift: playBGMMusic(.clear / .gameOver)</summary>
        public void PlayResultBgm(bool won)
        {
            PlayBgm(won ? "bgm_clear" : "bgm_gameover", loop: false);
        }

        public void StopBgm()
        {
            // Swift はフェードアウト付き。フェードは Phase 4 (juice) に送り、ここでは即停止
            _bgmSource.Stop();
            _currentBgmName = null;
        }

        public void PauseBgm() => _bgmSource.Pause();

        public void ResumeBgm()
        {
            ApplyBgmSourceVolume();
            _bgmSource.UnPause();
        }

        private void PlayBgm(string name, bool loop)
        {
            // 同じ BGM が再生中なら何もしない (Swift: playBGMMusic の先頭ガード)
            if (_currentBgmName == name && _bgmSource.isPlaying) return;
            if (SetBgm(name, loop))
            {
                _bgmSource.Play();
                BgmStartCount++;
            }
        }

        /// <summary>曲・音量・速さを AudioSource に入れる (まだ鳴らさない)。ファイルが無ければ false。</summary>
        private bool SetBgm(string name, bool loop)
        {
            AudioClip clip = LoadBgmClip(name);
            _currentBgmName = clip != null ? name : null;
            if (clip == null) return false;

            _bgmSource.clip = clip;
            _bgmSource.loop = loop;
            ApplyBgmSourceVolume();
            ApplyMusicRate();
            return true;
        }

        private static AudioClip LoadBgmClip(string name)
        {
            var clip = Resources.Load<AudioClip>(BgmPath + name);
            if (clip == null) Debug.LogWarning($"[AudioDirector] BGM が見つかりません: {BgmPath}{name}");
            return clip;
        }

        /// <summary>階層 → BGM ファイル名。切替判定にも使えるよう公開。</summary>
        public static string BgmNameForFloor(int floor)
        {
            // 曲A (1〜50階) / 曲B (51階〜)。bgm_mid は現在未使用 (ファイルは残置)。
            return floor <= EscapeNine.Core.GameConfig.BgmEarlyMaxFloor ? "bgm_early" : "bgm_late";
        }

        // MARK: - Heartbeat Loop (Swift: startHeartbeatLoop / stopHeartbeatLoop、オンボーディング Step 3 用)

        public void StartHeartbeatLoop()
        {
            if (!IsSfxEnabled) return;
            if (_heartbeatSource.isPlaying) return; // 連打安全 (Swift と同じ)

            var clip = LoadSfxClip("heartbeat");
            if (clip == null) return;

            _heartbeatSource.clip = clip;
            _heartbeatSource.volume = SfxVolume;
            _heartbeatSource.Play();
        }

        public void StopHeartbeatLoop()
        {
            _heartbeatSource.Stop();
            _heartbeatSource.clip = null;
        }
    }
}
