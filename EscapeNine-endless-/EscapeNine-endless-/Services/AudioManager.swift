//
//  AudioManager.swift
//  EscapeNine-endless-
//
//  BGMと効果音を統合管理するサービス
//

import AVFoundation
import Combine
import UIKit
import os

private let logger = Logger(subsystem: Bundle.main.bundleIdentifier ?? "com.escapenine.app", category: "AudioManager")
class AudioManager: ObservableObject {
    static let shared = AudioManager()

    // MARK: - Published Properties
    @Published var isBGMEnabled: Bool = true {
        didSet {
            // ビートエンジン音量
            if isBGMEnabled {
                beatEngine.setVolume(bgmVolume)
            } else {
                beatEngine.setVolume(0.0)
            }
            // BGMプレイヤー音量
            bgmPlayer?.volume = isBGMEnabled ? Float(bgmVolume) : 0.0
        }
    }

    @Published var isSFXEnabled: Bool = true
    @Published var bgmVolume: Double = 0.7 {
        didSet {
            if isBGMEnabled {
                beatEngine.setVolume(bgmVolume)
                bgmPlayer?.volume = Float(bgmVolume)
            }
        }
    }

    @Published var sfxVolume: Double = 0.8

    // MARK: - BGM Types
    enum BGMType: String {
        case menu = "bgm_menu"
        case early = "bgm_early"    // 曲A（冒険調）: Floor 1-50
        case late = "bgm_late"      // 曲B（ダークなオーケストラ）: Floor 51-100
        case clear = "bgm_clear"    // クリアリザルト
        case gameOver = "bgm_gameover" // ゲームオーバー

        var loops: Bool {
            switch self {
            case .menu, .early, .late: return true
            case .clear, .gameOver: return false
            }
        }

        /// 階層に応じたゲームBGMを返す
        static func forFloor(_ floor: Int) -> BGMType {
            switch floor {
            case ...Constants.bgmEarlyMaxFloor: return .early
            default: return .late
            }
        }

        /// 曲そのもののテンポ。ゲーム中の曲だけが持つ（再生速度 = 階の BPM ÷ この値）。
        var baseBPM: Double? {
            switch self {
            case .early: return Constants.bgmEarlyBaseBPM
            case .late: return Constants.bgmLateBaseBPM
            case .menu, .clear, .gameOver: return nil
            }
        }
    }

    // MARK: - Private Properties
    private let beatEngine: BeatEngine
    private var soundEffects: [SoundEffect: AVAudioPlayer] = [:]
    private var cancellables = Set<AnyCancellable>()
    private var bgmPlayer: AVAudioPlayer?
    private var fadeTimer: Timer?
    private(set) var currentBGMType: BGMType?
    /// ゲーム中の階の BPM。曲の再生速度をこれに合わせる。nil なら等速。
    private var musicTargetBPM: Double?
    /// Sprint 3 v1.1 オンボーディング Step 3 で使用する心拍音ループ用プレイヤー。
    /// 既存 BGM/SFX とは独立した経路 (BGM はメトロノーム + 楽曲、SFX は単発再生のため)。
    private var heartbeatPlayer: AVAudioPlayer?
    
    // MARK: - Sound Effect Types
    enum SoundEffect: String {
        case move = "move"
        case skill = "skill"
        case gameOver = "gameover"
        case floorClear = "floor_clear"
        case buttonTap = "button_tap"
        case warning = "warning"
        case countdown = "countdown"
        case gameStart = "game_start"
        case nearMiss = "sfx_near_miss"     // 鬼が空振りした(ギリギリでかわした)
        case just = "sfx_just"              // JUST 判定
        case newRecord = "sfx_new_record"   // 自己ベスト更新
        case boss = "sfx_boss"              // ボス階の登場
        case eaten = "sfx_eaten"            // 鬼にパクッと食べられた
    }
    
    // MARK: - Initialization
    private init() {
        self.beatEngine = BeatEngine()
        setupAudioSession()
        loadUserPreferences()
        preloadSoundEffects()
        setupBackgroundObservers()
    }

    private func setupBackgroundObservers() {
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handleDidEnterBackground),
            name: UIApplication.didEnterBackgroundNotification,
            object: nil
        )
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handleWillEnterForeground),
            name: UIApplication.willEnterForegroundNotification,
            object: nil
        )
    }

    private var wasEnginePlayingBeforeBackground = false
    private var wasBGMPlayingBeforeBackground = false

    @objc private func handleDidEnterBackground() {
        wasEnginePlayingBeforeBackground = beatEngine.isPlaying
        wasBGMPlayingBeforeBackground = bgmPlayer?.isPlaying == true
        beatEngine.pause()
        bgmPlayer?.pause()
    }

    @objc private func handleWillEnterForeground() {
        if wasEnginePlayingBeforeBackground {
            beatEngine.resume()
        }
        if wasBGMPlayingBeforeBackground {
            bgmPlayer?.play()
        }
    }
    
    // MARK: - Audio Session Setup
    private func setupAudioSession() {
        do {
            let audioSession = AVAudioSession.sharedInstance()
            try audioSession.setCategory(.playback, mode: .default, options: [.mixWithOthers])
            try audioSession.setActive(true)
        } catch {
            logger.error("❌ Audio Session setup failed: \(error.localizedDescription, privacy: .public)")
        }
    }
    
    // MARK: - User Preferences
    private func loadUserPreferences() {
        // 初回起動チェック
        let isFirstLaunch = !UserDefaults.standard.bool(forKey: "hasLaunchedBefore")
        
        if isFirstLaunch {
            // デフォルト値を設定（初回起動時）
            isBGMEnabled = true
            isSFXEnabled = true
            bgmVolume = 0.7
            sfxVolume = 0.8
            
            // 初回起動フラグを保存
            UserDefaults.standard.set(true, forKey: "hasLaunchedBefore")
            saveUserPreferences()
        } else {
            // 保存された設定を読み込み
            isBGMEnabled = UserDefaults.standard.bool(forKey: "isBGMEnabled")
            isSFXEnabled = UserDefaults.standard.bool(forKey: "isSFXEnabled")
            if UserDefaults.standard.object(forKey: "bgmVolume") != nil {
                bgmVolume = UserDefaults.standard.double(forKey: "bgmVolume")
            }
            if UserDefaults.standard.object(forKey: "sfxVolume") != nil {
                sfxVolume = UserDefaults.standard.double(forKey: "sfxVolume")
            }
        }
    }
    
    func saveUserPreferences() {
        UserDefaults.standard.set(isBGMEnabled, forKey: "isBGMEnabled")
        UserDefaults.standard.set(isSFXEnabled, forKey: "isSFXEnabled")
        UserDefaults.standard.set(bgmVolume, forKey: "bgmVolume")
        UserDefaults.standard.set(sfxVolume, forKey: "sfxVolume")
    }
    
    // MARK: - Preload Sound Effects
    private func preloadSoundEffects() {
        let effects: [SoundEffect] = [.move, .skill, .gameOver, .floorClear, .buttonTap, .warning, .countdown, .gameStart]
        
        for effect in effects {
            // 効果音ファイルを探す（wav, mp3, m4a）
            if let url = findSoundFile(named: effect.rawValue) {
                do {
                    let player = try AVAudioPlayer(contentsOf: url)
                    player.prepareToPlay()
                    player.volume = Float(sfxVolume)
                    soundEffects[effect] = player
                } catch {
                    logger.error("⚠️ Failed to load sound effect \(effect.rawValue, privacy: .public): \(error.localizedDescription, privacy: .public)")
                }
            } else {
                logger.warning("ℹ️ Sound effect file not found: \(effect.rawValue, privacy: .public)")
            }
        }
    }
    
    private func findSoundFile(named name: String) -> URL? {
        let extensions = ["wav", "mp3", "m4a"]
        for ext in extensions {
            if let url = Bundle.main.url(forResource: name, withExtension: ext) {
                return url
            }
        }
        return nil
    }
    
    // MARK: - BGM Music Player
    func playBGMMusic(_ type: BGMType, fadeDuration: TimeInterval = 0.5) {
        // 同じBGMが再生中なら何もしない
        if currentBGMType == type, bgmPlayer?.isPlaying == true { return }

        // 現在のBGMをフェードアウトして切り替え
        fadeOutBGMPlayer(duration: fadeDuration) { [weak self] in
            self?.startBGMPlayer(type)
        }
    }

    func stopBGMMusic(fadeDuration: TimeInterval = 0.3) {
        fadeOutBGMPlayer(duration: fadeDuration) { [weak self] in
            self?.currentBGMType = nil
        }
    }

    private func startBGMPlayer(_ type: BGMType) {
        // ゲーム中の曲はループ用に切り出した m4a、それ以外は mp3
        guard let url = Bundle.main.url(forResource: type.rawValue, withExtension: "m4a")
                ?? Bundle.main.url(forResource: type.rawValue, withExtension: "mp3") else {
            logger.warning("BGM file not found: \(type.rawValue, privacy: .public)")
            currentBGMType = nil
            return
        }
        do {
            bgmPlayer = try AVAudioPlayer(contentsOf: url)
            bgmPlayer?.numberOfLoops = type.loops ? -1 : 0
            bgmPlayer?.volume = isBGMEnabled ? Float(bgmVolume) : 0.0
            // enableRate は prepareToPlay の前に立てる必要がある
            bgmPlayer?.enableRate = true
            bgmPlayer?.rate = musicRate(for: type)
            bgmPlayer?.prepareToPlay()
            bgmPlayer?.play()
            currentBGMType = type
        } catch {
            logger.error("BGM playback failed: \(error.localizedDescription, privacy: .public)")
            currentBGMType = nil
        }
    }

    private func fadeOutBGMPlayer(duration: TimeInterval, completion: @escaping () -> Void) {
        fadeTimer?.invalidate()
        fadeTimer = nil

        guard let player = bgmPlayer, player.isPlaying else {
            completion()
            return
        }
        let steps = 10
        let interval = duration / Double(steps)
        let volumeStep = player.volume / Float(steps)
        var currentStep = 0

        fadeTimer = Timer.scheduledTimer(withTimeInterval: interval, repeats: true) { [weak self] timer in
            currentStep += 1
            player.volume -= volumeStep
            if currentStep >= steps {
                timer.invalidate()
                self?.fadeTimer = nil
                player.stop()
                player.volume = 0
                completion()
            }
        }
    }

    // MARK: - 曲の速度を階の BPM に合わせる

    /// 曲の再生速度。ゲーム中の曲は「階の BPM ÷ 曲の BPM」、それ以外は等速。
    private func musicRate(for type: BGMType) -> Float {
        guard let base = type.baseBPM, base > 0, let target = musicTargetBPM else { return 1.0 }
        let rate = target / base
        return Float(min(max(rate, Constants.bgmMinPlaybackRate), Constants.bgmMaxPlaybackRate))
    }

    /// 階の BPM を伝える。再生中のゲーム曲の速度もその場で変える（曲は頭に戻さない）。
    /// nil を渡すと等速に戻る。
    func setMusicTempo(bpm: Double?) {
        musicTargetBPM = bpm
        if let type = currentBGMType {
            bgmPlayer?.rate = musicRate(for: type)
        }
    }

    /// ゲーム曲を頭から、フェードなしですぐ鳴らす。
    /// 開始カウントダウンの直後に、カウント音（BeatEngine）の 1 拍目と同時に呼ぶ。
    func startGameMusicFromTop(_ type: BGMType, bpm: Double) {
        fadeTimer?.invalidate()
        fadeTimer = nil
        bgmPlayer?.stop()
        musicTargetBPM = bpm
        startBGMPlayer(type)
    }

    func pauseBGMMusic() {
        bgmPlayer?.pause()
    }

    func resumeBGMMusic() {
        bgmPlayer?.volume = isBGMEnabled ? Float(bgmVolume) : 0.0
        bgmPlayer?.play()
    }

    // MARK: - Beat Engine Control (メトロノーム + ターンカウントダウン)
    func startBGM(bpm: Double) {
        // BGMが無効でもビートエンジンは動かす（ゲームロジックのため）
        let volume = isBGMEnabled ? bgmVolume : 0.0
        beatEngine.loadMusic(bpm: bpm, volume: volume)
        beatEngine.play()
    }

    func stopBGM() {
        beatEngine.stop()
    }

    func pauseBGM() {
        beatEngine.pause()
    }

    func resumeBGM() {
        // BGMが無効でもビートエンジンは再開（ゲームロジックのため）
        beatEngine.resume()
        // 音量だけ調整
        if isBGMEnabled {
            beatEngine.setVolume(bgmVolume)
        } else {
            beatEngine.setVolume(0.0)
        }
    }

    func changeBPM(_ newBPM: Double) {
        // BGMが無効でもビートエンジンのBPMは変更（ゲームロジックのため）
        let volume = isBGMEnabled ? bgmVolume : 0.0
        beatEngine.changeBPM(newBPM, volume: volume)
    }

    func setBGMVolume(_ volume: Double) {
        bgmVolume = volume
        saveUserPreferences()
    }
    
    // MARK: - Sound Effects
    func playSoundEffect(_ effect: SoundEffect) {
        guard isSFXEnabled else { return }
        
        if let player = soundEffects[effect] {
            player.volume = Float(sfxVolume)
            player.currentTime = 0
            player.play()
        }
    }
    
    func setSFXVolume(_ volume: Double) {
        sfxVolume = volume
        
        // 既存の効果音プレイヤーの音量を更新
        for (_, player) in soundEffects {
            player.volume = Float(volume)
        }
        
        saveUserPreferences()
    }
    
    // MARK: - Turn Countdown
    var turnCountdown: Int {
        beatEngine.turnCountdown
    }

    var turnCountdownPublisher: AnyPublisher<Int, Never> {
        beatEngine.$turnCountdown.eraseToAnyPublisher()
    }

    func resetTurnCountdown() {
        beatEngine.resetTurnCountdown()
    }

    func setTurnCountdownBeats(_ count: Int) {
        beatEngine.setTurnCountdownBeats(count)
    }

    // MARK: - Turn Deadline Callback
    var onTurnDeadline: (() -> Void)? {
        get { beatEngine.onTurnDeadline }
        set { beatEngine.onTurnDeadline = newValue }
    }

    // MARK: - Beat Engine Access
    var currentBeat: Int {
        beatEngine.currentBeat
    }
    
    var isPlaying: Bool {
        beatEngine.isPlaying
    }
    
    func checkMoveTiming() -> Bool {
        beatEngine.checkMoveTiming()
    }

    func checkMoveTimingGrade() -> TimingGrade {
        beatEngine.timingGrade()
    }
    
    /// 次のビートまでの残り時間（0.0〜1.0の割合）
    func timeUntilNextBeat() -> Double {
        beatEngine.timeUntilNextBeat()
    }
    
    // BeatEngineのPublisherをそのまま公開
    var beatPublisher: AnyPublisher<Int, Never> {
        beatEngine.$currentBeat.eraseToAnyPublisher()
    }

    var playingPublisher: AnyPublisher<Bool, Never> {
        beatEngine.$isPlaying.eraseToAnyPublisher()
    }

    // MARK: - Heartbeat Loop (Sprint 3 v1.1 オンボーディング Step 3 用)

    /// 心拍音をループ再生する (v1.1 動的オンボーディング Step 3 の BPM 60 体験用)。
    /// - 音源ファイル `heartbeat.{wav,mp3,m4a}` が Bundle に無い場合は警告ログのみで no-op
    ///   (音源は Sprint 3 後半で追加予定)。
    /// - 既存 BGM/SFX とは独立した AVAudioPlayer を使用する (チュートリアル中も Game BGM と
    ///   共存可能、SFX の単発再生にも干渉しないため)。
    /// - SFX 無効 (`isSFXEnabled == false`) の場合は再生しない (Reduce Motion / 効果音 0
    ///   opt-out との整合)。
    func startHeartbeatLoop() {
        guard isSFXEnabled else { return }

        // 既に再生中なら何もしない (連打安全)
        if heartbeatPlayer?.isPlaying == true { return }

        guard let url = findSoundFile(named: "heartbeat") else {
            logger.info("Heartbeat sound file not found (skeleton stage, no-op)")
            return
        }

        do {
            heartbeatPlayer = try AVAudioPlayer(contentsOf: url)
            heartbeatPlayer?.numberOfLoops = -1  // 無限ループ
            heartbeatPlayer?.volume = Float(sfxVolume)
            heartbeatPlayer?.prepareToPlay()
            heartbeatPlayer?.play()
        } catch {
            logger.error("Heartbeat playback failed: \(error.localizedDescription, privacy: .public)")
        }
    }

    /// 心拍音ループを停止し、プレイヤーを破棄する。
    /// チュートリアル Step 3 を抜けるとき、またはチュートリアル全体を中断するときに呼ぶ。
    func stopHeartbeatLoop() {
        heartbeatPlayer?.stop()
        heartbeatPlayer = nil
    }

    // MARK: - BeatEngine Suspend (Sprint 3 v1.1 オンボーディング Step 3 用)

    /// `suspendBeatEngine()` が実際に停止させたかを記録するフラグ。
    /// review-full C2 反映 (2026-05-17): `resumeBeatEngine()` を冪等にして、
    /// suspend していないのに resume すると BeatEngine が意図せず起動するバグを防ぐ。
    private var beatEngineWasSuspendedByCaller = false

    /// チュートリアル等で BeatEngine (メトロノーム) を一時停止する。
    /// 心拍音ループと既存のビート音が二重再生されるのを避けるため、Step 3 開始前に呼ぶ。
    /// 再開は `resumeBeatEngine()`。
    /// 元々停止中なら no-op (フラグは立てない)。
    func suspendBeatEngine() {
        guard beatEngine.isPlaying else { return }
        beatEngine.suspend()
        beatEngineWasSuspendedByCaller = true
    }

    /// `suspendBeatEngine()` で停止した BeatEngine を再開する。
    /// 「自分が停止させた場合」のみ resume を実行し、それ以外は no-op。
    /// チュートリアル Step 1/2/4 で skip した経路など、suspend していない場合に
    /// 呼ばれても BeatEngine が意図せず起動しないようにする (review-full C2 反映)。
    func resumeBeatEngine() {
        guard beatEngineWasSuspendedByCaller else { return }
        beatEngine.resume()
        beatEngineWasSuspendedByCaller = false
    }
}
