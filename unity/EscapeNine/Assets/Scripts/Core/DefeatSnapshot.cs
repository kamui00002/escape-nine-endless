// DefeatSnapshot.cs
// Swift 正本: Models/GameState.swift の struct DefeatSnapshot と、
// ViewModels/GameViewModel.swift の onTurnDeadline で safeCells を求める式
// (ブランチ claude/sharp-sagan-ynlb48 のコミット 998fd33。「あと1マス」の条件は 97b9aa4)。
//
// 負けた瞬間の盤面。リザルトで「どう動いて、どこなら助かったか」を 1 枚で見せるために残す。
// 残すのは Swift と同じ 2 か所だけ: 時間切れ / 鬼に捕まった (衝突・すれ違い)。
// 動けないマスを選んだ・消失マスに入った・威圧マスに入ったときは残さない (null)。

using System.Collections.Generic;
using System.Linq;

namespace EscapeNine.Core
{
    public sealed class DefeatSnapshot
    {
        /// <summary>動く前に居たマス (時間切れでは PlayerTo と同じ)。</summary>
        public int PlayerFrom { get; }
        /// <summary>負けたマス。</summary>
        public int PlayerTo { get; }
        public int EnemyFrom { get; }
        public int EnemyTo { get; }

        private readonly HashSet<int> _disappeared;
        private readonly HashSet<int> _safeCells;

        /// <summary>このターンに選んでいれば助かったマス (小さい順)。時間切れでは空。</summary>
        public IReadOnlyList<int> SafeCells { get; }

        /// <summary>別のマスを選んでいれば助かったか。Swift: escapeExistedOnDefeat (リザルトの「あと1マスで生存」)。</summary>
        public bool EscapeExisted => _safeCells.Count > 0;

        private DefeatSnapshot(int playerFrom, int playerTo, int enemyFrom, int enemyTo,
            IEnumerable<int> disappeared, IEnumerable<int> safeCells)
        {
            PlayerFrom = playerFrom;
            PlayerTo = playerTo;
            EnemyFrom = enemyFrom;
            EnemyTo = enemyTo;
            // 呼び出し元の集合 (DisappearedCells は階ごとに作り直される) と切り離すため写しを持つ
            _disappeared = new HashSet<int>(disappeared ?? Enumerable.Empty<int>());
            _safeCells = new HashSet<int>(safeCells ?? Enumerable.Empty<int>());
            SafeCells = _safeCells.OrderBy(c => c).ToList();
        }

        public bool IsDisappeared(int cell) => _disappeared.Contains(cell);

        public bool IsSafe(int cell) => _safeCells.Contains(cell);

        /// <summary>時間切れ。誰も動いていないので from = to、助かったマスは無し。</summary>
        public static DefeatSnapshot ForTimeOut(int playerPosition, int enemyPosition, IEnumerable<int> disappeared)
        {
            return new DefeatSnapshot(playerPosition, playerPosition, enemyPosition, enemyPosition, disappeared, null);
        }

        /// <summary>鬼に捕まった (同じマス・すれ違い)。助かったマスを求めて残す。</summary>
        /// <param name="forbidden">入ったら負けるマス (Unity 独自: ボス階③威圧のマス。Swift には無いので空)。</param>
        /// <param name="safeCellsKnown">false = 別のマスを選んでいたら鬼の行き先も変わっていたので、助かったマスが分からない
        /// (Unity 独自: #2 残像のヴェールで、斜めに動いたターンだけ鬼が Easy で動いたとき)。助かったマスは無しにする。</param>
        /// <param name="canStay">その場に留まれる階か (序盤の足踏み)。</param>
        public static DefeatSnapshot ForCaught(int playerFrom, int playerTo, int enemyFrom, int enemyTo,
            ICollection<int> disappeared, ICollection<int> forbidden, bool safeCellsKnown = true, bool canStay = false)
        {
            var safe = safeCellsKnown
                ? SafeCellsFor(playerFrom, playerTo, enemyFrom, enemyTo, disappeared, forbidden, canStay)
                : new HashSet<int>();
            return new DefeatSnapshot(playerFrom, playerTo, enemyFrom, enemyTo, disappeared, safe);
        }

        /// <summary>
        /// 捕まったターンに、別のマスを選んでいれば助かったマス。Swift: onTurnDeadline の safeCells と同じ式。
        /// 鬼の動きはプレイヤーの「動く前」の位置だけで決まる (同時移動) ので、別のマスを選んでも鬼は enemyTo へ動く。
        ///   候補 = 動く前のマスから上下左右 (スキルの移動先は含めない) − 消失マス
        ///   除く = 鬼の行き先と同じマス / 鬼とすれ違うマス / 実際に選んだマス
        /// 足踏みできる階 (canStay。1〜3 階 = noTimeoutFloorLimit) だけ「その場に留まる」も候補に入れる。
        /// 威圧のマス (forbidden) を除くのは Unity 独自 (入れば負けるマスに緑のチェックを付けないため)。
        /// </summary>
        public static HashSet<int> SafeCellsFor(int playerFrom, int playerTo, int enemyFrom, int enemyTo,
            ICollection<int> disappeared, ICollection<int> forbidden, bool canStay = false)
        {
            var safe = new HashSet<int>();
            var candidates = new List<int>(GameEngine.GetAvailableMoves(playerFrom));
            if (canStay) candidates.Add(playerFrom);
            foreach (int candidate in candidates)
            {
                if (disappeared != null && disappeared.Contains(candidate)) continue;
                if (forbidden != null && forbidden.Contains(candidate)) continue;
                bool sameCell = candidate == enemyTo;
                bool swapped = candidate == enemyFrom && enemyTo == playerFrom;
                if (!sameCell && !swapped && candidate != playerTo) safe.Add(candidate);
            }
            return safe;
        }
    }
}
