// ShareTapTests.cs
// リザルトのシェア。共有シートを出せたらコピー・トーストはしない。出せない環境ではコピー + トースト。
// eg_share_tapped は 1 回だけ。共有係は偽物 (実機の共有シートは出さない)。

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using EscapeNine.Core;
using EscapeNine.Runtime.Analytics;
using EscapeNine.Runtime.Share;
using EscapeNine.Runtime.UI;

namespace EscapeNine.Tests.EditMode
{
    public class ShareTapTests
    {
        private sealed class FakeShare : IShareService
        {
            public readonly List<string> Texts = new List<string>();
            public bool Result;
            // 呼ばれた瞬間に eg_share_tapped が何件出ていたか (順番の確認用。Swift: 記録 → シート)
            public List<string> Events;
            public int ShareTappedAtCall = -1;
            public bool ShareText(string text)
            {
                if (Events != null) ShareTappedAtCall = Events.FindAll(e => e == "eg_share_tapped").Count;
                Texts.Add(text);
                return Result;
            }
        }

        private GameObject _go;
        private AnalyticsService _analytics;
        private List<string> _events;
        private List<string> _copied;
        private List<string> _toasts;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("ShareTapTests");
            _analytics = _go.AddComponent<AnalyticsService>();
            _events = new List<string>();
            _analytics.OnLog += (name, props) => _events.Add(name);
            _copied = new List<string>();
            _toasts = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            PlayerPrefs.DeleteAll();
        }

        private bool Run(FakeShare share) =>
            ResultScreen.RunShare(37, 91.5, false, 5, 2, _analytics, share, _copied.Add, _toasts.Add);

        [Test]
        public void SheetShown_PassesSameTextOnce_NoCopyNoToast()
        {
            var share = new FakeShare { Result = true, Events = _events };
            bool shown = Run(share);

            Assert.IsTrue(shown);
            Assert.AreEqual(1, share.Texts.Count, "共有係は 1 回");
            Assert.AreEqual(1, share.ShareTappedAtCall, "eg_share_tapped は共有シートより先に出る");
            Assert.AreEqual(ShareTextBuilder.Build(37, 91.5, false, 5, 2), share.Texts[0]);
            Assert.AreEqual(0, _copied.Count, "コピーしない");
            Assert.AreEqual(0, _toasts.Count, "トーストを出さない");
            Assert.AreEqual(1, _events.FindAll(e => e == "eg_share_tapped").Count);
        }

        [Test]
        public void SheetUnavailable_CopiesAndToasts()
        {
            var share = new FakeShare { Result = false };
            bool shown = Run(share);

            Assert.IsFalse(shown);
            Assert.AreEqual(1, share.Texts.Count);
            CollectionAssert.AreEqual(new[] { ShareTextBuilder.Build(37, 91.5, false, 5, 2) }, _copied);
            Assert.AreEqual(1, _toasts.Count);
            Assert.AreEqual(1, _events.FindAll(e => e == "eg_share_tapped").Count);
        }

        [Test]
        public void NoShareService_FallsBackToCopy()
        {
            bool shown = ResultScreen.RunShare(37, 91.5, false, 5, 2, _analytics, null, _copied.Add, _toasts.Add);
            Assert.IsFalse(shown);
            Assert.AreEqual(1, _copied.Count);
            Assert.AreEqual(1, _toasts.Count);
        }
    }

    public class ShareServiceTests
    {
        [Test]
        public void EmptyText_ReturnsFalseWithoutCallingNative()
        {
            int calls = 0;
            var svc = new ShareService(t => { calls++; return true; });
            Assert.IsFalse(svc.ShareText(""));
            Assert.IsFalse(svc.ShareText(null));
            Assert.AreEqual(0, calls);
        }

        [Test]
        public void Text_PassesThrough()
        {
            string got = null;
            var svc = new ShareService(t => { got = t; return true; });
            Assert.IsTrue(svc.ShareText("あ"));
            Assert.AreEqual("あ", got);
        }
    }
}
