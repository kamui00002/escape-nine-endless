// PlayerState.cs
// Swift 正本からの忠実移植: ViewModels/PlayerViewModel.swift (+ AudioManager.swift の音量系 /
// HomeView.swift の @AppStorage / StoreKitService.swift の購入永続化)。
//
// キー名は Swift の UserDefaults キーをそのまま踏襲する (将来 iOS 版とのセーブ互換・
// 移行スクリプトを書きやすくするため)。
// PlayerPrefs は配列を保存できないため、unlockedCharacters / purchasedProductIDs は
// カンマ区切り文字列にシリアライズする (rawValue に ',' は含まれない前提)。
//
// Swift 同様「明示的 Save()」方式: プロパティ変更はメモリ上のみで、Save() 呼び出しで
// PlayerPrefs へ書き込む (PlayerViewModel.saveData() 相当)。

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using EscapeNine.Core;
using EscapeNine.Runtime.Stage; // StageQualityTier / StageQuality.PlatformDefault (Phase 4.5 W5)

namespace EscapeNine.Runtime
{
    public sealed class PlayerState
    {
        // MARK: - UserDefaults Keys (Swift: PlayerViewModel / AudioManager / @AppStorage を踏襲)
        private const string HighestFloorKey = "highestFloor";
        private const string UnlockedCharactersKey = "unlockedCharacters";
        private const string SelectedCharacterKey = "selectedCharacter";
        private const string AdRemovedKey = "adRemoved";
        private const string AdGamesPlayedCountKey = "adGamesPlayedCount"; // Swift: AdMobService.gamesPlayedKey (97b9aa4)
        private const string BgmVolumeKey = "bgmVolume";
        private const string SeVolumeKey = "seVolume"; // Swift: PlayerViewModel は "seVolume" (AudioManager 側の "sfxVolume" とは別キーだった負債を PlayerViewModel 側に統一)
        private const string IsBgmEnabledKey = "isBGMEnabled";
        private const string IsSfxEnabledKey = "isSFXEnabled";
        private const string HasSeenTutorialKey = "hasSeenTutorial";
        private const string HasSeenTutorialV11Key = "hasSeenTutorialV1_1";
        private const string HasPlayedFirstGameKey = "hasPlayedFirstGame"; // Swift: HomeView / GameView の @AppStorage (97b9aa4)
        private const string DidRequestReviewAfterBestKey = "didRequestReviewAfterBest"; // Swift: Constants.didRequestReviewKey (998fd33)
        // Phase 5c: レリック解放時の一度きりの説明オーバーレイ (RELIC_COHERENCE_AUDIT.md §4)。
        // Swift正本には対応なし (Unity固有拡張)。
        private const string HasSeenRelicIntroKey = "hasSeenRelicIntro";
        private const string OneTapRetryEnabledKey = "oneTapRetryEnabled";
        private const string HapticsEnabledKey = "hapticsEnabled"; // Swift: HapticsHelper.storageKey
        private const string ReduceMotionEnabledKey = "reduceMotionEnabled"; // Phase 4 (juice): Swift 正本に対応キー無し。Unity 独自の演出軽減設定
        private const string StageQualityTierKey = "stageQualityTier"; // Phase 4.5 W5: Swift 正本に対応キー無し。演出品質ティア (StageQualityTier の int ordinal)
        private const string PurchasedProductsKey = "purchasedProductIDs"; // Swift は Keychain 保存。Unity は PlayerPrefs (Phase 3 で StoreKit/IAP 導入時にセキュア化を検討)
        private const string AILevelKey = "aiLevel"; // Swift は非永続 (GameView の @State)。Unity では画面間受け渡しのため永続化 (意図的差分)

        // Phase 5b: メタ進行 (残光)。Swift正本には対応なし (Unity固有拡張、
        // docs/unity-phase5-roguelike-design.md §3.3)。既存キーと同じ「CSV文字列 + 明示的Save()」方式。
        private const string MetaCurrencyKey = "metaCurrency";
        private const string UnlockedRelicIdsKey = "unlockedRelicIds";
        private const string UnlockedCosmeticIdsKey = "unlockedCosmeticIds";
        private const string StarterPerkRelicIdKey = "starterPerkRelicId";
        private const string LifetimeRelicsCollectedKey = "lifetimeRelicsCollected";

        // Debug 系 (Swift: #if DEBUG の debug* プロパティ。Unity では Editor / Development Build から使う)
        private const string DebugStartFloorKey = "debugStartFloor";
        private const string DebugAILevelKey = "debugAILevel";
        private const string DebugUnlockAllCharactersKey = "debugUnlockAllCharacters";
        private const string DebugBPMOverrideKey = "debugBPMOverride";
        private const string DebugTurnCountdownBeatsKey = "debugTurnCountdownBeats";
        private const string DebugSkipStartCountdownKey = "debugSkipStartCountdown";

        // MARK: - Product IDs (Swift: StoreKitService.ProductID)
        public const string ProductWizard = "com.escapenine.endless.character.wizard";
        public const string ProductElf = "com.escapenine.endless.character.elf";
        public const string ProductKnight = "com.escapenine.endless.character.knight";
        public const string ProductRemoveAds = "com.escapenine.endless.removeads";

        // MARK: - Properties (Swift: @Published 相当。全て読み書き可、永続化は Save())

        /// <summary>最高到達階層。「クリア済み階層」の正でもある (Swift に別キーは存在しない)。</summary>
        public int HighestFloor { get; set; }

        public List<CharacterType> UnlockedCharacters { get; set; } = new List<CharacterType> { CharacterType.Hero };

        public CharacterType SelectedCharacter { get; set; } = CharacterType.Hero;

        public bool AdRemoved { get; set; }

        /// <summary>終わったゲームの回数 (全画面広告の頻度に使う)。Swift と同じく広告削除済みでも数える。</summary>
        public int AdGamesPlayedCount { get; private set; }

        /// <summary>BGM 音量 0..1。デフォルトは GameConfig.DefaultVolume (Swift: Constants.defaultVolume)。</summary>
        public float BgmVolume { get; set; } = (float)GameConfig.DefaultVolume;

        /// <summary>効果音音量 0..1。</summary>
        public float SfxVolume { get; set; } = (float)GameConfig.DefaultVolume;

        public bool IsBgmEnabled { get; set; } = true;
        public bool IsSfxEnabled { get; set; } = true;

        public bool HasSeenTutorial { get; set; }
        public bool HasSeenTutorialV11 { get; set; }

        /// <summary>1 回でもゲームを始めたか。GameController.StartNewRun が立てる。Swift: hasPlayedFirstGame</summary>
        public bool HasPlayedFirstGame { get; set; }

        /// <summary>自己ベスト直後のレビュー依頼を、実際に頼んだか (1 度きり)。ReviewPrompter が立てる。Swift: didRequestReviewAfterBest</summary>
        public bool DidRequestReviewAfterBest { get; set; }

        /// <summary>
        /// レリック解放時 (階層10クリア後の初回ドラフト直前) の一度きりの説明オーバーレイを
        /// 既に見たか。RELIC_COHERENCE_AUDIT.md §4「レリック自体を階層10クリア後に解放」の
        /// UX 要件。Swift正本には対応なし (Unity固有拡張)。
        /// </summary>
        public bool HasSeenRelicIntro { get; set; }

        public bool OneTapRetryEnabled { get; set; } = true;
        public bool HapticsEnabled { get; set; } = true;

        /// <summary>Phase 4 (juice) の演出軽減設定。true でパンチ/シェイク/破片/ビートパルス等を抑制する。</summary>
        public bool ReduceMotionEnabled { get; set; }

        /// <summary>
        /// Phase 4.5 W5 の演出品質ティア (Bloom / パーティクル / RT フォーマットを一括制御。
        /// 適用ロジックは Stage/StageQuality.cs)。既定はプラットフォーム別 (デスクトップ=High / モバイル=Medium)。
        /// </summary>
        public StageQualityTier StageQualityTier { get; set; } = StageQuality.PlatformDefault;

        /// <summary>選択中の AI 難易度 (Home/Game 画面間の受け渡し用)。</summary>
        public AILevel SelectedAILevel { get; set; } = AILevel.Easy;

        /// <summary>購入済み商品 ID (広告削除含む)。Phase 3 で StoreKit/IAP 検証と接続する。</summary>
        public HashSet<string> PurchasedProducts { get; set; } = new HashSet<string>();

        // --- Phase 5b: メタ進行 (残光、§3.3) ---
        // Swift正本には対応なし (Unity固有拡張)。Phase 5c で MetaShopScreen (消費導線: レリック解放
        // TryUnlockRelic() / スターターパーク装備 SetStarterPerk()) を追加した。コスメティック購入・
        // レリックプール拡張・6人目キャラは §3.2 の表のうち引き続き未実装 (MetaShopScreen.cs 冒頭コメント参照、
        // RelicDraftService 等 Core 側の変更が必要になる可能性が高くスコープ外)。

        /// <summary>残光 (メタ進行通貨) の残高。</summary>
        public int MetaCurrency { get; set; }

        /// <summary>ドラフトプールに解放済みのレリックID (Phase 5c: TryUnlockRelic() で追加。
        /// 現状の唯一の消費先はスターターパーク装備可否の判定 — ドラフト自体 (RelicDraftService) は
        /// Core 側で常に RelicCatalog.All 全種を対象にしており、本リストを参照しない)。</summary>
        public List<string> UnlockedRelicIds { get; set; } = new List<string>();

        /// <summary>解放済みコスメティックID (Phase 5c 以降で消費予定、現状は永続化のみ)。</summary>
        public List<string> UnlockedCosmeticIds { get; set; } = new List<string>();

        /// <summary>現在装備中のスターターパーク (Rare未満のレリックのみ対象、§3.2)。未装備は null。</summary>
        public string StarterPerkRelicId { get; set; }

        /// <summary>累計レリック取得数 (将来の実績候補、§8参照)。</summary>
        public int LifetimeRelicsCollected { get; set; }

        // Debug (Swift: #if DEBUG。Unity では常時読み書き可能だがデバッグ UI からのみ触る想定)
        public int DebugStartFloor { get; set; } = 1;
        public AILevel DebugAILevel { get; set; } = AILevel.Normal;
        public bool DebugUnlockAllCharacters { get; set; }
        public float DebugBPMOverride { get; set; } // 0 = フロア曲線を使用
        public int DebugTurnCountdownBeats { get; set; } = GameConfig.TurnCountdownBeats;
        public bool DebugSkipStartCountdown { get; set; }

        // MARK: - Initialization

        public PlayerState()
        {
            Load();
        }

        /// <summary>他所が PlayerPrefs を更新した後の再読込。Swift: PlayerViewModel.reload()</summary>
        public void Reload() => Load();

        // MARK: - Persistence

        private void Load()
        {
            // 1.2.6 までは 100 階クリアが 101 で保存されたので、100 に丸める
            HighestFloor = Mathf.Min(PlayerPrefs.GetInt(HighestFloorKey, 0), GameConfig.MaxFloors);

            // unlockedCharacters: 未知の rawValue は読み飛ばす (Swift の compactMap 相当)
            string unlockedRaw = PlayerPrefs.GetString(UnlockedCharactersKey, "");
            if (!string.IsNullOrEmpty(unlockedRaw))
            {
                var parsed = new List<CharacterType>();
                foreach (var token in unlockedRaw.Split(','))
                {
                    if (TryParseCharacter(token, out var c) && !parsed.Contains(c)) parsed.Add(c);
                }
                if (parsed.Count > 0) UnlockedCharacters = parsed;
            }

            if (TryParseCharacter(PlayerPrefs.GetString(SelectedCharacterKey, ""), out var selected))
            {
                SelectedCharacter = selected;
            }

            AdRemoved = GetBool(AdRemovedKey, false);
            AdGamesPlayedCount = Mathf.Max(0, PlayerPrefs.GetInt(AdGamesPlayedCountKey, 0));
            BgmVolume = PlayerPrefs.GetFloat(BgmVolumeKey, (float)GameConfig.DefaultVolume);
            SfxVolume = PlayerPrefs.GetFloat(SeVolumeKey, (float)GameConfig.DefaultVolume);
            IsBgmEnabled = GetBool(IsBgmEnabledKey, true);
            IsSfxEnabled = GetBool(IsSfxEnabledKey, true);
            HasSeenTutorial = GetBool(HasSeenTutorialKey, false);
            HasSeenTutorialV11 = GetBool(HasSeenTutorialV11Key, false);
            HasPlayedFirstGame = GetBool(HasPlayedFirstGameKey, false);
            DidRequestReviewAfterBest = GetBool(DidRequestReviewAfterBestKey, false);
            HasSeenRelicIntro = GetBool(HasSeenRelicIntroKey, false);
            OneTapRetryEnabled = GetBool(OneTapRetryEnabledKey, true);
            HapticsEnabled = GetBool(HapticsEnabledKey, true);
            ReduceMotionEnabled = GetBool(ReduceMotionEnabledKey, false);
            // 範囲外の保存値 (将来のティア削除・改変セーブ) はプラットフォーム既定へフォールバック
            int qualityRaw = PlayerPrefs.GetInt(StageQualityTierKey, (int)StageQuality.PlatformDefault);
            StageQualityTier = qualityRaw >= (int)StageQualityTier.High && qualityRaw <= (int)StageQualityTier.Low
                ? (StageQualityTier)qualityRaw
                : StageQuality.PlatformDefault;
            SelectedAILevel = ParseAILevel(PlayerPrefs.GetString(AILevelKey, "Easy"), AILevel.Easy);

            string purchasedRaw = PlayerPrefs.GetString(PurchasedProductsKey, "");
            PurchasedProducts = string.IsNullOrEmpty(purchasedRaw)
                ? new HashSet<string>()
                : new HashSet<string>(purchasedRaw.Split(',').Where(s => !string.IsNullOrEmpty(s)));

            // Phase 5b: メタ進行 (残光、§3.3)
            MetaCurrency = PlayerPrefs.GetInt(MetaCurrencyKey, 0);
            UnlockedRelicIds = SplitCsv(PlayerPrefs.GetString(UnlockedRelicIdsKey, ""));
            UnlockedCosmeticIds = SplitCsv(PlayerPrefs.GetString(UnlockedCosmeticIdsKey, ""));
            string starterPerkRaw = PlayerPrefs.GetString(StarterPerkRelicIdKey, "");
            StarterPerkRelicId = string.IsNullOrEmpty(starterPerkRaw) ? null : starterPerkRaw;
            LifetimeRelicsCollected = PlayerPrefs.GetInt(LifetimeRelicsCollectedKey, 0);

            // Debug (Swift: #if DEBUG の対称。リリースビルドでは端末に残った旧 PlayerPrefs 値や
            // 外部からの改変を読み込ませず、常にデフォルト(無効)値にする)
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Swift 同様、0 はデフォルトへフォールバック
            DebugStartFloor = PlayerPrefs.GetInt(DebugStartFloorKey, 1);
            if (DebugStartFloor == 0) DebugStartFloor = 1;
            DebugAILevel = ParseAILevel(PlayerPrefs.GetString(DebugAILevelKey, "Normal"), AILevel.Normal);
            DebugUnlockAllCharacters = GetBool(DebugUnlockAllCharactersKey, false);
            DebugBPMOverride = PlayerPrefs.GetFloat(DebugBPMOverrideKey, 0f);
            DebugTurnCountdownBeats = PlayerPrefs.GetInt(DebugTurnCountdownBeatsKey, GameConfig.TurnCountdownBeats);
            if (DebugTurnCountdownBeats == 0) DebugTurnCountdownBeats = GameConfig.TurnCountdownBeats;
            DebugSkipStartCountdown = GetBool(DebugSkipStartCountdownKey, false);

            // 全キャラアンロックデバッグ (Swift: loadData 末尾と同じ)
            if (DebugUnlockAllCharacters)
            {
                UnlockedCharacters = new List<CharacterType>
                {
                    CharacterType.Hero, CharacterType.Thief, CharacterType.Wizard, CharacterType.Elf, CharacterType.Knight
                };
            }
#else
            DebugStartFloor = 1;
            DebugAILevel = AILevel.Normal;
            DebugUnlockAllCharacters = false;
            DebugBPMOverride = 0f;
            DebugTurnCountdownBeats = GameConfig.TurnCountdownBeats;
            DebugSkipStartCountdown = false;
#endif
        }

        /// <summary>全プロパティを PlayerPrefs へ書き込む。Swift: PlayerViewModel.saveData()</summary>
        public void Save()
        {
            PlayerPrefs.SetInt(HighestFloorKey, HighestFloor);
            PlayerPrefs.SetString(UnlockedCharactersKey, string.Join(",", UnlockedCharacters.Select(c => c.RawValue())));
            PlayerPrefs.SetString(SelectedCharacterKey, SelectedCharacter.RawValue());
            SetBool(AdRemovedKey, AdRemoved);
            PlayerPrefs.SetInt(AdGamesPlayedCountKey, AdGamesPlayedCount);
            PlayerPrefs.SetFloat(BgmVolumeKey, BgmVolume);
            PlayerPrefs.SetFloat(SeVolumeKey, SfxVolume);
            SetBool(IsBgmEnabledKey, IsBgmEnabled);
            SetBool(IsSfxEnabledKey, IsSfxEnabled);
            SetBool(HasSeenTutorialKey, HasSeenTutorial);
            SetBool(HasSeenTutorialV11Key, HasSeenTutorialV11);
            SetBool(HasPlayedFirstGameKey, HasPlayedFirstGame);
            SetBool(DidRequestReviewAfterBestKey, DidRequestReviewAfterBest);
            SetBool(HasSeenRelicIntroKey, HasSeenRelicIntro);
            SetBool(OneTapRetryEnabledKey, OneTapRetryEnabled);
            SetBool(HapticsEnabledKey, HapticsEnabled);
            SetBool(ReduceMotionEnabledKey, ReduceMotionEnabled);
            PlayerPrefs.SetInt(StageQualityTierKey, (int)StageQualityTier);
            PlayerPrefs.SetString(AILevelKey, SelectedAILevel.RawValue());
            PlayerPrefs.SetString(PurchasedProductsKey, string.Join(",", PurchasedProducts));

            // Phase 5b: メタ進行 (残光、§3.3)
            PlayerPrefs.SetInt(MetaCurrencyKey, MetaCurrency);
            PlayerPrefs.SetString(UnlockedRelicIdsKey, string.Join(",", UnlockedRelicIds));
            PlayerPrefs.SetString(UnlockedCosmeticIdsKey, string.Join(",", UnlockedCosmeticIds));
            PlayerPrefs.SetString(StarterPerkRelicIdKey, StarterPerkRelicId ?? "");
            PlayerPrefs.SetInt(LifetimeRelicsCollectedKey, LifetimeRelicsCollected);

            PlayerPrefs.SetInt(DebugStartFloorKey, DebugStartFloor);
            PlayerPrefs.SetString(DebugAILevelKey, DebugAILevel.RawValue());
            SetBool(DebugUnlockAllCharactersKey, DebugUnlockAllCharacters);
            PlayerPrefs.SetFloat(DebugBPMOverrideKey, DebugBPMOverride);
            PlayerPrefs.SetInt(DebugTurnCountdownBeatsKey, DebugTurnCountdownBeats);
            SetBool(DebugSkipStartCountdownKey, DebugSkipStartCountdown);

            PlayerPrefs.Save();
        }

        // MARK: - Tutorial

        /// <summary>
        /// チュートリアルを終えた (スキップも同じ) ことを保存し、そのまま 1 階を始めるべきかを返す。
        /// true になるのは、初回起動で自動で開いたチュートリアルで、まだ 1 回も遊んでいないときだけ
        /// (Swift: HomeView の onChange(of: showOnboardingTutorialV1_1))。「遊び方」や設定から見直したときはホームへ戻る。
        /// </summary>
        public bool CompleteTutorial()
        {
            // ホームが自動で開くのは hasSeenTutorialV1_1 が無いときだけなので、ここで false なら初回のチュートリアル
            bool startFirstGame = !HasSeenTutorialV11 && !HasPlayedFirstGame;
            HasSeenTutorial = true;
            HasSeenTutorialV11 = true;
            Save();
            return startFirstGame;
        }

        // MARK: - Character Management (Swift: PlayerViewModel と同名の操作)

        public bool IsCharacterUnlocked(CharacterType character) => UnlockedCharacters.Contains(character);

        public void UnlockCharacter(CharacterType character)
        {
            if (!UnlockedCharacters.Contains(character))
            {
                UnlockedCharacters.Add(character);
                Save();
            }
        }

        /// <summary>
        /// アンロック済み (またはデバッグ全開放) の場合のみ選択。Swift: selectCharacter(_:)
        /// Swift は #if DEBUG / #else でデバッグ全開放バイパスの有無を切り替えており、
        /// リリースビルドではその分岐自体が存在しない。Load() で DebugUnlockAllCharacters が
        /// 常に false になる防御と合わせ、こちらも同じ #if で対称に絶つ (二重の安全策)。
        /// </summary>
        public bool SelectCharacter(CharacterType character)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DebugUnlockAllCharacters || UnlockedCharacters.Contains(character))
#else
            if (UnlockedCharacters.Contains(character))
#endif
            {
                SelectedCharacter = character;
                Save();
                return true;
            }
            return false;
        }

        /// <summary>
        /// 最高到達階層を更新。盗賊は階層10到達で自動解放 (Swift: updateHighestFloor(_:))。
        /// </summary>
        public void UpdateHighestFloor(int floor)
        {
            if (floor <= HighestFloor) return;
            HighestFloor = floor;
            Save();

            if (floor >= GameConfig.ThiefUnlockFloor && !UnlockedCharacters.Contains(CharacterType.Thief))
            {
                UnlockCharacter(CharacterType.Thief);
            }
        }

        /// <summary>終わったゲームを 1 回数えて保存し、今回を含む回数を返す。InterstitialGate だけが呼ぶ。</summary>
        public int AddAdGamePlayed()
        {
            AdGamesPlayedCount++;
            Save();
            return AdGamesPlayedCount;
        }

        public void RemoveAds()
        {
            AdRemoved = true;
            Save();
        }

        // MARK: - Purchases (Swift: StoreKitService/PurchaseManager のローカル反映部分)

        public bool IsPurchased(string productId) => PurchasedProducts.Contains(productId);

        /// <summary>
        /// 購入済み商品を記録し、対応する解放処理 (キャラ解放 / 広告削除) を行う。
        /// Swift では PurchaseManager が担当。IAP 決済そのものは Phase 3。
        /// </summary>
        public void AddPurchasedProduct(string productId)
        {
            PurchasedProducts.Add(productId);
            switch (productId)
            {
                case ProductWizard: UnlockCharacter(CharacterType.Wizard); break;
                case ProductElf: UnlockCharacter(CharacterType.Elf); break;
                case ProductKnight: UnlockCharacter(CharacterType.Knight); break;
                case ProductRemoveAds: AdRemoved = true; break;
            }
            Save();
        }

        // MARK: - Meta Progression (Phase 5b: 残光、§3.1/§3.3)

        /// <summary>
        /// 残光を加算して永続化する。ラン終了時 (GameController.EndGame) から呼ばれる。
        /// 消費側は Phase 5c で追加した TryUnlockRelic() / SetStarterPerk() (MetaShopScreen から呼ばれる)。
        /// </summary>
        public void AddMetaCurrency(int amount)
        {
            if (amount <= 0) return;
            MetaCurrency += amount;
            Save();
        }

        /// <summary>指定レリックがドラフトプールに解放済みか (Phase 5c: MetaShopScreen のスターターパーク解放判定)。</summary>
        public bool IsRelicUnlocked(string relicId) =>
            !string.IsNullOrEmpty(relicId) && UnlockedRelicIds.Contains(relicId);

        /// <summary>
        /// Phase 5c: 残光を消費してレリックを解放する (MetaShopScreen「解放」ボタン)。
        /// 既に解放済み・残高不足の場合は何もせず false を返す (呼び出し側でボタンの活性判定も行う想定だが、
        /// 二重タップ等への防御としてここでも判定する)。単価 (レアリティ別コスト) は呼び出し側 (UI 層) が
        /// 決める設計 — PlayerState はメタ進行の永続化・残高管理に専念し、価格テーブルは持たない
        /// (価格は §3.2 が [要検証] としている調整対象であり、UI 側で完結させた方がチューニングしやすい)。
        /// </summary>
        public bool TryUnlockRelic(string relicId, int cost)
        {
            if (string.IsNullOrEmpty(relicId)) return false;
            if (IsRelicUnlocked(relicId)) return false;
            if (cost < 0 || MetaCurrency < cost) return false;

            MetaCurrency -= cost;
            UnlockedRelicIds.Add(relicId);
            Save();
            return true;
        }

        /// <summary>
        /// Phase 5c: スターターパークの装備/解除 (MetaShopScreen「装備」「解除」トグル)。
        /// 1枠のみ (§3.2) のため、新しい relicId をセットするだけで前の装備は自動的に外れる。
        /// null/空文字を渡すと解除。解放済み・レアリティ (Common/Uncommon) の検証は呼び出し側
        /// (MetaShopScreen / GameController.ApplyStarterPerk の二重防御) が行う — PlayerState は
        /// UnlockedCharacters と同様、単純な永続化窓口に留める。
        /// </summary>
        public void SetStarterPerk(string relicId)
        {
            StarterPerkRelicId = string.IsNullOrEmpty(relicId) ? null : relicId;
            Save();
        }

        // MARK: - Helpers

        /// <summary>CSV文字列 → リスト (空文字は空リスト)。unlockedCharacters と同じシリアライズ方式。</summary>
        private static List<string> SplitCsv(string raw) =>
            string.IsNullOrEmpty(raw)
                ? new List<string>()
                : raw.Split(',').Where(s => !string.IsNullOrEmpty(s)).ToList();

        // PlayerPrefs には bool が無いため int 0/1 で保存する
        private static bool GetBool(string key, bool defaultValue) =>
            PlayerPrefs.GetInt(key, defaultValue ? 1 : 0) != 0;

        private static void SetBool(string key, bool value) =>
            PlayerPrefs.SetInt(key, value ? 1 : 0);

        private static bool TryParseCharacter(string raw, out CharacterType type)
        {
            switch (raw)
            {
                case "hero": type = CharacterType.Hero; return true;
                case "thief": type = CharacterType.Thief; return true;
                case "wizard": type = CharacterType.Wizard; return true;
                case "elf": type = CharacterType.Elf; return true;
                case "knight": type = CharacterType.Knight; return true;
                default: type = CharacterType.Hero; return false;
            }
        }

        private static AILevel ParseAILevel(string raw, AILevel fallback)
        {
            switch (raw)
            {
                case "Easy": return AILevel.Easy;
                case "Normal": return AILevel.Normal;
                case "Hard": return AILevel.Hard;
                case "Boss": return AILevel.Boss;
                default: return fallback;
            }
        }
    }
}
