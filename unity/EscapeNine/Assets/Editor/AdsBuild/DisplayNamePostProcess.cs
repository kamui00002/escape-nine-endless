// DisplayNamePostProcess.cs
// ホーム画面のアイコンの下に出る名前 (Info.plist の CFBundleDisplayName) を "Escape Nine" にする iOS ビルド後処理。
// Swift 正本: project.pbxproj の INFOPLIST_KEY_CFBundleDisplayName = "Escape Nine"。
//
// 理由: Unity は PlayerSettings.productName をそのまま表示名に書く。productName は bootstrap が作った
// プロジェクト名 "EscapeNineUnity" のままなので、build 24〜27 (25 = 配信中の 1.2.6) はその名前で出ていた。
//
// productName 自体は変えない。.app・実行ファイル・IPA の名前と、Mac 版のセーブの場所
// (com.DefaultCompany.EscapeNineUnity) も一緒に変わってしまうため、表示名だけをここで上書きする。

#if UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace EscapeNine.AdsBuild.Editor
{
    public static class DisplayNamePostProcess
    {
        private const string DisplayName = "Escape Nine";

        // LocalizationPostProcess (104) より後
        [PostProcessBuild(105)]
        public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }

            string plistPath = System.IO.Path.Combine(pathToBuiltProject, "Info.plist");
            if (!System.IO.File.Exists(plistPath))
            {
                UnityEngine.Debug.LogWarning("[DisplayNamePostProcess] Info.plist が見つからずスキップ: " + plistPath);
                return;
            }

            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("CFBundleDisplayName", DisplayName);
            plist.WriteToFile(plistPath);

            UnityEngine.Debug.Log("[DisplayNamePostProcess] CFBundleDisplayName=\"" + DisplayName + "\" を Info.plist に設定しました");
        }
    }
}
#endif
