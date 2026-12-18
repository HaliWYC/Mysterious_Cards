using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    internal enum CombatCue { Cast, Strike, Damage, NoDamage, Block, Armor, Shield, ShieldBroken, Heal, Buff, Debuff, Cleanse, Death, Evade, Stealth, Revealed }

    // 只在收到已结算的事件时归并数值。预览、悬停、切换语言和相机投影都不重新播放。
    internal sealed partial class BoardOverlay
    {
        private const float Lifetime = 1.15f;
        private readonly Dictionary<int, Impact> impacts = new();
        private double startedAt;
        internal AttackMotion Attack { get; set; }

        private sealed class Impact
        {
            public int Cell;
            // 施法、出手、死亡只标识事件，不占跳字行。浮字只接受结算给出的数值。
            private readonly HashSet<CombatCue> cues = new();
            public readonly List<(CombatCue kind, string value)> Numbers = new();
            public bool ShieldCue => Has(CombatCue.Shield) || Has(CombatCue.ShieldBroken);
            public bool Has(CombatCue kind) => cues.Contains(kind);

            public void Add(CombatCue kind, int? amount = null)
            {
                cues.Add(kind);
                if (amount.HasValue)
                    Numbers.Add((kind, amount.Value.ToString(kind == CombatCue.Cleanse ? "0" : "+0;-0;0")));
            }

            public void Status(UnitStatModifiers change)
            {
                int before = Numbers.Count;
                void Stat(int value)
                {
                    if (value != 0)
                        Add(value < 0 ? CombatCue.Debuff : CombatCue.Buff, value);
                }
                Stat(change.Attack);
                Stat(change.MaxHealth);
                Stat(change.MovesPerTurn);
                Stat(change.AttacksPerTurn);
                Stat(change.MovementRange);
                Stat(change.AbilityRange);
                if (Numbers.Count == before)
                    Add(CombatCue.Buff);
            }

            public void Tint(UnitView[] views, int id, float strength)
            {
                if (!BoardState.Contains(Cell) || !views[Cell] || views[Cell].State?.Id != id)
                    return;

                // 破甲和扣血分开。只有实际损失生命才会染红。
                var tint = Has(CombatCue.Damage) ? (Color)new Color32(193, 28, 43, 255) :
                    Has(CombatCue.Block) || Has(CombatCue.Armor) ? Armor :
                    Has(CombatCue.Debuff) || ShieldCue ? Violet : Has(CombatCue.NoDamage) ? Silver :
                    Has(CombatCue.Stealth) || Has(CombatCue.Revealed) ? (Color)CardFrame.MistLight :
                    Has(CombatCue.Cast) || Has(CombatCue.Strike) ? Brass : Jade;
                views[Cell].Surface.Tint(tint, strength * (Has(CombatCue.Damage) ? 0.94f :
                    ShieldCue || Has(CombatCue.Evade) ? 0.16f : 0.65f));
            }
        }

        internal bool HasCue(CombatCue kind, int unitId) =>
            PresentationTime - startedAt < Lifetime && impacts.TryGetValue(unitId, out var hit) && hit.Has(kind);

#if COMBAT_CHECKS
        internal IEnumerable<string> FeedbackNumbers(int unitId)
        {
            if (impacts.TryGetValue(unitId, out var hit))
                foreach (var item in hit.Numbers)
                    yield return item.value;
        }
#endif

        internal void ClearFeedback(UnitView[] views)
        {
            foreach (var pair in impacts)
                pair.Value.Tint(views, pair.Key, 0);
            impacts.Clear();
        }

        internal void ShowResult(ActionResult result, BoardState board, BattleAction action, UnitView[] views)
        {
            ClearFeedback(views);
            if (result == null || !result.Success || board == null)
                return;

            startedAt = PresentationTime;
            Impact At(int id)
            {
                if (id <= 0)
                    return null;
                if (impacts.TryGetValue(id, out var existing))
                    return existing;
                int cell = action?.Kind == ActionKind.Melee && action.TargetCells is { Length: 1 } &&
                    action.Targets is { Length: 1 } && action.Targets[0] == id ? action.TargetCells[0] : Locate(id, board, result);
                if (cell < 0)
                    return null;
                var hit = new Impact { Cell = cell };
                impacts.Add(id, hit);
                return hit;
            }

            bool showCaster = action?.Kind == ActionKind.Play && action.Cell < 0 && action.SourceId > 0;
            foreach (var fact in result.Events)
            {
                if (fact.Kind == BattleEventType.Countered)
                {
                    showCaster = false;
                    continue;
                }
                if (fact.Kind == BattleEventType.TemporaryGold)
                {
                    At(fact.SourceId)?.Add(CombatCue.Cast, fact.Gold);
                    continue;
                }
                if (fact.Kind == BattleEventType.HarmFailed && fact.Amount > 0 && fact.EntryId != "expired")
                {
                    At(fact.TargetId)?.Add(CombatCue.Buff, fact.Amount);
                    continue;
                }
                if (fact.Kind is BattleEventType.Drawn or BattleEventType.HandFull)
                {
                    At(fact.SourceId)?.Add(CombatCue.Cast);
                    continue;
                }
                if (fact.Kind == BattleEventType.Evaded)
                {
                    At(fact.SourceId)?.Add(CombatCue.Evade);
                    continue;
                }
                if (fact.Kind is BattleEventType.Stealth or BattleEventType.Revealed)
                {
                    At(fact.TargetId)?.Add(fact.Kind == BattleEventType.Stealth ? CombatCue.Stealth : CombatCue.Revealed);
                    continue;
                }
                if (fact.Kind is BattleEventType.KeywordGranted or BattleEventType.KeywordRemoved)
                {
                    At(fact.TargetId)?.Add(fact.Kind == BattleEventType.KeywordGranted ? CombatCue.Buff : CombatCue.Debuff);
                    continue;
                }
                if (fact.Kind == BattleEventType.Activated)
                {
                    At(fact.SourceId)?.Add(CombatCue.Cast);
                    continue;
                }
                if (fact.Kind == BattleEventType.Melee)
                {
                    At(fact.SourceId)?.Add(CombatCue.Strike);
                    continue;
                }
                if (fact.Kind == BattleEventType.Died)
                {
                    At(fact.SourceId)?.Add(CombatCue.Death);
                    continue;
                }
                if (fact.Kind is not (BattleEventType.Damage or BattleEventType.Fatigue or BattleEventType.Heal or
                    BattleEventType.Shield or BattleEventType.ShieldBroken or
                    BattleEventType.Armor or BattleEventType.Modified or BattleEventType.Added or BattleEventType.Cleansed))
                    continue;
                var target = At(fact.TargetId);
                if (target == null)
                    continue;
                switch (fact.Kind)
                {
                    case BattleEventType.Damage:
                    case BattleEventType.Fatigue:
                        if (fact.Armor > 0)
                            target.Add(CombatCue.Block, amount: -fact.Armor);
                        if (fact.Amount > 0)
                            target.Add(CombatCue.Damage, amount: -fact.Amount);
                        else if (fact.Armor == 0)
                            target.Add(CombatCue.NoDamage, amount: 0);
                        break;
                    case BattleEventType.Shield:
                        target.Add(CombatCue.Shield);
                        break;
                    case BattleEventType.ShieldBroken:
                        target.Add(CombatCue.ShieldBroken, amount: 0);
                        break;
                    case BattleEventType.Heal:
                        target.Add(CombatCue.Heal, amount: fact.Amount);
                        break;
                    case BattleEventType.Armor:
                        target.Add(fact.Amount < 0 ? CombatCue.Block : CombatCue.Armor, amount: fact.Amount);
                        break;
                    case BattleEventType.Modified:
                    case BattleEventType.Added:
                        target.Status(fact.Modifiers);
                        break;
                    case BattleEventType.Cleansed:
                        target.Add(CombatCue.Cleanse, fact.Amount);
                        break;
                }
            }
            if (showCaster)
                At(action.SourceId)?.Add(CombatCue.Cast);
        }

        private static int Locate(int id, BoardState board, ActionResult result)
        {
            for (int i = 0; i < BoardState.Size; i++)
                if (board.At(i)?.Id == id)
                    return i;

            // 七个入口指向同一位英雄。只在皇冠处反馈一次。
            for (int side = 0; side < 2; side++)
            {
                int middle = BoardState.Reserve(side, BoardState.Columns / 2);
                if (board.TargetAt(middle)?.Id == id)
                    return middle;
            }
            foreach (var fact in result.Events)
                if (fact.Kind == BattleEventType.Died && fact.SourceId == id)
                    return fact.Cell < 0 ? BoardState.Reserve(fact.PlayerId, BoardState.Columns / 2) : fact.Cell;
            return -1;
        }

        internal void UpdateFeedback(UnitView[] views)
        {
            if (impacts.Count == 0)
                return;
            float age = (float)(PresentationTime - startedAt);
            if (age >= Lifetime)
            {
                ClearFeedback(views);
                return;
            }

            float strength = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.09f, 0.48f, age));
            foreach (var pair in impacts)
                pair.Value.Tint(views, pair.Key, strength);
        }

        private void DrawFeedback(Rect[] cards, Rect[] slots)
        {
            if (Attack != null && Attack.ImpactAge < 0.19f && !HasCue(CombatCue.Evade, Attack.Action.Targets[0]))
                DrawContact(Attack);
            if (impacts.Count == 0)
                return;
            float age = (float)(PresentationTime - startedAt);
            float alpha = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.78f, Lifetime, age));
            float rise = 1 - Mathf.Pow(1 - Mathf.Clamp01(age / Lifetime), 3);
            foreach (var hit in impacts.Values)
            {
                bool outside = BoardState.IsReserve(hit.Cell);
                var card = outside ? slots[hit.Cell - BoardState.Size] : cards[hit.Cell];
                var center = card.center;
                // 互伤数字分居接触点两侧，跟随攻击者归位。英雄行的数字向旁边让出命中标记。
                if (Attack != null && (hit.Cell == Attack.Home || hit.Cell == Attack.Target))
                {
                    if (hit.Cell == Attack.Home)
                        center = Attack.Center;
                    Vector2 away = outside ? Vector2.right : (center - Attack.Contact).normalized;
                    center += away * Mathf.SmoothStep(outside ? 31 : 14, 0, Attack.ImpactAge / 0.27f);
                }
                if (outside)
                    center.y += center.y > BoardGeometry.Table.center.y ? -10 : 10;
                else
                    center.y -= card.height * 0.07f;

                DrawWisps(hit, center, card.width, age, alpha);
                if (hit.Has(CombatCue.Evade))
                    DrawEvasion(center, age, alpha);
                int count = hit.Numbers.Count;
                if (count == 0)
                    continue;
                // 常规的伤害、护甲和状态分别占一行。多重效果按组三行轮播。
                int start = 3 * Mathf.Min((count - 1) / 3, (int)(age * ((count + 2) / 3) / Lifetime));
                int rows = Mathf.Min(3, count - start);
                float y = center.y - 11 * (rows - 1) - 13 * rise;
                for (int i = 0; i < rows; i++)
                {
                    var item = hit.Numbers[start + i];
                    var at = new Vector2(center.x, y + 22 * i);
                    DrawChange(at, item.kind, item.value, card.width, alpha, age);
                }
            }
        }

        // 撞击点的短促亮线只在接触后出现，护罩和护甲沿用原有色彩。
        private void DrawContact(AttackMotion motion)
        {
            int target = motion.Action.Targets[0];
            var tint = HasCue(CombatCue.ShieldBroken, target) ? Violet :
                HasCue(CombatCue.Block, target) ? Armor : Brass;
            float t = motion.ImpactAge / 0.19f;
            float alpha = 1 - t * t;
            Vector2 at = motion.Contact;
            Diamond(at, 14 * (1 - t), Fade(Paper, alpha));
            for (int i = 0; i < 8; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI / 4;
                Vector2 ray = new(Mathf.Cos(angle), Mathf.Sin(angle));
                float tip = (i % 2 == 0 ? 27 : 18) * (0.65f + 0.65f * t);
                Line(at + ray * (tip * (0.22f + 0.78f * t)), at + ray * tip, Fade(tint, alpha), 2.6f);
            }
        }

        // 同一轮伤害与附带减益共用一次闪避。场外英雄在皇冠处同样能看到睁眼提示。
        private static void DrawEvasion(Vector2 center, float age, float alpha)
        {
            float progress = Mathf.SmoothStep(0, 1, age / 0.32f);
            var at = center + new Vector2(Mathf.Lerp(-15, 5, progress), -12 * progress);
            float height = 5 + 14 * Mathf.Sin(Mathf.PI * progress / 2);
            var eye = Box(at, 34, height);
            Shape(eye, Fade(Ink, alpha), 0, 10);
            Shape(eye, Fade(Jade, alpha), 2, 10);
            Diamond(at, height * 0.5f, Fade(Paper, alpha));
            Disc(at, height * 0.15f, Fade(Ink, alpha));
            Line(at + new Vector2(-36, -3), at + new Vector2(-21, -3), Fade(Jade, alpha), 2);
            Line(at + new Vector2(-30, 3), at + new Vector2(-21, 3), Fade(Paper, alpha), 1.5f);
        }

        private void DrawWisps(Impact impact, Vector2 center, float width, float age, float alpha)
        {
            // 隐匿时薄雾聚拢，现身时散开。永久状态不跳负数，具体时长留给闭眼标记。
            if (impact.Has(CombatCue.Stealth) || impact.Has(CombatCue.Revealed))
            {
                float t = Mathf.Clamp01(age / 0.62f);
                if (t < 1)
                {
                    float offset = Mathf.Lerp(0.47f, 0.16f, impact.Has(CombatCue.Revealed) ? 1 - t : t);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var at = center + new Vector2(side * offset, 0.22f - t * 0.36f) * width;
                        DrawSymbol(CombatSymbol.Mist, Box(at, width * 0.25f, width * 0.58f),
                            Fade(CardFrame.MistLight, 0.68f * (1 - t)));
                    }
                }
            }
            bool curse = impact.Has(CombatCue.Debuff);
            bool heal = impact.Has(CombatCue.Heal);
            bool clean = impact.Has(CombatCue.Cleanse) || impact.Has(CombatCue.Buff);
            if (!curse && !heal && !clean && !impact.ShieldCue && !impact.Has(CombatCue.Cast))
                return;

            for (int i = 0; i < (curse ? 4 : 2); i++)
            {
                float t = age / Lifetime;
                float phase = t * 5 + i * Mathf.PI / 2;
                float side = i % 2 == 0 ? 1 : -1;
                float x = width * (0.42f + 0.07f * Mathf.Sin(phase)) * side;
                float y = width * (0.22f + 0.22f * Mathf.Cos(phase) - t * 0.6f);
                var point = center + new Vector2(x, y);
                if (curse)
                {
                    float height = width * (i < 2 ? 0.6f : 0.36f);
                    DrawSymbol(CombatSymbol.Mist, Box(point, height * 0.43f, height),
                        Fade(i < 2 ? new Color32(160, 83, 238, 255) : Violet, alpha * 0.86f));
                }
                else
                {
                    float size = 9 + Mathf.Sin(phase) * 3;
                    DrawSymbol(heal ? CombatSymbol.Plus : CombatSymbol.Spark, Box(point, size, size),
                        Fade(impact.ShieldCue ? Violet : heal || clean ? Jade : Brass, alpha));
                }
            }
        }

        private void DrawChange(Vector2 at, CombatCue kind, string value, float width, float alpha, float age)
        {
            Color color = kind switch
            {
                CombatCue.Damage => new Color32(255, 112, 100, 255),
                CombatCue.Cast => Brass,
                CombatCue.Armor or CombatCue.Block => Armor,
                CombatCue.Heal or CombatCue.Cleanse or CombatCue.Buff => Jade,
                CombatCue.Debuff or CombatCue.ShieldBroken => Violet,
                _ => Silver
            };
            float pop = Mathf.Sin(Mathf.Clamp01(age / 0.32f) * Mathf.PI);
            int size = (kind is CombatCue.Damage or CombatCue.Heal ? 21 : 18) + Mathf.RoundToInt(3 * pop);
            // 等字号描边，负号也能在亮色立绘或红色受击闪烁上读清。
            var outline = Fade(Ink, alpha);
            Text(at + Vector2.up * 1.3f, width - 5, value, outline, size, true);
            Text(at + Vector2.down * 1.3f, width - 5, value, outline, size, true);
            Text(at + Vector2.left * 1.3f, width - 5, value, outline, size, true);
            Text(at + Vector2.right * 1.3f, width - 5, value, outline, size, true);
            Text(at, width - 5, value, Fade(color, alpha), size, true);
        }
    }
}
