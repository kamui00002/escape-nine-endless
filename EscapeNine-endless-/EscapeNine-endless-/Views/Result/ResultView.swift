//
//  ResultView.swift
//  EscapeNine-endless-
//
//  Created by 吉留徹 on 2025/11/14.
//
//  Sprint 1 (Game Over 刷新): 「離脱口」から「発射台」へ
//  追加要素: 1) 惜しさメーター 2) 巨大リトライ 3) 挑戦時間 4) 自己ベスト誘発演出 5) シェア
//  ※ 既存の AchievementPopup / InterstitialAd / DefeatReason / NEW RECORD は壊さない
//

import SwiftUI
import UIKit
import StoreKit

struct ResultView: View {
    let floor: Int
    let result: GameStatus
    var defeatReason: DefeatReason? = nil
    let onPlayAgain: () -> Void
    let onHome: () -> Void

    // MARK: - Sprint 1: 追加プロパティ (デフォルト値で後方互換性維持)
    /// ゲーム開始からの経過秒数
    var elapsedSeconds: Double = 0
    /// 敵から何マス離れて死亡したか (Chebyshev 距離: 1=隣接=惜しい)
    var nearMissDistance: Int = 0
    /// プレイヤー最終位置 (1-9) — シェア用 9 マス絵文字に使用
    var playerPosition: Int = 0
    /// 敵最終位置 (1-9) — シェア用 9 マス絵文字に使用
    var enemyPosition: Int = 0
    /// 今回の結果を永続化する**直前**の最高記録 (自己ベスト判定用)。
    /// 永続化後の `PlayerViewModel.highestFloor` を参照すると常に false になるため、
    /// GameView 側で更新前の値を渡す。未指定時は 0 で「常に新記録」と扱う安全側。
    var previousBest: Int = 0
    /// 捕まったターンに別のマスなら助かっていたか（GameViewModel.escapeExistedOnDefeat）
    var escapeExisted: Bool = false
    /// 負けた瞬間の盤面（GameViewModel.defeatSnapshot）。nil なら盤面は出さない。
    var defeatSnapshot: DefeatSnapshot? = nil

    @StateObject private var playerViewModel = PlayerViewModel()
    @StateObject private var adMobService = AdMobService.shared
    @StateObject private var achievementManager = AchievementManager.shared
    @StateObject private var firebaseService = FirebaseService.shared
    @State private var adShown = false
    @Environment(\.requestReview) private var requestReview

    // MARK: - Sprint 1: シェア用 state
    @State private var showShareSheet = false

    /// Sprint 1: `eg_retry_tapped.seconds_until_tap` 計測用。`.onAppear` で記録。
    @State private var appearTime: Date? = nil

    // MARK: - Sprint 1 Issue 02: ワンタップリトライ設定 (@AppStorage で永続化)
    /// SettingsView と同一キー (`oneTapRetryEnabled`) を共有
    @AppStorage("oneTapRetryEnabled") private var oneTapRetryEnabled: Bool = true

    // MARK: - 派生プロパティ

    /// 自己ベストを更新したか (Sprint 1: 「自己ベスト!」演出用)
    /// `previousBest` は GameView 側で `highestFloor` を永続化する直前の値が渡されるため、
    /// この比較は「今回のスコアがそれまでの最高記録を更新したか」を正しく表す。
    private var isPersonalBest: Bool {
        floor > previousBest
    }

    /// 表示用の最高記録 (今回のスコアと既存ベストの大きい方)
    private var bestFloor: Int {
        max(floor, previousBest)
    }

    /// 「あと1マスで生存」を表示すべきか (敗北時 + 隣接死亡時のみ)
    private var shouldShowNearMiss: Bool {
        // 時間切れでは出さない。「別のマスなら助かった」ときだけ出す。
        result == .lose && defeatReason == .caughtByEnemy && escapeExisted
    }

    /// Sprint 1: `eg_retry_tapped.seconds_until_tap` の値を返す。
    /// `appearTime` 未設定 (`.onAppear` 未実行) のフォールバックは 0。
    private func secondsUntilTap() -> Double {
        guard let appearTime else { return 0 }
        return Date().timeIntervalSince(appearTime)
    }

    private var playerSpriteName: String {
        Character.getCharacter(for: playerViewModel.selectedCharacter).spriteName
    }

    /// リザルトに出す「次の目標」。自己ベストに届かなかったときは差を、
    /// それ以外は次の節目の階を出す。最後の節目を越えていれば nil。
    private var nextGoalText: String? {
        if previousBest > floor {
            return String(localized: "自己ベストまであと\(previousBest - floor)階")
        }
        if let milestone = Constants.goalMilestoneFloors.first(where: { $0 > floor }) {
            return String(localized: "次の目標: \(milestone)階層")
        }
        return nil
    }

    var body: some View {
        GeometryReader { geometry in
            content(boardSize: ResponsiveLayout.resultBoardSize(for: geometry))
        }
    }

    private func content(boardSize: CGFloat) -> some View {
        ZStack {
            GameBackground()

            // MARK: - Sprint 1 Issue 02: ワンタップリトライ用透明レイヤー
            // 敗北時 + 設定 ON のときのみ反応。ZStack の最下層に配置することで、
            // 上に重なる「もう一回」「シェア」「ホーム」ボタンのタップが優先される
            // (SwiftUI: overlap 時は最上位の Tappable View が hit)。
            if oneTapRetryEnabled && result == .lose {
                Color.clear
                    .contentShape(Rectangle())
                    .onTapGesture {
                        HapticsHelper.impact(.light)
                        AnalyticsLogger.logRetryTapped(
                            fromFloor: floor,
                            secondsUntilTap: secondsUntilTap()
                        )
                        onPlayAgain()
                    }
                    .accessibilityHidden(true)  // VoiceOver は既存の「もう一回」ボタンを使う
            }

            if result == .win {
                CelebrationEffect()
                    .ignoresSafeArea()
            }

            VStack(spacing: 24) {
                Spacer(minLength: 16)

                resultTitle

                // Sprint 1: 自己ベスト誘発演出 (NEW RECORD と整合: 自己ベスト時は強調、そうでない時はベスト表示)
                personalBestSection

                statsSection(boardSize: boardSize)
                if !firebaseService.isSignedIn {
                    Text("ハイスコアの保存にはネット接続が必要です")
                        .font(.fantasyCaption())
                        .foregroundColor(Color(hex: GameColors.textSecondary))
                }
                Spacer(minLength: 8)

                // Sprint 1: 巨大リトライボタン + 補助ボタン群 (シェア / ホーム)
                buttonSection
            }
            .padding(.horizontal)

            if let achievement = achievementManager.newlyUnlockedAchievement {
                VStack {
                    AchievementPopupView(achievement: achievement)
                        .padding(.top, 60)
                    Spacer()
                }
            }
        }
        .onAppear {
            // Sprint 1: Game Over 表示時刻を記録 (`eg_retry_tapped.seconds_until_tap` の基準)
            if appearTime == nil {
                appearTime = Date()
            }

            // Sprint 1: Game Over 表示時に Haptic フィードバック (PDF #1 のガイドライン)
            HapticsHelper.impact((result == .win) ? .heavy : .medium)

            // 自己ベストのときは、ゲームオーバーの短い曲を止めてファンファーレを鳴らす
            if isPersonalBest, floor >= Constants.personalBestPromptMinFloor {
                AudioManager.shared.stopBGMMusic(fadeDuration: 0.2)
                AudioManager.shared.playSoundEffect(.newRecord)
            }

            if !adShown {
                adShown = true
                // 毎回は出さない（最初の数プレイは無し、以降は数回に1回）
                if adMobService.registerGameEndAndShouldShowInterstitial() {
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                        InterstitialAdPresenter.show { _ in }
                    }
                } else {
                    // 広告と重ならないときだけ、自己ベストの直後にお願いを出す
                    askAfterPersonalBestIfNeeded()
                }
            }
        }
        .sheet(isPresented: $showShareSheet) {
            // Sprint 1: Wordle 風シェアテキスト
            ShareSheet(activityItems: [
                ShareTextBuilder.build(
                    floor: floor,
                    elapsedSeconds: elapsedSeconds,
                    isVictory: result == .win,
                    playerPosition: playerPosition,
                    enemyPosition: enemyPosition
                )
            ])
        }
    }

    // MARK: - 自己ベスト直後のお願い（通知の許可、レビュー）

    /// 起動直後ではなく、うれしい場面で 1 つだけ頼む。
    /// 1 回目の自己ベストで通知の許可、それより後の自己ベストでレビュー。どちらも 1 度きり。
    private func askAfterPersonalBestIfNeeded() {
        guard isPersonalBest, floor >= Constants.personalBestPromptMinFloor else { return }
        let defaults = UserDefaults.standard
        let delay = Constants.personalBestPromptDelaySeconds

        if !defaults.bool(forKey: Constants.didAskNotificationKey) {
            defaults.set(true, forKey: Constants.didAskNotificationKey)
            Task {
                try? await Task.sleep(for: .seconds(delay))
                await NotificationService.shared.requestPermission()
            }
        } else if !defaults.bool(forKey: Constants.didRequestReviewKey),
                  floor >= Constants.reviewPromptMinFloor {
            defaults.set(true, forKey: Constants.didRequestReviewKey)
            Task {
                try? await Task.sleep(for: .seconds(delay))
                requestReview()
            }
        }
    }

    // MARK: - Result Title

    private var defeatReasonText: String {
        guard let reason = defeatReason else { return "" }
        switch reason {
        case .caughtByEnemy: return String(localized: "敵に捕まった")
        case .timeOut: return String(localized: "時間切れ")
        }
    }

    private var defeatReasonIcon: String {
        guard let reason = defeatReason else { return "" }
        switch reason {
        case .caughtByEnemy: return "exclamationmark.triangle.fill"
        case .timeOut: return "clock.badge.xmark"
        }
    }

    private var resultTitle: some View {
        let title = result == .win ? "VICTORY!" : "DEFEAT"
        let gradient: LinearGradient = (result == .win)
            ? LinearGradient(
                colors: [
                    Color(hex: GameColors.success),
                    Color(hex: GameColors.available)
                ],
                startPoint: .leading,
                endPoint: .trailing
            )
            : LinearGradient(
                colors: [
                    Color(hex: GameColors.warning),
                    Color(hex: GameColors.enemy)
                ],
                startPoint: .leading,
                endPoint: .trailing
            )
        let shadowColor = result == .win
            ? Color(hex: GameColors.success)
            : Color(hex: GameColors.warning)

        return HStack(spacing: 0) {
            Spacer(minLength: 0)
            Text(title)
                .font(.fantasyTitle())
                .foregroundStyle(gradient)
                .shadow(color: shadowColor.opacity(0.5), radius: 15)
                .fixedSize(horizontal: true, vertical: false)
            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity)
        .bounceIn(delay: 0.1)
    }

    // MARK: - Sprint 1: 自己ベスト誘発演出

    /// 自己ベスト時は「自己ベスト!」を強調表示、そうでない時は「ベスト: X階」を控えめに表示
    @ViewBuilder
    private var personalBestSection: some View {
        if isPersonalBest {
            Text("自己ベスト!")
                .font(.fantasySubheading())
                .foregroundColor(Color(hex: GameColors.available))
                .padding(.horizontal, 24)
                .padding(.vertical, 10)
                .background(
                    RoundedRectangle(cornerRadius: 14)
                        .fill(Color(hex: GameColors.available).opacity(0.18))
                        .overlay(
                            RoundedRectangle(cornerRadius: 14)
                                .stroke(Color(hex: GameColors.available).opacity(0.6), lineWidth: 2)
                        )
                )
                .shimmer(duration: 2.0)
                .bounceIn(delay: 0.25)
        } else if previousBest > 0 {
            Text("ベスト: \(previousBest)階")
                .font(.fantasyCaption())
                .foregroundColor(Color(hex: GameColors.text).opacity(0.7))
                .slideIn(from: .top, delay: 0.25)
        }
    }

    // MARK: - Stats

    /// 到達階層と、負けた瞬間の盤面を横に並べる。縦に積むと小さい画面で収まらないため。
    private func statsSection(boardSize: CGFloat) -> some View {
        GameCard {
            // GameCard 内部は `VStack(alignment: .leading)` + `frame(maxWidth: .infinity, alignment: .leading)` のため、
            // 子の自然幅でしか展開されず左寄りに見える。ここで明示的に maxWidth を広げて中央寄せ可能にする。
            VStack(spacing: 12) {
                HStack(spacing: 16) {
                    VStack(spacing: 6) {
                        Text("到達階層")
                            .font(.fantasyCaption())
                            .foregroundColor(Color(hex: GameColors.text).opacity(0.7))

                        AnimatedNumber(value: floor, duration: 0.8)
                            .font(.fantasyNumber())
                            .foregroundColor(Color(hex: GameColors.available))
                            .glow(color: Color(hex: GameColors.available), radius: 8, intensity: 0.4)

                        if result == .lose, defeatReason != nil {
                            HStack(spacing: 6) {
                                Image(systemName: defeatReasonIcon)
                                Text(defeatReasonText)
                                    .lineLimit(1)
                                    .minimumScaleFactor(0.7)
                            }
                            .font(.fantasyCaption())
                            .foregroundColor(Color(hex: GameColors.warning))
                        }
                    }
                    .frame(maxWidth: .infinity)

                    if result == .lose, let snapshot = defeatSnapshot {
                        DefeatBoardView(
                            snapshot: snapshot,
                            playerSprite: CharacterFace.imageName(for: playerSpriteName, expression: .normal),
                            playerDefeatedSprite: CharacterFace.imageName(
                                for: playerSpriteName,
                                expression: defeatReason == .caughtByEnemy ? .defeated : .panic
                            ),
                            enemySprite: CharacterFace.imageName(
                                for: Floor.getEnemySprite(for: floor),
                                expression: defeatReason == .caughtByEnemy ? .chomp : .smug
                            ),
                            size: boardSize
                        )
                    }
                }

                // 「別のマスなら助かった」とき。助かったマスは盤面の緑のチェックで示す。
                if shouldShowNearMiss {
                    HStack(spacing: 6) {
                        Image(systemName: "flame.fill")
                        Text("あと1マスで生存だった!")
                            .lineLimit(1)
                            .minimumScaleFactor(0.7)
                    }
                    .font(.fantasyBody())
                    .foregroundColor(Color(hex: GameColors.warning))
                }

                // Sprint 1: 挑戦時間表示 (elapsedSeconds が有意な値のときのみ)
                if elapsedSeconds > 0 {
                    HStack(spacing: 8) {
                        Image(systemName: "stopwatch")
                        Text("今回の挑戦時間: \(Int(elapsedSeconds.rounded()))秒")
                    }
                    .font(.fantasyCaption())
                    .foregroundColor(Color(hex: GameColors.textSecondary))
                }

                if let goal = nextGoalText {
                    HStack(spacing: 8) {
                        Image(systemName: "flag.fill")
                        Text(goal)
                            .lineLimit(1)
                            .minimumScaleFactor(0.7)
                    }
                    .font(.fantasyBody())
                    .foregroundColor(Color(hex: GameColors.available))
                }
            }
            .frame(maxWidth: .infinity)
        }
        .padding(.horizontal, 24)
        .slideIn(from: .bottom, delay: 0.4)
    }

    // MARK: - Buttons

    /// Sprint 1: 巨大リトライボタンを中心に配置。視線・指の自然動線を意識。
    /// 「もう一回」を画面下半分の主役に、シェア / ホームは補助ボタンとして小さく。
    private var buttonSection: some View {
        VStack(spacing: 14) {
            // Sprint 1: リトライボタン (主役だが画面の主導権は奪わない height)
            Button(action: {
                HapticsHelper.impact(.heavy)
                AnalyticsLogger.logRetryTapped(
                    fromFloor: floor,
                    secondsUntilTap: secondsUntilTap()
                )
                onPlayAgain()
            }) {
                HStack(spacing: 10) {
                    Image(systemName: "arrow.clockwise.circle.fill")
                        .font(.system(size: 30, weight: .bold))
                    Text("もう一回")
                        .font(.fantasySubheading())
                }
                .foregroundColor(.white)
                .frame(maxWidth: .infinity)
                .frame(height: 96)
                .background(
                    LinearGradient(
                        colors: [
                            Color(hex: GameColors.available),
                            Color(hex: GameColors.success)
                        ],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    )
                )
                .clipShape(RoundedRectangle(cornerRadius: 24))
                .overlay(
                    RoundedRectangle(cornerRadius: 24)
                        .stroke(Color.white.opacity(0.25), lineWidth: 2)
                )
            }
            .buttonStyle(.plain)
            .glow(color: Color(hex: GameColors.available), radius: 18, intensity: 0.7)
            .padding(.horizontal, 8)

            // Sprint 1: 補助ボタン (シェア + ホーム) を横並びで小さく
            HStack(spacing: 12) {
                Button(action: {
                    HapticsHelper.impact(.light)
                    AnalyticsLogger.logShareTapped(floor: floor)
                    showShareSheet = true
                }) {
                    HStack(spacing: 6) {
                        Image(systemName: "square.and.arrow.up")
                        Text("シェア")
                    }
                    .font(.fantasyBody())
                    .foregroundColor(Color(hex: GameColors.text))
                    .frame(maxWidth: .infinity)
                    .frame(height: 48)
                    .background(
                        RoundedRectangle(cornerRadius: 12)
                            .fill(Color(hex: GameColors.text).opacity(0.08))
                            .overlay(
                                RoundedRectangle(cornerRadius: 12)
                                    .stroke(Color(hex: GameColors.text).opacity(0.25), lineWidth: 1)
                            )
                    )
                }
                .buttonStyle(.plain)

                Button(action: {
                    HapticsHelper.impact(.light)
                    AnalyticsLogger.logHomeTapped(fromFloor: floor)
                    onHome()
                }) {
                    HStack(spacing: 6) {
                        Image(systemName: "house.fill")
                        Text("ホーム")
                    }
                    .font(.fantasyBody())
                    .foregroundColor(Color(hex: GameColors.text))
                    .frame(maxWidth: .infinity)
                    .frame(height: 48)
                    .background(
                        RoundedRectangle(cornerRadius: 12)
                            .fill(Color(hex: GameColors.text).opacity(0.08))
                            .overlay(
                                RoundedRectangle(cornerRadius: 12)
                                    .stroke(Color(hex: GameColors.text).opacity(0.25), lineWidth: 1)
                            )
                    )
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 8)
        }
        .padding(.bottom, 16)
        .slideIn(from: .bottom, delay: 0.6)
    }
}
