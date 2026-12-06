// ResultGoalTests.cs
// リザルトの「次の目標」(Swift 998fd33 の nextGoalText) の回帰テスト。

using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class ResultGoalTests
    {
        [Test]
        public void BelowBest_ShowsFloorsToReachBest()
        {
            // 並ぶまでの階数 (12 - 9 = 3)。超えるまで (4) ではない
            Assert.AreEqual("自己ベストまであと3階", ResultGoal.NextGoalText(9, 12));
        }

        [Test]
        public void ReachedOrBeatBest_ShowsNextMilestone()
        {
            Assert.AreEqual("次の目標: 10階層", ResultGoal.NextGoalText(3, 0));
            Assert.AreEqual("次の目標: 25階層", ResultGoal.NextGoalText(12, 12), "ベストに並んだら節目");
            Assert.AreEqual("次の目標: 25階層", ResultGoal.NextGoalText(10, 9), "節目ちょうどは次の節目");
            Assert.AreEqual("次の目標: 100階層", ResultGoal.NextGoalText(99, 50));
        }

        [Test]
        public void PastLastMilestone_ReturnsNull()
        {
            Assert.IsNull(ResultGoal.NextGoalText(100, 100));
            Assert.IsNull(ResultGoal.NextGoalText(101, 100)); // 100 階踏破 (勝利時は 101 が入る)
        }
    }
}
