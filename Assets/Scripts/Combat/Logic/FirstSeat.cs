using System;

namespace Mysterious_Cards.Combat
{
    public partial class BattleRules
    {
        // 本地和房间共用开局流程。每局取随机种子的低位，不消耗洗牌、占卜的随机序列。
        // 复测时同一种子可复现先手。单人模式或指定布阵可单独覆盖，不必更改牌序。
        internal void BeginMatch(int? fixedFirstPlayer = null)
        {
            int first = fixedFirstPlayer ?? (DeckSeed & 1);
            if (!HasDecks || TurnNumber != 0 || !BeginTurn(first, 1))
                throw new InvalidOperationException("对战首回合初始化失败。");
            OfferStartingAbilities();
        }
    }
}
