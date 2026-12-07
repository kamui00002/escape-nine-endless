// InterstitialPolicyTests.cs
// 全画面広告の頻度 (Swift: AdMobService.registerGameEndAndShouldShowInterstitial / Constants.interstitial*)。

using System.Collections.Generic;
using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class InterstitialPolicyTests
    {
        [Test]
        public void Constants_MatchSwift()
        {
            Assert.AreEqual(3, GameConfig.InterstitialFreeGames);
            Assert.AreEqual(3, GameConfig.InterstitialEveryNGames);
            Assert.AreEqual(90.0, GameConfig.InterstitialMinIntervalSeconds);
        }

        [Test]
        public void FirstThreeGamesAreFree_ThenEveryThirdGame()
        {
            var shown = new List<int>();
            for (int games = 1; games <= 13; games++)
            {
                if (InterstitialPolicy.ShouldShow(games, adsRemoved: false, secondsSinceLastShown: null, isReady: true)) shown.Add(games);
            }
            CollectionAssert.AreEqual(new[] { 6, 9, 12 }, shown);
        }

        [TestCase(89.9, false)]
        [TestCase(90.0, true)] // Swift は「90 秒未満なら出さない」
        public void NeedsNinetySecondsSinceLastShown(double seconds, bool expected)
        {
            Assert.AreEqual(expected, InterstitialPolicy.ShouldShow(6, false, seconds, true));
        }

        [Test]
        public void NeverShowsWhenRemovedOrNotReady()
        {
            Assert.IsFalse(InterstitialPolicy.ShouldShow(6, adsRemoved: true, secondsSinceLastShown: null, isReady: true));
            Assert.IsFalse(InterstitialPolicy.ShouldShow(6, adsRemoved: false, secondsSinceLastShown: null, isReady: false));
        }
    }
}
