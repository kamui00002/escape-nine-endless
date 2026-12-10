// InterstitialGate.cs
// 全画面広告を「いつ出すか」を 1 か所にまとめる。Swift 正本: AdMobService.registerGameEndAndShouldShowInterstitial() + ResultView.onAppear。
// 判定の式は Core の InterstitialPolicy、広告そのものは IAdService。ここは回数の保存・前回の時刻・保留だけを持つ。
// 画面 (ResultScreen) から切り離してあるのは、EditMode のテストで回数とイベントを確かめるため。
//
// Swift との違い (PARITY_GAPS.md の A 表):
//   - 前回の時刻と eg_interstitial_shown は、判定したときではなく実際に出すときに記録する。
//   - 0.5 秒の待ちの間に「もう一回」「ホーム」を押したら、その場で広告を出し、閉じてから先へ進む
//     (Swift は進んだ先の画面に広告がかぶさる)。
//   - 広告を頼んでから閉じるまでに来た「進む」要求も、閉じるまで待たせる
//     (5 秒たっても閉じる通知が来なければ通す)。

using System;
using System.Collections.Generic;
using EscapeNine.Core;
using EscapeNine.Runtime.Analytics;

namespace EscapeNine.Runtime.Ads
{
    public sealed class InterstitialGate
    {
        private readonly IAdService _ads;
        private readonly PlayerState _player;
        private readonly AnalyticsService _analytics;
        private readonly Func<DateTime> _utcNow;

        // 閉じる通知が来ないときにリザルトから出られなくなるのを防ぐ逃げ道 (秒)
        private const double CloseTimeoutSeconds = 5.0;

        /// <summary>広告を頼んで、閉じる通知を待っている間 true。</summary>
        private bool _showing;
        private DateTime _showRequestedAt;
        /// <summary>広告が閉じたら呼ぶ、待たせている「進む」処理。</summary>
        private readonly List<Action> _waiting = new List<Action>();

        /// <summary>前回広告を出した時刻。Swift: lastInterstitialShownAt (保存しない = 起動し直すと null)</summary>
        private DateTime? _lastShownAt;

        public InterstitialGate(IAdService ads, PlayerState player, AnalyticsService analytics, Func<DateTime> utcNow = null)
        {
            _ads = ads;
            _player = player;
            _analytics = analytics;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        /// <summary>今回のリザルトで出すと決まっていて、まだ出していない。</summary>
        public bool IsPending { get; private set; }

        /// <summary>広告を頼んで、閉じる通知を待っている。</summary>
        public bool IsShowing => _showing;

        /// <summary>ゲームが 1 回終わるたびに 1 回だけ呼ぶ (勝ち負け・デイリーを問わない)。回数を保存し、今回出すかを決める。</summary>
        public void RegisterGameEnd()
        {
            int gamesPlayed = _player.AddAdGamePlayed();

            double? sinceLast = _lastShownAt.HasValue ? (_utcNow() - _lastShownAt.Value).TotalSeconds : (double?)null;
            IsPending = InterstitialPolicy.ShouldShow(gamesPlayed, _ads.AdsRemoved, sinceLast, _ads.IsInterstitialReady);

            // 起動時の読み込みに失敗していたら、ここで読み直す (出す回まで放っておくと、その起動の間ずっと出ない)。
            if (!_ads.IsInterstitialReady) _ads.PrepareInterstitial();
        }

        /// <summary>
        /// 保留の広告があれば出す。onDone は、広告が閉じたとき (出すものが無ければすぐ) に必ず呼ぶ。
        /// </summary>
        public void ShowPending(Action onDone = null)
        {
            // 広告を頼んだあと、閉じる通知を待っている間の要求は、閉じるまで待たせる
            if (_showing)
            {
                if ((_utcNow() - _showRequestedAt).TotalSeconds < CloseTimeoutSeconds)
                {
                    if (onDone != null) _waiting.Add(onDone);
                }
                else
                {
                    // 閉じる通知が来ないので、閉じたものとみなして通す (印は下ろさない。通知が後で来たら残りを呼ぶ)
                    onDone?.Invoke();
                }
                return;
            }

            // 待っている間に広告削除を買った・広告が使えなくなった場合もあるので、出す直前にもう一度見る
            bool show = IsPending && !_ads.AdsRemoved && _ads.IsInterstitialReady;
            IsPending = false;
            if (!show)
            {
                onDone?.Invoke();
                return;
            }

            // 印とリストへの追加は ShowInterstitial より前 (広告側が onClosed をその場で呼ぶ分岐があるため)
            _showing = true;
            _showRequestedAt = _utcNow();
            if (onDone != null) _waiting.Add(onDone);

            _lastShownAt = _utcNow();
            _analytics.LogInterstitialShown(_player.AdGamesPlayedCount);
            _ads.ShowInterstitial(OnAdClosed);
        }

        private void OnAdClosed()
        {
            // 呼ぶ先 (もう一回・ホーム) で画面遷移が走るので、状態を先に片付ける
            _showing = false;
            var callbacks = _waiting.ToArray();
            _waiting.Clear();
            foreach (var cb in callbacks) cb();
        }
    }
}
