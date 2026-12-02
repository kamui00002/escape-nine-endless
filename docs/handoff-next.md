# 引き継ぎメモ: 次のセッションでやるコード作業

作成: 2026-12-02 / ブランチ: `claude/sharp-sagan-ynlb48`(main から 5 コミット先、PR 未作成)

全体の計画と決定事項は `docs/plan-update.md`。このメモは「次に手を動かす人」向けの作業一覧。

## 先に知っておくこと

- コミット `97b9aa4`(入口の修正一式)は **一度もビルドしていない**。作業した環境に Xcode が無かった。最初にやるのはビルドと、`docs/plan-update.md` 4 章の確認表。
- ユーザーは個人開発で、夜だけ作業する。質問は選択式のダイアログで出すと答えやすい。
- プロジェクトの決まりは `CLAUDE.md`(バランス定数は `Constants.swift`、レイアウトは `ResponsiveLayout` 経由、新しい View には iPhone / iPad の `#Preview`、コミットは日本語のコンベンショナルコミット)。
- ユーザーの明示が無い限り PR は作らない。

## 作業一覧(上から順)

### 1. ビルドを通す(最優先)

```bash
cd EscapeNine-endless-
xcodebuild -scheme EscapeNine-endless- -destination 'id=5B405E6E-0F9F-4715-A97C-D2E85987CB53' build
```

エラーが出やすいと見ている所:

| 場所 | 懸念 |
|---|---|
| `GameViewModel.onTurnDeadline` の `isGraceIdle ? (isValid: true, shouldConsumeSkill: false) : validateMove(...)` | 三項演算子でのタプル型の一致 |
| `Achievement.checkAchievements` 内のローカル関数 `cleared(_:)` | `@MainActor` クラス内のネスト関数 |
| `HomeView` の `.onChange(of: showOnboardingTutorialV1_1)` で `path.append` | フルスクリーンを閉じる途中の画面遷移。動かなければ少し遅延させる |
| `GameView` の `gameStartCountdownOverlay.allowsHitTesting(...)` | 「GO!」表示中に盤面が押せるか |
| `ResultView` の `defeatReason == .caughtByEnemy` | `DefeatReason?` との比較 |

`EscapeNine-endless-Tests/` は Xcode プロジェクトに組み込まれていない(pbxproj に参照なし)。テストを足すなら、先にターゲットへの追加が要る。

### 2. 入口の残り(計画①の積み残し)

- 英語対応。**英訳の対応表と、組み込み時の注意(実績の保存キーなど)は `docs/localization-en.md` にある。** String Catalog を追加し、View に直書きの日本語(`Text("...")`、`GameButton(title:)`、`Character` / `Skill` / `Achievement` の名前と説明、通知文、シェア文)を移す。プロジェクトの `developmentRegion` は `en`、`knownRegions` は `en, Base` のみ。日本語を基準言語にするか要判断。
- 無効なマスを押したときの反応(`GridCellView` は `disabled` で無反応。横に震える、動けるマスを強く光らせる)。
- 曲の再生速度を階の BPM に合わせる(`AudioManager` の `bgmPlayer` に `enableRate` と `rate`。曲の基準 BPM は定数に)。カウント音の 1 拍目と曲の頭を揃える。
- リザルトで負けた瞬間の盤面を見せる。「自己ベスト!」と「NEW RECORD!」の二重表示を 1 つに。次の目標を 1 行出す。
- ホームの整理(ボタン 8 個 → 大きな「あそぶ」+ 下部アイコン 4 つ)。`eg_home_button_tapped` の数字を見てから。
- 通知の許可を起動時から「初めて自己ベストを更新した直後」へ移す。レビュー依頼(`requestReview`)も同じ場面に。

### 3. 素材の組み込み(ユーザーが選んだあと)

- 曲 A(1〜50 階)、B(51 階以降)、効果音 6 種。リンクは `docs/plan-update.md` 6 章。テイクはユーザーが選ぶ。効果音は指定より長いので切り詰める。
- `AudioManager.BGMType.forFloor` は現在 1〜30 / 31〜60 / 61〜 の 3 区分。2 区分に変える。
- キャラ画像: 全身 9 枚は新しい絵柄に差し替え済み(コミット `e6408a3`、512px、ファイル名は従来どおり)。ビルドでの表示確認は未。
- 顔アイコン(256px)を 6 枚追加済み。**画像を入れただけで、コードからはまだ使っていない。**

  | アセット名 | 使う場面 |
  |---|---|
  | `face_hero_normal` | 盤面の勇者(通常) |
  | `face_hero_panic` | 鬼が隣のマスに居るとき |
  | `face_hero_defeated` | 捕まったとき(目がぐるぐる) |
  | `face_hero_cheer` | 階層クリア、JUST |
  | `face_red_oni_normal` | 盤面の赤鬼(通常) |
  | `face_red_oni_fall` | ニアミスで空振りしたとき |
  | `face_blue_oni_glare` / `_fall` / `_chomp` / `_smug` | 青鬼: にらむ(隣接時)/ 空振り / パクッ / 得意顔。通常顔は未作成 |
  | `face_skeleton_glare` / `_fall` | 骸骨: にらむ / 空振り。通常顔、パクッ、得意顔は未作成 |

- 顔アイコンの組み込みでやること:
  - 盤面(`GridCellView` の `playerSprite` / `enemySprite`)は顔アイコンを表示し、全身はホーム、キャラ選択、リザルトで使う。
  - 表情は状況で切り替える。アセット名は `face_<キャラ>_<表情>`。該当する表情が無ければ `face_<キャラ>_normal`、それも無ければ全身の絵に戻す(顔アイコンが未作成のキャラがあるため)。
  - `OnboardingTutorialView` は `Image("hero")` / `Image("red_oni")` を直書きしている。
- まだ無い絵(ユーザーが ChatGPT で作成中): 赤鬼の `glare`(作り直し)、`chomp`、`smug`。骸骨の `chomp`、`smug`。ドラゴンの表情一式。盗賊、魔法使い、エルフ、ナイト、青鬼、骸骨、ドラゴンの `normal`。届いたら 256px に縮小して同じ命名で追加する。

- アプリアイコンは案 A(赤鬼の顔、`marketing/icon-candidates/icon-A-oni-face.png`)に決定。首飾りの下端と左右の髪が切れているので、顔を 5% ほど小さくして中央に寄せた仕上げ版を作り、`Assets.xcassets/AppIcon.appiconset/AppIcon.png`(1024×1024)を差し替える。元の顔画像は 256px に縮小したものしかリポジトリに無いので、高解像度が要る場合はユーザーに元画像(ChatGPT で作成した 1254px)をもらう。

### 4. 2 か月目: ゲームの中身

`docs/plan-update.md` 5 章「2 か月目」のとおり。順番は、鬼の予告 → 宝とスタイル点 → 鬼の種類ごとの動き → 有料キャラの調整 → 段位と週間ランキング。

設計の前提になる検証結果:

- Normal / Hard の鬼からは、全 72 配置で永久に逃げられる。
- 両者が毎ターン必ず 1 マス動くので、距離の偶奇が変わらない。初期配置の 56% は同じマスに来ない。足踏み(1〜3 階)、拘束、斜めに動く鬼は偶奇を変える。
- Easy は 65% ランダムで、避けようのない事故が起きる唯一の強さ。

### 5. 今回の修正で仕様が変わった点(触るときの注意)

- `nextFloor()` は `showFloorClear == true` のときだけ動く(自動進行とボタンの二重呼び出し防止)。
- 勝利時の `currentFloor` は 100(以前は 101)。
- `endGame` はデイリーのとき、ランキング送信と実績判定をしない。`lastRunWasDaily` を `GameView` が見て最高記録の更新を止める。
- `AIEngine.calculateNextMove` に `blocked:`(消失マス)が増えた。
- 全画面広告は `AdMobService.registerGameEndAndShouldShowInterstitial()` が true のときだけ。プレイ回数は UserDefaults の `adGamesPlayedCount`。
- `hasPlayedFirstGame`(AppStorage)が false の間、`GameView` は準備画面を出さずに開始する。

## ユーザー側で止まっていること

Mac でのビルド確認 / Firestore 規則のデプロイ / 広告の停止 / 曲と効果音のテイク選び / キャラ絵の見比べ / App Store Connect の数字確認。詳細は `docs/plan-update.md` 8 章。

## 関連する文書

- `docs/localization-en.md` — 画面の文言の英訳表、ストアの英語文、組み込み時の注意
- `docs/store-assets-plan.md` — アイコン 3 案(`marketing/icon-candidates/`)とストア画像 5 枚の構成
- `docs/video-plan.md` — 短い動画 6 本の台本
