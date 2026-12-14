namespace Mysterious_Cards.Cards
{
    public sealed class UnitTurnState
    {
        public int TurnNumber { get; private set; }
        public int MovesUsed { get; private set; }
        public int AttacksUsed { get; private set; }
        public bool ActionsSpent { get; private set; }
        public bool HasActed => ActionsSpent || MovesUsed > 0 || AttacksUsed > 0;

        internal void Begin(int number)
        {
            if (number <= TurnNumber)
                return;

            TurnNumber = number;
            MovesUsed = AttacksUsed = 0;
            ActionsSpent = false;
        }

        internal void Move() => MovesUsed++;

        internal void Attack() => AttacksUsed++;

        // 进退场占用整回合。后续即使提高次数上限也不会重新获得行动。
        internal void SpendActions() => ActionsSpent = true;
    }
}
