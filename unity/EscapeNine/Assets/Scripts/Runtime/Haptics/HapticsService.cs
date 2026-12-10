// HapticsService.cs
// 振動 (B-2)。Swift: HapticsHelper.impact — 設定がオフなら何もしない。
// 端末の「視差効果を減らす」はネイティブ側 (Plugins/iOS/EscapeNineHaptics.mm) で見る。
// Mac 版・Editor では何もしない。

using System;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace EscapeNine.Runtime.Haptics
{
    public enum HapticStyle { Light = 0, Medium = 1, Heavy = 2, Rigid = 3 } // EscapeNineHaptics.mm の数と一致させる

    public sealed class HapticsService
    {
        private readonly Func<bool> _isEnabled;   // 毎回読む (設定画面で切り替えた直後から効く)
        private readonly Action<HapticStyle> _fire;

        public HapticsService(Func<bool> isEnabled, Action<HapticStyle> fire = null)
        {
            _isEnabled = isEnabled ?? throw new ArgumentNullException(nameof(isEnabled));
            _fire = fire ?? FireNative;
        }

        /// <summary>Swift: HapticsHelper.impact。設定がオフなら何もしない。</summary>
        public void Impact(HapticStyle style)
        {
            if (!_isEnabled()) return;
            _fire(style);
        }

        private static void FireNative(HapticStyle style)
        {
#if UNITY_IOS && !UNITY_EDITOR
            EscapeNineHapticImpact((int)style);
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal", EntryPoint = "EscapeNineHapticImpact")]
        private static extern void EscapeNineHapticImpact(int style);
#endif
    }
}
