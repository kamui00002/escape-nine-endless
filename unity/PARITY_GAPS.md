# iOS↔Unity パリティギャップ台帳 ⭐️

**用途**: (1) 意図的差分の記録（レビュー・hook の誤検知防止 allowlist） (2) 未移植＝要対応の追跡。
新しい差分を作ったら必ずここへ追記。`check_analytics_parity.py` hook はこのファイルに載っているイベント名を警告対象から除外する。

最終監査: 2026-07-13（回顧監査。churn/コミット精査 + Explore 3 並列）

## A. 意図的差分（対応不要・理由付き）

| 項目 | 内容 | 理由 |
|---|---|---|
| `eg_app_init_ok` | Unity 未送信 | Firebase Analytics の無音故障検知 sentinel。Unity は Firebase 自体を持たない |
| `app_open` | Unity 未送信 | Firebase 専用（GA4→Google Ads コンバージョン経路）。PostHog には元々流れていない |
| `tutorial_complete`（無 prefix 版） | Unity 未送信 | iOS の GA4→Google Ads コンバージョン専用イベント（2026-07-15 に発火場所を初回オンボーディング完了時のみへ是正済み）。Unity は PostHog のみで対応不要 |
| `aiLevel` の永続化 | Unity は PlayerPrefs 保存 | iOS は GameView の @State（画面間受け渡しのため。PlayerState.cs コメント明記） |
| Reduce Motion | Unity はアプリ内トグル（既定 OFF） | iOS は OS 設定 `UIAccessibility.isReduceMotionEnabled` を自動検出。Unity 独自設定として文書化済み — ただし体験としては後退（B-4 も参照） |
| ローグライク拡張（レリック/残光/分岐ルート/ボスパターン） | Unity のみ | Phase 5 の意図的な深化。Swift 正本に対応物なし |
| ナイトキャラ | 両方に実装あり | 要件定義書に未記載だが両実装一致（差分ではない、記録のみ） |
| SFX 音量キー | Unity は `seVolume` のみ | Swift の `sfxVolume`/`seVolume` 二重経路負債を統一（unity-migration-plan.md） |
| ATT/consent の非パーソナライズ化方式 | Unity は `npa=1`（AdRequest Extras）方式 | Swift は ATT 完了後に `MobileAds.shared.start()` を呼ぶ「ad load 遅延」方式。Unity は `App.cs` の呼び出し順序が `Initialize()`→`RequestTrackingAuthorization()` 固定のため、ATT 完了前は全 `AdRequest` に `npa=1` を付与し、ATT `Authorized` 完了時のみ personalized 許可へ切替（`AdMobService.cs` ヘッダ／`BuildAdRequest()`）。「init=denied → ATT 後切替」の原則自体は両実装で担保 |
| デイリー CharacterLock の一時解放 | Unity はデイリー中だけ指定キャラを**所有不問**で使える | Swift(旧配信)は所有ゲートのままで、キャラ指定条件が課金キャラ(魔法使い/エルフ/ナイト)に当たる日(約5日中3日)を無課金だとクリア不能だった。Unity は `GameController.StartNewRun` で CharacterLock 条件のキャラに `runCharacter` を上書きして**そのランのみ一時付与**(永続解放なし)し公平化(2026-07-16 オーナー指摘で修正)。**デイリーシード(生成 `DailyChallengeGenerator`)は不変** = チャレンジ内容・過去シェア記録・iOS との seed 一致に影響なし。Swift 版は差し替え引退のため未修正 |
| 盤面の顔の表情と霧 | Unity は鬼が霧で見えないとき、焦る/にらむ顔にしない | `GameScreen.RenderBoard` が `IsCellVisible(EnemyPosition)` を条件に足している。今の霧は隣のマスが必ず見えるので実際の差は無い (見える範囲を変えたときに表情で鬼の位置が漏れないための保険)。顔アイコンの移植 2026-12-06 |
| 鬼の予告 (Swift 3b40404) の細部 | ① 予告の決め方: Swift は値が変わるたびに決め直す (didSet)、Unity は読まれたときに盤面とターン番号を比べて決め直す (`GameSession.RefreshEnemyPlan`)。鬼の動きは同じ (予告どおり) ② #2 残像のヴェール (Unity 独自レリック) を持つ盗賊が斜めに動いたターンは、予告と違う動き (Easy) になりうる ③ 階層クリア後 (次の階の配置前) は三角を出さない ④ 三角は 3D の鬼の絵の縁に重ね、黒い影は同じ「▲」を後ろに重ねて作る | ① セッターで決めると StartGame/NextFloor の途中の盤面で乱数を引くため。予告を読まない経路は乱数の引き方が移植前と同じ (Sim の出力が一致、2026-12-06) ② 斜めに動いたかは締めでしか分からず、レリックの効果を保つため ③ Swift は自動で次の階へ進むが、Unity はクリア画面で止まり次の一手が無いため ④ 床に寝かせると 35° のカメラで鬼の絵に隠れ、TMP の outline は DotGothic16 で出なかったため。移植 2026-12-06 |
| 負けた瞬間の盤面 (Swift 998fd33 / 0e00211) の細部 | ① 助かったマスに「その場に留まる」を入れない ② ボス階の③威圧のマスは助かったマスにしない ③ マスは角丸でなく四角、✓ と × は細い棒で描く。flame / stopwatch / flag / 敗因のアイコンと VoiceOver の読み上げ文は置かない ④ 「あと1マスで生存だった!」はカードが滑り込んだあとで文字を一瞬白く光らせる ⑤ #2 残像のヴェールで、斜めに動いたターンに捕まったときは助かったマスを出さない (盤面は出す) | ① Swift は 1〜3 階だけ候補に入れる (足踏みできる階)。Unity には時間切れの猶予が無く、その場に留まれないため (B-10 ②) ② 威圧は Unity 独自のボスパターンで、入れば負けるマスに緑のチェックを付けないため ③ Unity 版は角丸にしない方針で、DotGothic16 に ✓ の字形が無く、SF Symbols も使えないため。読み上げは B-4 ④ 前の赤い枠の帯を Swift に合わせてカードの中の文字にしたので、光らせる先を文字にした ⑤ そのターンだけ鬼が Easy で動くので、縦横に動いていたら鬼の行き先も違い、どこなら助かったか分からないため。移植 2026-12-06 |
| 英語対応の作り (Swift 0ce1830) | ① String Catalog ではなく自前の辞書 (`Core/Loc.cs` + `Resources/Localization/en.json`、キーは日本語の文・書式は Swift と同じ %@ / %lld) ② プレイ履歴の名前「あなた」は日本語のまま保存し、表示するときに訳す (Swift は保存時に訳す) ③ Unity にしか無い文 (レリック・遺物庫・残光・ルート選択など 106 件) は Unity 側で新しく英訳した | ① 2026-12-06 持ち主の判断 (Unity Localization パッケージは使わない。Core の文も同じ仕組みで訳せる) ② 保存データに言語が混ざらず、言語を変えた後の古い記録も訳せるため ③ Swift に対応する文が無いため |
| 実績「初勝利」の説明文 | Unity は「初めてゲームをクリアした」。Swift 0ce1830 は「初めて階層をクリアした」 | 付くのは 100 階をすべてクリアしたとき (両版とも AchievementChecker の勝利ゲートの内側) なので、Swift の文は実態とずれている。2026-12-06 持ち主の判断で Unity は実態どおりにした。Swift 側も直すなら同じ文にそろえる |
| 購入の復元に失敗したときの表示 | Unity は復元が失敗したとき・ストアにつながっていないときに「購入の復元に失敗しました」と出す (ショップ・設定)。購入のキャンセルと承認待ちは何も出さない (Swift と同じ) | Swift は `PurchaseManager.restorePurchases` が成否を見ずに「復元完了」を出しており (失敗の文は `errorMessage` に入るだけで、どの画面も読まない)、写せる正解が無い。失敗を成功と見せないよう、2026-12-06 持ち主の判断で失敗と出すことにした。文の対応は `Runtime/IAP/PurchaseOutcome.cs` の 1 か所 |

## B. 未移植・未実装（要対応。勝手に「完了」扱いしない）

| # | 項目 | 状態 | 備考 |
|---|---|---|---|
| B-1 | **セーブ互換の移行コード** | **実装済み・実機検証待ち**（2026-07-15） | `SwiftSaveMigration.RunOnce()` が進行/課金直結の3キー（`purchasedProductIDs`=Keychain / `unlockedCharacters`=NSArray / `unlockedAchievements`=日本語blob）を一回限り変換。`localRankings`/`dailyChallengeHistory` は実害軽微のため意図的スキップ。**残る出荷ゲート: Swift 版でプレイした実機で Unity 版を起動するハッピーパス確認（人間ゲート）**。詳細は `.claude/rules/save-compat-ledger.md` |
| B-2 | **ハプティクス実発火** | **未実装のまま Phase 4 完了申告と矛盾** | `PlayerState.HapticsEnabled` と SettingsScreen のトグル UI だけ存在し、振動 API 呼び出しゼロ（SettingsScreen.cs:196 に「Phase 4/juice 送り」コメント残存）。トグルが機能しない騙し UI 状態 |
| B-3 | **抜かれ通知**（`eg_overtaken_notification_shown`） | 機能ごと未移植 | iOS Sprint2 F2 機能。移植するか捨てるか判断が必要（捨てるなら A 表へ移動） |
| B-4 | VoiceOver / スクリーンリーダー | Unity ゼロ | iOS は GridCellView に盤面読み上げ実装あり (鬼の予告の「、次は上に動く」も含む)。uGUI はネイティブ連携が薄くプラグイン等の検討が必要 |
| B-5 | Dynamic Type / フォントスケール | Unity ゼロ | iOS も本編は固定 pt（チュートリアルのみセマンティック）なので優先度低 |
| B-6 | 色覚多様性配慮（斜線+アイコン） | Unity ゼロ | iOS も実質オンボーディング Step2 限定。両版とも本編の危険表示は色依存 — 対応するなら両版同時に |
| B-8 | **Game Center** | 未実装（意図的・将来やりたい） | Unity は世界ランキングを **Firebase Firestore REST** で実装、**Game Center は未使用**（`GameController.cs:1032`/`RankingStore.cs`/`RankingScreen.cs` は TODO コメントのみ）。Swift 版のリーダーボード `highestfloor` は Unity 未結線。**2026-07-19 App Store 提出は ASC で Game Center オフ**（build22 に game-center entitlement 無し・オーナー決定）。将来実装は entitlement 付与(PostProcess)+GameKit スコア送信の TODO 結線。詳細: memory `gamecenter-deferred` |
| B-10 | Swift ブランチ `claude/sharp-sagan-ynlb48` の残り | 未移植・一部未確認 | ① 英語対応 (0ce1830) は画面の文・辞書・テストまで移植済み (2026-12-06)。iOS の Info.plist 側 (トラッキング許可文の英語・対応言語の表示) と英語での見た目の確認は残り ② 97b9aa4 (入口の離脱対策) のうち、1〜3 階は時間切れで負けない・各階の最初の 1 手はタップまで待つ・階層クリアの自動進行・全画面広告の頻度・デイリーは 1 回挑戦で完了・100 階クリアが 101 階になる不具合の修正などが Unity に入っているかは未確認 (消失マスの公平化ガードと鬼の消失マス回避は移植済み) ③ 998fd33 のうち、動けないマスを押したときの反応・曲の再生速度を BPM に合わせる・通知の許可とレビュー依頼を自己ベスト直後に出す、は未確認。確かめるには `/parity-check`。(鬼の予告 3b40404 と負けた瞬間の盤面 998fd33/0e00211 は 2026-12-06 に移植済み) |
| B-11 | **実績の判定と説明文のずれ (両版とも)** | 記録のみ (2026-12-06 持ち主の判断。直すのは別の作業) | 初勝利・素手の達人 (NoSkillWin)・スピードランナー (SpeedRunner)・生存者 (Survivor) は、Swift `AchievementManager.checkAchievements` の `guard gameWon` / Unity `AchievementChecker.CheckAchievements` の `if (!gameWon) return` の後にあり、**100 階をすべてクリアしたときにしか付かない**。説明文は「スキルを使わずに階層10をクリアした」「BPM180以上の階層に到達した」「階層30をクリアした」で、実態とずれている。直すなら Swift+C# 1:1 で、保存済みの実績 (save-compat-ledger) とテストに気を付ける |

※ B-7（iOS: `tutorial_complete` のファサード迂回）は 2026-07-15 解消: GA4 コンバージョン発火を v1.1 オンボーディング初回完了時（OnboardingTutorialView）へ移設し、「遊び方」再視聴経路からは削除。A 表の `tutorial_complete` 行も参照。

## 運用

- 新規の意図的差分: A 表へ 1 行追加（項目・内容・理由）
- B 表の解消: 該当行を削除し、対応コミットを Git メッセージに記録
- 四半期ごと（または大型リリース前）に `/parity-check` skill で再監査
