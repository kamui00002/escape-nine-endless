// DefeatSnapshotTests.cs
// 負けた瞬間の盤面 (Swift 998fd33 の DefeatSnapshot) と「助かったマス」(Swift 97b9aa4 / 998fd33 の safeCells) の回帰テスト。
//
// 守りたいこと:
//   - 残すのは時間切れと捕まったときだけ。動けないマス・消失マス・吸収された衝突では残さない
//   - 助かったマス = 動く前のマスの上下左右 − 消失マス − 鬼の行き先 − すれ違い − 選んだマス
//   - 次のランや次の階で前の盤面が残らない
// FakeRandom は AIEngineTests.cs のもの (internal, 同一アセンブリ内で再利用)。
//
// 盤面:
//   1 2 3
//   4 5 6
//   7 8 9

using System.Collections.Generic;
using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class DefeatSnapshotTests
    {
        // floor1 + 選択 Hard → 実効 Normal (最短で寄る・同距離は上→下→左→右の順で先のもの)
        private static GameSession NewSession(CharacterType type = CharacterType.Hero, AILevel selected = AILevel.Hard)
        {
            return new GameSession(Character.GetCharacter(type), selected, new AIEngine(new FakeRandom()), new FakeRandom());
        }

        // MARK: - 残す場面

        [Test]
        public void TimeOut_KeepsBoardWithoutSafeCells()
        {
            var s = NewSession();
            s.StartGame(4, 1, 9); // 1〜3 階は足踏みになる

            Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn()); // 移動先を選ばない
            Assert.AreEqual(DefeatReason.TimeOut, s.LastDefeatReason);

            var snap = s.LastDefeatSnapshot;
            Assert.IsNotNull(snap);
            Assert.AreEqual(1, snap.PlayerFrom);
            Assert.AreEqual(1, snap.PlayerTo);
            Assert.AreEqual(9, snap.EnemyFrom);
            Assert.AreEqual(9, snap.EnemyTo);
            CollectionAssert.IsEmpty(snap.SafeCells);
            Assert.IsFalse(snap.EscapeExisted, "時間切れでは「あと1マス」を出さない");
        }

        [Test]
        public void Caught_SafeCells_IncludeStayingOnlyOnGraceFloors()
        {
            // 1〜3 階は足踏みできるので、「その場 (1)」も助かったマス。4 階からは留まれない
            for (int floor = 1; floor <= 5; floor++)
            {
                var s = NewSession();
                s.StartGame(floor, 1, 3);
                s.PendingPlayerMove = 2; // 鬼 (3 → 2) の行き先に飛び込む
                Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn());
                var expected = floor <= GameConfig.NoTimeoutFloorLimit ? new[] { 1, 4 } : new[] { 4 };
                CollectionAssert.AreEqual(expected, s.LastDefeatSnapshot.SafeCells, $"{floor} 階");
            }
        }

        [Test]
        public void Caught_SameCell_KeepsMovesAndSafeCells()
        {
            var s = NewSession();
            s.StartGame(4, 1, 3);
            Assert.AreEqual(2, s.PlannedEnemyMove, "前提: 鬼は 3 から 2 へ寄る");

            s.PendingPlayerMove = 2; // 鬼の行き先に飛び込む
            Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn());
            Assert.AreEqual(DefeatReason.CaughtByEnemy, s.LastDefeatReason);

            var snap = s.LastDefeatSnapshot;
            Assert.IsNotNull(snap);
            Assert.AreEqual(1, snap.PlayerFrom);
            Assert.AreEqual(2, snap.PlayerTo);
            Assert.AreEqual(3, snap.EnemyFrom);
            Assert.AreEqual(2, snap.EnemyTo);
            CollectionAssert.AreEqual(new[] { 4 }, snap.SafeCells, "1 の上下左右は 4 と 2。2 は鬼の行き先");
            Assert.IsTrue(snap.EscapeExisted);
            Assert.IsTrue(snap.IsSafe(4));
            Assert.IsFalse(snap.IsSafe(2));
        }

        [Test]
        public void Caught_Swap_KeepsBoard()
        {
            var s = NewSession();
            s.StartGame(1, 1, 2);
            Assert.AreEqual(1, s.PlannedEnemyMove, "前提: 鬼は 2 から 1 へ");

            s.PendingPlayerMove = 2; // すれ違い
            Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn());

            var snap = s.LastDefeatSnapshot;
            Assert.IsNotNull(snap);
            Assert.AreEqual(1, snap.PlayerFrom);
            Assert.AreEqual(2, snap.PlayerTo);
            Assert.AreEqual(2, snap.EnemyFrom);
            Assert.AreEqual(1, snap.EnemyTo);
            CollectionAssert.AreEqual(new[] { 4 }, snap.SafeCells);
        }

        [Test]
        public void ResidualVeil_DiagonalCatch_NoSafeCells()
        {
            // #2 残像のヴェール (Unity 独自レリック): 盗賊が斜めに動いたターンだけ鬼は Easy で動く。
            // 縦横に動いていれば鬼は別の動き (予告どおり) をしたので、助かったマスは分からない → 出さない。
            // 36 階 + 選択 Hard → 実効 Hard。鬼 8 は Easy (roll 0.0 で追跡) なら 1 に近い 5 へ。
            var s = NewSession(CharacterType.Thief, AILevel.Hard);
            s.Relics.ThiefResidualVeil = true;
            s.StartGame(36, 1, 8);

            s.PendingPlayerMove = 5; // 1 → 5 は斜め移動
            Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn());
            Assert.AreEqual(5, s.EnemyPosition, "前提: 鬼は Easy で 5 へ動いた");

            var snap = s.LastDefeatSnapshot;
            Assert.IsNotNull(snap, "盤面は残す");
            CollectionAssert.IsEmpty(snap.SafeCells);
            Assert.IsFalse(snap.EscapeExisted, "「あと1マス」も出さない");
        }

        // MARK: - 残さない場面 (Swift でも defeatSnapshot は nil のまま)

        [Test]
        public void InvalidMove_NoSnapshot()
        {
            var s = NewSession();
            s.StartGame(1, 1, 9);
            s.PendingPlayerMove = 5; // 勇者はスキル無しでは斜めに動けない

            Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn());
            Assert.IsNull(s.LastDefeatSnapshot);
        }

        [Test]
        public void DisappearedCell_NoSnapshot()
        {
            // 41 階: 消失マスの抽選 (session 側 FakeRandom は常に 0) で 1 が消える。
            // 自分は 2 (隣は 5・1・3) に置く。角だと動ける先が 1 つになり、配置が作り直される
            var s = NewSession(CharacterType.Hero, AILevel.Easy);
            s.StartGame(41, 2, 9);
            CollectionAssert.AreEquivalent(new[] { 1 }, s.DisappearedCells, "前提: 1 が消えている");

            s.PendingPlayerMove = 1;
            Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn());
            Assert.IsNull(s.LastDefeatSnapshot);
        }

        [Test]
        public void AbsorbedCollision_NoSnapshot()
        {
            // 魔法使いの透明化は衝突を吸収して続行する
            var s = NewSession(CharacterType.Wizard);
            s.StartGame(1, 1, 3);
            s.PendingPlayerMove = 2;

            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn());
            Assert.IsNull(s.LastDefeatSnapshot);
        }

        [Test]
        public void Snapshot_ClearedOnNewRunAndNextFloor()
        {
            var s = NewSession();
            s.StartGame(4, 1, 9);
            s.ResolveTurn(); // 時間切れ
            Assert.IsNotNull(s.LastDefeatSnapshot);

            s.StartGame(4, 1, 9);
            Assert.IsNull(s.LastDefeatSnapshot, "次のランに前の盤面を持ち越さない");

            s.ResolveTurn();
            Assert.IsNotNull(s.LastDefeatSnapshot);
            s.NextFloor();
            Assert.IsNull(s.LastDefeatSnapshot, "次の階に前の盤面を持ち越さない");
        }

        // MARK: - 助かったマスの式 (Swift: onTurnDeadline の safeCells)

        [Test]
        public void SafeCells_ExcludeDisappearedAndForbidden()
        {
            // 1 → 2 で捕まった (鬼 3 → 2)。候補は 4 だけ
            CollectionAssert.AreEquivalent(new[] { 4 },
                DefeatSnapshot.SafeCellsFor(1, 2, 3, 2, null, null));
            CollectionAssert.IsEmpty(DefeatSnapshot.SafeCellsFor(1, 2, 3, 2, new HashSet<int> { 4 }, null),
                "消失マスは助かったマスにしない");
            CollectionAssert.IsEmpty(DefeatSnapshot.SafeCellsFor(1, 2, 3, 2, null, new HashSet<int> { 4 }),
                "威圧のマス (入れば負け) は助かったマスにしない");
        }

        [Test]
        public void SafeCells_CenterHasThreeOthers()
        {
            // 5 → 2 で捕まった (鬼 3 → 2)。候補 2,8,4,6 から、鬼の行き先かつ選んだマスの 2 を除く
            CollectionAssert.AreEquivalent(new[] { 4, 6, 8 },
                DefeatSnapshot.SafeCellsFor(5, 2, 3, 2, null, null));
        }

        [Test]
        public void SafeCells_StayingFollowsTheSameExclusions()
        {
            // 5 → 2 で捕まった (鬼 3 → 2)。留まれる階なら 5 も助かった
            Assert.IsFalse(DefeatSnapshot.SafeCellsFor(5, 2, 3, 2, null, null).Contains(5));
            Assert.IsTrue(DefeatSnapshot.SafeCellsFor(5, 2, 3, 2, null, null, canStay: true).Contains(5));
            // 鬼が 5 に来た (すれ違い) なら、留まっても捕まる
            Assert.IsFalse(DefeatSnapshot.SafeCellsFor(5, 2, 2, 5, null, null, canStay: true).Contains(5));
            // 足踏みして捕まったとき、「その場」は選んだマスそのもの
            Assert.IsFalse(DefeatSnapshot.SafeCellsFor(5, 5, 2, 5, null, null, canStay: true).Contains(5));
        }

        [Test]
        public void Snapshot_CopiesDisappearedCells()
        {
            var disappeared = new HashSet<int> { 7 };
            var snap = DefeatSnapshot.ForTimeOut(1, 9, disappeared);
            disappeared.Clear(); // 次の階で作り直されても、残した盤面は変わらない
            Assert.IsTrue(snap.IsDisappeared(7));
        }
    }
}
