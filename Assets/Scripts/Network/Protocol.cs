namespace Mysterious_Cards.Combat
{
    // These field names are the wire format shared by Unity and the independent host.
    public sealed class RoomRequest
    {
        public string Op, Code, Token, Entry;
        // 仅 ready 使用，同时为空时沿用该座位的测试套牌和开局选技。
        public string[] Deck, ClownDeck;
        public string Ability;
        public int Index, Version = -1;
        // divinationSeen 确认一批结果已看完。掉线会改变 Version，但不改变这批结果的编号。
        public int DivinationId;
        public int[] Order;
        public bool Seal;
        public BattleAction Action;
    }

    public sealed class RoomReply
    {
        public string Op, Code, Token, Error, ErrorCode, Phase, Cause;
        public bool SupportsDecks, SupportsClownDeck;
        public int Seat, Version, Round;
        // 0 表示没有暂停。大于 0 时双方按 LastResult 的顺序展示本批占卜。
        public int DivinationId;
        // 服务端在本次状态广播时的剩余时长，避免依赖两台机器的系统时钟一致。
        public int TurnRemainingMs;
        public bool[] Online, Ready;
        public BattleSnapshot State;
        public BattleAction Action;
    }
}
