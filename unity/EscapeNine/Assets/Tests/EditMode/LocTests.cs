// LocTests.cs ⭐️
// Loc / LocFormat / LocTableParser の振る舞い (英語対応、Swift 0ce1830 の移植)。

using System;
using System.Collections.Generic;
using EscapeNine.Core;
using NUnit.Framework;

namespace EscapeNine.Tests.EditMode
{
    public class LocTests
    {
        [TearDown]
        public void TearDown()
        {
            // 他のテストを日本語のまま動かすため、必ず戻す
            Loc.UseJapanese();
            Loc.OnMissing = null;
        }

        private static Dictionary<string, string> Table(params string[] pairs)
        {
            var t = new Dictionary<string, string>();
            for (int i = 0; i < pairs.Length; i += 2) t.Add(pairs[i], pairs[i + 1]);
            return t;
        }

        // ---- Loc ----

        [Test]
        public void Japanese_ReturnsKeyAsIs()
        {
            Assert.AreEqual("設定", Loc.T("設定"));
            Assert.AreEqual("12階", Loc.F("%lld階", 12));
            Assert.AreEqual(Loc.Japanese, Loc.Language);
        }

        [Test]
        public void English_ReturnsTranslation()
        {
            Loc.Use(Loc.English, Table("設定", "Settings", "%lld階", "Floor %lld"));
            Assert.AreEqual("Settings", Loc.T("設定"));
            Assert.AreEqual("Floor 12", Loc.F("%lld階", 12));
            Assert.AreEqual(Loc.English, Loc.Language);
        }

        [Test]
        public void English_ReordersArguments()
        {
            // Swift の英訳と同じ形 (英語は順番つきで語順を入れ替える)
            Loc.Use(Loc.English, Table(
                "%@ → %lld階で敗北 (%lld秒)", "%1$@: Caught on Floor %2$lld (%3$llds)",
                "%@は%lld", "%2$lld is %1$@"));
            Assert.AreEqual("Escape9: Caught on Floor 7 (42s)", Loc.F("%@ → %lld階で敗北 (%lld秒)", "Escape9", 7, 42));
            Assert.AreEqual("3 is A", Loc.F("%@は%lld", "A", 3));
        }

        [Test]
        public void Missing_FallsBackToJapaneseAndReportsOnce()
        {
            var reported = new List<string>();
            Loc.OnMissing = k => reported.Add(k);
            Loc.Use(Loc.English, Table("設定", "Settings"));

            Assert.AreEqual("未訳の文", Loc.T("未訳の文"));
            Assert.AreEqual("未訳の文", Loc.T("未訳の文"));
            CollectionAssert.AreEqual(new[] { "未訳の文" }, reported);
        }

        [Test]
        public void LanguageFor_OnlyJapaneseIsJapanese()
        {
            Assert.AreEqual(Loc.Japanese, Loc.LanguageFor("Japanese"));
            Assert.AreEqual(Loc.English, Loc.LanguageFor("English"));
            Assert.AreEqual(Loc.English, Loc.LanguageFor("French"));
            Assert.AreEqual(Loc.English, Loc.LanguageFor("Unknown"));
        }

        // ---- LocFormat ----

        [Test]
        public void Format_SequentialAndLiteralPercent()
        {
            Assert.AreEqual("A と 5", LocFormat.Format("%@ と %d", "A", 5));
            Assert.AreEqual("100%", LocFormat.Format("%lld%%", 100));
            // 書式でない % は文字のまま (レリックの説明文など)
            Assert.AreEqual("25%の確率", LocFormat.Format("25%の確率"));
            Assert.AreEqual("BPM+8%、x", LocFormat.Format("BPM+8%、%@", "x"));
        }

        [Test]
        public void Format_UsesInvariantDigits()
        {
            Assert.AreEqual("1234567", LocFormat.Format("%lld", 1234567));
            Assert.AreEqual("0.5", LocFormat.Format("%@", 0.5));
        }

        [Test]
        public void Format_KeepsSpecWhenArgumentMissing()
        {
            Assert.AreEqual("Floor %lld", LocFormat.Format("Floor %lld"));
        }

        [Test]
        public void Parse_ReportsIndexAndKind()
        {
            var specs = LocFormat.Parse("%1$@: Caught on Floor %2$lld (%3$llds) 100%%");
            Assert.AreEqual(3, specs.Count);
            Assert.AreEqual(0, specs[0].ArgIndex); Assert.AreEqual('@', specs[0].Kind);
            Assert.AreEqual(1, specs[1].ArgIndex); Assert.AreEqual('d', specs[1].Kind);
            Assert.AreEqual(2, specs[2].ArgIndex); Assert.AreEqual('d', specs[2].Kind);
        }

        // ---- LocTableParser ----

        [Test]
        public void Parser_ReadsEscapesAndUnicode()
        {
            var t = LocTableParser.Parse("\uFEFF{ \"一\\n二\": \"a\\\"b\\\\c\", \"\\u3042\": \"x\" }");
            Assert.AreEqual("a\"b\\c", t["一\n二"]);
            Assert.AreEqual("x", t["あ"]);
        }

        [Test]
        public void Parser_RejectsDuplicateKey()
        {
            Assert.Throws<FormatException>(() => LocTableParser.Parse("{\"a\":\"1\",\"a\":\"2\"}"));
        }

        [Test]
        public void Parser_RejectsBrokenJson()
        {
            Assert.Throws<FormatException>(() => LocTableParser.Parse("{\"a\":\"1\""));
            Assert.Throws<FormatException>(() => LocTableParser.Parse("{\"a\":1}"));
            Assert.Throws<FormatException>(() => LocTableParser.Parse("{\"a\":\"1\"} x"));
        }

        [Test]
        public void Parser_ReadsEmptyObject()
        {
            Assert.AreEqual(0, LocTableParser.Parse(" {} ").Count);
        }
    }
}
