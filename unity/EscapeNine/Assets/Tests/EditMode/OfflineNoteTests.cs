using EscapeNine.Runtime.Ranking;
using EscapeNine.Runtime.UI;
using NUnit.Framework;
using UnityEngine;

namespace EscapeNine.Tests.EditMode
{
    public class OfflineNoteTests
    {
        private GameObject _go;

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteAll();
            _go = new GameObject("OfflineNoteTests");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            PlayerPrefs.DeleteAll();
        }

        [Test]
        public void NoService_ShowsNote()
        {
            Assert.IsTrue(ResultScreen.ShouldShowOfflineNote(null));
        }

        [Test]
        public void NoAccount_ShowsNote()
        {
            var svc = _go.AddComponent<OnlineRankingService>();
            Assert.IsFalse(svc.HasAccount, "前提: アカウント無し");
            Assert.IsTrue(ResultScreen.ShouldShowOfflineNote(svc));
        }

        [Test]
        public void SavedLocalId_HidesNote()
        {
            PlayerPrefs.SetString("firebaseLocalId", "uid-test");
            var svc = _go.AddComponent<OnlineRankingService>();
            Assert.IsTrue(svc.HasAccount);
            Assert.IsFalse(ResultScreen.ShouldShowOfflineNote(svc));
        }
    }
}
