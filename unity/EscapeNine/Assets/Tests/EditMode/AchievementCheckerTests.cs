// AchievementCheckerTests.cs
// Swift 正本 (AchievementManager.checkAchievements、sharp-sagan 97b9aa4) と同じ解除条件を担保。
// floor は「終了時に挑戦していた階」。負けた階はまだクリアしていないので、N 階を「クリアした」は
// floor > N (負け) / floor >= N (勝ち)。勝利時の floor は Unity では 101 (GameSession.NextFloor が 1 つ進めてから勝ちにする)。

using System;
using NUnit.Framework;
using EscapeNine.Core;

namespace EscapeNine.Tests.EditMode
{
    public class AchievementCheckerTests
    {
        private static System.Collections.Generic.HashSet<Achievement> Lose(int floor, bool skillUsed = true, double bpm = 0)
            => AchievementChecker.CheckAchievements(floor, skillUsed, bpm, gameWon: false);

        private static System.Collections.Generic.HashSet<Achievement> Win(int floor, bool skillUsed = true, double bpm = 0)
            => AchievementChecker.CheckAchievements(floor, skillUsed, bpm, gameWon: true);

        // MARK: - 初勝利 (1 階をクリアしたら付く。負けても付く)

        [Test]
        public void FirstWin_LostOnFloor1_NotUnlocked()
        {
            Assert.IsFalse(Lose(1).Contains(Achievement.FirstWin), "1 階で負けた = まだ 1 階もクリアしていない");
        }

        [Test]
        public void FirstWin_LostOnFloor2_Unlocked()
        {
            Assert.IsTrue(Lose(2).Contains(Achievement.FirstWin), "2 階で負けた = 1 階はクリアした");
        }

        [Test]
        public void FirstWin_Won_Unlocked()
        {
            Assert.IsTrue(Win(GameConfig.MaxFloors + 1).Contains(Achievement.FirstWin));
        }

        // MARK: - 素手の達人 (スキルを使わずに 10 階をクリア)

        [Test]
        public void NoSkillWin_LostOnFloor10_NotUnlocked()
        {
            Assert.IsFalse(Lose(10, skillUsed: false).Contains(Achievement.NoSkillWin), "10 階で負けた = 10 階はクリアしていない");
        }

        [Test]
        public void NoSkillWin_LostOnFloor11WithoutSkill_Unlocked()
        {
            Assert.IsTrue(Lose(11, skillUsed: false).Contains(Achievement.NoSkillWin), "負けても 10 階をクリアしていれば付く");
        }

        [Test]
        public void NoSkillWin_SkillUsed_NotUnlocked()
        {
            Assert.IsFalse(Lose(50, skillUsed: true).Contains(Achievement.NoSkillWin));
            Assert.IsFalse(Win(GameConfig.MaxFloors + 1, skillUsed: true).Contains(Achievement.NoSkillWin));
        }

        [Test]
        public void NoSkillWin_WonWithoutSkill_Unlocked()
        {
            Assert.IsTrue(Win(GameConfig.MaxFloors + 1, skillUsed: false).Contains(Achievement.NoSkillWin));
        }

        // MARK: - スピードランナー (BPM100 以上の階に到達。負けても付く)

        [Test]
        public void SpeedRunner_ThresholdIsBpm100()
        {
            Assert.IsTrue(Lose(36, bpm: 100.0).Contains(Achievement.SpeedRunner));
            Assert.IsFalse(Lose(36, bpm: 99.9).Contains(Achievement.SpeedRunner));
        }

        [Test]
        public void SpeedRunner_ReachedFloor36_UnlockedEvenWhenLost()
        {
            // 持ち主に伝えた「36 階に着けば付く」を BPM 曲線で担保する
            Assert.IsTrue(Lose(36, bpm: Floor.CalculateBPM(36)).Contains(Achievement.SpeedRunner));
            Assert.IsFalse(Lose(35, bpm: Floor.CalculateBPM(35)).Contains(Achievement.SpeedRunner));
        }

        // MARK: - 生存者 (30 階をクリア)

        [Test]
        public void Survivor_LostOnFloor30_NotUnlocked()
        {
            Assert.IsFalse(Lose(30).Contains(Achievement.Survivor), "30 階で負けた = 30 階はクリアしていない");
        }

        [Test]
        public void Survivor_LostOnFloor31_Unlocked()
        {
            Assert.IsTrue(Lose(31).Contains(Achievement.Survivor), "負けても 30 階をクリアしていれば付く");
        }

        // MARK: - 到達系 (勝敗問わず、着いた階で判定。今回は変えていない)

        [Test]
        public void FloorReach_LostOnFloor10_UnlocksFloor10()
        {
            var r = Lose(10);
            Assert.IsTrue(r.Contains(Achievement.Floor10), "到達系は着いた階で付く (負けた階も含む)");
            Assert.IsFalse(r.Contains(Achievement.Floor25));
        }

        [Test]
        public void Lost_AtFloor50_UnlocksReachUpTo50AndClearedOnes()
        {
            var r = Lose(50, skillUsed: true, bpm: Floor.CalculateBPM(50));
            Assert.IsTrue(r.Contains(Achievement.Floor10));
            Assert.IsTrue(r.Contains(Achievement.Floor25));
            Assert.IsTrue(r.Contains(Achievement.Floor50));
            Assert.IsFalse(r.Contains(Achievement.Floor75));
            Assert.IsTrue(r.Contains(Achievement.FirstWin));
            Assert.IsTrue(r.Contains(Achievement.Survivor));
            Assert.IsTrue(r.Contains(Achievement.SpeedRunner));
            Assert.IsFalse(r.Contains(Achievement.NoSkillWin), "スキルを使ったランでは付かない");
        }

        [Test]
        public void Won_AtUnityWinFloor_UnlocksAll()
        {
            int floor = GameConfig.MaxFloors + 1; // Unity の勝利時の CurrentFloor
            var r = Win(floor, skillUsed: false, bpm: Floor.CalculateBPM(floor));
            foreach (Achievement a in Enum.GetValues(typeof(Achievement)))
            {
                Assert.IsTrue(r.Contains(a), $"{a} が付いていない");
            }
        }
    }
}
