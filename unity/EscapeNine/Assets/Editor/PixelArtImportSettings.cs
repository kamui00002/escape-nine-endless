// PixelArtImportSettings.cs
// Swift 正本: 対応コード無し (Xcode ではアセットカタログが自動処理)。
// Unity ではインポート設定を手動で毎回いじると漏れが出るため、AssetPostprocessor で
// Resources/Sprites 配下のテクスチャと Resources/Sounds/SFX 配下の音を自動設定する。
//
// - キャラの絵は 2026-12-06 に 64px のドット絵から、塗りの立体デフォルメ (全身 512px・顔アイコン 256px) に
//   差し替えた (Swift ブランチ claude/sharp-sagan-ynlb48 のコミット e6408a3 / 330cbff ほか)。
//   ドット絵用の Point フィルタだと縮小時にギザギザになるので、Bilinear + ミップマップにする
//   (盤面では 512px の絵をかなり小さく表示するため、ミップマップが無いとちらつく)。
//   クラス名はドット絵時代のまま (名前を変えると参照の付け替えが要るため)。
// - SFX はビート同期ゲームなので再生遅延が命: DecompressOnLoad で
//   再生時のデコード遅延をゼロにする (メモリ増は短尺 wav なので許容)。

using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace EscapeNine.EditorTools
{
    /// <summary>
    /// Resources/Sprites・Resources/Sounds/SFX へのアセット追加時に
    /// インポート設定を強制する (新規スプライト追加のたびの手動設定を排除)。
    /// </summary>
    public sealed class PixelArtImportSettings : AssetPostprocessor
    {
        private const string SpritesPathToken = "Resources/Sprites";
        private const string SfxPathToken = "Resources/Sounds/SFX";

        /// <summary>
        /// 盤面 (SpriteRenderer) での見た目の大きさを、旧ドット絵とそろえるための比率。
        /// 旧ドット絵は 64px の画像の中で絵が見えている高さが 56px だった (上下に余白)。
        /// 新しい絵は画像いっぱいに描かれているので、そのまま 1 unit にすると約 14% 大きくなり、
        /// 盤面の上端からはみ出す (PawnView のボス拡大で実際にはみ出した前例あり)。
        /// そこで「画像の一辺 = 64/56 unit ぶんの画素」として取り込み、見えている高さを 0.875 unit にそろえる。
        /// UI (Image) は枠の大きさで表示するので、この値の影響を受けない。
        /// </summary>
        private const float BoardVisibleHeightRatio = 56f / 64f;

        /// <summary>画像の大きさを読めなかったときの 1 unit あたりの画素数 (旧ドット絵の値)。</summary>
        private const float FallbackPixelsPerUnit = 64f;

        /// <summary>スプライト用テクスチャ: キャラの絵の設定を適用。</summary>
        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains(SpritesPathToken)) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single; // 1ファイル=1キャラの独立スプライト運用
            importer.filterMode = FilterMode.Bilinear;           // 塗りの絵なので補間する (ドット絵ではない)
            importer.mipmapEnabled = true;                       // 盤面で大きく縮小するので、ちらつき防止
            importer.alphaIsTransparency = true;                 // 縁に黒っぽい線が出るのを防ぐ
            importer.textureCompression = TextureImporterCompression.CompressedHQ; // iOS では ASTC 4x4 (無圧縮の 1/4)
            importer.spritePixelsPerUnit = PixelsPerUnitFor(assetPath);
        }

        /// <summary>
        /// 画像の一辺の画素数から、盤面での見た目の高さが旧ドット絵とそろう値を返す。
        /// TextureImporter.GetSourceTextureWidthAndHeight は取り込み完了前に呼ぶと例外になるため、
        /// PNG の先頭 (IHDR) から幅と高さを直接読む。
        /// </summary>
        private static float PixelsPerUnitFor(string path)
        {
            if (TryReadPngSize(path, out int width, out int height))
            {
                return Mathf.Max(width, height) / BoardVisibleHeightRatio;
            }
            Debug.LogWarning($"[PixelArtImportSettings] PNG の大きさを読めないため既定値を使う: {path}");
            return FallbackPixelsPerUnit;
        }

        /// <summary>PNG の IHDR (先頭 16〜23 バイト、ビッグエンディアン) から幅と高さを読む。</summary>
        private static bool TryReadPngSize(string path, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return false;

            try
            {
                var header = new byte[24];
                using (var stream = File.OpenRead(path))
                {
                    if (stream.Read(header, 0, header.Length) != header.Length) return false;
                }
                // 先頭 8 バイトは PNG の署名 (0x89 'P' 'N' 'G' ...)
                if (header[0] != 0x89 || header[1] != (byte)'P' || header[2] != (byte)'N' || header[3] != (byte)'G') return false;

                width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
                height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
                return width > 0 && height > 0;
            }
            catch (IOException)
            {
                return false;
            }
        }

        /// <summary>効果音: 低遅延再生設定を適用。</summary>
        private void OnPreprocessAudio()
        {
            if (!assetPath.Contains(SfxPathToken)) return;

            var importer = (AudioImporter)assetImporter;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad; // 再生瞬間のデコード遅延を排除
            importer.defaultSampleSettings = settings;
        }
    }
}
