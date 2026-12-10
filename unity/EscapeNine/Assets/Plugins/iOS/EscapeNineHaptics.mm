// EscapeNineHaptics.mm
// 振動 (ハプティクス) のネイティブブリッジ。C# 側 (Runtime/Haptics/HapticsService.cs) から P/Invoke で呼ばれる。
// Swift 正本: Utilities/HapticsHelper.swift の impact(style)
//   (設定オフの判定は C# 側。ここでは端末の「視差効果を減らす」を見て UIImpactFeedbackGenerator を鳴らす)。

#import <UIKit/UIKit.h>

// Unity の画面のビュー (生成 Xcode の Classes/Unity/UnityInterface.h と同じ宣言。実体は UnityAppController.mm)
extern "C" UIView* UnityGetGLView(void);

extern "C" {

// style は C# の HapticStyle と同じ数: 0=light 1=medium 2=heavy 3=rigid
void EscapeNineHapticImpact(int style)
{
    // Swift: guard !UIAccessibility.isReduceMotionEnabled else { return }
    if (UIAccessibilityIsReduceMotionEnabled()) return;

    UIImpactFeedbackStyle feedbackStyle;
    switch (style) {
        case 1: feedbackStyle = UIImpactFeedbackStyleMedium; break;
        case 2: feedbackStyle = UIImpactFeedbackStyleHeavy; break;
        case 3: feedbackStyle = UIImpactFeedbackStyleRigid; break;
        default: feedbackStyle = UIImpactFeedbackStyleLight; break;
    }

    // initWithStyle: は非推奨予定 (SDK のヘッダーで API_TO_BE_DEPRECATED、後継は +feedbackGeneratorWithStyle:forView:)。17.5 以上は後継でビューにひも付けて作る
    UIImpactFeedbackGenerator *generator = nil;
    if (@available(iOS 17.5, *)) {
        UIView *view = UnityGetGLView();
        if (view != nil) {
            generator = [UIImpactFeedbackGenerator feedbackGeneratorWithStyle:feedbackStyle forView:view];
        }
    }
    if (generator == nil) {
        generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:feedbackStyle];
    }
    [generator impactOccurred];
}

}
