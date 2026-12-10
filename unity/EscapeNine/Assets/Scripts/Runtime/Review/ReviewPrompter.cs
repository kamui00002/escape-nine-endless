// ReviewPrompter.cs
// 自己ベスト直後の App Store レビュー依頼 (B-19)。判定は Core の ReviewPromptPolicy、ここは頼み済みの保存と窓口の呼び出しだけ。
// 待ち (1.2 秒) と「離れたら取り消す」は画面 (ResultScreen) が持つ。
//
// Swift との違い: 頼み済みの保存は、待ったあと実際に頼んで窓口が true を返したときにする
// (Swift は頼む前に保存する。ワンタップのリトライが多く、先に保存すると一度も出ないまま使い切るため)。

using System;
using UnityEngine;
using EscapeNine.Core;

namespace EscapeNine.Runtime.Review
{
    public sealed class ReviewPrompter
    {
        private readonly PlayerState _player;
        private readonly Func<bool> _requestStoreReview;

        public ReviewPrompter(PlayerState player, Func<bool> requestStoreReview = null)
        {
            _player = player;
            _requestStoreReview = requestStoreReview ?? RequestStoreReviewDefault;
        }

        public bool ShouldAsk(bool isNewBest, int floor, bool adPendingThisTime)
        {
            return ReviewPromptPolicy.ShouldRequest(isNewBest, floor, _player.DidRequestReviewAfterBest, adPendingThisTime);
        }

        /// <summary>レビューを頼む。窓口が true を返したときだけ頼み済みを保存する (false なら次の機会に回る)。</summary>
        public void Ask()
        {
            bool requested = _requestStoreReview();
            if (requested)
            {
                _player.DidRequestReviewAfterBest = true;
                _player.Save();
                Debug.Log("[ReviewPrompter] レビューを頼んだ。頼み済みを保存");
            }
            else
            {
                Debug.Log("[ReviewPrompter] レビューを頼めなかった (窓口が false)。保存せず次の機会へ");
            }
        }

        private static bool RequestStoreReviewDefault()
        {
#if UNITY_IOS
            if (Application.isEditor) return false; // エディタでは呼ばない
            return UnityEngine.iOS.Device.RequestStoreReview();
#else
            return false;
#endif
        }
    }
}
