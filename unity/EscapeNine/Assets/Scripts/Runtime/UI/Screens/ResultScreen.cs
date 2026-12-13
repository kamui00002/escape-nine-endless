// ResultScreen.cs
// Swift 正本: Views/Result/ResultView.swift (Sprint 1「発射台型 Game Over」)
//             + Views/Components/ShareSheet.swift (シェア導線 = ShareTextBuilder)
// 「離脱口」ではなく「発射台」: 巨大リトライを主役に、シェア/ホームは補助ボタン。
// Sprint 1 の 5 要素 = 1) 惜しさメーター 2) 巨大リトライ 3) 挑戦時間 4) 自己ベスト誘発演出 5) シェア
// を静的 UI として移植する (bounceIn / shimmer / glow 等のアニメーション演出は Phase 4 送り)。
// 統計カードは Swift 998fd33 / 0e00211 (ブランチ claude/sharp-sagan-ynlb48) の形: 到達階層の横に負けた瞬間の盤面
// (DefeatBoardWidget)、その下に「あと1マスで生存」・挑戦時間・次の目標。
//
// レイアウトは全て UIFactory.Place の親比率 0..1 (固定 px 禁止)。
// 座標系は Unity 左下原点: cy が大きいほど画面上部 (Swift の top-left と逆)。

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using EscapeNine.Core;
using EscapeNine.Runtime.Haptics;
using EscapeNine.Runtime.Ranking;
using EscapeNine.Runtime.UI.Fx;

namespace EscapeNine.Runtime.UI
{
    /// <summary>
    /// リザルト画面 (ScreenId.Result)。
    /// payload は ScreenPayloads.cs の <see cref="ResultPayload"/> を正の契約とする。
    /// null または別型が来た場合は GameController / GameSession / PlayerState から補完し、
    /// payload なしでも完全動作する (Swift の ResultView デフォルト引数と同じ後方互換思想)。
    /// </summary>
    public sealed class ResultScreen : ScreenBase
    {
        public override ScreenId Id => ScreenId.Result;

        // MARK: - 表示データ (OnShow で解決した結果のスナップショット)

        private struct ResultData
        {
            public int Floor;               // 到達階層 (勝利時は 100)
            public bool IsVictory;
            public DefeatReason? Reason;    // 敗北時のみ
            public bool IsDaily;            // デイリーのラン (自己ベスト・次の目標を出さない)
            public bool IsNewBest;          // Swift: isPersonalBest = floor > previousBest
            public int PreviousBest;        // 「ベスト: N階」・次の目標の表示用 (永続化前の最高記録)
            public double ElapsedSeconds;   // 挑戦時間
            public int PlayerPosition;      // シェア用 (1-9)
            public int EnemyPosition;       // シェア用 (1-9)
            public DefeatSnapshot Snapshot; // 負けた瞬間の盤面 (時間切れ・捕まったときだけ。Swift: defeatSnapshot)
        }

        private ResultData _data;

        /// <summary>負けた盤面に出すキャラ (終わったランで使ったキャラ。「もう一回」のキャラは GameController.RetryRun が決める)</summary>
        private CharacterType _boardCharacter = CharacterType.Hero;

        // MARK: - 動的 UI 参照 (OnShow のたびに書き換える)
        private TextMeshProUGUI _titleLabel;
        private RectTransform _bestBadge;       // 「自己ベスト!」バッジ (新記録時のみ)
        private TextMeshProUGUI _bestCaptionLabel;         // 「ベスト: N階」(新記録でない時のみ)
        // 統計カードの中身 (Swift 998fd33 の statsSection: 到達階層の横に負けた盤面、その下に 3 行)。
        // 出す行が場面で変わるので、位置は ApplyData のたびに LayoutStatsCard で決め直す。
        private TextMeshProUGUI _floorCaptionLabel;
        private TextMeshProUGUI _floorNumberLabel;
        private TextMeshProUGUI _defeatLabel;           // 敗因 (到達階層の下)
        private DefeatBoardWidget _defeatBoard;         // 負けた瞬間の盤面 (Swift: DefeatBoardView)
        private TextMeshProUGUI _nearMissLabel;         // 「あと1マスで生存だった!」
        private TextMeshProUGUI _elapsedLabel;
        private TextMeshProUGUI _goalLabel;             // 次の目標
        private TextMeshProUGUI _offlineNoteLabel;      // 「ハイスコアの保存にはネット接続が必要です」(カードの下)
        private GameObject _oneTapLayer;        // ワンタップリトライ用透明レイヤー
        private RectTransform _toast;
        private TextMeshProUGUI _toastLabel;
        private Coroutine _toastRoutine;

        // ---- 実績解除ポップアップ (Swift: AchievementPopupView) ----
        private RectTransform _achievementPopup;
        private Image _achievementPopupImage;
        private TextMeshProUGUI _achievementPopupLabel;
        private Coroutine _achievementPopupRoutine;

        // MARK: - 内部状態

        // App.cs は screen.BuildUI() → Router.Register(screen) の順で呼び、Register 内でも
        // BuildUI() が走るため計 2 回呼ばれる。二重構築 (UI が重なって全ボタン二重化) を防ぐガード。
        private bool _built;
        private bool _subscribed;

        /// <summary>
        /// ラン開始時点の最高記録スナップショット (-1 = 未取得)。payload 欠損時のフォールバック用。
        /// Swift はリザルト表示前に GameView が「永続化する直前の highestFloor」を previousBest として
        /// 渡すが、Unity 版は GameController.EndGame が先に UpdateHighestFloor するため、
        /// リザルト表示時に PlayerState を読むと常に「新記録でない」判定になってしまう。
        /// そこで OnGameStarted 時点の HighestFloor を控えておく — ラン中に HighestFloor は
        /// 変化しない (EndGame でのみ更新) ので、このスナップショットが Swift の previousBest と一致する。
        /// </summary>
        private int _bestBeforeRun = -1;

        /// <summary>Swift: appearTime。eg_retry_tapped.seconds_until_tap の基準 (Phase 3 計装用)。</summary>
        private float _shownAtRealtime;

        // MARK: - Phase 4 (juice) 演出用の参照・コルーチンハンドル
        // 「発射台」演出 (担当B): 既存の ApplyData (表示 ON/OFF ロジック) は変更せず、
        // 演出だけをここに追加する。参照は BuildUI で 1 回だけ捕捉する。
        private RectTransform _statsCardRt;      // 統計カード (時差 SlideIn 用。Swift: statsSection.slideIn(from:.bottom, delay:0.4))
        private RectTransform _retryButtonRt;    // 巨大リトライボタン (BeatPulse + フォールバックパルス用)
        private Image _bestBadgeImage;           // 「自己ベスト!」バッジの背景 (Flash用)

        // ---- 全画面広告 (出すかどうかは InterstitialGate が決める) ----
        private Coroutine _interstitialRoutine;
        private bool _gameEndRegistered; // このリザルトを数えたか (OnShow だけ送り直されても 2 回数えない。Swift: adShown)
        private Coroutine _reviewRoutine;
        private bool _reviewJudged;      // このリザルトでレビュー依頼を判定したか (OnShow の送り直しで 2 回判定しない。OnHide で戻す)
        private bool _left;              // 「もう一回」「ホーム」で先へ進んだか (広告が開く途中の連打で 2 回進まない)

        private Coroutine _entranceRoutine;
        private Coroutine _newRecordLoopRoutine;
        private Coroutine _retryFallbackPulseRoutine;

        // MARK: - BuildUI

        public override void BuildUI()
        {
            if (_built) return; // Router.Register が 1 回だけ呼ぶ (再入防御。呼び出し元は ScreenRouter.Register のみ)
            _built = true;

            // 画面ルートを親いっぱいに固定 (シーン側の配置ミスに影響されないための防御。HomeScreen と同作法)
            var rootRt = GetComponent<RectTransform>();
            if (rootRt != null)
            {
                rootRt.anchorMin = Vector2.zero;
                rootRt.anchorMax = Vector2.one;
                rootRt.offsetMin = Vector2.zero;
                rootRt.offsetMax = Vector2.zero;
            }

            // ---- 背景 (Swift: GameBackground)。ノッチ下まで全面に敷く ----
            var bg = UIFactory.ColorRect(transform, "Background", UITheme.Background);
            UIFactory.Place((RectTransform)bg.transform, 0.5f, 0.5f, 1f, 1f);

            // ---- ワンタップリトライ用透明レイヤー (Swift: Sprint 1 Issue 02) ----
            // Swift は ZStack 最下層に Color.clear + onTapGesture を敷き、上に重なるボタンが
            // ヒットテストで優先される。uGUI では「先に生成した兄弟」が描画順で下 = raycast 優先度も低い。
            // 後から生成するボタン群がタップを先取りするため、Swift と同じ
            // 「ボタン優先・余白タップでリトライ」の優先順位がそのまま成立する。
            // alpha=0 の Image でも raycastTarget=true (Panel の仕様) ならタップを拾える。
            RectTransform oneTap = UIFactory.Panel(transform, "OneTapRetryLayer", new Color(0f, 0f, 0f, 0f));
            Button oneTapButton = oneTap.gameObject.AddComponent<Button>();
            oneTapButton.transition = Selectable.Transition.None; // 透明レイヤーなので視覚フィードバック無し
            oneTapButton.onClick.AddListener(() => TriggerRetry(HapticStyle.Light));
            _oneTapLayer = oneTap.gameObject;

            // ---- コンテンツはセーフエリア内に収める (SwiftUI では自動処理されていた部分) ----
            RectTransform safe = UIFactory.Panel(transform, "SafeArea");
            safe.gameObject.AddComponent<SafeAreaFitter>();

            // ---- タイトル (VICTORY! / DEFEAT) ----
            // Swift はグラデーション文字 + グロー。単色に簡略化 (グラデ/グロー/bounceIn は Phase 4)。
            _titleLabel = UIFactory.Label(safe, "Title", "DEFEAT", 110, UITheme.Warning,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place((RectTransform)_titleLabel.transform, 0.5f, 0.905f, 0.9f, 0.08f);

            // ---- 自己ベスト演出 (Swift: personalBestSection) ----
            // 新記録時: 「自己ベスト!」バッジ / 非更新時: 「ベスト: N階」控えめ表示 (排他)
            _bestBadge = UIFactory.Panel(safe, "PersonalBestBadge", UITheme.WithAlpha(UITheme.Available, 0.18f));
            UIFactory.Place(_bestBadge, 0.5f, 0.825f, 0.56f, 0.048f);
            AddBorder(_bestBadge, UITheme.WithAlpha(UITheme.Available, 0.6f), 0.010f, 0.06f);
            _bestBadgeImage = _bestBadge.GetComponent<Image>(); // Phase4 juice: NEW RECORD ループ内で Flash する対象
            TextMeshProUGUI badgeLabel = UIFactory.Label(_bestBadge, "Label", Loc.T("自己ベスト!"), 48, UITheme.Available,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place((RectTransform)badgeLabel.transform, 0.5f, 0.5f, 1f, 1f);

            _bestCaptionLabel = UIFactory.Label(safe, "PreviousBestCaption", "",
                32, UITheme.WithAlpha(UITheme.TextColor, 0.7f));
            UIFactory.Place((RectTransform)_bestCaptionLabel.transform, 0.5f, 0.825f, 0.6f, 0.04f);

            // ---- 統計カード (Swift: statsSection / GameCard。998fd33 で組み替えた形) ----
            // 到達階層 (と敗因) の横に負けた盤面、その下に「あと1マス」・挑戦時間・次の目標。
            // 使用キャラクター・NEW RECORD!・最高記録の行は Swift と同じく外した (自己ベストは上のバッジで出す)。
            // 中身の位置とカードの高さは、出す行に合わせて LayoutStatsCard が決める。
            RectTransform card = UIFactory.Panel(safe, "StatsCard", UITheme.BackgroundSecondary);
            AddBorder(card, UITheme.WithAlpha(UITheme.GridBorder, 0.5f), 0.008f, 0.012f); // GameCard のゴールド枠
            _statsCardRt = card; // Phase4 juice: タイトルより遅れて SlideIn する時差演出用

            _floorCaptionLabel = UIFactory.Label(card, "FloorCaption", Loc.T("到達階層"),
                32, UITheme.WithAlpha(UITheme.TextColor, 0.7f));

            // Swift: AnimatedNumber (0.8 秒カウントアップ) + glow → 静的表示に簡略化 (Phase 4)
            _floorNumberLabel = UIFactory.Label(card, "FloorNumber", "1", 130, UITheme.Available,
                TextAnchor.MiddleCenter, FontStyle.Bold);

            // 敗因 (Swift: result == .lose && defeatReason != nil のときのみ。
            //  SF Symbols アイコン (exclamationmark.triangle / clock.badge.xmark) は文字だけに簡略化)
            _defeatLabel = UIFactory.Label(card, "DefeatReason", "", 34, UITheme.Warning);

            // 負けた瞬間の盤面 (Swift: result == .lose かつ defeatSnapshot があるときだけ)
            _defeatBoard = new DefeatBoardWidget(card);

            // 「別のマスなら助かった」とき。助かったマスは盤面の緑のチェックで示す (Swift: flame アイコンは省略)
            _nearMissLabel = UIFactory.Label(card, "NearMiss", Loc.T("あと1マスで生存だった!"),
                40, UITheme.Warning, TextAnchor.MiddleCenter, FontStyle.Bold);

            // 挑戦時間 (Swift: elapsedSeconds > 0 のときのみ。caption・textSecondary。stopwatch アイコンは省略)
            _elapsedLabel = UIFactory.Label(card, "Elapsed", "", 30, UITheme.GoldText);

            // 次の目標 (Swift: nextGoalText。flag アイコンは省略)
            _goalLabel = UIFactory.Label(card, "NextGoal", "", 38, UITheme.Available);

            // 表示前も、全部の行を出したときの位置に置いておく (OnShow のたびに出す行に合わせて決め直す)。
            // 置かないと中身がカードいっぱいに重なったままになり、重なり監査 (BuildUI 直後の状態を見る) が NG になる。
            LayoutStatsCard(showBoard: true, showReason: true, showNearMiss: true, showElapsed: true, showGoal: true);

            // アカウントが無い (一度もサインインできていない) ときだけ、成績の欄の下に小さく出す
            // (Swift: !firebaseService.isSignedIn。位置は LayoutStatsCard がカードの下に合わせる)。
            _offlineNoteLabel = UIFactory.Label(safe, "OfflineNote", Loc.T("ハイスコアの保存にはネット接続が必要です"),
                28, UITheme.WithAlpha(UITheme.TextColor, 0.7f));
            LayoutStatsCard(showBoard: true, showReason: true, showNearMiss: true, showElapsed: true, showGoal: true);

            // ---- 巨大リトライボタン (Swift: buttonSection の主役、height 96 相当) ----
            // Swift は available→success の対角グラデーション + glow。単色 (中間色) に簡略化 (Phase 4)。
            Color retryBg = Color.Lerp(UITheme.Available, UITheme.Success, 0.5f);
            Button retryButton = UIFactory.TextButton(safe, "RetryButton", Loc.T("もう一回"), 64,
                retryBg, Color.white, TriggerRetry);
            var retryRt = (RectTransform)retryButton.transform;
            UIFactory.Place(retryRt, 0.5f, 0.30f, 0.88f, 0.11f);
            AddBorder(retryRt, UITheme.WithAlpha(Color.white, 0.25f), 0.006f, 0.03f);
            _retryButtonRt = retryRt;
            // Phase4 juice: 曲が再生中 (Conductor が拍を刻んでいる) の間は拍に合わせて微パルス。
            // 停止中 (Result 画面の常態) は RetryFallbackPulseRoutine が 1 秒周期の自前パンチで代替する。
            BeatPulse retryBeatPulse = retryRt.gameObject.AddComponent<BeatPulse>();
            retryBeatPulse.scaleAmount = 0.05f;
            retryBeatPulse.alphaAmount = 0f;
            retryBeatPulse.onlyWhilePlaying = true;

            // ---- 補助ボタン (シェア / ホーム)。Swift: 横並び 2 分割・控えめトーン ----
            Color subBg = UITheme.WithAlpha(UITheme.TextColor, 0.08f);
            Button shareButton = UIFactory.TextButton(safe, "ShareButton", Loc.T("シェア"), 36,
                subBg, UITheme.TextColor, HandleShare);
            UIFactory.Place((RectTransform)shareButton.transform, 0.275f, 0.21f, 0.42f, 0.055f);

            Button homeButton = UIFactory.TextButton(safe, "HomeButton", Loc.T("ホーム"), 36,
                subBg, UITheme.TextColor, HandleHome);
            UIFactory.Place((RectTransform)homeButton.transform, 0.725f, 0.21f, 0.42f, 0.055f);

            // ---- トースト (「コピーしました」。共有シートを出せない Editor・Mac でシェアを押したときの通知) ----
            _toast = UIFactory.Panel(safe, "Toast", UITheme.WithAlpha(Color.black, 0.75f));
            UIFactory.Place(_toast, 0.5f, 0.115f, 0.5f, 0.045f);
            _toastLabel = UIFactory.Label(_toast, "Label", Loc.T("コピーしました"), 32, UITheme.GoldText);
            UIFactory.Place((RectTransform)_toastLabel.transform, 0.5f, 0.5f, 1f, 1f);
            _toast.gameObject.SetActive(false);

            // ---- 実績解除ポップアップ (Swift: AchievementPopupView。簡易バナー) ----
            // 最後に生成し、他の全要素より手前に描画されるようにする (Toast と同じ作法)。
            // 画面上端ぎりぎりに置くことで Title (cy=0.905, 高さ 0.08 → 上端 0.945) との重なりを避ける。
            _achievementPopup = UIFactory.Panel(safe, "AchievementPopup", UITheme.BackgroundSecondary);
            UIFactory.Place(_achievementPopup, 0.5f, 0.972f, 0.86f, 0.055f);
            AddBorder(_achievementPopup, UITheme.WithAlpha(UITheme.Available, 0.6f), 0.008f, 0.05f);
            _achievementPopupImage = _achievementPopup.GetComponent<Image>(); // FxKit.Flash 対象
            _achievementPopupLabel = UIFactory.Label(_achievementPopup, "Label", "", 32, Color.white,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place((RectTransform)_achievementPopupLabel.transform, 0.5f, 0.5f, 0.92f, 0.85f);
            _achievementPopup.gameObject.SetActive(false);

            TrySubscribe();
        }

        // MARK: - 統計カードの配置 (セーフエリアの高さに対する比率)

        private const float CardTop = 0.765f;        // カードの上端 (自己ベストバッジの下)
        private const float CardWidth = 0.84f;
        private const float CardPadTop = 0.014f;
        private const float CardPadBottom = 0.016f;
        /// <summary>到達階層と盤面の段。盤面の一辺は Swift の min(幅 × 0.34, 高さ × 0.18) に近い大きさになる。
        /// 盤面が無いときも同じ高さにする (到達階層の数字 130pt の行の高さが iPad でも収まるように)。</summary>
        private const float TopRow = 0.17f;
        private const float RowGap = 0.006f;
        private const float NearMissRowHeight = 0.04f;
        private const float ElapsedRowHeight = 0.032f;
        private const float GoalRowHeight = 0.04f;
        private const float OfflineNoteHeight = 0.03f;
        private const float OfflineNoteGap = 0.006f;
        /// <summary>盤面を置く領域 (カードの幅に対する比率)。中の盤面はこの領域に収まる正方形。</summary>
        private const float BoardAreaCenterX = 0.735f;
        private const float BoardAreaWidth = 0.43f;

        /// <summary>
        /// 統計カードの中身を、出す行に合わせて上から詰めて置き、カードの高さも合わせる。
        /// Swift は VStack が中身に合わせて縮むが、uGUI は比率で置くので、ここで計算する。
        /// 下の行 (あと1マス・挑戦時間・次の目標) は出さないとき詰める。カードの上端は動かさない。
        /// </summary>
        private void LayoutStatsCard(bool showBoard, bool showReason, bool showNearMiss, bool showElapsed, bool showGoal)
        {
            float topRow = TopRow;
            float height = CardPadTop + topRow + CardPadBottom;
            if (showNearMiss) height += RowGap + NearMissRowHeight;
            if (showElapsed) height += RowGap + ElapsedRowHeight;
            if (showGoal) height += RowGap + GoalRowHeight;

            UIFactory.Place(_statsCardRt, 0.5f, CardTop - height * 0.5f, CardWidth, height);

            // カードの中の位置: 上端からの距離 (セーフエリア比) → カードの比率
            float y = CardPadTop;
            void PlaceRow(RectTransform rt, float cx, float top, float w, float h)
            {
                UIFactory.Place(rt, cx, 1f - (top + h * 0.5f) / height, w, h / height);
            }

            // 到達階層の列 (盤面があれば左に寄せ、無ければ真ん中)
            float columnX = showBoard ? 0.27f : 0.5f;
            float columnW = showBoard ? 0.50f : 0.90f;
            // DotGothic16 の実メトリクスで FloorNumber(130pt) と重ならないよう、見出しと数字は段を分ける (W1 監査)。
            // 数字の行の高さは 188 (参照単位)。iPad (キャンバスの高さ ≒ 1987) でも 0.17 × 0.56 × 1987 ≒ 189 で収まる。
            // 見出し (32pt → 46) と敗因 (34pt → 49) は 0.17 × 0.17 × 1987 ≒ 57 で収まる。2026-12-06 実測
            float captionH = topRow * 0.17f;
            float numberH = topRow * 0.56f;
            float reasonH = topRow * 0.17f;
            float columnH = captionH + numberH + (showReason ? reasonH : 0f);
            float columnTop = y + (topRow - columnH) * 0.5f; // 段の中で上下の真ん中に
            PlaceRow((RectTransform)_floorCaptionLabel.transform, columnX, columnTop, columnW, captionH);
            PlaceRow((RectTransform)_floorNumberLabel.transform, columnX, columnTop + captionH, columnW, numberH);
            PlaceRow((RectTransform)_defeatLabel.transform, columnX, columnTop + captionH + numberH, columnW, reasonH);

            PlaceRow(_defeatBoard.Rect, BoardAreaCenterX, y, BoardAreaWidth, topRow);
            y += topRow;

            if (showNearMiss)
            {
                y += RowGap;
                PlaceRow((RectTransform)_nearMissLabel.transform, 0.5f, y, 0.92f, NearMissRowHeight);
                y += NearMissRowHeight;
            }
            if (showElapsed)
            {
                y += RowGap;
                PlaceRow((RectTransform)_elapsedLabel.transform, 0.5f, y, 0.92f, ElapsedRowHeight);
                y += ElapsedRowHeight;
            }
            if (showGoal)
            {
                y += RowGap;
                PlaceRow((RectTransform)_goalLabel.transform, 0.5f, y, 0.92f, GoalRowHeight);
            }

            // カードのすぐ下 (カードの下端は上で決めた height から)。リトライボタンの上端 (0.355) より上に収まる。
            if (_offlineNoteLabel != null)
                UIFactory.Place((RectTransform)_offlineNoteLabel.transform, 0.5f,
                    CardTop - height - OfflineNoteGap - OfflineNoteHeight * 0.5f, CardWidth, OfflineNoteHeight);

            _defeatLabel.gameObject.SetActive(showReason);
            _defeatBoard.Rect.gameObject.SetActive(showBoard);
            _nearMissLabel.gameObject.SetActive(showNearMiss);
            _elapsedLabel.gameObject.SetActive(showElapsed);
            _goalLabel.gameObject.SetActive(showGoal);
        }

        /// <summary>アカウントが無いとき (または通信の部品が無いとき) だけ注記を出す。</summary>
        public static bool ShouldShowOfflineNote(OnlineRankingService online) => online == null || !online.HasAccount;

        /// <summary>
        /// 枠線 (Swift: RoundedRectangle().stroke() 相当の簡易版)。
        /// tx = 左右線の太さ (要素幅比)、ty = 上下線の太さ (要素高さ比)。
        /// 角丸は uGUI 標準では不可のため直角枠 (角丸スプライト化は Phase 4)。
        /// </summary>
        private static void AddBorder(RectTransform target, Color color, float tx, float ty)
        {
            UIFactory.Place((RectTransform)UIFactory.ColorRect(target, "BorderTop", color).transform,
                0.5f, 1f, 1f, ty);
            UIFactory.Place((RectTransform)UIFactory.ColorRect(target, "BorderBottom", color).transform,
                0.5f, 0f, 1f, ty);
            UIFactory.Place((RectTransform)UIFactory.ColorRect(target, "BorderLeft", color).transform,
                0f, 0.5f, tx, 1f);
            UIFactory.Place((RectTransform)UIFactory.ColorRect(target, "BorderRight", color).transform,
                1f, 0.5f, tx, 1f);
        }

        // MARK: - ライフサイクル

        public override void OnShow(object payload)
        {
            TrySubscribe(); // BuildUI 時点で App 未初期化だった場合の保険

            _shownAtRealtime = Time.realtimeSinceStartup; // Swift: appearTime = Date()
            _data = ResolveData(payload as ResultPayload);
            ApplyData();
            PlayEntranceEffects(); // Phase4 juice: 表示データ確定後に演出を開始 (ApplyData のロジックには手を入れない)

            // 自己ベスト更新ファンファーレ。リザルト BGM を止めてから鳴らす (Swift: ResultView.onAppear)
            if (_data.IsNewBest && _data.Floor >= GameConfig.PersonalBestPromptMinFloor && App.I != null)
            {
                App.I.Audio.StopBgm();
                App.I.Audio.PlaySfx("sfx_new_record");
            }

            // Swift: onAppear の Haptic (win=heavy / lose=medium)
            if (App.I != null) App.I.Haptics?.Impact(_data.IsVictory ? HapticStyle.Heavy : HapticStyle.Medium);

            // 全画面広告は毎回は出さない。出す回だけ、リザルトを 0.5 秒見せてから出す (Swift: ResultView.onAppear)
            _left = false;
            if (!_gameEndRegistered && App.I != null && App.I.Interstitials != null)
            {
                _gameEndRegistered = true;
                App.I.Interstitials.RegisterGameEnd();
                if (App.I.Interstitials.IsPending) _interstitialRoutine = StartCoroutine(InterstitialRoutine());
            }

            // 自己ベスト直後のレビュー依頼 (Swift: ResultView.askAfterPersonalBestIfNeeded。通知の段は無い)。
            // 正規ルート (payload あり) だけ。広告の判定のあとで見るので、広告を出す回は頼まない。
            if (!_reviewJudged)
            {
                _reviewJudged = true;
                if (payload is ResultPayload && App.I != null && App.I.Reviews != null)
                {
                    bool adPending = App.I.Interstitials != null && App.I.Interstitials.IsPending;
                    if (App.I.Reviews.ShouldAsk(_data.IsNewBest, _data.Floor, adPending))
                    {
                        _reviewRoutine = StartCoroutine(ReviewRoutine());
                    }
                }
            }
        }

        private IEnumerator ReviewRoutine()
        {
            yield return new WaitForSecondsRealtime((float)GameConfig.PersonalBestPromptDelaySeconds);
            _reviewRoutine = null;
            App.I.Reviews.Ask();
        }

        private IEnumerator InterstitialRoutine()
        {
            yield return new WaitForSecondsRealtime(GameConfig.InterstitialDelaySeconds);
            _interstitialRoutine = null;
            App.I.Interstitials.ShowPending();
        }

        public override void OnHide()
        {
            _gameEndRegistered = false;
            _reviewJudged = false;
            if (_reviewRoutine != null) { StopCoroutine(_reviewRoutine); _reviewRoutine = null; } // 離れたら頼まない (次の機会へ)
            if (_interstitialRoutine != null) { StopCoroutine(_interstitialRoutine); _interstitialRoutine = null; }
            HideToast();
            StopEntranceEffects();
            if (_achievementPopup != null) _achievementPopup.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_subscribed && App.I != null && App.I.Game != null)
            {
                App.I.Game.OnGameStarted -= HandleGameStarted;
            }
        }

        /// <summary>GameController.OnGameStarted の購読 (自己ベストスナップショット用)。</summary>
        private void TrySubscribe()
        {
            if (_subscribed) return;
            if (App.I == null || App.I.Game == null) return;
            App.I.Game.OnGameStarted += HandleGameStarted;
            _subscribed = true;
        }

        private void HandleGameStarted()
        {
            // ラン開始 (GO) 時点の最高記録を控える。ラン中 HighestFloor は不変 (EndGame でのみ更新)
            // なので、この値が「永続化直前のベスト」= Swift の previousBest と一致する。
            if (App.I != null && App.I.Player != null)
            {
                _bestBeforeRun = App.I.Player.HighestFloor;
            }
        }

        // MARK: - データ解決 (ResultPayload → GameController/Session → PlayerState の順に補完)

        private ResultData ResolveData(ResultPayload p)
        {
            GameController game = (App.I != null) ? App.I.Game : null;
            GameSession session = (game != null) ? game.Session : null;
            PlayerState player = (App.I != null) ? App.I.Player : null;

            ResultData d = new ResultData();

            if (p != null)
            {
                // 正規ルート: GameScreen が ScreenPayloads.ResultPayload で全項目を渡してくる
                d.Floor = p.Floor;
                d.IsVictory = p.Won;
                d.Reason = p.DefeatReason;
                d.ElapsedSeconds = p.ElapsedSeconds;
                d.PlayerPosition = p.PlayerPosition;
                d.EnemyPosition = p.EnemyPosition;
                d.Snapshot = p.DefeatSnapshot;
                d.PreviousBest = p.PreviousBest;
                d.IsDaily = p.IsDaily;
                d.IsNewBest = p.IsNewBest;
            }
            else
            {
                // フォールバック: payload なし (または想定外の型)。サービス層から直接読む。
                d.Floor = (session != null) ? session.CurrentFloor
                        : (player != null) ? Math.Max(player.HighestFloor, 1) : 1;
                d.IsVictory = session != null && session.Status == GameStatus.Win;
                d.Reason = (session != null) ? session.LastDefeatReason : (DefeatReason?)null;
                d.ElapsedSeconds = (game != null) ? game.ElapsedSeconds : 0;
                d.PlayerPosition = (session != null) ? session.PlayerPosition : 0;
                d.EnemyPosition = (session != null) ? session.EnemyPosition : 0;
                d.Snapshot = (session != null) ? session.LastDefeatSnapshot : null;

                int stored = (player != null) ? player.HighestFloor : 0;
                if (_bestBeforeRun >= 0)
                {
                    d.PreviousBest = _bestBeforeRun;
                    d.IsNewBest = d.Floor > d.PreviousBest;
                }
                else
                {
                    // スナップショット未取得 (Result が単体で表示された等)。EndGame の永続化後なので
                    // floor >= 保存値 なら「今回が記録を作った」とみなす。previousBest=0 に落とすのは
                    // Swift のデフォルト値 0 (「常に新記録」の安全側) と同思想。
                    d.PreviousBest = stored;
                    d.IsNewBest = d.Floor >= stored && d.Floor > 0;
                    if (d.IsNewBest) d.PreviousBest = 0;
                }

                d.IsDaily = game != null && game.IsDailyRun;
                if (d.IsDaily) d.IsNewBest = false;
            }

            // 盤面に出すキャラ: デイリーのキャラ縛りでは PlayerState の選択キャラと違うことがあるので、終わったランの Session を先に見る。
            _boardCharacter = (session != null) ? session.CurrentCharacter.Type
                            : (player != null) ? player.SelectedCharacter : CharacterType.Hero;

            return d;
        }

        // MARK: - 表示反映

        private void ApplyData()
        {
            bool win = _data.IsVictory;

            // タイトル (Swift: resultTitle。グラデ + glow → 単色簡略化)
            _titleLabel.text = win ? "VICTORY!" : "DEFEAT";
            _titleLabel.color = win ? UITheme.Success : UITheme.Warning;
            // TODO(Phase 4): 勝利時の CelebrationEffect (紙吹雪) / bounceIn / shimmer / glow 演出。

            // 自己ベスト演出 (Swift: personalBestSection。バッジと「ベスト: N階」は排他)
            _bestBadge.gameObject.SetActive(_data.IsNewBest);
            // デイリーの階は普通の記録と比べられないので、「ベスト: N階」と次の目標も出さない
            bool showPrevBest = !_data.IsDaily && !_data.IsNewBest && _data.PreviousBest > 0;
            _bestCaptionLabel.gameObject.SetActive(showPrevBest);
            if (showPrevBest)
            {
                // 自己ベストまでの残りは、カードの「次の目標」に出す (Swift 998fd33 と同じ。2026-12-06 オーナー判断で
                // 旧 Unity 独自の「ベスト: N階（あとN階!）」= 超えるまでの階数 から揃えた)
                _bestCaptionLabel.text = Loc.F("ベスト: %lld階", _data.PreviousBest);
            }

            // 統計カード
            _floorNumberLabel.text = _data.Floor.ToString();

            // 敗因 (Swift: result == .lose && defeatReason != nil のときのみ)
            bool showReason = !win && _data.Reason.HasValue;
            if (showReason)
            {
                _defeatLabel.text = _data.Reason.Value == DefeatReason.CaughtByEnemy
                    ? Loc.T("敵に捕まった")
                    : Loc.T("時間切れ");
            }

            // 負けた瞬間の盤面 (Swift: result == .lose, let snapshot = defeatSnapshot)
            bool showBoard = !win && _data.Snapshot != null;
            if (showBoard) RenderDefeatBoard();

            bool showNearMiss = ShouldShowNearMiss();
            _nearMissLabel.color = UITheme.Warning; // 前回の表示で光らせている途中に閉じても、色を戻しておく

            bool showElapsed = _data.ElapsedSeconds > 0;
            if (showElapsed)
            {
                // Swift: Int(elapsedSeconds.rounded()) = 四捨五入 (banker's rounding にしない)
                int seconds = (int)Math.Round(_data.ElapsedSeconds, MidpointRounding.AwayFromZero);
                _elapsedLabel.text = Loc.F("今回の挑戦時間: %lld秒", seconds);
            }

            string goal = _data.IsDaily ? null : ResultGoal.NextGoalText(_data.Floor, _data.PreviousBest);
            bool showGoal = goal != null;
            if (showGoal) _goalLabel.text = goal;

            LayoutStatsCard(showBoard, showReason, showNearMiss, showElapsed, showGoal);
            _offlineNoteLabel.gameObject.SetActive(ShouldShowOfflineNote(App.I != null ? App.I.OnlineRanking : null));

            // ワンタップリトライ (Swift: oneTapRetryEnabled && result == .lose。設定画面と同一キーを共有)
            bool oneTap = !win && App.I != null && App.I.Player != null && App.I.Player.OneTapRetryEnabled;
            _oneTapLayer.SetActive(oneTap);

            HideToast();
        }

        /// <summary>
        /// 「あと1マスで生存だった!」を出すか。Swift: shouldShowNearMiss (97b9aa4)。
        /// 時間切れでは出さない。捕まったときに「別のマスなら助かった」ときだけ (助かったマスは盤面の緑のチェック)。
        /// </summary>
        private bool ShouldShowNearMiss()
        {
            return !_data.IsVictory
                && _data.Reason == DefeatReason.CaughtByEnemy
                && _data.Snapshot != null
                && _data.Snapshot.EscapeExisted;
        }

        /// <summary>
        /// 負けた盤面の絵を決めて描く。Swift: ResultView の DefeatBoardView 呼び出し (0e00211)。
        /// 捕まった: 自分は目がぐるぐる・鬼はパクッ / 時間切れ: 自分は焦り顔・鬼は得意顔。顔が無いキャラは全身の絵。
        /// </summary>
        private void RenderDefeatBoard()
        {
            bool caught = _data.Reason == DefeatReason.CaughtByEnemy;
            string playerSprite = Character.GetCharacter(_boardCharacter).SpriteName;
            string enemySprite = Floor.GetEnemySprite(_data.Floor);

            Sprite origin = UIFactory.LoadSprite(UIFactory.ResolveFaceSpriteName(playerSprite, FaceExpression.Normal));
            Sprite defeated = UIFactory.LoadSprite(UIFactory.ResolveFaceSpriteName(playerSprite,
                caught ? FaceExpression.Defeated : FaceExpression.Panic));
            Sprite enemy = UIFactory.LoadSprite(UIFactory.ResolveFaceSpriteName(enemySprite,
                caught ? FaceExpression.Chomp : FaceExpression.Smug));

            _defeatBoard.Render(_data.Snapshot, origin, defeated, enemy);
        }

        // MARK: - Phase 4 (juice) 演出 — 発射台型 GameOver
        // Swift 正本の bounceIn/slideIn/shimmer 相当を FxKit で移植する。
        // ここは演出専任: 表示 ON/OFF の判定は ApplyData に残したまま、副作用として動かすだけ。

        /// <summary>OnShow のたびに演出一式を (再) トリガーする。多重起動防止のため必ず前回分を止めてから開始する。</summary>
        private void PlayEntranceEffects()
        {
            if (_entranceRoutine != null) StopCoroutine(_entranceRoutine);
            _entranceRoutine = StartCoroutine(EntranceRoutine());

            if (_newRecordLoopRoutine != null) StopCoroutine(_newRecordLoopRoutine);
            _newRecordLoopRoutine = _data.IsNewBest ? StartCoroutine(NewRecordLoopRoutine()) : null;

            if (_retryFallbackPulseRoutine != null) StopCoroutine(_retryFallbackPulseRoutine);
            _retryFallbackPulseRoutine = StartCoroutine(RetryFallbackPulseRoutine());

            // 実績解除ポップアップ (Swift: AchievementPopupView)。新規解除が無ければ何もしない。
            if (_achievementPopupRoutine != null) StopCoroutine(_achievementPopupRoutine);
            var unlocked = (App.I != null && App.I.Game != null) ? App.I.Game.LastUnlockedAchievements : null;
            _achievementPopupRoutine = (unlocked != null && unlocked.Count > 0)
                ? StartCoroutine(AchievementPopupRoutine(unlocked))
                : null;
        }

        /// <summary>OnHide で確実に演出コルーチンを止める (SetActive(false) でも自動停止されるが、明示的に手当てする)。</summary>
        private void StopEntranceEffects()
        {
            if (_entranceRoutine != null) { StopCoroutine(_entranceRoutine); _entranceRoutine = null; }
            if (_newRecordLoopRoutine != null) { StopCoroutine(_newRecordLoopRoutine); _newRecordLoopRoutine = null; }
            if (_retryFallbackPulseRoutine != null) { StopCoroutine(_retryFallbackPulseRoutine); _retryFallbackPulseRoutine = null; }
            if (_achievementPopupRoutine != null) { StopCoroutine(_achievementPopupRoutine); _achievementPopupRoutine = null; }
        }

        /// <summary>
        /// 実績解除ポップアップ (Swift: AchievementPopupView の移植。簡易バナー + FxKit SlideIn/Flash)。
        /// 複数解除時は 1 件ずつ順番に表示する (Swift は解除ごとに個別ポップアップが出る挙動を踏襲)。
        /// </summary>
        private IEnumerator AchievementPopupRoutine(IReadOnlyList<Achievement> achievements)
        {
            foreach (var achievement in achievements)
            {
                _achievementPopupLabel.text = Loc.T("実績解除！") + " " + achievement.Title() + "\n" + achievement.Description();

                var rt = _achievementPopup;
                rt.anchoredPosition = Vector2.zero; // 中断残留対策 (EntranceRoutine と同じ作法)
                _achievementPopup.gameObject.SetActive(true);

                FxKit.SlideIn(this, rt, new Vector2(0f, 80f), 0.25f);
                if (_achievementPopupImage != null) FxKit.Flash(this, _achievementPopupImage, UITheme.Available, 0.3f);

                yield return new WaitForSecondsRealtime(2.5f); // Swift: 2.5 秒表示

                _achievementPopup.gameObject.SetActive(false);
                yield return new WaitForSecondsRealtime(0.15f); // 次のポップアップとの間隔
            }
            _achievementPopupRoutine = null;
        }

        /// <summary>
        /// Swift: resultTitle.bounceIn(delay:0.1) → statsSection.slideIn(from:.bottom, delay:0.4) の時差演出。
        /// タイトルは上から滑り込んで着地時に軽くシェイク、統計カードは少し遅れて下から滑り込む。
        /// </summary>
        private IEnumerator EntranceRoutine()
        {
            // 再入防御: 直前の OnShow 中に演出が OnHide (SetActive(false)) で強制中断された場合、
            // anchoredPosition が中間値のまま残ることがある。Place() は offsetMin/Max=0 で
            // 配置しているため「静止位置 = (0,0)」が保証される — 毎回ここへ揃えてから滑り込ませる。
            var titleRt = (RectTransform)_titleLabel.transform;
            titleRt.anchoredPosition = Vector2.zero;

            Vector2 statsCardOffset = new Vector2(0f, -260f);
            if (_statsCardRt != null)
            {
                // カードは常時アクティブ (ApplyData で SetActive 制御されない) なので、
                // 遅延中は「静止位置のまま丸見え」にならないよう最初からオフセット位置に置く。
                // SlideIn 呼び出し直前に静止位置へ戻し、そこを target として滑り込ませる
                // (Reduce Motion 時は事前オフセットをスキップし静止位置のまま据え置く)。
                _statsCardRt.anchoredPosition = FxKit.MotionEnabled ? statsCardOffset : Vector2.zero;
            }

            const float titleSlideDuration = 0.3f;
            FxKit.SlideIn(this, titleRt, new Vector2(0f, 240f), titleSlideDuration);
            yield return new WaitForSecondsRealtime(titleSlideDuration);
            FxKit.ShakeRect(this, titleRt, 10f, 0.22f);

            yield return new WaitForSecondsRealtime(0.15f); // 時差演出: カードはタイトルより遅れて登場
            if (_statsCardRt != null)
            {
                _statsCardRt.anchoredPosition = Vector2.zero; // SlideIn の target = ここを静止位置として捕捉させる
                FxKit.SlideIn(this, _statsCardRt, statsCardOffset, 0.35f);
            }

            // 「あと1マスで生存」(Swift: shouldShowNearMiss) が出るときだけ、文字を一瞬白く光らせる。
            // 文字はカードの中にあるので、カードが滑り込み終わってから光らせる (途中だと画面外で光って見えない)。
            if (ShouldShowNearMiss() && _nearMissLabel != null)
            {
                yield return new WaitForSecondsRealtime(0.35f);
                FxKit.Flash(this, _nearMissLabel, Color.white, 0.4f);
            }
        }

        /// <summary>
        /// 自己ベスト更新の間、2 秒周期で控えめに祝福を繰り返す: 「自己ベスト!」バッジのパンチ + 金の破片バースト +
        /// フラッシュ。無限ループだが OnHide / 画面非活性で必ず止まる。
        /// (カード内の「NEW RECORD!」は Swift 998fd33 に合わせて外したので、上の「自己ベスト!」バッジで祝う)
        /// </summary>
        private IEnumerator NewRecordLoopRoutine()
        {
            // 再入防御: 中断された前回ループの残り scale を静止値へ揃えてから開始する。
            _bestBadge.localScale = Vector3.one;

            // タイトルとカードの登場演出が落ち着くまで初回バーストを待つ (EntranceRoutine の
            // 合計尺 ≈ 0.3 + 0.15 + 0.35 秒に合わせる)。
            yield return new WaitForSecondsRealtime(0.8f);

            while (true)
            {
                FxKit.PunchScale(this, _bestBadge, 0.12f, 0.4f);
                if (FxLayer.I != null) FxLayer.I.BurstAt(_bestBadge, UITheme.Available, 10, 500f);
                if (_bestBadgeImage != null) FxKit.Flash(this, _bestBadgeImage, UITheme.GoldText, 0.5f);
                yield return new WaitForSecondsRealtime(2.0f);
            }
        }

        /// <summary>
        /// 巨大リトライボタンの「押したくなる」誘導。BeatPulse は Conductor 再生中のみ脈動するため、
        /// Result 画面のように BGM の拍が進んでいない間は自前の 1 秒周期パンチでフォールバックする。
        /// </summary>
        private IEnumerator RetryFallbackPulseRoutine()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(1.0f);
                bool conductorPlaying = App.I != null && App.I.Conductor != null && App.I.Conductor.SongPositionBeats > 0.0;
                if (!conductorPlaying && _retryButtonRt != null)
                {
                    // Result 画面では Conductor 停止が常態のため、実質こちらが「押したくなる」誘導の本体。
                    // Swift の glow(radius:18, intensity:0.7) 相当の主張度を狙い、控えめな BeatPulse (0.05) より強め。
                    FxKit.PunchScale(this, _retryButtonRt, 0.09f, 0.5f);
                }
            }
        }

        // MARK: - ボタンハンドラ

        /// <summary>
        /// リトライ (巨大ボタン + ワンタップレイヤー共通)。Swift: onPlayAgain
        /// Phase 6a (デスクトップ): KeyboardInput.cs (R/Space/Enter) からも同処理を呼べるよう公開する。
        /// </summary>
        public void TriggerRetry() => TriggerRetry(HapticStyle.Heavy);

        private void TriggerRetry(HapticStyle style)
        {
            if (App.I == null) return;

            App.I.Haptics?.Impact(style); // Swift: 押した瞬間に鳴らす (もう一回 = heavy / ワンタップ = light)

            App.I.Analytics.LogRetryTapped(_data.Floor, Time.realtimeSinceStartup - _shownAtRealtime);
            App.I.Audio.PlaySfx("button_tap");

            LeaveAfterPendingAd(() =>
            {
                // 選んでいるキャラと難易度で 1 階から即再スタート → Game 画面へ (デイリーのあとも普通のラン)。
                // GameScreen の契約 (GameScreen.cs 冒頭コメント):
                //   「HomeScreen / ResultScreen は StartNewRun() 済みで Show(Game) してくる (payload=null)」
                // → GameScreen はラン進行中 (Status==Playing) を検知し、プレゲームオーバーレイを
                //   出さず即 HUD に接続する。HomeScreen と同じ「StartNewRun → Show(Game)」順。
                // 注意: ここで GameStartRequest(AutoStart=true) を渡してはいけない —
                //   GameScreen.BeginRun がもう一度 StartNewRun してしまうため (二重開始)。
                App.I.Game.RetryRun();
                App.I.Router.Show(ScreenId.Game);
            });
        }

        /// <summary>
        /// リザルトを離れる。広告が 0.5 秒の待ちの途中なら先に出し、閉じてから進む (ゲーム中に広告がかぶさらないように)。
        /// 待っている広告が無ければすぐ進む。
        /// </summary>
        private void LeaveAfterPendingAd(Action leave)
        {
            void LeaveOnce()
            {
                if (_left) return;
                _left = true;
                leave();
            }

            if (App.I.Interstitials != null) App.I.Interstitials.ShowPending(LeaveOnce);
            else LeaveOnce();
        }

        /// <summary>ホームへ戻る。Swift: onHome (resetGame + メニュー BGM 復帰は QuitToHome が担う)</summary>
        private void HandleHome()
        {
            if (App.I == null) return;

            App.I.Haptics?.Impact(HapticStyle.Light);

            App.I.Analytics.LogHomeTapped(_data.Floor);
            App.I.Audio.PlaySfx("button_tap");
            LeaveAfterPendingAd(() =>
            {
                App.I.Game.QuitToHome();
                App.I.Router.Show(ScreenId.Home);
            });
        }

        /// <summary>
        /// シェア。Swift: ResultView の .sheet で ShareSheet (UIActivityViewController) を出す。
        /// 順番は 振動 → 音 → eg_share_tapped → 文を作る → 共有シート。
        /// 共有シートを出せない環境 (Editor・Mac) のときだけ、クリップボードコピー + 「コピーしました」。
        /// </summary>
        private void HandleShare()
        {
            if (App.I != null)
            {
                App.I.Haptics?.Impact(HapticStyle.Light); // Swift: HapticsHelper.impact(.light) が先
                App.I.Audio.PlaySfx("button_tap");
            }

            RunShare(_data.Floor, _data.ElapsedSeconds, _data.IsVictory, _data.PlayerPosition, _data.EnemyPosition,
                App.I != null ? App.I.Analytics : null,
                App.I != null ? App.I.Share : null,
                text => GUIUtility.systemCopyBuffer = text,
                ShowToast);
        }

        /// <summary>
        /// HandleShare の中身 (振動・音のあと)。テストできるよう依存を引数で受ける。
        /// 返り値: 共有シートを出せたら true。
        /// </summary>
        public static bool RunShare(
            int floor, double elapsedSeconds, bool isVictory, int playerPosition, int enemyPosition,
            EscapeNine.Runtime.Analytics.AnalyticsService analytics,
            EscapeNine.Runtime.Share.IShareService share,
            Action<string> copy,
            Action<string> toast)
        {
            analytics?.LogShareTapped(floor); // Swift: 振動 → logShareTapped → シート

            string text = ShareTextBuilder.Build(floor, elapsedSeconds, isVictory, playerPosition, enemyPosition);

            if (share != null && share.ShareText(text)) return true;

            // 共有シートを出せない環境 (Editor・Mac) だけ、コピー + トースト
            copy(text);
            toast(Loc.T("コピーしました"));
            return false;
        }

        // MARK: - トースト

        private void ShowToast(string message)
        {
            _toastLabel.text = message;
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(ToastRoutine());
        }

        private IEnumerator ToastRoutine()
        {
            _toast.gameObject.SetActive(true);
            yield return new WaitForSeconds(1.5f);
            _toast.gameObject.SetActive(false);
            _toastRoutine = null;
        }

        private void HideToast()
        {
            if (_toastRoutine != null)
            {
                StopCoroutine(_toastRoutine);
                _toastRoutine = null;
            }
            if (_toast != null) _toast.gameObject.SetActive(false);
        }
    }
}
