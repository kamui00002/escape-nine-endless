// CharacterFace.cs
// Swift 正本: Utilities/CharacterFace.swift (FaceExpression / CharacterFace.imageName) と
// ViewModels/GameViewModel.swift の playerExpression / enemyExpression
// (ブランチ claude/sharp-sagan-ynlb48 のコミット 0e00211)。
//
// 盤面に出す顔アイコンの選び方。アセット名は "face_<キャラ>_<表情>" (キャラは SpriteName と同じ: hero, red_oni など)。
// その表情が無ければ "face_<キャラ>_normal"、それも無ければ全身の絵 (SpriteName) を使う。
// 顔アイコンが揃っていないキャラ (盗賊・魔法使い・エルフ・ナイト、鬼の通常顔の一部) があるため。
//
// Core は UnityEngine を参照しないので、「その画像があるか」の判定は呼び出し側 (Runtime) から関数で受け取る。

using System;

namespace EscapeNine.Core
{
    /// <summary>顔アイコンの表情。名前の小文字がアセット名の末尾になる (例: Panic → "face_hero_panic")。</summary>
    public enum FaceExpression
    {
        // 味方
        Normal,
        Panic,     // 鬼が上下左右の隣のマスに居る
        Defeated,  // 捕まった
        Cheer,     // 階層クリア、JUST、鬼の空振り
        // 鬼
        Glare,     // 隣のマスの獲物をにらむ
        Fall,      // 空振りして転ぶ
        Chomp,     // パクッと食べる
        Smug,      // 食べたあとの得意顔
    }

    public static class CharacterFace
    {
        /// <summary>アセット名に使う表情名 (Swift の rawValue と同じ小文字)。</summary>
        public static string ExpressionName(FaceExpression expression)
        {
            switch (expression)
            {
                case FaceExpression.Panic: return "panic";
                case FaceExpression.Defeated: return "defeated";
                case FaceExpression.Cheer: return "cheer";
                case FaceExpression.Glare: return "glare";
                case FaceExpression.Fall: return "fall";
                case FaceExpression.Chomp: return "chomp";
                case FaceExpression.Smug: return "smug";
                default: return "normal";
            }
        }

        /// <summary>
        /// 表示する画像名を返す。Swift: CharacterFace.imageName(for:expression:)。
        /// exists には「その名前の画像があるか」を渡す (Runtime では Resources に有るか)。
        /// </summary>
        public static string ResolveImageName(string spriteName, FaceExpression expression, Func<string, bool> exists)
        {
            string withExpression = "face_" + spriteName + "_" + ExpressionName(expression);
            if (exists(withExpression)) return withExpression;

            string normal = "face_" + spriteName + "_normal";
            if (exists(normal)) return normal;

            return spriteName;
        }

        /// <summary>
        /// 盤面のプレイヤーの表情。Swift: GameViewModel.playerExpression と同じ優先順。
        /// </summary>
        /// <param name="caughtOverlay">捕まった表示の最中 (Swift: showGameOverOverlay &amp;&amp; defeatReason == .caughtByEnemy)</param>
        /// <param name="floorClear">階層クリア表示の最中</param>
        /// <param name="justShowing">JUST 判定を表示している最中 (表示は 0.8 秒で消える)</param>
        /// <param name="enemyWhiff">鬼が、さっきまで自分の居たマスに飛び込んで空振りした直後</param>
        /// <param name="enemyAdjacent">鬼が上下左右の隣のマスに居る</param>
        public static FaceExpression PlayerExpression(
            bool caughtOverlay, bool floorClear, bool justShowing, bool enemyWhiff, bool enemyAdjacent)
        {
            if (caughtOverlay) return FaceExpression.Defeated;
            if (floorClear || justShowing || enemyWhiff) return FaceExpression.Cheer;
            if (enemyAdjacent) return FaceExpression.Panic;
            return FaceExpression.Normal;
        }

        /// <summary>
        /// 盤面の鬼の表情。Swift: GameViewModel.enemyExpression と同じ優先順。
        /// 拘束中 (enemyStoppedTurns &gt; 0) は隣に居てもにらまない。
        /// </summary>
        public static FaceExpression EnemyExpression(
            bool caughtOverlay, bool enemyWhiff, bool enemyAdjacent, int enemyStoppedTurns)
        {
            if (caughtOverlay) return FaceExpression.Chomp;
            if (enemyWhiff) return FaceExpression.Fall;
            if (enemyAdjacent && enemyStoppedTurns == 0) return FaceExpression.Glare;
            return FaceExpression.Normal;
        }

        /// <summary>
        /// 鬼が上下左右の隣のマスに居るか (次のターンで捕まりうる)。
        /// Swift: gameEngine.getAvailableMoves(from: playerPosition).contains(enemyPosition)。
        /// スキル (斜め移動・ダッシュ) の移動先は含めない基本 4 方向で判定する。
        /// </summary>
        public static bool IsEnemyAdjacent(int playerPosition, int enemyPosition)
        {
            return GameEngine.GetAvailableMoves(playerPosition).Contains(enemyPosition);
        }

        /// <summary>
        /// 鬼が、さっきまでプレイヤーが居たマスに飛び込んだか (= ギリギリでかわした)。
        /// Swift: nextEnemyPosition != previousEnemyPosition &amp;&amp; nextEnemyPosition == previousPlayerPosition。
        /// 鬼が動いていないとき (拘束中など) は空振りにしない。
        /// </summary>
        public static bool IsEnemyWhiff(int previousPlayerPosition, int previousEnemyPosition, int enemyPosition)
        {
            return enemyPosition != previousEnemyPosition && enemyPosition == previousPlayerPosition;
        }
    }

    /// <summary>鬼の目線の向き (次のターンに動く方向)。Swift: GazeDirection (コミット 3b40404)。</summary>
    public enum GazeDirection
    {
        Up,
        Down,
        Left,
        Right,
    }

    public static class GazeDirections
    {
        /// <summary>
        /// 3x3 の盤面で、from から隣の to へ動く向き。動かない・隣でないときは null。
        /// Swift: GazeDirection.init?(from:to:)。
        /// </summary>
        public static GazeDirection? From(int from, int to)
        {
            int fr = (from - 1) / 3, fc = (from - 1) % 3;
            int tr = (to - 1) / 3, tc = (to - 1) % 3;
            int dr = tr - fr, dc = tc - fc;
            if (dr == -1 && dc == 0) return GazeDirection.Up;
            if (dr == 1 && dc == 0) return GazeDirection.Down;
            if (dr == 0 && dc == -1) return GazeDirection.Left;
            if (dr == 0 && dc == 1) return GazeDirection.Right;
            return null;
        }

        /// <summary>上向きを 0 度とした時計回りの回転角。Swift: GazeDirection.degrees。</summary>
        public static float Degrees(GazeDirection direction)
        {
            switch (direction)
            {
                case GazeDirection.Right: return 90f;
                case GazeDirection.Down: return 180f;
                case GazeDirection.Left: return 270f;
                default: return 0f;
            }
        }
    }
}
