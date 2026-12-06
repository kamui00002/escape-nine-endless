// DefeatBoardWidget.cs
// Swift 正本: Views/Result/DefeatBoardView.swift (ブランチ claude/sharp-sagan-ynlb48 のコミット 998fd33 / 0e00211)。
// リザルトに出す「負けた瞬間の盤面」。自分と鬼がどこからどこへ動いたか、どのマスなら助かったかを 1 枚で見せる。
//
// - 毎フレーム処理を持たないので MonoBehaviour ではなく素のクラス (BPMInfoWidget と同じ作り)。
// - App.I を読まない。盤面と絵を渡せば描けるので、Editor の一時スクリプトから単体で撮れる。
// - 盤面は AspectRatioFitter で常に正方形 (Swift: frame(width: size, height: size)。TutorialScreen と同じ作法)。
// - Swift の角丸は、Unity 版の方針 (角丸にせず四角のまま) に合わせて四角にする。
// - ✓ と × は SF Symbols。DotGothic16 に ✓ の字形が無いので、細い棒を回して描く。
// - Swift の VoiceOver 用ラベル (accessibilityLabel) は、Unity 版に読み上げの仕組みが無いので置かない。

using EscapeNine.Core;
using UnityEngine;
using UnityEngine.UI;

namespace EscapeNine.Runtime.UI
{
    public sealed class DefeatBoardWidget
    {
        // Swift: spacing = size * 0.03, cellSize = (size - spacing * 2) / 3
        private const float SpacingRatio = 0.03f;
        private const float CellRatio = (1f - SpacingRatio * 2f) / 3f;

        // Swift: lineWidth 1 / 2 (セル一辺 ≒ 40pt に対して)
        private const float BorderThin = 0.025f;
        private const float BorderThick = 0.05f;

        private sealed class Cell
        {
            public Image Fill;
            public Image[] Border;     // 上・下・左・右
            public RectTransform[] BorderRt;
            public GameObject Gone;    // 消失マスの ×
            public GameObject Check;   // 助かったマスの ✓
            public Image Origin;       // 動く前に居たマス (薄く残す)
            public Image Enemy;
            public Image Player;
            public RectTransform PlayerRt;
        }

        private readonly Cell[] _cells = new Cell[GameConfig.GridSize + 1]; // 1..9 を使う

        /// <summary>配置用 (呼び出し側が UIFactory.Place で置く領域。中の盤面はこの領域に収まる正方形)。</summary>
        public RectTransform Rect { get; }

        public DefeatBoardWidget(Transform parent)
        {
            Rect = UIFactory.Panel(parent, "DefeatBoardArea");

            RectTransform board = UIFactory.Panel(Rect, "DefeatBoard");
            var fitter = board.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;

            for (int position = 1; position <= GameConfig.GridSize; position++)
            {
                _cells[position] = BuildCell(board, position);
            }
        }

        private static Cell BuildCell(RectTransform board, int position)
        {
            // position は 1..9 で左上起点。Unity は左下原点なので行を上下反転して置く。
            int rowFromTop = (position - 1) / GameConfig.GridColumns;
            int col = (position - 1) % GameConfig.GridColumns;
            float cx = CellRatio * 0.5f + col * (CellRatio + SpacingRatio);
            float cy = 1f - (CellRatio * 0.5f + rowFromTop * (CellRatio + SpacingRatio));

            RectTransform root = UIFactory.Panel(board, "Cell" + position);
            UIFactory.Place(root, cx, cy, CellRatio, CellRatio);

            var cell = new Cell();
            cell.Fill = UIFactory.ColorRect(root, "Fill", UITheme.Grid);
            UIFactory.Place((RectTransform)cell.Fill.transform, 0.5f, 0.5f, 1f, 1f);

            string[] sides = { "Top", "Bottom", "Left", "Right" };
            cell.Border = new Image[4];
            cell.BorderRt = new RectTransform[4];
            for (int i = 0; i < 4; i++)
            {
                cell.Border[i] = UIFactory.ColorRect(root, "Border" + sides[i], Color.white);
                cell.BorderRt[i] = (RectTransform)cell.Border[i].transform;
            }

            // 消失マスの ×。Swift: xmark (thin)、一辺の 0.3、warning の 40%
            RectTransform gone = UIFactory.Panel(root, "Gone");
            UIFactory.Place(gone, 0.5f, 0.5f, 0.30f, 0.30f);
            Color goneColor = UITheme.WithAlpha(UITheme.Warning, 0.4f);
            Stroke(gone, "A", 0f, 0f, 1f, 1f, 0.07f, goneColor);
            Stroke(gone, "B", 0f, 1f, 1f, 0f, 0.07f, goneColor);
            cell.Gone = gone.gameObject;

            // 助かったマスの ✓。Swift: checkmark (bold)、一辺の 0.34、success
            RectTransform check = UIFactory.Panel(root, "Check");
            UIFactory.Place(check, 0.5f, 0.5f, 0.34f, 0.34f);
            Stroke(check, "Short", 0.08f, 0.50f, 0.38f, 0.20f, 0.15f, UITheme.Success);
            Stroke(check, "Long", 0.38f, 0.20f, 0.94f, 0.84f, 0.15f, UITheme.Success);
            cell.Check = check.gameObject;

            // 動く前のマス (一辺の 0.7、不透明度 0.3)
            cell.Origin = UIFactory.SpriteImage(root, "Origin", null);
            cell.Origin.raycastTarget = false;
            UIFactory.Place((RectTransform)cell.Origin.transform, 0.5f, 0.5f, 0.70f, 0.70f);

            // 鬼 (一辺の 0.82)
            cell.Enemy = UIFactory.SpriteImage(root, "Enemy", null);
            cell.Enemy.raycastTarget = false;
            UIFactory.Place((RectTransform)cell.Enemy.transform, 0.5f, 0.5f, 0.82f, 0.82f);

            // 負けたマスの自分 (鬼の上に描く)
            cell.Player = UIFactory.SpriteImage(root, "Player", null);
            cell.Player.raycastTarget = false;
            cell.PlayerRt = (RectTransform)cell.Player.transform;

            return cell;
        }

        /// <summary>
        /// 正方形の箱の中に (x0,y0)→(x1,y1) の棒を描く (座標は箱の比率、左下原点)。
        /// 箱が正方形なので、比率の長さと角度がそのまま見た目になる。両端を太さの半分だけ伸ばして、つなぎ目を埋める。
        /// </summary>
        private static void Stroke(RectTransform box, string name, float x0, float y0, float x1, float y1,
            float thickness, Color color)
        {
            float dx = x1 - x0, dy = y1 - y0;
            float length = Mathf.Sqrt(dx * dx + dy * dy) + thickness;
            Image bar = UIFactory.ColorRect(box, name, color);
            var rt = (RectTransform)bar.transform;
            UIFactory.Place(rt, (x0 + x1) * 0.5f, (y0 + y1) * 0.5f, length, thickness);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
        }

        /// <summary>
        /// 盤面を描く。Swift: DefeatBoardView.body / cell(_:)。
        /// </summary>
        /// <param name="playerOrigin">動く前のマスに薄く残す絵 (Swift: playerSprite = 通常の顔)</param>
        /// <param name="playerDefeated">負けたマスに居る自分の絵 (Swift: playerDefeatedSprite)</param>
        /// <param name="enemy">鬼の絵 (Swift: enemySprite)</param>
        public void Render(DefeatSnapshot snapshot, Sprite playerOrigin, Sprite playerDefeated, Sprite enemy)
        {
            if (snapshot == null) return;

            for (int position = 1; position <= GameConfig.GridSize; position++)
            {
                Cell cell = _cells[position];
                bool isEnemy = position == snapshot.EnemyTo;
                bool isPlayer = position == snapshot.PlayerTo;
                bool isPlayerOrigin = position == snapshot.PlayerFrom && snapshot.PlayerFrom != snapshot.PlayerTo;
                bool isSafe = snapshot.IsSafe(position);
                bool isGone = snapshot.IsDisappeared(position);

                cell.Fill.color = FillColor(isEnemy, isSafe, isGone);
                SetBorder(cell, StrokeColor(isEnemy, isSafe), isSafe || isEnemy ? BorderThick : BorderThin);

                cell.Gone.SetActive(isGone);
                cell.Check.SetActive(isSafe);

                // 動く前に居たマス (鬼が居るマスには重ねない)
                SetSprite(cell.Origin, isPlayerOrigin && !isEnemy ? playerOrigin : null, 0.3f);
                SetSprite(cell.Enemy, isEnemy ? enemy : null, 1f);

                // 鬼と同じマスなら右下に小さく重ねる (Swift: 0.45、offset +0.24, +0.24。SwiftUI の y は下向き)
                SetSprite(cell.Player, isPlayer ? playerDefeated : null, 1f);
                if (isPlayer)
                {
                    if (isEnemy) UIFactory.Place(cell.PlayerRt, 0.74f, 0.26f, 0.45f, 0.45f);
                    else UIFactory.Place(cell.PlayerRt, 0.5f, 0.5f, 0.78f, 0.78f);
                }
            }
        }

        private static void SetSprite(Image image, Sprite sprite, float alpha)
        {
            image.sprite = sprite;
            image.color = new Color(1f, 1f, 1f, alpha);
            // 絵が無いときに白い四角が出ないよう、絵が無ければ描かない
            image.enabled = sprite != null;
        }

        private static void SetBorder(Cell cell, Color color, float thickness)
        {
            UIFactory.Place(cell.BorderRt[0], 0.5f, 1f - thickness * 0.5f, 1f, thickness);
            UIFactory.Place(cell.BorderRt[1], 0.5f, thickness * 0.5f, 1f, thickness);
            UIFactory.Place(cell.BorderRt[2], thickness * 0.5f, 0.5f, thickness, 1f);
            UIFactory.Place(cell.BorderRt[3], 1f - thickness * 0.5f, 0.5f, thickness, 1f);
            for (int i = 0; i < 4; i++) cell.Border[i].color = color;
        }

        // Swift: fillColor(isEnemy:isSafe:isGone:)
        private static Color FillColor(bool isEnemy, bool isSafe, bool isGone)
        {
            if (isGone) return UITheme.WithAlpha(UITheme.Disappeared, 0.8f);
            if (isEnemy) return UITheme.WithAlpha(UITheme.Enemy, 0.35f);
            if (isSafe) return UITheme.WithAlpha(UITheme.Success, 0.2f);
            return UITheme.Grid;
        }

        // Swift: strokeColor(isEnemy:isSafe:)
        private static Color StrokeColor(bool isEnemy, bool isSafe)
        {
            if (isEnemy) return UITheme.Enemy;
            if (isSafe) return UITheme.Success;
            return UITheme.WithAlpha(UITheme.GridBorder, 0.5f);
        }
    }
}
