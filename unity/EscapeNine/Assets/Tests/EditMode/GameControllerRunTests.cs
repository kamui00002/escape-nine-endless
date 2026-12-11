// GameControllerRunTests.cs
// GameController (Swift: GameViewModel の endGame / startGame) を EditMode で直接動かすテスト。
// ルール本体は Core のテストで見るので、ここでは「ランの終わりに何を保存するか」などの結線を見る。
//
// EditMode なのでコルーチンは最初の yield までしか進まない。開始カウントは debugSkipStartCountdown で飛ばし、
// 拍と 1.5 秒の演出の先は private メソッドを reflection で呼ぶ。
// 分析は AnalyticsService が Edit モードでは送らない (本番の PostHog に混ざらない)。App.I が無いので世界ランキングにも送らない。

using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using EscapeNine.Core;
using EscapeNine.Runtime;
using EscapeNine.Runtime.Analytics;
using EscapeNine.Runtime.Haptics;
using EscapeNine.Runtime.UI;

namespace EscapeNine.Tests.EditMode
{
    public class GameControllerRunTests
    {
        private GameObject _go;
        private GameController _game;
        private PlayerState _player;
        private RankingStore _ranking;
        private DailyChallengeStore _daily;
        private List<HapticStyle> _haptics;

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteAll();
            _player = new PlayerState { DebugSkipStartCountdown = true, IsBgmEnabled = false, IsSfxEnabled = false };
            _player.Save();
            _ranking = new RankingStore();
            _daily = new DailyChallengeStore();
            _haptics = new List<HapticStyle>();

            _go = new GameObject("GameControllerRunTests");
            var audio = _go.AddComponent<AudioDirector>();
            audio.Init(_player);
            var conductor = _go.AddComponent<Conductor>();
            Call(conductor, "Awake"); // EditMode では AddComponent しても Awake が呼ばれない
            _game = _go.AddComponent<GameController>();
            _game.Configure(conductor, audio, _player, _ranking, _daily, _go.AddComponent<AnalyticsService>(),
                new HapticsService(() => _player.HapticsEnabled, _haptics.Add));
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_go);
            PlayerPrefs.DeleteAll();
        }

        private static object Call(object target, string method, params object[] args)
        {
            var m = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(m, $"{target.GetType().Name}.{method} が無い");
            return m.Invoke(target, args);
        }

        private void StartDaily(params ChallengeCondition[] conditions)
        {
            _daily.PendingChallenge = new DailyChallenge(_daily.TodaysChallenge.Date, new List<ChallengeCondition>(conditions));
            _game.StartNewRun(_player.SelectedCharacter, _player.SelectedAILevel);
            Assert.IsTrue(_game.Session.DailyChallengeMode, "前提: デイリーのラン");
        }

        /// <summary>移動先を選ばずに締切を迎えて負ける (時間切れ)。1.5 秒の演出の手前まで。</summary>
        private void LoseByTimeOut()
        {
            _game.Session.PendingPlayerMove = null;
            Call(_game, "ResolveTurnNow");
            Assert.AreEqual(GameStatus.Lose, _game.Session.Status, "前提: 時間切れで負け");
        }

        /// <summary>100 階をクリアして勝つ。</summary>
        private void WinAtLastFloor()
        {
            var s = _game.Session;
            s.CurrentFloor = GameConfig.MaxFloors;
            s.TurnCount = s.MaxTurns - 1;
            s.DisappearedCells.Clear();
            s.PlayerPosition = 1;
            s.EnemyPosition = 9;
            s.PendingPlayerMove = 2;
            Call(_game, "ResolveTurnNow");
            Assert.IsTrue(_game.IsFloorClearPending, "前提: 階層クリア");
            if (_game.IsRelicDraftPending) _game.ChooseRelic(_game.CurrentDraftCandidates[0].Id);
            _game.AdvanceToNextFloor();
            Assert.AreEqual(GameStatus.Win, s.Status, "前提: 勝ち");
        }

        // MARK: - 普通のラン

        [Test]
        public void NormalRun_Defeat_SavesRecordsImmediately()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy, 12);
            LoseByTimeOut(); // 1.5 秒の演出を待たずに保存する

            Assert.AreEqual(12, new PlayerState().HighestFloor);
            Assert.AreEqual(12, new RankingStore().GetTopScore());
            Assert.IsTrue(new PlayerState().IsCharacterUnlocked(CharacterType.Thief));
            Assert.IsFalse(new DailyChallengeStore().TodaysChallenge.IsCompleted);
        }

        [Test]
        public void NormalRun_Win_SavesFloor100()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy, 99);
            WinAtLastFloor();

            Assert.AreEqual(100, _game.Session.CurrentFloor);
            Assert.AreEqual(100, PlayerPrefs.GetInt("highestFloor"), "自己ベストが 101 で保存されない");
            Assert.AreEqual(100, new RankingStore().GetTopScore(), "手元のランキングが 101 で保存されない");
        }

        // MARK: - 最初の 1 手を待つ・足踏み (Swift 97b9aa4: isWaitingForFirstMove / isGraceIdle)

        /// <summary>拍を n 回進める (Conductor.OnBeat の代わり)。</summary>
        private void Beats(int n)
        {
            for (int i = 0; i < n; i++) Call(_game, "HandleBeat", i);
        }

        /// <summary>開始直後の 1 拍は減らさない (吸収される) ので、先に流しておく。</summary>
        private void StartAndAbsorbFirstBeat(int floor)
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard, floor);
            _game.Session.PlayerPosition = 1;
            _game.Session.EnemyPosition = 9;
            Beats(1);
            Assert.AreEqual(GameConfig.TurnCountdownBeats, _game.TurnCountdown, "前提: 最初の拍では減らない");
        }

        [TestCase(1)]
        [TestCase(4)]
        public void FirstMove_IsWaitedFor(int floor)
        {
            StartAndAbsorbFirstBeat(floor);
            var s = _game.Session;
            int planned = s.PlannedEnemyMove;

            Beats(GameConfig.TurnCountdownBeats * 4);
            Assert.AreEqual(GameStatus.Playing, s.Status, "最初の 1 手は、何拍でも待つ");
            Assert.AreEqual(9, s.EnemyPosition, "待っている間は鬼も動かない");
            Assert.AreEqual(planned, s.PlannedEnemyMove, "待っている間に予告は変わらない");
            Assert.AreEqual(GameConfig.TurnCountdownBeats, _game.TurnCountdown, "カウントは満タンに戻る");

            Beats(1);
            Assert.AreEqual(GameConfig.TurnCountdownBeats - 1, _game.TurnCountdown, "待っている間も拍は進む");
            _game.RequestMove(2);
            Beats(GameConfig.TurnCountdownBeats - 1);
            Assert.AreEqual(2, s.PlayerPosition, "選んだら、次の締切で動く");
            Assert.AreEqual(1, s.TurnCount);
        }

        [Test]
        public void AfterFirstMove_Floor4TimesOut_Floor1Idles()
        {
            StartAndAbsorbFirstBeat(4);
            _game.RequestMove(2);
            Beats(GameConfig.TurnCountdownBeats);
            Beats(GameConfig.TurnCountdownBeats);
            Assert.AreEqual(DefeatReason.TimeOut, _game.Session.LastDefeatReason, "4 階: 2 手目からは時間切れで負け");

            StartAndAbsorbFirstBeat(1);
            _game.RequestMove(2);
            Beats(GameConfig.TurnCountdownBeats);
            int enemy = _game.Session.EnemyPosition;
            Assert.AreEqual(1, _game.Session.TurnCount);
            _game.Session.PlayerPosition = enemy == 9 ? 1 : 10 - enemy; // 次の一手で捕まらない離れたマスへ
            Beats(GameConfig.TurnCountdownBeats);
            Assert.AreEqual(GameStatus.Playing, _game.Session.Status, "1 階: 足踏み");
            Assert.AreEqual(1, _game.Session.TurnCount, "足踏みのターンは数えない");
            Assert.AreNotEqual(enemy, _game.Session.EnemyPosition, "鬼は動く");
        }

        [Test]
        public void EnemyWhiff_ShowsOnTheTurnThatClearsTheFloor()
        {
            // Swift (GameViewModel.swift:349-356): 空振りはクリア判定より前なので、クリアになるターンでも出る
            StartAndAbsorbFirstBeat(1);
            var s = _game.Session;
            int planned = s.PlannedEnemyMove;
            Assert.IsTrue(planned == 6 || planned == 8, "前提: 鬼 9 の一手は 6 か 8");
            s.PlayerPosition = planned;          // 鬼が入ってくるマスにいて
            s.TurnCount = s.MaxTurns - 1;        // このターンでクリアになる
            _game.RequestMove(5);                // 5 へ逃げると、鬼は空振りする
            Call(_game, "ResolveTurnNow");
            Assert.IsTrue(_game.IsFloorClearPending, "前提: このターンで階クリア");
            Assert.AreEqual(planned, s.EnemyPosition, "前提: 鬼は予告どおり動いた");
            Assert.IsTrue(_game.ShowEnemyWhiff, "クリアのターンでも空振りが出る");
        }

        // MARK: - 開始カウント (Swift 97b9aa4: GO! は表示だけ・2 階からは 1 拍)

        /// <summary>開始カウントを最後まで進める (EditMode ではコルーチンが最初の yield で止まるので、自分で回す)。</summary>
        private List<int> RunStartCountdown()
        {
            var ticks = new List<int>();
            System.Action<int> record = ticks.Add;
            _game.OnCountdownTick += record;
            var routine = (IEnumerator)Call(_game, "RunStartCountdown");
            while (routine.MoveNext()) { }
            _game.OnCountdownTick -= record;
            return ticks;
        }

        /// <summary>今の階をクリアして、クリア表示の状態にする。</summary>
        private void ClearFloorNow()
        {
            var s = _game.Session;
            s.TurnCount = s.MaxTurns - 1;
            s.DisappearedCells.Clear();
            s.PlayerPosition = 1;
            s.EnemyPosition = 9;
            s.PendingPlayerMove = 2;
            Call(_game, "ResolveTurnNow");
            Assert.IsTrue(_game.IsFloorClearPending, "前提: 階層クリア");
        }

        [Test]
        public void StartCountdown_AcceptsInputAtGo()
        {
            _player.DebugSkipStartCountdown = false;
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard);
            _game.Session.PlayerPosition = 1;
            _game.Session.EnemyPosition = 9;
            Assert.IsTrue(_game.IsGameStartCountdownActive);
            Assert.AreEqual(MoveRequestResult.Ignored, _game.RequestMove(2), "カウント中は受け付けない");

            CollectionAssert.AreEqual(new[] { 3, 2, 1, 0 }, RunStartCountdown());
            Assert.IsFalse(_game.IsGameStartCountdownActive, "GO! と同時に終わる");
            Assert.AreEqual(MoveRequestResult.Selected, _game.RequestMove(2), "GO! の表示中も受け付ける");

            Beats(1);
            Assert.AreEqual(GameConfig.TurnCountdownBeats, _game.TurnCountdown, "開始直後の拍では減らさない (最初のターンも丸 3 拍)");
            Beats(1);
            Assert.AreEqual(GameConfig.TurnCountdownBeats - 1, _game.TurnCountdown);
        }

        [Test]
        public void StartCountdown_IsOneFromSecondFloorOfRun()
        {
            _player.DebugSkipStartCountdown = false;
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard);
            RunStartCountdown();
            ClearFloorNow();
            _game.AdvanceToNextFloor();

            Assert.AreEqual(2, _game.Session.CurrentFloor);
            Assert.AreEqual(GameConfig.FloorTransitionCountdownBeats, _game.StartCountdownRemaining);
            CollectionAssert.AreEqual(new[] { 1, 0 }, RunStartCountdown(), "2 階からは 1 だけ数える");
        }

        // MARK: - 振動 (B-2。Swift: HapticsHelper を鳴らす 8 か所のうち GameController 側)

        [Test]
        public void Haptics_StartCountdown_HeavyEachSecond()
        {
            _player.DebugSkipStartCountdown = false;
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard);
            _haptics.Clear();
            RunStartCountdown();
            CollectionAssert.AreEqual(new[] { HapticStyle.Heavy, HapticStyle.Heavy, HapticStyle.Heavy }, _haptics, "最初は 3 回");

            ClearFloorNow();
            _game.AdvanceToNextFloor();
            _haptics.Clear();
            RunStartCountdown();
            CollectionAssert.AreEqual(new[] { HapticStyle.Heavy }, _haptics, "2 階からは 1 回");
        }

        [Test]
        public void Haptics_Beats_LightThenHeavyAtDeadline_AbsorbedBeatIsSilent()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard, 4);
            _game.Session.PlayerPosition = 1;
            _game.Session.EnemyPosition = 9;
            _haptics.Clear();
            Beats(1); // 開始直後の 1 拍は吸収される = 音も振動も無し
            Assert.AreEqual(0, _haptics.Count, "吸収される拍は振動しない");

            Beats(GameConfig.TurnCountdownBeats);
            var expected = new List<HapticStyle>();
            for (int i = 0; i < GameConfig.TurnCountdownBeats - 1; i++) expected.Add(HapticStyle.Light);
            expected.Add(HapticStyle.Heavy);
            CollectionAssert.AreEqual(expected, _haptics, "締切でない拍は light、締切の拍は heavy");
        }

        [Test]
        public void Haptics_TapCells_MediumForAvailable_RigidForUnavailable()
        {
            StartAndAbsorbFirstBeat(1);
            _haptics.Clear();
            Assert.AreEqual(MoveRequestResult.Selected, _game.RequestMove(2));
            Assert.AreEqual(MoveRequestResult.Unavailable, _game.RequestMove(9));
            CollectionAssert.AreEqual(new[] { HapticStyle.Medium, HapticStyle.Rigid }, _haptics);
        }

        [Test]
        public void Haptics_Off_NothingFires()
        {
            _player.HapticsEnabled = false;
            StartAndAbsorbFirstBeat(1);
            _game.RequestMove(2);
            _game.RequestMove(9);
            Beats(GameConfig.TurnCountdownBeats);
            _player.DebugSkipStartCountdown = false;
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard);
            RunStartCountdown();
            Assert.AreEqual(0, _haptics.Count, "設定オフなら何も鳴らさない");
        }

        // MARK: - 裏に回ったら止め、戻っても止まったまま (Swift は戻ると自動で続ける。2026-12-11 持ち主の判断で変更)

        [Test]
        public void Background_WhilePlaying_StaysPausedOnReturn()
        {
            StartAndAbsorbFirstBeat(1);
            _game.HandleAppBackgrounded(true);
            Assert.AreEqual(GameStatus.Paused, _game.Session.Status, "裏に回ったら一時停止");
            _game.HandleAppBackgrounded(false);
            Assert.AreEqual(GameStatus.Paused, _game.Session.Status, "戻っても一時停止のまま (メニューが見える)");
            _game.ResumeGame();
            Assert.AreEqual(GameStatus.Playing, _game.Session.Status, "「再開」で続く");
        }

        [Test]
        public void Background_WhenManuallyPaused_StaysPausedOnReturn()
        {
            StartAndAbsorbFirstBeat(1);
            _game.PauseGame();
            _game.HandleAppBackgrounded(true);
            _game.HandleAppBackgrounded(false);
            Assert.AreEqual(GameStatus.Paused, _game.Session.Status, "手で止めていたなら戻っても止まったまま");
        }

        [Test]
        public void Background_DuringStartCountdown_StaysPausedThenResumesCountdown()
        {
            _player.DebugSkipStartCountdown = false;
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard);
            Assert.IsTrue(_game.IsGameStartCountdownActive, "前提: 開始カウント中");
            _game.HandleAppBackgrounded(true);
            Assert.AreEqual(GameStatus.Paused, _game.Session.Status);
            _game.HandleAppBackgrounded(false);
            Assert.AreEqual(GameStatus.Paused, _game.Session.Status, "戻っても一時停止のまま");
            _game.ResumeGame();
            Assert.AreEqual(GameStatus.Playing, _game.Session.Status, "「再開」でカウントが続く");
            Assert.IsTrue(_game.IsGameStartCountdownActive, "開始カウントのまま");
        }

        // 戻ったあとに拍を進めても、ターンがふつうに進むか (2026-12-11 実機で「戻るとカウントが延々に続く」と報告)

        /// <summary>裏に回して戻り、止まったまま拍が来ても進まないことを見てから「再開」し、再開直後に吸収される 1 拍を流す。</summary>
        private void BackgroundAndReturn()
        {
            int countdown = _game.TurnCountdown;
            int enemy = _game.Session.EnemyPosition;
            _game.HandleAppBackgrounded(true);
            Assert.AreEqual(GameStatus.Paused, _game.Session.Status, "前提: 裏に回ったら一時停止");
            _game.HandleAppBackgrounded(false);
            Beats(GameConfig.TurnCountdownBeats * 2);
            Assert.AreEqual(GameStatus.Paused, _game.Session.Status, "戻っても一時停止のまま");
            Assert.AreEqual(countdown, _game.TurnCountdown, "止まっている間はカウントが進まない");
            Assert.AreEqual(enemy, _game.Session.EnemyPosition, "止まっている間は鬼も動かない");
            _game.ResumeGame(); // メニューの「再開」
            Assert.AreEqual(GameStatus.Playing, _game.Session.Status, "前提: 「再開」で続く");
            Beats(1);
            Assert.AreEqual(countdown, _game.TurnCountdown, "再開直後の 1 拍では減らさない・残りカウントは保つ");
        }

        [Test]
        public void Background_BeforeFirstMove_KeepsWaitingForTheFirstTap()
        {
            StartAndAbsorbFirstBeat(4);
            BackgroundAndReturn();
            var s = _game.Session;

            Beats(GameConfig.TurnCountdownBeats * 3);
            Assert.AreEqual(GameStatus.Playing, s.Status, "最初の 1 手の前なら、戻っても待ち続ける (時間切れにしない)");
            Assert.AreEqual(9, s.EnemyPosition, "待っている間は鬼も動かない");

            _game.RequestMove(2);
            Beats(GameConfig.TurnCountdownBeats);
            Assert.AreEqual(2, s.PlayerPosition, "押せば次の締切で動く");
            Assert.AreEqual(1, s.TurnCount);
        }

        [Test]
        public void Background_AfterFirstMove_Floor4_TimesOut()
        {
            StartAndAbsorbFirstBeat(4);
            _game.RequestMove(2);
            Beats(GameConfig.TurnCountdownBeats);
            Assert.AreEqual(1, _game.Session.TurnCount, "前提: 1 手目は動いた");

            BackgroundAndReturn();
            Beats(GameConfig.TurnCountdownBeats);
            Assert.AreEqual(DefeatReason.TimeOut, _game.Session.LastDefeatReason, "戻ったあと何もしなければ時間切れで負け");
        }

        [Test]
        public void Background_AfterFirstMove_Floor1_EnemyKeepsMoving()
        {
            StartAndAbsorbFirstBeat(1);
            _game.RequestMove(2);
            Beats(GameConfig.TurnCountdownBeats);
            int enemy = _game.Session.EnemyPosition;
            _game.Session.PlayerPosition = enemy == 9 ? 1 : 10 - enemy; // 次の一手で捕まらない離れたマスへ

            BackgroundAndReturn();
            Beats(GameConfig.TurnCountdownBeats);
            Assert.AreEqual(GameStatus.Playing, _game.Session.Status, "1 階: 足踏み");
            Assert.AreNotEqual(enemy, _game.Session.EnemyPosition, "戻ったあとも鬼は動く");
        }

        [Test]
        public void Background_WithPendingMove_ResolvesAfterReturn()
        {
            StartAndAbsorbFirstBeat(4);
            _game.RequestMove(2);
            Beats(1);
            BackgroundAndReturn();
            Beats(GameConfig.TurnCountdownBeats - 1);
            Assert.AreEqual(2, _game.Session.PlayerPosition, "裏に回る前に選んだマスへ、戻ったあとの締切で動く");
            Assert.AreEqual(1, _game.Session.TurnCount);
        }

        [Test]
        public void Haptics_Paused_NothingFires()
        {
            StartAndAbsorbFirstBeat(1);
            _game.PauseGame();
            _haptics.Clear();
            Beats(GameConfig.TurnCountdownBeats * 2);
            _game.RequestMove(2); // 押せるマス
            _game.RequestMove(9); // 動けないマス
            Assert.AreEqual(0, _haptics.Count, "一時停止中は拍も押下も鳴らさない");
        }

        [Test]
        public void Haptics_DuringStartCountdown_BeatsAreSilent()
        {
            _player.DebugSkipStartCountdown = false;
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard);
            _haptics.Clear();
            int before = _haptics.Count;
            Beats(GameConfig.TurnCountdownBeats * 2);
            Assert.AreEqual(before, _haptics.Count, "開始カウント中の拍では鳴らさない");
        }

        [Test]
        public void Haptics_TapEnemy_NotAdjacent_RigidAndUnavailableEvent()
        {
            StartAndAbsorbFirstBeat(1); // プレイヤー 1・鬼 9 (隣でない)。勇者は拘束できない
            var fired = new List<int>();
            _game.OnUnavailableCellTapped += fired.Add;
            _haptics.Clear();
            _game.TapEnemy();
            CollectionAssert.AreEqual(new[] { HapticStyle.Rigid }, _haptics);
            CollectionAssert.AreEqual(new[] { 9 }, fired, "鬼のマスで 1 回だけ発火");
        }

        [Test]
        public void Haptics_TapEnemy_Adjacent_MediumNoUnavailableEvent()
        {
            StartAndAbsorbFirstBeat(1);
            _game.Session.EnemyPosition = 2; // プレイヤー 1 の隣
            var fired = new List<int>();
            _game.OnUnavailableCellTapped += fired.Add;
            _haptics.Clear();
            _game.TapEnemy();
            CollectionAssert.AreEqual(new[] { HapticStyle.Medium }, _haptics);
            Assert.AreEqual(0, fired.Count, "隣の鬼は動けるマスなので知らせない");
        }

        [Test]
        public void Haptics_TapEnemy_Bind_Medium()
        {
            _game.StartNewRun(CharacterType.Elf, AILevel.Hard, 1);
            _game.Session.PlayerPosition = 1;
            _game.Session.EnemyPosition = 9;
            Beats(1);
            Assert.IsTrue(_game.Session.CanBindEnemy, "前提: エルフは拘束できる");
            _haptics.Clear();
            _game.TapEnemy();
            CollectionAssert.AreEqual(new[] { HapticStyle.Medium }, _haptics);
        }

        // MARK: - 曲の始め方と速さ (Swift 998fd33: startGameMusicFromTop / setMusicTempo)

        private AudioDirector Audio => _go.GetComponent<AudioDirector>();
        private Conductor Beat => _go.GetComponent<Conductor>();

        [Test]
        public void Music_StartsFromTopWithFirstBeat_AfterCountdown()
        {
            _player.DebugSkipStartCountdown = false;
            Audio.PlayMenuBgm();
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy);
            Assert.IsNull(Audio.CurrentBgmName, "カウントの間は前の曲を止めて、まだ鳴らさない");

            RunStartCountdown();
            Assert.AreEqual("bgm_early", Audio.CurrentBgmName);
            Assert.AreEqual(Beat.SongStartDspTime, Audio.MusicStartDspTime + AudioDirector.PitchShifterLatency, 1e-6, "聞こえる曲の頭 = 拍 0");
            Assert.Greater(AudioDirector.PitchShifterLatency, 0.0);
            Assert.AreEqual(70.0 / GameConfig.BgmEarlyBaseBPM, Audio.MusicRate, 1e-6);
            Assert.IsTrue(Audio.IsMusicPitchCorrected);
        }

        [Test]
        public void Music_NextFloorKeepsPlaying_AndFollowsConductorBpm()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy, 9);
            double startedAt = Audio.MusicStartDspTime;
            int startCount = Audio.BgmStartCount;
            ClearFloorNow();
            if (_game.IsRouteChoicePending) _game.ChooseRoute(RouteChoice.Safe);
            if (_game.IsRelicDraftPending) _game.ChooseRelic(_game.CurrentDraftCandidates[0].Id);
            _game.Session.Relics.BpmMultiplierBonus = 0.1; // #15 加速の証
            _game.AdvanceToNextFloor();

            Assert.AreEqual(10, _game.Session.CurrentFloor, "前提: 次の階");
            Assert.AreEqual(startedAt, Audio.MusicStartDspTime, "曲は頭に戻さない");
            Assert.AreEqual(startCount, Audio.BgmStartCount, "次の階で AudioSource を鳴らし直さない");
            Assert.AreEqual(Floor.CalculateBPM(10) * 1.1, Beat.bpm, 1e-6, "前提: 拍にもレリックが効いている");
            Assert.AreEqual(Beat.bpm / GameConfig.BgmEarlyBaseBPM, Audio.MusicRate, 1e-6);
        }

        [Test]
        public void Music_SwitchesSongAtFloor51()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy, 50);
            Assert.AreEqual("bgm_early", Audio.CurrentBgmName);
            int startCount = Audio.BgmStartCount;
            ClearFloorNow();
            if (_game.IsRouteChoicePending) _game.ChooseRoute(RouteChoice.Safe);
            if (_game.IsRelicDraftPending) _game.ChooseRelic(_game.CurrentDraftCandidates[0].Id);
            _game.AdvanceToNextFloor();

            Assert.AreEqual("bgm_late", Audio.CurrentBgmName);
            Assert.AreEqual(startCount + 1, Audio.BgmStartCount, "曲が替わる階では鳴らし直す (1 回)");
            Assert.AreEqual(Beat.bpm / GameConfig.BgmLateBaseBPM, Audio.MusicRate, 1e-6);
        }

        [Test]
        public void Music_ReturnsToNormalSpeed_OutsideGame()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy);
            Assert.AreNotEqual(1.0, Audio.MusicRate, "前提: ゲーム中は速さが変わっている");
            Call(_game, "EndGame", false);
            Assert.AreEqual("bgm_gameover", Audio.CurrentBgmName);
            Assert.AreEqual(1.0, Audio.MusicRate);
            Assert.IsFalse(Audio.IsMusicPitchCorrected);

            _game.StartNewRun(CharacterType.Hero, AILevel.Easy);
            _game.QuitToHome();
            Assert.AreEqual("bgm_menu", Audio.CurrentBgmName);
            Assert.AreEqual(1.0, Audio.MusicRate);
            Assert.IsFalse(Audio.IsMusicPitchCorrected);
        }

        [TestCase("bgm_early", GameConfig.BgmEarlyLoopBeats, GameConfig.BgmEarlyBaseBPM)]
        [TestCase("bgm_late", GameConfig.BgmLateLoopBeats, GameConfig.BgmLateBaseBPM)]
        public void GameMusicFile_LoopsOnTheBeat(string name, int beats, double bpm)
        {
            var clip = Resources.Load<AudioClip>("Sounds/BGM/" + name);
            Assert.AreEqual(beats * 60.0 / bpm, (double)clip.samples / clip.frequency, 0.002, "1 周がちょうど拍の数 (ずれると 1 周ごとに拍から離れる)");

            Assert.IsTrue(clip.LoadAudioData());
            var head = new float[clip.frequency / 100 * clip.channels]; // 頭の 10 ms
            clip.GetData(head, 0);
            float peak = 0f;
            foreach (float v in head) peak = Mathf.Max(peak, Mathf.Abs(v));
            Assert.Greater(peak, 0.02f, "頭に無音が無い");
        }

        // MARK: - 初めてのゲームの印と計測 (Swift 97b9aa4: hasPlayedFirstGame / eg_first_move)

        [Test]
        public void StartNewRun_MarksFirstGamePlayed()
        {
            Assert.IsFalse(new PlayerState().HasPlayedFirstGame);
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy);
            Assert.IsTrue(new PlayerState().HasPlayedFirstGame, "始めた時点で保存する");
        }

        [Test]
        public void FirstMove_IsLoggedOncePerRun()
        {
            var logged = new List<IReadOnlyDictionary<string, object>>();
            _go.GetComponent<AnalyticsService>().OnLog += (name, props) =>
            {
                if (name == "eg_first_move") logged.Add(props);
            };

            StartAndAbsorbFirstBeat(4);
            _game.RequestMove(5);
            Assert.AreEqual(0, logged.Count, "受け付けなかったタップは数えない");
            _game.RequestMove(2);
            _game.RequestMove(4);
            Beats(GameConfig.TurnCountdownBeats);
            _game.RequestMove(_game.Session.GetAvailableMoves()[0]);
            Assert.AreEqual(1, logged.Count, "1 ランに 1 回だけ (選び直しと次のターンでは送らない)");
            Assert.AreEqual(4, logged[0]["floor"]);
            Assert.GreaterOrEqual((double)logged[0]["seconds_since_start"], 0.0);

            StartAndAbsorbFirstBeat(1);
            _game.RequestMove(2);
            Assert.AreEqual(2, logged.Count, "次のランではまた 1 回");
            Assert.AreEqual(1, logged[1]["floor"]);
        }

        // MARK: - 階層クリアから次へ (Swift 97b9aa4: 1.2 秒で自動で進む)

        [Test]
        public void FloorClear_AutoAdvanceOnlyForTheClearedFloor()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Hard);
            Assert.IsFalse(_game.IsFloorClearPendingFor(1), "プレイ中は進めない");
            ClearFloorNow();
            Assert.IsTrue(_game.IsFloorClearPendingFor(1));

            _game.AdvanceToNextFloor(); // ボタンで先に進んだ
            Assert.IsFalse(_game.IsFloorClearPendingFor(1), "あとから来た自動の分では進めない");
            _game.AdvanceToNextFloor();
            Assert.AreEqual(2, _game.Session.CurrentFloor, "二重に進まない");

            ClearFloorNow();
            Assert.IsFalse(_game.IsFloorClearPendingFor(1), "前の階の自動の分で、次の階のクリア表示を飛ばさない");
            Assert.IsTrue(_game.IsFloorClearPendingFor(2));

            _game.QuitToHome();
            Assert.IsFalse(_game.IsFloorClearPendingFor(2), "ホームへ戻ったら進めない");
        }

        [Test]
        public void LastFloorClear_DoesNotOfferRelic()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy, 99);
            _game.Session.CurrentFloor = 99;
            ClearFloorNow();
            Assert.IsTrue(_game.IsRouteChoicePending || _game.IsRelicDraftPending, "前提: 99 階なら報酬が出る");

            _game.StartNewRun(CharacterType.Hero, AILevel.Easy, 100);
            ClearFloorNow();
            Assert.IsFalse(_game.IsRelicDraftPending, "次の階が無いので、レリックは選ばせない");
            Assert.IsFalse(_game.IsRouteChoicePending);
        }

        // MARK: - タイミング判定 (Swift 97b9aa4: 選び直しでは判定しない)

        [Test]
        public void Reselect_KeepsFirstTimingGrade()
        {
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy);
            _game.Session.PlayerPosition = 5;
            _game.Session.EnemyPosition = 1;

            Assert.AreEqual(MoveRequestResult.Selected, _game.RequestMove(6));
            var first = _game.LastTimingGrade;
            Assert.IsNotNull(first);

            Assert.AreEqual(MoveRequestResult.Reselected, _game.RequestMove(8), "選び直しでは JUST の音も表示も出さない");
            Assert.AreEqual(8, _game.Session.PendingPlayerMove);
            Assert.AreEqual(first, _game.LastTimingGrade);

            Assert.AreEqual(MoveRequestResult.Unavailable, _game.RequestMove(9), "動けないマス");
            Assert.AreEqual(8, _game.Session.PendingPlayerMove);
        }

        // MARK: - 動けないマスを押したとき (Swift 998fd33: 無反応にせず、マスを揺らす)

        private List<int> RecordUnavailableTaps()
        {
            var tapped = new List<int>();
            _game.OnUnavailableCellTapped += tapped.Add;
            return tapped;
        }

        [Test]
        public void UnavailableCell_NotifiesOnlyWhilePlaying()
        {
            var tapped = RecordUnavailableTaps();
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy);
            _game.Session.PlayerPosition = 5;
            _game.Session.EnemyPosition = 1;

            _game.RequestMove(6); // 動けるマス
            CollectionAssert.IsEmpty(tapped);
            _game.RequestMove(9); // 斜め
            _game.RequestMove(5); // 自分のマス
            CollectionAssert.AreEqual(new[] { 9, 5 }, tapped);

            _game.PauseGame();
            Assert.AreEqual(MoveRequestResult.Ignored, _game.RequestMove(9), "止まっている間は動けないマスの反応も出さない");
            Assert.AreEqual(2, tapped.Count);
        }

        [Test]
        public void EnemyTap_NotifiesOnlyWhenItCannotBindOrMove()
        {
            var tapped = RecordUnavailableTaps();
            _game.StartNewRun(CharacterType.Hero, AILevel.Easy);
            _game.Session.PlayerPosition = 5;

            _game.Session.EnemyPosition = 9; // 離れた鬼
            _game.TapEnemy();
            CollectionAssert.AreEqual(new[] { 9 }, tapped);

            _game.Session.EnemyPosition = 6; // 隣の鬼は「動けるマス」なので揺らさない (Swift: canMoveHere)
            _game.TapEnemy();
            Assert.AreEqual(1, tapped.Count);

            _game.StartNewRun(CharacterType.Elf, AILevel.Easy);
            _game.Session.PlayerPosition = 5;
            _game.Session.EnemyPosition = 9;
            _game.TapEnemy(); // エルフは離れた鬼も拘束できる
            Assert.AreEqual(1, tapped.Count);
            Assert.AreEqual(1, _game.Session.SkillUsageCount, "前提: 拘束した");
        }

        // MARK: - デイリー (Swift 97b9aa4: 通常の記録に入れない・勝敗を問わず 1 回で完了)

        [Test]
        public void Daily_Defeat_DoesNotTouchNormalRecords()
        {
            StartDaily(ChallengeCondition.StartFloor(25));
            LoseByTimeOut();
            Call(_game, "EndGame", false);

            var saved = new PlayerState();
            Assert.AreEqual(0, saved.HighestFloor, "自己ベスト");
            Assert.AreEqual(0, new RankingStore().GetTopScore(), "手元のランキング");
            Assert.IsFalse(saved.IsCharacterUnlocked(CharacterType.Thief), "盗賊の解放");
        }

        [Test]
        public void Daily_Win_DoesNotTouchNormalRecords()
        {
            StartDaily(ChallengeCondition.StartFloor(25));
            WinAtLastFloor();

            Assert.AreEqual(0, new PlayerState().HighestFloor, "自己ベスト");
            Assert.AreEqual(0, new RankingStore().GetTopScore(), "手元のランキング");
            Assert.IsTrue(new DailyChallengeStore().TodaysChallenge.IsCompleted);
        }

        [Test]
        public void Daily_Defeat_CompletesImmediately()
        {
            StartDaily(ChallengeCondition.StartFloor(25));
            LoseByTimeOut(); // EndGame (1.5 秒後) はまだ呼ばれていない

            var saved = new DailyChallengeStore(); // 保存から読み直す
            Assert.IsTrue(saved.TodaysChallenge.IsCompleted, "負けても 1 回で完了");
            Assert.AreEqual(25, saved.TodaysChallenge.AchievedFloor);
            Assert.IsFalse(saved.CanPlayToday);
        }

        [Test]
        public void Daily_GlowBonus_OnlyWhenWon()
        {
            StartDaily(ChallengeCondition.StartFloor(25));
            LoseByTimeOut();
            Call(_game, "EndGame", false);
            Assert.AreEqual(MetaProgressionCalculator.CalculateGlow(25, false, false), new PlayerState().MetaCurrency,
                "負けて完了しても、デイリー達成の上乗せは付けない");
        }

        [Test]
        public void ResultPayload_DailyNeverShowsNewBest()
        {
            Assert.IsTrue(new ResultPayload { Floor = 25, PreviousBest = 3 }.IsNewBest);
            Assert.IsFalse(new ResultPayload { Floor = 3, PreviousBest = 3 }.IsNewBest);
            Assert.IsFalse(new ResultPayload { Floor = 25, PreviousBest = 3, IsDaily = true }.IsNewBest,
                "デイリーの階は自己ベストとして保存しないので、バッジも出さない");
        }

        // MARK: - もう一回 (Swift: onPlayAgain → startGame(aiLevel: selectedAILevel))

        [Test]
        public void RetryAfterDaily_UsesPlayersOwnSelection()
        {
            _player.SelectedAILevel = AILevel.Hard;
            StartDaily(ChallengeCondition.CharacterLock(CharacterType.Knight), ChallengeCondition.ForcedAI(AILevel.Normal));
            Assert.AreEqual(CharacterType.Knight, _game.Session.CurrentCharacter.Type, "前提: 未購入のキャラをその日だけ貸す");
            _game.Session.CurrentFloor = 25;
            LoseByTimeOut();
            Call(_game, "EndGame", false);

            _game.RetryRun();

            Assert.AreEqual(CharacterType.Hero, _game.Session.CurrentCharacter.Type, "貸したキャラを引き継がない");
            Assert.AreEqual(AILevel.Hard, _game.Session.SelectedAILevel, "強制された難易度を引き継がない");
            Assert.IsFalse(_game.Session.DailyChallengeMode);
            Assert.IsFalse(_game.IsDailyRun);
            Assert.AreEqual(1, _game.Session.CurrentFloor);
        }
    }
}
