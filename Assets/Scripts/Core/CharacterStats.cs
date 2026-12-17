using System;

namespace Questbound.Core
{
    /// <summary>
    /// Player progression: XP, level, health and derived combat stats.
    /// Equipment bonuses are supplied by the inventory, so this class stays
    /// a pure function of (level, xp, hp, bonuses) and is trivially testable.
    /// </summary>
    public sealed class CharacterStats
    {
        public const int BaseMaxHp = 60;
        public const int BaseAttack = 5;
        public const int BaseDefense = 1;
        public const int HpPerLevel = 12;
        public const int AttackPerLevel = 2;
        public const int DefensePerLevel = 1;

        public int Xp { get; private set; }
        public int Hp { get; private set; }

        public CharacterStats(int xp = 0, int? hp = null)
        {
            Xp = Math.Max(0, xp);
            Hp = hp.HasValue ? ClampHp(hp.Value) : MaxHp;
        }

        /// <summary>Cumulative XP required to reach a level: L2=50, L3=150, L4=300…</summary>
        public static int XpForLevel(int level) => level <= 1 ? 0 : 50 * (level - 1) * level / 2;

        public int Level
        {
            get
            {
                int level = 1;
                while (Xp >= XpForLevel(level + 1)) level++;
                return level;
            }
        }

        public int MaxHp => BaseMaxHp + (Level - 1) * HpPerLevel;
        public int XpIntoLevel => Xp - XpForLevel(Level);
        public int XpForNextLevel => XpForLevel(Level + 1) - XpForLevel(Level);
        public bool IsDead => Hp <= 0;

        public int Attack(int equipmentBonus) =>
            BaseAttack + (Level - 1) * AttackPerLevel + equipmentBonus;

        public int Defense(int equipmentBonus) =>
            BaseDefense + (Level - 1) * DefensePerLevel + equipmentBonus;

        /// <summary>Grants XP; returns how many levels were gained. Levelling up fully heals.</summary>
        public int GainXp(int amount)
        {
            if (amount <= 0) return 0;
            int before = Level;
            Xp += amount;
            int gained = Level - before;
            if (gained > 0) Hp = MaxHp;
            return gained;
        }

        /// <summary>Applies damage after defense; always at least 1. Returns damage dealt.</summary>
        public int TakeDamage(int rawAttack, int equipmentDefenseBonus)
        {
            int dealt = Math.Max(1, rawAttack - Defense(equipmentDefenseBonus));
            Hp = Math.Max(0, Hp - dealt);
            return dealt;
        }

        /// <summary>Heals up to MaxHp; returns the amount actually restored.</summary>
        public int Heal(int amount)
        {
            int before = Hp;
            Hp = ClampHp(Hp + Math.Max(0, amount));
            return Hp - before;
        }

        public void Restore(int xp, int hp)
        {
            Xp = Math.Max(0, xp);
            Hp = ClampHp(hp);
        }

        private int ClampHp(int hp) => Math.Max(0, Math.Min(MaxHp, hp));
    }
}
