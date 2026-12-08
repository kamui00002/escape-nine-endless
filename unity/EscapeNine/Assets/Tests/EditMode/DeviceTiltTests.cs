// DeviceTiltTests.cs
// 端末の傾きで盤面を覗き込む演出。「盤面がずっと斜めのまま戻らない」(build 27 の実機報告) の再発防止。

using NUnit.Framework;
using UnityEngine;
using EscapeNine.Runtime.Stage;

namespace EscapeNine.Tests.EditMode
{
    public class DeviceTiltTests
    {
        private const float Frame = 1f / 60f;
        private const float AlmostFront = 0.5f; // 度。見た目で正面と区別がつかない大きさ

        // 普通に手で持った姿勢と、右へ傾けた姿勢 (重力込みの加速度、単位 G)
        private static readonly Vector3 Normal = new Vector3(0f, -0.8f, -0.6f);
        private static readonly Vector3 TiltedRight = new Vector3(0.4f, -0.75f, -0.53f);

        private static void Hold(DeviceTilt tilt, Vector3 accel, float seconds)
        {
            for (float t = 0f; t < seconds; t += Frame) tilt.Step(accel, Frame);
        }

        [Test]
        public void StartedWhileTilted_ReturnsToFront()
        {
            var tilt = new DeviceTilt();
            Hold(tilt, TiltedRight, 0.1f); // 盤面が出た瞬間だけ傾いていた
            Hold(tilt, Normal, 10f);
            Assert.AreEqual(0f, tilt.Yaw, AlmostFront);
            Assert.AreEqual(0f, tilt.Pitch, AlmostFront);
        }

        [Test]
        public void ChangedGripMidRun_ReturnsToFront()
        {
            var tilt = new DeviceTilt();
            Hold(tilt, Normal, 5f);
            Hold(tilt, TiltedRight, 10f); // 途中で持ち方を変えて、そのまま遊び続けた
            Assert.AreEqual(0f, tilt.Yaw, AlmostFront);
            Assert.AreEqual(0f, tilt.Pitch, AlmostFront);
        }

        [Test]
        public void QuickTilt_StillPeeks()
        {
            var tilt = new DeviceTilt();
            Hold(tilt, Normal, 2f);
            Hold(tilt, TiltedRight, 0.4f);
            Assert.Less(tilt.Yaw, -8f); // 演出そのものは残っている (右へ傾けるとヨーは負)
        }

        [Test]
        public void ZeroBeforeSensorStarts_IsNotUsedAsBaseline()
        {
            var tilt = new DeviceTilt();
            Hold(tilt, Vector3.zero, 0.1f);
            Hold(tilt, Normal, 0.3f);
            Assert.AreEqual(0f, tilt.Pitch, 0.01f);
        }

        [Test]
        public void Reset_TakesNextPoseAsFront()
        {
            var tilt = new DeviceTilt();
            Hold(tilt, Normal, 1f);
            Hold(tilt, TiltedRight, 0.4f);
            tilt.Reset();
            Assert.AreEqual(0f, tilt.Yaw);
            Hold(tilt, TiltedRight, 0.4f);
            Assert.AreEqual(0f, tilt.Yaw, 0.01f);
        }
    }
}
