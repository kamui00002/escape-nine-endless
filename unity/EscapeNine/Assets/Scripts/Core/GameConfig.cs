// GameConfig.cs
// Swift 正本からの忠実移植: Utilities/Constants.swift (enum Constants / TutorialConstants)
// バランス定数の一元管理。数値を変える場合は Swift 版と本ファイルの整合を必ず取ること。

namespace EscapeNine.Core
{
    public static class GameConfig
    {
        // Grid
        public const int GridSize = 9;
        public const int GridColumns = 3;
        public const int GridRows = 3;

        // Game Progress
        public const int MaxFloors = 100;

        /// <summary>自己ベスト更新ファンファーレ (sfx_new_record) を鳴らす最低階層。Swift: Constants.personalBestPromptMinFloor</summary>
        public const int PersonalBestPromptMinFloor = 2;

        /// <summary>自己ベスト直後に App Store のレビューを頼む最低階層。Swift: Constants.reviewPromptMinFloor</summary>
        public const int ReviewPromptMinFloor = 5;

        /// <summary>自己ベストを出してから、レビューを頼むまで待つ秒数。Swift: Constants.personalBestPromptDelaySeconds</summary>
        public const double PersonalBestPromptDelaySeconds = 1.2;

        /// <summary>リザルトの「次の目標」に出す節目の階。Swift: Constants.goalMilestoneFloors (998fd33)</summary>
        public static readonly int[] GoalMilestoneFloors = { 10, 25, 50, 75, 100 };

        /// <summary>BGM 切替: この階層までは曲A (bgm_early)、以降は曲B (bgm_late)。</summary>
        public const int BgmEarlyMaxFloor = 50;

        // 曲そのもののテンポと拍の数 (Swift: Constants.bgmEarlyBaseBPM / bgmLateBaseBPM)。再生の速さ = 階の BPM ÷ この値 (MusicTempo)。
        // bgm_early.ogg / bgm_late.ogg は、Swift の m4a を 1 拍目からこの拍数ちょうどで切ったもの。曲を差し替えたらここも変える。
        // mp3 は頭に無音が入り (2026-12-08 の実測で 51 ms)、1 周も約 80 ms 長くなって拍からずれていくので使わない。
        public const double BgmEarlyBaseBPM = 100.97;
        public const double BgmLateBaseBPM = 100.06;
        public const int BgmEarlyLoopBeats = 80;
        public const int BgmLateLoopBeats = 64;
        public const double BgmMinPlaybackRate = 0.5;
        public const double BgmMaxPlaybackRate = 2.0;

        public const int BaseTurns = 5;
        public const int TurnsPerFloorStep = 10; // 10階ごとにターン数+1

        /// <summary>階層に応じた最大ターン数 (Floor 1-10: 5, 11-20: 6, ..., 91-100: 14)。</summary>
        public static int GetMaxTurns(int floor)
        {
            return BaseTurns + (floor - 1) / TurnsPerFloorStep; // C# 整数除算 (Swift と同挙動)
        }

        public const int MaxSkillUsage = 5; // レガシー（キャラ別定数を優先）

        // Timing（BPM連動で動的計算）
        public const double TimingToleranceLow = 0.6;   // BPM < 100: ±60%
        public const double TimingToleranceMid = 0.45;  // BPM 100-150: ±45%
        public const double TimingToleranceHigh = 0.35; // BPM > 150: ±35%
        public const double BeatCheckInterval = 0.01;   // 10msごとにチェック
        public const double InvisibilityDuration = 0.1; // 透明化スキルの持続時間（秒）

        // 顔アイコンの表情 (Swift: Constants.enemyWhiffDisplaySeconds / catchSmugDelaySeconds)
        public const double EnemyWhiffDisplaySeconds = 0.6; // 鬼が空振りして転ぶ顔を出しておく秒数
        public const double CatchSmugDelaySeconds = 0.7;    // 捕まったとき、パクッの顔から得意顔に変わるまでの秒数

        // 鬼の予告 (目線で次に動く向きを見せる)。運の事故を無くし、負けを読み違いにする (Swift: Constants.enemyTelegraphEnabled)。
        // false にすると表示だけ消える (動きは予告どおりのまま)。const にすると false 側のコードが到達不能の警告になるため static readonly。
        public static readonly bool EnemyTelegraphEnabled = true;

        // BPM曲線（べき乗曲線: BPM = start + (end - start) * (floor/99)^exponent）
        public const double BpmCurveStart = 70.0;   // Floor 1
        public const double BpmCurveEnd = 200.0;    // Floor 100
        public const double BpmCurveExponent = 1.4; // 序盤緩やか→終盤急加速

        // Skill Settings
        public const int SkillResetInterval = 10; // 10階層ごとにスキルリセット

        // 動けないマスを押したときの反応 (Swift: Constants.invalidTapShake*)
        public const float InvalidTapShakeDuration = 0.3f;
        public const float InvalidTapShakeRatio = 0.06f; // 揺れ幅 (マスの一辺に対する比率)

        // 全画面広告の頻度 (Swift: Constants.interstitial*。判定は InterstitialPolicy)
        public const int InterstitialFreeGames = 3;                  // 最初の N プレイは出さない
        public const int InterstitialEveryNGames = 3;                // 以降 N 回に 1 回
        public const double InterstitialMinIntervalSeconds = 90.0;   // 前回の表示から最低これだけ空ける
        /// <summary>リザルトが出てから全画面広告を出すまでの秒数。Swift: ResultView の asyncAfter(.now() + 0.5)</summary>
        public const float InterstitialDelaySeconds = 0.5f;

        // 実績の条件。Swift: Constants.achievementSpeedBPM / achievementNoSkillFloor / achievementSurvivorFloor
        // (sharp-sagan 97b9aa4。BPM100 は 36 階、BPM180 だと 89 階で、180 では成立しにくいため Swift で下げた値)
        public const double AchievementSpeedBPM = 100.0;
        public const int AchievementNoSkillFloor = 10;
        public const int AchievementSurvivorFloor = 30;

        // Skill Usage per Character
        public const int HeroSkillMaxUsage = 3;
        public const int ThiefSkillMaxUsage = 5;
        public const int WizardSkillMaxUsage = 7;
        public const int ElfSkillMaxUsage = 4;
        public const int KnightSkillMaxUsage = 2;
        public const int BindDurationTurns = 2;

        // Combo System
        public const int ComboMultiplierThreshold1 = 3;    // combo >= 3: ×1.5
        public const int ComboMultiplierThreshold2 = 5;    // combo >= 5: ×2.0
        public const double ComboJustTimingRatio = 0.20;   // ±20% = ジャスト判定
        public const double ComboGoodTimingRatio = 0.35;   // ±35% = グッド判定

        // Boss Floor
        public const int BossFloorInterval = 10;      // 10の倍数階がボス
        public const double BossAIChaseChance = 0.95; // ボスAI追跡確率

        // Turn Countdown Settings
        public const int TurnCountdownBeats = 3;
        public const int GameStartCountdownBeats = 3;

        /// <summary>この階までは「時間切れ = その場で足踏み」。鬼は動くので、捕まれば負け。Swift: Constants.noTimeoutFloorLimit (97b9aa4)</summary>
        public const int NoTimeoutFloorLimit = 3;
        /// <summary>次の階へ進んだときの開始カウント (ランの最初の階は GameStartCountdownBeats)。Swift: Constants.floorTransitionCountdownBeats</summary>
        public const int FloorTransitionCountdownBeats = 1;
        /// <summary>階層クリアの表示から次の階へ自動で進むまでの秒数。Swift: Constants.floorClearAutoAdvanceSeconds</summary>
        public const double FloorClearAutoAdvanceSeconds = 1.2;

        // Countdown Audio
        public const double CountdownLowFrequency = 440.0;
        public const double CountdownHighFrequency = 880.0;

        // Floor Ranges for Special Rules
        public const int FogStartFloor = 21;       // 霧マップ: 階層21-40
        public const int DisappearStartFloor = 41; // マス消失: 階層41-60
        public const int CombinedRulesStartFloor = 61; // 霧+消失: 階層61-100

        // AI Difficulty Ranges（自然難易度の閾値）
        public const int AINaturalNormalFloor = 16;
        public const int AINaturalHardFloor = 36;

        // Easy AI行動確率
        public const double EasyAIChaseChance = 0.15;
        public const double EasyAIFleeChance = 0.20;

        // 消失マス段階（階層→消失マス数）。Swift の disappearCellStages と同順。
        public static readonly (int Floor, int Count)[] DisappearCellStages =
        {
            (86, 4), (71, 3), (56, 2), (41, 1)
        };

        /// <summary>マス消失の配置で、プレイヤーに最低限残す移動先の数。Swift: Constants.minLegalMovesAtSpawn (97b9aa4)</summary>
        public const int MinLegalMovesAtSpawn = 2;
        /// <summary>動ける先が足りないとき、消すマスを選び直す回数の上限。Swift: ensurePlayableLayout の attempts &lt; 30</summary>
        public const int PlayableLayoutMaxRerolls = 30;

        // Character Unlock
        public const int ThiefUnlockFloor = 10;

        // Pricing
        public const int PremiumCharacterPrice = 240;

        // Audio
        public const double DefaultVolume = 0.7;

        /// <summary>BPM連動タイミング許容値 (拍間隔に対する比率)。Swift: Constants.timingTolerance(for:)</summary>
        public static double TimingTolerance(double bpm)
        {
            if (bpm < 100.0) return TimingToleranceLow;
            if (bpm <= 150.0) return TimingToleranceMid;
            return TimingToleranceHigh;
        }

        // Grid Position Helpers (1-indexed position ⇄ row/col)
        public static int RowFromPosition(int position) => (position - 1) / GridColumns;
        public static int ColumnFromPosition(int position) => (position - 1) % GridColumns;
        public static int PositionFromRowColumn(int row, int column) => row * GridColumns + column + 1;
    }

    /// <summary>v1.1 動的オンボーディング定数。Swift: TutorialConstants</summary>
    public static class TutorialConstants
    {
        public const int TutorialClearTurns = 3;    // Step 4 用に通常 10 から短縮
        public const int PrologueClearTurns = 3;    // Floor 0 プロローグの必要ターン
        public const int PrologueSafeMinDistance = 3; // Floor 1 初回限定の安全距離
        public const int PrologueFloor = 0;
        public const double PrologueBPM = 60.0;      // Floor 0 プロローグ専用 BPM
        public static readonly int[] Step4EnemyScript = { 6, 3, 3 };
    }
}
