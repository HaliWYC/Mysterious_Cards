namespace Mysterious_Cards.Cards
{
    public enum DanceStep { None, Entered, Attacked }

    public sealed class UnitTurnState
    {
        public int TurnNumber { get; private set; }
        public int MovesUsed { get; private set; }
        public int StepsMoved { get; private set; }
        public bool HasAttacked { get; private set; }
        public bool MovedAfterAttack { get; private set; }
        public DanceStep Dance { get; internal set; }
        public int AttacksUsed { get; private set; }
        public bool ScryUsed { get; private set; }
        public bool KnivesUsed { get; internal set; }
        public bool ChargeUsed { get; private set; }
        public bool ActionsSpent { get; private set; }
        public bool HasActed => ActionsSpent || KnivesUsed || ScryUsed || ChargeUsed || MovesUsed > 0 || AttacksUsed > 0;

        internal void Restore(int number, int moves, int attacks, bool scry, bool spent, bool chargeUsed,
            int steps, bool hasAttacked, bool movedAfterAttack, DanceStep dance)
        {
            TurnNumber = number;
            MovesUsed = moves;
            StepsMoved = steps;
            HasAttacked = hasAttacked;
            MovedAfterAttack = movedAfterAttack;
            Dance = dance;
            AttacksUsed = attacks;
            ScryUsed = scry;
            ActionsSpent = spent;
            ChargeUsed = chargeUsed;
        }

        internal bool Begin(int number)
        {
            if (number <= TurnNumber)
                return false;

            TurnNumber = number;
            MovesUsed = AttacksUsed = StepsMoved = 0;
            HasAttacked = MovedAfterAttack = false;
            Dance = DanceStep.None;
            ScryUsed = false;
            ChargeUsed = KnivesUsed = false;
            ActionsSpent = false;
            return true;
        }

        internal void Move(int steps)
        {
            MovesUsed++;
            StepsMoved += steps;
            MovedAfterAttack |= HasAttacked;
        }

        // 普攻和多数主动技能共用次数，只有普攻满足攻后移动条件。
        internal void Attack(bool basic = false)
        {
            AttacksUsed++;
            HasAttacked |= basic;
        }

        internal void Scry() => ScryUsed = true;

        internal void UseCharge() => ChargeUsed = true;

        // 进退场占用整回合。后续即使提高次数上限也不会重新获得行动。
        internal void SpendActions() => ActionsSpent = true;
    }
}
