// Achievement.cs
// Swift 正本からの忠実移植: Models/Achievement.swift (enum Achievement + 判定ロジック)
// 判定は純関数 (AchievementChecker)。解除の永続化 (UserDefaults) は Runtime 層で実装。

using System.Collections.Generic;

namespace EscapeNine.Core
{
    public enum Achievement
    {
        FirstWin,
        Floor10,
        Floor25,
        Floor50,
        Floor75,
        Floor100,
        NoSkillWin,
        SpeedRunner,
        Survivor
    }

    public static class AchievementInfo
    {
        /// <summary>
        /// 表示名。Swift: Achievement.title (rawValue は Swift の保存キーなので、表示だけ Loc で訳す)。
        /// Unity の保存キーは enum 名 (save-compat-ledger)。ここを変えても保存には響かない。
        /// </summary>
        public static string Title(this Achievement a) => a switch
        {
            Achievement.FirstWin => Loc.T("初勝利"),
            Achievement.Floor10 => Loc.T("階層10到達"),
            Achievement.Floor25 => Loc.T("階層25到達"),
            Achievement.Floor50 => Loc.T("階層50到達"),
            Achievement.Floor75 => Loc.T("階層75到達"),
            Achievement.Floor100 => Loc.T("階層100到達"),
            Achievement.NoSkillWin => Loc.T("素手の達人"),
            Achievement.SpeedRunner => Loc.T("スピードランナー"),
            Achievement.Survivor => Loc.T("生存者"),
            _ => ""
        };

        public static string Description(this Achievement a) => a switch
        {
            // Swift: sharp-sagan 97b9aa4 / 0ce1830。1 階をクリアした時点で付く (負けても付く)
            Achievement.FirstWin => Loc.T("初めて階層をクリアした"),
            Achievement.Floor10 => Loc.T("階層10に到達した"),
            Achievement.Floor25 => Loc.T("階層25に到達した"),
            Achievement.Floor50 => Loc.T("階層50に到達した"),
            Achievement.Floor75 => Loc.T("階層75に到達した"),
            Achievement.Floor100 => Loc.T("階層100に到達した"),
            Achievement.NoSkillWin => Loc.F("スキルを使わずに階層%lldをクリアした", GameConfig.AchievementNoSkillFloor),
            Achievement.SpeedRunner => Loc.F("BPM%lld以上の階層に到達した", (int)GameConfig.AchievementSpeedBPM),
            Achievement.Survivor => Loc.F("階層%lldをクリアした", GameConfig.AchievementSurvivorFloor),
            _ => ""
        };
    }

    public static class AchievementChecker
    {
        /// <summary>
        /// 与えられた結果で解除条件を満たす実績集合を返す。Swift: AchievementManager.checkAchievements(...)
        /// (sharp-sagan 97b9aa4: 負けたときも判定し、説明文どおりの条件にした版)。
        /// 「初回のみ解除」「効果音」「永続化」は含まない (Runtime 層の責務)。
        /// 呼び出し側 (GameController.EndGame) は勝利/敗北の両方で呼び、デイリーチャレンジでは呼ばない
        /// (途中階スタートで「クリアした」が付いてしまうため。Swift も同じ)。
        /// </summary>
        /// <param name="floor">終了時に挑戦していた階 (勝利時は Unity では 101、Swift 97b9aa4 では 100)。</param>
        /// <param name="skillUsed">このランで 1 回でもスキルを使ったか (GameSession.SkillUsedThisRun)。</param>
        public static HashSet<Achievement> CheckAchievements(int floor, bool skillUsed, double currentBPM, bool gameWon)
        {
            var result = new HashSet<Achievement>();

            // N 階を「クリアした」= その先の階に進んだ、または最終階で勝利した。
            // floor は負けた階 (まだクリアしていない) なので、floor >= N では N 階で負けても付いてしまう。
            bool Cleared(int target) => floor > target || (gameWon && floor >= target);

            // 階層到達 (勝敗問わず)
            if (Cleared(1)) result.Add(Achievement.FirstWin);
            if (floor >= 10) result.Add(Achievement.Floor10);
            if (floor >= 25) result.Add(Achievement.Floor25);
            if (floor >= 50) result.Add(Achievement.Floor50);
            if (floor >= 75) result.Add(Achievement.Floor75);
            if (floor >= 100) result.Add(Achievement.Floor100);

            // スキル未使用 (ラン全体で 1 回も使っていないこと)
            if (Cleared(GameConfig.AchievementNoSkillFloor) && !skillUsed) result.Add(Achievement.NoSkillWin);

            // 高速 BPM
            if (currentBPM >= GameConfig.AchievementSpeedBPM) result.Add(Achievement.SpeedRunner);

            // 生存者
            if (Cleared(GameConfig.AchievementSurvivorFloor)) result.Add(Achievement.Survivor);

            return result;
        }
    }
}
