// LocTableParser.cs ⭐️
// 翻訳の辞書ファイル (Resources/Localization/en.json) を読む。
// 形は文字列だけの平らなオブジェクト {"日本語の文": "English", ...}。
// Unity の JsonUtility は辞書を読めないので、ここで読む (Core に置くと dotnet test でも本物のファイルを確かめられる)。
// 同じキーが 2 回出たら FormatException にする (後の方で黙って上書きされると気づけないため)。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EscapeNine.Core
{
    public static class LocTableParser
    {
        public static Dictionary<string, string> Parse(string json)
        {
            if (json == null) throw new FormatException("辞書の中身が空です");

            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            int i = 0;
            SkipSpace(json, ref i);
            Expect(json, ref i, '{');
            SkipSpace(json, ref i);

            if (Peek(json, i) == '}')
            {
                i++;
            }
            else
            {
                while (true)
                {
                    SkipSpace(json, ref i);
                    string key = ReadString(json, ref i);
                    SkipSpace(json, ref i);
                    Expect(json, ref i, ':');
                    SkipSpace(json, ref i);
                    string value = ReadString(json, ref i);

                    if (table.ContainsKey(key))
                    {
                        throw new FormatException("同じキーが 2 回あります: " + key);
                    }
                    table.Add(key, value);

                    SkipSpace(json, ref i);
                    char c = Peek(json, i);
                    if (c == ',') { i++; continue; }
                    if (c == '}') { i++; break; }
                    throw new FormatException("',' か '}' が要る位置です (" + i + " 文字目)");
                }
            }

            SkipSpace(json, ref i);
            if (i != json.Length) throw new FormatException("'}' の後に余分な文字があります (" + i + " 文字目)");
            return table;
        }

        private static char Peek(string s, int i) => i < s.Length ? s[i] : '\0';

        private static void SkipSpace(string s, ref int i)
        {
            // 先頭の BOM も読み飛ばす (エディタによっては付く)
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '﻿')) i++;
        }

        private static void Expect(string s, ref int i, char c)
        {
            if (Peek(s, i) != c) throw new FormatException("'" + c + "' が要る位置です (" + i + " 文字目)");
            i++;
        }

        private static string ReadString(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("文字列が閉じていません");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }

                if (i >= s.Length) throw new FormatException("文字列が閉じていません");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("\\u の後が 4 桁ありません");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default:
                        throw new FormatException("読めないエスケープです: \\" + e);
                }
            }
        }
    }
}
