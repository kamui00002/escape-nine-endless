// EntryGraceTests.cs
// 入口の離脱対策 (Swift 97b9aa4) のうち、ルール本体の回帰テスト。
//   - 1〜3 階 (GameConfig.NoTimeoutFloorLimit) は、選ばずに締切を迎えても負けない = その場で足踏み
//   - 足踏みでも鬼は予告どおりに動く。ターンは数えない。捕まれば負け
//   - 階の最初の 1 手は待つ (待つ判断は GameController、印は GameSession)
// FakeRandom は AIEngineTests.cs のもの (internal, 同一アセンブリ内で再利用)。
//
// 盤面:
//   1 2 3
//   4 5 6
//   7 8 9

using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class EntryGraceTests
    {
        // floor1〜3 + 選択 Hard → 実効 Normal (最短で寄る・同距離は上→下→左→右の順で先のもの)
        private static GameSession NewSession(CharacterType type = CharacterType.Hero)
        {
            return new GameSession(Character.GetCharacter(type), AILevel.Hard, new AIEngine(new FakeRandom()), new FakeRandom());
        }

        // MARK: - 足踏み

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void Idle_OnEarlyFloors_OnlyEnemyMoves(int floor)
        {
            var s = NewSession();
            s.StartGame(floor, 1, 9);
            int planned = s.PlannedEnemyMove;
            Assert.AreNotEqual(9, planned, "前提: 鬼は動く");

            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn());
            Assert.AreEqual(GameStatus.Playing, s.Status);
            Assert.AreEqual(1, s.PlayerPosition, "自分はその場");
            Assert.AreEqual(planned, s.EnemyPosition, "鬼は予告どおりに動く");
            Assert.AreEqual(0, s.TurnCount, "足踏みのターンは数えない (逃げた回数だけがクリアに近づく)");
            Assert.IsNull(s.LastDefeatReason);
        }

        [Test]
        public void Idle_FromFloor4_IsTimeOut()
        {
            var s = NewSession();
            s.StartGame(GameConfig.NoTimeoutFloorLimit + 1, 1, 9);

            Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn());
            Assert.AreEqual(DefeatReason.TimeOut, s.LastDefeatReason);
            Assert.AreEqual(9, s.EnemyPosition, "時間切れでは鬼も動かない");
        }

        [Test]
        public void Idle_NeverClearsFloor()
        {
            var s = NewSession();
            s.StartGame(1, 1, 9);
            s.TurnCount = s.MaxTurns - 1;

            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn(), "あと 1 ターンでも、足踏みではクリアしない");
            Assert.AreEqual(s.MaxTurns - 1, s.TurnCount);
        }

        [Test]
        public void Idle_PlansAgainNextTurn()
        {
            // ターンを数えなくても予告は決め直す (前の予告を使い回さない)
            var s = NewSession();
            s.StartGame(1, 1, 9);
            s.ResolveTurn();
            int enemy = s.EnemyPosition;
            int planned = s.PlannedEnemyMove;
            Assert.AreEqual(1, GameSession.ChebyshevDistance(enemy, planned), "次の一手は今の鬼の隣");
            s.ResolveTurn();
            Assert.AreEqual(planned, s.EnemyPosition);
        }

        [Test]
        public void Idle_DoingNothingGetsCaught()
        {
            var s = NewSession();
            s.StartGame(1, 1, 3);
            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn());
            Assert.AreEqual(2, s.EnemyPosition);

            Assert.AreEqual(TurnResult.Defeated, s.ResolveTurn());
            Assert.AreEqual(DefeatReason.CaughtByEnemy, s.LastDefeatReason, "時間切れではなく、捕まった");

            var snap = s.LastDefeatSnapshot;
            Assert.IsNotNull(snap);
            Assert.AreEqual(1, snap.PlayerFrom);
            Assert.AreEqual(1, snap.PlayerTo);
            Assert.AreEqual(2, snap.EnemyFrom);
            Assert.AreEqual(1, snap.EnemyTo);
            CollectionAssert.AreEqual(new[] { 4 }, snap.SafeCells, "2 はすれ違い、1 は居たマスそのもの");
        }

        [Test]
        public void Idle_CollisionIsAbsorbedByInvisible()
        {
            var s = NewSession(CharacterType.Wizard);
            s.StartGame(1, 1, 2); // 鬼は 1 へ来る

            Assert.AreEqual(TurnResult.Continued, s.ResolveTurn());
            Assert.AreEqual(1, s.SkillUsageCount, "足踏み中の衝突も透明化で吸収する");
            Assert.AreEqual(0, s.TurnCount);
        }

        [Test]
        public void Idle_KeepsDashActive()
        {
            var s = NewSession();
            s.StartGame(1, 1, 9);
            s.ActivateSkill();
            Assert.IsTrue(s.IsSkillActive, "前提: ダッシュ発動中");

            s.ResolveTurn();
            Assert.IsTrue(s.IsSkillActive, "足踏みではダッシュを取り消さない");
            Assert.AreEqual(0, s.SkillUsageCount);
        }

        [Test]
        public void Idle_CountsDownBind()
        {
            var s = NewSession(CharacterType.Elf);
            s.StartGame(1, 1, 9);
            s.BindEnemy();

            s.ResolveTurn();
            Assert.AreEqual(9, s.EnemyPosition);
            Assert.AreEqual(GameConfig.BindDurationTurns - 1, s.EnemyStoppedTurns);
        }

        // MARK: - 最初の 1 手を待つ印

        [Test]
        public void WaitingForFirstMove_UntilMoveIsAccepted()
        {
            var s = NewSession();
            s.StartGame(1, 1, 9);
            Assert.IsTrue(s.IsWaitingForFirstMove);

            Assert.IsFalse(s.SelectMove(5, TimingGrade.Just), "前提: 勇者は斜めに動けない");
            Assert.IsTrue(s.IsWaitingForFirstMove, "受け付けなかったタップでは待ちを終えない");

            Assert.IsTrue(s.SelectMove(2, TimingGrade.Miss));
            Assert.IsFalse(s.IsWaitingForFirstMove);

            s.ResolveTurn();
            Assert.IsFalse(s.IsWaitingForFirstMove, "待つのは階の最初の 1 手だけ");

            s.NextFloor();
            Assert.IsTrue(s.IsWaitingForFirstMove, "次の階でもまた待つ");
        }
    }
}
