// UnavailableTapFxTests.cs
// 動けないマスを押したときの、マスの横揺れと「動けるマスが光る」(Swift 998fd33: GridCellView の InvalidTapShake / hintFlash)。

using NUnit.Framework;
using UnityEngine;
using EscapeNine.Core;
using EscapeNine.Runtime.Stage;

namespace EscapeNine.Tests.EditMode
{
    public class UnavailableTapFxTests
    {
        private static readonly Vector3 Center = new Vector3(1.1f, 0f, -1.1f);

        private GameObject _root;
        private TileView _tile;
        private Transform _tileRoot;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("UnavailableTapFxTests");
            _tile = TileView.Create(_root.transform, 9, Center);
            _tileRoot = _root.transform.GetChild(0);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
        }

        private static CellVisual Cell(bool available, bool visible = true, bool disappeared = false, bool disabled = false) => new CellVisual
        {
            IsAvailable = available, IsVisible = visible, IsDisappeared = disappeared, Disabled = disabled
        };

        private float OffsetX => _tileRoot.localPosition.x - Center.x;

        [Test]
        public void Shake_GoesThreeRoundTrips_AndReturnsToCenter()
        {
            float width = TileView.Footprint * GameConfig.InvalidTapShakeRatio;
            float step = GameConfig.InvalidTapShakeDuration / 12f; // 1 往復を 4 つに分けた 1 つ

            _tile.Shake();
            for (int trip = 0; trip < 3; trip++)
            {
                _tile.Tick(step, 0f);
                Assert.AreEqual(width, OffsetX, 0.001f, $"{trip + 1} 往復目の右端");
                _tile.Tick(step * 2f, 0f);
                Assert.AreEqual(-width, OffsetX, 0.001f, $"{trip + 1} 往復目の左端");
                _tile.Tick(step, 0f);
            }
            _tile.Tick(0.01f, 0f);
            Assert.AreEqual(Center, _tileRoot.localPosition, "元の位置に戻る");
        }

        [Test]
        public void ResetFx_StopsShakeAndFlash()
        {
            _tile.Render(Cell(available: true));
            _tile.Shake();
            _tile.FlashIfAvailable();
            _tile.Tick(0.12f, 0f);
            Assert.AreNotEqual(0f, _tile.HintLevel, "前提: 光っている");

            _tile.ResetFx();
            Assert.AreEqual(Center, _tileRoot.localPosition);
            Assert.AreEqual(0f, _tile.HintLevel);
            _tile.Tick(0.02f, 0f);
            Assert.AreEqual(Center, _tileRoot.localPosition, "次のコマで揺れ直さない");
        }

        [Test]
        public void Flash_RisesIn012_FadesOutBy050()
        {
            _tile.Render(Cell(available: true));
            _tile.FlashIfAvailable();
            _tile.Tick(0.12f, 0f);
            Assert.AreEqual(1f, _tile.HintLevel, 0.001f);
            _tile.Tick(0.03f, 0f);
            Assert.AreEqual(1f, _tile.HintLevel, 0.001f, "0.15 秒までは光ったまま");
            _tile.Tick(0.2f, 0f);
            Assert.That(_tile.HintLevel, Is.GreaterThan(0f).And.LessThan(1f));
            _tile.Tick(0.2f, 0f);
            Assert.AreEqual(0f, _tile.HintLevel);
        }

        [Test]
        public void Flash_OnlyOnVisibleAvailableCells()
        {
            foreach (var cell in new[] { Cell(false), Cell(true, visible: false), Cell(true, disappeared: true), Cell(true, disabled: true) })
            {
                _tile.Render(cell);
                _tile.FlashIfAvailable();
                _tile.Tick(0.12f, 0f);
                Assert.AreEqual(0f, _tile.HintLevel);
            }
        }
    }
}
