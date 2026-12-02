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
