// LocalizationPostProcess.cs
// iOS ビルド後処理: アプリが日本語と英語に対応していることを iOS に伝え、トラッキング許可ダイアログ
// (ATT) の説明文を端末の言語で出す。Swift 正本: InfoPlist.xcstrings (0ce1830) と Localizable の対応言語。
//
// 1) Info.plist に CFBundleLocalizations = [en, ja] を入れる。
//    これが無いと bundle が en しか持たない (CFBundleDevelopmentRegion=en・lproj なし) ため、
//    日本語の端末でも iOS が「このアプリは英語」と判断し、Application.systemLanguage や
//    システムのダイアログが英語側に倒れるおそれがある。
// 2) en.lproj / ja.lproj に InfoPlist.strings (NSUserTrackingUsageDescription) を書き、
//    フォルダ参照としてメイン App ターゲットのリソースへ足す (Unity の PBXProject は
//    variant group を作れないため、.lproj フォルダごと bundle にコピーさせる)。
//    英語・日本語以外の端末は開発言語 (CFBundleDevelopmentRegion=en) の英語になる (Swift と同じ方針)。
//
// 日本語の文は GoogleMobileAdsSettings の userTrackingUsageDescription (Info.plist の既定値) と同じにする。

#if UNITY_IOS
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace EscapeNine.AdsBuild.Editor
{
    public static class LocalizationPostProcess
    {
        private const string TrackingEn = "Allow tracking to help us show more relevant ads and improve the app.";
        private const string TrackingJa = "広告の最適化とアプリ改善のために、トラッキングの許可をお願いします。";

        // ExportCompliancePostProcess (103) より後
        [PostProcessBuild(104)]
        public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }

            // 1) Info.plist の対応言語
            string plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            if (!File.Exists(plistPath))
            {
                UnityEngine.Debug.LogWarning("[LocalizationPostProcess] Info.plist が見つからずスキップ: " + plistPath);
                return;
            }
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            PlistElementArray langs = plist.root.CreateArray("CFBundleLocalizations");
            langs.AddString("en");
            langs.AddString("ja");
            plist.WriteToFile(plistPath);

            // 2) 言語ごとの InfoPlist.strings
            string projPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            var proj = new PBXProject();
            proj.ReadFromFile(projPath);
            string mainTargetGuid = proj.GetUnityMainTargetGuid();

            WriteStrings(proj, mainTargetGuid, pathToBuiltProject, "en", TrackingEn);
            WriteStrings(proj, mainTargetGuid, pathToBuiltProject, "ja", TrackingJa);

            proj.WriteToFile(projPath);
            UnityEngine.Debug.Log("[LocalizationPostProcess] CFBundleLocalizations=[en, ja] と en/ja の InfoPlist.strings (トラッキング許可文) を追加しました");
        }

        private static void WriteStrings(PBXProject proj, string targetGuid, string root, string lang, string trackingText)
        {
            string folder = lang + ".lproj";
            Directory.CreateDirectory(Path.Combine(root, folder));
            string body = "\"NSUserTrackingUsageDescription\" = \"" + Escape(trackingText) + "\";\n";
            // .strings は UTF-8 で読める (Xcode がビルド時にバイナリ plist へ変換する)
            File.WriteAllText(Path.Combine(root, folder, "InfoPlist.strings"), body, new UTF8Encoding(false));

            if (!proj.ContainsFileByProjectPath(folder))
            {
                string guid = proj.AddFolderReference(folder, folder, PBXSourceTree.Source);
                proj.AddFileToBuild(targetGuid, guid);
            }
        }

        private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
#endif
