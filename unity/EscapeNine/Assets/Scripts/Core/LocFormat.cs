// LocFormat.cs ⭐️
// Loc の書式 (Swift の String Catalog と同じ形) を埋める。
//   %@ … 文字列   %lld / %ld / %d … 整数   %% … % そのもの
//   %1$@ / %2$lld … 何番目の値かを指す (英語で語順が変わる文に使う。Swift の英訳がこの形)
// それ以外の % (例: 「25%の確率」) は文字としてそのまま残す。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EscapeNine.Core
{
    public static class LocFormat
    {
        /// <summary>書式の 1 か所 (何番目の値か・種類・文中の位置)。</summary>
        public struct Spec
        {
            public int ArgIndex;   // 0 始まり
            public char Kind;      // '@' = 文字列 / 'd' = 整数
            public int Start;      // 文中の % の位置
            public int Length;     // % から種類の文字までの長さ
        }

        /// <summary>書式の箇所を前から順に取り出す (%% は含めない)。</summary>
        public static List<Spec> Parse(string template)
        {
            var specs = new List<Spec>();
            if (string.IsNullOrEmpty(template)) return specs;

            int sequential = 0;
            int i = 0;
            while (i < template.Length)
            {
                if (template[i] != '%') { i++; continue; }

                if (i + 1 < template.Length && template[i + 1] == '%') { i += 2; continue; }

                if (TryReadSpec(template, i, out int argPos, out char kind, out int length))
                {
                    int index = argPos > 0 ? argPos - 1 : sequential++;
                    specs.Add(new Spec { ArgIndex = index, Kind = kind, Start = i, Length = length });
                    i += length;
                }
                else
                {
                    i++; // 書式でない % は文字として扱う
                }
            }
            return specs;
        }

        /// <summary>書式に値を埋める。値が足りない箇所は書式のまま残す。</summary>
        public static string Format(string template, params object[] args)
        {
            if (string.IsNullOrEmpty(template)) return template;
            args = args ?? Array.Empty<object>();

            var sb = new StringBuilder(template.Length + 16);
            int sequential = 0;
            int i = 0;
            while (i < template.Length)
            {
                char c = template[i];
                if (c != '%') { sb.Append(c); i++; continue; }

                if (i + 1 < template.Length && template[i + 1] == '%')
                {
                    sb.Append('%');
                    i += 2;
                    continue;
                }

                if (TryReadSpec(template, i, out int argPos, out _, out int length))
                {
                    int index = argPos > 0 ? argPos - 1 : sequential++;
                    if (index < args.Length) sb.Append(ToText(args[index]));
                    else sb.Append(template, i, length);
                    i += length;
                }
                else
                {
                    sb.Append('%');
                    i++;
                }
            }
            return sb.ToString();
        }

        // 数字は端末の地域設定に左右されないよう InvariantCulture で書く (桁区切りなどが混ざらない)
        private static string ToText(object value)
        {
            if (value == null) return string.Empty;
            if (value is IFormattable f) return f.ToString(null, CultureInfo.InvariantCulture);
            return value.ToString();
        }

        // start は '%' の位置。読めたら順番 (無ければ 0)・種類・長さを返す。
        private static bool TryReadSpec(string s, int start, out int argPos, out char kind, out int length)
        {
            argPos = 0;
            kind = '\0';
            length = 0;

            int i = start + 1;

            // 順番つき (%2$lld)
            int digitsStart = i;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            if (i > digitsStart)
            {
                if (i < s.Length && s[i] == '$')
                {
                    argPos = int.Parse(s.Substring(digitsStart, i - digitsStart), CultureInfo.InvariantCulture);
                    if (argPos <= 0) return false;
                    i++;
                }
                else
                {
                    return false; // 「25%」の後に数字が続くような文は書式ではない
                }
            }

            if (i < s.Length && s[i] == '@')
            {
                kind = '@';
                length = i + 1 - start;
                return true;
            }
            if (Matches(s, i, "lld")) { kind = 'd'; length = i + 3 - start; return true; }
            if (Matches(s, i, "ld")) { kind = 'd'; length = i + 2 - start; return true; }
            if (i < s.Length && s[i] == 'd') { kind = 'd'; length = i + 1 - start; return true; }
            return false;
        }

        private static bool Matches(string s, int at, string token)
        {
            return at + token.Length <= s.Length && string.CompareOrdinal(s, at, token, 0, token.Length) == 0;
        }
    }
}
