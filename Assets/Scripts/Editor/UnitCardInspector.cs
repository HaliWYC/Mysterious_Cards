using System.Collections.Generic;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;

internal abstract class CombatDataInspector : Editor
{
    public override void OnInspectorGUI()
    {
        CombatAssetSave.Draw(targets, "所选资产及关联改动");
        DrawDefaultInspector();
    }
}

[CustomEditor(typeof(CardData_SO), true), CanEditMultipleObjects]
internal sealed class UnitCardInspector : CombatDataInspector
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var keywords = serializedObject.FindProperty("keywords");
        if (keywords == null)
        {
            base.OnInspectorGUI();
            return;
        }

        CombatAssetSave.Draw(targets, "所选资产及关联改动");
        // 放在长描述和能力列表之前，始终展示已有的关键词和增删入口。
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("自带关键词", EditorStyles.boldLabel);
                if (!serializedObject.isEditingMultipleObjects &&
                    EditorGUILayout.DropdownButton(new GUIContent("添加关键词"), FocusType.Passive, GUILayout.Width(110)))
                    ShowKeywords((UnitCardData_SO)target);
            }
            if (serializedObject.isEditingMultipleObjects)
                EditorGUILayout.PropertyField(keywords, true);
            else
            {
                if (keywords.arraySize == 0)
                    EditorGUILayout.LabelField("暂无关键词", EditorStyles.miniLabel);
                for (int i = 0; i < keywords.arraySize; i++)
                {
                    using var row = new EditorGUILayout.HorizontalScope();
                    var item = keywords.GetArrayElementAtIndex(i);
                    EditorGUILayout.PropertyField(item, GUIContent.none);
                    if (GUILayout.Button("移除", GUILayout.Width(50)))
                    {
                        item.objectReferenceValue = null;
                        keywords.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
            }
        }
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
        DrawPropertiesExcluding(serializedObject, "m_Script", "keywords");
        serializedObject.ApplyModifiedProperties();
    }

    private static void ShowKeywords(UnitCardData_SO card)
    {
        var menu = new GenericMenu();
        var active = new HashSet<UnitKeyword>();
        foreach (var item in card.Keywords)
            if (item) active.Add(item.Keyword);
        foreach (string guid in AssetDatabase.FindAssets("t:UnitKeywordData_SO", new[] { "Assets" }))
        {
            var asset = AssetDatabase.LoadAssetAtPath<UnitKeywordData_SO>(AssetDatabase.GUIDToAssetPath(guid));
            if (!asset) continue;
            var title = new GUIContent(asset.name);
            if (active.Contains(asset.Keyword))
                menu.AddDisabledItem(title, true);
            else
                menu.AddItem(title, false, () =>
                {
                    if (!card || !asset) return;
                    using var data = new SerializedObject(card);
                    var list = data.FindProperty("keywords");
                    int last = list.arraySize;
                    list.arraySize++;
                    list.GetArrayElementAtIndex(last).objectReferenceValue = asset;
                    data.ApplyModifiedProperties();
                });
        }
        if (menu.GetItemCount() == 0)
            menu.AddDisabledItem(new GUIContent("未找到单位关键词资产"));
        menu.ShowAsContext();
    }
}

[CustomEditor(typeof(UnitKeywordData_SO)), CanEditMultipleObjects]
internal sealed class UnitKeywordInspector : CombatDataInspector { }

[CustomEditor(typeof(ChargeRule_SO)), CanEditMultipleObjects]
internal sealed class ChargeRuleInspector : CombatDataInspector { }

[CustomEditor(typeof(Ability_SO), true), CanEditMultipleObjects]
internal sealed class AbilityInspector : CombatDataInspector { }

[CustomEditor(typeof(EffectData_SO), true), CanEditMultipleObjects]
internal sealed class EffectInspector : CombatDataInspector { }

[CustomEditor(typeof(SequenceData_SO)), CanEditMultipleObjects]
internal sealed class SequenceInspector : CombatDataInspector { }

internal static class CombatAssetSave
{
    public static void Draw(Object[] assets, string label)
    {
        // 仅改描述时卡牌本身不会变脏，保存按钮也必须可用。
        bool dirty = System.Array.Exists(assets, asset => EditorUtility.IsPersistent(asset) && EditorUtility.IsDirty(asset));
        string help = assets[0] is CombatSetup_SO
            ? "仅保存对战配置。联机卡表需通过 Mysterious Cards 菜单重新导出。"
            : "一并保存引用的效果、模板和描述。共享语言表会整表保存。改数值后重新开局，联机请重新导出配置。";
        if (!GUILayout.Button(new GUIContent($"保存{label}" + (dirty ? " *" : ""), help)))
            return;

        GUI.FocusControl(null);
        // 等待本帧 Inspector 提交输入框里的最后一次编辑。
        EditorApplication.delayCall += () =>
            Debug.Log($"已保存 {Save(assets)} 个改动的资产。联机数值变动请重新导出对战配置。");
    }

    // 只写入本次选择涉及的资产。内嵌描述编辑器修改的是语言表，独立副本还会改共享键表。
    internal static int Save(params Object[] assets)
    {
        var visited = new HashSet<Object>();
        foreach (var asset in assets)
            Include(asset);

        int saved = 0;
        foreach (var asset in visited)
        {
            if (!EditorUtility.IsDirty(asset))
                continue;
            AssetDatabase.SaveAssetIfDirty(asset);
            if (EditorUtility.IsDirty(asset))
                throw new System.IO.IOException($"未能保存 {AssetDatabase.GetAssetPath(asset)}。");
            saved++;
        }
        return saved;

        void Include(Object asset)
        {
            if (!asset || !EditorUtility.IsPersistent(asset) || !visited.Add(asset))
                return;
            switch (asset)
            {
                case CardData_SO card:
                    Text(card.CardName);
                    Text(card.Description);
                    Abilities(card.CardAbilities);
                    if (card is UnitCardData_SO unit)
                    {
                        foreach (var keyword in unit.Keywords)
                            Include(keyword);
                        foreach (var rule in unit.ChargeRules)
                            Include(rule);
                    }
                    break;
                case KeywordEffectData_SO change:
                    Include(change.Keyword);
                    break;
                case UnitKeywordData_SO keywordData:
                    Text(keywordData.KeywordName);
                    Text(keywordData.Description);
                    break;
                case Ability_SO template:
                    Text(template.AbilityName);
                    Text(template.Description);
                    break;
                case SequenceData_SO sequence:
                    Text(sequence.SequenceName);
                    Abilities(sequence.Candidates);
                    Include(sequence.Recipe);
                    Include(sequence.NextSequence);
                    break;
            }
        }

        void Abilities(IReadOnlyList<CardAbilityEntry> entries)
        {
            foreach (var entry in entries)
            {
                if (entry == null) continue;
                Text(entry.Description);
                Text(entry.SuccessDescription);
                Text(entry.FailureDescription);
                Include(entry.Template);
                foreach (var effect in entry.Effects)
                    Include(effect?.Effect);
            }
        }

        void Text(LocalizedString text)
        {
            if (text == null || text.IsEmpty)
                return;
            var collection = LocalizationEditorSettings.GetStringTableCollection(text.TableReference);
            if (!collection || visited.Contains(collection.SharedData))
                return;
            Include(collection.SharedData);
            foreach (var table in collection.StringTables)
                Include(table);
        }
    }
}
