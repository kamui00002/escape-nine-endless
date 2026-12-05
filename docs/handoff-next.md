# 引き継ぎメモ: 次のセッションでやるコード作業

作成: 2026-12-02 / ブランチ: `claude/sharp-sagan-ynlb48`(main から 5 コミット先、PR 未作成)

全体の計画と決定事項は `docs/plan-update.md`。このメモは「次に手を動かす人」向けの作業一覧。

## 先に知っておくこと

- ビルドは GitHub Actions(`.github/workflows/ios-build.yml`)で確かめている。`claude/**` ブランチで `EscapeNine-endless-/` 以下を変えて push すると、シミュレータ向けに署名なしでビルドする。**確かめられるのはコンパイルだけ。** 動作は Mac か実機で `docs/plan-update.md` 4 章の確認表を試す。
- ユーザーは個人開発で、夜だけ作業する。質問は選択式のダイアログで出すと答えやすい。
- プロジェクトの決まりは `CLAUDE.md`(バランス定数は `Constants.swift`、レイアウトは `ResponsiveLayout` 経由、新しい View には iPhone / iPad の `#Preview`、コミットは日本語のコンベンショナルコミット)。
- ユーザーの明示が無い限り PR は作らない。

## 作業一覧(上から順)

### 1. ビルドを通す

済(2026-12-02)。コミット `97b9aa4` は修正なしで通った。CI は `Secrets.xcconfig` をダミーで作り、`GoogleService-Info.plist` 無しでビルドしている。依存パッケージの版を固定するファイルがリポジトリに無いので、Mac と違う版が入ることがある。

実行時の動きで未確認の所: `HomeView` でチュートリアルを閉じた直後の画面遷移(動かなければ少し遅延させる)、「GO!」表示中に盤面が押せるか。

`EscapeNine-endless-Tests/` は Xcode プロジェクトに組み込まれていない(pbxproj に参照なし)。テストを足すなら、先にターゲットへの追加が要る。

### 2. 入口の残り(計画①の積み残し)

2026-12-02 に実装済み(コミット `998fd33`、`0ce1830`)。GitHub Actions でコンパイルは確認、**動作は未確認**。

| 項目 | 状態 | 触るときの注意 |
|---|---|---|
| 英語対応 | 済 | 対訳は `Localizable.xcstrings`(199 件、日本語と英語)。基準言語は英語のままで、キーは日本語の原文。対応していない言語の端末は英語になる。**文言を足すときはカタログにも足す**(下の「文言を足すとき」) |
| 無効なマスの反応 | 済 | `GridCellView` は動けないマスも押せる。押すと横に震え、`GridBoardView.invalidTapCount` 経由で動けるマスが光る |
| 曲の速度を BPM に合わせる | 済 | `AudioManager.setMusicTempo` / `startGameMusicFromTop`。曲の BPM は `Constants.bgm*BaseBPM`(**音声解析での推定値。耳では未確認**)。曲を差し替えたら値も変える |
| 曲の頭と拍の頭を揃える | 一部 | ラン開始時だけ揃う。階が変わると速度だけ変え、曲は頭に戻さないので、拍の位置はずれていく |
| リザルト | 済 | `DefeatBoardView`(負けた瞬間の盤面、助かったマスに緑のチェック)。「NEW RECORD!」と「最高記録」「使用キャラクター」の行は削除。次の目標を 1 行表示 |
| 通知の許可とレビュー依頼 | 済 | 起動時には頼まない。`ResultView.askAfterPersonalBestIfNeeded`。1 回目の自己ベスト(2 階以上)で通知、それより後の自己ベスト(5 階以上)でレビュー。広告が出る回は見送る |
| ホームの整理 | **未着手** | `eg_home_button_tapped` の数字を見てから決める。このイベントを入れた版はまだ出ていないので、数字が無い |

Mac / 実機で見てほしい所:

- 英語の端末で、ボタンや見出しが折り返したり切れたりしていないか(iPhone SE 幅)。
- 曲の速さが階の拍と合って聞こえるか。1 階は約 0.58 倍速になるので、不自然なら `Constants.bgm*BaseBPM` を直すか、下限を上げる。
- リザルトの盤面が iPhone SE と iPad で収まっているか。
- 動けないマスを押したときの震えと光り方。

文言を足すとき:

- `Text("日本語")` はそのままで翻訳される。`String` 型で渡す所(`GameButton(title:)`、`GameCard(title:)`、モデルの `return`、三項演算子の中)は `String(localized: "日本語")` で包む。
- `Localizable.xcstrings` に、同じキーで `en` と `ja` の両方を足す。`ja` を入れ忘れると日本語の端末でも英語になる。
- `\(整数)` はキーでは `%lld`、`\(文字列)` は `%@` になる。
- 開発者用の設定画面(`#if DEBUG`)とログは訳していない。

### 3. 素材の組み込み(ユーザーが選んだあと)

- 曲 A、B は組み込み済み(2026-12-02)。どちらもテイク 1(A: `f0667081…`、B: `8e661607…`)。ユーザーの依頼で、私が測って選んだ。A のテイク 2 は拍の取り方があいまい、B のテイク 2 は最初の約 9.6 秒に拍が無かった。
  - 1 拍目から小節単位で切り出したループ(A: 20 小節 47.5 秒、B: 16 小節 38.4 秒)を AAC で `Sounds/BGM/bgm_early.m4a` / `bgm_late.m4a` に置いた。つなぎ目は 50 ミリ秒のクロスフェード。旧曲 3 本(mp3)は削除。
  - `BGMType.forFloor` は 2 区分(`Constants.bgmEarlyMaxFloor` = 50 まで A)。曲の BPM は `Constants.bgmEarlyBaseBPM` / `bgmLateBaseBPM`(測定値)。
  - **耳では未確認。** ループのつなぎ目で音が途切れたり、プツッと鳴ったりしたら、m4a の代わりに無圧縮の .caf にすると直ることが多い。
  - Suno のダウンロード枠を 4 つ使った(残り 10)。ファイル名に `_paid_wm` が付いていた。商用利用の条件は `docs/plan-update.md` 8 章のとおりユーザーが確認する。
- 効果音 6 種は 2026-12-02 に組み込み済み(ユーザーの任せるとの返事で、指定の長さに近いテイクを選んだ: ニアミス 1 / JUST 1 / 自己ベスト 2 / ボス登場 1 / パクッ 1 / ゲームオーバー 1。Suno のダウンロード回数は残り 4)。
  - `Sounds/SFX/sfx_near_miss.wav`(鬼の空振り)、`sfx_just.wav`(JUST 判定)、`sfx_boss.wav`(ボス階の警告)、`sfx_eaten.wav`(捕まった瞬間)、`sfx_new_record.wav`(リザルトで自己ベスト。2 階以上のとき、ゲームオーバーの曲を止めて鳴らす)。
  - ゲームオーバーの短い曲は `Sounds/BGM/bgm_gameover.m4a`(3.8 秒、ループしない)に差し替え、旧 `bgm_gameover.mp3` は削除。負けたときの旧効果音 `gameover.wav` は鳴らさないようにした(パクッと短い曲で足りるため。ファイルは残してある)。
  - どれも元の音の頭と末尾を切り、ピークを -3dB にそろえただけ。実機で音量のバランスを確認する。
- キャラ画像: 全身 9 枚は新しい絵柄に差し替え済み(コミット `e6408a3`、512px、ファイル名は従来どおり)。ビルドでの表示確認は未。
- 顔アイコン(256px)を 18 枚追加済み。2026-12-02 に盤面、捕まった表示、リザルトの盤面、チュートリアルへ組み込んだ(下の「組み込みでやること」は実装済み)。

  | アセット名 | 使う場面 |
  |---|---|
  | `face_hero_normal` | 盤面の勇者(通常) |
  | `face_hero_panic` | 鬼が隣のマスに居るとき |
  | `face_hero_defeated` | 捕まったとき(目がぐるぐる) |
  | `face_hero_cheer` | 階層クリア、JUST |
  | `face_red_oni_normal` | 盤面の赤鬼(通常) |
  | `face_red_oni_fall` | ニアミスで空振りしたとき |
  | `face_blue_oni_glare` / `_fall` / `_chomp` / `_smug` | 青鬼: にらむ(隣接時)/ 空振り / パクッ / 得意顔。通常顔は未作成 |
  | `face_skeleton_glare` / `_fall` / `_chomp` / `_smug` | 骸骨: にらむ / 空振り / パクッ / 得意顔。通常顔は未作成 |
  | `face_dragon_glare` / `_fall` / `_chomp` / `_smug` | ドラゴン: にらむ / 空振り / パクッ / 得意顔。通常顔は未作成 |

- 顔アイコンの組み込み(実装済み。選び方は `Utilities/CharacterFace.swift`、表情の決め方は `GameViewModel.playerExpression` / `enemyExpression`):
  - 表情の条件: 捕まった → 勇者 `defeated`、鬼 `chomp`(大きな顔は 0.7 秒後に `smug`)。鬼が直前まで自分の居たマスに飛び込んだ → 鬼 `fall`、勇者 `cheer`。階層クリアと JUST → `cheer`。鬼が上下左右の隣 → 勇者 `panic`、鬼 `glare`(拘束中は除く)。
  - 通常顔が無いキャラ(青鬼、骸骨、ドラゴン、勇者以外の味方)は、ふだんは全身の絵、表情があるときだけ顔になる。通常顔が届けば自動で顔に揃う。
  - 盤面の絵の補間を `.none`(ドット絵用)から `.high` に変えた。
- 当初の指示(記録):
  - 盤面(`GridCellView` の `playerSprite` / `enemySprite`)は顔アイコンを表示し、全身はホーム、キャラ選択、リザルトで使う。
  - 表情は状況で切り替える。アセット名は `face_<キャラ>_<表情>`。該当する表情が無ければ `face_<キャラ>_normal`、それも無ければ全身の絵に戻す(顔アイコンが未作成のキャラがあるため)。
  - `OnboardingTutorialView` は `Image("hero")` / `Image("red_oni")` を直書きしている。
- まだ無い絵(ユーザーが ChatGPT で作成中): 赤鬼の `glare`(作り直し)、`chomp`、`smug`。盗賊、魔法使い、エルフ、ナイト、青鬼、骸骨、ドラゴンの `normal`。届いたら 256px に縮小して同じ命名で追加する。

- アプリアイコンは案 A(赤鬼の顔)。2026-12-02 に仕上げ版へ差し替え済み(`Assets.xcassets/AppIcon.appiconset/AppIcon.png`、同じ絵を `marketing/icon-candidates/icon-A-oni-face-final.png` にも保存)。元画像はユーザーが送った `Escape_Nine_02_face_icons_3d.zip` の `red_oni_normal.png`(1254px、背景透明)。顔を 95% に縮めて左右中央・下端揃えで置き、背景は暗い茶色に金色の光を描き直した。元画像の下端で胴が切れているため、下端は揃えて切れ目をアイコンの縁に合わせている。

### 4. 2 か月目: ゲームの中身

`docs/plan-update.md` 5 章「2 か月目」のとおり。順番は、鬼の予告 → 宝とスタイル点 → 鬼の種類ごとの動き → 有料キャラの調整 → 段位と週間ランキング。

- 鬼の予告: 2026-12-05 に実装(実機未確認)。
  - 鬼の次の一手は、盤面(鬼と自分の位置、消えたマス、拘束、AI の強さ)が変わったときに 1 回だけ決める(`GameViewModel.refreshEnemyPlan`)。ターンの締めでは新しく乱数を引かず、予告どおりに動く。
  - 盤面では、鬼のマスの縁にオレンジの三角を出して次に動く向きを示す(`GridCellView.enemyGazeMarker`)。動かないとき、霧で鬼が見えないときは出さない。
  - 消すときは `Constants.enemyTelegraphEnabled` を false にする(表示だけ消える。動きは予告どおりのまま)。
  - 予告で逃げやすくなるので、難しさは次の「鬼の種類ごとの動き」で戻す予定。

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
