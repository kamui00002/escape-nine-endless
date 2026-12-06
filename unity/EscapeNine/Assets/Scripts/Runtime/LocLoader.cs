// LocLoader.cs ⭐️
// 起動時に端末の言語を見て、Core の Loc に辞書を入れる (Swift: String Catalog を iOS が自動で選ぶのに相当)。
// 日本語の端末は日本語、それ以外はすべて英語 (Swift と同じ。アプリ内の切替は無い)。
// App.Awake の最初 (どの画面の BuildUI よりも前) に 1 回だけ呼ぶ。

using System;
using EscapeNine.Core;
using UnityEngine;

namespace EscapeNine.Runtime
{
    public static class LocLoader
    {
        /// <summary>Resources からの辞書の場所 (言語コードを付けて読む。例: Localization/en)。</summary>
        public const string ResourceFolder = "Localization/";

        public static void Apply()
        {
            SystemLanguage system = Application.systemLanguage;
            string language = Loc.LanguageFor(system.ToString());

            Loc.OnMissing = key => Debug.LogWarning($"[LocLoader] 訳が無い文 (日本語のまま出す): {key}");

            if (language == Loc.Japanese)
            {
                Loc.UseJapanese();
                Debug.Log($"[LocLoader] 言語 = ja (端末: {system})");
                return;
            }

            TextAsset asset = Resources.Load<TextAsset>(ResourceFolder + language);
            if (asset == null)
            {
                // 辞書が無いまま英語にすると、何も引けない。日本語で動かす方が壊れない
                Debug.LogError($"[LocLoader] 辞書 Resources/{ResourceFolder}{language} が見つからない。日本語で表示する");
                Loc.UseJapanese();
                return;
            }

            try
            {
                var table = LocTableParser.Parse(asset.text);
                Loc.Use(language, table);
                Debug.Log($"[LocLoader] 言語 = {language} (端末: {system}、{table.Count} 件)");
            }
            catch (FormatException e)
            {
                Debug.LogError($"[LocLoader] 辞書 {language} を読めない ({e.Message})。日本語で表示する");
                Loc.UseJapanese();
            }
        }
    }
}
