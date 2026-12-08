// MusicTempo.cs
// ゲーム中の曲の速さ。Swift 正本: Services/AudioManager.swift の musicRate(for:) (998fd33)。

namespace EscapeNine.Core
{
    public static class MusicTempo
    {
        /// <summary>曲の再生の速さ。曲のテンポが無い曲 (メニュー・クリア・ゲームオーバー) と、階の BPM が決まっていないときは等速。</summary>
        public static double PlaybackRate(double? songBpm, double? targetBpm)
        {
            if (!songBpm.HasValue || songBpm.Value <= 0 || !targetBpm.HasValue) return 1.0;
            double rate = targetBpm.Value / songBpm.Value;
            return System.Math.Min(System.Math.Max(rate, GameConfig.BgmMinPlaybackRate), GameConfig.BgmMaxPlaybackRate);
        }

        /// <summary>曲が次の拍の頭に来るまでの秒数 (0 以上 1 拍未満)。beatPosition は今聞こえている所 (拍の小数)。</summary>
        public static double SecondsToNextBeat(double beatPosition, double beatsPerSecond)
        {
            return (System.Math.Ceiling(beatPosition) - beatPosition) / beatsPerSecond;
        }
    }
}
