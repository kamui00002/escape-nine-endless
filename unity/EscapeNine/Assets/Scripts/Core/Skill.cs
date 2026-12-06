// Skill.cs
// Swift 正本からの忠実移植: Models/Skill.swift
// 名前と説明は Loc で引く (英語対応、Swift 0ce1830)

namespace EscapeNine.Core
{
    public static class SkillTypeInfo
    {
        public static string Name(this SkillType type) => type switch
        {
            SkillType.Dash => Loc.T("ダッシュ"),
            SkillType.Diagonal => Loc.T("斜め移動"),
            SkillType.Invisible => Loc.T("透明化"),
            SkillType.Bind => Loc.T("拘束"),
            SkillType.Shield => Loc.T("盾ガード"),
            _ => ""
        };

        public static string Description(this SkillType type) => type switch
        {
            SkillType.Dash => Loc.T("2マス移動できる"),
            SkillType.Diagonal => Loc.T("斜め方向に移動可能"),
            SkillType.Invisible => Loc.T("鬼に当たっても無敵"),
            SkillType.Bind => Loc.F("鬼を%lldターン停止させる", GameConfig.BindDurationTurns),
            SkillType.Shield => Loc.T("次の衝突を1回無効化する"),
            _ => ""
        };
    }

    /// <summary>スキル定義。Swift: struct Skill</summary>
    public readonly struct Skill
    {
        public readonly SkillType Type;
        public readonly string Name;
        public readonly string Description;
        public readonly int MaxUsage;

        public Skill(SkillType type, string name, string description, int maxUsage)
        {
            Type = type;
            Name = name;
            Description = description;
            MaxUsage = maxUsage;
        }
    }
}
