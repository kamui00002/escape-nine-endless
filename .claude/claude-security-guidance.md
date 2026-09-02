# Security guidance（escape-nine-endless 固有）

共通コア（iOS / Firebase / Swift の脅威モデル・チェックリスト）は `~/.claude/claude-security-guidance.md`。
security-guidance プラグインは User 側とプロジェクト側の**両方を追記マージ**するため、
ここには escape-nine-endless 固有分のみを書く（共通部分をコピーすると同じ文面が二重に載る）。

## Firestore / Firebase 認可（補足）
- 共通コアの「認証失敗を握りつぶさない」は、`signInAnonymously` 等の匿名サインイン失敗にも明示的に適用する（サイレントフェイル禁止）。失敗時はリトライ + 機能制限 + ユーザー通知のいずれかで誠実に扱う。
