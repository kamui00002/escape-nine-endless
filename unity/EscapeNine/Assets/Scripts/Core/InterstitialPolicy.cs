// InterstitialPolicy.cs
// Swift 正本: Services/AdMobService.swift の registerGameEndAndShouldShowInterstitial() (97b9aa4) の判定だけを純関数にしたもの。
// 回数の保存・前回の時刻・広告の準備は Runtime/Ads/InterstitialGate.cs が持つ。

namespace EscapeNine.Core
{
    public static class InterstitialPolicy
    {
        /// <summary>
        /// 今回のリザルトで全画面広告を出してよいか。最初の InterstitialFreeGames 回は出さず、以降は InterstitialEveryNGames 回に 1 回、
        /// かつ前回の表示から InterstitialMinIntervalSeconds 以上空いているときだけ true。
        /// </summary>
        /// <param name="gamesPlayed">今回を含めて遊んだ回数 (1 始まり)</param>
        /// <param name="secondsSinceLastShown">前回の表示からの秒数。起動してからまだ出していなければ null</param>
        public static bool ShouldShow(int gamesPlayed, bool adsRemoved, double? secondsSinceLastShown, bool isReady)
        {
            if (adsRemoved) return false;
            if (gamesPlayed <= GameConfig.InterstitialFreeGames) return false;
            if ((gamesPlayed - GameConfig.InterstitialFreeGames) % GameConfig.InterstitialEveryNGames != 0) return false;
            if (secondsSinceLastShown.HasValue && secondsSinceLastShown.Value < GameConfig.InterstitialMinIntervalSeconds) return false;
            return isReady;
        }
    }
}
