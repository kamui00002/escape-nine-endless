# 英語対応の文言表

作成: 2026-12-02 / 対象: ブランチ `claude/sharp-sagan-ynlb48` の Swift ソース

画面に出る日本語を拾って英訳を付けた。**2026-12-02 に組み込み済み**(`EscapeNine-endless-/EscapeNine-endless-/Localizable.xcstrings`)。正本はカタログで、この表は訳語を決めたときの記録。

## 方針

- 短く、ゲームで普通に使う言い回しにする。ボタンは 1〜2 語。
- 「階層」は Floor、「鬼」は総称として Oni(赤鬼 Red Oni、青鬼 Blue Oni。骸骨は Skeleton、ドラゴンは Dragon)。
- `\(…)` はコード内の埋め込み。訳文でも同じ値を入れる。英語は語順が変わるので、文字列の連結ではなく 1 つの書式文字列にする。
- 英語は日本語より 1.3〜2 倍長くなる。ボタンと見出しは iPhone SE 幅で折り返しを確認する。
- 鬼の強さ(Easy / Normal / Hard / Boss)とタイミング表示(JUST! / GOOD / MISS)、VICTORY! / DEFEAT / NEW RECORD! / GO! / CLEAR! / NEW は、すでに英語なのでそのまま使う。

## 組み込みのときに気を付ける所

| 場所 | 内容 |
|---|---|
| `Achievement` | `enum Achievement: String` の rawValue が日本語で、**保存キーとしても使われている**(UserDefaults に JSON で保存)。rawValue を変えると解除済みの実績が消える。rawValue はそのままにし、表示名を別のプロパティにする |
| `CharacterType.name`、`SkillType.name` / `description`、`Character.getCharacter` | モデル内に日本語の直書き。同じ文言が `SkillType` と `Character.getCharacter` の 2 か所にある |
| `ChallengeCondition.description` | 文字列の連結で組み立てている(「\(type.name)で挑戦」)。書式文字列にする |
| `ShareTextBuilder` | シェア文。「→」と「秒」を含む。英語は別の書式にする |
| `GridCellView` | 読み上げ用の文を「、」でつないでいる。英語はカンマ区切りの別書式にする |
| `NotificationService` | 通知文。端末の言語で出す |
| `SettingsView` | 「バージョン 1.0.0」が直書き(実際は 1.5.7)。`Bundle` から読むように直す |
| `TutorialStepInstructionView` のプレビュー | 「10 ターン耐えれば」「隣接 8 マス」という古い説明が残っている。プレビュー専用だが直しておく |
| `FirebaseService` の仮データ | 「勇者アレス」などはモック用。本番には出ないので訳さない |
| 管理者用設定(`#if DEBUG`) | 開発者しか見ないので訳さない |
| プロジェクト設定 | `developmentRegion = en`、`knownRegions = (en, Base)`。日本語を追加し、どちらを基準言語にするか決める |

## 文言表

### ホーム

| 日本語 | 英語 |
|---|---|
| 冒険を始める | Play |
| デイリーチャレンジ | Daily Challenge |
| 毎日新しい挑戦 | A new challenge every day |
| 本日クリア済み | Done for today |
| キャラクター | Characters |
| ランキング | Rankings |
| ショップ | Shop |
| 実績 | Achievements |
| 遊び方 | How to Play |
| 設定 | Settings |
| 最高到達階層 | Best Floor |
| 戻る | Back |

### チュートリアル

| 日本語 | 英語 |
|---|---|
| 動きを覚える | Learn to Move |
| 光っている上下左右のマスをタップして移動する | Tap a glowing tile to move up, down, left or right |
| 影を避ける | Avoid the Oni |
| 鬼の隣接マスは危険圏。毎ターン 1 マスずつ近づいてくる | Tiles next to the Oni are dangerous. It moves one tile closer every turn |
| ヒヤリ体験 | Close Call |
| あと 1 マスで影に飲まれる。冷静に逃げ道を読み切ろう | One tile from being caught. Stay calm and find your way out |
| 階層クリア | Clear the Floor |
| 光るマスをタップして 3 ターン逃げ切ろう。本番はカウントが 0 になる前に選ぶ | Tap glowing tiles to survive 3 turns. In the real game, choose before the count hits 0 |
| 次へ | Next |
| はじめる | Start |
| クリア! | Clear! |
| ターン | Turn |
| チュートリアルをスキップ | Skip tutorial |
| 長押し / 3 タップで Step 3 をスキップ | Hold or triple-tap to skip Step 3 |
| 次のステップは強い演出を含みます | The next step has strong effects |
| 心拍音と振動が再生されます | A heartbeat sound and vibration will play |
| 影が動き出す | The Oni Wakes |
| 9 マスの結界の中で、影 (敵) があなたを追います | Inside the nine tiles, the Oni is coming for you |
| 1 手で動く | One Move per Turn |
| あなたは隣接マスに 1 手だけ動けます | You can move one tile each turn |
| 逃げ切れ | Escape |
| 影に捕まらないよう、何階まで逃げ切れるか挑戦しましょう | Don't get caught. How many floors can you survive? |
| 危険圏 | Danger |

### ゲーム画面

| 日本語 | 英語 |
|---|---|
| 準備はできましたか? | Ready? |
| 鬼の強さを選ぶ | Oni Difficulty |
| 一時停止 / 再開 / 終了 | Pause / Resume / Quit |
| 階層 | Floor |
| \(n)階層 | Floor \(n) |
| 速度 | Speed |
| ターン | Turn |
| ×\(n) コンボ | ×\(n) Combo |
| (残り\(n)回) | (\(n) left) |
| ボス出現! | Boss! |
| クリア! | Clear! |
| 次: \(n)階層 | Next: Floor \(n) |
| スタート | Go |
| スキル回復! | Skills Restored! |
| 捕まった! | Caught! |
| 時間切れ! | Time's Up! |
| 霧の呪い: 視界が制限されています | Fog: your view is limited |
| 崩壊の罠: 消失したマスに注意 | Collapse: watch for missing tiles |
| 霧の呪い + 崩壊の罠 | Fog + Collapse |

### リザルト

| 日本語 | 英語 |
|---|---|
| 自己ベスト! | New Best! |
| ベスト: \(n)階 | Best: Floor \(n) |
| 到達階層 | Floor Reached |
| 今回の挑戦時間: \(n)秒 | Time: \(n)s |
| 使用キャラクター | Character |
| 敵に捕まった | Caught by the Oni |
| 時間切れ | Out of time |
| 最高記録 | Best |
| \(n)階層 | Floor \(n) |
| あと1マスで生存だった! | One tile from safety! |
| もう一回 | Retry |
| シェア | Share |
| ホーム | Home |
| ハイスコアの保存にはネット接続が必要です | Connect to the internet to save your high score |
| (シェア文)Escape9 → \(n)階クリア (\(s)秒) | Escape9: Cleared Floor \(n) (\(s)s) |
| (シェア文)Escape9 → \(n)階で敗北 (\(s)秒) | Escape9: Caught on Floor \(n) (\(s)s) |

### キャラクターとスキル

| 日本語 | 英語 |
|---|---|
| 勇者 / 盗賊 / 魔法使い / エルフ / ナイト | Hero / Thief / Wizard / Elf / Knight |
| ダッシュ | Dash |
| 2マス移動できる | Move 2 tiles |
| 斜め移動 | Diagonal |
| 斜め方向に移動可能 | Move diagonally |
| 透明化 | Vanish |
| 鬼に当たっても無敵 | Pass through the Oni unharmed |
| 拘束 | Bind |
| 鬼を\(n)ターン停止させる | Freeze the Oni for \(n) turns |
| 盾ガード | Shield |
| 次の衝突を1回無効化する | Block the next hit |
| キャラクター選択 | Choose Character |
| 選択中 | Selected |
| 選択する | Select |
| 有料キャラクター | Premium |
| スキル: \(name) | Skill: \(name) |
| 使用回数: \(n)回 | Uses: \(n) |
| 10階層クリアで解放 | Clear Floor 10 to unlock |
| 現在: \(a)階層 / 必要: 10階層 | Now: Floor \(a) / Need: Floor 10 |
| 購入する | Buy |

### ショップと購入

| 日本語 | 英語 |
|---|---|
| その他 | Other |
| 広告削除 | Remove Ads |
| すべての広告を非表示にします | Hides all ads |
| 購入を復元 | Restore Purchases |
| 購入済 / 購入済み | Owned |
| 無料 | Free |
| 処理中... | Processing… |
| 購入完了 | Purchase Complete |
| ご購入ありがとうございます! | Thank you for your purchase! |
| 復元完了 | Restored |
| 購入の復元が完了しました | Your purchases have been restored |
| エラー | Error |
| 透明化スキルを持つ魔法使いキャラクター | Wizard with the Vanish skill |
| 拘束スキルを持つエルフキャラクター | Elf with the Bind skill |
| 盾ガードスキルを持つナイトキャラクター | Knight with the Shield skill |
| 透明化スキル: 鬼に当たっても無敵(7回) | Vanish: pass through the Oni unharmed (7 uses) |
| 拘束スキル: 鬼を2ターン停止(4回) | Bind: freeze the Oni for 2 turns (4 uses) |
| 盾ガードスキル: 次の衝突を1回無効化する(2回) | Shield: block the next hit (2 uses) |
| 商品情報の取得に失敗しました | Couldn't load products |
| 購入処理に失敗しました | Purchase failed |
| 購入の復元に失敗しました | Couldn't restore purchases |
| 商品が見つかりません | Product not found |
| 購入の検証に失敗しました | Couldn't verify purchase |

ショップの「7回」「4回」「2回」「2ターン」は直書き。`Constants` の値から作るようにする。

### デイリーチャレンジ

| 日本語 | 英語 |
|---|---|
| デイリーチャレンジ \(date) | Daily Challenge \(date) |
| 本日の条件 | Today's Rules |
| \(name)で挑戦 | Play as \(name) |
| スキル使用禁止 | No skills |
| 鬼の強さ固定: \(level) | Oni difficulty: \(level) |
| \(n)階層スタート | Start on Floor \(n) |
| チャレンジ開始 | Start Challenge |
| クリア済み | Done |
| 記録を確認 | View Result |
| 到達: \(n)階 / 到達階層: \(n)階 | Reached Floor \(n) |
| 本日は挑戦済みです | You've already played today |

### ランキング

| 日本語 | 英語 |
|---|---|
| あなたの記録 | Your Best |
| 世界ランキング (Game Center) | World Rankings (Game Center) |
| プレイ履歴 | History |
| クラウド | Online |
| あなた | You |
| プレイヤー | Player |
| \(n)階 | Floor \(n) |
| まだランキングがありません | No rankings yet |
| 再試行 | Retry |
| クラウドランキングの取得に失敗しました | Couldn't load online rankings |
| 認証されていません | Not signed in |
| ネットワークエラーが発生しました | Network error |
| データが無効です | Invalid data |
| 不明なエラーが発生しました | Something went wrong |

### 実績

表示名だけを訳す。保存キー(rawValue)は変えない。

| 日本語 | 英語 |
|---|---|
| 実績解除! | Achievement Unlocked! |
| 初勝利 / 初めて階層をクリアした | First Win / Cleared your first floor |
| 階層\(n)到達 / 階層\(n)に到達した | Floor \(n) / Reached Floor \(n) |
| 素手の達人 / スキルを使わずに階層\(n)をクリアした | Bare Hands / Cleared Floor \(n) without using a skill |
| スピードランナー / BPM\(n)以上の階層に到達した | Speedrunner / Reached a floor at \(n) BPM or faster |
| 生存者 / 階層\(n)をクリアした | Survivor / Cleared Floor \(n) |

### 設定

| 日本語 | 英語 |
|---|---|
| 冒険者情報 | Player |
| 選択キャラクター | Character |
| ゲームプレイ | Gameplay |
| ワンタップリトライ | One-Tap Retry |
| Game Over 後、画面のどこをタップしても即再挑戦します | After a game over, tap anywhere to retry |
| 触覚フィードバック | Haptics |
| ビート・タップ・衝突時に振動を発生させます。OFF にすると一切振動しません | Vibrates on beats, taps and hits. Turn off to disable all vibration |
| サウンド設定 | Sound |
| BGM / 効果音 | Music / Sound Effects |
| アプリについて | About |
| バージョン \(v) | Version \(v) |
| リズムに合わせてダンジョンを攻略する エンドレスチャレンジゲーム | An endless dungeon escape, driven by the beat |
| 課金設定 | Purchases |
| 購入を復元 | Restore Purchases |

### 通知

| 日本語 | 英語 |
|---|---|
| 順位が下がりました | You've been overtaken |
| 誰かに抜かれました! 現在 \(n) 位 | Someone passed you! You're now #\(n) |

### 読み上げ(VoiceOver)

| 日本語 | 英語 |
|---|---|
| マス\(n) | Tile \(n) |
| プレイヤーの位置 / 敵の位置 | You are here / The Oni is here |
| 消失したマス / 霧で見えないマス | Missing tile / Hidden by fog |
| タップして移動先に選択 | Double-tap to move here |
| このマスには移動できません / 移動できないマスです | You can't move here |
| 霧で見えません | Hidden by fog |
| 鬼が隣接しています。このマスに移動すると捕まります | The Oni is next to this tile. Moving here gets you caught |
| チュートリアルを終えてゲームを始める | Finish the tutorial and start the game |
| 次のステップへ進む | Go to the next step |
| 盤面で 3 ターン耐えると有効になります | Available after you survive 3 turns on the board |
| Step 3 をスキップ / 3 回タップまたは 1 秒長押しで発火します | Skip Step 3 / Triple-tap or hold for 1 second |
| 注意。次のステップは心拍音と振動を含む強い演出が再生されます | Warning. The next step plays a heartbeat sound and vibration |
| プレイヤー位置 \(p)、鬼位置 \(e)、残り \(r) ターン。光るマスをタップして移動 | You are on tile \(p), the Oni on tile \(e), \(r) turns left. Tap a glowing tile to move |
| Step 4 クリア。プレイヤー位置 \(p)、鬼位置 \(e) | Step 4 cleared. You are on tile \(p), the Oni on tile \(e) |

## ストアの英語文

App Store Connect の en-US に入れる。日本語版(`docs/appstore-metadata.md`)の訴求に合わせている。

Promotional Text(170 文字以内):

```
New look, new start! All characters redrawn, a gentler first floor, and fewer ads. Tap to the beat and escape the Oni.
```

Description:

```
Nine tiles. One Oni. How many floors can you escape?

HOW IT WORKS
You and the Oni move at the same time on a 3x3 board. Pick your tile before the beat runs out. Survive the turns and you move up a floor. The beat gets faster the higher you climb, from 70 to 200 BPM.

FEATURES
- One move changes everything: simple rules, real mind games
- Instant retry: caught? One tap and you're back in
- 5 characters, 5 skills: Dash, Diagonal, Vanish, Bind and Shield
- New rules as you climb: fog from Floor 21, collapsing tiles from Floor 41, both from Floor 61
- World rankings on Game Center
- Share your run as a 9-tile emoji board
- A beat that speeds up every floor

CONTROLS
Tap a tile next to you. That's it.

CHARACTERS
- Hero: dash 2 tiles (3 uses, restored every 10 floors)
- Thief: move diagonally (5 uses)
- Wizard: pass through the Oni unharmed (7 uses)
- Elf: freeze the Oni for 2 turns (4 uses)
- Knight: block the next hit (2 uses)

FOR PLAYERS WHO LIKE
- Quick runs you can play with one hand
- Beating your own best
- Climbing a world leaderboard
```

注意: 説明文の「最初の階がやさしくなった」「広告が減った」は、入口の修正を入れた版を出すときに使う。出す前に入れない。
