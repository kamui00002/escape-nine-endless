//
//  GameViewModel.swift
//  EscapeNine-endless-
//
//  Created by 吉留徹 on 2025/11/14.
//

import SwiftUI
import UIKit
import Combine
import os

private let logger = Logger(subsystem: Bundle.main.bundleIdentifier ?? "com.escapenine.app", category: "GameViewModel")
@MainActor
class GameViewModel: ObservableObject {
    // MARK: - Published Properties
    @Published var currentFloor: Int = 1 { didSet { refreshEnemyPlan() } }
    @Published var turnCount: Int = 0
    @Published var playerPosition: Int = 1 { didSet { refreshEnemyPlan() } }
    @Published var enemyPosition: Int = 9 { didSet { refreshEnemyPlan() } }
    @Published var gameStatus: GameStatus = .idle
    @Published var skillUsageCount: Int = 0
    @Published var pendingPlayerMove: Int? = nil // 次のターンで移動する位置
    @Published var hasMovedThisTurn: Bool = false // このターンで移動先を選択したか
    @Published var specialRule: SpecialRule = .none // 現在の特殊ルール
    @Published var disappearedCells: Set<Int> = [] { didSet { refreshEnemyPlan() } } // 消失したマス
    @Published var showFloorClear: Bool = false // 階層クリア表示
    @Published var isInvisible: Bool = false // 透明化状態
    @Published var enemyStoppedTurns: Int = 0 { didSet { refreshEnemyPlan() } } // 敵が停止している残りターン数
    /// 鬼が次のターンに動くマス（予告）。盤面の状態が変わるたびに決め直し、ターンの締めでそのとおりに動く。
    @Published private(set) var plannedEnemyMove: Int?
    @Published var isSkillActive: Bool = false // スキルがアクティブか（ダッシュ、斜め移動用）
    @Published var showSkillReset: Bool = false // スキルリセット通知

    // MARK: - Countdown Properties
    @Published var turnCountdown: Int = Constants.turnCountdownBeats // ターンカウントダウン(3→2→1)
    @Published var gameStartCountdown: Int = 0 // ゲーム開始カウントダウン(3→2→1→0)
    @Published var isGameStartCountdownActive: Bool = false // ゲーム開始カウントダウン中か

    // MARK: - Defeat Reason
    @Published var defeatReason: DefeatReason? = nil

    // MARK: - Game Over Overlay
    @Published var showGameOverOverlay: Bool = false

    // MARK: - Shield (Knight skill)
    @Published var shieldActive: Bool = false

    // MARK: - Boss Floor
    @Published var showBossWarning: Bool = false

    // MARK: - Combo System
    @Published var comboCount: Int = 0
    @Published var lastTimingGrade: TimingGrade? = nil

    // MARK: - Sprint 1 (Game Over 刷新): Near-miss meter
    /// 敵から何マス離れて死んだか (Chebyshev 距離: 隣接=1)
    /// `result == .lose && nearMissDistance == 1` の時のみ「あと1マスで生存」を表示
    @Published var nearMissDistance: Int = 0

    // MARK: - Sprint 1 (Game Over 刷新): Elapsed time
    /// 1ゲーム (startGame〜endGame) の経過秒数。ResultView で「今回の挑戦時間: 23秒」表示に使用
    @Published var elapsedSeconds: Double = 0
    private var gameStartTime: Date? = nil
    /// 階層の最初の1手を待っている間は true。この間は時間切れにならない。
    @Published private(set) var isWaitingForFirstMove: Bool = false
    /// 「GO!」表示用。入力は止めない（表示だけ）。
    @Published private(set) var showGoSignal: Bool = false
    /// 捕まったターンに、別のマスを選べば助かっていたか（リザルトの「あと1マス」用）
    @Published private(set) var escapeExistedOnDefeat: Bool = false
    /// 負けた瞬間の盤面（リザルトの小さな盤面用）。負けていなければ nil。
    @Published private(set) var defeatSnapshot: DefeatSnapshot? = nil
    /// 直前のランがデイリーチャレンジだったか（通常の記録に混ぜないため）
    @Published private(set) var lastRunWasDaily: Bool = false
    /// 鬼が、直前までプレイヤーが居たマスに飛び込んで空振りした直後は true（転ぶ顔の表示用）
    @Published private(set) var showEnemyWhiff: Bool = false
    /// このランで1回でもスキルを使ったか（10階ごとの回復で消えない）
    private var skillUsedThisRun: Bool = false
    /// このランで最初の1手を計測済みか
    private var hasLoggedFirstMove: Bool = false

    /// 現在の階層開始時刻。`eg_floor_cleared.clear_seconds` を per-floor で算出するために使用。
    /// `gameStartTime` は 1 ラン通算のため、別管理する。
    private var floorStartTime: Date? = nil

    // MARK: - Daily Challenge
    var dailyChallengeMode: Bool = false
    var dailyChallengeConditions: [ChallengeCondition] = []

    // MARK: - Game Settings
    private var selectedAILevel: AILevel = .easy { didSet { refreshEnemyPlan() } } // プレイヤーが選択したAI難易度（全階層で固定、初心者向けにEasyをデフォルト）

    // MARK: - Dependencies
    private let audioManager = AudioManager.shared
    private let gameEngine = GameEngine.shared
    private let aiEngine = AIEngine.shared
    private let stageManager = StageManager.shared

    // MARK: - Constants
    /// 現在の階層で必要なターン数。
    /// Floor 0 (プロローグ) は TutorialConstants.prologueClearTurns (短縮) を返し、
    /// 通常階層は Constants.getMaxTurns(for:) の動的計算を使う。
    var maxTurns: Int {
        if currentFloor == TutorialConstants.prologueFloor {
            return TutorialConstants.prologueClearTurns
        }
        return Constants.getMaxTurns(for: currentFloor)
    }
    private let maxSkillUsage = Constants.maxSkillUsage

    // MARK: - Character & Skill
    private weak var playerViewModelInstance: PlayerViewModel?

    var currentCharacter: Character {
        guard let vm = playerViewModelInstance else {
            logger.warning("Warning: PlayerViewModel is not set yet. Using default hero character.")
            return Character.getCharacter(for: .hero) // デフォルト値
        }
        return Character.getCharacter(for: vm.selectedCharacter)
    }

    var currentSkill: Skill {
        currentCharacter.skill
    }

    var remainingSkillUses: Int {
        currentSkill.maxUsage - skillUsageCount
    }

    /// コンボによるスコア倍率
    var scoreMultiplier: Double {
        if comboCount >= Constants.comboMultiplierThreshold2 {
            return 2.0
        } else if comboCount >= Constants.comboMultiplierThreshold1 {
            return 1.5
        }
        return 1.0
    }

    /// 現在のフロアがボスフロアか
    var isBossFloor: Bool {
        Floor.isBossFloor(currentFloor)
    }

    func setPlayerViewModel(_ viewModel: PlayerViewModel) {
        playerViewModelInstance = viewModel
    }

    // MARK: - Game Start Countdown Timer
    private var gameStartCountdownTimer: Timer?

    // MARK: - Combine
    private var cancellables = Set<AnyCancellable>()

    // MARK: - Computed Properties
    var currentBeat: Int {
        audioManager.currentBeat
    }

    var isPlaying: Bool {
        audioManager.isPlaying
    }

    // MARK: - Initialization
    init() {
        setupObservers()
        setupTurnDeadlineCallback()
    }

    deinit {
        gameStartCountdownTimer?.invalidate()
        gameStartCountdownTimer = nil
    }

    // MARK: - Setup
    private func setupObservers() {
        // ターンカウントダウンをUIに反映
        audioManager.turnCountdownPublisher
            .receive(on: DispatchQueue.main)
            .sink { [weak self] remaining in
                self?.turnCountdown = remaining
            }
            .store(in: &cancellables)
    }

    private func setupTurnDeadlineCallback() {
        audioManager.onTurnDeadline = { [weak self] in
            Task { @MainActor in
                self?.onTurnDeadline()
            }
        }
    }

    // MARK: - Turn Deadline Handler
    private func onTurnDeadline() {
        guard gameStatus == .playing else { return }
        guard !isGameStartCountdownActive else { return }

        // 階層の最初の1手は、タップされるまで待つ（拍は鳴り続けるが時間切れにしない）
        if pendingPlayerMove == nil && isWaitingForFirstMove {
            return
        }

        // 序盤（noTimeoutFloorLimit 階まで）は、時間切れ = その場で足踏み。
        // 鬼だけが動くので、何もしなければいずれ捕まる。ターンは進めない。
        let isGraceIdle = pendingPlayerMove == nil && currentFloor <= Constants.noTimeoutFloorLimit

        // 移動先が選択されていない → 時間切れゲームオーバー
        guard let nextPosition = pendingPlayerMove ?? (isGraceIdle ? playerPosition : nil) else {
            defeatSnapshot = DefeatSnapshot(
                playerFrom: playerPosition,
                playerTo: playerPosition,
                enemyFrom: enemyPosition,
                enemyTo: enemyPosition,
                disappeared: disappearedCells,
                safeCells: []
            )
            defeatReason = .timeOut
            showGameOverOverlay = true
            audioManager.pauseBGM()
            // 1.5秒後にゲーム終了
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in
                self?.showGameOverOverlay = false
                self?.endGame(result: .lose)
            }
            return
        }

        // 移動可能かチェック（スキルを考慮）。足踏みは検査不要。
        let (isValid, shouldConsume) = isGraceIdle
            ? (isValid: true, shouldConsumeSkill: false)
            : validateMove(from: playerPosition, to: nextPosition)

        guard isValid else {
            defeatReason = .caughtByEnemy
            showGameOverOverlay = true
            audioManager.pauseBGM()
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in
                self?.showGameOverOverlay = false
                self?.endGame(result: .lose)
            }
            return
        }

        // スキル使用回数を消費（ダッシュ、斜め移動の場合）
        if shouldConsume && remainingSkillUses > 0 {
            skillUsageCount += 1
            skillUsedThisRun = true
        }
        if !isGraceIdle {
            isSkillActive = false
        }

        // 消失したマスに入っていないかチェック
        if disappearedCells.contains(nextPosition) {
            defeatReason = .caughtByEnemy
            showGameOverOverlay = true
            audioManager.pauseBGM()
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in
                self?.showGameOverOverlay = false
                self?.endGame(result: .lose)
            }
            return
        }

        // 【重要】同時移動の実装
        // 鬼の次の位置を「プレイヤー移動前」に計算
        let previousPlayerPosition = playerPosition
        let previousEnemyPosition = enemyPosition
        var nextEnemyPosition = enemyPosition

        if enemyStoppedTurns > 0 {
            // 拘束中は敵を移動させず、残りターン数を減らす
            enemyStoppedTurns -= 1
        } else {
            // 階層に応じたAI難易度を使用
            // 予告したとおりに動く（ここで新しく乱数を引かない）
            refreshEnemyPlan()
            nextEnemyPosition = plannedEnemyMove ?? enemyPosition
        }

        // 両方の位置を同時に更新
        playerPosition = nextPosition
        enemyPosition = nextEnemyPosition
        pendingPlayerMove = nil
        hasMovedThisTurn = false

        // 移動効果音（足踏みのときは鳴らさない）
        if !isGraceIdle {
            audioManager.playSoundEffect(.move)
        }

        // すれ違い判定（プレイヤーと鬼が位置を入れ替えた場合）
        let isCrossing = (previousPlayerPosition == nextEnemyPosition && previousEnemyPosition == nextPosition)

        // 衝突チェック（透明化スキルを考慮）
        let isCollision = (playerPosition == enemyPosition) || isCrossing

        if isCollision {
            if currentSkill.type == .invisible && remainingSkillUses > 0 {
                // 透明化スキル: 常時有効、衝突時に自動消費
                skillUsageCount += 1
                skillUsedThisRun = true
                // 視覚効果用にフラグを一時的にON
                isInvisible = true
                DispatchQueue.main.asyncAfter(deadline: .now() + Constants.invisibilityDuration) { [weak self] in
                    self?.isInvisible = false
                }
            } else if currentSkill.type == .shield && shieldActive {
                // 盾ガード: シールドが有効な間の衝突を1回無効化
                shieldActive = false
                skillUsageCount += 1
                skillUsedThisRun = true
                comboCount = 0 // 衝突でコンボリセット
            } else {
                // 別のマスを選んでいれば助かったか（リザルトの「あと1マスで生存」表示用）
                var candidates = gameEngine.getAvailableMoves(from: previousPlayerPosition)
                    .filter { !disappearedCells.contains($0) }
                // その場に留まれるのは、足踏みが許される序盤の階だけ
                if currentFloor <= Constants.noTimeoutFloorLimit {
                    candidates.append(previousPlayerPosition)
                }
                let safeCells = Set(candidates.filter { candidate in
                    let sameCell = candidate == nextEnemyPosition
                    let swapped = candidate == previousEnemyPosition && nextEnemyPosition == previousPlayerPosition
                    return !sameCell && !swapped && candidate != nextPosition
                })
                escapeExistedOnDefeat = !safeCells.isEmpty
                defeatSnapshot = DefeatSnapshot(
                    playerFrom: previousPlayerPosition,
                    playerTo: nextPosition,
                    enemyFrom: previousEnemyPosition,
                    enemyTo: nextEnemyPosition,
                    disappeared: disappearedCells,
                    safeCells: safeCells
                )
                defeatReason = .caughtByEnemy
                showGameOverOverlay = true
                audioManager.pauseBGM()
                audioManager.playSoundEffect(.eaten)
                DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in
                    self?.showGameOverOverlay = false
                    self?.endGame(result: .lose)
                }
                return
            }
        }

        // 鬼が、さっきまで自分が居たマスに飛び込んだ = ギリギリでかわした
        if nextEnemyPosition != previousEnemyPosition && nextEnemyPosition == previousPlayerPosition {
            showEnemyWhiff = true
            audioManager.playSoundEffect(.nearMiss)
            DispatchQueue.main.asyncAfter(deadline: .now() + Constants.enemyWhiffDisplaySeconds) { [weak self] in
                self?.showEnemyWhiff = false
            }
        }

        // 足踏みのターンは数えない（逃げた回数だけがクリアに近づく）
        if isGraceIdle {
            return
        }

        // ターン進行
        turnCount += 1

        // maxTurns（階層で変わる。Constants.getMaxTurns）で階層クリア
        if turnCount >= maxTurns {
            // 階層クリア表示
            showFloorClear = true
            audioManager.pauseBGM()

            // フロアクリア効果音
            audioManager.playSoundEffect(.floorClear)

            // Sprint 1: Analytics — 階層クリアイベント送信
            // clear_seconds は当該階層の所要時間 (per-floor)。floorStartTime は
            // startGame() / nextFloor() で更新されるため、ここでは現在の階層に対する
            // 純粋な経過時間が得られる。
            let clearSec: Double = {
                if let start = floorStartTime {
                    return Date().timeIntervalSince(start)
                }
                return 0
            }()
            AnalyticsLogger.logFloorCleared(
                floor: currentFloor,
                clearSeconds: clearSec
            )

            // 少し待って自動で次の階へ（ボタンを押せばすぐ進める）
            let clearedFloor = currentFloor
            DispatchQueue.main.asyncAfter(deadline: .now() + Constants.floorClearAutoAdvanceSeconds) { [weak self] in
                guard let self = self else { return }
                guard self.showFloorClear, self.currentFloor == clearedFloor, self.gameStatus == .playing else { return }
                self.nextFloor()
            }
        }
    }

    // MARK: - 鬼の予告

    /// 予告を決めたときの盤面。これが変わらない限り予告は決め直さない（乱数を引き直さない）。
    private struct EnemyPlanKey: Equatable {
        let enemy: Int
        let player: Int
        let blocked: Set<Int>
        let stopped: Bool
        let level: AILevel
    }
    private var enemyPlanKey: EnemyPlanKey?

    /// 鬼の次の一手を、盤面が変わったときだけ決め直す。
    private func refreshEnemyPlan() {
        let level = Floor.getEffectiveAILevel(for: currentFloor, playerSelection: selectedAILevel)
        let key = EnemyPlanKey(
            enemy: enemyPosition,
            player: playerPosition,
            blocked: disappearedCells,
            stopped: enemyStoppedTurns > 0,
            level: level
        )
        guard key != enemyPlanKey else { return }
        enemyPlanKey = key
        if key.stopped {
            plannedEnemyMove = enemyPosition
        } else {
            plannedEnemyMove = aiEngine.calculateNextMove(
                from: enemyPosition,
                target: playerPosition,
                level: level,
                blocked: disappearedCells
            )
        }
    }

    /// 鬼の目線（次に動く向き）。動かないときや霧で鬼が見えないときは nil。
    var enemyGaze: GazeDirection? {
        guard Constants.enemyTelegraphEnabled,
              gameStatus == .playing,
              !showGameOverOverlay,
              isCellVisible(enemyPosition),
              let target = plannedEnemyMove else { return nil }
        return GazeDirection(from: enemyPosition, to: target)
    }

    // MARK: - 顔アイコンの表情

    /// 鬼が上下左右の隣のマスに居るか（次のターンで捕まりうる）
    private var isEnemyAdjacent: Bool {
        gameEngine.getAvailableMoves(from: playerPosition).contains(enemyPosition)
    }

    private var isCaughtOverlay: Bool {
        showGameOverOverlay && defeatReason == .caughtByEnemy
    }

    /// 盤面のプレイヤーの表情
    var playerExpression: FaceExpression {
        if isCaughtOverlay { return .defeated }
        if showFloorClear || lastTimingGrade == .just || showEnemyWhiff { return .cheer }
        if isEnemyAdjacent { return .panic }
        return .normal
    }

    /// 盤面の鬼の表情
    var enemyExpression: FaceExpression {
        if isCaughtOverlay { return .chomp }
        if showEnemyWhiff { return .fall }
        if isEnemyAdjacent && enemyStoppedTurns == 0 { return .glare }
        return .normal
    }

    // MARK: - Skill Validation Helpers
    /// スキルを考慮した移動の有効性をチェック
    /// - Returns: (isValid: 移動が有効か, shouldConsumeSkill: スキルを消費すべきか)
    private func validateMove(from: Int, to: Int) -> (isValid: Bool, shouldConsumeSkill: Bool) {
        var isValid = false
        var shouldConsumeSkill = false

        if isSkillActive {
            // スキルがアクティブな場合
            switch currentSkill.type {
            case .dash:
                isValid = gameEngine.isValidDashMove(from: from, to: to)
                shouldConsumeSkill = isValid
            case .diagonal:
                let isDiagonal = gameEngine.isValidDiagonalMove(from: from, to: to)
                let isNormal = gameEngine.isValidMove(from: from, to: to)
                isValid = isDiagonal || isNormal
                shouldConsumeSkill = isDiagonal
            default:
                isValid = gameEngine.isValidMove(from: from, to: to)
            }
        } else if currentSkill.type == .diagonal && remainingSkillUses > 0 {
            // 盗賊の斜め移動は常時有効（スキル残数がある場合）
            let isDiagonal = gameEngine.isValidDiagonalMove(from: from, to: to)
            let isNormal = gameEngine.isValidMove(from: from, to: to)
            isValid = isDiagonal || isNormal
            shouldConsumeSkill = isDiagonal
        } else if currentSkill.type == .diagonal {
            // スキル切れの場合は通常移動のみ
            isValid = gameEngine.isValidMove(from: from, to: to)
        } else {
            isValid = gameEngine.isValidMove(from: from, to: to)
        }

        return (isValid, shouldConsumeSkill)
    }

    // MARK: - Sprint 1: 距離計算ヘルパー
    /// 3x3 グリッド上の Chebyshev 距離 (king-move 距離)
    /// 隣接 (上下左右斜め) = 1、対角 = 最大 2
    private func chebyshevDistance(from a: Int, to b: Int) -> Int {
        let rowA = Constants.rowFromPosition(a)
        let colA = Constants.columnFromPosition(a)
        let rowB = Constants.rowFromPosition(b)
        let colB = Constants.columnFromPosition(b)
        return max(abs(rowA - rowB), abs(colA - colB))
    }

    // MARK: - Game Start Countdown (独立タイマー、1秒間隔固定)
    private func startGameStartCountdown(
        beats: Int = Constants.gameStartCountdownBeats,
        completion: @escaping () -> Void
    ) {
        // 階層の最初の1手は待つ
        isWaitingForFirstMove = true

        #if DEBUG
        // デバッグ: カウントダウンスキップ
        if playerViewModelInstance?.debugSkipStartCountdown == true {
            isGameStartCountdownActive = false
            gameStartCountdown = 0
            completion()
            return
        }
        #endif

        isGameStartCountdownActive = true
        gameStartCountdown = beats

        gameStartCountdownTimer?.invalidate()
        gameStartCountdownTimer = Timer.scheduledTimer(withTimeInterval: 1.0, repeats: true) { [weak self] timer in
            guard let self = self else {
                timer.invalidate()
                return
            }
            DispatchQueue.main.async {
                self.gameStartCountdown -= 1
                // Haptic feedback (Sprint 3 #12)
                HapticsHelper.impact(.heavy)

                if self.gameStartCountdown <= 0 {
                    timer.invalidate()
                    self.gameStartCountdownTimer = nil
                    // カウント終了と同時に入力を受け付ける。GO! は表示だけ0.5秒残す。
                    self.isGameStartCountdownActive = false
                    self.showGoSignal = true
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self] in
                        self?.showGoSignal = false
                    }
                    completion()
                }
            }
        }
    }

    // MARK: - Game Control
    func startGame(aiLevel: AILevel) {
        // デバッグ用の開始階層を使用（設定されている場合）
        #if DEBUG
        let startFloor = playerViewModelInstance?.debugStartFloor ?? 1
        #else
        let startFloor = 1
        #endif
        currentFloor = max(1, min(startFloor, Constants.maxFloors))

        // AI難易度を保存（全階層で固定）
        // デバッグ用のAI難易度を使用（設定されている場合）
        #if DEBUG
        selectedAILevel = playerViewModelInstance?.debugAILevel ?? aiLevel
        #else
        selectedAILevel = aiLevel
        #endif

        turnCount = 0
        gameStatus = .playing
        skillUsageCount = 0
        hasMovedThisTurn = false
        isInvisible = false
        enemyStoppedTurns = 0
        isSkillActive = false
        defeatReason = nil
        showGameOverOverlay = false
        showEnemyWhiff = false
        shieldActive = false
        comboCount = 0
        lastTimingGrade = nil
        showBossWarning = false

        // Sprint 1: 挑戦時間と惜しさメーターを初期化
        gameStartTime = Date()
        floorStartTime = gameStartTime
        elapsedSeconds = 0
        nearMissDistance = 0
        escapeExistedOnDefeat = false
        defeatSnapshot = nil
        skillUsedThisRun = false
        hasLoggedFirstMove = false
        lastRunWasDaily = false

        // ターンカウントダウンを初期化
        turnCountdown = Constants.turnCountdownBeats

        // ランダム配置（同じ位置にならないように）
        let playerPos = Int.random(in: 1...9)
        var enemyPos = Int.random(in: 1...9)
        while playerPos == enemyPos {
            enemyPos = Int.random(in: 1...9)
        }
        playerPosition = playerPos
        enemyPosition = enemyPos

        // 初回ターンも移動必須（pendingPlayerMoveはnil）
        pendingPlayerMove = nil

        // デイリーチャレンジ：pending challenge があれば適用
        if let pending = DailyChallengeService.shared.pendingChallenge {
            DailyChallengeService.shared.pendingChallenge = nil
            setupDailyChallenge(pending)
            applyDailyChallengeConditions()
        } else if dailyChallengeMode {
            applyDailyChallengeConditions()
        }

        // ゲームスタート効果音
        audioManager.playSoundEffect(.gameStart)

        // 曲は開始カウントダウンのあと、カウント音の1拍目と同時に頭から鳴らす。
        // それまでは前の曲（メニューやリザルト）を止めておく。
        audioManager.stopBGMMusic()

        // BPM設定
        var bpm = stageManager.getBPM(for: currentFloor)
        #if DEBUG
        if let overrideBPM = playerViewModelInstance?.debugBPMOverride, overrideBPM > 0 {
            bpm = overrideBPM
        }
        // デバッグ用ターンカウントダウンビート数を適用
        let debugBeats = playerViewModelInstance?.debugTurnCountdownBeats ?? Constants.turnCountdownBeats
        audioManager.setTurnCountdownBeats(debugBeats)
        turnCountdown = debugBeats
        #endif

        // 特殊ルール設定
        specialRule = stageManager.getSpecialRule(for: currentFloor)
        updateDisappearedCells()
        ensurePlayableLayout()

        // ボスフロア警告
        if Floor.isBossFloor(currentFloor) {
            showBossWarning = true
            audioManager.playSoundEffect(.boss)
            DispatchQueue.main.asyncAfter(deadline: .now() + 2.0) { [weak self] in
                self?.showBossWarning = false
            }
        }

        // ゲーム開始カウントダウン → 完了後にBeatEngine開始
        let musicFloor = currentFloor
        startGameStartCountdown { [weak self] in
            guard let self = self else { return }
            self.audioManager.resetTurnCountdown()
            self.audioManager.startBGM(bpm: bpm)
            // 曲の頭と拍の頭を揃え、曲の速度を階の BPM に合わせる
            self.audioManager.startGameMusicFromTop(.forFloor(musicFloor), bpm: bpm)
        }

        // Sprint 1: Analytics — ゲーム開始イベント送信
        // (AnalyticsLogger は同 module 内のため import 不要)
        AnalyticsLogger.logGameStarted(
            floor: currentFloor,
            isDailyChallenge: dailyChallengeMode,
            characterId: currentCharacter.id
        )
    }

    /// Sprint 3 v1.1 動的オンボーディング Step 4 / プロローグ用エントリポイント。
    ///
    /// 通常 `startGame(aiLevel:)` との違い:
    /// - `currentFloor = TutorialConstants.prologueFloor` (0)
    /// - 配置はシード固定 (P=5 中央, E=1 左上)。距離 (Chebyshev) = 2 を確保
    /// - `maxTurns` は `TutorialConstants.prologueClearTurns` (3) で短縮 (`maxTurns` プロパティ側で分岐)
    /// - BPM 60 (`Floor.calculateBPM(for: 0)` 経由)
    /// - 特殊ルールなし、デイリーチャレンジ無効
    /// - AI 難易度は Easy 固定
    /// - BGM 切り替えは行わない (呼び出し側のチュートリアル View が制御する想定)
    ///
    /// 設計典拠: `docs/onboarding-v1.1-design.md` §4 (Floor 0 プロローグ化)
    func startPrologueFloor() {
        currentFloor = TutorialConstants.prologueFloor
        selectedAILevel = .easy

        // 状態初期化 (startGame と同等)
        turnCount = 0
        gameStatus = .playing
        skillUsageCount = 0
        hasMovedThisTurn = false
        isInvisible = false
        enemyStoppedTurns = 0
        isSkillActive = false
        defeatReason = nil
        showGameOverOverlay = false
        showEnemyWhiff = false
        shieldActive = false
        comboCount = 0
        lastTimingGrade = nil
        showBossWarning = false

        gameStartTime = Date()
        floorStartTime = gameStartTime
        elapsedSeconds = 0
        nearMissDistance = 0

        turnCountdown = Constants.turnCountdownBeats

        // シード固定配置 (P=5 中央 / E=1 左上、Chebyshev 距離 2)
        playerPosition = 5
        enemyPosition = 1
        pendingPlayerMove = nil

        // 特殊ルール: なし
        specialRule = .none
        disappearedCells = []

        // デイリーチャレンジ: プロローグでは無効
        dailyChallengeMode = false
        dailyChallengeConditions = []

        // BPM 60 (Floor.calculateBPM(for: 0) = TutorialConstants.prologueBPM)
        let bpm = stageManager.getBPM(for: TutorialConstants.prologueFloor)

        // ゲーム開始カウントダウン → 完了後に BeatEngine 開始
        // BGM は呼び出し側 (OnboardingTutorialView 等) で制御する想定のため、
        // ここでは startBGM (BeatEngine のみ) を呼ぶ。playBGMMusic は呼ばない。
        startGameStartCountdown { [weak self] in
            guard let self = self else { return }
            self.audioManager.resetTurnCountdown()
            self.audioManager.startBGM(bpm: bpm)
        }
    }

    // 移動先を指定（次のターンで移動）
    func selectMove(to position: Int) {
        guard gameStatus == .playing else { return }
        guard !isGameStartCountdownActive else { return }

        // 移動可能な位置を取得（スキルを考慮）
        let availableMoves = getAvailableMoves()

        // 移動可能かチェック
        guard availableMoves.contains(position) else {
            return
        }

        // 消失したマスに入っていないかチェック
        guard !disappearedCells.contains(position) else {
            return
        }

        // 次のターンで移動する位置を設定
        let isFirstSelectionThisTurn = !hasMovedThisTurn
        pendingPlayerMove = position
        hasMovedThisTurn = true
        isWaitingForFirstMove = false

        if !hasLoggedFirstMove {
            hasLoggedFirstMove = true
            let seconds = gameStartTime.map { Date().timeIntervalSince($0) } ?? 0
            AnalyticsLogger.logFirstMove(floor: currentFloor, secondsSinceStart: seconds)
        }

        // 選び直しではコンボを数えない（連打で増えるのを防ぐ）
        guard isFirstSelectionThisTurn else { return }

        // コンボシステム：タイミング判定
        let grade = audioManager.checkMoveTimingGrade()
        lastTimingGrade = grade
        if grade == .just {
            audioManager.playSoundEffect(.just)
        }
        if grade == .just || grade == .good {
            comboCount += 1
        } else {
            comboCount = 0
        }
        // タイミング表示を一定時間後にリセット
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(0.8))
            self?.lastTimingGrade = nil
        }
    }

    // 移動可能な位置を取得（現在位置を除外 = 必須移動）
    func getAvailableMoves() -> [Int] {
        var moves: [Int] = []

        // 基本移動（現在位置は含めない = 必須移動）
        moves.append(contentsOf: gameEngine.getAvailableMoves(from: playerPosition))

        // スキルによる追加移動
        if isSkillActive {
            switch currentSkill.type {
            case .dash:
                // ダッシュ: 2マス移動
                let dashMoves = getDashMoves(from: playerPosition)
                moves.append(contentsOf: dashMoves)
            case .diagonal:
                // 斜め移動
                let diagonalMoves = getDiagonalMoves(from: playerPosition)
                moves.append(contentsOf: diagonalMoves)
            default:
                break
            }
        } else if currentSkill.type == .diagonal && remainingSkillUses > 0 {
            // 盗賊の斜め移動は常時有効
            let diagonalMoves = getDiagonalMoves(from: playerPosition)
            moves.append(contentsOf: diagonalMoves)
        }

        // 消失したマスを除外、現在位置を除外
        return Array(Set(moves)).filter { !disappearedCells.contains($0) && $0 != playerPosition }
    }

    private func getDashMoves(from position: Int) -> [Int] {
        var moves: [Int] = []
        let row = Constants.rowFromPosition(position)
        let col = Constants.columnFromPosition(position)

        // 上2マス
        if row >= 2 {
            moves.append(Constants.positionFromRowColumn(row: row - 2, column: col))
        }
        // 下2マス
        if row <= Constants.gridRows - 3 {
            moves.append(Constants.positionFromRowColumn(row: row + 2, column: col))
        }
        // 左2マス
        if col >= 2 {
            moves.append(Constants.positionFromRowColumn(row: row, column: col - 2))
        }
        // 右2マス
        if col <= Constants.gridColumns - 3 {
            moves.append(Constants.positionFromRowColumn(row: row, column: col + 2))
        }

        return moves
    }

    private func getDiagonalMoves(from position: Int) -> [Int] {
        var moves: [Int] = []
        let row = Constants.rowFromPosition(position)
        let col = Constants.columnFromPosition(position)

        // 左上
        if row > 0 && col > 0 {
            moves.append(Constants.positionFromRowColumn(row: row - 1, column: col - 1))
        }
        // 右上
        if row > 0 && col < Constants.gridColumns - 1 {
            moves.append(Constants.positionFromRowColumn(row: row - 1, column: col + 1))
        }
        // 左下
        if row < Constants.gridRows - 1 && col > 0 {
            moves.append(Constants.positionFromRowColumn(row: row + 1, column: col - 1))
        }
        // 右下
        if row < Constants.gridRows - 1 && col < Constants.gridColumns - 1 {
            moves.append(Constants.positionFromRowColumn(row: row + 1, column: col + 1))
        }

        return moves
    }

    // MARK: - Skill Actions
    func activateSkill() {
        guard gameStatus == .playing else { return }
        guard remainingSkillUses > 0 else { return }

        // スキル効果音
        audioManager.playSoundEffect(.skill)

        switch currentSkill.type {
        case .dash:
            // ダッシュ: 次の移動で2マス移動可能
            isSkillActive = true
        case .diagonal:
            // 斜め移動: 常時有効なので何もしない
            break
        case .invisible:
            // 透明化: 衝突時に自動発動するため、手動アクティベーション不要
            break
        case .bind:
            // 拘束: 敵を停止させる（敵をタップした時に発動）
            break
        case .shield:
            // 盾ガード: シールドをアクティブにする
            shieldActive = true
            comboCount = 0 // スキル使用でコンボリセット
        }
    }

    func bindEnemy() {
        guard gameStatus == .playing else { return }
        guard currentSkill.type == .bind else { return }
        guard remainingSkillUses > 0 else { return }

        // スキル効果音
        audioManager.playSoundEffect(.skill)

        enemyStoppedTurns = Constants.bindDurationTurns
        skillUsageCount += 1
        skillUsedThisRun = true
    }

    func nextFloor() {
        // 自動進行とボタンの二重呼び出しを防ぐ
        guard showFloorClear else { return }

        // クリア表示を非表示
        showFloorClear = false

        // 最終階をクリアしたら、階を進めずに勝利（記録が 101 階になるのを防ぐ）
        if currentFloor >= Constants.maxFloors {
            endGame(result: .win)
            return
        }

        currentFloor += 1
        turnCount = 0

        // Sprint 1: per-floor 計測のため、新しい階層の開始時刻を記録
        // (gameStartTime は 1 ラン通算のためリセットしない)
        floorStartTime = Date()

        // 10階層ごとにスキル使用回数をリセット
        if currentFloor % Constants.skillResetInterval == 1 {
            skillUsageCount = 0
            showSkillReset = true
            Task { @MainActor [weak self] in
                try? await Task.sleep(for: .seconds(3))
                self?.showSkillReset = false
            }
        }

        pendingPlayerMove = nil
        hasMovedThisTurn = false
        isInvisible = false
        enemyStoppedTurns = 0
        isSkillActive = false
        defeatReason = nil
        showGameOverOverlay = false
        showEnemyWhiff = false
        shieldActive = false
        lastTimingGrade = nil
        showBossWarning = false

        // BPM設定
        var newBPM = stageManager.getBPM(for: currentFloor)
        #if DEBUG
        if let overrideBPM = playerViewModelInstance?.debugBPMOverride, overrideBPM > 0 {
            newBPM = overrideBPM
        }
        let debugBeats = playerViewModelInstance?.debugTurnCountdownBeats ?? Constants.turnCountdownBeats
        audioManager.setTurnCountdownBeats(debugBeats)
        turnCountdown = debugBeats
        #endif

        // 曲の速度を新しい階の BPM に合わせる（曲は頭に戻さない）。
        // 曲の区分が変わる階では、新しい曲に切り替える。
        audioManager.setMusicTempo(bpm: newBPM)
        let nextBGMType = AudioManager.BGMType.forFloor(currentFloor)
        if audioManager.currentBGMType != nextBGMType {
            audioManager.playBGMMusic(nextBGMType)
        }

        // 特殊ルール設定
        specialRule = stageManager.getSpecialRule(for: currentFloor)

        // 先に配置を決め、その2マスを避けてマスを消す。
        // そのうえで「プレイヤーが動けない配置」を作り直す。
        let playerPos = Int.random(in: 1...Constants.gridSize)
        let enemyPos = (1...Constants.gridSize).filter { $0 != playerPos }.randomElement() ?? (playerPos == 1 ? 9 : 1)
        playerPosition = playerPos
        enemyPosition = enemyPos
        updateDisappearedCells()
        ensurePlayableLayout()

        // 初回ターンも移動必須
        pendingPlayerMove = nil

        // BGMを停止（カウントダウン後に再開）
        audioManager.stopBGM()

        // ボスフロア警告を表示してからカウントダウン開始
        if Floor.isBossFloor(currentFloor) {
            showBossWarning = true
            audioManager.playSoundEffect(.boss)
            DispatchQueue.main.asyncAfter(deadline: .now() + 2.0) { [weak self] in
                self?.showBossWarning = false
            }
        }

        // ゲーム開始カウントダウン → 完了後にBeatEngine開始
        startGameStartCountdown(beats: Constants.floorTransitionCountdownBeats) { [weak self] in
            guard let self = self else { return }
            self.audioManager.resetTurnCountdown()
            self.audioManager.startBGM(bpm: newBPM)
        }
    }

    /// マス消失で、プレイヤーの移動先が minLegalMovesAtSpawn 未満なら消すマスを選び直す。
    /// それでも足りなければ、プレイヤーの隣の消失マスを戻す。
    private func ensurePlayableLayout() {
        guard !disappearedCells.isEmpty else { return }
        func legalMoveCount() -> Int {
            gameEngine.getAvailableMoves(from: playerPosition)
                .filter { !disappearedCells.contains($0) }
                .count
        }
        var attempts = 0
        while legalMoveCount() < Constants.minLegalMovesAtSpawn && attempts < 30 {
            updateDisappearedCells()
            attempts += 1
        }
        if legalMoveCount() < Constants.minLegalMovesAtSpawn {
            for neighbor in gameEngine.getAvailableMoves(from: playerPosition) {
                disappearedCells.remove(neighbor)
            }
        }
    }

    // MARK: - Special Rules
    private func updateDisappearedCells() {
        if specialRule == .disappear || specialRule == .fogDisappear {
            // 難易度に応じて消失マスの数を変更
            let numberOfDisappearingCells = getNumberOfDisappearingCells(for: currentFloor)
            let allCells = Set(1...Constants.gridSize)
            let availableCells = allCells.subtracting([playerPosition, enemyPosition])

            var disappeared: Set<Int> = []
            let cellsToDisappear = min(numberOfDisappearingCells, availableCells.count)

            // ランダムで指定数のマスを消失
            var remainingCells = Array(availableCells)
            for _ in 0..<cellsToDisappear {
                if let cell = remainingCells.randomElement() {
                    disappeared.insert(cell)
                    remainingCells.removeAll { $0 == cell }
                }
            }

            disappearedCells = disappeared
        } else {
            disappearedCells = []
        }
    }

    /// 階層に応じた消失マスの数を計算（段階的スケーリング）
    private func getNumberOfDisappearingCells(for floor: Int) -> Int {
        for stage in Constants.disappearCellStages {
            if floor >= stage.floor {
                return stage.count
            }
        }
        return 1
    }

    // 霧マップ: プレイヤーから見えるマスかどうか
    func isCellVisible(_ position: Int) -> Bool {
        // 消失マスは常に見える（プレイヤーが避けられるように）
        if disappearedCells.contains(position) {
            return true
        }

        if specialRule == .fog || specialRule == .fogDisappear {
            // 自分の位置と隣接するマスのみ見える
            let playerRow = Constants.rowFromPosition(playerPosition)
            let playerCol = Constants.columnFromPosition(playerPosition)
            let cellRow = Constants.rowFromPosition(position)
            let cellCol = Constants.columnFromPosition(position)

            let rowDiff = abs(cellRow - playerRow)
            let colDiff = abs(cellCol - playerCol)

            // 自分の位置または隣接するマス（上下左右斜め）
            return (rowDiff <= 1 && colDiff <= 1)
        }
        return true // 霧がない場合は全て見える
    }

    // マスが消失しているか
    func isCellDisappeared(_ position: Int) -> Bool {
        return disappearedCells.contains(position)
    }

    func endGame(result: GameStatus) {
        // Sprint 1: 経過時間と敗北時の敵との距離 (惜しさメーター) を確定
        if let start = gameStartTime {
            elapsedSeconds = Date().timeIntervalSince(start)
        }
        nearMissDistance = chebyshevDistance(from: playerPosition, to: enemyPosition)

        // Sprint 1: Analytics — Game Over 表示イベント送信 (.lose のみ)
        // DefeatReason は RawValue を持たない素 enum のため、AnalyticsDefeatReason に手動マッピング。
        // TODO: Sprint 2+ で trap / fall 等の敗北原因を追加した場合、このマッピングも拡張する。
        // 「もう一回」「ホームへ」の計装は ResultView 側で完結 (logRetryTapped / logHomeTapped)。
        if result == .lose {
            let reason: AnalyticsDefeatReason
            switch defeatReason {
            case .caughtByEnemy: reason = .enemy
            case .timeOut:       reason = .timeout
            case .none:          reason = .unknown
            }
            AnalyticsLogger.logGameOverShown(
                floor: currentFloor,
                defeatReason: reason,
                nearMissDistance: nearMissDistance,
                elapsedSeconds: elapsedSeconds
            )
        }

        gameStatus = result
        audioManager.stopBGM()
        audioManager.stopBGMMusic()

        // リザルトBGM再生
        if result == .win {
            audioManager.playBGMMusic(.clear)
        } else if result == .lose {
            // 捕まったときはパクッの音を鳴らし済みなので、短い曲だけ流す
            audioManager.playBGMMusic(.gameOver)
        }

        // デイリーチャレンジは「1回挑戦したら完了」。勝敗は問わない。
        // 途中階スタートの条件があるので、通常の記録・ランキングには入れない。
        let wasDaily = dailyChallengeMode
        lastRunWasDaily = wasDaily
        if wasDaily && (result == .win || result == .lose) {
            DailyChallengeService.shared.markCompleted(achievedFloor: currentFloor)
            dailyChallengeMode = false
        }

        // スコア送信（ローカル + Game Center + Firebase）
        if (result == .win || result == .lose) && !wasDaily {
            let characterType = currentCharacter.type.rawValue
            let floor = currentFloor
            RankingService.shared.submitScore(
                floor: floor,
                characterType: characterType
            )
            Task {
                await GameCenterService.shared.submitScore(floor: floor)
                let displayName = GameCenterService.shared.localPlayerName
                try? await FirebaseService.shared.submitScore(
                    floor: floor,
                    displayName: displayName,
                    characterType: characterType
                )
            }
        }

        // 実績チェック（負けたときも判定する。デイリーは途中階スタートがあるので対象外）
        if (result == .win || result == .lose) && !wasDaily {
            let currentBPM = stageManager.getBPM(for: currentFloor)
            AchievementManager.shared.checkAchievements(
                floor: currentFloor,
                skillUsed: skillUsedThisRun,
                currentBPM: currentBPM,
                gameWon: result == .win
            )
        }
    }

    func pauseGame() {
        gameStatus = .paused
        audioManager.pauseBGM()
        audioManager.pauseBGMMusic()
    }

    func resumeGame() {
        gameStatus = .playing
        audioManager.resumeBGM()
        audioManager.resumeBGMMusic()
    }

    func resetGame() {
        gameStartCountdownTimer?.invalidate()
        gameStartCountdownTimer = nil
        audioManager.stopBGM()
        audioManager.stopBGMMusic()
        currentFloor = 1
        turnCount = 0
        playerPosition = 1
        enemyPosition = 9
        gameStatus = .idle  // リセット後はidle状態（startGameで.playingに変更）
        skillUsageCount = 0
        pendingPlayerMove = nil
        hasMovedThisTurn = false
        specialRule = .none
        disappearedCells = []
        showFloorClear = false
        showSkillReset = false
        isInvisible = false
        enemyStoppedTurns = 0
        isSkillActive = false
        defeatReason = nil
        showGameOverOverlay = false
        showEnemyWhiff = false
        shieldActive = false
        comboCount = 0
        lastTimingGrade = nil
        showBossWarning = false
        dailyChallengeMode = false
        dailyChallengeConditions = []
        turnCountdown = Constants.turnCountdownBeats
        gameStartCountdown = 0
        isGameStartCountdownActive = false
        isWaitingForFirstMove = false
        showGoSignal = false
        escapeExistedOnDefeat = false
        defeatSnapshot = nil
        skillUsedThisRun = false
        hasLoggedFirstMove = false

        // Sprint 1: リセット
        gameStartTime = nil
        floorStartTime = nil
        elapsedSeconds = 0
        nearMissDistance = 0
    }

    // MARK: - Daily Challenge

    /// デイリーチャレンジモードでゲームを設定する
    func setupDailyChallenge(_ challenge: DailyChallenge) {
        dailyChallengeMode = true
        dailyChallengeConditions = challenge.conditions
    }

    private func applyDailyChallengeConditions() {
        for condition in dailyChallengeConditions {
            switch condition {
            case .characterLock:
                break // キャラクターはGameView側でロック済み
            case .noSkillAllowed:
                skillUsageCount = currentSkill.maxUsage // スキルを使い切り状態に
            case .forcedAI(let level):
                selectedAILevel = level
            case .startFloor(let floor):
                currentFloor = max(1, min(floor, Constants.maxFloors))
            }
        }
    }
}
