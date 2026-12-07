# iOS↔Unity パリティギャップ台帳 ⭐️

**用途**: (1) 意図的差分の記録（レビュー・hook の誤検知防止 allowlist） (2) 未移植＝要対応の追跡。
新しい差分を作ったら必ずここへ追記。`check_analytics_parity.py` hook はこのファイルに載っているイベント名を警告対象から除外する。

最終監査: 2026-12-07（`/parity-check`。**比べた相手は正本ブランチ `origin/claude/sharp-sagan-ynlb48` の 3b40404**。このブランチにある Swift は古いので使わない）。前回 2026-07-13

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
| デイリーのリザルト | Unity はデイリーのあと「自己ベスト!」「ベスト: N階」「次の目標」を出さず、自己ベストの音も鳴らさない (`ResultPayload.IsNewBest`)。デイリー達成の残光の上乗せは勝ったときだけ。完了の文は「本日挑戦済み」「挑戦済み (到達: N階)」(Swift は「本日クリア済み」「クリア済み」) | Swift 97b9aa4 はデイリーの階を自己ベストに保存しないのに、リザルトでは `floor > previousBest` だけで「自己ベスト!」を出してしまう。保存しない記録を祝わないため。残光は Unity 独自で、負けても完了になった (97b9aa4) ぶんまで付けると増えすぎるため。文は、負けた日に「クリア済み」と出さないため (持ち主の判断)。2026-12-07 |
| 盤面の顔の表情と霧 | Unity は鬼が霧で見えないとき、焦る/にらむ顔にしない | `GameScreen.RenderBoard` が `IsCellVisible(EnemyPosition)` を条件に足している。今の霧は隣のマスが必ず見えるので実際の差は無い (見える範囲を変えたときに表情で鬼の位置が漏れないための保険)。顔アイコンの移植 2026-12-06 |
| 鬼の予告 (Swift 3b40404) の細部 | ① 予告の決め方: Swift は値が変わるたびに決め直す (didSet)、Unity は読まれたときに盤面とターン番号を比べて決め直す (`GameSession.RefreshEnemyPlan`)。鬼の動きは同じ (予告どおり) ② #2 残像のヴェール (Unity 独自レリック) を持つ盗賊が斜めに動いたターンは、予告と違う動き (Easy) になりうる ③ 階層クリア後 (次の階の配置前) は三角を出さない ④ 三角は 3D の鬼の絵の縁に重ね、黒い影は同じ「▲」を後ろに重ねて作る | ① セッターで決めると StartGame/NextFloor の途中の盤面で乱数を引くため。予告を読まない経路は乱数の引き方が移植前と同じ (Sim の出力が一致、2026-12-06) ② 斜めに動いたかは締めでしか分からず、レリックの効果を保つため ③ クリア表示 (1.2 秒) とルート・レリックの選択画面の間は、次の一手が無いため ④ 床に寝かせると 35° のカメラで鬼の絵に隠れ、TMP の outline は DotGothic16 で出なかったため。移植 2026-12-06 |
| 負けた瞬間の盤面 (Swift 998fd33 / 0e00211) の細部 | ① (2026-12-08 に解消。1〜3 階は「その場に留まる」も助かったマスに入れる) ② ボス階の③威圧のマスは助かったマスにしない ③ マスは角丸でなく四角、✓ と × は細い棒で描く。flame / stopwatch / flag / 敗因のアイコンと VoiceOver の読み上げ文は置かない ④ 「あと1マスで生存だった!」はカードが滑り込んだあとで文字を一瞬白く光らせる ⑤ #2 残像のヴェールで、斜めに動いたターンに捕まったときは助かったマスを出さない (盤面は出す) | ② 威圧は Unity 独自のボスパターンで、入れば負けるマスに緑のチェックを付けないため ③ Unity 版は角丸にしない方針で、DotGothic16 に ✓ の字形が無く、SF Symbols も使えないため。読み上げは B-4 ④ 前の赤い枠の帯を Swift に合わせてカードの中の文字にしたので、光らせる先を文字にした ⑤ そのターンだけ鬼が Easy で動くので、縦横に動いていたら鬼の行き先も違い、どこなら助かったか分からないため。移植 2026-12-06 |
| 階層クリアから次への進み方 | Unity は 1.2 秒後の自動でも、ルート選択・レリック選択があれば画面を開くところで止まる。自動で開いた直後の 0.4 秒はカードを受け付けない。ボス警告の表示はタップを遮らない。100 階クリアの「次: N階層」は出さない | ルート・レリックの選択は Unity 独自で、勝手に選ぶと取り返しがつかないため。0.4 秒は「スタート」を押そうとした指が同じ場所のカードを選ぶのを防ぐため。ボス警告 (2 秒) は、開始カウントが 1 になって GO! のあとも残るため (Swift は遮る)。100 階の次は無いため (Swift は「次: 101階層」と出る)。2026-12-08 |
| 全画面広告の出し方 (Swift 97b9aa4) | 頻度 (最初の 3 回は無し・以降 3 回に 1 回・90 秒以上空ける) と「リザルトの 0.5 秒後」は同じ。違いは ① 0.5 秒の待ちの間に「もう一回」「ホーム」を押したら、その場で広告を出し、閉じてから進む ② 前回の時刻と `eg_interstitial_shown` は、出すと決めたときではなく実際に出すときに記録する ③ 広告が準備できていなければ、ゲームが終わるたびに読み直す | ① Swift は進んだ先に広告がかぶさり、ゲーム中に出てしまう。取り消しにすると、速く押す人には 1 回も出なくなるため ② 待っている間に出せなくなったときに、見せていない広告を数えないため ③ Swift は読み込みに 1 回失敗すると、その起動の間は出なくなるため。2026-12-08 |
| 動けないマスを押したときの反応 (Swift 998fd33) | 横揺れ (0.3 秒で 3 往復・幅はマスの 0.06 倍) と、動けるマスの光 (0.12 秒で点いて 0.5 秒後に消える) は同じ。違いは ① 離れた鬼も、拘束できるときは拘束し、できないときだけ揺らす ② Reduce Motion では揺らさず、光だけ出す ③ 光はマスの色を変えて出す ④ 振動は無い (B-2) | ① Swift は動けるマスでないと鬼のタップが届かず、離れた鬼を拘束できない。Unity は前から離れた鬼も拘束できるので、それを保つため ② 光は行き先を教える情報なので残すため ③ 3D のマスには SwiftUI の glow が無いため。2026-12-08 |
| ゲーム中の曲の速さと始め方 (Swift 998fd33) | 速さ (階の BPM ÷ 曲の BPM、0.5〜2.0)・開始カウントのあと拍の頭と同時に頭から鳴らす・次の階では頭に戻さない、は同じ。違いは ① 音の高さは AudioMixer の Pitch Shifter で戻す (Swift は AVAudioPlayer.rate) ② ミキサーの遅れ (FFT size 2048 ÷ 出力の周波数。48kHz で 43 ms) のぶん、曲を早く鳴らし始める ③ レリック #15 加速の証の BPM も曲の速さに効く ④ 曲のファイルは Swift の m4a から作った ogg ⑤ 曲の切り替えにフェードが無い | ① 音の高さを保つのは 2026-12-07 持ち主の判断 ② 早くしないと曲だけ拍より遅れるため。出てきた音を録って測ったずれは 1・50・100 階とも 7 ms 以内で、何周しても広がらず、高さも元のまま (Mac 版の実測。iPhone は未確認) ③ 拍とそろえるため ④ Unity は m4a を読めず、mp3 は頭に 51 ms の無音が入って 1 周も約 80 ms 長くなるため ⑤ 前から (StopBgm のコメント)。2026-12-08 |
| 英語対応の作り (Swift 0ce1830) | ① String Catalog ではなく自前の辞書 (`Core/Loc.cs` + `Resources/Localization/en.json`、キーは日本語の文・書式は Swift と同じ %@ / %lld) ② プレイ履歴の名前「あなた」は日本語のまま保存し、表示するときに訳す (Swift は保存時に訳す) ③ Unity にしか無い文 (レリック・遺物庫・残光・ルート選択など 106 件) は Unity 側で新しく英訳した | ① 2026-12-06 持ち主の判断 (Unity Localization パッケージは使わない。Core の文も同じ仕組みで訳せる) ② 保存データに言語が混ざらず、言語を変えた後の古い記録も訳せるため ③ Swift に対応する文が無いため |
| 実績「素手の達人」で数えるスキル | Unity は、影の軽業 (レリック #1) で残数を温存した斜め移動も「スキルを使った」に数える。心話の絆の疑似拘束・不死鳥・二段構えの盾など、レリックのチャージを使ったときは数えない (`GameSession.SkillUsedThisRun`) | Swift にはレリックが無い。温存しても盗賊のスキルで動いたことに変わりはなく、レリックの力はキャラのスキルではないため。判定の本体は Swift 正本 (sharp-sagan 97b9aa4) どおり。2026-12-06 |
| ダッシュ発動中の 1 マス移動 | Unity はダッシュ発動中も普通の 1 マス移動ができ、2 マス動いたときだけ回数を使う | Swift はダッシュ先しか有効にせず、隣のマスを選ぶと負けになる（中央のマスからはダッシュ先が全部盤の外で、必ず負ける）。オーナー判断で Unity は許す（`GameSession.ValidateMove` のコメント）。台帳への記録漏れを 2026-12-07 に補った |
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
| B-10 | Swift ブランチ `claude/sharp-sagan-ynlb48` の残り | 未移植・一部未確認 | ① 英語対応 (0ce1830) は画面の文・辞書・テストまで移植済み (2026-12-06)。iOS の Info.plist 側 (トラッキング許可文の英語・対応言語の表示) と英語での見た目の確認は残り ②③ の「未確認」は 2026-12-07 の監査で確かめ、未移植と分かったものを B-12〜B-20 に分けた。移植済みと確認できたもの: 曲の使い分けと効果音 5 種・キャラの絵・リザルトの作り・チュートリアルの 4 方向・ナイトのランキング許可（rules がデプロイ済みかは未確認）。実績の判定は fe70fc6 で移植済み。このブランチにある古い Swift のファイルは直していない |
| B-19 | 自己ベスト直後のレビュー依頼 (Swift 998fd33) | 未移植 | Swift は 2 回目以降の自己ベスト（5 階以上）で 1 回だけレビューを頼む（`reviewPromptMinFloor`）。Unity にはレビュー依頼そのものが無い。通知の許可は B-3 とセット |
| B-20 | 分析イベントと計測の差 | 未移植 | Swift だけにある: `eg_game_ready_shown`・`eg_home_button_tapped`（button）・`eg_share_tapped`（floor）。チュートリアルの `step_number` は Swift 1〜4・Unity 1〜6。`purchase` の金額は、Unity では円の固定値（海外のストアでは実際の額とずれる）。`eg_first_move`・`eg_interstitial_shown` とチュートリアル 4 ページ目（Unity は 6 ページ目）の文は 2026-12-08 に移植済み |

※ B-7（iOS: `tutorial_complete` のファサード迂回）は 2026-07-15 解消: GA4 コンバージョン発火を v1.1 オンボーディング初回完了時（OnboardingTutorialView）へ移設し、「遊び方」再視聴経路からは削除。A 表の `tutorial_complete` 行も参照。

## 運用

- 新規の意図的差分: A 表へ 1 行追加（項目・内容・理由）
- B 表の解消: 該当行を削除し、対応コミットを Git メッセージに記録
- 四半期ごと（または大型リリース前）に `/parity-check` skill で再監査
