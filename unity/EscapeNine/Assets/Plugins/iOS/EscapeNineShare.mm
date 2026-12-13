// EscapeNineShare.mm
// 共有シートのネイティブブリッジ。C# 側 (Runtime/Share/ShareService.cs) から P/Invoke で呼ばれる。
// Swift 正本: Views/Components/ShareSheet.swift (UIActivityViewController(activityItems:, applicationActivities: nil))。
// iPad は popover で出すため sourceView / sourceRect が要る (無いと落ちる)。画面の真ん中から出す (Unity だけの差)。

#import <UIKit/UIKit.h>

// Unity の画面の ViewController (生成 Xcode の Classes/Unity/UnityInterface.h と同じ宣言。実体は UnityAppController.mm)
extern "C" UIViewController* UnityGetGLViewController(void);

extern "C" {

// 共有シートを出せたら true。text が NULL・空、または出す元が無いときは何もせず false。
bool EscapeNineShareText(const char* text)
{
    if (text == NULL || text[0] == '\0') return false;
    NSString *message = [NSString stringWithUTF8String:text];
    if (message == nil || message.length == 0) return false;

    // 一番上に出ている画面から出す (すでに何か出ているとき、下から出そうとしても出ない)
    UIViewController *top = UnityGetGLViewController();
    while (top != nil && top.presentedViewController != nil) {
        top = top.presentedViewController;
    }
    if (top == nil) return false;

    UIActivityViewController *sheet =
        [[UIActivityViewController alloc] initWithActivityItems:@[message] applicationActivities:nil];

    UIPopoverPresentationController *popover = sheet.popoverPresentationController;
    if (popover != nil) {
        UIView *view = top.view;
        popover.sourceView = view;
        popover.sourceRect = CGRectMake(CGRectGetMidX(view.bounds), CGRectGetMidY(view.bounds), 1, 1);
        popover.permittedArrowDirections = (UIPopoverArrowDirection)0;
    }

    [top presentViewController:sheet animated:YES completion:nil];
    return true;
}

}
