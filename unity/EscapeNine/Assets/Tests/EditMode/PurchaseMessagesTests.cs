// PurchaseMessagesTests.cs ⭐️
// 購入・復元の結果と画面に出す文の対応 (2026-12-06 持ち主の判断)。
//   キャンセル・承認待ちは何も出さない (Swift と同じ) / 復元の失敗は失敗と出す (Swift と違う、PARITY_GAPS A)。

using EscapeNine.Core;
using EscapeNine.Runtime.IAP;
using NUnit.Framework;

namespace EscapeNine.Tests.EditMode
{
    public class PurchaseMessagesTests
    {
        [TearDown]
        public void TearDown()
        {
            Loc.UseJapanese();
        }

        [Test]
        public void Purchase_SucceededAndFailed_ShowMessage()
        {
            Assert.AreEqual("購入完了", PurchaseMessages.ForPurchase(PurchaseOutcome.Succeeded));
            Assert.AreEqual("購入処理に失敗しました", PurchaseMessages.ForPurchase(PurchaseOutcome.Failed));
        }

        [Test]
        public void Purchase_CancelledAndPending_ShowNothing()
        {
            Assert.IsNull(PurchaseMessages.ForPurchase(PurchaseOutcome.Cancelled));
            Assert.IsNull(PurchaseMessages.ForPurchase(PurchaseOutcome.Pending));
        }

        [Test]
        public void Restore_FailureIsNotReportedAsSuccess()
        {
            Assert.AreEqual("購入の復元が完了しました", PurchaseMessages.ForRestore(true));
            Assert.AreEqual("購入の復元に失敗しました", PurchaseMessages.ForRestore(false));
        }

        [Test]
        public void StubRestore_ReportsSuccess()
        {
            // スタブには失敗する要因が無い (購入状態の正本は PlayerState)
            bool? got = null;
            new StubIapService(null).Restore(ok => got = ok);
            Assert.AreEqual(true, got);
        }
    }
}
