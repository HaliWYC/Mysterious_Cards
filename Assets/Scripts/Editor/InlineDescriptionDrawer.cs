using System;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

// 直接编辑语言表。卡牌、能力和序列资产只保存 LocalizedString 引用。
[CustomPropertyDrawer(typeof(InlineDescriptionAttribute))]
internal sealed class InlineDescriptionDrawer : PropertyDrawer
{
    private const string TablePath = "m_TableReference.m_TableCollectionName";
    private const string KeyPath = "m_TableEntryReference.m_Key";
    private const string IdPath = "m_TableEntryReference.m_KeyId";
    private static float Line => EditorGUIUtility.singleLineHeight;
    private static float Gap => EditorGUIUtility.standardVerticalSpacing;

    private static SerializedProperty Sibling(SerializedProperty property, string name)
    {
        string path = property.propertyPath;
        return property.serializedObject.FindProperty(path.Substring(0, path.LastIndexOf('.') + 1) + name);
    }

    private static bool Visible(SerializedProperty property)
    {
        if (property.name == "description" || property.FindPropertyRelative(IdPath).longValue != 0 ||
            !string.IsNullOrEmpty(property.FindPropertyRelative(KeyPath).stringValue))
            return true;

        var effects = Sibling(property, "effects");
        return effects != null && effects.arraySize > 0 &&
            effects.GetArrayElementAtIndex(0).FindPropertyRelative("effect").objectReferenceValue is ScryEffectData_SO;
    }

    internal static (StringTableCollection collection, long id) Resolve(SerializedProperty property)
    {
        string table = property.FindPropertyRelative(TablePath).stringValue;
        if (string.IsNullOrEmpty(table))
            return default;

        var collection = table.StartsWith("GUID:", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(table.Substring(5), out var guid)
            ? LocalizationEditorSettings.GetStringTableCollection(guid)
            : LocalizationEditorSettings.GetStringTableCollection(table);
        if (!collection)
            return default;

        var shared = collection.SharedData;
        long id = property.FindPropertyRelative(IdPath).longValue;
        string key = property.FindPropertyRelative(KeyPath).stringValue;
        if (id == 0 && !string.IsNullOrEmpty(key))
            id = shared.GetId(key);
        return (collection, shared.Contains(id) ? id : 0);
    }

    private static void Bind(SerializedProperty property, StringTableCollection collection, long id)
    {
        property.FindPropertyRelative(TablePath).stringValue =
            "GUID:" + collection.SharedData.TableCollectionNameGuid.ToString("N");
        property.FindPropertyRelative(KeyPath).stringValue = "";
        property.FindPropertyRelative(IdPath).longValue = id;
    }

    internal static void Write(StringTable table, long id, string text)
    {
        Undo.RecordObject(table, "编辑描述");
        var entry = table.GetEntry(id) ?? table.AddEntry(id, "");
        entry.Value = text;
        EditorUtility.SetDirty(table);
    }

    internal static void MakeIndependent(SerializedProperty property)
    {
        var (collection, oldId) = Resolve(property);
        var target = property.serializedObject.targetObject;
        string entry = Sibling(property, "entryId")?.stringValue;
        if (!collection)
            collection = LocalizationEditorSettings.GetStringTableCollection(
                target is UnitKeywordData_SO || target is CardData_SO && property.depth == 0 ? "GameTerms" : "AbilityName");
        if (!collection)
            return;

        var shared = collection.SharedData;
        Undo.RecordObject(shared, "新建独立描述");
        string prefix = string.IsNullOrEmpty(entry) ? target.name : $"{target.name}.{entry}";
        string basis = $"{collection.TableCollectionName}.{prefix}.{property.name}";
        string key = basis;
        for (int index = 2; shared.Contains(key); index++)
            key = $"{basis}.{index}";
        long newId = shared.AddKey(key).Id;
        EditorUtility.SetDirty(shared);
        foreach (var table in collection.StringTables)
            Write(table, newId, oldId == 0 ? "" : table.GetEntry(oldId)?.Value ?? "");
        Bind(property, collection, newId);
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (!Visible(property))
            return -Gap;
        return property.serializedObject.isEditingMultipleObjects ? Line : 6 * Line + 3 * Gap;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (!Visible(property))
            return;
        if (property.serializedObject.isEditingMultipleObjects)
        {
            EditorGUI.LabelField(position, label, new GUIContent("请单独选择资产编辑描述"));
            return;
        }

        using var scope = new EditorGUI.PropertyScope(position, label, property);
        var row = EditorGUI.IndentedRect(position);
        using var indent = new EditorGUI.IndentLevelScope(-EditorGUI.indentLevel);
        row.height = Line;
        var (collection, id) = Resolve(property);
        string title = property.name == "successDescription" ? "猜对时" :
            property.name == "failureDescription" ? "猜错时" : "描述";
        if (property.serializedObject.targetObject is Mysterious_Cards.Ability.Ability_SO)
            title = "模板默认描述";
        GUI.Label(new Rect(row.x, row.y, row.width - 80, Line), $"{title}  {scope.content.text}", EditorStyles.boldLabel);
        var copy = new GUIContent(id == 0 ? "新建描述" : "独立副本", "为本字段新建一组独立译文，保留原文。");
        if (GUI.Button(new Rect(row.xMax - 76, row.y, 76, Line), copy, EditorStyles.miniButton))
        {
            MakeIndependent(property);
            (collection, id) = Resolve(property);
        }

        row.y += Line + Gap;
        string key = id == 0 ? "选择已有译文" : $"{collection.TableCollectionName} / {collection.SharedData.GetKey(id)}";
        GUI.Label(new Rect(row.x, row.y, 60, Line), "共享键");
        var popup = new Rect(row.x + 60, row.y, row.width - 60, Line);
        if (GUI.Button(popup, new GUIContent(key, key + "\n修改会同步所有引用。仅修改当前字段请先点“独立副本”。"), EditorStyles.popup))
            ShowKeys(popup, property, collection, id);

        row.y += Line + Gap;
        row.height = 2 * Line;
        DrawText(row, "简体中文", collection?.GetTable("zh-Hans") as StringTable, id);
        row.y += row.height + Gap;
        DrawText(row, "English", collection?.GetTable("en") as StringTable, id);
    }

    private static void DrawText(Rect row, string label, StringTable table, long id)
    {
        GUI.Label(new Rect(row.x, row.y, 60, Line), label);
        row.xMin += 60;
        if (id == 0 || !table)
        {
            GUI.Label(row, id == 0 ? "请新建描述或选择已有译文" : "找不到该语言表", EditorStyles.centeredGreyMiniLabel);
            return;
        }

        string original = table.GetEntry(id)?.Value ?? "";
        EditorGUI.BeginChangeCheck();
        string text = EditorGUI.TextArea(row, original);
        if (EditorGUI.EndChangeCheck() && text != original)
            Write(table, id, text);
    }

    private static void ShowKeys(Rect rect, SerializedProperty property, StringTableCollection current, long id)
    {
        // 菜单回调在本帧之后才执行，不能复用 Inspector 迭代中的 SerializedProperty。
        var target = property.serializedObject.targetObject;
        string path = property.propertyPath;
        var menu = new GenericMenu();
        foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
        foreach (var entry in collection.SharedData.Entries)
        {
            var key = new GUIContent($"{collection.TableCollectionName}/{entry.Key}");
            menu.AddItem(key, collection == current && entry.Id == id, () =>
            {
                if (!target)
                    return;
                using var serialized = new SerializedObject(target);
                var field = serialized.FindProperty(path);
                if (field == null)
                    return;
                Bind(field, collection, entry.Id);
                serialized.ApplyModifiedProperties();
            });
        }
        menu.DropDown(rect);
    }
}
