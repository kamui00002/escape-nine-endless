// GameSession.cs
// Swift 正本からの忠実移植: ViewModels/GameViewModel.swift のゲーム進行ロジックを
// UI(SwiftUI/@Published)・音声(AudioManager)・タイマー非依存で再現したヘッドレス版。
//
// 目的:
//   - Unity のどの UI 層からも呼べる純粋なゲームルール本体
//   - EditMode テスト & ヘッドレスなバランスシミュレーションに使える
// 乱数(配置・消失マス・Easy/Boss AI)は IRandomSource で注入し決定論化。
//
// 命名メモ (型名衝突回避): Swift の currentCharacter/specialRule/defeatReason は
//   CurrentCharacter / CurrentSpecialRule / LastDefeatReason に対応。

using System;
using System.Collections.Generic;
using System.Linq;

namespace EscapeNine.Core
{
    /// <summary>ResolveTurn の結果。</summary>
    public enum TurnResult
    {
        Continued,    // ターン継続
        FloorCleared, // 規定ターン到達 → 階層クリア (呼び出し側で NextFloor)
        Defeated      // 敗北 (LastDefeatReason 参照)
    }

    /// <summary>NextFloor の結果。</summary>
    public enum FloorAdvanceResult
    {
        Advanced, // 次階層へ
        GameWon   // 100階層踏破
    }

    public sealed class GameSession
    {
        private readonly AIEngine _ai;
        private readonly IRandomSource _rng;

        // --- character / skill ---
        public Character CurrentCharacter { get; private set; }
        public Skill Skill => CurrentCharacter.Skill;
        public AILevel SelectedAILevel { get; set; }

        // --- state (Swift @Published 相当。ヘッドレスのため公開) ---
        public int CurrentFloor { get; set; } = 1;
        public int TurnCount { get; set; }
        public int PlayerPosition { get; set; } = 1;
        public int EnemyPosition { get; set; } = 9;
        public GameStatus Status { get; set; } = GameStatus.Idle;
        public int SkillUsageCount { get; set; }
        /// <summary>このランで 1 回でもキャラのスキルを使ったか。SkillUsageCount と違い 10 階ごとの回復で消えない
        /// (実績「素手の達人」用)。Swift: GameViewModel.skillUsedThisRun (sharp-sagan 97b9aa4)。
        /// 影の軽業で残数を温存した斜め移動も「使った」に数える。レリックのチャージ (心話の絆の疑似拘束・不死鳥・盾) は数えない。</summary>
        public bool SkillUsedThisRun { get; private set; }
        public int? PendingPlayerMove { get; set; }
        /// <summary>階の最初の 1 手を待っている間は true (1 階も次の階も)。Swift: isWaitingForFirstMove (97b9aa4)。
        /// 待つ判断は GameController がする (待っている間は締切が来ても ResolveTurn を呼ばない)。
        /// ResolveTurn はこれを見ないので、テストやシミュレータは今までどおり直接ターンを進められる。</summary>
        public bool IsWaitingForFirstMove { get; private set; }
        public HashSet<int> DisappearedCells { get; private set; } = new HashSet<int>();
        public bool IsSkillActive { get; set; }
        public int EnemyStoppedTurns { get; set; }
        public bool ShieldActive { get; set; }
        public int ComboCount { get; set; }
        public SpecialRule CurrentSpecialRule { get; set; } = SpecialRule.None;
        public DefeatReason? LastDefeatReason { get; private set; }
        /// <summary>負けた瞬間の盤面 (リザルトの小さな盤面用)。時間切れ・捕まったときだけ残し、それ以外は null。Swift: defeatSnapshot</summary>
        public DefeatSnapshot LastDefeatSnapshot { get; private set; }
        public bool DailyChallengeMode { get; set; }
        public List<ChallengeCondition> DailyChallengeConditions { get; set; } = new List<ChallengeCondition>();

        // --- Phase 5 レリック (Unity固有拡張、Swift正本には存在しない) ---
        // docs/unity-phase5-roguelike-design.md §1原則1: 既存公開APIへの「追加のみ」。
        // 既定値 RelicEffects.None のとき、以下の全フックは既存(Phase 5以前)の挙動と完全に一致する。
        public RelicEffects Relics { get; set; } = RelicEffects.None;

        /// <summary>「影の抜け道」系(DisappearForgivenessPerFloor)の今階層内の残り使用回数。
        /// 階層開始時に Relics.DisappearForgivenessPerFloor へ再チャージされる (§2.4)。</summary>
        private int _disappearForgivenessRemainingThisFloor;

        // --- Phase 5c 分岐ルート (Unity固有拡張、Swift正本には存在しない) ---
        // docs/unity-phase5-roguelike-design.md §4・§6.1。「1階層限定」のオーバーライドとして保持し、
        // 次の NextFloor(RouteChoice) 呼び出しで自動的に (既定Safeへ、または新しい選択へ) 差し替わる。
        private RouteFloorOverride _routeOverride = RouteFloorOverride.Safe;

        /// <summary>直近の NextFloor(RouteChoice) で選ばれたルート (この階層限定)。既定 Safe。</summary>
        public RouteChoice CurrentRouteChoice => _routeOverride.Choice;

        // --- Phase 5c ボスパターン (Unity固有拡張、Swift正本には存在しない) ---
        // docs/unity-phase5-roguelike-design.md §5・§6.1。ボス階 (10の倍数) に入ってからの経過ターン数。
        // StartGame/NextFloor で 0 にリセットし、ResolveTurn の末尾で1ずつ加算する。
        private int _bossPatternTurnCounter;

        /// <summary>現在のボスパターン (§5.2のローテーション)。ボス階以外では意味を持たないため
        /// 便宜上 Pursuit を返す (ResolveTurn 側は IsBossFloor で参照有無そのものを分岐しているため、
        /// 非ボス階でのこの既定値が実際の挙動に影響することはない)。</summary>
        public BossPattern CurrentBossPattern => IsBossFloor
            ? BossPatternRotation.PatternForTurn(_bossPatternTurnCounter, CurrentFloor)
            : BossPattern.Pursuit;

        /// <summary>③威圧パターンが有効なターンにのみ、進入禁止となる隣接マスの集合 (それ以外は空集合)。
        /// DisappearedCells とは独立 (§5.3)。EnemyPosition/_bossPatternTurnCounter に基づく計算プロパティ
        /// のため、ResolveTurn 呼び出し前 (GetAvailableMoves での除外・UIのテレグラフ表示) でも参照できる。</summary>
        public HashSet<int> TemporaryBossZone
        {
            get
            {
                if (CurrentBossPattern == BossPattern.Intimidation)
                {
                    int? zone = _ai.CalculateIntimidationZone(EnemyPosition, _bossPatternTurnCounter);
                    if (zone.HasValue) return new HashSet<int> { zone.Value };
                }
                return new HashSet<int>();
            }
        }

        public GameSession(Character character, AILevel selectedAILevel = AILevel.Easy, AIEngine ai = null, IRandomSource rng = null)
        {
            CurrentCharacter = character;
            SelectedAILevel = selectedAILevel;
            _rng = rng ?? new SystemRandomSource();
            _ai = ai ?? new AIEngine(_rng);
        }

        public void SetCharacter(Character character) => CurrentCharacter = character;

        // --- derived ---
        /// <summary>スキル最大使用回数のレリックボーナスを加算した残り使用回数。Relics.None なら既存挙動と同一。
        /// #3 影分身の型 (ThiefSkillMaxUsageBonus) は「盗賊専用」レリックのため、CurrentCharacter が
        /// 盗賊のときのみ加算する (他キャラが誤ってクロスピックしても効果が乗らないようにする)。</summary>
        public int RemainingSkillUses
        {
            get
            {
                int bonus = Relics.SkillMaxUsageBonus;
                if (CurrentCharacter.Type == CharacterType.Thief) bonus += Relics.ThiefSkillMaxUsageBonus;
                return Skill.MaxUsage + bonus - SkillUsageCount;
            }
        }

        /// <summary>現在階層の必要ターン数。Floor 0 はプロローグ短縮。Swift: maxTurns
        /// レリック(#4 老練の構え)の TurnCountReduction を減算し、最低3にクランプする。</summary>
        public int MaxTurns
        {
            get
            {
                if (CurrentFloor == TutorialConstants.PrologueFloor) return TutorialConstants.PrologueClearTurns;
                int baseTurns = GameConfig.GetMaxTurns(CurrentFloor);
                return Math.Max(3, baseTurns - Relics.TurnCountReduction);
            }
        }

        public bool IsBossFloor => Floor.IsBossFloor(CurrentFloor);

        /// <summary>選ばずに締切を迎えても負けず、その場に留まれる階か (序盤だけ)。Swift: currentFloor &lt;= noTimeoutFloorLimit</summary>
        private bool CanStayThisFloor => CurrentFloor <= GameConfig.NoTimeoutFloorLimit;

        /// <summary>コンボによるスコア倍率。Swift: scoreMultiplier
        /// レリック(#14 連鎖の証)の ComboThresholdReduction をしきい値から減算し、
        /// レリック(#15 加速の証)の ComboThresholdBonusMultiplier をしきい値到達時の倍率に加算する。</summary>
        public double ScoreMultiplier
        {
            get
            {
                int threshold1 = GameConfig.ComboMultiplierThreshold1 - Relics.ComboThresholdReduction;
                int threshold2 = GameConfig.ComboMultiplierThreshold2 - Relics.ComboThresholdReduction;
                if (ComboCount >= threshold2) return 2.0 + Relics.ComboThresholdBonusMultiplier;
                if (ComboCount >= threshold1) return 1.5 + Relics.ComboThresholdBonusMultiplier;
                return 1.0;
            }
        }

        /// <summary>現在のプレイヤー・敵間の Chebyshev 距離 (惜しさメーター)。</summary>
        public int CurrentNearMissDistance => ChebyshevDistance(PlayerPosition, EnemyPosition);

        // MARK: - Start / Floor progression

        /// <summary>ゲーム開始。Swift: startGame(aiLevel:) のロジック部分 (音声/カウントダウン/計装は除く)。</summary>
        public void StartGame(int startFloor = 1, int? playerPos = null, int? enemyPos = null)
        {
            CurrentFloor = Math.Max(1, Math.Min(startFloor, GameConfig.MaxFloors));
            TurnCount = 0;
            Status = GameStatus.Playing;
            SkillUsageCount = 0;
            SkillUsedThisRun = false;
            PendingPlayerMove = null;
            IsWaitingForFirstMove = true;
            IsSkillActive = false;
            EnemyStoppedTurns = 0;
            ShieldActive = false;
            LastDefeatReason = null;
            LastDefeatSnapshot = null;
            ComboCount = 0;
            // #11 影の抜け道 (5aカタログ外だがフックとして実装)。Relics.None なら常に0のため実質no-op。
            _disappearForgivenessRemainingThisFloor = Relics.DisappearForgivenessPerFloor;
            // Phase 5c: ゲーム開始 (Floor1固定 or デバッグ開始階層) にはルート選択の余地がないため常にSafe。
            _routeOverride = RouteFloorOverride.Safe;
            _bossPatternTurnCounter = 0;
            _planSerial++; // 鬼の予告は新しい盤面で決め直す

            // 配置 (Swift: 1..9 の distinct。消失計算は配置後なので player/enemy は消えない)
            // #10 護りの起点: enemyPos が明示指定されていない場合のみ、Relics.MinStartDistance を
            // 満たす配置を保証する。Relics.MinStartDistance <= 0 (既定) のときは既存の
            // RandomPositionExcluding 経路のみを通り、乱数消費順を含めて既存挙動と完全に一致する。
            int p = playerPos ?? RandomPosition();
            int e;
            if (enemyPos.HasValue)
            {
                e = enemyPos.Value;
            }
            else if (Relics.MinStartDistance > 0)
            {
                e = RandomPositionSatisfyingDistance(p, Relics.MinStartDistance);
            }
            else
            {
                e = RandomPositionExcluding(p);
            }
            PlayerPosition = p;
            EnemyPosition = e;
            PendingPlayerMove = null;

            // Swift 順序踏襲 (GameViewModel.startGame): デイリーチャレンジの条件適用 (startFloor 上書き
            // 含む) を先に行い、特殊ルール/消失マスは「上書き後」の CurrentFloor で計算する。
            // 逆順だと StartFloor 条件付きチャレンジで霧/消失マスの発動階層がずれる (Phase 2.5 で発見・修正)。
            if (DailyChallengeMode) ApplyDailyChallengeConditions();

            CurrentSpecialRule = Floor.GetSpecialRule(CurrentFloor);
            UpdateDisappearedCells();
            EnsurePlayableLayout();
        }

        /// <summary>次階層へ。Swift: nextFloor() のロジック部分。100階層踏破で GameWon (階は 100 のまま進めない)。
        /// Phase 5c (§4): choice=Abyss のとき、この1階層限定で実効AIレベル+1段(Hard据え置き)と
        /// 特殊ルール1段階前倒しの両方を適用する (CurrentRouteChoice / 各derivedプロパティ経由で反映)。
        /// DailyChallengeMode 中は choice に関わらず常に Safe 扱い (公平性のため、レリックドラフトと同じ扱い)。
        /// 選択は「1階層限定」で、次の NextFloor 呼び出し時に (既定Safeへ、または新しい選択へ) 自動的に
        /// 差し替わる。既定引数のため既存呼び出し元 session.NextFloor() は無改修で動作する。</summary>
        public FloorAdvanceResult NextFloor(RouteChoice choice = RouteChoice.Safe)
        {
            // 最終階をクリアしたら、階を進めずに勝ち (記録が 101 階になるのを防ぐ。Swift 97b9aa4)
            if (CurrentFloor >= GameConfig.MaxFloors)
            {
                Status = GameStatus.Win;
                return FloorAdvanceResult.GameWon;
            }

            CurrentFloor += 1;
            TurnCount = 0;
            _routeOverride = DailyChallengeMode ? RouteFloorOverride.Safe : RouteFloorOverride.For(choice);
            _bossPatternTurnCounter = 0;
            _planSerial++; // 鬼の予告は新しい階の盤面で決め直す

            // 10階層ごとにスキル使用回数をリセット (Swift と同条件: floor % interval == 1)
            if (CurrentFloor % GameConfig.SkillResetInterval == 1)
            {
                SkillUsageCount = 0;
            }

            PendingPlayerMove = null;
            IsWaitingForFirstMove = true;
            IsSkillActive = false;
            EnemyStoppedTurns = 0;
            ShieldActive = false;
            LastDefeatReason = null;
            LastDefeatSnapshot = null;
            // 注意: comboCount は Swift の nextFloor でもリセットしない (階層跨ぎで継続)
            // #11 影の抜け道 (5aカタログ外だがフックとして実装)。Relics.None なら常に0のため実質no-op。
            _disappearForgivenessRemainingThisFloor = Relics.DisappearForgivenessPerFloor;

            CurrentSpecialRule = _routeOverride.ApplyToSpecialRule(Floor.GetSpecialRule(CurrentFloor));

            // 先に配置を決め、その 2 マスを避けてマスを消す。そのうえで「動けない配置」を作り直す (Swift: nextFloor、97b9aa4)。
            // 逆順 (前の階の位置のまま消してから新しい位置を抽選) だと、動ける先が 0 のマスに置かれて必ず時間切れになることがあった。
            int playerPos = RandomPosition();
            var enemyCandidates = Enumerable.Range(1, GameConfig.GridSize).Where(p => p != playerPos).ToList();
            if (Relics.MinStartDistance > 0)
            {
                // #10 護りの起点: 距離条件を満たす候補があればそこから抽選する (自分が中央だと満たすマスが無いので全体から)。
                var distant = enemyCandidates.Where(p => ChebyshevDistance(p, playerPos) >= Relics.MinStartDistance).ToList();
                if (distant.Count > 0) enemyCandidates = distant;
            }
            PlayerPosition = playerPos;
            EnemyPosition = enemyCandidates[_rng.NextInt(enemyCandidates.Count)];
            UpdateDisappearedCells();
            EnsurePlayableLayout();

            return FloorAdvanceResult.Advanced;
        }

        // MARK: - Turn resolution (Swift: onTurnDeadline)

        /// <summary>
        /// 1ターンを解決する。Swift の onTurnDeadline() を UI/音声/遅延なしで再現。
        /// 事前に PendingPlayerMove を SelectMove か直接代入で設定しておく。
        /// 未選択なら、序盤 (NoTimeoutFloorLimit 階まで) はその場で足踏み、それより上は時間切れで負け。
        /// 足踏みでも鬼は動き、衝突・吸収は普通に判定する。ターンは数えず、ダッシュの発動も残す (Swift: isGraceIdle、97b9aa4)。
        /// </summary>
        public TurnResult ResolveTurn()
        {
            if (Status != GameStatus.Playing) return TurnResult.Continued;

            bool isGraceIdle = PendingPlayerMove == null && CanStayThisFloor;
            if (PendingPlayerMove == null && !isGraceIdle)
            {
                return Defeat(DefeatReason.TimeOut,
                    DefeatSnapshot.ForTimeOut(PlayerPosition, EnemyPosition, DisappearedCells));
            }
            int next = PendingPlayerMove ?? PlayerPosition;

            // 足踏みは動ける先の検査をしない (その場は「動ける先」に入っていないため)
            var (isValid, shouldConsume) = isGraceIdle ? (true, false) : ValidateMove(PlayerPosition, next);
            if (!isValid)
            {
                return Defeat(DefeatReason.CaughtByEnemy);
            }

            // 斜め移動 (盗賊スキル) を実際に消費するターンかどうか。#1/#2 の統合点判定に使う。
            bool usedDiagonalSkillThisTurn = shouldConsume && Skill.Type == SkillType.Diagonal;

            if (shouldConsume && RemainingSkillUses > 0)
            {
                // #1 影の軽業: 斜め移動消費時のみ、Relics.ThiefDiagonalSkillSaveChance の確率でスキル残数を温存する。
                // Relics.None (=0.0) のときは `> 0` で短絡し _rng.NextDouble() を一切呼ばないため、
                // 消失マス抽選などで使う既存の _rng 消費シーケンスに影響しない (§2.3 末尾の注記どおり)。
                bool skillSaved = usedDiagonalSkillThisTurn
                    && Relics.ThiefDiagonalSkillSaveChance > 0
                    && _rng.NextDouble() < Relics.ThiefDiagonalSkillSaveChance;
                if (!skillSaved) SkillUsageCount++;
                SkillUsedThisRun = true; // 温存しても、スキルで動いたことに変わりはない
            }
            if (!isGraceIdle) IsSkillActive = false;

            if (DisappearedCells.Contains(next))
            {
                // #11 影の抜け道 (5aカタログ外だがフックとして実装): 1階層につき許された回数だけ、
                // 消失マスへの進入による敗北を無効化して継続する。Relics.None なら常に0のため既存挙動と同一。
                if (_disappearForgivenessRemainingThisFloor > 0)
                {
                    _disappearForgivenessRemainingThisFloor--;
                }
                else
                {
                    return Defeat(DefeatReason.CaughtByEnemy);
                }
            }

            // Phase 5c ③威圧パターン: TemporaryBossZone は DisappearedCells と独立した一時集合のため、
            // 消失マス救済系レリック (#11 影の抜け道 等) の対象にしない (§5.3の意図的な仕様決定)。
            // 鬼が動く前の位置で決まるので、ここで一度だけ取っておく (乱数は使わない)。負けた盤面の「助かったマス」にも使う。
            HashSet<int> bossZone = TemporaryBossZone;
            if (bossZone.Contains(next))
            {
                return Defeat(DefeatReason.CaughtByEnemy);
            }

            // 同時移動: 敵の次位置を「プレイヤー移動前」の位置を目標に計算
            int previousPlayer = PlayerPosition;
            int previousEnemy = EnemyPosition;
            int nextEnemy = EnemyPosition;
            // 鬼の動きがこのターンのプレイヤーの選び方で変わったか (#2 残像のヴェール)。負けた盤面の「助かったマス」に使う。
            bool enemyMoveDependedOnChoice = false;

            if (EnemyStoppedTurns > 0)
            {
                EnemyStoppedTurns -= 1; // 拘束中は移動しない
            }
            else
            {
                // 鬼の予告 (Swift 3b40404): 予告したとおりに動く。予告を決めたときと盤面が同じなら、
                // ここで新しく乱数を引かない。予告を一度も読んでいなければ、ここで決める (今までと同じ位置で引く)。
                nextEnemy = RefreshEnemyPlan(usedDiagonalSkillThisTurn);
                enemyMoveDependedOnChoice = !IsBossFloor && Relics.ThiefResidualVeil && usedDiagonalSkillThisTurn;
            }

            PlayerPosition = next;
            EnemyPosition = nextEnemy;
            PendingPlayerMove = null;

            // すれ違い (位置入れ替え) 判定
            bool isCrossing = (previousPlayer == nextEnemy && previousEnemy == next);
            bool isCollision = (PlayerPosition == EnemyPosition) || isCrossing;

            if (isCollision)
            {
                // 吸収の優先順位 (Fable指摘で修正): 10階ごとに回復する「更新可能スキル」(透明化/盾) を先に、
                // 1ラン1回きりの「レリックチャージ」(#5 不死鳥/#12 二段構えの盾) を最後の砦にする。
                // 旧順序 (レリック→スキル) では、#12 を取った魔法使いが、透明化で無償・コンボ無傷で吸収できた
                // 衝突で 1ラン限りのレリックを消費し更にコンボまで失う「取らない方がマシ」な逆転が起きていた。
                // Relics.None (Revive/GenericShield=0) のとき relic 分岐は skip されるため、透明化/盾の
                // 既存挙動 (Swift 正本と一致) は完全に不変。
                if (Skill.Type == SkillType.Invisible && RemainingSkillUses > 0)
                {
                    SkillUsageCount++; // 透明化: 衝突時に自動消費 (コンボ維持)
                    SkillUsedThisRun = true;
                }
                else if (Skill.Type == SkillType.Shield && ShieldActive)
                {
                    ShieldActive = false; // 盾ガード: 1回無効化
                    SkillUsageCount++;
                    SkillUsedThisRun = true;
                    ComboCount = 0;
                }
                else if (Relics.ReviveCharges > 0)
                {
                    Relics.ReviveCharges--; // #5 不死鳥の残り火: 敗北そのものを無効化
                }
                else if (Relics.GenericShieldCharges > 0)
                {
                    Relics.GenericShieldCharges--; // #12 二段構えの盾: 即席の盾
                    ComboCount = 0; // 既存の盾ガード(Shield)と同様、無効化時はコンボをリセットする
                }
                else
                {
                    // 別のマスを選んでいれば助かったか (Swift 998fd33: defeatSnapshot.safeCells / escapeExistedOnDefeat)
                    return Defeat(DefeatReason.CaughtByEnemy,
                        DefeatSnapshot.ForCaught(previousPlayer, next, previousEnemy, nextEnemy, DisappearedCells, bossZone,
                            safeCellsKnown: !enemyMoveDependedOnChoice, canStay: CanStayThisFloor));
                }
            }

            _planSerial++; // 鬼の予告は次のターンの盤面で決め直す (足踏みでも鬼は動いたので決め直す)

            // 足踏みのターンは数えない (逃げた回数だけがクリアに近づく)
            if (isGraceIdle) return TurnResult.Continued;

            TurnCount++;
            _bossPatternTurnCounter++; // Phase 5c: ボス階以外でも加算するが、非ボス階では未参照のため無害
            if (TurnCount >= MaxTurns) return TurnResult.FloorCleared;
            return TurnResult.Continued;
        }

        // MARK: - 鬼の予告 (Swift: GameViewModel.refreshEnemyPlan / plannedEnemyMove / enemyGaze、コミット 3b40404)
        //
        // 鬼の次の一手を盤面が変わったときに 1 回だけ決め、ターンの締め (ResolveTurn) ではそのとおりに動く。
        // 運の事故を無くし、負けを自分の読み違いにするため。
        // Swift は各 @Published の didSet で決め直すが、C# は「読まれたときにキーを比べて決め直す」遅延方式にする:
        //   - PlayerPosition などは public set で、テストや StartGame/NextFloor の途中でも書かれる。
        //     セッターで決めると、途中の (まだ揃っていない) 盤面で乱数を引いてしまう。
        //   - 予告を一度も読まない経路 (ヘッドレス sim・既存テスト) では、乱数を引く回数も順番も今までと同じになる。

        /// <summary>予告を決めたときの盤面 (何ターン目か・鬼・自分・消失マス・拘束中か・その呼び出しで使う AI)。
        /// これが変わらない限り予告は決め直さない (乱数を引き直さない)。</summary>
        private (int serial, int enemy, int player, int blockedMask, bool stopped, bool boss, int ai)? _enemyPlanKey;
        private int _plannedEnemyMove;

        /// <summary>ターンの通し番号。StartGame / NextFloor / ResolveTurn のたびに進め、予告の使い回しを「同じターンの中」に限る。
        /// これが無いと、拘束中 (予告を決めないターン) を挟んで前と同じ盤面に戻ったとき、古い予告を使い回して乱数を 1 回引かずに済ませてしまう
        /// (Swift は盤面が変わるたびに決め直すので、そうならない)。</summary>
        private int _planSerial;

        /// <summary>鬼が次のターンに動くマス (予告)。拘束中は今のマス。Swift: plannedEnemyMove</summary>
        public int PlannedEnemyMove => RefreshEnemyPlan(usedDiagonalSkillThisTurn: false);

        /// <summary>
        /// 鬼の目線 (次に動く向き)。動かないとき・霧で鬼が見えないとき・プレイ中でないときは null。Swift: enemyGaze。
        /// Swift の !showGameOverOverlay は、捕まった時点で Status が Lose になるので Status の判定で落ちる。
        /// 階層クリア後 (次の階の配置前) は次の一手が無いので出さない (Unity 独自)。
        /// </summary>
        public GazeDirection? EnemyGaze
        {
            get
            {
                if (!GameConfig.EnemyTelegraphEnabled) return null;
                if (Status != GameStatus.Playing) return null;
                if (TurnCount >= MaxTurns) return null;
                if (!IsCellVisible(EnemyPosition)) return null;
                return GazeDirections.From(EnemyPosition, PlannedEnemyMove);
            }
        }

        /// <summary>鬼の次の一手を、盤面が変わったときだけ決め直して返す。Swift: refreshEnemyPlan()。</summary>
        /// <param name="usedDiagonalSkillThisTurn">このターン斜め移動を消費したか (ResolveTurn だけが知る)。
        /// #2 残像のヴェールはこれで AI が Easy に変わるため、キーが変わって決め直しになり、そのターンだけ予告と違う動きになりうる
        /// (レリックの効果を保つための意図的な差。unity/PARITY_GAPS.md A 表)。</param>
        private int RefreshEnemyPlan(bool usedDiagonalSkillThisTurn)
        {
            bool stopped = EnemyStoppedTurns > 0;
            bool boss = IsBossFloor;
            int ai = boss ? (int)CurrentBossPattern : (int)EnemyAILevelForThisTurn(usedDiagonalSkillThisTurn);
            var key = (_planSerial, EnemyPosition, PlayerPosition, BlockedMask(DisappearedCells), stopped, boss, ai);
            if (_enemyPlanKey.HasValue && _enemyPlanKey.Value.Equals(key)) return _plannedEnemyMove;

            _enemyPlanKey = key;
            if (stopped)
            {
                _plannedEnemyMove = EnemyPosition;
            }
            else if (boss)
            {
                // Phase 5c §5.3: ボス階は effective (Floor.GetEffectiveAILevel) を経由せず
                // CalculateBossMove を経由する。そのため #9 幻惑の粉 / #2 残像のヴェール
                // (どちらも EnemyAILevelForThisTurn の書き換えが前提) はボス階では自然に no-op になる
                // (意図的な仕様決定。ボスの読み合いをレリックで無力化させない)。
                _plannedEnemyMove = _ai.CalculateBossMove(EnemyPosition, PlayerPosition, CurrentBossPattern,
                    _bossPatternTurnCounter, DisappearedCells);
            }
            else
            {
                _plannedEnemyMove = _ai.CalculateNextMove(EnemyPosition, PlayerPosition, (AILevel)ai, DisappearedCells);
            }
            return _plannedEnemyMove;
        }

        /// <summary>通常階でこのターンの鬼が使う AI。ルート (深淵) とレリックを反映する。</summary>
        private AILevel EnemyAILevelForThisTurn(bool usedDiagonalSkillThisTurn)
        {
            AILevel effective = _routeOverride.ApplyToEffectiveAILevel(Floor.GetEffectiveAILevel(CurrentFloor, SelectedAILevel));

            // #2 残像のヴェール: 斜め移動を消費したターンは、敵の移動をEasy相当に強制する。
            // #9 幻惑の粉 (5aカタログ外だがフックとして実装): 実効AIがHardのときのみNormalへ格下げ
            // (表示上の effective 自体は書き換えない)。両方満たす場合はヴェールを優先する。
            if (Relics.ThiefResidualVeil && usedDiagonalSkillThisTurn) return AILevel.Easy;
            if (Relics.NeutralizeHardPrediction && effective == AILevel.Hard) return AILevel.Normal;
            return effective;
        }

        /// <summary>消失マスの集合をビット列にする (中身で比べるため。DisappearedCells は毎回作り直される)。</summary>
        private static int BlockedMask(HashSet<int> cells)
        {
            int mask = 0;
            foreach (int c in cells) mask |= 1 << c;
            return mask;
        }

        private TurnResult Defeat(DefeatReason reason, DefeatSnapshot snapshot = null)
        {
            LastDefeatReason = reason;
            LastDefeatSnapshot = snapshot;
            Status = GameStatus.Lose;
            return TurnResult.Defeated;
        }

        // MARK: - Move validation & availability

        /// <summary>スキルを考慮した移動の有効性。Swift: validateMove(from:to:)</summary>
        public (bool isValid, bool shouldConsume) ValidateMove(int from, int to)
        {
            bool isValid = false;
            bool shouldConsume = false;

            if (IsSkillActive)
            {
                switch (Skill.Type)
                {
                    case SkillType.Dash:
                        // ダッシュ発動中も通常1マス移動を許可し (Diagonal と同じ扱い)、ダッシュ移動時のみ
                        // チャージ消費する。旧実装は Dash のみ有効で、通常移動を選ぶと invalid→即死、
                        // 中央マス(5)はダッシュ先が全て盤外で確定死だった (オーナー判断: ダッシュ中も通常移動OK)。
                        bool isDashMove = GameEngine.IsValidDashMove(from, to);
                        bool isNormalDash = GameEngine.IsValidMove(from, to);
                        isValid = isDashMove || isNormalDash;
                        shouldConsume = isDashMove;
                        break;
                    case SkillType.Diagonal:
                        bool isDiag = GameEngine.IsValidDiagonalMove(from, to);
                        bool isNorm = GameEngine.IsValidMove(from, to);
                        isValid = isDiag || isNorm;
                        shouldConsume = isDiag;
                        break;
                    default:
                        isValid = GameEngine.IsValidMove(from, to);
                        break;
                }
            }
            else if (Skill.Type == SkillType.Diagonal && RemainingSkillUses > 0)
            {
                bool isDiag = GameEngine.IsValidDiagonalMove(from, to);
                bool isNorm = GameEngine.IsValidMove(from, to);
                isValid = isDiag || isNorm;
                shouldConsume = isDiag;
            }
            else if (Skill.Type == SkillType.Diagonal)
            {
                isValid = GameEngine.IsValidMove(from, to);
            }
            else
            {
                isValid = GameEngine.IsValidMove(from, to);
            }

            return (isValid, shouldConsume);
        }

        /// <summary>移動可能マス (現在位置と消失マスを除外)。Swift: getAvailableMoves()</summary>
        public List<int> GetAvailableMoves()
        {
            var moves = new List<int>();
            moves.AddRange(GameEngine.GetAvailableMoves(PlayerPosition));

            if (IsSkillActive)
            {
                if (Skill.Type == SkillType.Dash) moves.AddRange(GetDashMoves(PlayerPosition));
                else if (Skill.Type == SkillType.Diagonal) moves.AddRange(GetDiagonalMoves(PlayerPosition));
            }
            else if (Skill.Type == SkillType.Diagonal && RemainingSkillUses > 0)
            {
                moves.AddRange(GetDiagonalMoves(PlayerPosition));
            }

            // Phase 5c: ③威圧パターンの一時ゾーンも消失マスと同様に選択不可にする (§5.3)。
            var bossZone = TemporaryBossZone;
            return new HashSet<int>(moves)
                .Where(p => !DisappearedCells.Contains(p) && !bossZone.Contains(p) && p != PlayerPosition)
                .ToList();
        }

        private List<int> GetDashMoves(int position)
        {
            var moves = new List<int>();
            int row = GameConfig.RowFromPosition(position);
            int col = GameConfig.ColumnFromPosition(position);

            if (row >= 2) moves.Add(GameConfig.PositionFromRowColumn(row - 2, col));                       // 上2
            if (row <= GameConfig.GridRows - 3) moves.Add(GameConfig.PositionFromRowColumn(row + 2, col)); // 下2
            if (col >= 2) moves.Add(GameConfig.PositionFromRowColumn(row, col - 2));                       // 左2
            if (col <= GameConfig.GridColumns - 3) moves.Add(GameConfig.PositionFromRowColumn(row, col + 2)); // 右2

            return moves;
        }

        private List<int> GetDiagonalMoves(int position)
        {
            var moves = new List<int>();
            int row = GameConfig.RowFromPosition(position);
            int col = GameConfig.ColumnFromPosition(position);

            if (row > 0 && col > 0) moves.Add(GameConfig.PositionFromRowColumn(row - 1, col - 1));                                   // 左上
            if (row > 0 && col < GameConfig.GridColumns - 1) moves.Add(GameConfig.PositionFromRowColumn(row - 1, col + 1));          // 右上
            if (row < GameConfig.GridRows - 1 && col > 0) moves.Add(GameConfig.PositionFromRowColumn(row + 1, col - 1));             // 左下
            if (row < GameConfig.GridRows - 1 && col < GameConfig.GridColumns - 1) moves.Add(GameConfig.PositionFromRowColumn(row + 1, col + 1)); // 右下

            return moves;
        }

        /// <summary>移動先を予約 + コンボ更新。Swift: selectMove(to:) (タイミング grade は外部から渡す)。
        /// 同じターンの選び直しでは行き先だけ変え、コンボは数えない (連打で増えるのを防ぐ。Swift 97b9aa4 の isFirstSelectionThisTurn)。</summary>
        public bool SelectMove(int position, TimingGrade grade)
        {
            if (Status != GameStatus.Playing) return false;
            var available = GetAvailableMoves();
            if (!available.Contains(position)) return false;
            if (DisappearedCells.Contains(position)) return false;
            if (TemporaryBossZone.Contains(position)) return false; // Phase 5c ③威圧パターン (§5.3)

            bool isFirstSelectionThisTurn = PendingPlayerMove == null; // ターンの解決・階の始まりで null に戻る
            PendingPlayerMove = position;
            IsWaitingForFirstMove = false;
            if (!isFirstSelectionThisTurn) return true;

            if (grade == TimingGrade.Just || grade == TimingGrade.Good)
            {
                ComboCount++;
            }
            else if (ComboCount > 0 && Relics.ComboMissShieldCharges > 0)
            {
                // #6 コンボの守り (5aカタログ外だがフックとして実装、Tier2): Missでもコンボを維持する。
                // ComboCount>0 を条件に加える (Fable指摘): コンボが無い場面で Miss しても、守る対象が
                // 無いのに1ラン1回のチャージを無駄消費していた (結果は未所持時と同じ0)。
                Relics.ComboMissShieldCharges--;
            }
            else
            {
                ComboCount = 0;
            }
            return true;
        }

        // MARK: - Skill actions

        /// <summary>スキル発動。Swift: activateSkill()</summary>
        public void ActivateSkill()
        {
            if (Status != GameStatus.Playing) return;
            if (RemainingSkillUses <= 0) return;

            switch (Skill.Type)
            {
                case SkillType.Dash:
                    IsSkillActive = true;
                    break;
                case SkillType.Shield:
                    ShieldActive = true;
                    ComboCount = 0;
                    break;
                // diagonal(常時) / invisible(自動) / bind(BindEnemy) は no-op
            }
        }

        /// <summary>今 BindEnemy を呼んだら拘束できるか (エルフは残り回数、ほかのキャラは #17 心話の絆のチャージ)。</summary>
        public bool CanBindEnemy => Skill.Type == SkillType.Bind ? RemainingSkillUses > 0 : Relics.PseudoBindCharges > 0;

        /// <summary>敵を拘束。Swift: bindEnemy()
        /// #17 心話の絆: 拘束スキルを持たないキャラでも、レリックの専用チャージ分だけ疑似的に拘束できる
        /// (キャラのスキル残数(SkillUsageCount)は消費しない、専用チャージのみ減らす)。</summary>
        public void BindEnemy()
        {
            if (Status != GameStatus.Playing || !CanBindEnemy) return;

            EnemyStoppedTurns = GameConfig.BindDurationTurns;
            if (Skill.Type == SkillType.Bind)
            {
                SkillUsageCount++;
                SkillUsedThisRun = true;
            }
            else
            {
                Relics.PseudoBindCharges--;
            }
        }

        // MARK: - Special rules

        private void UpdateDisappearedCells()
        {
            if (CurrentSpecialRule == SpecialRule.Disappear || CurrentSpecialRule == SpecialRule.FogDisappear)
            {
                int count = GetNumberOfDisappearingCells(CurrentFloor);
                var available = new List<int>();
                for (int i = 1; i <= GameConfig.GridSize; i++)
                {
                    if (i != PlayerPosition && i != EnemyPosition) available.Add(i);
                }

                var disappeared = new HashSet<int>();
                int toDisappear = Math.Min(count, available.Count);
                for (int i = 0; i < toDisappear; i++)
                {
                    if (available.Count == 0) break;
                    int idx = _rng.NextInt(available.Count);
                    disappeared.Add(available[idx]);
                    available.RemoveAt(idx);
                }
                DisappearedCells = disappeared;
            }
            else
            {
                DisappearedCells = new HashSet<int>();
            }
        }

        /// <summary>マス消失で、プレイヤーの動ける先が MinLegalMovesAtSpawn 未満なら消すマスを選び直す。
        /// それでも足りなければ、プレイヤーの隣の消失マスを戻す。Swift: ensurePlayableLayout() (97b9aa4)。
        /// 動ける先は上下左右で消えていないマスで、鬼が居るマスも数える。2 つ以上あれば、鬼の居ない逃げ場が必ず 1 つは残る
        /// (前の「逃げ場を 1 つ予約する」守りはこれに含まれるので外した)。</summary>
        private void EnsurePlayableLayout()
        {
            if (DisappearedCells.Count == 0) return;

            int attempts = 0;
            while (LegalMoveCountAtSpawn() < GameConfig.MinLegalMovesAtSpawn && attempts < GameConfig.PlayableLayoutMaxRerolls)
            {
                UpdateDisappearedCells();
                attempts++;
            }
            if (LegalMoveCountAtSpawn() < GameConfig.MinLegalMovesAtSpawn)
            {
                foreach (int neighbor in GameEngine.GetAvailableMoves(PlayerPosition)) DisappearedCells.Remove(neighbor);
            }
        }

        /// <summary>上下左右で消えていないマスの数 (スキルの移動は数えない)。Swift: ensurePlayableLayout 内の legalMoveCount()</summary>
        private int LegalMoveCountAtSpawn() =>
            GameEngine.GetAvailableMoves(PlayerPosition).Count(p => !DisappearedCells.Contains(p));

        /// <summary>階層に応じた消失マス数 (段階的)。Swift: getNumberOfDisappearingCells(for:)
        /// #7 地固めの護符: Relics.DisappearCellReduction を減算する (0未満は0にクランプ)。</summary>
        private int GetNumberOfDisappearingCells(int floor)
        {
            int baseCount = 1;
            foreach (var stage in GameConfig.DisappearCellStages)
            {
                if (floor >= stage.Floor)
                {
                    baseCount = stage.Count;
                    break;
                }
            }
            return Math.Max(0, baseCount - Relics.DisappearCellReduction);
        }

        /// <summary>霧マップ: プレイヤーから見えるマスか。Swift: isCellVisible(_:)
        /// #8 灯火の指輪: Relics.FogVisibilityRadiusBonus を視界半径 (既定1) に加算する。</summary>
        public bool IsCellVisible(int position)
        {
            if (DisappearedCells.Contains(position)) return true; // 消失マスは常に見える

            if (CurrentSpecialRule == SpecialRule.Fog || CurrentSpecialRule == SpecialRule.FogDisappear)
            {
                int playerRow = GameConfig.RowFromPosition(PlayerPosition);
                int playerCol = GameConfig.ColumnFromPosition(PlayerPosition);
                int cellRow = GameConfig.RowFromPosition(position);
                int cellCol = GameConfig.ColumnFromPosition(position);
                int radius = 1 + Relics.FogVisibilityRadiusBonus;
                return Math.Abs(cellRow - playerRow) <= radius && Math.Abs(cellCol - playerCol) <= radius;
            }
            return true;
        }

        public bool IsCellDisappeared(int position) => DisappearedCells.Contains(position);

        // MARK: - Helpers

        /// <summary>3x3 グリッド上の Chebyshev 距離 (隣接=1)。Swift: chebyshevDistance(from:to:)</summary>
        public static int ChebyshevDistance(int a, int b)
        {
            int rowA = GameConfig.RowFromPosition(a);
            int colA = GameConfig.ColumnFromPosition(a);
            int rowB = GameConfig.RowFromPosition(b);
            int colB = GameConfig.ColumnFromPosition(b);
            return Math.Max(Math.Abs(rowA - rowB), Math.Abs(colA - colB));
        }

        /// <summary>デイリーチャレンジ条件の適用。Swift: applyDailyChallengeConditions()</summary>
        public void ApplyDailyChallengeConditions()
        {
            foreach (var condition in DailyChallengeConditions)
            {
                switch (condition.Kind)
                {
                    case ChallengeConditionKind.CharacterLock:
                        break; // キャラは View 側でロック
                    case ChallengeConditionKind.NoSkillAllowed:
                        SkillUsageCount = Skill.MaxUsage; // 使い切り状態に
                        break;
                    case ChallengeConditionKind.ForcedAI:
                        SelectedAILevel = condition.AILevel;
                        break;
                    case ChallengeConditionKind.StartFloor:
                        CurrentFloor = Math.Max(1, Math.Min(condition.Floor, GameConfig.MaxFloors));
                        break;
                }
            }
        }

        private int RandomPosition() => _rng.NextInt(GameConfig.GridSize) + 1; // 1..9

        /// <summary>#10 護りの起点: reference から Chebyshev距離 minDistance 以上のマスを抽選する。
        /// 満たすマスが存在しない場合 (3x3では起こり得ないが安全側) は既存の RandomPositionExcluding にフォールバックする。</summary>
        private int RandomPositionSatisfyingDistance(int reference, int minDistance)
        {
            var candidates = new List<int>();
            for (int i = 1; i <= GameConfig.GridSize; i++)
            {
                if (i != reference && ChebyshevDistance(i, reference) >= minDistance) candidates.Add(i);
            }
            if (candidates.Count == 0) return RandomPositionExcluding(reference);
            return candidates[_rng.NextInt(candidates.Count)];
        }

        private int RandomPositionExcluding(int exclude)
        {
            int p;
            int guard = 0;
            do { p = RandomPosition(); } while (p == exclude && ++guard < 100);
            return p;
        }
    }
}
