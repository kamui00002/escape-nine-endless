// GameControllerRunTests.cs
// GameController (Swift: GameViewModel の endGame / startGame) を EditMode で直接動かすテスト。
// ルール本体は Core のテストで見るので、ここでは「ランの終わりに何を保存するか」などの結線を見る。
//
// EditMode なのでコルーチンは最初の yield までしか進まない。開始カウントは debugSkipStartCountdown で飛ばし、
// 拍と 1.5 秒の演出の先は private メソッドを reflection で呼ぶ。
// 分析は AnalyticsService が Edit モードでは送らない (本番の PostHog に混ざらない)。App.I が無いので世界ランキングにも送らない。

using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using EscapeNine.Core;
using EscapeNine.Runtime;
using EscapeNine.Runtime.Analytics;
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

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteAll();
            _player = new PlayerState { DebugSkipStartCountdown = true, IsBgmEnabled = false, IsSfxEnabled = false };
            _player.Save();
            _ranking = new RankingStore();
            _daily = new DailyChallengeStore();

            _go = new GameObject("GameControllerRunTests");
            var audio = _go.AddComponent<AudioDirector>();
            audio.Init(_player);
            var conductor = _go.AddComponent<Conductor>();
            Call(conductor, "Awake"); // EditMode では AddComponent しても Awake が呼ばれない
            _game = _go.AddComponent<GameController>();
            _game.Configure(conductor, audio, _player, _ranking, _daily, _go.AddComponent<AnalyticsService>());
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

            Assert.AreEqual(MoveRequestResult.Ignored, _game.RequestMove(9), "動けないマス");
            Assert.AreEqual(8, _game.Session.PendingPlayerMove);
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
