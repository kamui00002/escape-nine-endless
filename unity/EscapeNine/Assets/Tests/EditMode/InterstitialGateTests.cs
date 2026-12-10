// InterstitialGateTests.cs
// 全画面広告の回数の保存・出す時機・eg_interstitial_shown の結線 (判定の式は InterstitialPolicyTests)。
// 広告は偽の IAdService、分析は AnalyticsService.OnLog で見る (Edit モードでは送らない)。

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using EscapeNine.Runtime;
using EscapeNine.Runtime.Ads;
using EscapeNine.Runtime.Analytics;

namespace EscapeNine.Tests.EditMode
{
    public class InterstitialGateTests
    {
        private sealed class FakeAds : IAdService
        {
            public bool Ready = true;
            public bool Removed;
            public int ShowCount;
            public int PrepareCount;
            public Action PendingClose; // 広告が閉じるまで呼ばれない onClosed
            public bool CloseImmediately; // true なら ShowInterstitial の中ですぐ onClosed を呼ぶ (広告削除済みなどの分岐)

            public bool AdsRemoved => Removed;
            public bool IsInterstitialReady => Ready;
            public void Initialize() { }
            public void ShowBanner() { }
            public void HideBanner() { }
            public void PrepareInterstitial() => PrepareCount++;
            public void ShowInterstitial(Action onClosed = null)
            {
                ShowCount++;
                PendingClose = onClosed;
                if (CloseImmediately) onClosed?.Invoke();
            }
            public void RequestTrackingAuthorization(Action onDone = null) => onDone?.Invoke();
        }

        private GameObject _go;
        private FakeAds _ads;
        private PlayerState _player;
        private AnalyticsService _analytics;
        private InterstitialGate _gate;
        private DateTime _now;
        private List<int> _loggedGames;

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteAll();
            _go = new GameObject("InterstitialGateTests");
            _analytics = _go.AddComponent<AnalyticsService>();
            _loggedGames = new List<int>();
            _analytics.OnLog += (name, p) =>
            {
                Assert.AreEqual("eg_interstitial_shown", name);
                _loggedGames.Add((int)p["games_played"]);
            };
            _ads = new FakeAds();
            _player = new PlayerState();
            _now = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);
            _gate = new InterstitialGate(_ads, _player, _analytics, () => _now);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_go);
            PlayerPrefs.DeleteAll();
        }

        /// <summary>ゲームを 1 回終え、リザルトで 0.5 秒待って広告の番が来たところまで。</summary>
        private void FinishGame(double secondsLater = 120)
        {
            _now = _now.AddSeconds(secondsLater);
            _gate.RegisterGameEnd();
            _gate.ShowPending();
            // 実際の広告は見終わると閉じる。閉じないままだと次の広告が出せない (ゲートは閉じる通知を待つ)
            var close = _ads.PendingClose;
            _ads.PendingClose = null;
            close?.Invoke();
        }

        [Test]
        public void ShowsOnGames6And9_AndLogsOnlyWhenShown()
        {
            for (int i = 0; i < 11; i++) FinishGame();
            Assert.AreEqual(2, _ads.ShowCount);
            CollectionAssert.AreEqual(new[] { 6, 9 }, _loggedGames);
        }

        [Test]
        public void GamesPlayed_IsSavedImmediately_WithSwiftKey()
        {
            _ads.Removed = true; // 広告削除済みでも回数は数える (Swift: guard より前で +1)
            FinishGame();
            FinishGame();
            Assert.AreEqual(2, PlayerPrefs.GetInt("adGamesPlayedCount"));
            Assert.AreEqual(2, new PlayerState().AdGamesPlayedCount);
            Assert.AreEqual(0, _ads.ShowCount);
        }

        [Test]
        public void GamesPlayed_SurvivesRestart()
        {
            for (int i = 0; i < 5; i++) FinishGame();
            var restarted = new InterstitialGate(_ads, new PlayerState(), _analytics, () => _now);
            restarted.RegisterGameEnd();
            Assert.IsTrue(restarted.IsPending, "起動し直しても 6 回目と数える");
        }

        [Test]
        public void IntervalCountsFromActualShow()
        {
            for (int i = 0; i < 6; i++) FinishGame();
            Assert.AreEqual(1, _ads.ShowCount, "前提: 6 回目で出た");
            for (int i = 0; i < 3; i++) FinishGame(secondsLater: 20); // 60 秒後に 9 回目
            Assert.AreEqual(1, _ads.ShowCount, "90 秒空いていなければ 9 回目でも出さない");
            for (int i = 0; i < 3; i++) FinishGame(secondsLater: 20); // 120 秒後に 12 回目
            Assert.AreEqual(2, _ads.ShowCount);
        }

        [Test]
        public void RetryWhileWaiting_ShowsAdFirst_ThenContinuesOnce()
        {
            for (int i = 0; i < 5; i++) FinishGame();
            _now = _now.AddSeconds(120);
            _gate.RegisterGameEnd();

            int retried = 0;
            _gate.ShowPending(() => retried++); // 0.5 秒たつ前に「もう一回」
            Assert.AreEqual(1, _ads.ShowCount);
            Assert.AreEqual(0, retried, "広告が閉じるまでゲームを始めない");

            _gate.ShowPending(); // 0.5 秒たった (もう出したので何もしない)
            Assert.AreEqual(1, _ads.ShowCount);

            _ads.PendingClose();
            Assert.AreEqual(1, retried);
            CollectionAssert.AreEqual(new[] { 6 }, _loggedGames);
        }

        /// <summary>5 回終えたあと 6 回目が終わって、広告を出すと決まったところまで。</summary>
        private void ReachPendingSixth()
        {
            for (int i = 0; i < 5; i++) FinishGame();
            _now = _now.AddSeconds(120);
            _gate.RegisterGameEnd();
            Assert.IsTrue(_gate.IsPending, "前提: 6 回目で出すと決まった");
        }

        [Test]
        public void TapAfterAutoShow_WaitsForClose()
        {
            ReachPendingSixth();
            _gate.ShowPending(); // 0.5 秒後の自動表示 (コールバック無し)
            int cb = 0;
            _gate.ShowPending(() => cb++); // 広告が覆う前の「もう一回」
            Assert.AreEqual(0, cb, "閉じるまでゲームを始めない");
            _ads.PendingClose();
            Assert.AreEqual(1, cb);
            Assert.AreEqual(1, _ads.ShowCount);
        }

        [Test]
        public void TwoTaps_BothWaitForClose_AndRunOnceEach()
        {
            ReachPendingSixth();
            int cb1 = 0, cb2 = 0;
            _gate.ShowPending(() => cb1++);
            _gate.ShowPending(() => cb2++);
            Assert.AreEqual(0, cb1);
            Assert.AreEqual(0, cb2);
            _ads.PendingClose();
            Assert.AreEqual(1, cb1);
            Assert.AreEqual(1, cb2);
            Assert.AreEqual(1, _ads.ShowCount);
        }

        [Test]
        public void AdClosingInsideShow_DoesNotLeaveShowingMark()
        {
            ReachPendingSixth();
            _ads.CloseImmediately = true;
            int cb = 0;
            _gate.ShowPending(() => cb++);
            Assert.AreEqual(1, cb);
            Assert.IsFalse(_gate.IsShowing, "その場で閉じた広告に印を残さない");
        }

        [Test]
        public void NoCloseNotification_ReleasesAtFiveSeconds()
        {
            ReachPendingSixth();
            _gate.ShowPending(); // 広告を出す (閉じる通知は来ない)
            int early = 0, late = 0;
            _now = _now.AddSeconds(4.9);
            _gate.ShowPending(() => early++);
            Assert.AreEqual(0, early, "4.9 秒ではまだ待つ");
            _now = _now.AddSeconds(0.1); // 出してから 5.0 秒
            _gate.ShowPending(() => late++);
            Assert.AreEqual(1, late, "5 秒以上たったら通す");
            Assert.IsTrue(_gate.IsShowing, "印は下ろさない");

            _ads.PendingClose(); // 閉じる通知が後で来たら、待っていた分だけ呼ぶ
            Assert.AreEqual(1, early);
            Assert.AreEqual(1, late, "通した分は二重に呼ばない");
            Assert.IsFalse(_gate.IsShowing);
        }

        [Test]
        public void RetryWithoutPendingAd_ContinuesImmediately()
        {
            _gate.RegisterGameEnd();
            int retried = 0;
            _gate.ShowPending(() => retried++);
            Assert.AreEqual(1, retried);
            Assert.AreEqual(0, _ads.ShowCount, "最初の 3 回は「もう一回」でも出さない");
        }

        [Test]
        public void AdLostWhileWaiting_ContinuesWithoutLogging()
        {
            for (int i = 0; i < 5; i++) FinishGame();
            _now = _now.AddSeconds(120);
            _gate.RegisterGameEnd();
            Assert.IsTrue(_gate.IsPending, "前提: 出すと決まった");

            _ads.Removed = true;
            int done = 0;
            _gate.ShowPending(() => done++);
            Assert.AreEqual(1, done);
            Assert.AreEqual(0, _ads.ShowCount);
            Assert.IsEmpty(_loggedGames);
        }

        [Test]
        public void NotReady_AsksToLoadAgain()
        {
            _ads.Ready = false;
            _gate.RegisterGameEnd();
            Assert.AreEqual(1, _ads.PrepareCount, "読み込みに失敗したままにしない");

            _ads.Ready = true;
            _gate.RegisterGameEnd();
            Assert.AreEqual(1, _ads.PrepareCount);
        }

        [Test]
        public void StubAds_NeverShowsOrLogs()
        {
            var gate = new InterstitialGate(new StubAdService(_player), _player, _analytics, () => _now);
            for (int i = 0; i < 6; i++) { gate.RegisterGameEnd(); gate.ShowPending(); }
            Assert.IsEmpty(_loggedGames, "Mac 版は広告が無いので、見せたことにしない");
        }
    }
}
