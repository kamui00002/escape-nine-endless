//
//  Skill.swift
//  EscapeNine-endless-
//
//  Created by 吉留徹 on 2025/11/14.
//

import Foundation

enum SkillType: String {
    case dash = "dash"
    case diagonal = "diagonal"
    case invisible = "invisible"
    case bind = "bind"
    case shield = "shield"

    var name: String {
        switch self {
        case .dash: return String(localized: "ダッシュ")
        case .diagonal: return String(localized: "斜め移動")
        case .invisible: return String(localized: "透明化")
        case .bind: return String(localized: "拘束")
        case .shield: return String(localized: "盾ガード")
        }
    }

    var description: String {
        switch self {
        case .dash: return String(localized: "2マス移動できる")
        case .diagonal: return String(localized: "斜め方向に移動可能")
        case .invisible: return String(localized: "鬼に当たっても無敵")
        case .bind: return String(localized: "鬼を\(Constants.bindDurationTurns)ターン停止させる")
        case .shield: return String(localized: "次の衝突を1回無効化する")
        }
    }
}

struct Skill {
    let type: SkillType
    let name: String
    let description: String
    let maxUsage: Int
}

