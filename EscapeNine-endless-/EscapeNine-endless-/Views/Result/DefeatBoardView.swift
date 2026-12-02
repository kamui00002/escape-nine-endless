//
//  DefeatBoardView.swift
//  EscapeNine-endless-
//
//  リザルトに出す「負けた瞬間の盤面」。
//  自分と鬼がどこからどこへ動いたか、どのマスなら助かったかを 1 枚で見せる。
//

import SwiftUI

struct DefeatBoardView: View {
    let snapshot: DefeatSnapshot
    /// 動く前のマスに薄く残す絵
    let playerSprite: String
    /// 負けたマスに居るプレイヤーの絵
    let playerDefeatedSprite: String
    let enemySprite: String
    /// 盤面の一辺（`ResponsiveLayout.resultBoardSize` で決める）
    let size: CGFloat

    private var spacing: CGFloat { size * 0.03 }
    private var cellSize: CGFloat { (size - spacing * 2) / 3 }

    var body: some View {
        VStack(spacing: spacing) {
            ForEach(0..<3, id: \.self) { row in
                HStack(spacing: spacing) {
                    ForEach(0..<3, id: \.self) { col in
                        cell(row * 3 + col + 1)
                    }
                }
            }
        }
        .frame(width: size, height: size)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(accessibilityText)
    }

    @ViewBuilder
    private func cell(_ position: Int) -> some View {
        let isEnemy = position == snapshot.enemyTo
        let isPlayer = position == snapshot.playerTo
        let isPlayerOrigin = position == snapshot.playerFrom && snapshot.playerFrom != snapshot.playerTo
        let isSafe = snapshot.safeCells.contains(position)
        let isGone = snapshot.disappeared.contains(position)
        let corner = cellSize * 0.18

        ZStack {
            RoundedRectangle(cornerRadius: corner)
                .fill(fillColor(isEnemy: isEnemy, isSafe: isSafe, isGone: isGone))
            RoundedRectangle(cornerRadius: corner)
                .stroke(strokeColor(isEnemy: isEnemy, isSafe: isSafe), lineWidth: isSafe || isEnemy ? 2 : 1)

            if isGone {
                Image(systemName: "xmark")
                    .font(.system(size: cellSize * 0.3, weight: .thin))
                    .foregroundColor(Color(hex: GameColors.warning).opacity(0.4))
            }

            if isSafe {
                Image(systemName: "checkmark")
                    .font(.system(size: cellSize * 0.34, weight: .bold))
                    .foregroundColor(Color(hex: GameColors.success))
            }

            // 動く前に居たマス（薄く残す）
            if isPlayerOrigin && !isEnemy {
                Image(playerSprite)
                    .resizable()
                    .scaledToFit()
                    .frame(width: cellSize * 0.7, height: cellSize * 0.7)
                    .opacity(0.3)
            }

            if isEnemy {
                Image(enemySprite)
                    .resizable()
                    .scaledToFit()
                    .frame(width: cellSize * 0.82, height: cellSize * 0.82)
            }

            if isPlayer {
                // 鬼と同じマスなら、右下に小さく重ねる
                Image(playerDefeatedSprite)
                    .resizable()
                    .scaledToFit()
                    .frame(
                        width: cellSize * (isEnemy ? 0.45 : 0.78),
                        height: cellSize * (isEnemy ? 0.45 : 0.78)
                    )
                    .offset(
                        x: isEnemy ? cellSize * 0.24 : 0,
                        y: isEnemy ? cellSize * 0.24 : 0
                    )
            }
        }
        .frame(width: cellSize, height: cellSize)
    }

    private func fillColor(isEnemy: Bool, isSafe: Bool, isGone: Bool) -> Color {
        if isGone { return Color(hex: GameColors.disappeared).opacity(0.8) }
        if isEnemy { return Color(hex: GameColors.enemy).opacity(0.35) }
        if isSafe { return Color(hex: GameColors.success).opacity(0.2) }
        return Color(hex: GameColors.grid)
    }

    private func strokeColor(isEnemy: Bool, isSafe: Bool) -> Color {
        if isEnemy { return Color(hex: GameColors.enemy) }
        if isSafe { return Color(hex: GameColors.success) }
        return Color(hex: GameColors.gridBorder).opacity(0.5)
    }

    private var accessibilityText: String {
        if snapshot.safeCells.isEmpty {
            return String(localized: "負けた瞬間の盤面。自分はマス\(snapshot.playerTo)、鬼はマス\(snapshot.enemyTo)")
        }
        let safe = snapshot.safeCells.sorted().map(String.init).joined(separator: ", ")
        return String(localized: "負けた瞬間の盤面。自分はマス\(snapshot.playerTo)、鬼はマス\(snapshot.enemyTo)。助かったマス: \(safe)")
    }
}

private let previewSnapshot = DefeatSnapshot(
    playerFrom: 5,
    playerTo: 4,
    enemyFrom: 1,
    enemyTo: 4,
    disappeared: [9],
    safeCells: [2, 6, 8]
)

#Preview("iPhone") {
    GeometryReader { geometry in
        ZStack {
            GameBackground()
            DefeatBoardView(
                snapshot: previewSnapshot,
                playerSprite: "face_hero_normal",
                playerDefeatedSprite: "face_hero_defeated",
                enemySprite: "face_red_oni_normal",
                size: ResponsiveLayout.resultBoardSize(for: geometry)
            )
        }
    }
}

#Preview("iPad") {
    GeometryReader { geometry in
        ZStack {
            GameBackground()
            DefeatBoardView(
                snapshot: previewSnapshot,
                playerSprite: "face_hero_normal",
                playerDefeatedSprite: "face_hero_defeated",
                enemySprite: "face_red_oni_normal",
                size: ResponsiveLayout.resultBoardSize(for: geometry)
            )
        }
    }
    .previewDevice("iPad Pro 13-inch (M4)")
}
