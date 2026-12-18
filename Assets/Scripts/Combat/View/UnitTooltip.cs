using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 仅在达到悬停延迟时整理一次文字。CombatUI 在对局或语言改变时丢弃这份快照。
    internal sealed class UnitTooltip
    {
        internal const float Width = 328;
        internal const float JournalSkillsTop = 239;
        internal const float StatusHeight = 22;
        // 英雄会叠加多个序列的词条，适当加宽，优先保留正文字号。
        internal float PanelWidth => History != null || FireTile || IsMaterial ? Width : Unit?.IsHero == true ? 384 : 356;
        internal readonly UnitState Unit;
        internal readonly HandCard Hand;
        internal readonly BattleJournal.Entry History;
        internal CardDefinition PreviewCard => Hand?.Card ?? History?.SourceCard;
        internal readonly int MaterialOwner = -1;
        internal bool IsMaterial => MaterialOwner >= 0 || Unit?.IsNeutralCreature == true;
        internal readonly bool FireTile;
        internal readonly string[] FireInfo = System.Array.Empty<string>();
        internal readonly string Gold;
        internal readonly string Spirit;
        internal readonly (string text, float height)[] Description;
        internal readonly bool Blocked, CounterRisk;
        internal readonly string Name;
        internal readonly string InspectHint;
        internal readonly string Owner;
        internal readonly string Hint;
        internal readonly string Health;
        internal readonly string Attack;
        internal readonly string Armor;
        internal readonly string[] Values;
        internal readonly string[] Labels;
        internal readonly string[] Statuses;
        private readonly bool hasCharges;
        internal readonly List<(string text, float height)> SkillLines = new();
        internal readonly CardEffectText Effects;
        private readonly List<DeckKeyword> keywords = new();
        internal IReadOnlyList<DeckKeyword> Keywords => keywords;
        internal readonly List<(string text, float height)> KeywordLines = new();
        private float SkillsHeight => SkillLines.Sum(line => line.height + 8);
        internal float KeywordHeight { get; private set; }
        internal float ExtraHeight => PreviewCard == null ? 0 :
            Mathf.Max(0, Description.Sum(line => line.height) - (PreviewCard is UnitDefinition ? 1 : 2) * StatusHeight);
        internal float CardHeight => (PreviewCard is UnitDefinition ? JournalSkillsTop + SkillsHeight + 8 : 149) + ExtraHeight + KeywordHeight;

        internal readonly string SkillTitle;
        internal readonly string SkillNote;
        internal bool AtPortrait { get; private set; }
        internal readonly string StatusTitle;
        internal Rect Bounds { get; private set; }
        internal float Scale { get; private set; }
        internal Vector2 Anchor { get; private set; }

        private void AddBlock(string text, BoardOverlay overlay)
        {
            float height = overlay.KeywordLineHeight(text, PanelWidth - 32);
            KeywordHeight += (KeywordLines.Count == 0 ? 6 : 0) + height + 8;
            KeywordLines.Add((text, height));
        }

        private void AddWarning(DeckKeyword warning, BoardOverlay overlay)
        {
            if (keywords.Contains(warning)) return;
            keywords.Add(warning);
            AddBlock(warning.Summary, overlay);
        }

        private UnitTooltip(CardDefinition card, CombatText terms, BoardOverlay overlay, UnitState source = null,
            BattleJournal.Entry history = null)
        {
            Unit = source;
            History = history;
            Name = history?.Source is UnitState { IsHero: true } hero && card is UnitDefinition heroCard
                ? terms.HeroName(hero.OwnerId, heroCard.Rank) : terms.Text("test." + card.CardId);
            InspectHint = terms.Text("test.zoom");
            Effects = new CardEffectText(card, terms, source, history?.Source as UnitState);
            keywords.AddRange(Effects.Keywords);
            // 日志在独立栏位逐项绘制完整能力，避免在下方重复同一段效果。
            if (history == null)
            {
                foreach (var block in Effects.HoverBlocks()) AddBlock(block, overlay);
            }
            else
            {
                foreach (var keyword in keywords) AddBlock(keyword.Summary, overlay);
            }
            if (card is not UnitDefinition unit) return;
            hasCharges = unit.ChargeRules.Count > 0 || unit.Abilities.Any(a => a.ChargeCost > 0);
            Labels = new[] { terms.Text("test.moves"), terms.Text("test.attacks"),
                terms.Text("test.steps"), terms.Text("test.range") };
            SkillTitle = terms.Text("test.skills");
            if (history == null) return;
            foreach (var line in Effects.SkillBlocks().DefaultIfEmpty(terms.Text("test.noSkills")))
                SkillLines.Add((line, overlay.KeywordLineHeight(line, PanelWidth - 32)));
        }

        internal UnitTooltip(UnitState unit, CombatText terms, BoardOverlay overlay, string hint, BattleRules battle)
            : this(unit.Card, terms, overlay, unit)
        {
            FireInfo = FireLines(battle, battle.Board.Position(unit), terms, true);
            Name = terms.UnitName(unit);
            if (unit.HeroSequence is SequenceRank rank && unit.Card.CardAffiliation.Type == CardAffiliationType.Pathway)
                SkillTitle = terms.Text("pathway." + unit.Card.CardAffiliation.Pathway) + "  ·  " +
                    string.Format(terms.Text("test.sequence"), (int)rank);
            var dream = unit.Card.Abilities.FirstOrDefault(a => a.IsDream);
            if (unit.AdvancingTurns > 0)
                SkillNote = terms.Text("test.restHero");
            else if (dream != null)
                SkillNote = terms.Text("test.dreamActive");
            else if (unit.IsHero && unit.Card.Abilities.Any(a => a.IsScry))
                SkillNote = terms.Text("test.scryLock");
            string type = terms.Text(unit.Definition.ActionType == ActionType.Ranged ? "test.ranged" : "test.melee");
            Owner = terms.OwnerName(unit.OwnerId) + "  ·  " + type;
            Hint = unit.AdvancingTurns > 0 ? string.Format(terms.Text("test.advancingTurns"), unit.AdvancingTurns) :
                unit.IsDreaming ? terms.Text("test.dreamSleep") :
                unit.IsSleeping && !unit.IsOffBoard ? terms.Text("test.sleep") : hint;
            Health = terms.Text("board.health") + $"  {unit.CurrentHealth}/{unit.MaxHealth}";
            Attack = terms.Text("board.attack") + "  " + unit.Attack;
            Armor = terms.Text("board.armor") + "  " + unit.CurrentArmor;
            Values = new[] { $"{unit.MovesLeft} / {unit.MaxMovesPerTurn}", $"{unit.AttacksLeft} / {unit.MaxAttacksPerTurn}",
                unit.MovementRange.ToString(), unit.DisplayRange.ToString() };

            StatusTitle = terms.Text("test.state");
            var statuses = unit.Statuses.Select(terms.Status).GroupBy(s => s)
                .Select(g => g.Count() == 1 ? g.Key : g.Key + "  ×" + g.Count());
            if (unit.DigestionLimit > 0)
            {
                string progress = terms.Text("test.digestionProgress") + $"  {unit.Digestion}/{unit.DigestionLimit}";
                if (unit.ScryAffectsDigestion && dream == null)
                    progress += "    ·    " + string.Format(terms.Text("test.scryChain"), unit.ConsecutiveFailures);
                if (!unit.DigestionComplete)
                    statuses = statuses.Prepend(string.Format(terms.Text("test.scryProgress"), unit.Definition.DigestionInterval));
                string rule = unit.DigestionComplete ? terms.Text("test.advanceLocked") :
                    !unit.ScryAffectsDigestion ? terms.Text("test.scryIndependent") :
                    dream == null ? terms.Text("test.scryProgressRule") :
                    string.Format(terms.Text("test.dreamProgress"), dream.Effects[0].Amount);
                statuses = statuses.Prepend(rule).Prepend(progress);
            }
            if (unit.IsClown)
            {
                var completed = new[] { ClownAct.Safe, ClownAct.Precision, ClownAct.Dance }
                    .Where(act => (unit.CompletedActs & act) != 0).Select(act => terms.Text("act." + act));
                statuses = statuses.Prepend(terms.Text("test.clownAct") + " · " +
                    (unit.CompletedActs == ClownAct.None ? terms.Text("test.actRule") :
                    terms.Text("log.ClownAct") + " · " + string.Join(" / ", completed)));
            }
            if (unit.CrisisPrimed)
                statuses = statuses.Prepend(terms.Text("test.primed"));
            bool own = battle.ViewerId == unit.OwnerId;
            if (unit.HasPendingPrediction)
                statuses = statuses.Prepend(own && unit.PendingPrediction is CardType prediction ? string.Format(terms.Text("test.forecast"),
                    terms.Text("test.predict" + prediction)) : terms.Text("test.waitForecast"));
            if (own && unit.IsHero)
                foreach (var typeId in BattleRules.PredictionTypes)
                {
                    int count = battle.Player(unit.OwnerId).CounterCount(typeId);
                    if (count > 0)
                        statuses = statuses.Prepend(string.Format(terms.Text("test.backlash"),
                            terms.Text("test.predict" + typeId), count));
                }
            // 场外英雄的每个入口独立判定，不能把一个被守住的入口算作整行受保护。
            if (unit.IsOffBoard)
            {
                int protectedCount = 0;
                for (int column = 0; column < BoardState.Columns; column++)
                    if (battle.Board.TauntProtector(BoardState.Reserve(unit.OwnerId, column)) >= 0)
                        protectedCount++;
                if (protectedCount > 0)
                    statuses = statuses.Prepend(string.Format(terms.Text("test.tauntEntrances"), protectedCount, BoardState.Columns));
            }
            else if (battle.Board.At(battle.Board.TauntProtector(battle.Board.Position(unit))) is { } protector)
                statuses = statuses.Prepend(string.Format(terms.Text("test.tauntProtection"), terms.UnitName(protector), protector.Id));
            if (hasCharges)
                statuses = statuses.Prepend(terms.ChargeBalance(unit));
            if (unit.TemporaryMovement > 0)
                statuses = statuses.Prepend(string.Format(terms.Text("test.temporaryMovement"), unit.TemporaryMovement));
            if (unit.IsStealthed)
            {
                if (unit.HasKeyword(UnitKeyword.Vigil))
                    statuses = statuses.Prepend(terms.Text("test.tauntSuppressed"));
                statuses = statuses.Prepend(terms.StealthTime(unit.StealthTurns));
            }
            if (unit.HasShield)
                statuses = statuses.Prepend(terms.Text("test.shieldStatus"));
            Statuses = statuses.DefaultIfEmpty(terms.Text("test.none")).ToArray();
        }

        // 火是地格效果。按受影响的一方读取各自的有效伤害和次数，不把火算成单位的负面状态。
        private static string[] FireLines(BattleRules battle, int cell, CombatText terms, bool includeName,
            UnitState creature = null)
        {
            if (!BoardState.Contains(cell) || !battle.IsBurning(cell))
                return System.Array.Empty<string>();
            var lines = new List<string>(2);
            string prefix = includeName ? terms.Text("effect.Fire") + "   " : "";
            for (int id = 0; id < 2; id++)
                if ((creature == null ? battle.FireAt(cell, id) : battle.FireFor(creature, id)) is { } zone)
                    lines.Add(prefix + string.Format(terms.Text("test.fireTurns"), terms.OwnerName(id), zone.Damage, zone.RemainingFor(id)));
            return lines.ToArray();
        }

        // 地格和材料共用卡牌悬停逻辑，不显示行动栏或技能栏。
        internal UnitTooltip(BattleRules battle, int cell, CombatText terms, UnitState creature)
        {
            Unit = creature;
            MaterialOwner = creature?.OwnerId ?? battle.RoseOwnerAt(cell);
            FireInfo = FireLines(battle, cell, terms, IsMaterial, creature);
            if (!IsMaterial)
            {
                FireTile = true;
                Name = terms.Text("effect.Fire");
                return;
            }
            Owner = terms.OwnerName(MaterialOwner);
            Name = creature == null ? terms.Text("test." + AdvancementRecipe.RoseCardId) : terms.UnitName(creature);
            if (creature != null)
                Health = terms.Text("board.health") + $"  {creature.CurrentHealth}/{creature.MaxHealth}";
            if (creature?.IsNeutralCreature == true)
                return;
            var progress = battle.Materials(MaterialOwner);
            int turns = creature == null ? progress.RoseTurns : progress.GoatTurns;
            Hint = turns > 0 ? string.Format(terms.Text("test.materialRefresh"), turns) : "";
        }

        // 手牌只读取定义。打出费用与技能费用分开，未部署的角色没有行动余量或状态。
        internal UnitTooltip(HandCard copy, CombatText terms, BoardOverlay overlay, string hint,
            FailureReason reason, UnitState firstAlly, bool counterRisk, int damageBonus = 0) : this(terms, overlay, copy.Card, firstAlly)
        {
            Hand = copy;
            if (damageBonus > 0)
            {
                int baseDamage = copy.Card.Abilities.SelectMany(a => a.Effects).First(e => e.Type == EffectType.Damage).Amount;
                string line = string.Format(terms.Text("test.grownDamage"), baseDamage + damageBonus, damageBonus);
                Description = overlay.TooltipLines(line, 186, StatusHeight).Concat(Description).ToArray();
                AddBlock(line, overlay);
            }
            Blocked = reason != FailureReason.None;
            Hint = !Blocked ? hint : terms.Text(reason == FailureReason.Occupied ? "test.deploymentFull" : "fail." + reason);
            CounterRisk = counterRisk;
            if (counterRisk)
            {
                AddWarning(terms.ArchiveKeywords["keyword.Counter"], overlay);
                if (!Blocked)
                    Hint = terms.Text("test.counterRisk");
            }
            if (copy.IsSealed)
                AddWarning(terms.ArchiveKeywords["keyword.Seal"], overlay);
        }

        // 历史记录按当时的卡牌定义显示，不引用当前手牌、实时属性或私有的占卜选择。
        internal UnitTooltip(BattleJournal.Entry entry, CombatText terms, BoardOverlay overlay)
            : this(terms, overlay, entry.SourceCard, null, entry) { }

        private UnitTooltip(CombatText terms, BoardOverlay overlay, CardDefinition card,
            UnitState firstAlly, BattleJournal.Entry history = null) : this(card, terms, overlay, history: history)
        {
            if (history?.Source is UnitState { IsHero: true } && card is UnitDefinition hero)
            {
                Gold = terms.Text("pathway." + hero.CardAffiliation.Pathway);
                Spirit = string.Format(terms.Text("test.sequence"), (int)hero.Rank);
            }
            else
            {
                Gold = card.BaseCost.Gold + " " + terms.Text("test.gold");
                Spirit = card.BaseCost.Spirituality + " " + terms.Text("test.spirit");
            }
            var description = Effects.Introduction;
            if (card is UnitDefinition unit)
            {
                Health = terms.Text("board.health") + "  " + unit.BaseMaxHealth;
                Attack = terms.Text("board.attack") + "  " + unit.BaseAttack;
                Armor = terms.Text("board.armor") + "  " + unit.BaseArmor;
                Values = new[] { unit.BaseMovesPerTurn.ToString(), unit.BaseAttacksPerTurn.ToString(),
                    unit.BaseMovementRange.ToString(), unit.BaseAbilityRange.ToString() };
            }
            else
            {
                if (card.IsAutomaticEvent && firstAlly != null &&
                    card.Abilities.Any(a => a.Targets.Contains(AbilityTargetType.FirstAlly)))
                {
                    string target = terms.Text("test.first") + "  ·  " + terms.UnitName(firstAlly) + "  #" + firstAlly.Id;
                    description += "\n" + target;
                    AddBlock(target, overlay);
                }
            }
            Description = overlay.TooltipLines(description, 186, StatusHeight);
        }

        internal void PlaceHero(Rect portrait, bool lower)
        {
            AtPortrait = true;
            Scale = Mathf.Min(1, 605 / UnitHeight);
            float height = Scale * UnitHeight;
            Bounds = new Rect(portrait.xMin, lower ? portrait.yMin - height - 29 : portrait.yMax + 29,
                PanelWidth * Scale, height);
            Anchor = new Vector2(portrait.width / (2 * Scale), lower ? UnitHeight : 0);
        }

        internal bool HasWarning => Blocked || CounterRisk;
        private float UnitHeight => StatusHeight * FireInfo.Length + (FireTile ? 54 : IsMaterial ? 98 :
            46 + KeywordHeight + (HasWarning ? 28 : 0));

        // 对准旋转后的牌面上边中点，整条扇面的最高角都在提示下方。
        internal void PlaceHand(Rect screen, int index, int count, float lift)
        {
            var slot = HandFan.Slot(screen, index, count, false, lift);
            var rotation = Quaternion.Euler(0, 0, HandFan.Angle(index, count, false));
            var edge = slot.center + (Vector2)(rotation * Vector2.down) * (slot.height / 2);
            float bottom = screen.yMax - 58 - lift - 12;
            float height = UnitHeight;
            Scale = Mathf.Min(1, (bottom - screen.yMin - 32) / height);
            var size = new Vector2(PanelWidth, height) * Scale;
            float x = Mathf.Clamp(edge.x - size.x / 2, screen.xMin + 264, screen.xMax - 214 - size.x);
            Bounds = new Rect(new Vector2(x, bottom - size.y), size);
            Anchor = new Vector2((edge.x - x) / Scale, height);
        }

        // 只在提示出现或窗口改变时查一次。紧贴当前牌的左右两侧择优放置，避免指向相邻牌。
        internal void Place(Rect screen, BoardView board, int cell, bool commands)
        {
            var card = board.CardBounds(cell);
            float height = UnitHeight;
            Scale = Mathf.Min(1, (screen.height - 264) / height);
            var size = new Vector2(PanelWidth, height) * Scale;
            int best = int.MaxValue;

            for (int side = 0; side < 2; side++)
            {
                bool left = (card.center.x < screen.center.x) == (side == 0);
                const float gap = 17;
                float x = left ? card.xMin - gap - size.x : card.xMax + gap;
                if (x < screen.xMin + (commands ? 254 : 12))
                    continue;

                bool nearHud = x < screen.xMin + 254;
                float top = nearHud ? screen.yMin + 132 : screen.yMin + 66;
                float bottom = nearHud ? screen.yMax - 132 : screen.yMax - 94;
                float y = Mathf.Clamp(card.center.y - size.y / 2, top, bottom - size.y);
                var area = new Rect(new Vector2(x, y), size);
                // 回合按钮下方到牌堆之间的空白可用于后排角色。
                float rightMargin = area.yMin > screen.center.y + 62 ? 116 : 212;
                if (area.xMax > screen.xMax - rightMargin)
                    continue;

                int covered = 0;
                for (int i = 0; i < BoardState.Size; i++)
                    if (i != cell && board.BoundAt(i) != null && area.Overlaps(board.CardBounds(i)))
                        covered++;

                if (covered >= best)
                    continue;

                best = covered;
                Bounds = area;
                Anchor = new Vector2(left ? PanelWidth : 0, Mathf.Clamp((card.center.y - y) / Scale, 14, height - 14));
                if (best == 0)
                    return;
            }
        }
    }

    internal sealed partial class BoardOverlay
    {
        private readonly GUIStyle keywordLabel = new()
        {
            fontSize = 15,
            richText = true,
            wordWrap = true,
            normal = { textColor = Paper }
        };

        internal float KeywordLineHeight(string value, float width)
        {
            keywordLabel.font = label.font;
            content.text = value;
            return Mathf.Ceil(keywordLabel.CalcHeight(content, width)) + 2;
        }

        // 只在弹出提示时测一次。保留输入的换行，过长的段落增加高度，避免挤到下方数据。
        internal (string text, float height)[] TooltipLines(string value, float width, float minimum)
        {
            var lines = value.Split('\n');
            var result = new (string, float)[lines.Length];
            label.fontSize = 12;
            label.fontStyle = FontStyle.Normal;
            label.wordWrap = true;
            for (int i = 0; i < lines.Length; i++)
            {
                content.text = lines[i];
                result[i] = (lines[i], Mathf.Max(minimum, Mathf.Ceil(label.CalcHeight(content, width)) + 2));
            }
            label.wordWrap = false;
            return result;
        }

        // 只在 Repaint 中绘制，沿用场上的卡图和字体，不创建按钮或射线命中区。
        internal void DrawTooltip(UnitTooltip tip)
        {
            var matrix = GUI.matrix;
            var alignment = label.alignment;
            GUI.matrix = matrix * Matrix4x4.TRS(tip.Bounds.position, Quaternion.identity, Vector3.one * tip.Scale);
            try
            {
                DrawTooltipPanel(tip);
            }
            finally
            {
                label.alignment = alignment;
                GUI.matrix = matrix;
            }
        }

        private void DrawTooltipPanel(UnitTooltip tip)
        {
            var rect = tip.History != null ? new Rect(0, 0, UnitTooltip.Width, tip.CardHeight) :
                new Rect(Vector2.zero, tip.Bounds.size / tip.Scale);
            var unit = tip.Unit;
            var team = tip.FireTile ? Ember : TeamColor(tip.MaterialOwner >= 0 ? tip.MaterialOwner :
                unit?.OwnerId ?? tip.History?.Fact.PlayerId ?? tip.Hand.OwnerId);
            if (tip.History == null)
            {
                var shadow = rect;
                shadow.position += new Vector2(2, 5);
                Shape(shadow, Fade(Color.black, 0.46f), 0, 8);
                Shape(rect, Ink, 0, 7);
                Shape(rect, Bronze, 1.5f, 7);
                Diamond(tip.Anchor, 11, Ink);
                Diamond(tip.Anchor, 11, Brass, 1.5f);
                Diamond(tip.Anchor, 5, team);
            }

            Vector2 At(float x, float y) => rect.position + new Vector2(x, y);
            void Field(float x, float y, float width, string value, Color color, int size = 14, bool bold = false)
            {
                Text(At(x + width / 2, y), width, value, color, size, bold);
            }
            void Divider(float y)
            {
                Line(At(16, y), At(rect.width - 16, y), Fade(Brass, 0.36f));
            }

            void FireDetails(float first)
            {
                label.alignment = TextAnchor.MiddleLeft;
                for (int i = 0; i < tip.FireInfo.Length; i++)
                    Field(16, first + UnitTooltip.StatusHeight * i, 296, tip.FireInfo[i], Flame);
            }

            if (tip.FireTile)
            {
                label.alignment = TextAnchor.MiddleLeft;
                Field(16, 22, 296, tip.Name, Ember, 18, true);
                Divider(39);
                FireDetails(54);
                return;
            }

            if (tip.IsMaterial)
            {
                if (unit != null)
                    DrawPortrait(PortraitBox(At(43, 49), 70), unit.Card, team);
                else
                    DrawRose(new Rect(16, 22, 54, 54), tip.MaterialOwner);
                label.alignment = TextAnchor.MiddleLeft;
                float ownerWidth = unit?.IsNeutralCreature == true ? 64 : 33;
                Field(82, 27, 230 - ownerWidth, tip.Name, Paper, 19, true);
                label.alignment = TextAnchor.MiddleRight;
                Field(312 - ownerWidth, 27, ownerWidth, tip.Owner, team, 15, true);
                label.alignment = TextAnchor.MiddleLeft;
                if (unit != null)
                    Field(82, 52, 230, tip.Health, BoardView.HealthColor(unit), 15, true);
                if (!string.IsNullOrEmpty(tip.Hint))
                    Field(82, unit == null ? 58 : 74, 230, tip.Hint, Brass);
                FireDetails(98);
                return;
            }

            // 悬停显示卡名、这张牌的效果和出牌风险。完整属性与关键词释义留给 Shift 详情。
            if (tip.History == null)
            {
                label.alignment = TextAnchor.MiddleLeft;
                Field(16, 23, rect.width - 153, tip.Name, Paper, 19, true);
                label.alignment = TextAnchor.MiddleRight;
                Field(rect.width - 132, 23, 116, tip.InspectHint, Silver, 13);
                if (tip.FireInfo.Length > 0)
                    FireDetails(52 + tip.KeywordHeight);
                if (tip.HasWarning)
                {
                    label.alignment = TextAnchor.MiddleLeft;
                    Field(16, rect.height - 19, 296, tip.Hint, Coral, 14, true);
                }
            }

            void DrawBlocks(List<(string text, float height)> lines, float start)
            {
                foreach (var line in lines)
                {
                    content.text = line.text;
                    GUI.Label(new Rect(16, start, tip.PanelWidth - 32, line.height), content, keywordLabel);
                    start += line.height + 8;
                }
            }
            if (tip.KeywordLines.Count > 0)
            {
                float start = tip.History == null ? 46 : rect.height - tip.KeywordHeight;
                Divider(start - 4);
                DrawBlocks(tip.KeywordLines, start + 4);
            }
            if (tip.History == null)
                return;

            var card = tip.PreviewCard;
            var face = PortraitBox(At(64, 76), 124);
            if (!portraitFrames.TryDrawPathway(CardManager.PathwayAround(face), card, Portrait(card)))
                DrawPortrait(face, card, Brass);
            label.alignment = TextAnchor.MiddleLeft;
            Field(126, 28, 186, tip.Name, Paper, 20, true);
            Field(126, 57, 90, tip.Gold, Brass, 16, true);
            Field(222, 57, 90, tip.Spirit, Jade, 16, true);
            bool isUnit = card is UnitDefinition;
            float top = !isUnit && tip.Description.Length == 1 && tip.ExtraHeight == 0 ? 90 : 76;
            foreach (var line in tip.Description)
            {
                Paragraph(new Rect(126, top, 186, line.height), line.text, isUnit ? Silver : Paper);
                top += line.height;
            }
            if (!isUnit)
                return;
            float stats = 117 + tip.ExtraHeight;
            Field(126, stats, 65, tip.Health, Paper, 15, true);
            Field(193, stats, 58, tip.Attack, Brass, 15, true);
            Field(254, stats, 58, tip.Armor, Armor, 15, true);

            label.alignment = TextAnchor.MiddleCenter;
            float row = 160 + tip.ExtraHeight;
            for (int i = 0; i < tip.Labels.Length; i++)
            {
                float x = 14 + i * 75;
                Field(x, row, 75, tip.Labels[i], Silver, 13);
                Field(x, row + 21, 75, tip.Values[i], Paper, 16, true);
            }
            label.alignment = TextAnchor.MiddleLeft;
            float y = row + 43;
            Divider(y - 5);
            Field(16, y + 12, 296, tip.SkillTitle, Brass, 14, true);
            DrawBlocks(tip.SkillLines, UnitTooltip.JournalSkillsTop + tip.ExtraHeight);
        }
    }
}
