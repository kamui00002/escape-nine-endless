// ResultGoal.cs
// Swift 正本: Views/Result/ResultView.swift の nextGoalText (ブランチ claude/sharp-sagan-ynlb48 のコミット 998fd33)。
// リザルトに出す「次の目標」。表示文は Swift と同じ (ShareTextBuilder と同じく、純関数としてテストできるよう Core に置く)。

using System.Linq;

namespace EscapeNine.Core
{
    public static class ResultGoal
    {
        /// <summary>
        /// 自己ベストに届かなかったときは差 (並ぶまでの階数) を、それ以外は次の節目の階を返す。
        /// 最後の節目 (100 階) を越えていれば null。
        /// </summary>
        public static string NextGoalText(int floor, int previousBest)
        {
            if (previousBest > floor)
            {
                return "自己ベストまであと" + (previousBest - floor) + "階";
            }
            int milestone = GameConfig.GoalMilestoneFloors.FirstOrDefault(m => m > floor);
            if (milestone > 0)
            {
                return "次の目標: " + milestone + "階層";
            }
            return null;
        }
    }
}
