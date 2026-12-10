// ReviewPromptPolicyTests.cs
// 自己ベスト直後のレビュー依頼の判定 (Core の純関数)。

using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class ReviewPromptPolicyTests
    {
        [Test]
        public void Floor4_IsFalse()
        {
            Assert.IsFalse(ReviewPromptPolicy.ShouldRequest(true, GameConfig.ReviewPromptMinFloor - 1, false, false));
        }

        [Test]
        public void Floor5_IsTrue()
        {
            Assert.IsTrue(ReviewPromptPolicy.ShouldRequest(true, GameConfig.ReviewPromptMinFloor, false, false));
        }

        [Test]
        public void MinFloor_IsFive()
        {
            Assert.AreEqual(5, GameConfig.ReviewPromptMinFloor);
        }

        [Test]
        public void NotNewBest_IsFalse()
        {
            Assert.IsFalse(ReviewPromptPolicy.ShouldRequest(false, 20, false, false));
        }

        [Test]
        public void AlreadyRequested_IsFalse()
        {
            Assert.IsFalse(ReviewPromptPolicy.ShouldRequest(true, 20, true, false));
        }

        [Test]
        public void AdPendingThisTime_IsFalse()
        {
            Assert.IsFalse(ReviewPromptPolicy.ShouldRequest(true, 20, false, true));
        }
    }
}
