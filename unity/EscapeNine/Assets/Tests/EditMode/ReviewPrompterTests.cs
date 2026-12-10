// ReviewPrompterTests.cs
// レビュー依頼の頼み済みの保存。窓口は偽物 (実機の RequestStoreReview は呼ばない)。

using NUnit.Framework;
using UnityEngine;
using EscapeNine.Runtime;
using EscapeNine.Runtime.Review;

namespace EscapeNine.Tests.EditMode
{
    public class ReviewPrompterTests
    {
        private PlayerState _player;

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteAll();
            _player = new PlayerState();
        }

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteAll();
        }

        [Test]
        public void WindowReturnsTrue_MarksRequestedAndSaves()
        {
            int calls = 0;
            var prompter = new ReviewPrompter(_player, () => { calls++; return true; });
            Assert.IsTrue(prompter.ShouldAsk(true, 5, false));

            prompter.Ask();

            Assert.AreEqual(1, calls);
            Assert.IsTrue(_player.DidRequestReviewAfterBest);
            Assert.IsTrue(new PlayerState().DidRequestReviewAfterBest, "読み直しても立っている");
            Assert.IsFalse(prompter.ShouldAsk(true, 5, false), "以後は頼まない");
        }

        [Test]
        public void AdPendingThisTime_IsNotAsked()
        {
            var prompter = new ReviewPrompter(_player, () => true);
            Assert.IsFalse(prompter.ShouldAsk(true, 10, true), "広告を出す回は頼まない");
        }

        [Test]
        public void WindowReturnsFalse_DoesNotMarkAndAsksAgainNextTime()
        {
            var prompter = new ReviewPrompter(_player, () => false);

            prompter.Ask();

            Assert.IsFalse(_player.DidRequestReviewAfterBest);
            Assert.IsFalse(new PlayerState().DidRequestReviewAfterBest);
            Assert.IsTrue(prompter.ShouldAsk(true, 5, false), "次の機会にまた頼む");
        }
    }
}
