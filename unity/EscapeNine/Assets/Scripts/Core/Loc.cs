// Loc.cs ⭐️
// 画面に出す文の翻訳 (日本語 / 英語)。Swift 正本: Localizable.xcstrings (0ce1830、String Catalog)。
//
// 2026-12-06 持ち主の判断で、Unity Localization パッケージは使わず「自前の辞書」にした。
// - キーは日本語の文。書式も Swift と同じ %@ / %lld を使う (Swift の英訳をそのまま取り込めるように)
// - 辞書を読み込んでいないとき (= 日本語) はキーをそのまま返す。既存のテストと Sim の出力は変わらない
// - 引くのは表示する直前。static の初期化や const で引かない (言語が決まる App.Awake より前に
//   型が読まれることがあり、そのときは日本語のまま固まってしまうため)
// - JSON の読み込みと端末の言語の判定は Runtime (LocLoader) が行う。Core は UnityEngine を参照しない
// - 言語は端末の設定だけで決める (Swift と同じ。アプリ内の切替は無い、2026-12-06 持ち主の判断)

using System;
using System.Collections.Generic;

namespace EscapeNine.Core
{
    /// <summary>画面に出す文を、今の言語の文に引き直す。</summary>
    public static class Loc
    {
        public const string Japanese = "ja";
        public const string English = "en";

        // null = 日本語 (キーがそのまま答え)
        private static Dictionary<string, string> _table;
        private static readonly HashSet<string> ReportedMissing = new HashSet<string>();

        /// <summary>今の言語 ("ja" / "en")。</summary>
        public static string Language { get; private set; } = Japanese;

        /// <summary>
        /// 辞書に無いキーを引いたときに、キーごとに 1 回だけ呼ばれる (Runtime がログに出す)。
        /// 無いときは日本語のまま出す (空白になるより、気づける方がよいため)。
        /// </summary>
        public static Action<string> OnMissing;

        /// <summary>
        /// 端末の言語の名前 (Unity の SystemLanguage を文字列にしたもの) から、使う言語を決める。
        /// Swift と同じく、日本語の端末は日本語、それ以外はすべて英語。
        /// </summary>
        public static string LanguageFor(string systemLanguageName)
        {
            return systemLanguageName == "Japanese" ? Japanese : English;
        }

        /// <summary>日本語にする (辞書を外す)。テストの後片付けにも使う。</summary>
        public static void UseJapanese()
        {
            _table = null;
            Language = Japanese;
            ReportedMissing.Clear();
        }

        /// <summary>辞書 (日本語の文 → その言語の文) を入れて、その言語にする。</summary>
        public static void Use(string language, Dictionary<string, string> table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            _table = table;
            Language = language;
            ReportedMissing.Clear();
        }

        /// <summary>文を引く。書式 (%@ / %lld) は埋めない。</summary>
        public static string T(string ja)
        {
            if (_table == null || ja == null) return ja;
            if (_table.TryGetValue(ja, out string translated)) return translated;

            if (ReportedMissing.Add(ja)) OnMissing?.Invoke(ja);
            return ja;
        }

        /// <summary>
        /// 書式つきの文を引いて、値を埋める。例: Loc.F("%lld階", 12) → "12階" / "Floor 12"。
        /// 語順は言語ごとに変わってよい (英訳側は %2$lld のように順番を指せる)。
        /// </summary>
        public static string F(string ja, params object[] args)
        {
            return LocFormat.Format(T(ja), args);
        }
    }
}
