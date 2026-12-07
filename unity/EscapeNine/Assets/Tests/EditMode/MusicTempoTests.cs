// MusicTempoTests.cs
// 曲の速さを階の BPM に合わせる式 (Swift: AudioManager.musicRate(for:))。

using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class MusicTempoTests
    {
        [TestCase(1, GameConfig.BgmEarlyBaseBPM, 70.0 / 100.97)]
        [TestCase(100, GameConfig.BgmLateBaseBPM, 200.0 / 100.06)]
        public void Rate_IsFloorBpmOverSongBpm(int floor, double songBpm, double expected)
        {
            Assert.AreEqual(expected, MusicTempo.PlaybackRate(songBpm, Floor.CalculateBPM(floor)), 1e-9);
        }

        [Test]
        public void Rate_IsClampedToHalfAndDouble()
        {
            Assert.AreEqual(2.0, MusicTempo.PlaybackRate(GameConfig.BgmLateBaseBPM, 230.0));
            Assert.AreEqual(0.5, MusicTempo.PlaybackRate(GameConfig.BgmEarlyBaseBPM, 30.0));
        }

        [Test]
        public void Rate_IsOneWithoutTempo()
        {
            Assert.AreEqual(1.0, MusicTempo.PlaybackRate(null, 120.0), "メニューやリザルトの曲");
            Assert.AreEqual(1.0, MusicTempo.PlaybackRate(GameConfig.BgmEarlyBaseBPM, null));
        }
    }
}
