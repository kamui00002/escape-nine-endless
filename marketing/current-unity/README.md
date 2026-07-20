# current-unity — 新 Unity 版マーケ素材（正）

✅ **広告・ストア用の素材は今後ここ（と `../screenshot-gen/`）だけを見る。**（2026-07-20）

現在 App Store 配信中の **Unity 版（3D 立体盤面 + 既存ドット絵キャラ流用）** に対応する素材群。

## 構成
| パス | 役割 |
|---|---|
| `prompt/` | 新 Seedance プロンプト（`escape-nine-15s-v6-unity.txt` 等） |
| `video/`  | 完成した新 Seedance 広告動画の置き場 |
| `refs/`   | Seedance に入力する参照画像スナップショット（キャラ + 3D 盤面フレーム） |

## 関連（生成物なので移動しない・ここから参照）
- Unity 生スクショ: `../screenshot-gen/public/screenshots/ja/*.png`
- 完成 App Store スクショ: `../screenshot-gen/output/`（iPad: `output-ipad/`）
- 生成ツール本体: `../screenshot-gen/`（`gen_screens.py` / `gen_ipad.py` は絶対パス直書きのため**移動禁止**）

## 見た目メモ（新 Unity 版）
- 盤面は **3D 等身大タイル + 暖色ライティング**（旧 2D ドット絵グリッドから刷新）
- **キャラ（勇者・赤鬼等）は旧ドット絵スプライトを流用**（`refs/` にスナップショット）
- HUD: 「階層 / BPM / 速度（Fast 等）」「ターン x/12」「ダッシュ n/n」「霧の呪い + 崩壊の罠」

## 旧素材（読まない）
旧 Swift 版ドット絵素材は `marketing/_ARCHIVE_swift-v1/`（gitignore 済み）。
