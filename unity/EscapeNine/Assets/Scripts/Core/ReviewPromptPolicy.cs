// ReviewPromptPolicy.cs
// 自己ベスト直後に App Store のレビューを頼むかの判定 (純関数)。
// Swift 正本: ResultView.askAfterPersonalBestIfNeeded (3b40404)。
// Swift は「1 回目は通知の許可、通知を頼み済みならレビュー」の 2 段。Unity には通知の機能が無いので通知の段は無く、
// 5 階以上で自己ベストを更新した最初の場面でレビューを頼む。

namespace EscapeNine.Core
{
    public static class ReviewPromptPolicy
    {
        /// <param name="isNewBest">今回が自己ベスト更新か</param>
        /// <param name="floor">今回の到達階</param>
        /// <param name="alreadyRequested">もうレビューを頼んだか (1 度きり)</param>
        /// <param name="adPendingThisTime">今回は全画面広告を出す回か (出す回は頼まない)</param>
        public static bool ShouldRequest(bool isNewBest, int floor, bool alreadyRequested, bool adPendingThisTime)
        {
            return isNewBest && floor >= GameConfig.ReviewPromptMinFloor && !alreadyRequested && !adPendingThisTime;
        }
    }
}
