//
//  CharacterFace.swift
//  EscapeNine-endless-
//
//  盤面に出す顔アイコンの選び方。
//  アセット名は `face_<キャラ>_<表情>`（キャラは spriteName と同じ: hero, red_oni など）。
//  その表情が無ければ `face_<キャラ>_normal`、それも無ければ全身の絵（spriteName）を使う。
//  まだ顔アイコンが揃っていないキャラがあるため。
//

import UIKit

enum FaceExpression: String {
    // 味方
    case normal
    case panic      // 鬼が隣のマスに居る
    case defeated   // 捕まった
    case cheer      // 階層クリア、JUST
    // 鬼
    case glare      // 隣のマスの獲物をにらむ
    case fall       // 空振りして転ぶ
    case chomp      // パクッと食べる
    case smug       // 食べたあとの得意顔
}

enum CharacterFace {
    private static var cache: [String: String] = [:]

    /// 表示する画像のアセット名を返す
    static func imageName(for spriteName: String, expression: FaceExpression) -> String {
        let key = "\(spriteName)/\(expression.rawValue)"
        if let cached = cache[key] { return cached }

        let candidates = [
            "face_\(spriteName)_\(expression.rawValue)",
            "face_\(spriteName)_normal"
        ]
        let resolved = candidates.first { UIImage(named: $0) != nil } ?? spriteName
        cache[key] = resolved
        return resolved
    }
}

/// 鬼の目線の向き（次のターンに動く方向）
enum GazeDirection {
    case up, down, left, right

    /// 3x3 の盤面で、from から隣の to へ動く向き。動かない、隣でないときは nil。
    init?(from: Int, to: Int) {
        let fr = (from - 1) / 3, fc = (from - 1) % 3
        let tr = (to - 1) / 3, tc = (to - 1) % 3
        switch (tr - fr, tc - fc) {
        case (-1, 0): self = .up
        case (1, 0): self = .down
        case (0, -1): self = .left
        case (0, 1): self = .right
        default: return nil
        }
    }

    /// 上向きを 0 度とした回転角
    var degrees: Double {
        switch self {
        case .up: return 0
        case .right: return 90
        case .down: return 180
        case .left: return 270
        }
    }

    /// 読み上げ用
    var spokenText: String {
        switch self {
        case .up: return String(localized: "、次は上に動く")
        case .down: return String(localized: "、次は下に動く")
        case .left: return String(localized: "、次は左に動く")
        case .right: return String(localized: "、次は右に動く")
        }
    }
}
