// Character.cs
// Swift 正本からの忠実移植: Models/Character.swift
// 名前とスキルの文は Loc で引く (英語対応、Swift 0ce1830)。GetCharacter は呼ばれるたびに作るので、言語が決まった後に引かれる

namespace EscapeNine.Core
{
    public static class CharacterTypeInfo
    {
        public static string Name(this CharacterType type) => type switch
        {
            CharacterType.Hero => Loc.T("勇者"),
            CharacterType.Thief => Loc.T("盗賊"),
            CharacterType.Wizard => Loc.T("魔法使い"),
            CharacterType.Elf => Loc.T("エルフ"),
            CharacterType.Knight => Loc.T("ナイト"),
            _ => ""
        };

        public static bool IsFree(this CharacterType type) => type switch
        {
            CharacterType.Hero => true,
            CharacterType.Thief => true,
            _ => false // wizard / elf / knight は有料
        };

        /// <summary>価格 (無料キャラは null)。Swift: CharacterType.price</summary>
        public static int? Price(this CharacterType type) =>
            type.IsFree() ? (int?)null : GameConfig.PremiumCharacterPrice;
    }

    /// <summary>キャラクター定義。Swift: struct Character</summary>
    public readonly struct Character
    {
        public readonly string Id;
        public readonly CharacterType Type;
        public readonly string Name;
        public readonly Skill Skill;
        public readonly bool IsFree;
        public readonly int? Price;
        public readonly string SpriteName;

        public Character(string id, CharacterType type, string name, Skill skill, bool isFree, int? price, string spriteName)
        {
            Id = id;
            Type = type;
            Name = name;
            Skill = skill;
            IsFree = isFree;
            Price = price;
            SpriteName = spriteName;
        }

        /// <summary>種別からキャラを生成。Swift: Character.getCharacter(for:)</summary>
        public static Character GetCharacter(CharacterType type)
        {
            Skill skill;
            switch (type)
            {
                case CharacterType.Hero:
                    skill = new Skill(SkillType.Dash, Loc.T("ダッシュ"), Loc.T("2マス移動できる"), GameConfig.HeroSkillMaxUsage);
                    break;
                case CharacterType.Thief:
                    skill = new Skill(SkillType.Diagonal, Loc.T("斜め移動"), Loc.T("斜め方向に移動可能"), GameConfig.ThiefSkillMaxUsage);
                    break;
                case CharacterType.Wizard:
                    skill = new Skill(SkillType.Invisible, Loc.T("透明化"), Loc.T("鬼に当たっても無敵"), GameConfig.WizardSkillMaxUsage);
                    break;
                case CharacterType.Elf:
                    skill = new Skill(SkillType.Bind, Loc.T("拘束"), Loc.F("鬼を%lldターン停止させる", GameConfig.BindDurationTurns), GameConfig.ElfSkillMaxUsage);
                    break;
                case CharacterType.Knight:
                    skill = new Skill(SkillType.Shield, Loc.T("盾ガード"), Loc.T("次の衝突を1回無効化する"), GameConfig.KnightSkillMaxUsage);
                    break;
                default:
                    skill = new Skill(SkillType.Dash, Loc.T("ダッシュ"), Loc.T("2マス移動できる"), GameConfig.HeroSkillMaxUsage);
                    break;
            }

            return new Character(
                id: type.RawValue(),
                type: type,
                name: type.Name(),
                skill: skill,
                isFree: type.IsFree(),
                price: type.Price(),
                spriteName: type.RawValue()
            );
        }

        public static Character DefaultCharacter => GetCharacter(CharacterType.Hero);
    }
}
