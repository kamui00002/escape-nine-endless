// GameController.cs
// Swift 正本からの忠実移植: ViewModels/GameViewModel.swift のゲームフロー層。
// ターン解決・移動判定・スキル・特殊ルールのルール本体は全て EscapeNine.Core.GameSession に
// 実装済みのため、本クラスは「時間 (Conductor の拍) と音 (AudioDirector) と永続化
// (PlayerState / RankingStore) を GameSession に結線する」ことだけを担う (二重実装禁止)。
//
// Swift との対応:
//   startGame(aiLevel:)      → StartNewRun
//   selectMove(to:)          → RequestMove
//   activateSkill()/bindEnemy() → ActivateSkill / TapEnemy
//   onTurnDeadline()         → HandleBeat → ResolveTurnNow (実体は GameSession.ResolveTurn)
//   nextFloor()              → AdvanceToNextFloor (階層クリア画面の「スタート」ボタン・1.2 秒後の自動から呼ぶ)
//   endGame(result:)         → EndGame
//   pauseGame()/resumeGame()/resetGame() → PauseGame / ResumeGame / QuitToHome
//
// 状態遷移の順序は Swift の「音 → 状態 → 通知」をできる限り保持する (差分は各所コメント)。

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using EscapeNine.Core;
using EscapeNine.Runtime.Analytics;
using EscapeNine.Runtime.Haptics;

namespace EscapeNine.Runtime
{
    /// <summary>GameController.RequestMove の結果。画面はこれを見て判定の表示を決める。</summary>
    public enum MoveRequestResult
    {
        Ignored,     // 受け付けなかった (プレイ中でない)
        Unavailable, // 動けないマス (OnUnavailableCellTapped を出した)
        Selected,    // そのターンの最初の選択 (タイミングを判定し、コンボを数えた)
        Reselected   // 同じターンの選び直し (行き先だけ変えた)
    }

    public sealed class GameController : MonoBehaviour
    {
        // MARK: - 内部フェーズ
        // Swift は gameStatus (@Published) + isGameStartCountdownActive + showFloorClear +
        // showGameOverOverlay の組み合わせで表現していた状態を、拍の受理判定用に 1 本化する。
        private enum Phase
        {
            Idle,           // 未開始 / リセット後
            StartCountdown, // 3→2→1→GO (ゲーム開始 & 各階層開始)
            Playing,        // ターン進行中 (拍でカウントダウン)
            FloorClear,     // 階層クリア表示中 (AdvanceToNextFloor 待ち)
            GameOverDelay,  // 敗北オーバーレイ表示中 (1.5 秒後に EndGame)
            Paused,         // 一時停止
            Finished        // Win / Lose 確定後 (リザルト表示中)
        }

        // MARK: - 固定契約
        public GameSession Session { get; private set; }

        public event System.Action<int> OnCountdownTick;   // 3,2,1 / 0=GO
        public event System.Action OnGameStarted;
        public event System.Action<TurnResult> OnTurnResolved;
        public event System.Action<int> OnFloorAdvanced;   // newFloor
        public event System.Action<DefeatReason> OnGameOver;
        public event System.Action OnStateChanged;         // HUD 再描画用の汎用通知

        /// <summary>プレイ中に動けないマスが押された (引数 = マス)。盤面がそのマスを揺らし、動けるマスを光らせる。
        /// キーボードの入力でも同じ反応になるよう、画面ではなくここから知らせる。Swift: GridCellView の onInvalidTap</summary>
        public event System.Action<int> OnUnavailableCellTapped;

        // MARK: - 追加公開 API (契約に対して additive。UI 層が Swift の @Published 相当を読むため)

        /// <summary>ボスフロア警告 (Swift: showBossWarning)。表示の自動消去 (2 秒) は UI 側で行う。</summary>
        public event System.Action OnBossWarning;

        /// <summary>ターンカウントダウンの現在値 (3→2→1→0)。Swift: turnCountdown</summary>
        public int TurnCountdown { get; private set; } = GameConfig.TurnCountdownBeats;

        /// <summary>ゲーム開始カウントダウン中か。Swift: isGameStartCountdownActive</summary>
        public bool IsGameStartCountdownActive { get; private set; }

        /// <summary>階層クリア表示中 (AdvanceToNextFloor 待ち)。Swift: showFloorClear</summary>
        public bool IsFloorClearPending { get; private set; }

        /// <summary>開始カウントの残り (ランの最初は 3→2→1、次の階からは 1)。画面があとから接続したときの最初の表示に使う。Swift: gameStartCountdown</summary>
        public int StartCountdownRemaining => _startCountdownRemaining;

        /// <summary>その階のクリア表示がまだ出ているか。自動で次へ進む前に確かめる
        /// (Swift: showFloorClear &amp;&amp; currentFloor == clearedFloor &amp;&amp; gameStatus == .playing)。</summary>
        public bool IsFloorClearPendingFor(int clearedFloor) =>
            IsFloorClearPending && Session != null && Session.CurrentFloor == clearedFloor && Session.Status == GameStatus.Playing;

        // ---- Phase 5a: レリックドラフト (docs/unity-phase5-roguelike-design.md §2.1/§6.3) ----
        // Swift正本には存在しない (Unity固有の追加機能)。IsFloorClearPending と同じ「ゲート」の
        // 設計思想: true の間は AdvanceToNextFloor を無視し、UI 側が ChooseRelic を呼ぶまで待つ。

        /// <summary>レリックドラフト提示中か。デイリーチャレンジ中 (Session.DailyChallengeMode) は
        /// 公平性のため常に false (§8: デイリーチャレンジ中はドラフト無効化)。</summary>
        public bool IsRelicDraftPending { get; private set; }

        /// <summary>現在提示中のドラフト候補 (既定3件)。プール枯渇時はそれ未満、ドラフト非提示時は空。</summary>
        public IReadOnlyList<RelicDefinition> CurrentDraftCandidates { get; private set; } = Array.Empty<RelicDefinition>();

        /// <summary>このランで所持中のレリックID一覧 (スタック分は同一IDが複数回含まれる)。
        /// ラン限り (§9 未決事項1: 永続要素はスターターパークのみで、5aはスコープ外)。
        /// HUD の簡易カウンタ表示用に公開する。</summary>
        public IReadOnlyList<string> OwnedRelicIds => _ownedRelicIds;

        /// <summary>階層クリア確定と同時にドラフト候補が生成された (Swift正本には対応なし)。</summary>
        public event System.Action OnRelicDraftOffered;

        /// <summary>ChooseRelic でレリックが確定した (Swift正本には対応なし)。</summary>
        public event System.Action OnRelicChosen;

        // ---- Phase 5c: 分岐ルート (docs/unity-phase5-roguelike-design.md §4/§6.3) ----
        // Swift正本には存在しない (Unity固有の追加機能)。順序: FloorCleared → RouteChoice →
        // RelicDraft(5a既存) → Advance。RouteChoice が pending の間は RelicDraft/Advance をブロックする
        // (IsRelicDraftPending ゲートの手前に挿入)。

        /// <summary>分岐ルート選択の開始階層 (§4「頻度」: 初心者配慮で Floor 6 以降から提示)。</summary>
        private const int RouteChoiceStartFloor = 6;

        /// <summary>深淵ルート選択時の残光ボーナス (§4「深淵の報酬側」。少額の [要検証] 仮値)。</summary>
        private const int AbyssGlowBonus = 15;

        /// <summary>分岐ルート選択提示中か。デイリーチャレンジ中は公平性のため常に false (§4)。
        /// IsRelicDraftPending と同じ「ゲート」設計思想: true の間は AdvanceToNextFloor を無視する。</summary>
        public bool IsRouteChoicePending { get; private set; }

        /// <summary>次の AdvanceToNextFloor で NextFloor(choice) に渡すルート選択 (この階層限定)。
        /// AdvanceToNextFloor が消費した後は Safe に戻す (Core 側も「1階層限定」で自動クリアする)。</summary>
        private RouteChoice _pendingRouteChoice = RouteChoice.Safe;

        /// <summary>階層クリア確定と同時に分岐ルート選択が提示された (Swift正本には対応なし)。</summary>
        public event System.Action OnRouteChoiceOffered;

        /// <summary>ChooseRoute でルートが確定した (Swift正本には対応なし)。</summary>
        public event System.Action OnRouteChosen;

        // ---- Phase 5c: ボスパターン・テレグラフ (§1.5/§5) ----

        /// <summary>ボス階でパターンが変わったターンに発火する (§5.2: UI が次パターンをテレグラフ表示)。
        /// ボス階進入時 (最初のパターン) と、ボス階内で 2 ターンごとに切り替わった時に発火する。</summary>
        public event System.Action<BossPattern> OnBossPatternChanged;

        // ボスパターン変化検知用のスナップショット (floor が変われば強制再通知)。
        private BossPattern? _lastBroadcastBossPattern;
        private int _lastBroadcastBossFloor = -1;

        /// <summary>直近の移動タイミング判定。Swift: lastTimingGrade (表示の 0.8 秒消去は UI 側)</summary>
        public TimingGrade? LastTimingGrade { get; private set; }

        /// <summary>1 ラン通算の経過秒 (EndGame で確定)。Swift: elapsedSeconds</summary>
        public double ElapsedSeconds { get; private set; }

        /// <summary>敗北時の敵との Chebyshev 距離 (1 = あと 1 マス)。Swift: nearMissDistance</summary>
        public int NearMissDistance { get; private set; }

        /// <summary>
        /// 直近のラン (EndGame) で新規解除された実績一覧。ラン開始 (StartNewRun) のたびにリセットされる。
        /// Swift: AchievementPopupView に渡す「初めて解除された」実績集合 (AchievementManager 相当の
        /// 判定は PersistUnlockedAchievements 内で行う)。ResultScreen が OnShow で読み、ポップアップ演出を出す。
        /// </summary>
        public IReadOnlyList<Achievement> LastUnlockedAchievements { get; private set; } = Array.Empty<Achievement>();

        /// <summary>今のラン (終わったあとはそのラン) がデイリーか。次のランを始めるまで変わらない。
        /// Session.DailyChallengeMode は終わると false に戻るので、保存やリザルトの判定にはこちらを使う。Swift: lastRunWasDaily</summary>
        public bool IsDailyRun { get; private set; }

        // MARK: - 依存 (App が Configure で注入)
        private Conductor _conductor;
        private AudioDirector _audio;
        private PlayerState _player;
        private RankingStore _ranking;
        private DailyChallengeStore _dailyChallenge;
        private AnalyticsService _analytics;
        private HapticsService _haptics; // 振動 (B-2)。null なら何もしない

        // MARK: - 内部状態
        private Phase _phase = Phase.Idle;
        private Phase _phaseBeforePause;                             // Pause 前のフェーズ (Playing/StartCountdown) を Resume で復元
        private int _startCountdownRemaining;                        // ゲーム開始カウントダウン残り (Pause 中も保持)
        private double _startCountdownBpm;                           // GO! 到達時に Conductor.ChangeBPM へ渡す BPM (Swift: startBGM(bpm:))
        private Coroutine _startCountdownCoroutine;                  // 実時間 1.0s 間隔の開始カウントダウン (Swift: gameStartCountdownTimer)
        private bool _resultPersisted;                              // このランのスコア送信/自己ベスト更新が済んだか (二重送信防止)
        private bool _firstMoveLogged;                              // このランの最初の 1 手を計測したか (Swift: hasLoggedFirstMove)
        private bool _glowAwarded;                                 // このランの残光付与が済んだか (通貨二重付与防止、EndGame が万一二重呼び出しされた場合の保険)
        private int _turnBeats = GameConfig.TurnCountdownBeats;     // 1 ターンの拍数 (デバッグで可変)
        // 開始/再開の直後に発火する「拍0」を1回だけ吸収するフラグ。Conductor.StartSong は
        // _dspSongStart = dspTime + 0.1s で拍0を約0.1秒後に発火させるため、これを吸収しないと再開直後に
        // TurnCountdown が即減り、現ターンの可動窓が不当に削られる (最悪、再開直後に即時間切れ死)。
        // Swift の BeatEngine.resume は lastBeatTime をリセットし最初の減算を丸1拍後にする — それに揃える。
        private bool _suppressNextBeatDecrement;
        private bool _startMusicAtGo; // 次の GO! で曲を頭から鳴らすか (ランの最初の階だけ。次の階からは鳴らし続ける)

        /// <summary>Phase 5b: レリック #16 刻の猶予 (TurnCountdownBonus) を加算した実効ターン拍数 (§2.4)。
        /// Relics.None (=0) のときは _turnBeats と同値 = 既存挙動と完全一致。</summary>
        private int EffectiveTurnBeats => _turnBeats + (Session?.Relics.TurnCountdownBonus ?? 0);

        /// <summary>Phase 5b: レリック #15 加速の証 (BpmMultiplierBonus) を乗算した実効BPM (§2.4)。
        /// Core は値の保持のみで、乗算は Runtime (ここ) が行う。Relics.None (=0.0) なら恒等。</summary>
        private double ApplyRelicBpm(double bpm) =>
            bpm * (1.0 + (Session != null ? Session.Relics.BpmMultiplierBonus : 0.0));

        // ---- Phase 5a: レリックドラフト内部状態 ----
        // GameSession と同じ「IRandomSource 既定値 = new SystemRandomSource() (時刻シード)」の
        // 作法に合わせ、GameSession 同様に StartNewRun のたびに新規インスタンスを持たせる
        // (GameController は GameSession 生成時も rng を明示注入していないため、ここでも揃える)。
        private RelicDraftService _relicDraftService;
        private readonly List<string> _ownedRelicIds = new List<string>(); // ラン限りの所持レリックID (§9未決事項1)

        // ドラフト (階層クリア報酬) で取得したレリック数。MaxRelicsPerRun 上限判定はこれを使う。
        // _ownedRelicIds.Count とは意図的に別管理: スターターパーク (§3.2「ドラフト消費なしで付与」) は
        // _ownedRelicIds には入るが本カウントには入らないため、上限枠を圧迫しない。
        // これを混同すると、スターターパーク装備 + 毎階層ドラフトで序盤に上限到達し、
        // 深淵ルートの Rare+ 確定報酬まで無言で不発になる (2026-07-04 /review-full C3/G1)。
        private int _draftAcquiredCount;

        private float _runStartRealtime;                            // Swift: gameStartTime
        private float _floorStartRealtime;                          // Swift: floorStartTime (Phase 3 の計装用)
        private const float GameOverOverlaySeconds = 1.5f;          // Swift: asyncAfter(.now() + 1.5)
        // Swift: AchievementManager.achievementsKey。internal: AchievementScreen (Phase 2.5, 実績一覧画面) が
        // 同一書式 (enum 名 CSV) で読むために同アセンブリ内へ公開する (定数複製禁止のため widen のみ)。
        internal const string UnlockedAchievementsKey = "unlockedAchievements";

        /// <summary>
        /// App の Awake から呼ぶ依存注入。Conductor.OnBeat の購読もここで 1 回だけ行う。
        /// </summary>
        public void Configure(Conductor conductor, AudioDirector audio, PlayerState player, RankingStore ranking,
            DailyChallengeStore dailyChallenge, AnalyticsService analytics, HapticsService haptics = null)
        {
            if (_conductor != null) _conductor.OnBeat -= HandleBeat; // 再 Configure 安全
            _conductor = conductor;
            _audio = audio;
            _player = player;
            _ranking = ranking;
            _dailyChallenge = dailyChallenge;
            _analytics = analytics;
            _haptics = haptics;
            _conductor.OnBeat += HandleBeat;
        }

        private void OnDestroy()
        {
            if (_conductor != null) _conductor.OnBeat -= HandleBeat;
        }

        // MARK: - Game Control (固定契約)

        /// <summary>
        /// 新しいランを開始。リトライも本メソッドの再呼び出しで成立する
        /// (GameSession を作り直し、Conductor / BGM も張り直すため)。
        /// Swift: startGame(aiLevel:)
        /// </summary>
        public void StartNewRun(CharacterType c, AILevel lvl, int startFloor = 1)
        {
            StopAllCoroutines(); // 前ランのオーバーレイ遅延などを破棄

            _turnBeats = GameConfig.TurnCountdownBeats;
            bool skipCountdown = false;
            double bpmOverride = 0;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Swift: #if DEBUG の debug* 設定を反映。
            // 差分: Swift は debugAILevel が常に引数を上書きするが、Unity では
            //       呼び出し側 (デバッグ UI) が明示的に渡す設計とし、暗黙上書きしない。
            if (_player != null)
            {
                if (startFloor == 1 && _player.DebugStartFloor > 1) startFloor = _player.DebugStartFloor;
                if (_player.DebugBPMOverride > 0) bpmOverride = _player.DebugBPMOverride;
                _turnBeats = Mathf.Clamp(_player.DebugTurnCountdownBeats, 1, 10); // Swift: setTurnCountdownBeats のクランプ
                skipCountdown = _player.DebugSkipStartCountdown;
            }
#endif

            // デイリーの CharacterLock 指定キャラは、所有していなくてもその日の挑戦では一時的に使える。
            // (課金キャラ (魔法使い/エルフ/ナイト) 固定の日を無課金プレイヤーもクリア可能にするため。
            //  デイリーシード=チャレンジ内容は不変・永続解放もしない=このランのみの一時付与。
            //  旧配信 Swift 版は所有ゲートのままなので Unity の意図的改善、unity/PARITY_GAPS.md §A に記録)。
            CharacterType runCharacter = c;
            if (_dailyChallenge != null && _dailyChallenge.PendingChallenge != null)
            {
                foreach (var cond in _dailyChallenge.PendingChallenge.Conditions)
                {
                    if (cond.Kind == ChallengeConditionKind.CharacterLock)
                    {
                        runCharacter = cond.Character;
                        break;
                    }
                }
            }

            // ルール本体は GameSession に委譲 (配置・特殊ルール・消失マスまで全部)
            Session = new GameSession(Character.GetCharacter(runCharacter), lvl);

            // デイリーチャレンジ: pending challenge があれば適用 (Swift: startGame 内の
            // `if let pending = DailyChallengeService.shared.pendingChallenge` 分岐)。
            // StartGame() を呼ぶ「前」に DailyChallengeMode/Conditions を設定しておくことで、
            // StartGame() 内部の特殊ルール計算 (GameSession.cs) が「startFloor 上書き後」の
            // 階層を使うようになる (Core 側の適用順序も Swift に合わせて修正済み)。
            // 差分: Swift の「pendingChallenge が無ければ dailyChallengeMode を見て再適用」分岐は、
            //       Unity では Session を毎回新規生成する (dailyChallengeMode が前ランから持ち越されない)
            //       ため到達不能であり、意図的に移植していない。
            if (_dailyChallenge != null && _dailyChallenge.PendingChallenge != null)
            {
                var pending = _dailyChallenge.PendingChallenge;
                _dailyChallenge.PendingChallenge = null;
                Session.DailyChallengeMode = true;
                Session.DailyChallengeConditions = pending.Conditions;
            }
            IsDailyRun = Session.DailyChallengeMode;

            // Phase 5a: レリック状態は完全にラン限り。前ランの所持レリック/ドラフトサービスを
            // 持ち越さない (§9未決事項1: 永続要素はスターターパークのみ、5aはスコープ外)。
            // Phase 5c: この reset を Session.StartGame() より前へ移動した (旧: StartGame の後)。
            // 理由: 直後の ApplyStarterPerk() が _ownedRelicIds に加える内容を、この Clear() が
            // 後から上書きしてしまう順序ミスを避けるため。GameController 自身のローカル状態リセットで
            // あり Session.StartGame の実行結果には依存しないため、移動しても既存挙動
            // (レリックなしランでの動作) に影響はない。
            _relicDraftService = new RelicDraftService();
            _ownedRelicIds.Clear();
            _draftAcquiredCount = 0;
            CurrentDraftCandidates = Array.Empty<RelicDefinition>();
            IsRelicDraftPending = false;

            // Phase 5c: スターターパーク (§3.2) の自動適用。Session.StartGame() より前に呼ぶ必要がある —
            // #10 護りの起点 (MinStartDistance) 等、Relics の値を GameSession.StartGame() 内の
            // 初期配置ロジックが直接参照するため (GameSession.cs 参照)、StartGame の後に適用すると
            // 1階層目だけ効果が反映されない事故になる。ChooseRelic (階層クリア後のみ呼ばれる) では
            // この問題が起きないが、「ラン開始時装備」であるスターターパークはここを踏む必要がある。
            ApplyStarterPerk();

            Session.StartGame(startFloor);

            // ラン計測の初期化 (Swift: gameStartTime / floorStartTime / elapsedSeconds / nearMissDistance)
            _runStartRealtime = Time.realtimeSinceStartup;
            _floorStartRealtime = _runStartRealtime;
            ElapsedSeconds = 0;
            NearMissDistance = 0;
            LastTimingGrade = null;
            IsFloorClearPending = false;
            IsInvisible = false; // 前ランの透明化表示フラグを持ち越さない
            ShowEnemyWhiff = false; // 前ランの空振り表示を持ち越さない (Swift: startGame の showEnemyWhiff = false)

            // Phase 5c: 分岐ルート/ボスパターンの状態も完全にラン限りで持ち越さない。
            IsRouteChoicePending = false;
            _pendingRouteChoice = RouteChoice.Safe;
            _lastBroadcastBossPattern = null;
            _lastBroadcastBossFloor = -1;

            TurnCountdown = _turnBeats;
            _resultPersisted = false; // 新しいランのスコア送信/自己ベスト更新をまた許可する
            _glowAwarded = false;     // 新しいランの残光付与をまた許可する
            _firstMoveLogged = false;
            if (_player != null && !_player.HasPlayedFirstGame)
            {
                _player.HasPlayedFirstGame = true; // 次にチュートリアルを閉じても、そのままゲームへは進まない
                _player.Save();
            }
            LastUnlockedAchievements = Array.Empty<Achievement>(); // 前ランのポップアップ対象を持ち越さない

            // --- 音 → 状態 → 通知 の順 (Swift: startGame と同順) ---
            _audio.PlaySfx("game_start");                    // Swift: playSoundEffect(.gameStart)
            // 曲は開始カウントのあと、拍の頭と同時に頭から鳴らす (StartBeatClock)。それまでは前の曲を止めておく (Swift 998fd33)
            _audio.StopBgm();
            _audio.PrepareGameMusic(Session.CurrentFloor);
            _startMusicAtGo = true;

            // Phase 5b: #15 加速の証 (BpmMultiplierBonus)。通常はラン開始時点で Relics.None のため恒等だが、
            // Phase 5c: 上の ApplyStarterPerk() でスターターパークが装備されていれば既にこの時点で
            // Relics へ適用済みのため、そのボーナス (#15 が装備された場合) も自然に反映される。
            // デバッグ上書き (bpmOverride) はレリック乗算の対象外 (デバッグ値が最優先)。
            double bpm = bpmOverride > 0 ? bpmOverride : ApplyRelicBpm(Floor.CalculateBPM(Session.CurrentFloor));

            if (Session.IsBossFloor)
            {
                OnBossWarning?.Invoke(); // Swift: showBossWarning (2秒消去は UI 側)
                _audio.PlaySfx("sfx_boss");
            }

            BeginStartCountdown(bpm, skipCountdown, GameConfig.GameStartCountdownBeats);

            _analytics.LogGameStarted(Session.CurrentFloor, Session.DailyChallengeMode,
                Session.CurrentCharacter.Type.RawValue());
            OnStateChanged?.Invoke();
        }

        /// <summary>
        /// リザルトの「もう一回」。持ち主が選んでいるキャラと難易度で、1 階から普通のランを始める。
        /// Swift: GameView の onPlayAgain → startGame(aiLevel: selectedAILevel) (キャラは PlayerViewModel の選択)。
        /// 終わったランの Session から引き継がない: デイリーで貸した未購入のキャラや、強制された難易度が普通のランに漏れるため。
        /// </summary>
        public void RetryRun()
        {
            StartNewRun(_player.SelectedCharacter, _player.SelectedAILevel);
        }

        /// <summary>
        /// Phase 5c: スターターパーク (docs/unity-phase5-roguelike-design.md §3.2) をラン開始時に
        /// 自動適用する。MetaShopScreen で装備された、残光で解放済みの Common/Uncommon レリックを
        /// 1つだけ「ドラフト消費なしで」Session.Relics へ適用する (§3.2「ドラフト消費なしで
        /// 付与される点が通常レリックと異なる」)。ChooseRelic メソッドと同じ
        /// 「ApplyTo(Session.Relics) + _ownedRelicIds.Add」の適用経路を踏襲する。
        /// 呼び出し側 (StartNewRun) の制約: _ownedRelicIds リセット後・Session.StartGame() 呼び出し
        /// 「前」に呼ぶこと (理由は StartNewRun 内のコメント参照)。
        /// デイリーチャレンジ中は公平性のため適用しない (レリックドラフト/分岐ルートと同じ扱い、§4)。
        /// </summary>
        private void ApplyStarterPerk()
        {
            if (_player == null) return;
            if (Session.DailyChallengeMode) return;

            string relicId = _player.StarterPerkRelicId;
            if (string.IsNullOrEmpty(relicId)) return;
            if (!_player.IsRelicUnlocked(relicId)) return; // 解放取り消し等への防御 (二重チェック)

            RelicDefinition? def = RelicCatalog.Find(relicId);
            if (def == null) return;
            // §3.2: Rare以上は対象外 (MetaShopScreen 側でも同条件で選択肢を絞っているが、
            // PlayerPrefs の直接改変等に備えてここでも二重に防御する)。
            if (def.Value.Rarity > RelicRarity.Uncommon) return;

            // キャラ限定効果のレリック (例: #1 影の軽業=ThiefRescue は盗賊専用) を装備キャラが満たさない場合は
            // 100%無効なので適用スキップ (ドラフトのハード除外と対称、Fable指摘)。
            // 注: floor限定 (RequiresFog/RequiresDisappear) はスターターパークがラン全体装備で後の階層で
            // 有効化するため、ここでは除外しない (floor1 基準で弾くと霧/消失レリックが永久に効かなくなる)。
            CharacterType character = Session.CurrentCharacter.Type;
            RelicTag tags = def.Value.Tags;
            if ((tags & RelicTag.ThiefRescue) != 0 && character != CharacterType.Thief) return;
            if ((tags & RelicTag.HardAICounter) != 0 && character == CharacterType.Wizard) return;
            if (relicId == RelicCatalog.HeartboundPactId && character == CharacterType.Elf) return;

            def.Value.ApplyTo(Session.Relics);
            _ownedRelicIds.Add(relicId);
        }

        /// <summary>
        /// 移動先を予約する (実行は次の締切拍で同時移動)。Swift: selectMove(to:)
        /// タイミング判定は Conductor の拍位相から取り、コンボ更新は GameSession が行う。
        /// 判定と JUST の音は、そのターンの最初の選択だけ (Swift 97b9aa4 の isFirstSelectionThisTurn)。
        /// </summary>
        public MoveRequestResult RequestMove(int position)
        {
            if (_phase != Phase.Playing) return MoveRequestResult.Ignored; // 開始カウント中は StartCountdown なのでここで落ちる
            if (Session == null || Session.Status != GameStatus.Playing) return MoveRequestResult.Ignored;

            bool isFirstSelectionThisTurn = Session.PendingPlayerMove == null;
            TimingGrade grade = _conductor.TimingGradeNow();
            if (!Session.SelectMove(position, grade))
            {
                _haptics?.Impact(HapticStyle.Rigid); // Swift: GridCellView 動けないマス = rigid
                OnUnavailableCellTapped?.Invoke(position);
                return MoveRequestResult.Unavailable;
            }
            _haptics?.Impact(HapticStyle.Medium); // Swift: GridCellView 押せるマス = medium

            if (!_firstMoveLogged)
            {
                _firstMoveLogged = true;
                _analytics.LogFirstMove(Session.CurrentFloor, Time.realtimeSinceStartup - _runStartRealtime);
            }

            if (isFirstSelectionThisTurn)
            {
                LastTimingGrade = grade; // 表示の 0.8 秒後リセットは UI 側の責務
                if (grade == TimingGrade.Just) _audio.PlaySfx("sfx_just");
            }
            OnStateChanged?.Invoke();
            return isFirstSelectionThisTurn ? MoveRequestResult.Selected : MoveRequestResult.Reselected;
        }

        /// <summary>スキル発動。Swift: activateSkill() (音 → Session の順を保持)</summary>
        public void ActivateSkill()
        {
            if (Session == null || Session.Status != GameStatus.Playing) return;
            if (Session.RemainingSkillUses <= 0) return;

            _audio.PlaySfx("skill"); // Swift はガード通過後・効果適用前に効果音
            Session.ActivateSkill();
            OnStateChanged?.Invoke();
        }

        /// <summary>敵タップ = 拘束スキル (エルフ)。Swift: bindEnemy()</summary>
        public void TapEnemy()
        {
            if (Session == null || Session.Status != GameStatus.Playing) return;

            // 拘束できるのは、エルフの拘束スキルか、レリック #17 心話の絆 (非エルフでも発動) のチャージがあるとき
            if (!Session.CanBindEnemy)
            {
                // 拘束もできず動けもしない鬼のマス。隣の鬼は「動けるマス」なので知らせない (Swift: GridCellView の canMoveHere)
                if (_phase == Phase.Playing)
                {
                    if (!Session.GetAvailableMoves().Contains(Session.EnemyPosition))
                    {
                        _haptics?.Impact(HapticStyle.Rigid);
                        OnUnavailableCellTapped?.Invoke(Session.EnemyPosition);
                    }
                    else
                    {
                        _haptics?.Impact(HapticStyle.Medium); // 隣の鬼のマスは Swift では「押せるマス」(medium)
                    }
                }
                return;
            }

            _audio.PlaySfx("skill");
            _haptics?.Impact(HapticStyle.Medium);
            Session.BindEnemy();
            OnStateChanged?.Invoke();
        }

        /// <summary>
        /// Phase 5a: レリックドラフト候補から1つを確定する。Swift正本には対応なし。
        /// UI (RelicDraftScreen 相当のオーバーレイ) の1/2/3キー・カードタップの両方から呼ばれる。
        /// 候補外の ID (二重タップ等での不正な呼び出し) は無視する。
        /// </summary>
        public void ChooseRelic(string relicId)
        {
            if (!IsRelicDraftPending) return;

            RelicDefinition? chosen = null;
            foreach (var def in CurrentDraftCandidates)
            {
                if (def.Id == relicId) { chosen = def; break; }
            }
            if (chosen == null) return;

            chosen.Value.ApplyTo(Session.Relics);
            _ownedRelicIds.Add(relicId);
            _draftAcquiredCount++; // ドラフト取得のみ上限にカウント (スターターパークは含めない)

            IsRelicDraftPending = false;
            CurrentDraftCandidates = Array.Empty<RelicDefinition>();
            OnRelicChosen?.Invoke();
            OnStateChanged?.Invoke();
        }

        /// <summary>
        /// Phase 5c: 分岐ルート選択を確定する (§4)。Swift正本には対応なし。
        /// 選択は「次の AdvanceToNextFloor が NextFloor(choice) へ渡す」ことで、その1階層限定で
        /// 実効AIレベル+特殊ルールの前倒しに反映される (Core: RouteFloorOverride)。
        /// 深淵ルートは残光ボーナス付与 + 直後のドラフトに Rare 以上を1枠確定で含める (§4「深淵の報酬側」)。
        /// UI (RouteChoiceScreen 相当のオーバーレイ) の 1/2 キー・カードタップの両方から呼ばれる。
        /// </summary>
        public void ChooseRoute(RouteChoice choice)
        {
            if (!IsRouteChoicePending) return;

            _pendingRouteChoice = choice;
            IsRouteChoicePending = false;

            if (choice == RouteChoice.Abyss)
            {
                // 残光ボーナス (§4)。_player は Configure で注入済みだが防御的に null 条件で呼ぶ。
                _player?.AddMetaCurrency(AbyssGlowBonus);
            }

            // ルート確定後に初めてドラフト候補を生成する (Abyss の Rare+ 確定枠を反映するため、
            // FloorCleared 時点ではなくここまで遅延させている)。
            OfferRelicDraft(guaranteeRarePlus: choice == RouteChoice.Abyss);

            OnRouteChosen?.Invoke();
            OnStateChanged?.Invoke();
        }

        /// <summary>
        /// Phase 5a/5c: 階層クリア確定後のレリックドラフト候補を生成し、条件を満たせば提示状態にする。
        /// RouteChoice を提示しない階層 (Floor&lt;6/デイリー) では FloorCleared から直接、提示する階層では
        /// ChooseRoute から呼ばれる (§6.3 の順序)。デイリー中の無効化・DraftInterval/上限判定・
        /// #18 蒐集家の目の候補数+1 は既存 (Phase 5a/5b) と同一ロジック。
        /// </summary>
        /// <param name="guaranteeRarePlus">深淵ルート報酬 (§4): 候補に Rare 以上が1枠も無ければ差し替える。</param>
        private void OfferRelicDraft(bool guaranteeRarePlus)
        {
            if (Session.DailyChallengeMode) return; // 二重防御 (呼び出し側でも判定済み)
            if (Session.CurrentFloor >= GameConfig.MaxFloors) return; // 最終階のあとは次の階が無く、選んでも使えない
            // 上限判定はドラフト取得数のみ (スターターパークは枠を消費しない §3.2)。ここは従来通り
            // 「直前にクリアした階層」(Session.CurrentFloor) を渡す — RelicConfig.ShouldOfferDraft の
            // clearedFloor 契約と一致させる (RELIC_COHERENCE_AUDIT.md §4 は floor 引数の基準を混同しない
            // よう注意喚起している)。
            if (!RelicConfig.ShouldOfferDraft(Session.CurrentFloor, _draftAcquiredCount)) return;

            int draftCount = Session.Relics.DraftCandidateBonusFloorsRemaining > 0 ? 4 : 3;
            // RELIC_COHERENCE_AUDIT.md §2-J/§4: 重み付け・RequiresFog/RequiresDisappear のハード除外は
            // 「クリア済み階層」ではなく「次に入る階層」を基準にする必要がある。深淵ルート
            // (_pendingRouteChoice == Abyss) は次階層の特殊ルールを1段階前倒しするため、その前倒しを
            // 反映した実効値を ResolveDraftFloor で解決する。
            int draftFloor = ResolveDraftFloor(Session.CurrentFloor + 1, _pendingRouteChoice);
            // #18 蒐集家の目は「以後3階層、候補数3→4」の効果。これが最後のドラフト
            // (取得後に上限到達で以後ドラフトが提示されない) なら効果が100%空振りするため、
            // Legendary 枠を無駄にしないよう候補から除外する。EnsureRarePlusSlot 経由でも同様に除外。
            bool excludeCollectorsEye = _draftAcquiredCount >= RelicConfig.MaxRelicsPerRun - 1;
            var candidates = _relicDraftService.DraftCandidates(
                _ownedRelicIds,
                Session.CurrentCharacter.Type,
                count: draftCount,
                selectedAI: Session.SelectedAILevel,
                floor: draftFloor,
                excludeId: excludeCollectorsEye ? RelicCatalog.CollectorsEyeId : null);
            if (Session.Relics.DraftCandidateBonusFloorsRemaining > 0)
            {
                Session.Relics.DraftCandidateBonusFloorsRemaining--;
            }

            if (guaranteeRarePlus && candidates.Count > 0)
            {
                EnsureRarePlusSlot(candidates, draftFloor, Session.SelectedAILevel);
            }

            if (candidates.Count > 0)
            {
                CurrentDraftCandidates = candidates;
                IsRelicDraftPending = true;
                OnRelicDraftOffered?.Invoke();
            }
            // candidates.Count == 0 (プール完全枯渇) はドラフト非提示のまま次階層へ進む。
        }

        /// <summary>
        /// レリックドラフトの重み付け・フィルタ (RelicDraftService.ComputeWeight の RequiresFog/
        /// RequiresDisappear ハード除外) に渡す floor 値を解決する (RELIC_COHERENCE_AUDIT.md §2-J)。
        /// nextFloor (次に入る階層) の自然な特殊ルールに、深淵ルートの1段階前倒し
        /// (RouteFloorOverride.ApplyToSpecialRule) を適用したうえで、Core側シグネチャ
        /// (DraftCandidates の floor:int) を変えずに渡せるよう、前倒し後のルールに対応する
        /// 代表階層 (各ルールの開始階層) へ変換する。前倒しが効かない場合は nextFloor をそのまま返す。
        /// </summary>
        private static int ResolveDraftFloor(int nextFloor, RouteChoice pendingRoute)
        {
            SpecialRule natural = Floor.GetSpecialRule(nextFloor);
            SpecialRule effective = RouteFloorOverride.For(pendingRoute).ApplyToSpecialRule(natural);
            if (effective == natural) return nextFloor;

            switch (effective)
            {
                case SpecialRule.Fog: return GameConfig.FogStartFloor;
                case SpecialRule.Disappear: return GameConfig.DisappearStartFloor;
                case SpecialRule.FogDisappear: return GameConfig.CombinedRulesStartFloor;
                default: return nextFloor;
            }
        }

        /// <summary>
        /// 深淵ルート報酬 (§4): 候補に Rare 以上が1枠も無ければ、RelicCatalog から未所持・未提示の
        /// Rare 以上を引いて最低レアリティのスロットへ差し替える。RelicDraftService に Rare+ 確定オプションが
        /// 無いため Runtime 側で実装する (Core は非改変)。差し替え候補が無ければ何もしない (正直な縮退)。
        /// §2.2 原則5 (魔法使いは HardAICounter を絶対に見せない) はここでも尊重する。
        /// </summary>
        private void EnsureRarePlusSlot(List<RelicDefinition> candidates, int draftFloor, AILevel selectedAI)
        {
            foreach (var c in candidates)
            {
                if (c.Rarity >= RelicRarity.Rare) return; // 既に Rare+ を含む
            }

            var ownedCounts = new Dictionary<string, int>();
            foreach (var id in _ownedRelicIds)
            {
                ownedCounts[id] = ownedCounts.TryGetValue(id, out var c) ? c + 1 : 1;
            }

            CharacterType character = Session.CurrentCharacter.Type;
            // 最後のドラフトでは #18 蒐集家の目 (効果が以後のドラフト前提) を確定枠からも除外する。
            bool excludeCollectorsEye = _draftAcquiredCount >= RelicConfig.MaxRelicsPerRun - 1;
            var pool = new List<RelicDefinition>();
            foreach (var def in RelicCatalog.All)
            {
                if (def.Rarity < RelicRarity.Rare) continue;
                if (excludeCollectorsEye && def.Id == RelicCatalog.CollectorsEyeId) continue;
                int owned = ownedCounts.TryGetValue(def.Id, out var oc) ? oc : 0;
                if (owned >= def.StackLimit) continue;

                bool alreadyOffered = false;
                foreach (var c in candidates)
                {
                    if (c.Id == def.Id) { alreadyOffered = true; break; }
                }
                if (alreadyOffered) continue;

                // 通常ドラフトと同じ文脈ハード除外を尊重する (ThiefRescue×非盗賊 / #17×エルフ / #9×Easy /
                // RequiresFog/Disappear の階層除外 / 魔法使い×HardAICounter)。これが無いと「絶対に出ない
                // はずの死にレリック」を確定枠が注入できてしまう (RELIC_COHERENCE_AUDIT 同型のバイパス)。
                if (!RelicDraftService.IsEligible(def, character, selectedAI, draftFloor)) continue;

                pool.Add(def);
            }
            if (pool.Count == 0) return; // 差し替えられる Rare+ が尽きている場合は諦める

            // ドラフトと同じ IRandomSource 経由で選ぶ (デイリーのシード再現性を保つ。旧: UnityEngine.Random 直呼び)。
            var replacement = _relicDraftService.PickOne(pool);
            int replaceIdx = 0;
            for (int i = 1; i < candidates.Count; i++)
            {
                if (candidates[i].Rarity < candidates[replaceIdx].Rarity) replaceIdx = i;
            }
            candidates[replaceIdx] = replacement;
        }

        /// <summary>
        /// 次の階へ進む。階層クリア画面の「スタート」ボタンか、1.2 秒後の自動 (GameScreen) から呼ぶ
        /// (Swift: viewModel.nextFloor()。97b9aa4 で自動でも進むようになった)。二重に呼ばれても 1 階しか進まない。
        /// </summary>
        public void AdvanceToNextFloor()
        {
            if (!IsFloorClearPending) return;
            // Phase 5c: ルート選択が済むまで次階層へ進ませない (§6.3 の順序:
            // FloorCleared → RouteChoice → RelicDraft → AdvanceToNextFloor 解禁)。
            // RelicDraft ゲートの手前に挿入する。
            if (IsRouteChoicePending) return;
            // Phase 5a: レリック選択が済むまで次階層へ進ませない。
            if (IsRelicDraftPending) return;
            IsFloorClearPending = false;
            ShowEnemyWhiff = false; // Swift: nextFloor() の showEnemyWhiff = false

            // Phase 5c: 選んだルートを「その1階層限定」で Core へ渡す。既定 Safe なら従来挙動。
            var advance = Session.NextFloor(_pendingRouteChoice);
            _pendingRouteChoice = RouteChoice.Safe; // 消費したら次回に持ち越さない (Core も同様に自動クリア)
            if (advance == FloorAdvanceResult.GameWon)
            {
                EndGame(won: true);
                return;
            }

            _floorStartRealtime = Time.realtimeSinceStartup; // Swift: floorStartTime = Date()
            OnFloorAdvanced?.Invoke(Session.CurrentFloor);
            // スキルリセット通知 (Swift: showSkillReset) は UI 側で
            //   Session.CurrentFloor % GameConfig.SkillResetInterval == 1 を見て表示する。

            // Phase 5b: #15 加速の証 (BpmMultiplierBonus) を乗算してから Conductor へ渡す (§2.4)。
            // デバッグ上書き (DebugBPMOverride) はレリック乗算の対象外 (デバッグ値が最優先)。
            double bpm = ApplyRelicBpm(Floor.CalculateBPM(Session.CurrentFloor));
            bool skipCountdown = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_player != null)
            {
                if (_player.DebugBPMOverride > 0) bpm = _player.DebugBPMOverride;
                _turnBeats = Mathf.Clamp(_player.DebugTurnCountdownBeats, 1, 10); // Swift: nextFloor() 内の setTurnCountdownBeats 相当 (階層跨ぎでも再適用、GameViewModel.swift:782-784)
                skipCountdown = _player.DebugSkipStartCountdown;
            }
#endif

            _audio.ContinueGameMusic(Session.CurrentFloor, bpm);

            if (Session.IsBossFloor)
            {
                OnBossWarning?.Invoke();
                _audio.PlaySfx("sfx_boss");
            }

            BeginStartCountdown(bpm, skipCountdown, GameConfig.FloorTransitionCountdownBeats);
            OnStateChanged?.Invoke();
        }

        /// <summary>
        /// 一時停止。Swift: pauseGame() (GameViewModel.swift:967-971) はガード無しで常時呼べるが、
        /// Unity 版は状態機械の都合上 Playing / StartCountdown 中のみ許可する。
        /// FloorClear / GameOverDelay 中のポーズは複雑さに対して価値が低いため未対応 (現状維持)。
        /// </summary>
        public void PauseGame()
        {
            if (_phase != Phase.Playing && _phase != Phase.StartCountdown) return;

            if (_phase == Phase.StartCountdown && _startCountdownCoroutine != null)
            {
                StopCoroutine(_startCountdownCoroutine);
                _startCountdownCoroutine = null;
            }

            _phaseBeforePause = _phase;
            Session.Status = GameStatus.Paused; // Swift: gameStatus = .paused
            _phase = Phase.Paused;
            _conductor.StopSong(); // Conductor に pause API が無いため停止 (StartCountdown 中は元々未起動)
            _audio.PauseBgm();     // Swift: pauseBGMMusic()
            OnStateChanged?.Invoke();
        }

        // 裏に回ったせいで止めたか (手で止めたときと区別する。Swift: AudioManager.didEnterBackground / willEnterForeground)
        private bool _pausedByBackground;

        /// <summary>アプリが裏に回った / 戻った。OnApplicationFocus は通知センターでも呼ばれるので使わない。</summary>
        private void OnApplicationPause(bool paused) => HandleAppBackgrounded(paused);

        /// <summary>
        /// 裏に回ったら (遊び中・開始カウント中なら) 一時停止にし、戻ったら止めたものだけ再開する。
        /// 手で止めていたときは戻っても止まったまま。
        /// </summary>
        public void HandleAppBackgrounded(bool backgrounded)
        {
            if (backgrounded)
            {
                if (_phase != Phase.Playing && _phase != Phase.StartCountdown) return;
                PauseGame();
                _pausedByBackground = _phase == Phase.Paused;
            }
            else if (_pausedByBackground)
            {
                _pausedByBackground = false;
                ResumeGame();
            }
        }

        public void ResumeGame()
        {
            if (_phase != Phase.Paused) return;
            Session.Status = GameStatus.Playing;
            _audio.ResumeBgm();

            if (_phaseBeforePause == Phase.StartCountdown)
            {
                // 開始カウントダウンの途中で一時停止していた場合は残りカウントから再開する
                // (Conductor は StartCountdown 中は未起動のため StartSong 不要)。
                _phase = Phase.StartCountdown;
                _startCountdownCoroutine = StartCoroutine(RunStartCountdown());
            }
            else
            {
                _phase = Phase.Playing;
                // 差分: Swift は BeatEngine を途中位相から再開する (BeatEngine.swift:144-153。
                //       pause()/resume() は turnCountdown に触れない) が、Conductor は再スタートのみ
                //       サポートするため拍サイクル (位相) はリセットされる。ただし TurnCountdown
                //       (残りターン締切) 自体は保持する — ポーズ連打で締切を無限に引き延ばせる穴を
                //       防ぐため、満タンには戻さない。
                // StartSong 直後の拍0を1回吸収し、最初の減算を丸1拍後にする (Swift の resume 相当)。
                _suppressNextBeatDecrement = true;
                _conductor.StartSong(_audio.NextMusicBeatDspTime()); // 曲の続きの拍に合わせる
            }
            OnStateChanged?.Invoke();
        }

        /// <summary>
        /// ホームへ戻る。Swift: resetGame() 相当 + メニュー BGM 再生。
        /// 画面遷移 (Router.Show(Home)) は UI 側の責務 (本クラスは UI 非依存)。
        /// </summary>
        public void QuitToHome()
        {
            StopAllCoroutines();
            _startCountdownCoroutine = null;
            _phase = Phase.Idle;
            IsGameStartCountdownActive = false;
            IsFloorClearPending = false;
            // Phase 5c: 分岐ルート/ボスパターンの pending・スナップショットもホーム帰還時にリセット。
            IsRouteChoicePending = false;
            _pendingRouteChoice = RouteChoice.Safe;
            _lastBroadcastBossPattern = null;
            _lastBroadcastBossFloor = -1;
            LastTimingGrade = null;
            ShowEnemyWhiff = false; // StopAllCoroutines で解除コルーチンも止まるので、ここで戻す
            TurnCountdown = _turnBeats;

            if (Session != null) Session.Status = GameStatus.Idle; // Swift: gameStatus = .idle

            _conductor.StopSong(); // Swift: stopBGM (メトロノーム)
            _audio.StopBgm();      // Swift: stopBGMMusic
            _audio.PlayMenuBgm();  // ホーム画面 BGM (HomeScreen 側の再呼び出しは同一 BGM ガードで無害)
            OnStateChanged?.Invoke();
        }

        // MARK: - Start Countdown (3→2→1→GO)

        /// <summary>
        /// ゲーム開始 / 階層開始カウントダウンを開始する。
        /// Swift (GameViewModel.swift:363-400): 独立 Timer で実時間 1.0 秒固定間隔。BPM に連動しない。
        /// Conductor (拍クロック) は GO! に到達するまで起動しない (Swift が BGM を completion 後に
        /// 鳴らし始めるのと同じ順序、RunStartCountdown 参照)。
        /// </summary>
        private void BeginStartCountdown(double bpm, bool skipCountdown, int beats)
        {
            if (_startCountdownCoroutine != null)
            {
                StopCoroutine(_startCountdownCoroutine);
                _startCountdownCoroutine = null;
            }

            _startCountdownBpm = bpm;
            TurnCountdown = EffectiveTurnBeats; // Swift: resetTurnCountdown() + Phase 5b #16 刻の猶予
            // Conductor は開始の約 0.1 秒後に拍 0 を出す。それを数えず、最初の減算を丸 1 拍後にする (Swift の BeatEngine の最初の拍は 1 拍後)
            _suppressNextBeatDecrement = true;

            if (skipCountdown)
            {
                // Swift: startGameStartCountdown の #if DEBUG 早期 return (completion() を同期的に呼ぶ)
                IsGameStartCountdownActive = false;
                _phase = Phase.Playing;
                StartBeatClock();
                OnGameStarted?.Invoke();
                RaiseBossPatternIfChanged(); // Phase 5c: ボス階なら最初のパターンをテレグラフ通知
                return;
            }

            _startCountdownRemaining = beats;
            IsGameStartCountdownActive = true;
            _phase = Phase.StartCountdown;
            _startCountdownCoroutine = StartCoroutine(RunStartCountdown());
        }

        /// <summary>
        /// 拍クロックを始める。ランの最初の階なら、曲も拍 0 と同時に頭から鳴らす (Swift: startBGM + startGameMusicFromTop)。
        /// 2 階からは曲が鳴り続けているので、曲の次の拍を拍 0 にする (最大 1 拍待つ。拍 0 は数えないので、最初のターンは短くならない)。
        /// </summary>
        private void StartBeatClock()
        {
            _conductor.ChangeBPM(_startCountdownBpm, _startMusicAtGo ? null : _audio.NextMusicBeatDspTime());
            if (!_startMusicAtGo) return;
            _startMusicAtGo = false;
            _audio.StartGameMusicFromTop(Session.CurrentFloor, _startCountdownBpm, _conductor.SongStartDspTime);
        }

        /// <summary>
        /// 実時間 1.0 秒固定間隔のカウントダウン本体。Swift: Timer.scheduledTimer(withTimeInterval: 1.0, ...)。
        /// Pause 中に停止された場合、Resume で残りカウント (_startCountdownRemaining) からそのまま
        /// 再起動される (BeginStartCountdown を経由しない、PauseGame/ResumeGame 参照)。
        /// </summary>
        private IEnumerator RunStartCountdown()
        {
            while (_startCountdownRemaining > 0)
            {
                OnCountdownTick?.Invoke(_startCountdownRemaining); // 3, 2, 1 の表示 (Swift: gameStartCountdown)
                yield return new WaitForSeconds(1f);
                _startCountdownRemaining--;
                _haptics?.Impact(HapticStyle.Heavy); // Swift: 開始カウントダウンの 1 秒ごと = heavy
            }

            // GO! → プレイ開始。カウントの終わりと同時に入力を受け付ける (GO! の 0.5 秒は画面の表示だけ。Swift 97b9aa4)。
            // 拍クロックはここで初めて起動する (Swift: completion() 内の startBGM(bpm:))。
            IsGameStartCountdownActive = false;
            _phase = Phase.Playing;
            OnCountdownTick?.Invoke(0);
            TurnCountdown = EffectiveTurnBeats; // Phase 5b #16 刻の猶予
            StartBeatClock();
            OnGameStarted?.Invoke();
            RaiseBossPatternIfChanged(); // Phase 5c: ボス階なら最初のパターンをテレグラフ通知
            _startCountdownCoroutine = null;

            OnStateChanged?.Invoke();
        }

        /// <summary>鬼がさっきまで自分のいたマスに入ったら near_miss 音と空振り表示 (Swift: showEnemyWhiff)。拘束中など鬼が動いていないときは出さない。</summary>
        private void TriggerEnemyWhiffIfNeeded(int previousPlayerPosition, int previousEnemyPosition)
        {
            if (!CharacterFace.IsEnemyWhiff(previousPlayerPosition, previousEnemyPosition, Session.EnemyPosition)) return;
            _audio.PlaySfx("sfx_near_miss");
            ShowEnemyWhiff = true;
            StartCoroutine(ClearEnemyWhiffAfterDelay());
        }

        /// <summary>空振りの表示を enemyWhiffDisplaySeconds 後に解除し、盤面の顔を戻す (Swift: asyncAfter 相当)。</summary>
        private IEnumerator ClearEnemyWhiffAfterDelay()
        {
            yield return new WaitForSeconds((float)GameConfig.EnemyWhiffDisplaySeconds);
            ShowEnemyWhiff = false;
            OnStateChanged?.Invoke();
        }

        /// <summary>透明化の視覚フラグを invisibilityDuration 後に解除 (Swift: asyncAfter 相当)。</summary>
        private IEnumerator ClearInvisibleAfterDelay()
        {
            yield return new WaitForSeconds((float)GameConfig.InvisibilityDuration);
            IsInvisible = false;
            OnStateChanged?.Invoke();
        }

        // MARK: - Beat Handling (Swift: BeatEngine.onBeat → onTurnDeadline)

        private void HandleBeat(int beat)
        {
            switch (_phase)
            {
                case Phase.Playing:
                    // 開始/再開の直後に発火する拍0を1回だけ吸収 (最初の減算を丸1拍後にする)。
                    if (_suppressNextBeatDecrement) { _suppressNextBeatDecrement = false; break; }

                    // Swift: onBeat() — turnCountdown を減らし、0 でアクセント音 + 締切処理
                    TurnCountdown--;
                    bool isDeadline = TurnCountdown <= 0;
                    _audio.PlayCountdownTick(isDeadline);
                    _haptics?.Impact(isDeadline ? HapticStyle.Heavy : HapticStyle.Light); // Swift: BeatEngine.onBeat
                    if (isDeadline)
                    {
                        if (Session.IsWaitingForFirstMove && Session.PendingPlayerMove == null)
                        {
                            // 階の最初の 1 手は、タップされるまで待つ。拍は鳴り続け、カウントは満タンに戻る (Swift: onTurnDeadline の早期 return)
                            TurnCountdown = EffectiveTurnBeats;
                        }
                        else
                        {
                            ResolveTurnNow();
                        }
                    }
                    OnStateChanged?.Invoke(); // カウントダウン表示 / 盤面の再描画
                    break;

                default:
                    // Idle / StartCountdown / Paused / FloorClear / GameOverDelay / Finished 中の拍は無視。
                    // StartCountdown は Conductor 未起動 (BeginStartCountdown 参照) のためそもそも発火しないが、
                    // 専用コルーチン (RunStartCountdown) が実時間 1.0 秒間隔で処理するため二重に受けない。
                    // (Swift では pauseBGM でメトロノーム自体を止めていたのと等価)
                    break;
            }
        }

        /// <summary>
        /// 透明化スキルが「衝突を吸収した直後」だけ true になる視覚フラグ。
        /// Swift: GameViewModel.isInvisible (衝突吸収時に ON → invisibilityDuration 後に OFF)。
        /// Core は吸収を TurnResult.Continued に畳むため、SkillUsageCount の増分で検知する。
        /// GameScreen のスキルボタン ON バッジが参照する。
        /// </summary>
        public bool IsInvisible { get; private set; }

        /// <summary>
        /// 鬼が、さっきまでプレイヤーが居たマスに飛び込んで空振りした直後だけ true (盤面の顔: 鬼は転ぶ・自分は喜ぶ)。
        /// Swift: GameViewModel.showEnemyWhiff (enemyWhiffDisplaySeconds 後に false)。
        /// </summary>
        public bool ShowEnemyWhiff { get; private set; }

        /// <summary>締切拍のターン解決。ルールは GameSession.ResolveTurn が全て担う。</summary>
        private void ResolveTurnNow()
        {
            int previousPlayerPosition = Session.PlayerPosition;
            int previousEnemyPosition = Session.EnemyPosition;
            int skillUsesBefore = Session.SkillUsageCount;
            bool playerMoves = Session.PendingPlayerMove != null; // 未選択のまま続くのは、序盤の足踏みだけ
            var result = Session.ResolveTurn();

            // 透明化の衝突吸収検知: 透明化キャラで Continued かつスキル消費が増えた = 吸収発生
            // (Swift: GameViewModel.swift:261-267 の isInvisible=true → asyncAfter(invisibilityDuration) で false)
            if (result == TurnResult.Continued
                && Session.Skill.Type == SkillType.Invisible
                && Session.SkillUsageCount > skillUsesBefore)
            {
                IsInvisible = true;
                StartCoroutine(ClearInvisibleAfterDelay());
            }

            switch (result)
            {
                case TurnResult.Continued:
                    if (playerMoves) _audio.PlaySfx("move"); // 足踏みのときは鳴らさない (Swift: !isGraceIdle)
                    // ニアミス: 鬼がさっきまで自分のいたマスに入った (Swift: showEnemyWhiff)。
                    // 鬼が動いていない (拘束中など) ときは空振りにしない (Swift と同じ条件)。
                    TriggerEnemyWhiffIfNeeded(previousPlayerPosition, previousEnemyPosition);
                    TurnCountdown = EffectiveTurnBeats; // Swift: onBeat 側の turnCountdown リセット相当 + Phase 5b #16 刻の猶予
                    OnTurnResolved?.Invoke(result);
                    // Phase 5c: ボス階内で 2 ターンごとにパターンが切り替わる (Core が _bossPatternTurnCounter を
                    // ResolveTurn 内で加算済み)。切り替わったターンに次パターンをテレグラフ通知する (§5.2)。
                    RaiseBossPatternIfChanged();
                    break;

                case TurnResult.FloorCleared:
                    _audio.PlaySfx("move");
                    // Swift (GameViewModel.swift:349-356) はクリア判定より前に空振りを判定するので、クリアのターンでも出る。
                    TriggerEnemyWhiffIfNeeded(previousPlayerPosition, previousEnemyPosition);
                    _phase = Phase.FloorClear; // 以後の拍は無視 (Swift: pauseBGM でメトロノーム停止)
                    IsFloorClearPending = true;

                    // Phase 5c: 順序 FloorCleared → RouteChoice → RelicDraft → Advance (§6.3)。
                    // 分岐ルート提示条件を満たす階層 (Floor 6 以降・非デイリー) では、まず RouteChoice を
                    // pending にし、ドラフト候補生成は ChooseRoute まで遅延させる (深淵ルートの Rare+ 確定枠を
                    // 反映するため)。条件を満たさない階層 (Floor<6/デイリー) は従来どおり即ドラフト提示。
                    //
                    // デイリーチャレンジ中は分岐ルート/ドラフトとも無効化する (§4/§8: 同一日替わりシードに
                    // 挑む全プレイヤー間の公平性を優先)。
                    if (ShouldOfferRouteChoice())
                    {
                        _pendingRouteChoice = RouteChoice.Safe; // 選択されるまでの既定
                        IsRouteChoicePending = true;
                        OnRouteChoiceOffered?.Invoke();
                    }
                    else
                    {
                        _pendingRouteChoice = RouteChoice.Safe;
                        // Floor<6/デイリーではルート選択がないため確定 Rare+ 枠なし (guaranteeRarePlus=false)。
                        OfferRelicDraft(guaranteeRarePlus: false);
                    }

                    _audio.PlaySfx("floor_clear"); // Swift: playSoundEffect(.floorClear)
                    OnTurnResolved?.Invoke(result);
                    _analytics.LogFloorCleared(Session.CurrentFloor,
                        Time.realtimeSinceStartup - _floorStartRealtime);
                    break;

                case TurnResult.Defeated:
                    // Swift (GameViewModel.swift:252) は位置更新直後・衝突判定前に move 音を鳴らすため、
                    // 移動自体は成立した上での衝突死でも move 音が鳴る。無効手/消失マス/時間切れによる
                    // 敗北は移動が成立していない (PlayerPosition 未更新) ため move 音は鳴らさない。
                    // GameSession.ResolveTurn は理由を DefeatReason だけでは区別できないため、
                    // PlayerPosition の変化有無で「移動成立後の衝突死」かどうかを判定する
                    // (GetAvailableMoves は現在地を候補から除外するため、移動成立時は必ず位置が変わる)。
                    if (Session.PlayerPosition != previousPlayerPosition)
                    {
                        _audio.PlaySfx("move");
                    }
                    if ((Session.LastDefeatReason ?? DefeatReason.CaughtByEnemy) == DefeatReason.CaughtByEnemy)
                    {
                        _audio.PlaySfx("sfx_eaten"); // 捕まった時の食べられ音
                    }
                    OnTurnResolved?.Invoke(result);
                    HandleDefeat(Session.LastDefeatReason ?? DefeatReason.CaughtByEnemy);
                    break;
            }
        }

        /// <summary>Phase 5c: 分岐ルート選択を提示すべき階層か (§4)。
        /// デイリーチャレンジ中は公平性のため常に false。
        /// 深淵ルートの主報酬は「Rare+ 確定ドラフト」なので、ドラフトが実際に発生し得ない状況
        /// (レリック未解放 / ドラフト上限到達 / 最終階クリアで次階層が無い) では提示しない —
        /// これをしないと UI が「Rare+ 確定」を約束しながらリスクだけ課す片務契約になる (Fable指摘)。</summary>
        private bool ShouldOfferRouteChoice()
        {
            return !Session.DailyChallengeMode
                && Session.CurrentFloor >= RouteChoiceStartFloor
                && Session.CurrentFloor < GameConfig.MaxFloors                 // 最終階クリア後はルート先(次階層)が無い
                && RelicConfig.ShouldOfferDraft(Session.CurrentFloor, _draftAcquiredCount); // ドラフトが実際に出る時のみ
        }

        /// <summary>
        /// Phase 5c: ボス階でパターンが変わったら OnBossPatternChanged を発火する (§5.2)。
        /// ボス階進入時の最初のパターン (Pursuit) も 1 回通知する (floor が変われば強制再通知)。
        /// 非ボス階ではスナップショットをリセットするだけで発火しない。
        /// </summary>
        private void RaiseBossPatternIfChanged()
        {
            if (Session == null || !Session.IsBossFloor)
            {
                _lastBroadcastBossPattern = null;
                _lastBroadcastBossFloor = -1;
                return;
            }

            BossPattern current = Session.CurrentBossPattern;
            if (_lastBroadcastBossFloor == Session.CurrentFloor
                && _lastBroadcastBossPattern == current) return;

            _lastBroadcastBossPattern = current;
            _lastBroadcastBossFloor = Session.CurrentFloor;
            OnBossPatternChanged?.Invoke(current);
        }

        // MARK: - Game Over / End Game

        /// <summary>
        /// 敗北演出: OnGameOver でオーバーレイ表示 → 1.5 秒後に EndGame。
        /// Swift: showGameOverOverlay = true → asyncAfter(1.5) { endGame(.lose) }
        /// (Swift の pauseBGM はメトロノームのみ停止で楽曲は流れ続ける。Unity 版も
        ///  フェーズゲートで拍処理だけ止め、BGM は EndGame まで流れ続ける = 同挙動)
        /// </summary>
        private void HandleDefeat(DefeatReason reason)
        {
            // PLAUSIBLE fix: スコア送信/自己ベスト更新は 1.5 秒のオーバーレイ演出を待たずに即時実行する。
            // 演出中に画面遷移やアプリ終了があっても記録が消えないようにするため
            // (演出・BGM 切替等の「見た目」だけを FinalizeDefeatAfterDelay 側に残す)。
            PersistRunResult();

            _phase = Phase.GameOverDelay;
            OnGameOver?.Invoke(reason);
            StartCoroutine(FinalizeDefeatAfterDelay());
        }

        private IEnumerator FinalizeDefeatAfterDelay()
        {
            yield return new WaitForSeconds(GameOverOverlaySeconds);
            EndGame(won: false);
        }

        /// <summary>
        /// ランの結果の永続化のみを行う。普通のランはスコア送信 (RankingStore・世界ランキング) + 自己ベスト更新 (PlayerState)、
        /// デイリーは「本日は挑戦済み」の記録だけ。
        /// Swift: endGame(result:) の該当箇所 (markCompleted / RankingService.submitScore / updateHighestFloor)。
        /// 敗北は HandleDefeat から即時に呼ばれ、勝利は EndGame から直接呼ばれる。
        /// 1 ラン 1 回のみ実行 (二重送信防止、_resultPersisted は StartNewRun でリセット)。
        /// </summary>
        private void PersistRunResult()
        {
            if (_resultPersisted) return;
            _resultPersisted = true;

            int floor = Session.CurrentFloor;

            // デイリーは 1 回挑戦したら完了 (勝敗は問わない)。途中の階 (5〜40 階) から始まることがあるので、
            // 普通の記録 (手元と世界のランキング・自己ベスト・盗賊の解放) には入れない。Swift: 97b9aa4 の `!wasDaily`
            if (IsDailyRun)
            {
                _dailyChallenge?.MarkCompleted(floor);
                return;
            }

            string characterId = Session.CurrentCharacter.Type.RawValue();
            _ranking.SubmitScore(floor, characterId);

            // 世界ランキング (Firestore): 自己ベスト更新時のみ送信する (update ルールが floor>=既存の
            // 単調増加を要求するため、非ベストの送信は 403 になる)。_player.HighestFloor はこの時点では
            // まだ「今回より前」の自己ベストを保持している (直後の UpdateHighestFloor で更新される) ため、
            // この判定はこの行の位置 (UpdateHighestFloor より前) に依存する — 並び替え禁止。
            if (App.I != null && App.I.OnlineRanking != null && floor > _player.HighestFloor)
            {
                App.I.OnlineRanking.SubmitScore(floor, characterId);
            }

            _player.UpdateHighestFloor(floor);
            // TODO(Phase 3): GameCenterService.submitScore 相当。
        }

        /// <summary>ラン終了処理。Swift: endGame(result:) と同順 (計測確定 → 音 → 永続化 → 実績)。</summary>
        private void EndGame(bool won)
        {
            // 1) 計測の確定 (Swift: elapsedSeconds / nearMissDistance)
            ElapsedSeconds = Time.realtimeSinceStartup - _runStartRealtime;
            NearMissDistance = Session.CurrentNearMissDistance;

            // Swift: logGameOverShown は .lose のみ (勝利時は送らない、Swift正本のガードに合わせる)。
            if (!won)
            {
                _analytics.LogGameOverShown(
                    Session.CurrentFloor,
                    MapDefeatReason(Session.LastDefeatReason ?? DefeatReason.CaughtByEnemy),
                    NearMissDistance,
                    ElapsedSeconds);
            }

            // 2) 状態確定 (Session.Status は GameSession / NextFloor が設定済み)
            _phase = Phase.Finished;

            // 3) 音 (Swift: stopBGM → stopBGMMusic → リザルト BGM)
            _conductor.StopSong();
            _audio.StopBgm();
            if (won)
            {
                _audio.PlayResultBgm(won: true);
            }
            else
            {
                // 旧 gameover 効果音は廃止 (新ジングル bgm_gameover と sfx_eaten に役割を移した)
                _audio.PlayResultBgm(won: false);
            }

            Session.DailyChallengeMode = false; // Swift: dailyChallengeMode = false。以後の判定は IsDailyRun を使う

            // 4) 記録の保存: スコア送信 + 自己ベスト更新、デイリーは完了の記録 (敗北は HandleDefeat で即時実行済み。
            //    PersistRunResult 内の _resultPersisted ガードにより二重送信はしない)
            PersistRunResult();

            // Phase 5b: 残光 (メタ進行通貨) 付与 (docs/unity-phase5-roguelike-design.md §3.1、[要検証・仮の式])。
            // Swift正本には対応なし (Unity固有拡張)。消費導線 (MetaShopScreen、§3.2) は Phase 5c で追加済み
            // (PlayerState.TryUnlockRelic / SetStarterPerk)。
            // スコア送信 (PersistRunResult) と同じく 1 ラン 1 回のみ。通貨のため二重付与を明示ガード。
            if (!_glowAwarded)
            {
                _glowAwarded = true;
                int glowEarned = MetaProgressionCalculator.CalculateGlow(Session.CurrentFloor, won,
                    dailyChallengeCompleted: won && IsDailyRun); // デイリーの上乗せは勝ったときだけ (負けて完了しても付けない)
                _player.AddMetaCurrency(glowEarned);
            }

            // 5) 実績チェック（勝利・敗北の両方）。Swift: GameViewModel.swift の AchievementManager.checkAchievements
            //    (sharp-sagan 97b9aa4)。負けたときも、その階までにクリアした分で判定する。
            //    デイリーは途中階スタート (5〜40 階) があり「階層30をクリアした」などが成り立たないので判定しない
            //    (Swift の `!wasDaily` と同じ)。LastUnlockedAchievements はラン開始時に空にしてあるので、
            //    デイリーのリザルトに前のランのポップアップは出ない。
            //    スキルは 10 階ごとに回数が戻るので SkillUsageCount でなくラン通しの SkillUsedThisRun を渡す。
            //    新規解除は LastUnlockedAchievements に控え、ResultScreen がポップアップ演出を出す (Phase 2.5)。
            if (!IsDailyRun)
            {
                double currentBPM = Floor.CalculateBPM(Session.CurrentFloor);
                var unlocked = AchievementChecker.CheckAchievements(Session.CurrentFloor, Session.SkillUsedThisRun, currentBPM, gameWon: won);
                PersistUnlockedAchievements(unlocked);
            }

            // 6) 通知 — 勝利時は OnGameOver を発火しない (Swift 同様、UI は Status == Win を見て
            //    リザルトへ遷移する)。敗北時の OnGameOver は HandleDefeat で発火済み。
            OnStateChanged?.Invoke();
        }

        /// <summary>
        /// Unity の DefeatReason (CaughtByEnemy/TimeOut の 2 値) を Swift 正本の
        /// AnalyticsDefeatReason (trap/timeout/enemy/fall/unknown) 相当の小文字文字列へマップする。
        /// Unity 側に trap/fall に対応する敗因が存在しないため、対応がない case は unknown に落とす。
        /// </summary>
        private static string MapDefeatReason(DefeatReason reason)
        {
            switch (reason)
            {
                case DefeatReason.CaughtByEnemy: return "enemy";
                case DefeatReason.TimeOut: return "timeout";
                default: return "unknown";
            }
        }

        /// <summary>
        /// 実績解除の記録を PlayerPrefs へ永続化する (Swift: AchievementManager.unlock/saveAchievements)。
        /// 解除済み実績との和集合をとって保存するため、二度目以降の呼び出しでも既存の解除は失われない。
        /// 併せて「今回のランで初めて解除された」実績を LastUnlockedAchievements に控える
        /// (Swift の AchievementManager が初回のみポップアップ表示するのと同じ判定を、ここで
        /// 「保存前の解除済み集合に含まれていなかったか」で代替する)。
        /// </summary>
        private void PersistUnlockedAchievements(HashSet<Achievement> achievements)
        {
            string existingRaw = PlayerPrefs.GetString(UnlockedAchievementsKey, "");
            var existing = new HashSet<string>(existingRaw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));

            var newlyUnlocked = new List<Achievement>();
            foreach (var a in achievements)
            {
                if (!existing.Contains(a.ToString())) newlyUnlocked.Add(a);
            }
            LastUnlockedAchievements = newlyUnlocked;
            // Swift: AchievementManager.unlock が解除のたびに playSoundEffect(.skill)。Swift の checkAchievements は endGame
            // (負けは 1.5 秒の演出のあと) で呼ばれ、Unity の EndGame も同じ時機なので、ここで 1 ラン 1 回鳴らす (eaten とは 1.5 秒離れる)。
            if (newlyUnlocked.Count > 0) _audio.PlaySfx("skill");

            var merged = new HashSet<string>(existing);
            foreach (var a in achievements) merged.Add(a.ToString());

            PlayerPrefs.SetString(UnlockedAchievementsKey, string.Join(",", merged));
            PlayerPrefs.Save();
        }
    }
}
