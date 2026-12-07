// PlayableLayoutTests.cs
// 階の始まりに「動けない配置」が出ないことの担保 (Swift: GameViewModel.nextFloor / ensurePlayableLayout、97b9aa4)。
// 上下左右で消えていないマス (鬼が居るマスも数える) が MinLegalMovesAtSpawn 以上あること。
// 乱数は固定シードにして、落ちたときに同じ配置を再現できるようにする。

using System.Linq;
using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class PlayableLayoutTests
    {
        private const int MinLegalMoves = 2; // Swift: Constants.minLegalMovesAtSpawn。定数を参照せず、値を変えたら落ちるように書く
        private const int Runs = 300;

        private static GameSession NewSession(int seed)
        {
            return new GameSession(Character.GetCharacter(CharacterType.Hero), AILevel.Normal,
                new AIEngine(new SystemRandomSource(seed)), new SystemRandomSource(seed));
        }

        private static void AssertPlayable(GameSession s, string context)
        {
            string board = $"{context} floor={s.CurrentFloor} player={s.PlayerPosition} enemy={s.EnemyPosition} " +
                           $"disappeared=[{string.Join(",", s.DisappearedCells.OrderBy(c => c))}]";
            Assert.AreNotEqual(s.PlayerPosition, s.EnemyPosition, "自分と鬼が同じマス: " + board);
            Assert.IsFalse(s.DisappearedCells.Contains(s.PlayerPosition), "自分のマスが消えている: " + board);
            Assert.IsFalse(s.DisappearedCells.Contains(s.EnemyPosition), "鬼のマスが消えている: " + board);

            var legal = GameEngine.GetAvailableMoves(s.PlayerPosition).Where(p => !s.DisappearedCells.Contains(p)).ToList();
            Assert.GreaterOrEqual(legal.Count, MinLegalMoves, "動ける先が足りない: " + board);
            Assert.IsTrue(legal.Any(p => p != s.EnemyPosition), "鬼の居ない逃げ場が無い: " + board);
        }

        [Test]
        public void NextFloor_AlwaysLeavesLegalMoves_OnDisappearFloors()
        {
            for (int seed = 0; seed < Runs; seed++)
            {
                var s = NewSession(seed);
                s.StartGame(40);
                while (s.CurrentFloor < GameConfig.MaxFloors)
                {
                    Assert.AreEqual(FloorAdvanceResult.Advanced, s.NextFloor());
                    AssertPlayable(s, $"seed={seed}");
                }
            }
        }

        [Test]
        public void StartGame_AlwaysLeavesLegalMoves_OnDisappearFloors()
        {
            foreach (int floor in new[] { 41, 56, 71, 86, 100 })
            {
                for (int seed = 0; seed < Runs; seed++)
                {
                    var s = NewSession(seed);
                    s.StartGame(floor);
                    AssertPlayable(s, $"seed={seed}");
                }
            }
        }

        [Test]
        public void NextFloor_AlwaysLeavesLegalMoves_WithAbyssRoute()
        {
            // 深淵ルートは特殊ルールを 1 段階前倒しするので、21〜40 階でもマスが消える
            bool sawDisappearBefore41 = false;
            for (int seed = 0; seed < Runs; seed++)
            {
                var s = NewSession(seed);
                s.StartGame(20);
                while (s.CurrentFloor < GameConfig.MaxFloors)
                {
                    s.NextFloor(RouteChoice.Abyss);
                    AssertPlayable(s, $"abyss seed={seed}");
                    if (s.CurrentFloor < GameConfig.DisappearStartFloor && s.DisappearedCells.Count > 0) sawDisappearBefore41 = true;
                }
            }
            Assert.IsTrue(sawDisappearBefore41, "前提: 深淵ルートで 41 階より前にマスが消えること");
        }

        [Test]
        public void NextFloor_KeepsStartDistanceRelic_AndLegalMoves()
        {
            // #10 護りの起点 (開始距離 2 以上) と両立する
            for (int seed = 0; seed < Runs; seed++)
            {
                var s = NewSession(seed);
                s.Relics.MinStartDistance = 2;
                s.StartGame(40);
                while (s.CurrentFloor < GameConfig.MaxFloors)
                {
                    s.NextFloor();
                    AssertPlayable(s, $"#10 seed={seed}");
                    // 自分が中央 (5) のときは、どのマスも距離 1 なので条件を満たせない
                    if (s.PlayerPosition != 5)
                    {
                        Assert.GreaterOrEqual(GameSession.ChebyshevDistance(s.PlayerPosition, s.EnemyPosition), 2,
                            $"seed={seed} floor={s.CurrentFloor} player={s.PlayerPosition} enemy={s.EnemyPosition}");
                    }
                }
            }
        }

        [Test]
        public void NextFloor_DisappearCountFollowsStageAndRelic()
        {
            // 守りを入れても、消えるマスの数は階の段階どおり (#7 地固めの護符なら 1 つ少ない)。
            // 30 回の作り直しでも足りないときだけ隣を戻すので、まれに少なくなるのは許す。
            foreach (int reduction in new[] { 0, 1 })
            {
                int total = 0, exact = 0;
                for (int seed = 0; seed < Runs; seed++)
                {
                    var s = NewSession(seed);
                    s.Relics.DisappearCellReduction = reduction;
                    s.StartGame(85);
                    s.NextFloor(); // 86 階: 4 マス消える
                    total++;
                    Assert.LessOrEqual(s.DisappearedCells.Count, 4 - reduction);
                    if (s.DisappearedCells.Count == 4 - reduction) exact++;
                }
                Assert.GreaterOrEqual(exact, total * 95 / 100, $"reduction={reduction}: 作り直しがほとんど効いていない");
            }
        }

        [Test]
        public void EnsurePlayable_RestoresNeighbors_WhenRerollsNeverHelp()
        {
            // 乱数がいつも 0 だと、何度作り直しても 1 の隣の 2 が消える。30 回で諦めて隣を戻す (Swift: ensurePlayableLayout の最後)。
            var s = new GameSession(Character.GetCharacter(CharacterType.Hero), AILevel.Normal,
                new AIEngine(new FakeRandom()), new FakeRandom());
            s.StartGame(41, 1, 9);
            CollectionAssert.IsEmpty(s.DisappearedCells);
            AssertPlayable(s, "FakeRandom=0");
        }
    }
}
