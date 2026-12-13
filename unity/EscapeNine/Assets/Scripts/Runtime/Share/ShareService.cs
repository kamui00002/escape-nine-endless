// ShareService.cs
// 共有シート (リザルトのシェア)。Swift: ShareSheet (UIActivityViewController, applicationActivities: nil)。
// 実体は Plugins/iOS/EscapeNineShare.mm。iOS 実機 (iPhone・iPad) でだけ共有シートを出す。Editor・Mac 版では false を返す。

using System;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace EscapeNine.Runtime.Share
{
    public interface IShareService
    {
        /// <summary>共有シートを出せたら true。出せない環境なら false (呼び出し側がコピーに切り替える)。</summary>
        bool ShareText(string text);
    }

    public sealed class ShareService : IShareService
    {
        private readonly Func<string, bool> _share; // テスト用の差し替え口 (HapticsService の fire と同じ)

        public ShareService(Func<string, bool> share = null)
        {
            _share = share ?? ShareNative;
        }

        public bool ShareText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return _share(text);
        }

        private static bool ShareNative(string text)
        {
#if UNITY_IOS && !UNITY_EDITOR
            return EscapeNineShareText(text);
#else
            return false;
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal", EntryPoint = "EscapeNineShareText")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool EscapeNineShareText([MarshalAs(UnmanagedType.LPUTF8Str)] string text);
#endif
    }
}
