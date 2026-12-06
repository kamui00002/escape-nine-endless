// LocCatalogTests.cs ⭐️
// 英語の辞書 (Resources/Localization/en.json) が、コードで使っている文をすべて持っているかを確かめる。
// - 辞書が読める (同じキーが 2 回無い)・英語の文に日本語が残っていない・書式 (%@ / %lld) がキーとそろっている
// - コードの Loc.T("…") / Loc.F("…") のキーがすべて辞書にある ($"…" をキーにしていない)
// - レリック・実績・キャラなどデータから作る文も、英語にしたとき 1 件も漏れない
// 本物のファイルを読むので、dotnet test (Core.Tests) でも Unity の EditMode でも同じものを確かめる。

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using EscapeNine.Core;
using NUnit.Framework;

namespace EscapeNine.Tests.EditMode
{
    public class LocCatalogTests
    {
        [TearDown]
        public void TearDown()
        {
            Loc.UseJapanese();
            Loc.OnMissing = null;
        }

        // ---- ファイルの場所 (このテストファイルの位置から辿る。Unity はプロジェクト直下が作業フォルダ) ----

        private static string AssetsDir([CallerFilePath] string thisFile = "")
        {
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(thisFile))
            {
                string dir = Path.GetDirectoryName(thisFile) ?? "";
                candidates.Add(Path.GetFullPath(Path.Combine(dir, "..", "..")));
            }
            candidates.Add(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets")));

            foreach (string c in candidates)
            {
                if (File.Exists(Path.Combine(c, "Resources", "Localization", "en.json"))) return c;
            }
            Assert.Fail("Assets フォルダが見つからない: " + string.Join(" / ", candidates));
            return null;
        }

        private static Dictionary<string, string> LoadEnglish()
        {
            string path = Path.Combine(AssetsDir(), "Resources", "Localization", "en.json");
            return LocTableParser.Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        private static readonly Regex Japanese = new Regex(@"[぀-ヿ一-鿿]");

        // ---- 辞書そのもの ----

        [Test]
        public void English_ParsesAndHasNoJapaneseLeft()
        {
            var table = LoadEnglish();
            Assert.Greater(table.Count, 100);
            var leftovers = table.Where(kv => Japanese.IsMatch(kv.Value)).Select(kv => kv.Key).ToList();
            CollectionAssert.IsEmpty(leftovers, "英語の文に日本語が残っている");
        }

        [Test]
        public void English_PlaceholdersMatchKeys()
        {
            var bad = new List<string>();
            foreach (var kv in LoadEnglish())
            {
                if (Signature(kv.Key) != Signature(kv.Value)) bad.Add(kv.Key + " → " + kv.Value);
            }
            CollectionAssert.IsEmpty(bad, "書式 (%@ / %lld) の数・種類がキーとそろっていない");
        }

        // 何番目の値に何の種類を入れるか、を並べ替えて 1 本の文字列にする (語順の違いは無視する)
        private static string Signature(string template)
        {
            return string.Join(",", LocFormat.Parse(template)
                .Select(s => s.ArgIndex + ":" + s.Kind)
                .OrderBy(x => x, StringComparer.Ordinal));
        }

        // ---- コードのキー ----

        private static readonly Regex LocCall = new Regex(@"Loc\.(T|F)\(\s*(\$?@?)""((?:[^""\\]|\\.)*)""");

        [Test]
        public void EveryKeyInCode_IsInEnglish()
        {
            var table = LoadEnglish();
            string scripts = Path.Combine(AssetsDir(), "Scripts");
            var missing = new List<string>();
            var interpolated = new List<string>();
            int found = 0;

            foreach (string file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    foreach (Match m in LocCall.Matches(lines[i]))
                    {
                        string where = Path.GetFileName(file) + ":" + (i + 1);
                        if (m.Groups[2].Value.Length > 0)
                        {
                            interpolated.Add(where);
                            continue;
                        }
                        found++;
                        string key = Unescape(m.Groups[3].Value);
                        if (!table.ContainsKey(key)) missing.Add(where + " " + key);
                    }
                }
            }

            Assert.Greater(found, 100, "Loc の呼び出しを数えられていない (正規表現が効いていない)");
            CollectionAssert.IsEmpty(interpolated, "$\"…\" をキーにすると辞書を引けない。Loc.F の書式にすること");
            CollectionAssert.IsEmpty(missing, "en.json に無いキー");
        }

        // C# の文字列リテラルの中の \n \" \\ を元に戻す (キーはこの形で辞書に入っている)
        private static string Unescape(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
                char e = s[++i];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    default: sb.Append('\\').Append(e); break;
                }
            }
            return sb.ToString();
        }

        // ---- データから作る文 (英語にして全部引き、漏れが 0 件か) ----

        [Test]
        public void DataDrivenTexts_AreAllTranslated()
        {
            var missing = new List<string>();
            Loc.OnMissing = k => missing.Add(k);
            Loc.Use(Loc.English, LoadEnglish());

            var shown = new List<string>();
            foreach (Achievement a in Enum.GetValues(typeof(Achievement)))
            {
                shown.Add(a.Title());
                shown.Add(a.Description());
            }
            foreach (CharacterType t in Enum.GetValues(typeof(CharacterType)))
            {
                shown.Add(t.Name());
                var c = Character.GetCharacter(t);
                shown.Add(c.Name);
                shown.Add(c.Skill.Name);
                shown.Add(c.Skill.Description);
                shown.Add(ChallengeCondition.CharacterLock(t).Description);
            }
            foreach (SkillType s in Enum.GetValues(typeof(SkillType)))
            {
                shown.Add(s.Name());
                shown.Add(s.Description());
            }
            shown.Add(ChallengeCondition.NoSkillAllowed().Description);
            shown.Add(ChallengeCondition.ForcedAI(AILevel.Easy).Description);
            shown.Add(ChallengeCondition.StartFloor(5).Description);
            foreach (var r in RelicCatalog.All)
            {
                shown.Add(r.DisplayName);
                shown.Add(r.DisplayDescription);
            }

            CollectionAssert.IsEmpty(missing, "英語にしたとき辞書に無かった文");
            var leftovers = shown.Where(s => Japanese.IsMatch(s ?? "")).ToList();
            CollectionAssert.IsEmpty(leftovers, "英語にしたのに日本語のまま出る文");
        }

        // ---- 英語で実際に出る文の例 (書式の埋め込みと語順) ----

        [Test]
        public void English_ShareTextAndGoal()
        {
            Loc.Use(Loc.English, LoadEnglish());

            string share = ShareTextBuilder.Build(floor: 12, elapsedSeconds: 41.6, isVictory: false,
                playerPosition: 1, enemyPosition: 9);
            StringAssert.StartsWith("Escape9: Caught on Floor 12 (42s)", share);

            Assert.AreEqual("Floors to your best: 3", ResultGoal.NextGoalText(floor: 7, previousBest: 10));
            StringAssert.StartsWith("Next goal: Floor ", ResultGoal.NextGoalText(floor: 7, previousBest: 0));
            Assert.AreEqual("Freeze the Oni for " + GameConfig.BindDurationTurns + " turns", SkillType.Bind.Description());
        }
    }
}
