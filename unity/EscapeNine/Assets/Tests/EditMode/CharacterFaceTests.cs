// CharacterFaceTests.cs
// Swift 正本 (Utilities/CharacterFace.swift と GameViewModel.playerExpression / enemyExpression) と
// 同じ選び方・優先順になることを確かめる。

using System.Collections.Generic;
using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class CharacterFaceTests
    {
        // 実際に入っている顔アイコンの一部 (勇者は 4 表情、赤鬼は通常と空振りだけ)
        private static readonly HashSet<string> Existing = new HashSet<string>
        {
            "face_hero_normal", "face_hero_panic", "face_hero_defeated", "face_hero_cheer",
            "face_red_oni_normal", "face_red_oni_fall",
            "face_blue_oni_chomp",
        };

        private static string Resolve(string sprite, FaceExpression expression)
        {
            return CharacterFace.ResolveImageName(sprite, expression, Existing.Contains);
        }

        [Test]
        public void ResolveImageName_UsesExpressionFaceWhenPresent()
        {
            Assert.AreEqual("face_hero_panic", Resolve("hero", FaceExpression.Panic));
            Assert.AreEqual("face_red_oni_fall", Resolve("red_oni", FaceExpression.Fall));
        }

        [Test]
        public void ResolveImageName_FallsBackToNormalFace()
        {
            // 赤鬼のパクッ顔はまだ無い → 通常顔
            Assert.AreEqual("face_red_oni_normal", Resolve("red_oni", FaceExpression.Chomp));
        }

        [Test]
        public void ResolveImageName_FallsBackToFullBodyWhenNoFace()
        {
            // 盗賊は顔アイコンが無い → 全身の絵
            Assert.AreEqual("thief", Resolve("thief", FaceExpression.Panic));
            // 青鬼は通常顔が無い → ふだんは全身、表情があるときだけ顔
            Assert.AreEqual("blue_oni", Resolve("blue_oni", FaceExpression.Normal));
            Assert.AreEqual("face_blue_oni_chomp", Resolve("blue_oni", FaceExpression.Chomp));
        }

        [Test]
        public void PlayerExpression_FollowsSwiftPriority()
        {
            // 捕まった表示が最優先
            Assert.AreEqual(FaceExpression.Defeated,
                CharacterFace.PlayerExpression(true, true, true, true, true));
            // 階層クリア / JUST / 空振りは喜ぶ (隣に鬼が居ても)
            Assert.AreEqual(FaceExpression.Cheer, CharacterFace.PlayerExpression(false, true, false, false, true));
            Assert.AreEqual(FaceExpression.Cheer, CharacterFace.PlayerExpression(false, false, true, false, true));
            Assert.AreEqual(FaceExpression.Cheer, CharacterFace.PlayerExpression(false, false, false, true, true));
            // 隣に鬼 → 焦る
            Assert.AreEqual(FaceExpression.Panic, CharacterFace.PlayerExpression(false, false, false, false, true));
            Assert.AreEqual(FaceExpression.Normal, CharacterFace.PlayerExpression(false, false, false, false, false));
        }

        [Test]
        public void EnemyExpression_FollowsSwiftPriority()
        {
            Assert.AreEqual(FaceExpression.Chomp, CharacterFace.EnemyExpression(true, true, true, 0));
            Assert.AreEqual(FaceExpression.Fall, CharacterFace.EnemyExpression(false, true, true, 0));
            Assert.AreEqual(FaceExpression.Glare, CharacterFace.EnemyExpression(false, false, true, 0));
            // 拘束中は隣でもにらまない
            Assert.AreEqual(FaceExpression.Normal, CharacterFace.EnemyExpression(false, false, true, 2));
            Assert.AreEqual(FaceExpression.Normal, CharacterFace.EnemyExpression(false, false, false, 0));
        }

        [Test]
        public void IsEnemyAdjacent_IsOrthogonalOnly()
        {
            // 盤面: 1 2 3 / 4 5 6 / 7 8 9
            Assert.IsTrue(CharacterFace.IsEnemyAdjacent(5, 2));
            Assert.IsTrue(CharacterFace.IsEnemyAdjacent(5, 6));
            Assert.IsFalse(CharacterFace.IsEnemyAdjacent(5, 1)); // 斜めは隣に数えない
            Assert.IsFalse(CharacterFace.IsEnemyAdjacent(1, 3)); // 2 マス先
        }

        [Test]
        public void IsEnemyWhiff_RequiresEnemyToMoveIntoPlayersOldCell()
        {
            // 自分が 5→6、鬼が 4→5 = 空振り
            Assert.IsTrue(CharacterFace.IsEnemyWhiff(5, 4, 5));
            // 鬼が別のマスへ動いた
            Assert.IsFalse(CharacterFace.IsEnemyWhiff(5, 4, 7));
            // 鬼が動いていない (拘束中など) なら、同じマスでも空振りではない
            Assert.IsFalse(CharacterFace.IsEnemyWhiff(5, 5, 5));
        }
    }
}
