// PurchaseOutcome.cs
// 購入 1 回の結果と、画面に出す文の対応。
// ショップ・キャラ選択・設定の 3 画面が同じ文を出すよう、対応はここ 1 か所に置く。
//
// Swift 正本 (StoreKitService.purchase + PurchaseManager の sink):
//   成功 → 「購入完了」のアラート / ユーザーのキャンセル (.userCancelled → .idle) と
//   承認待ち (.pending) → 何も出さない / それ以外の失敗 → エラーのアラート。
// 復元は Swift が成否を見ずに「復元完了」を出しているため写せる正解が無く、
// 失敗時は「購入の復元に失敗しました」を出す (2026-12-06 持ち主の判断。PARITY_GAPS A に記録)。

using EscapeNine.Core;

namespace EscapeNine.Runtime.IAP
{
    public enum PurchaseOutcome
    {
        Succeeded, // 付与まで済んだ
        Cancelled, // ユーザーが購入画面で取り消した
        Pending,   // 保護者の承認待ちなど。承認されたら後で付与される
        Failed,    // ストア未接続・商品が無い・決済の失敗など
    }

    public static class PurchaseMessages
    {
        /// <summary>購入の結果に出す文。何も出さないときは null。</summary>
        public static string ForPurchase(PurchaseOutcome outcome)
        {
            switch (outcome)
            {
                case PurchaseOutcome.Succeeded: return Loc.T("購入完了");
                case PurchaseOutcome.Failed: return Loc.T("購入処理に失敗しました");
                default: return null; // キャンセル・承認待ちは Swift と同じく黙る
            }
        }

        /// <summary>復元の結果に出す文。</summary>
        public static string ForRestore(bool succeeded)
        {
            return succeeded ? Loc.T("購入の復元が完了しました") : Loc.T("購入の復元に失敗しました");
        }
    }
}
