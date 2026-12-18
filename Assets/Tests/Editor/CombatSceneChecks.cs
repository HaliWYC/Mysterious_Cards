using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class CombatSceneChecks
{
    private static readonly string[] ScenePaths =
    {
        GameScenes.Boot, GameScenes.Persistent, GameScenes.UI, GameScenes.Combat, GameScenes.CombatTest
    };

    private static readonly Dictionary<string, int> ExpectedDeck = new()
    {
        ["guard"] = 2, ["scout"] = 2, ["adept"] = 2, ["ward"] = 2,
        ["mend"] = 2, ["insight"] = 2, ["veil"] = 2,
        ["mistwalker"] = 2, ["conceal"] = 2, ["fireball"] = 2,
        ["fateReader"] = 2, ["clubReceptionist"] = 2, ["mysticEnthusiast"] = 2,
        ["dowsing"] = 2, ["dreamInterpreter"] = 2, ["goldDivination"] = 2, ["citrinePendant"] = 2,
        ["dangerOmen"] = 2
    };

    // 每次只打开一份已保存的预览，保留正在编辑的场景、活动场景及未保存的改动。
    [MenuItem("Mysterious Cards/Check Combat Test")]
    public static void Check()
    {
        var enabled = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        Require(enabled.FirstOrDefault() == GameScenes.Boot && ScenePaths.All(path => enabled.Contains(path)),
            "Build Settings 应将 Boot 排首位，并启用全部运行场景。");
        CombatSetup_SO setup = null;
        StringTable[] tables = null;
        string mapKey = null;
        Texture2D artwork = null;
        Vector2 cellSize = default;
        (Color upper, Color common, Color lower) colors = default;
        foreach (string path in ScenePaths)
        {
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                CheckScene(scene, path);
                if (path == GameScenes.UI)
                    tables = CheckUI(scene);

                if (path == GameScenes.Combat || path == GameScenes.CombatTest)
                {
                    var map = GameScenes.Find<CombatScene>(scene);
                    Require(map.boardRoot && map.unitRoot && map.boardRoot != map.unitRoot &&
                        map.boardRoot.gameObject.scene == scene && map.unitRoot.gameObject.scene == scene,
                        $"{path} 棋盘、单位根节点应在本场景内且相互独立。");
                    Require(map.boardShader && map.boardShader.name == "Universal Render Pipeline/Unlit",
                        $"{path} boardShader 未引用 URP Unlit。");
                    Require(map.courtShader && map.courtShader.name == "Mysterious Cards/Court Surface",
                        $"{path} 未引用地图材质的着色器。");
                    Require(map.courtShader.FindPropertyIndex("_FirePhase") >= 0 && !ShaderUtil.ShaderHasError(map.courtShader),
                        $"{path} 地砖缺少火焰参数或着色器编译失败。");
                    Require(map.boardArtwork && AssetDatabase.Contains(map.boardArtwork),
                        $"{path} 未引用棋盘美术资产。");
                    Require(map.boardArtwork.width > map.boardArtwork.height,
                        $"{path} 棋盘底图应为横版，导入尺寸为 {map.boardArtwork.width} × {map.boardArtwork.height}。");
                    Require(map.setup && AssetDatabase.Contains(map.setup) && !string.IsNullOrWhiteSpace(map.mapKey) &&
                        map.cellSize.x > 0 && map.cellSize.y > 0, $"{path} 缺少开局配置、地图键或有效格子尺寸。");
                    Require(Mathf.Abs(map.cellSize.y / map.cellSize.x - 1.84f) < 0.01f,
                        $"{path} 地砖模型的平均纵深应约为宽度的 1.84 倍。");
                    if (setup)
                    {
                        Require(setup == map.setup && mapKey != map.mapKey, "两张地图须共享开局配置且使用不同地图键。");
                        Require(artwork != map.boardArtwork, "两张测试地图应分别绑定各自的美术资产。");
                        Require(cellSize != map.cellSize && colors != (map.upper, map.common, map.lower),
                            "测试地图应使用不同的格子尺寸和配色。");
                    }
                    setup = map.setup;
                    mapKey = map.mapKey;
                    artwork = map.boardArtwork;
                    cellSize = map.cellSize;
                    colors = (map.upper, map.common, map.lower);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        Require(setup.cards is { Length: > 0 } && setup.cards.All(card => card), "测试卡表缺失或含空引用。");
        var definitions = CheckDefinitions(setup.cards);
        CheckPortraits(setup);
        CheckTables(tables, setup);
        CheckPlacement(setup, definitions);
        CheckClownCombo(setup, definitions);
        Debug.Log($"CombatSceneChecks PASS · {ScenePaths.Length} 个场景 · 2 位英雄，2 副牌，{setup.cards.Length} 种卡，{tables.Length} 张语言表。");
    }

    private static void Require(bool valid, string message)
    {
        if (!valid)
            throw new InvalidOperationException($"CombatSceneChecks  {message}");
    }

    private static void CheckScene(Scene scene, string path)
    {
        var components = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Component>(true)).ToArray();
        Require(components.All(component => component), $"{path} 有丢失的脚本。");
        Require(!EditorSceneManager.DetectCrossSceneReferences(scene), $"{path} 有跨场景引用。");

        bool persistent = path == GameScenes.Persistent;
        bool ui = path == GameScenes.UI;
        One<StartGame>(path == GameScenes.Boot);
        var transition = One<TransitionManager>(persistent);
        var manager = One<CombatManager>(persistent);
        var camera = One<Camera>(persistent);
        One<Light>(persistent);
        One<CombatUI>(ui);
        One<CombatHud>(ui);
        One<Canvas>(ui);
        One<EventSystem>(ui);
        One<CombatScene>(path == GameScenes.Combat || path == GameScenes.CombatTest);

        if (path == GameScenes.Boot)
            Require(scene.rootCount == 1 && components.Length == 2, "Boot 只应包含挂有 StartGame 的启动节点。");

        if (persistent)
        {
            var parent = transition.transform.parent;
            Require(parent && parent.name == "#Manager" && parent == manager.transform.parent,
                "Persistent 的两个管理器应位于同一个 #Manager 下。");
            using var loader = new SerializedObject(transition);
            using var combat = new SerializedObject(manager);
            var maps = loader.FindProperty("maps");
            var paths = Enumerable.Range(0, maps.arraySize).Select(i => maps.GetArrayElementAtIndex(i).stringValue).ToArray();
            Require(paths.Length >= 2 && paths[0] == GameScenes.Combat && paths.Contains(GameScenes.CombatTest)
                && paths.Distinct().Count() == paths.Length && paths.All(p => GameScenes.IsMapPath(p)
                    && EditorBuildSettings.scenes.Any(s => s.enabled && s.path == p) && AssetDatabase.LoadAssetAtPath<SceneAsset>(p)),
                "Persistent 的地图列表应含 Combat 和 CombatTest，路径须唯一且已在 Build Settings 中启用。");
            Require(loader.FindProperty("combat")?.objectReferenceValue == manager, "TransitionManager 未引用本场景的 CombatManager。");
            Require(combat.FindProperty("gameCamera")?.objectReferenceValue == camera && camera.CompareTag("MainCamera"),
                "CombatManager 未引用本场景的主相机。");
        }

        T One<T>(bool expected) where T : Behaviour
        {
            var found = components.OfType<T>().ToArray();
            Require(found.Length == (expected ? 1 : 0),
                $"{path} 应有 {(expected ? 1 : 0)} 个 {typeof(T).Name}，实际 {found.Length} 个。");
            if (!expected)
                return null;

            var item = found[0];
            Require(item.enabled && item.GetComponentsInParent<Transform>(true).All(t => t.gameObject.activeSelf),
                $"{path} 的 {typeof(T).Name} 未启用。");
            return item;
        }
    }

    private static StringTable[] CheckUI(Scene scene)
    {
        var ui = GameScenes.Find<CombatUI>(scene);
        var canvas = ui.GetComponent<Canvas>();
        var hud = ui.hud;
        Require(ui.hall != null && ui.hall.deckTable && ui.hall.deckBindings && ui.hall.deckRelics,
            "游戏大厅缺少套牌构筑的档案桌、装订图集或物件图集。");
        Require(ui.name == "@Main Canvas" && canvas && canvas.GetComponent<GraphicRaycaster>() &&
            hud && hud == ui.GetComponent<CombatHud>(), "UI 主画布缺少 CombatHud 或射线检测。");
        var input = GameScenes.Find<EventSystem>(scene).GetComponent<InputSystemUIInputModule>();
        Require(input && input.enabled && input.actionsAsset && input.point?.action != null && input.leftClick?.action != null,
            "UI EventSystem 缺少输入模块、指针或点击绑定。");
        Require(hud.players is { Length: 2 } && hud.players[0] != hud.players[1] &&
            hud.entries is { Length: >= 6 } && hud.samples is { Length: 10 } && hud.logs is { Length: > 0 },
            "UI 缺少双方玩家、能力、手牌或日志槽位。");

        // HUD 各区及数组元素均为必填场景引用，单行按钮不需要副标题。
        CheckBindings(hud);
        Require(hud.cardBack && AssetDatabase.Contains(hud.cardBack) && hud.cardBack.height > hud.cardBack.width,
            "对手牌背应绑定独立的竖版纹理资产。");
        Require(hud.turnWatch && hud.turnNeedle && hud.turnWatch != hud.turnNeedle &&
            AssetDatabase.Contains(hud.turnWatch) && AssetDatabase.Contains(hud.turnNeedle) &&
            hud.turnDialShader && hud.turnDialShader.name == "Mysterious Cards/Turn Dial" &&
            hud.turnDialShader.FindPropertyIndex("_Sweep") >= 0 &&
            hud.turnDialShader.FindPropertyIndex("_Urgency") >= 0 &&
            hud.turnDialShader.FindPropertyIndex("_GearTurns") >= 0 &&
            hud.turnDialShader.FindPropertyIndex("_Unwind") >= 0 &&
            !ShaderUtil.ShaderHasError(hud.turnDialShader), "秒表、指针或机芯动画着色器未正确绑定。");
        Require(hud.table.gameObject.activeSelf && !hud.commands.gameObject.activeSelf &&
            !hud.targeting.gameObject.activeSelf && !hud.debugPanel.gameObject.activeSelf,
            "场景默认只显示战场，选择浮层和调试菜单应收起。");
        Require(hud.samples.Distinct().Count() == hud.samples.Length &&
            hud.samples.All(slot => slot.button && slot.button.image && slot.button.image.raycastTarget) &&
            hud.samples.SequenceEqual(hud.samples.OrderBy(slot => slot.transform.GetSiblingIndex())) &&
            hud.players.All(p => p.deckLabel != p.handLabel),
            "十个手牌槽需按绘制顺序绑定并接收射线，双方的手牌与牌库计数应独立。");
        Require(hud.menu && hud.menu != hud.endTurn && hud.menu != hud.reset && !hud.samples.Contains(hud.menu),
            "调试菜单按钮应独立于回合、重置和手牌控件。");
        Require(hud.quit.transform.IsChildOf(hud.debugPanel) && hud.quit != hud.reset && hud.quit != hud.menu &&
            hud.quit.button && hud.quit.button.image && hud.quit.button.image.raycastTarget,
            "退出游戏需绑定菜单内的独立按钮。");
        Require(!hud.review.gameObject.activeSelf && hud.review != hud.cancel && hud.review != hud.confirm,
            "查看终局按钮应独立绑定，开局保持隐藏。");
        Require(!hud.heroSwitch.gameObject.activeSelf && hud.heroSwitch.subtitle && !hud.heroNote.gameObject.activeSelf &&
            !hud.entries.Contains(hud.heroSwitch), "英雄进退场控件须独立绑定并默认隐藏。");
        Require(!hud.confirm.gameObject.activeSelf, "拖拽出牌后直接结算，旧确认按钮应保持隐藏。");
        Require(!hud.melee.gameObject.activeSelf, "普攻只通过拖拽发起，旧近战按钮应保持隐藏。");
        foreach (var player in hud.players)
            CheckBindings(player);
        foreach (var control in hud.GetComponentsInChildren<HudButton>(true))
        {
            bool multiline = hud.entries.Contains(control) || hud.samples.Contains(control);
            Require(control.button && control.button.image && control.title && (!multiline || control.subtitle),
                $"{control.name} 按钮或文本未绑定。");
        }
        Require(ui.tables is { Length: > 0 } && ui.tables.All(table => table), "UI 语言表缺失或含空引用。");
        return ui.tables;

        void CheckBindings(MonoBehaviour owner)
        {
            using var data = new SerializedObject(owner);
            using var field = data.GetIterator();
            while (field.NextVisible(true))
            {
                if (owner == hud && field.propertyPath is nameof(CombatHud.cardBack) or nameof(CombatHud.turnWatch)
                        or nameof(CombatHud.turnNeedle) or nameof(CombatHud.turnDialShader))
                    continue;
                if (field.propertyType == SerializedPropertyType.ObjectReference && field.propertyPath != "m_Script")
                    Require(field.objectReferenceValue is Component item && item.gameObject.scene == scene,
                        $"{owner.name}.{field.propertyPath} 未绑定本场景控件。");
            }
        }
    }

    private static IReadOnlyDictionary<string, CardDefinition> CheckDefinitions(CardData_SO[] cards)
    {
        var definitions = DefinitionBuilder.Build(cards);
        CheckUnit("guard", ActionType.Melee, 0);
        Require(((UnitDefinition)definitions["guard"]).HasKeyword(UnitKeyword.Vigil), "守卫须携带守望关键词。");
        CheckUnit("scout", ActionType.Melee, 1);
        CheckUnit("adept", ActionType.Ranged, 2);
        CheckUnit("fateReader", ActionType.Ranged, 1);
        CheckUnit("clubReceptionist", ActionType.Ranged, 1);
        CheckUnit("mysticEnthusiast", ActionType.Ranged, 1);
        CheckUnit("dreamInterpreter", ActionType.Ranged, 1);
        CheckUnit("mistwalker", ActionType.Melee, 1);
        CheckUnit("stuntDouble", ActionType.Melee, 1);
        CheckUnit("knifeAssistant", ActionType.Ranged, 1);
        CheckUnit("tightropeDancer", ActionType.Melee, 1);
        foreach (string id in new[] { "ward", "mend", "insight", "veil", "conceal", "fireball",
                     "dowsing", "goldDivination", "citrinePendant", "dangerOmen" })
        {
            var spell = definitions[id];
            Require(spell.CardType == CardType.Event && spell.Abilities.Count == 1 &&
                !spell.RequiresCaster,
                $"{id} 魔法类型、条目数、施法者要求或射程错误。");
        }
        var ally = new[] { AbilityTargetType.Ally };
        Require(definitions["dangerOmen"].PlayTargets.SequenceEqual(ally), "危机占卜需预测一名友军。");
        Require(definitions["dowsing"].IsAutomaticEvent && definitions["goldDivination"].IsAutomaticEvent &&
            definitions["citrinePendant"].IsAutomaticEvent, "三张占卜家法术打出时不应指定战场目标。");
        Require(definitions["insight"].IsAutomaticEvent && definitions["insight"].PlayTargets.Count == 0 &&
            definitions["mend"].PlayTargets.SequenceEqual(ally) &&
            definitions["veil"].PlayTargets.SequenceEqual(ally) && definitions["conceal"].PlayTargets.SequenceEqual(ally),
            "占卜须自动发动，月露、雾幕和隐秘帷幕须各选择一名友军。");
        // 数值取自当前资产。机制仍独立检查，避免合法的平衡调整被旧版数值拦住。
        foreach (var asset in cards)
        {
            string id = asset.CardId;
            var card = definitions[id];
            Require(card.CardAffiliation.Equals(asset.CardAffiliation) && card.CardRarity == asset.CardRarity &&
                card.Sequence == asset.Sequence && card.IsToken == asset.IsToken && card.IsKnife == asset.IsKnife &&
                card.Evanescent == asset.Evanescent, $"{id} 归属、稀有度、序列或标签与 GameData 不一致。");
            Require(card.BaseCost.Equals(asset.BaseCost), $"{id} 出牌费用与 GameData 不一致。");
            var local = JToken.FromObject(card);
            var online = local.ToObject<GameConfig.Card>().Build();
            Require(JToken.DeepEquals(local, JToken.FromObject(online)), $"{id} 联机重建后的卡牌与本地定义不一致。");
        }

        var self = new[] { AbilityTargetType.Self };
        var enemy = new[] { AbilityTargetType.Enemy };
        var owner = new[] { AbilityTargetType.Owner };
        var hero = new[] { AbilityTargetType.Hero };
        CheckEntry("dangerRehearsal", "unseal", AbilityTrigger.Unseal, hero, EffectType.Armor, EffectType.ReduceCrisisCooldown);
        CheckEntry("thinLine", "unseal", AbilityTrigger.Unseal, hero, EffectType.EnsureCrisis);
        CheckEntry("stuntDouble", "stuntGrowth", AbilityTrigger.HeroProtected, self, EffectType.Modify, EffectType.Heal);
        CheckEntry("knifeAssistant", "knifeCharge", AbilityTrigger.Activate,
            new[] { AbilityTargetType.EnemyCharacter }, EffectType.Damage);
        CheckEntry("finale", "unseal", AbilityTrigger.Unseal, enemy, EffectType.Damage, EffectType.ReplayOnPrecision);
        CheckEntry("sharpenCard", "unseal", AbilityTrigger.Unseal, enemy, EffectType.Damage, EffectType.PreciseDraw);
        CheckEntry("endlessEncore", "unseal", AbilityTrigger.Unseal, enemy, EffectType.Damage, EffectType.PreciseReturn);
        CheckEntry("roll", "unseal", AbilityTrigger.Unseal, ally, EffectType.TemporaryMovement);
        CheckEntry("tightropeDancer", "stepAttack", AbilityTrigger.ActiveMove, self, EffectType.StepAttack);
        CheckEntry("behindCurtain", "unseal", AbilityTrigger.Unseal, new[] { AbilityTargetType.Ally, AbilityTargetType.Owner },
            EffectType.RetreatStealth, EffectType.Draw);
        foreach (var id in new[] { "lightKnife", "heavyKnife" })
        {
            CheckEntry(id, "unseal", AbilityTrigger.Unseal, enemy, EffectType.Damage);
            Require(definitions[id].RequiresCaster && definitions[id].SpellRange > 0,
                $"{id} 应从英雄处按射线施放。");
        }
        foreach (var id in new[] { "sharpenCard", "endlessEncore" })
            Require(definitions[id] is { IsKnife: true, IsToken: false, Evanescent: false },
                $"{id} 应为可构筑、可跨回合保留的纸牌飞刀。");
        CheckEntry("fateReader", "fulfillment", AbilityTrigger.Fulfillment, owner, EffectType.Draw);
        CheckEntry("clubReceptionist", "fulfillment", AbilityTrigger.Fulfillment, owner, EffectType.TemporaryGold);
        CheckEntry("mysticEnthusiast", "fulfillment", AbilityTrigger.Fulfillment, self, EffectType.Armor);
        CheckEntry("dreamInterpreter", "protectDivination", AbilityTrigger.Passive, self, EffectType.ProtectDivination);
        CheckEntry("dowsing", "unseal", AbilityTrigger.Unseal, owner, EffectType.Discover);
        CheckEntry("goldDivination", "unseal", AbilityTrigger.Unseal, owner, EffectType.PredictGold);
        CheckEntry("dangerOmen", "unseal", AbilityTrigger.Unseal, ally, EffectType.PredictHarm);
        CheckEntry("citrinePendant", "unseal", AbilityTrigger.Unseal, owner, EffectType.GainRevelation);
        CheckEntry("scout", "resonance", AbilityTrigger.Activate, enemy, EffectType.Damage);
        var scout = (UnitDefinition)definitions["scout"];
        var scoutAsset = (UnitCardData_SO)cards.Single(c => c.CardId == "scout");
        Require(scoutAsset.ChargeRules.Count == 1 && AssetDatabase.Contains(scoutAsset.ChargeRules[0]) &&
            scout.ChargeRules.Count == 1 && scout.ChargeRules[0].Trigger == ChargeTrigger.CardPlayed &&
            scout.ChargeRules[0].Count == ChargeCount.Fixed, "斥候须引用出牌获得共鸣的规则。");
        using (var rule = new SerializedObject(scoutAsset.ChargeRules[0]))
            Require(scout.ChargeRules[0].Amount == rule.FindProperty("amount").intValue,
                "斥候的共鸣获取量与 GameData 不一致。");
        CheckEntry("ward", "unseal", AbilityTrigger.Unseal, ally, EffectType.Armor);
        CheckEntry("mend", "unseal", AbilityTrigger.Unseal, ally, EffectType.Heal);
        CheckEntry("insight", "unseal", AbilityTrigger.Unseal, new[] { AbilityTargetType.Owner }, EffectType.Draw);
        CheckEntry("veil", "unseal", AbilityTrigger.Unseal, ally, EffectType.Shield);
        CheckEntry("mistwalker", "unseal", AbilityTrigger.Unseal, self, EffectType.Stealth);
        CheckEntry("conceal", "unseal", AbilityTrigger.Unseal, ally, EffectType.Stealth);
        var cell = new[] { AbilityTargetType.Cell };
        CheckEntry("fireball", "unseal", AbilityTrigger.Unseal, cell, EffectType.Fire);
        var fireball = definitions["fireball"];
        Require(fireball.TargetsCell && !fireball.IsAutomaticEvent && fireball.PlayTargets.Count == 0 &&
            fireball.FireEffect != null, "火弹术应选择一个战区格并点燃范围内的地格。");
        CheckEntry("adept", "heal", AbilityTrigger.Activate, ally, EffectType.Heal);
        CheckEntry("adept", "mark", AbilityTrigger.Activate, enemy, EffectType.AddStatus);

        // 仅在临时枚举中传入重复项，不修改场景列表或资产。
        try
        {
            DefinitionBuilder.Build(cards.Append(cards[0]));
            throw new InvalidOperationException("重复卡牌 ID 未被拒绝。");
        }
        catch (ArgumentException error) when (error.Message.Contains(cards[0].CardId))
        {
            Require(DefinitionBuilder.Build(cards).Count == definitions.Count, "重复项错误污染了后续构建。");
        }
        return definitions;

        void CheckUnit(string id, ActionType type, int entries)
        {
            var asset = (UnitCardData_SO)cards.Single(c => c.CardId == id);
            var unit = definitions[id] as UnitDefinition;
            Require(unit != null && unit.ActionType == type && unit.Abilities.Count == entries &&
                unit.CreatureTypes.SequenceEqual(new[] { CreatureType.Human }) &&
                unit.Keywords == asset.Keywords
                    .Aggregate(UnitKeyword.None, (value, keyword) => value | keyword.Keyword) &&
                unit.CanInfiltrate == (id == "mistwalker") &&
                (id is "scout" or "knifeAssistant" || unit.ChargeRules.Count == 0),
                $"{id} 关键词、行动类型、能力数或生物标签错误。");
            Require(unit.BaseMaxHealth == asset.BaseMaxHealth && unit.BaseAttack == asset.BaseAttack &&
                unit.BaseArmor == asset.BaseArmor && unit.BaseMovementRange == asset.BaseMovementRange &&
                unit.BaseMovesPerTurn == asset.BaseMovesPerTurn && unit.BaseAttacksPerTurn == asset.BaseAttacksPerTurn &&
                unit.BaseAbilityRange == asset.AbilityRange && unit.ChargeLimit == asset.ChargeLimit,
                $"{id} 基础属性、行动次数、射程或共鸣上限与 GameData 不一致。");
        }

        void CheckEntry(string id, string entry, AbilityTrigger trigger, AbilityTargetType[] targets,
            params EffectType[] expectedTypes)
        {
            var binding = cards.Single(c => c.CardId == id).CardAbilities.Single(a => a.EntryId == entry);
            var ability = definitions[id].Abilities.SingleOrDefault(a => a.EntryId == entry);
            int templateId = trigger switch
            {
                AbilityTrigger.Unseal => 1,
                AbilityTrigger.Echoes => 2,
                AbilityTrigger.Passive => 5,
                AbilityTrigger.Fulfillment => 6,
                AbilityTrigger.HeroProtected => 7,
                AbilityTrigger.ActiveMove => 8,
                _ => 3
            };
            Require(ability != null && ability.Trigger == trigger && ability.AbilityId == templateId &&
                ability.Targets.SequenceEqual(targets) && ability.Effects.Count == expectedTypes.Length,
                $"{id}.{entry} 模板、目标槽或效果数量错误。");
            Require(ability.Cost.Equals(binding.Cost) && ability.ChargeCost == binding.ChargeCost &&
                ability.Range == binding.Range, $"{id}.{entry} 费用、共鸣消耗或射程与 GameData 不一致。");
            CheckRevelation(ability, id switch
            {
                "dowsing" => RevelationEffect.Draw,
                "goldDivination" => RevelationEffect.DivineGold,
                "dangerOmen" => RevelationEffect.SecondAlly,
                _ => RevelationEffect.None
            });

            for (int i = 0; i < expectedTypes.Length; i++)
            {
                var effect = ability.Effects[i];
                var configured = binding.Effects[i];
                Require(effect.Type == expectedTypes[i] && effect.TargetIndex == (targets.Length == 1 ? 0 : i) &&
                    (effect.Type != EffectType.AddStatus || effect.StatusId == "mark"),
                    $"{id}.{entry} 第 {i + 1} 个效果类型、状态或目标槽错误。");
                var expected = configured.Effect.Build(configured.TargetIndex);
                Require(JToken.DeepEquals(JToken.FromObject(effect), JToken.FromObject(expected)),
                    $"{id}.{entry} 效果参数与 {configured.Effect.name} 不一致。");
            }
        }
    }

    // 用当前实际伤害创建木靶，避免平衡调整后拿旧数值代替 Inspector 的配置。
    private static void CheckClownCombo(CombatSetup_SO setup, IReadOnlyDictionary<string, CardDefinition> definitions)
    {
        var finale = definitions["finale"];
        var effects = finale.Abilities.Single().Effects;
        var dummy = new UnitDefinition("clownCheckTarget", effects[0].Amount, 0, 0, 0, 0, 0, 0, Array.Empty<AbilityDefinition>());
        var card = (UnitDefinition)definitions["knifeAssistant"];
        var b = new BattleRules(definitions.Values.Append(dummy), gold: finale.BaseCost.Gold + card.BaseCost.Gold,
            spirituality: finale.BaseCost.Spirituality + card.BaseCost.Spirituality);
        var target = b.Spawn(dummy.CardId, 1, 1);
        var hero = b.SpawnHero(1, setup.p2Hero.Build(), 2);
        var charges = card.ChargeRules;
        var drive = card.Abilities.Single();
        Require(charges.Count == 2 && charges.All(rule => rule.Count == ChargeCount.Fixed) &&
            charges.Any(rule => rule.Trigger == ChargeTrigger.Deployed) && charges.Any(rule => rule.Trigger == ChargeTrigger.PreciseKill) &&
            drive.ChargeCost == 1, "飞刀助手应通过启封和己方精准击杀获得共鸣，每次驱动消耗一点。");
        Require(b.BeginTurn(0, 1) && b.Execute(BattleAction.Play(0, card.CardId, 0)).Success, "飞刀助手应能在后排部署。");
        var assistant = b.Board.At(0);
        Require(assistant.Charges == charges.Single(rule => rule.Trigger == ChargeTrigger.Deployed).Amount,
            "飞刀助手启封应立即获得共鸣。");
        var spell = BattleAction.Play(0, finale.CardId);
        spell.Targets = new[] { target.Id };
        Require(b.Execute(spell).Success && target.IsDead &&
            assistant.Charges == charges.Sum(rule => rule.Amount) && b.PendingReplays == effects[1].Amount &&
            b.PendingGoldDamage == effects[0].Amount, "压轴表演精准击杀后应给飞刀助手积攒共鸣并允许继续指定目标。");
        Require(b.Execute(BattleAction.GoldTarget(0, 0)).Success && !b.HasPendingGoldTarget,
            "放弃压轴表演追击后应恢复正常出牌。");
        int balance = assistant.Charges;
        Require(b.BeginTurn(1, 2) && b.BeginTurn(0, 3) && assistant.Charges == balance, "换回合不重复启封。");
        int before = hero.CurrentHealth + hero.CurrentArmor;
        Require(b.Execute(BattleAction.Activate(0, assistant.Id, drive.EntryId, hero.Id)).Success &&
            assistant.Charges == balance - 1 && hero.CurrentHealth + hero.CurrentArmor == before - drive.Effects.Single().Amount,
            "驱动可指定敌方英雄，扣除共鸣并按资产造成伤害。");
    }

    // 按联机导出时的字段名重建技能，避免离线可用而建房后丢失启示效果。
    private static void CheckRevelation(AbilityDefinition ability, RevelationEffect expected)
    {
        var skill = JsonConvert.DeserializeObject<GameConfig.Skill>(JsonConvert.SerializeObject(ability));
        var restored = skill.Build();
        Require(ability.Revelation == expected && restored.Revelation == expected &&
            restored.Effects.Select(e => (e.Type, e.Amount)).SequenceEqual(ability.Effects.Select(e => (e.Type, e.Amount))),
            $"{ability.EntryId} 的启示配置或联机效果与本地定义不一致。");
    }

    private static void CheckPortraits(CombatSetup_SO setup)
    {
        var frame = Resources.Load<Material>("CardFrames/FoolTwist");
        Require(frame && frame.shader && !ShaderUtil.ShaderHasError(frame.shader) &&
            frame.GetTexture("_RimTex") is Texture2D rim && rim.alphaIsTransparency &&
            frame.GetTexture("_FrameMask") is Texture2D mask && !mask.isDataSRGB &&
            rim.width * mask.height == rim.height * mask.width,
            "愚者专属框需要透明框图、等比的线性遮罩和可用的着色器。");
        Require(setup.cardTearShader && AssetDatabase.Contains(setup.cardTearShader) &&
            setup.cardTearShader.name == "Mysterious Cards/Card Tear" && !ShaderUtil.ShaderHasError(setup.cardTearShader),
            "CombatSetup 需要有效的满手撕牌着色器。");
        Require(setup.cardFireShader && AssetDatabase.Contains(setup.cardFireShader) &&
            setup.cardFireShader.name == "Mysterious Cards/Card Fire" && !ShaderUtil.ShaderHasError(setup.cardFireShader),
            "战场卡面的火焰着色器未绑定或编译失败。");
        var material = setup.shieldMaterial;
        Require(material && AssetDatabase.Contains(material) && material.shader &&
            material.shader.name == "Mysterious Cards/Mist Shield" && !ShaderUtil.ShaderHasError(material.shader),
            "CombatSetup 需要有效的护罩材质和着色器。");
        var resources = setup.resourceSymbols;
        Require(resources && AssetDatabase.Contains(resources) && resources.width % 3 == 0 &&
            resources.width * 2 == resources.height * 3 && resources.alphaIsTransparency,
            "CombatSetup 需要含透明通道的 3 × 2 资源图集，上排为空、下排为满。");
        var omens = setup.revelationSymbols;
        Require(omens && AssetDatabase.Contains(omens) && omens.width == omens.height &&
            omens.alphaIsTransparency && omens != resources,
            "CombatSetup 需要透明的占卜图集，上排为奇偶金镑，下排为两种吊坠。");
        var symbols = setup.combatSymbols;
        Require(symbols && AssetDatabase.Contains(symbols) && symbols.width * 2 == symbols.height * 3,
            "CombatSetup 需要 3 × 2 的属性与战斗反馈图集。");
        // 同一张图集中的不同切片可分别用于角色。双方英雄只检查一次。
        var portraits = new Dictionary<string, Sprite>();
        foreach (string id in setup.cards.Select(card => card.CardId).Append(CombatSetup_SO.HeroCardId))
        {
            var sprite = id == CombatSetup_SO.HeroCardId ? setup.heroArtwork :
                setup.cards.Single(card => card.CardId == id).Artwork;
            Require(sprite && sprite.texture && AssetDatabase.Contains(sprite), $"{id} 未绑定有效的 Sprite 资产。");
            string path = AssetDatabase.GetAssetPath(sprite);
            foreach (var previous in portraits)
                Require(AssetDatabase.GetAssetPath(previous.Value) != path || !previous.Value.rect.Overlaps(sprite.rect),
                    $"{id} 和 {previous.Key} 在 {path} 的切片区域重叠。");
            portraits.Add(id, sprite);
        }
    }

    private static void CheckTables(StringTable[] tables, CombatSetup_SO setup)
    {
        var terms = Pair("GameTerms", "test.switchMap", "test.reloadUI", "test.quit", "test.hand", "test.deck", "test.newCard",
            "test.emptyHand", "test.noCards", "test.deploymentFull", "test.openingHint", "test.nextFatigue",
            "test.deployment", "test.dropUnit", "test.dropSpell", "test.dropNext", "test.dragAlly", "test.dragEnemy",
            "test.castArea", "test.pickCaster", "test.dropCaster", "test.spellRange", "test.dropCasterNow",
            "test.canMove", "test.canAttack", "test.zoom", "test.dragOnly", "test.skillHint",
            "test.ownSide", "test.enemySide", "test.ownTag", "test.enemyTag",
            "test.ownTurn", "test.enemyTurn", "test.ownFirst", "test.enemyFirst",
            "test.firstSeat", "test.secondSeat", "test.pickOrder", "test.conceded",
            "test.hero", "test.victory", "test.draw", "test.restart",
            "test.review", "test.result", "test.finished", "test.heroFell", "test.bothFell",
            "test.sequence", "test.heroRule", "test.heroGoal", "test.heroSummary",
            "test.seer", "pathway.Fool", "test.pendulum", "test.readHand", "test.scryHint", "test.scryOpen",
            "test.dream", "test.crisisSense", "keyword.Counter", "keyword.Counter.desc",
            "test.openSeer", "test.predictUnit", "test.predictEvent", "test.dreamHit", "test.dreamMiss",
            "test.dreamIncoming", "test.dreamThreat", "test.readingWait",
            "test.revelationUsed", "test.revelationUnused", "test.readingStarted",
            "test.readingSuccess", "test.readingFailure", "test.readingIncoming",
            "test.awaitReading", "test.goldThreat", "test.forecastCount",
            "test.harmThreat", "test.harmHit", "test.harmMiss", "test.harmExpired", "test.omenPickOther",
            "test.revealSecondAlly", "test.temporaryMovement", "keyword.TemporaryMovement", "keyword.TemporaryMovement.desc",
            "test.failureProtected", "test.dreamCounter", "test.dreamPenalty",
            "test.goldHit", "test.goldHitDraw", "test.deckUnchanged",
            "test.deckShuffled", "test.noSeal", "test.digestionUnchanged",
            "test.clown", "test.agile", "test.agile.desc", "test.cardThrow", "test.cardThrow.desc",
            "test.advance", "test.advanceTitle", "test.advanceChoose", "test.advanceLocked", "test.advanceReady",
            "test.advanceCost", "test.advanceShort", "test.advanceInfo", "test.advancePassive", "test.advanceActive",
            "test.advanceLearned", "test.scryIndependent", "test.throwRules", "archive.derivativeKeywords",
            "test.hornacisGoat", "test.humanFaceRose", "test.hornCrystal",
            "test.materialRefresh", "test.advancingTurns", "test.restHero", "test.seekPrice", "test.collectedCount",
            "test.potionFormula", "test.acquired", "test.needCrystal", "test.needFlower",
            "test.seekConfirm", "test.backToBattle", "test.promotionHint", "test.beginPromotion",
            "test.scryLock", "test.scryHandHint", "test.scryRight", "test.scryWrong", "test.digestion",
            "test.scryOrder", "test.scryResult", "test.correct", "test.incorrect", "test.repeatMiss",
            "test.scryTurns", "test.digestionProgress", "keyword.Seal", "keyword.Seal.desc",
            "keyword.Shield", "keyword.Shield.desc", "keyword.Cooldown", "keyword.Cooldown.desc",
            "keyword.TemporaryGold", "keyword.TemporaryGold.desc", "test.pendingGold", "test.bonusGold",
            "keyword.Vigil", "keyword.Vigil.desc", "test.tauntProtection", "test.tauntEntrances",
            "keyword.Charge", "keyword.Charge.desc", "archive.activationCharge",
            "keyword.Precision", "keyword.Evanescent", "keyword.Knife", "keyword.Token",
            "keyword.TemporaryAttack", "test.revelation.desc", "test.turnStart.desc", "effect.Fire.desc",
            "keyword.Revelation", "keyword.Revelation.desc", "keyword.Discover", "keyword.Discover.desc",
            "test.protectDivination",
            "keyword.Infiltrate", "keyword.Infiltrate.desc", "keyword.Stealth", "keyword.Stealth.desc",
            "test.stealthTurns", "test.stealthPermanent", "test.allEnemies", "test.tauntSuppressed",
            "test.cellTarget", "test.dragCell", "test.dropCell", "test.fireArea", "test.fireTurns",
            "test.scryHandHit", "test.scryShuffled", "test.scrySeal", "test.scrySkip", "test.scryMiss",
            "test.scryUndo", "test.scryConfirm", "test.scryContinue", "test.scryPickHint", "test.scryCopyHint",
            "test.scryCooldown", "test.scrySpent", "test.scryStep", "test.scryFront", "test.scryProgress",
            "test.scryChain", "test.scryOnce", "test.scryNoChange", "test.scryProgressRule", "test.cooldownPair",
            "test.enter", "test.withdraw", "test.return", "test.firstEntry",
            "test.heroCost", "test.backRow", "test.rowFull", "test.returnBlocked",
            "test.pickEntry", "test.enterHint", "test.withdrawHint", "test.returnHint",
            "test.reserveHint", "test.reserveHero", "test.selectReserve",
            "test.skills", "test.noSkills", "test.self", "test.allyTarget", "test.enemyTarget",
            "test.ongoing", "test.statusSingle", "test.state", "test.owner", "test.shieldStatus",
            "test.chooseAbility", "test.rotateAbility", "test.journal", "test.journalEmpty",
            "test.journalAttack", "test.journalCast", "test.journalScroll", "test.dragHero",
            "test.dragReturn", "test.dropHero", "test.dropWithdraw", "test.dragWithdraw",
            "test.dragBoard", "test.clickSkill", "test.playOrEnter",
            "test.rightSkill", "test.orderUnit", "test.clickMove", "test.clickAttack",
            "test.planPath", "test.confirmPath", "test.undoPath", "test.openSkills",
            "oldOne.Mysteries", "oldOne.Almighty", "oldOne.Darkness", "oldOne.Calamity", "oldOne.Origin",
            "oldOne.Knowledge", "oldOne.Light", "oldOne.Anarchy", "oldOne.Devils",
            "map.classic", "map.twilight", "rarity.Standard", "ratity.Grade3", "ratity.Grade2", "rarity.Grade1", "rarity.Grade0");
        foreach (PathwayType path in Enum.GetValues(typeof(PathwayType)))
            if (path != PathwayType.None) Require(terms.Contains("pathway." + path), $"缺少 {path} 的途径名称。");
        var names = Pair("AbilityName", "cardAbility.Unseal", "cardAbility.Echoes", "cardAbility.Activate",
            "cardAbility.Advance", "cardAbility.Advance.desc", "cardAbility.Passive", "cardAbility.Passive.desc",
            "cardAbility.Fulfillment", "cardAbility.Fulfillment.desc");
        var effects = Pair("EffectName", "effect.Damage", "effect.Armor", "effect.Posion", "effect.bleed", "effect.Draw",
            "effect.Shield", "effect.Scry", "effect.ReadHand", "effect.Dream", "effect.CrisisSense", "effect.Stealth", "effect.Fire", "effect.TemporaryGold",
            "effect.Discover", "effect.ProtectDivination", "effect.PredictGold", "effect.GainRevelation",
            "effect.PredictHarm",
            "effect.GrantKeyword", "effect.RemoveKeyword");
        var descriptionTables = new[] { terms, names, effects };

        foreach (FailureReason reason in Enum.GetValues(typeof(FailureReason)))
            if (reason != FailureReason.None)
                Require(terms.Contains($"fail.{reason}"), $"缺少 fail.{reason}。");
        foreach (string kind in Enum.GetNames(typeof(BattleEventType)))
            Require(terms.Contains($"log.{kind}"), $"缺少 log.{kind}。");

        var seer = setup.p1Hero.sequence;
        Require(seer && seer == setup.p2Hero.sequence && AssetDatabase.Contains(seer) &&
            seer.Pathway == PathwayType.Fool && seer.Rank == SequenceRank.Sequence9 &&
            seer.DigestionLimit == 10 && seer.DigestionInterval == 2,
            "两位英雄应共用愚者途径序列 9 的占卜家资产。");
        CheckKey(seer.SequenceName, terms, "test.seer");
        foreach (string id in new[] { "pendulum", "readHand", "dream" })
        {
            var entry = seer.Candidates.SingleOrDefault(candidate => candidate.EntryId == id);
            Require(entry != null && AssetDatabase.Contains(entry.Template) &&
                entry.Effects.All(binding => AssetDatabase.Contains(binding.Effect)),
                $"占卜家 {id} 须引用已保存的主动能力模板和效果资产。");
            CheckKey(entry.Template.AbilityName, names, "cardAbility.Activate");
            CheckDescription(entry.Template.Description, entry.Template.name);
            CheckDescription(entry.Description, id);
            CheckDescription(entry.SuccessDescription, $"{id} 猜对");
            CheckDescription(entry.FailureDescription, $"{id} 猜错");
        }

        var clown = seer.NextSequence;
        Require(clown && AssetDatabase.Contains(clown) && clown.Pathway == PathwayType.Fool &&
            clown.Rank == SequenceRank.Sequence8 && clown.GoldCost == 3 && clown.SpiritBonus == 2 &&
            clown.DigestionLimit == 12 && clown.DigestionInterval == 2,
            "占卜家须引用已保存的小丑序列 8 资产，寻材付 3 金镑、灵性上限 +2，消化上限 12、间隔 2。");
        Require(clown.Artwork && clown.Artwork.texture && AssetDatabase.Contains(clown.Artwork) &&
            clown.Artwork != setup.heroArtwork, "小丑应绑定独立的晋升立绘。");
        Require(clown.Recipe && AssetDatabase.Contains(clown.Recipe) && clown.Recipe.goatHealth == 5 &&
            clown.Recipe.refreshTurns == 5 && clown.Recipe.duration == 2, "小丑配方应为 5 生命、5 回合刷新、2 回合晋升。");
        Require(clown.GoatArtwork && clown.RoseArtwork && clown.GoatArtwork != clown.RoseArtwork &&
            AssetDatabase.Contains(clown.GoatArtwork) && AssetDatabase.Contains(clown.RoseArtwork) &&
            clown.GoatArtwork.texture && clown.RoseArtwork.texture, "小丑配方缺少独立的灰山羊或人脸玫瑰素材。");
        CheckKey(clown.SequenceName, terms, "test.clown");
        Require(clown.Candidates is { Count: 3 }, "小丑应提供身手敏捷、纸牌飞刀、危机感知三项候选能力。");
        foreach (string id in new[] { "agile", "cardThrow", "crisisSense" })
        {
            var entry = clown.Candidates.SingleOrDefault(candidate => candidate?.EntryId == id);
            var trigger = id == "agile" ? AbilityTrigger.Advance :
                id == "crisisSense" ? AbilityTrigger.Passive : AbilityTrigger.Activate;
            Require(entry != null && entry.Template && AssetDatabase.Contains(entry.Template) &&
                entry.Template.Trigger == trigger && entry.Effects is { Count: 1 } &&
                entry.Effects[0]?.Effect && AssetDatabase.Contains(entry.Effects[0].Effect),
                $"小丑 {id} 须引用已保存的 {trigger} 模板和一项效果资产。");
            CheckKey(entry.Template.AbilityName, names, $"cardAbility.{trigger}");
            CheckDescription(entry.Template.Description, entry.Template.name);
            CheckDescription(entry.Description, id);
        }

        var chinese = tables.Single(t => t.SharedData == terms && t.LocaleIdentifier.Code == "zh-Hans");
        foreach (var card in setup.cards)
        {
            CheckKey(card.CardName, terms, $"test.{card.CardId}");
            Require(card.IsDivination == chinese.GetEntry($"test.{card.CardId}").LocalizedValue.Contains("占卜"),
                $"{card.CardId} 的「占卜牌」标记应与中文牌名一致。");
            CheckDescription(card.Description, card.CardId);
            foreach (var entry in card.CardAbilities)
            {
                var template = entry.Template;
                Require(AssetDatabase.Contains(template) && entry.Effects.All(binding => AssetDatabase.Contains(binding.Effect)),
                    $"{card.CardId}.{entry.EntryId} 必须引用已保存的能力模板和效果资产。");
                var label = template.Trigger is AbilityTrigger.HeroProtected or AbilityTrigger.ActiveMove
                    ? AbilityTrigger.Passive : template.Trigger;
                CheckKey(template.AbilityName, names, $"cardAbility.{label}");
                CheckDescription(template.Description, template.name);
                CheckDescription(entry.Description, $"{card.CardId}.{entry.EntryId}");
                if (template.Trigger == AbilityTrigger.Activate)
                    Require(terms.Contains($"test.{entry.EntryId}"), $"缺少 test.{entry.EntryId}。");
            }
        }

        SharedTableData Pair(string name, params string[] originalKeys)
        {
            var pair = tables.Where(t => t.SharedData != null && t.TableCollectionName == name).ToArray();
            Require(pair.Length == 2 && pair[0].SharedData == pair[1].SharedData &&
                pair.Any(t => t.LocaleIdentifier.Code == "zh-Hans") && pair.Any(t => t.LocaleIdentifier.Code == "en"),
                $"{name} 应引用简中和英语各一张表并共用键表。");
            var shared = pair[0].SharedData;
            var duplicate = shared.Entries.GroupBy(item => item.Key).FirstOrDefault(group => group.Count() > 1);
            Require(duplicate == null, $"{name} 有重复语言键 {duplicate?.Key}。");
            foreach (string key in originalKeys)
                Require(shared.Contains(key), $"{name} 缺少原始键 {key}。");

            foreach (var item in shared.Entries.Where(item => item.Key.StartsWith("keyword.", StringComparison.Ordinal) ||
                item.Key.StartsWith("cardAbility.", StringComparison.Ordinal)))
            {
                var counterpart = item.Key.EndsWith(".desc", StringComparison.Ordinal)
                    ? item.Key.Substring(0, item.Key.Length - 5) : item.Key + ".desc";
                Require(shared.Contains(counterpart), $"{name} 的档案词条 {item.Key} 缺少配对的 {counterpart}。");
            }

            foreach (var item in shared.Entries)
            foreach (var table in pair)
                Require(!string.IsNullOrWhiteSpace(table.GetEntry(item.Id)?.LocalizedValue), $"{table.name} 缺少 {item.Key}。");
            return shared;
        }

        // Pair 已逐项验证中英文。描述可以在 Inspector 中改绑，只要求实际引用的条目存在。
        void CheckDescription(LocalizedString text, string owner)
        {
            Require(text != null && !text.IsEmpty, $"{owner} 缺少描述。");
            var reference = text.TableReference;
            var table = descriptionTables.FirstOrDefault(t => reference.TableCollectionNameGuid != Guid.Empty
                ? t.TableCollectionNameGuid == reference.TableCollectionNameGuid
                : t.TableCollectionName == reference.TableCollectionName);
            Require(table != null, $"{owner} 描述未引用有效的语言表。");
            string key = text.TableEntryReference.ResolveKeyName(table);
            Require(!string.IsNullOrWhiteSpace(key) && table.Contains(key),
                $"{owner} 描述引用的条目在 {table.TableCollectionName} 中不存在。");
        }

        static void CheckKey(LocalizedString text, SharedTableData table, string key)
        {
            Require(text != null && text.TableReference.TableCollectionNameGuid == table.TableCollectionNameGuid &&
                text.TableEntryReference.ResolveKeyName(table) == key && table.Contains(key),
                $"未绑定 {table.TableCollectionName} 的 {key}。");
        }
    }

    private static void CheckPlacement(CombatSetup_SO setup, IReadOnlyDictionary<string, CardDefinition> definitions)
    {
        Require(setup.p1Deck && setup.p2Deck && AssetDatabase.Contains(setup.p1Deck) && AssetDatabase.Contains(setup.p2Deck),
            "需要两份落盘的牌组配置。");
        var battle = setup.CreateBattle(definitions);
        int first = setup.randomFirstPlayer ? battle.DeckSeed & 1 : setup.firstPlayer;
        Require(battle.TurnNumber == 1 && battle.CurrentPlayer == first && battle.OpeningPlayer == 1 - first,
            "应先决定先手，再让后手优先选择开局能力。");
        Require(BoardState.Rows == 7 && BoardState.Columns == 7 && BoardState.HomeRows == 2 &&
            Enumerable.Range(0, BoardState.Size).Count(cell => battle.Board.At(cell) != null) == setup.OpeningUnits.Length,
            "测试战区或实际初始单位数与配置不符。");
        Require(battle.HasDecks, "测试开局必须使用有限牌组。");
        var reserve = setup.ClownDeckIds();
        var clownPool = definitions.Values.Where(c => c.Sequence == 8 && !c.IsToken).Select(c => c.CardId).ToArray();
        Require(reserve.Length == 12 && clownPool.Length == 10 && clownPool.All(id => reserve.Contains(id)) &&
            definitions["endlessEncore"].CardRarity == CardRarity.Grade0 &&
            new[] { "lightKnife", "heavyKnife" }.All(id => definitions[id] is { IsToken: true, IsKnife: true, Evanescent: true }),
            "小丑默认备牌应包含 10 种可构筑卡，轻重飞刀只作为消逝衍生牌。");
        for (int id = 0; id < 2; id++)
        {
            var player = battle.Player(id);
            var cards = (id == 0 ? setup.p1Deck : setup.p2Deck).CardIds(setup.cards).ToArray();
            int count = cards.Length;
            Require(count == ExpectedDeck.Values.Sum() && ExpectedDeck.All(pair => cards.Count(c => c == pair.Key) == pair.Value),
                $"P{id + 1} 测试牌组应有 {ExpectedDeck.Count} 种卡，共 {ExpectedDeck.Values.Sum()} 张。");
            Require(player.Revelation == 0 && player.MaxRevelation == 3, $"P{id + 1} 启示点开局应为 0/3。");
            int total = setup.openingHand + (id == first && setup.firstPlayerDraws ? setup.drawsPerTurn : 0);
            Require(player.Hand.All(copy => copy.OwnerId == id && definitions[copy.Card.CardId] == copy.Card) &&
                player.Hand.Count == Math.Min(Math.Min(total, count), setup.handLimit) &&
                player.DeckCount == Math.Max(0, count - total) && player.MaxGold == setup.gold &&
                player.Gold == setup.gold && player.MaxSpirituality == setup.spiritCap, $"P{id + 1} 首回合手牌或资源不符。");
        }

        foreach (var entry in setup.OpeningUnits)
        {
            var unit = battle.Board.At(BoardState.Index(entry.row, entry.column));
            Require(unit != null && BoardState.IsDeploymentRow(entry.ownerId, unit.Definition, entry.row),
                $"开局单位 {entry.card.name} 应在可部署的前排或后排。");
            Require(unit != null && unit.OwnerId == entry.ownerId && unit.Card.CardId == entry.card.CardId,
                $"初始布置 ({entry.row},{entry.column}) 的单位或归属不符。");
        }

        Require(!battle.IsFinished && !definitions.ContainsKey(CombatSetup_SO.HeroCardId),
            "开局不应已结束，英雄不能出现在可打出的测试卡表。");
        CheckHero(0, setup.p1Hero);
        CheckHero(1, setup.p2Hero);
        Require(!ReferenceEquals(battle.Hero(0).Definition, battle.Hero(1).Definition),
            "两方的英雄配置须各自构建。");
        // 覆盖另一种先手，不用多次随机重开碰运气。教学固定 P2 不改变牌序。
        var restart = setup.CreateBattle(definitions, forcedSeed: 1 - first);
        int nextFirst = setup.randomFirstPlayer ? 1 - first : setup.firstPlayer;
        Require(restart.CurrentPlayer == nextFirst && restart.OpeningPlayer == 1 - nextFirst &&
            restart.Player(nextFirst).TurnsTaken == 1 && restart.Player(1 - nextFirst).TurnsTaken == 0,
            "换种子后先手或个人回合数不符。");
        var tutorial = setup.CreateBattle(definitions, forcedSeed: 0, forcedFirstPlayer: 1);
        Require(tutorial.CurrentPlayer == 1 && tutorial.OpeningPlayer == 0 && tutorial.DeckSeed == 0,
            "教学需可独立指定玩家先手。");
        Require(!ReferenceEquals(restart.Hero(0), battle.Hero(0)) && !ReferenceEquals(restart.Hero(1), battle.Hero(1)),
            "重开测试局应创建新的英雄实例。");
        Require(restart.ChooseOpening(1 - restart.CurrentPlayer, "readHand") &&
            restart.ChooseOpening(restart.CurrentPlayer, "pendulum") && restart.OpeningPlayer < 0,
            "双方应能分别选定开局占卜能力。");
        CheckOpeningScry(restart, "pendulum", "readHand");
        Require(restart.BeginTurn(1 - restart.CurrentPlayer, 2), "完成灵摆占卜后应能正常换手。");
        CheckOpeningScry(restart, "readHand", "pendulum");

        void CheckHero(int owner, CombatSetup_SO.HeroSetup config)
        {
            var hero = battle.Hero(owner);
            Require(hero != null && hero.IsHero && hero.OwnerId == owner && hero.HeroSequence == SequenceRank.Sequence9 &&
                hero.Card.CardId == CombatSetup_SO.HeroCardId && hero.Id == setup.OpeningUnits.Length + owner + 1 &&
                hero == battle.GetUnit(hero.Id) && hero.IsOffBoard && hero.ReturnCell == -1 &&
                battle.Board.Position(hero) == -1 && Enumerable.Range(0, BoardState.Columns)
                    .All(column => battle.Board.TargetAt(BoardState.Reserve(owner, column)) == hero),
                $"P{owner + 1} 英雄实例、序列或位置不符。");
            Require(!hero.IsDead && hero.CurrentHealth == config.maxHealth && hero.MaxHealth == config.maxHealth &&
                hero.CurrentArmor == config.armor && hero.Attack == config.attack && hero.Definition.ActionType == ActionType.Melee &&
                hero.MovementRange == config.movementRange && hero.MaxMovesPerTurn == 1 && hero.MaxAttacksPerTurn == 1,
                $"P{owner + 1} 英雄开局数值、移动或普攻次数不符。");
            Require(hero.Card.CardAffiliation.Pathway == PathwayType.Fool && hero.DigestionLimit == 10 &&
                hero.Card.Abilities.Count == 3 && hero.Card.Abilities.Select(a => a.EntryId).SequenceEqual(config.entryIds),
                $"P{owner + 1} 占卜家应按配置提供三项候选能力，消化上限为 10。");
            CheckAbility("pendulum", EffectType.Scry, 3, 2, RevelationEffect.Preserve);
            CheckAbility("readHand", EffectType.ReadHand, 2, 3, RevelationEffect.Retry);
            CheckAbility("dream", EffectType.Dream, 2, 2, RevelationEffect.None);
            CheckAdvancement(owner, hero.Definition.Advancement, config.sequence.NextSequence);

            void CheckAbility(string id, EffectType type, int success, int failure, RevelationEffect revelation)
            {
                var ability = hero.Card.Abilities.SingleOrDefault(a => a.EntryId == id);
                Require(ability != null && ability.Trigger == AbilityTrigger.Activate &&
                    ability.Cost.Gold == 0 && ability.Cost.Spirituality == 1 &&
                    ability.Targets.SequenceEqual(new[] { AbilityTargetType.Owner }) &&
                    ability.Effects.Count == 1 && ability.Effects[0].Type == type &&
                    ability.Effects[0].Amount == (type == EffectType.Dream ? 2 : 3) &&
                    ability.Effects[0].SuccessCooldown == success && ability.Effects[0].FailureCooldown == failure,
                    $"P{owner + 1} 占卜家 {id} 费用、目标、效果或冷却不符。");
                CheckRevelation(ability, revelation);
            }
        }
    }

    private static void CheckAdvancement(int owner, AdvancementDefinition step, SequenceData_SO target)
    {
        Require(step != null && step.Pathway == target.Pathway && step.Rank == target.Rank &&
            step.Recipe != null && step.Recipe.GoatHealth == target.Recipe.goatHealth &&
            step.Recipe.Duration == target.Recipe.duration && step.Recipe.RefreshTurns == target.Recipe.refreshTurns &&
            step.Cost.Gold == target.GoldCost && step.Cost.Spirituality == 0 && step.SpiritBonus == target.SpiritBonus &&
            step.DigestionLimit == target.DigestionLimit && step.DigestionInterval == target.DigestionInterval &&
            step.Candidates.Select(a => a.EntryId).SequenceEqual(target.Candidates.Select(c => c.EntryId)),
            $"P{owner + 1} 开局晋升定义与小丑序列资产不符。");

        var sense = step.Candidates.Single(a => a.EntryId == "crisisSense");
        Require(sense.Trigger == AbilityTrigger.Passive && sense.Targets.SequenceEqual(new[] { AbilityTargetType.Self }) &&
            sense.Effects.Count == 1 && sense.Effects[0].Type == EffectType.CrisisSense &&
            sense.Effects[0].Amount == 25 && sense.Effects[0].SuccessCooldown == 2,
            "危机感知应有 25% 概率规避，成功后冷却 2 回合。");
        var agile = step.Candidates.Single(a => a.EntryId == "agile");
        Require(agile.Trigger == AbilityTrigger.Advance && agile.AbilityId == 4 && agile.Range == 0 &&
            agile.Cost.Gold == 0 && agile.Cost.Spirituality == 0 &&
            agile.Targets.SequenceEqual(new[] { AbilityTargetType.Self }) && agile.Effects.Count == 1 &&
            agile.Effects[0].Type == EffectType.Modify && agile.Effects[0].TargetIndex == 0 &&
            agile.Effects[0].Modifiers.Equals(new UnitStatModifiers { MovementRange = 1, MovesPerTurn = 1, SharedMovement = true }),
            $"P{owner + 1} 身手敏捷应在晋升时增加 1 步幅并可拆分为两次移动。");
        var cardThrow = step.Candidates.Single(a => a.EntryId == "cardThrow");
        Require(cardThrow.Trigger == AbilityTrigger.Activate && cardThrow.AbilityId == 3 &&
            cardThrow.Range == 4 && cardThrow.Cost.Gold == 0 && cardThrow.Cost.Spirituality == 1 &&
            cardThrow.Targets.SequenceEqual(new[] { AbilityTargetType.Self }) && cardThrow.Effects.Count == 1 &&
            cardThrow.ConjuresKnives &&
            cardThrow.Effects[0].TargetIndex == 0,
            $"P{owner + 1} 纸牌飞刀应为射程 4 的主动能力，消耗 1 灵性生成轻、重飞刀。");
    }

    private static void CheckOpeningScry(BattleRules battle, string entry, string other)
    {
        int owner = battle.CurrentPlayer;
        var player = battle.Player(owner);
        var hero = battle.Hero(owner);
        int spirit = player.Spirituality;
        int digestion = hero.Digestion;
        var effect = hero.Card.Abilities.Single(a => a.EntryId == entry).Effects[0];
        Require(battle.Execute(BattleAction.Activate(owner, hero.Id, entry)).Success &&
            player.Spirituality == spirit - 1, $"场外发动 {entry} 应先消耗 1 灵性。");
        var choice = battle.ScryFor(owner);
        Require(choice != null && choice.EntryId == entry && choice.ReadsHand == (entry == "readHand") &&
            choice.Cards.Count == 3 && choice.Correct == null && battle.ScryFor(1 - owner) == null,
            $"{entry} 仅应向发动方提供三张待猜的牌。");
        Require(battle.GuessScry(owner, 0) && !battle.GuessScry(owner, 1), $"{entry} 应只允许猜一次。");
        var result = battle.ScryFor(owner);
        Require(result != null && result.Correct.HasValue && result.GuessIndex == 0 &&
            result.Cooldown == (result.Correct.Value ? effect.SuccessCooldown : effect.FailureCooldown) &&
            result.DigestionDelta == (result.Correct.Value ? 1 : 0) && hero.Digestion == digestion + result.DigestionDelta,
            $"{entry} 猜牌结果、冷却或消化进度不符。");
        bool finished = result.Correct.Value && !result.ReadsHand
            ? battle.FinishScry(owner, false, 2, 1, 0)
            : battle.FinishScry(owner);
        Require(finished && battle.ScryFor(owner) == null && hero.ScryCooldown(entry) == result.Cooldown &&
            player.Spirituality == spirit - 1 &&
            hero.Card.Abilities.Count == 1 && !battle.Preview(BattleAction.Activate(owner, hero.Id, other)).Success &&
            battle.Preview(BattleAction.Activate(owner, hero.Id, entry)).Reason == FailureReason.ScryUsed,
            $"{entry} 结束后应保留冷却和费用，不能使用未选择的 {other} 或同回合再次占卜。");
    }

    // 仅供命令行验收构建使用，不改变项目的场景列表或全局编译符号。
    public static void Build()
    {
        Check();
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-combatBuildPath");
        if (index < 0 || index + 1 >= args.Length || !Path.IsPathRooted(args[index + 1]) ||
            !args[index + 1].EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请用 -combatBuildPath 指定临时 macOS Player 的 .app 绝对路径。");

        bool rooms = Array.IndexOf(args, "-roomClient") >= 0;
        if (rooms)
            ExportRoomConfig.Export();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = ScenePaths,
            target = BuildTarget.StandaloneOSX,
            locationPathName = args[index + 1],
            options = rooms ? BuildOptions.CompressWithLz4 : BuildOptions.None,
            extraScriptingDefines = new[] { rooms ? "ROOM_CHECKS" : "COMBAT_CHECKS" }
        });
        Require(report.summary.result == BuildResult.Succeeded, $"macOS 测试构建失败，错误数 {report.summary.totalErrors}。");
    }
}
