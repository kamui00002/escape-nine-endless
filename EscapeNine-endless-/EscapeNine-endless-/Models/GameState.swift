//
//  GameState.swift
//  EscapeNine-endless-
//
//  Created by 吉留徹 on 2025/11/14.
//

import Foundation

enum GameStatus {
    case idle      // ゲーム開始前・リセット後
    case playing
    case paused
    case win
    case lose
}

enum AILevel: String, CaseIterable {
    case easy = "Easy"
    case normal = "Normal"
    case hard = "Hard"
    case boss = "Boss"
}

enum DefeatReason {
    case caughtByEnemy  // 敵に捕まった
    case timeOut        // 時間切れ（移動しなかった）
}

/// 負けた瞬間の盤面。リザルトで「どう動いて、どこなら助かったか」を見せるために残す。
struct DefeatSnapshot: Equatable {
    let playerFrom: Int
    let playerTo: Int
    let enemyFrom: Int
    let enemyTo: Int
    let disappeared: Set<Int>
    /// このターンに選んでいれば助かったマス（時間切れのときは空）
    let safeCells: Set<Int>
}

enum SpecialRule {
    case none
    case fog
    case disappear
    case fogDisappear
}

struct GameState {
    var currentFloor: Int = 1
    var turnCount: Int = 0
    var playerPosition: Int = 1
    var enemyPosition: Int = 9
    var gameStatus: GameStatus = .playing
    var aiLevel: AILevel = .normal
    var specialRule: SpecialRule = .none
    var skillUsageCount: Int = 0
    var maxSkillUsage: Int = 5
}

