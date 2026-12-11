// AnalyticsEventsTests.cs
// B-20: eg_home_button_tapped / eg_share_tapped の名前とパラメータ、purchase の金額と通貨の決め方。

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Purchasing;
using EscapeNine.Core;
using EscapeNine.Runtime;
using EscapeNine.Runtime.Analytics;
using EscapeNine.Runtime.IAP;
using EscapeNine.Runtime.UI;

namespace EscapeNine.Tests.EditMode
{
    public class AnalyticsEventsTests
    {
        private GameObject _go;
        private AnalyticsService _analytics;
        private string _name;
        private IReadOnlyDictionary<string, object> _props;

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteAll();
            _go = new GameObject("AnalyticsEventsTests");
            _analytics = _go.AddComponent<AnalyticsService>();
            _analytics.OnLog += (n, p) => { _name = n; _props = p; };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            PlayerPrefs.DeleteAll();
        }

        [Test]
        public void Tutorial_ReviewOpen_DoesNotSendEgEvents_FirstRunDoes()
        {
            // Swift: eg_tutorial_* は初回オンボーディングだけ。「遊び方」の見直しは送らない
            Assert.IsFalse(TutorialScreen.ShouldLogAnalytics(TutorialScreen.ReviewPayload));
            Assert.IsTrue(TutorialScreen.ShouldLogAnalytics(null));
        }

        [Test]
        public void HomeButtonTapped_SendsNameAndButton()
        {
            _analytics.LogHomeButtonTapped("play");
            Assert.AreEqual("eg_home_button_tapped", _name);
            Assert.AreEqual("play", _props["button"]);
        }

        [Test]
        public void ShareTapped_SendsNameAndFloor()
        {
            _analytics.LogShareTapped(12);
            Assert.AreEqual("eg_share_tapped", _name);
            Assert.AreEqual(12, _props["floor"]);
        }

        [Test]
        public void PurchaseValue_UsesStorePriceAndCurrency()
        {
            var m = new ProductMetadata("$3.99", "t", "d", "USD", 3.99m);
            var (v, c) = UnityIapService.ResolvePurchaseValue(PlayerState.ProductRemoveAds, m);
            Assert.AreEqual(3.99, v, 1e-9);
            Assert.AreEqual("USD", c);
        }

        [Test]
        public void PurchaseValue_RemoveAdsInYen()
        {
            var m = new ProductMetadata("480", "t", "d", "JPY", 480m);
            var (v, c) = UnityIapService.ResolvePurchaseValue(PlayerState.ProductRemoveAds, m);
            Assert.AreEqual(480.0, v, 1e-9);
            Assert.AreEqual("JPY", c);
        }

        [Test]
        public void PurchaseValue_NullMetadata_FallsBackToFixed()
        {
            var (v, c) = UnityIapService.ResolvePurchaseValue(PlayerState.ProductRemoveAds, null);
            Assert.AreEqual(480.0, v, 1e-9);
            Assert.AreEqual("JPY", c);
            (v, c) = UnityIapService.ResolvePurchaseValue("some.character", null);
            Assert.AreEqual((double)GameConfig.PremiumCharacterPrice, v, 1e-9);
            Assert.AreEqual("JPY", c);
        }

        [Test]
        public void PurchaseValue_ZeroPriceOrEmptyCurrency_FallsBackToFixed()
        {
            var zero = new ProductMetadata("0", "t", "d", "USD", 0m);
            var (v, c) = UnityIapService.ResolvePurchaseValue(PlayerState.ProductRemoveAds, zero);
            Assert.AreEqual(480.0, v, 1e-9);
            Assert.AreEqual("JPY", c);
            var noCur = new ProductMetadata("3.99", "t", "d", "", 3.99m);
            (v, c) = UnityIapService.ResolvePurchaseValue("some.character", noCur);
            Assert.AreEqual((double)GameConfig.PremiumCharacterPrice, v, 1e-9);
            Assert.AreEqual("JPY", c);
        }
    }
}
