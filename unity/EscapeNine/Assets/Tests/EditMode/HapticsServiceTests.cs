// HapticsServiceTests.cs
// 振動の窓口。設定オフなら鳴らさない・毎回読む。実機の振動は呼ばない (fire は偽物)。

using System.Collections.Generic;
using NUnit.Framework;
using EscapeNine.Runtime.Haptics;

namespace EscapeNine.Tests.EditMode
{
    public class HapticsServiceTests
    {
        [Test]
        public void On_FiresOnce()
        {
            var fired = new List<HapticStyle>();
            var svc = new HapticsService(() => true, fired.Add);
            svc.Impact(HapticStyle.Medium);
            CollectionAssert.AreEqual(new[] { HapticStyle.Medium }, fired);
        }

        [Test]
        public void Off_FiresNothing()
        {
            var fired = new List<HapticStyle>();
            var svc = new HapticsService(() => false, fired.Add);
            svc.Impact(HapticStyle.Heavy);
            Assert.AreEqual(0, fired.Count);
        }

        [Test]
        public void TurningOffMidway_StopsFiring()
        {
            bool enabled = true;
            var fired = new List<HapticStyle>();
            var svc = new HapticsService(() => enabled, fired.Add);
            svc.Impact(HapticStyle.Light);
            enabled = false;
            svc.Impact(HapticStyle.Light);
            Assert.AreEqual(1, fired.Count, "毎回読んでいる");
        }

        [Test]
        public void NullIsEnabled_Throws()
        {
            Assert.Throws<System.ArgumentNullException>(() => new HapticsService(null));
        }
    }
}
