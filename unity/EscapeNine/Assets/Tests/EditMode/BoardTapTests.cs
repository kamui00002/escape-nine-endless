// BoardTapTests.cs
// 3D 盤面のタップが、どのマスを押したことになるか。カメラが低いので、コマの絵は奥のマスの大部分を隠す
// (2026-12-08 の実測で、中央にいると上のマスの 84% が自分のコマの当たり判定の陰)。

using NUnit.Framework;
using UnityEngine;
using EscapeNine.Core;
using EscapeNine.Runtime.Stage;

namespace EscapeNine.Tests.EditMode
{
    public class BoardTapTests
    {
        private BoardStage _stage;

        [SetUp]
        public void SetUp() => _stage = BoardStage.Create();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_stage.gameObject);

        private GameSession Place(CharacterType character, int player, int enemy)
        {
            var s = new GameSession(Character.GetCharacter(character), AILevel.Easy);
            s.StartGame(1);
            s.PlayerPosition = player;
            s.EnemyPosition = enemy;
            _stage.SnapNextRender();
            _stage.Render(s, false, null, null);
            Physics.SyncTransforms();
            return s;
        }

        /// <summary>ゲームと同じ向き (35° 見下ろし) の視線で、マスの面の手前寄りを押す。コマが手前のマスにいると、その陰になる所。</summary>
        private static Ray RayAt(int cell)
        {
            Vector3 target = BoardStage.WorldCenterOf(cell) + new Vector3(0f, 0.18f, -0.2f);
            Vector3 dir = Quaternion.Euler(35f, 0f, 0f) * Vector3.forward;
            return new Ray(target - dir * 10f, dir);
        }

        [Test]
        public void CellBehindPlayerPawn_IsTappable()
        {
            Place(CharacterType.Hero, player: 5, enemy: 9);
            Assert.AreEqual(2, _stage.ResolveTap(RayAt(2)), "自分のコマの頭ごしに、上のマスを押せる");
            Assert.AreEqual(5, _stage.ResolveTap(RayAt(5)), "自分のマスの床は自分のマス");
        }

        [Test]
        public void CellBehindEnemyPawn_IsTappable_UnlessEnemyCanBeBound()
        {
            Place(CharacterType.Hero, player: 1, enemy: 5);
            Assert.AreEqual(2, _stage.ResolveTap(RayAt(2)), "拘束できないキャラは、鬼の頭ごしに押せる");

            var elf = Place(CharacterType.Elf, player: 1, enemy: 5);
            Assert.AreEqual(5, _stage.ResolveTap(RayAt(2)), "拘束できるときは、鬼の絵を押したら鬼");

            elf.SkillUsageCount = elf.Skill.MaxUsage;
            _stage.Render(elf, false, null, null);
            Assert.AreEqual(2, _stage.ResolveTap(RayAt(2)), "使い切ったら、また押せる");

            var hero = Place(CharacterType.Hero, player: 1, enemy: 5);
            hero.Relics.PseudoBindCharges = 1; // レリック #17 心話の絆があれば、ほかのキャラも拘束できる
            _stage.Render(hero, false, null, null);
            Assert.AreEqual(5, _stage.ResolveTap(RayAt(2)));
        }

        [Test]
        public void OutsideBoard_IsNothing()
        {
            Place(CharacterType.Hero, player: 5, enemy: 9);
            Assert.IsNull(_stage.ResolveTap(new Ray(new Vector3(50f, 10f, 0f), Vector3.down)));
        }
    }
}
