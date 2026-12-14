using System;
using System.Collections.Generic;
using Mysterious_Cards.Ability;

namespace Mysterious_Cards.Cards
{
    [Serializable]
    public struct UnitStatModifiers
    {
        public int MaxHealth;
        public int Attack;

        public int MovementRange;
        public int MovesPerTurn;
        public int AttacksPerTurn;
        public int AbilityRange;
    }

    public class UnitDefinition : CardDefinition
    {
        public int BaseMaxHealth { get; }
        public int BaseAttack { get; }
        public int BaseArmor { get; }

        public int BaseMovementRange { get; }
        public int BaseMovesPerTurn { get; }
        public int BaseAttacksPerTurn { get; }
        public int BaseAbilityRange { get; }
        public ActionType ActionType { get; }
        public IReadOnlyList<CreatureType> CreatureTypes { get; }

        public UnitDefinition(string cardId, int baseMaxHealth, int baseAttack, int baseArmor, int baseMovementRange,
            int baseMovesPerTurn, int baseAttacksPerTurn, int baseAbilityRange,
            IEnumerable<AbilityDefinition> abilities, ActionType actionType = ActionType.Melee,
            ResourceCost baseCost = default, CardRarity cardRarity = CardRarity.Standard,
            CardAffiliation? cardAffiliation = null, IEnumerable<CreatureType> creatureTypes = null)
            : base(cardId, abilities, CardType.Unit, baseCost, cardRarity, cardAffiliation)
        {
            if (baseMaxHealth <= 0)
                throw new ArgumentOutOfRangeException(nameof(baseMaxHealth));

            if (baseAttack < 0 ||
                baseArmor < 0 ||
                baseMovementRange < 0 ||
                baseMovesPerTurn < 0 ||
                baseAttacksPerTurn < 0 ||
                baseAbilityRange < 0)
            {
                throw new ArgumentException("基础攻击、护甲、范围和行动次数不能为负数。");
            }

            if (!Enum.IsDefined(typeof(ActionType), actionType))
                throw new ArgumentOutOfRangeException(nameof(actionType));

            var tags = new List<CreatureType>();
            foreach (var tag in creatureTypes ?? Array.Empty<CreatureType>())
            {
                if (tag == CreatureType.Unspecified || !Enum.IsDefined(typeof(CreatureType), tag) || tags.Contains(tag))
                    throw new ArgumentException($"无效或重复的生物标签 {tag}。", nameof(creatureTypes));

                tags.Add(tag);
            }

            BaseMaxHealth = baseMaxHealth;
            BaseAttack = baseAttack;
            BaseArmor = baseArmor;

            BaseMovementRange = baseMovementRange;
            BaseMovesPerTurn = baseMovesPerTurn;
            BaseAttacksPerTurn = baseAttacksPerTurn;
            BaseAbilityRange = baseAbilityRange;
            ActionType = actionType;
            CreatureTypes = tags.AsReadOnly();
        }
    }
}
