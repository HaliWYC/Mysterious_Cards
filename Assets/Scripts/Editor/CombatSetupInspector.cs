using System.Collections.Generic;
using Mysterious_Cards.Combat;
using UnityEditor;
using UnityEngine;

// 预览只读取开局布置。战斗中的实际位置和数值由 CombatScene Inspector 显示。
[CustomEditor(typeof(CombatSetup_SO))]
internal class CombatSetupInspector : Editor
{
    private readonly int[] cells = new int[BoardState.Size];

    public override void OnInspectorGUI()
    {
        CombatAssetSave.Draw(targets, "对战配置");
        var setup = (CombatSetup_SO)target;
        EditorGUILayout.LabelField("开局预览    7 × 7 战区与双方场外行", EditorStyles.boldLabel);
        System.Array.Clear(cells, 0, cells.Length);

        var entries = setup.OpeningUnits;
        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            int index = BoardState.Index(entry.row, entry.column);
            if (index < 0 || !entry.card || cells[index] != 0)
            {
                EditorGUILayout.HelpBox($"第 {i + 1} 项越界、缺卡或与已有位置重叠。", MessageType.Error);
                continue;
            }
            cells[index] = i + 1;
        }

        CheckHero(1, setup.p1Hero);
        CheckHero(2, setup.p2Hero);

        // 单独留出场外行，避免把预览的显示行号当作实际坐标。
        const float rowHeight = 22;
        var area = EditorGUILayout.GetControlRect(false, rowHeight * (BoardState.Rows + 2));
        var original = GUI.backgroundColor;
        float width = (area.width - 30) / BoardState.Columns;
        for (int row = -1; row <= BoardState.Rows; row++)
        {
            bool outside = row < 0 || row == BoardState.Rows;
            bool top = row < BoardState.HomeRows;
            bool bottom = row >= BoardState.Rows - BoardState.HomeRows;
            var color = top ? new Color32(237, 147, 126, 255) :
                bottom ? new Color32(108, 224, 201, 255) : new Color32(161, 183, 197, 255);
            float y = area.y + (row + 1) * rowHeight;
            string title = outside ? top ? "P1" : "P2" : row.ToString();
            GUI.Label(new Rect(area.x, y, 28, rowHeight), title, EditorStyles.centeredGreyMiniLabel);
            for (int col = 0; col < BoardState.Columns; col++)
            {
                var rect = new Rect(area.x + 30 + col * width, y + 1, width - 2, rowHeight - 2);
                int order = outside ? top ? -1 : -2 : cells[BoardState.Index(row, col)];
                if (order < 0)
                {
                    var hero = order == -1 ? setup.p1Hero : setup.p2Hero;
                    var tint = order == -1 ? new Color32(237, 147, 126, 255) : new Color32(108, 224, 201, 255);
                    EditorGUI.DrawRect(rect, Color.Lerp(Color.black, tint, 0.42f));
                    string hint = $"P{-order} 场外英雄 #{entries.Length - order}  瞄准列 {col}";
                    if (hero != null)
                        hint += $"  生命 {hero.maxHealth}  攻击 {hero.attack}  护甲 {hero.armor}  步幅 {hero.movementRange}";
                    GUI.Label(rect, new GUIContent($"H{-order}", hint), EditorStyles.centeredGreyMiniLabel);
                    continue;
                }
                if (order == 0)
                {
                    EditorGUI.DrawRect(rect, new Color(color.r, color.g, color.b, 0.22f));
                    GUI.Label(rect, "·", EditorStyles.centeredGreyMiniLabel);
                    continue;
                }

                var entry = entries[order - 1];
                var label = new GUIContent(order.ToString(), $"P{entry.ownerId + 1}  {entry.card.name}  ({row}, {col})");
                GUI.backgroundColor = color;
                if (GUI.Button(rect, label))
                    EditorGUIUtility.PingObject(entry.card);
                GUI.backgroundColor = original;
            }
        }

        EditorGUILayout.LabelField("每行 7 列指向同一英雄，首次进场自选己方后排空格。", EditorStyles.miniLabel);
        EditorGUILayout.LabelField("数字为入场顺序，悬停看坐标，点击定位卡牌。", EditorStyles.miniLabel);
        EditorGUILayout.Space();
        CheckDeck(1, setup.p1Deck, setup);
        CheckDeck(2, setup.p2Deck, setup);
        if (!setup.enforceCopyLimits)
            EditorGUILayout.HelpBox("测试局允许超出同卡上限。正式构筑请开启 Enforce Copy Limits。", MessageType.Info);
        DrawDefaultInspector();
    }

    private static void CheckDeck(int player, DeckData_SO deck, CombatSetup_SO setup)
    {
        if (!deck || deck.entries == null || deck.entries.Length == 0)
        {
            EditorGUILayout.HelpBox($"P{player} 缺少牌组或牌组为空。", MessageType.Error);
            return;
        }

        var counts = new Dictionary<string, int>();
        int total = 0;
        foreach (var entry in deck.entries)
        {
            if (!entry.card || string.IsNullOrEmpty(entry.card.CardId) || setup.cards == null ||
                System.Array.IndexOf(setup.cards, entry.card) < 0 || entry.count <= 0)
            {
                EditorGUILayout.HelpBox($"P{player} 存在无效卡牌、卡表外引用或数量错误。", MessageType.Error);
                return;
            }
            string id = entry.card.CardId;
            counts.TryGetValue(id, out int count);
            counts[id] = count + entry.count;
            total += entry.count;
            if (setup.enforceCopyLimits && counts[id] > DeckRules.CopyLimit(entry.card.CardRarity))
                EditorGUILayout.HelpBox($"P{player} 的 {id} 超过同卡上限。", MessageType.Error);
        }
        EditorGUILayout.LabelField($"P{player}    {deck.name}    {counts.Count} 种    共 {total} 张");
        if (setup.openingHand > total || setup.openingHand > setup.handLimit)
            EditorGUILayout.HelpBox($"P{player} 起手数量超过牌组张数或手牌上限。", MessageType.Error);
    }

    private void CheckHero(int player, CombatSetup_SO.HeroSetup hero)
    {
        if (hero == null || !hero.HasValidStats)
            EditorGUILayout.HelpBox($"P{player} 英雄缺少配置或基础数值无效。", MessageType.Error);
    }
}
