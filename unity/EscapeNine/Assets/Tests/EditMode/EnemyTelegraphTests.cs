// EnemyTelegraphTests.cs
// 鬼の予告 (Swift 3b40404「鬼の予告を追加し、次に動く向きを三角で見せる」) と、
// 鬼が消失マスに入らない (Swift 97b9aa4) の回帰テスト。
//
// 守りたいこと:
//   - 予告したマスへ実際に動く (ターンの締めで乱数を引き直さない)
//   - 予告を何度読んでも乱数は 1 回しか引かない
//   - 拘束中・霧で鬼が見えない・プレイ中でない・階層クリア後は目線を出さない
//   - 鬼は消失マスを避ける。避けられなければその場に留まる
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
    /// <summary>乱数を引いた回数を数える (予告が乱数を余計に引かないことの確認用)。</summary>
    internal sealed class CountingRandom : IRandomSource
    {
        private readonly IRandomSource _inner;
        public int Calls { get; private set; }

        public CountingRandom(IRandomSource inner) { _inner = inner; }

        public double NextDouble() { Calls++; return _inner.NextDouble(); }

        public int NextInt(int maxExclusive) { Calls++; return _inner.NextInt(maxExclusive); }
    }

    public class EnemyTelegraphTests
    {
        private static GameSession NewSession(CharacterType type, AILevel selected, IRandomSource aiRng)
        {
            return new GameSession(Character.GetCharacter(type), selected, new AIEngine(aiRng), new FakeRandom());
        }

        // MARK: - GazeDirections (Swift: GazeDirection.init?(from:to:) / degrees)

        [Test]
        public void Gaze_FourDirections()
        {
            Assert.AreEqual(GazeDirection.Up, GazeDirections.From(5, 2));
            Assert.AreEqual(GazeDirection.Down, GazeDirections.From(5, 8));
            Assert.AreEqual(GazeDirection.Left, GazeDirections.From(5, 4));
            Assert.AreEqual(GazeDirection.Right, GazeDirections.From(5, 6));
        }

        [Test]
        public void Gaze_NullWhenStayingOrNotNextTo()
        {
            Assert.IsNull(GazeDirections.From(5, 5)); // 動かない
            Assert.IsNull(GazeDirections.From(1, 5)); // 斜め
            Assert.IsNull(GazeDirections.From(1, 3)); // 2 マス先
            Assert.IsNull(GazeDirections.From(3, 4)); // 段をまたぐ (3 の右隣は盤の外)
        }

        [Test]
        public void Gaze_DegreesClockwiseFromUp()
        {
            Assert.AreEqual(0f, GazeDirections.Degrees(GazeDirection.Up));
            Assert.AreEqual(90f, GazeDirections.Degrees(GazeDirection.Right));
            Assert.AreEqual(180f, GazeDirections.Degrees(GazeDirection.Down));
            Assert.AreEqual(270f, GazeDirections.Degrees(GazeDirection.Left));
        }

        // MARK: - 鬼は消失マスに入らない (Swift 97b9aa4: calculateNextMove の blocked)

        [Test]
        public void Normal_AvoidsBlockedCell()
        {
            var ai = new AIEngine(new FakeRandom());
            // enemy=9, player=1: 候補 {6,8} は同距離 → 先頭 6。6 が消えていれば 8
            Assert.AreEqual(6, ai.CalculateNextMove(9, 1, AILevel.Normal));
            Assert.AreEqual(8, ai.CalculateNextMove(9, 1, AILevel.Normal, new HashSet<int> { 6 }));
        }

        [Test]
        public void Enemy_StaysWhenAllNeighborsBlocked()
        {
            var ai = new AIEngine(new FakeRandom(doubles: new[] { 0.9 }));
            // enemy=1 の隣は {4,2}。両方消えていればその場に留まる
            var blocked = new HashSet<int> { 2, 4 };
            Assert.AreEqual(1, ai.CalculateNextMove(1, 9, AILevel.Normal, blocked));
            Assert.AreEqual(1, ai.CalculateNextMove(1, 9, AILevel.Easy, blocked));
            Assert.AreEqual(1, ai.CalculateNextMove(1, 9, AILevel.Hard, blocked));
        }

        [Test]
        public void Easy_RandomMoveNeverEntersBlocked()
        {
            // roll=0.9 → Easy のランダム枠。NextInt がどの値でも消失マス (2,4) は選ばない
            for (int i = 0; i < 4; i++)
            {
                var ai = new AIEngine(new FakeRandom(doubles: new[] { 0.9 }, ints: new[] { i }));
                int move = ai.CalculateNextMove(5, 1, AILevel.Easy, new HashSet<int> { 2, 4 });
                Assert.That(move == 6 || move == 8, $"ints={i} で {move} を選んだ");
            }
        }

        [Test]
        public void BossMove_AvoidsBlockedCell()
        {
            var ai = new AIEngine(new FakeRandom()); // roll=0.0 → 追跡
            var blocked = new HashSet<int> { 6 };
            Assert.AreEqual(8, ai.CalculateBossMove(9, 1, BossPattern.Pursuit, 0, blocked));
            Assert.AreEqual(8, ai.CalculateBossMove(9, 1, BossPattern.Foresight, 0, blocked));
        }

        [Test]
        public void DisappearFloor_PlanAndMoveAvoidDisappearedCell()
        {
            // 41 階 + 選択 Easy → 実効 Normal。player=4 (隣は 1・7・5), enemy=2。
            // 消失マスの候補は 1,3,5,6,7,8,9 で、session 側の乱数が 2 なので 5 が消える (動ける先は 1 と 7 の 2 つ)。
            // 5 が消えていなければ鬼は 5 へ寄るが、消えているので 1 へ。
            var s = new GameSession(Character.GetCharacter(CharacterType.Hero), AILevel.Easy,
                new AIEngine(new FakeRandom()), new FakeRandom(ints: new[] { 2 }));
            s.StartGame(41, 4, 2);
            CollectionAssert.AreEquivalent(new[] { 5 }, s.DisappearedCells, "前提: 5 が消えている");
            Assert.AreEqual(5, new AIEngine(new FakeRandom()).CalculateNextMove(2, 4, AILevel.Normal, new HashSet<int>()),
                "前提: 消えていなければ 5 へ寄る");

            Assert.AreEqual(1, s.PlannedEnemyMove);
            Assert.AreEqual(GazeDirection.Left, s.EnemyGaze);

            s.PendingPlayerMove = 7;
            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn());
            Assert.AreEqual(1, s.EnemyPosition);
        }

        // MARK: - 予告どおりに動く (Swift: refreshEnemyPlan / onTurnDeadline)

        [Test]
        public void Plan_IsWhereEnemyActuallyMoves_OverSeveralTurns()
        {
            // floor1 + 選択 Easy → 実効 Easy。roll=0.9 でランダム枠に入れ、NextInt の値を毎回変える。
            // 締めで引き直していれば次の値で別のマスへ動くので、予告と食い違う。
            var aiRng = new FakeRandom(doubles: new[] { 0.9 }, ints: new[] { 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2 });
            var s = NewSession(CharacterType.Hero, AILevel.Easy, aiRng);
            s.StartGame(1, 1, 9);

            for (int turn = 0; turn < 4; turn++)
            {
                int planned = s.PlannedEnemyMove;
                int prevEnemy = s.EnemyPosition;
                int prevPlayer = s.PlayerPosition;
                // 予告されたマスにも、すれ違いにもならない移動先を選ぶ (3x3 では必ず 1 つはある)
                int move = s.GetAvailableMoves().Find(m => m != planned && !(m == prevEnemy && planned == prevPlayer));
                s.PendingPlayerMove = move;

                Assert.AreEqual(TurnResult.Continued, s.ResolveTurn(), $"turn {turn}");
                Assert.AreEqual(planned, s.EnemyPosition, $"turn {turn}: 予告と違うマスへ動いた");
            }
        }

        [Test]
        public void ReadingPlanRepeatedly_DrawsOnce_AndResolveDoesNotRedraw()
        {
            var aiRng = new CountingRandom(new FakeRandom(doubles: new[] { 0.9 }));
            var s = NewSession(CharacterType.Hero, AILevel.Easy, aiRng);
            s.StartGame(1, 1, 9);
            Assert.AreEqual(0, aiRng.Calls, "読むまでは引かない");

            int planned = s.PlannedEnemyMove;
            int callsAfterFirstRead = aiRng.Calls;
            Assert.Greater(callsAfterFirstRead, 0);

            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(planned, s.PlannedEnemyMove);
                Assert.IsNotNull(s.EnemyGaze);
            }
            Assert.AreEqual(callsAfterFirstRead, aiRng.Calls, "何度読んでも引き直さない");

            s.PendingPlayerMove = 2; // 鬼は 9 から 6 か 8 へ。2 とはぶつからない
            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn());
            Assert.AreEqual(callsAfterFirstRead, aiRng.Calls, "締めでも引き直さない");
            Assert.AreEqual(planned, s.EnemyPosition);

            int unused = s.PlannedEnemyMove;
            Assert.Greater(aiRng.Calls, callsAfterFirstRead, "次のターンは新しい盤面で決め直す");
        }

        [Test]
        public void WhileBound_PlanIsStay_AndGazeIsNull()
        {
            var s = NewSession(CharacterType.Elf, AILevel.Hard, new FakeRandom()); // floor1 + Hard → Normal
            s.StartGame(1, 1, 9);
            Assert.AreEqual(6, s.PlannedEnemyMove, "拘束前は 6 へ寄る予告");

            s.BindEnemy(); // 予告を読んだあとで拘束しても、予告は「その場」に変わる
            Assert.AreEqual(9, s.PlannedEnemyMove);
            Assert.IsNull(s.EnemyGaze);

            s.PendingPlayerMove = 2;
            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn());
            Assert.AreEqual(9, s.EnemyPosition);
        }

        [Test]
        public void Fog_HidesGazeOnlyWhenEnemyIsHidden()
        {
            // 21 階 (霧、見える範囲は自分の周り 1 マス) + 選択 Normal → 実効 Normal
            var far = NewSession(CharacterType.Hero, AILevel.Normal, new FakeRandom());
            far.StartGame(21, 1, 9);
            Assert.AreEqual(SpecialRule.Fog, far.CurrentSpecialRule);
            Assert.IsFalse(far.IsCellVisible(9), "前提: 9 は霧で見えない");
            Assert.IsNull(far.EnemyGaze);

            var near = NewSession(CharacterType.Hero, AILevel.Normal, new FakeRandom());
            near.StartGame(21, 1, 5);
            Assert.IsTrue(near.IsCellVisible(5));
            Assert.AreEqual(GazeDirection.Up, near.EnemyGaze); // 5 → 2 (同距離の 2,4 は上が先)
        }

        [Test]
        public void GazeIsNull_WhenNotPlayingOrFloorCleared()
        {
            var s = NewSession(CharacterType.Hero, AILevel.Hard, new FakeRandom()); // floor1 + Hard → Normal
            s.StartGame(1, 1, 9);
            Assert.AreEqual(GazeDirection.Up, s.EnemyGaze); // 9 → 6

            s.TurnCount = s.MaxTurns; // 階層クリア後 (次の階の配置前)
            Assert.IsNull(s.EnemyGaze);

            s.TurnCount = 0;
            s.Status = GameStatus.Paused;
            Assert.IsNull(s.EnemyGaze);
        }

        [Test]
        public void ResidualVeil_StillForcesEasy_EvenIfPlanWasRead()
        {
            // #2 残像のヴェール (Unity 独自レリック) は、斜め移動したかどうかを締めでしか知れない。
            // レリックの効果を保つため、そのターンだけ予告と違う動きになりうる (unity/PARITY_GAPS.md A 表)。
            // floor36 + 選択 Hard → 実効 Hard。enemy=6, player=1 は Hard なら 5、Easy (roll=0.0 で追跡) なら 3。
            var s = NewSession(CharacterType.Thief, AILevel.Hard, new FakeRandom(doubles: new[] { 0.0 }));
            s.Relics.ThiefResidualVeil = true;
            s.StartGame(36, 1, 6);
            Assert.AreEqual(5, s.PlannedEnemyMove);

            s.PendingPlayerMove = 5; // 1→5 は斜め移動 (盗賊)
            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn());
            Assert.AreEqual(3, s.EnemyPosition);
        }
    }
}
