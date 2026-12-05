// PodDeploymentTargetPostProcess.cs
// EDM4U が生成した Podfile に post_install フックを足し、Pods の各ターゲットの最小 iOS を 15.0 へ引き上げる
// iOS ビルド後処理。
//
// 理由: Google-Mobile-Ads-SDK / GoogleUserMessagingPlatform の podspec は最小 iOS 12.0 を宣言しており、
// Pods.xcodeproj の各ターゲットに IPHONEOS_DEPLOYMENT_TARGET=12.0 が入る。Xcode 27 は対応範囲を 15.0〜27.0 に
// 狭めたため、これが警告ではなくエラーになり archive が失敗する (2026-12-05 に実際に踏んだ:
// "The iOS deployment target 'IPHONEOS_DEPLOYMENT_TARGET' is set to 12.0, but the range of supported
// deployment target versions is 15.0 to 27.0.x")。
//
// 順序: EDM4U (IOSResolver) は 40 で Podfile を生成し、50 で pod install する (公式ソースの BUILD_ORDER_GEN_PODFILE /
// BUILD_ORDER_INSTALL_PODS)。その間の 45 で Podfile に追記すれば、pod install がフック込みで走る。
// 15.0 は BuildScripts.IosMinVersion (アプリ本体の最小 iOS) と揃えている。片方を変えたらもう片方も変えること。

#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;

namespace EscapeNine.AdsBuild.Editor
{
    public static class PodDeploymentTargetPostProcess
    {
        private const string MinIosVersion = "15.0"; // BuildScripts.IosMinVersion と同じ値

        private const string PostInstallHook =
            "\n# [PodDeploymentTargetPostProcess] Xcode 27 は最小 iOS 15.0 未満の Pods ターゲットをエラーにするため引き上げる。\n" +
            "post_install do |installer|\n" +
            "  installer.pods_project.targets.each do |target|\n" +
            "    target.build_configurations.each do |config|\n" +
            "      if config.build_settings['IPHONEOS_DEPLOYMENT_TARGET'].to_f < " + MinIosVersion + "\n" +
            "        config.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '" + MinIosVersion + "'\n" +
            "      end\n" +
            "    end\n" +
            "  end\n" +
            "end\n";

        [PostProcessBuild(45)]
        public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }

            string podfilePath = Path.Combine(pathToBuiltProject, "Podfile");
            if (!File.Exists(podfilePath))
            {
                UnityEngine.Debug.LogWarning("[PodDeploymentTargetPostProcess] Podfile が無いためスキップ: " + podfilePath);
                return;
            }

            string podfile = File.ReadAllText(podfilePath);
            // CocoaPods は post_install フックを 2 つ書くとエラーにする。既にあれば足さずに知らせる。
            if (podfile.Contains("post_install"))
            {
                UnityEngine.Debug.LogWarning(
                    "[PodDeploymentTargetPostProcess] Podfile に post_install が既にあるため追記しない。" +
                    "Pods の最小 iOS が " + MinIosVersion + " 未満だと Xcode 27 の archive が失敗するので、既存フックを確認すること。");
                return;
            }

            File.AppendAllText(podfilePath, PostInstallHook);
            UnityEngine.Debug.Log("[PodDeploymentTargetPostProcess] Podfile に Pods の最小 iOS を " + MinIosVersion + " へ揃える post_install を追記しました");
        }
    }
}
#endif
