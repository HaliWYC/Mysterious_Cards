using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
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
        ["guard"] = 5, ["scout"] = 5, ["adept"] = 5, ["ward"] = 5,
        ["aegis"] = 2, ["pact"] = 2, ["channel"] = 2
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
                    Require(map.boardArtwork && AssetDatabase.Contains(map.boardArtwork),
                        $"{path} 未引用棋盘美术资产。");
                    Require(map.setup && AssetDatabase.Contains(map.setup) && !string.IsNullOrWhiteSpace(map.mapKey) &&
                        map.cellSize.x > 0 && map.cellSize.y > 0, $"{path} 缺少开局配置、地图键或有效格子尺寸。");
                    Require(Mathf.Abs(map.cellSize.y / map.cellSize.x - 1.81f) < 0.01f,
                        $"{path} 地砖模型的纵深应约为宽度的 1.81 倍。");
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
        CheckTables(tables, setup.cards);
        CheckPlacement(setup, definitions);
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
                if (owner == hud && field.propertyPath == nameof(CombatHud.cardBack))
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
        CheckUnit("guard", 10, 4, 3, ActionType.Melee, 2);
        CheckUnit("scout", 6, 3, 0, ActionType.Melee, 1);
        CheckUnit("adept", 10, 2, 0, ActionType.Ranged, 6);
        foreach (string id in new[] { "ward", "aegis", "pact", "channel" })
        {
            var spell = definitions[id];
            Require(spell.CardType == CardType.Event && spell.Abilities.Count == 1 &&
                spell.RequiresCaster == (id == "channel") && (!spell.RequiresCaster || spell.SpellRange == 4),
                $"{id} 魔法类型、条目数、施法者要求或射程错误。");
        }
        Require(definitions["aegis"].IsAutomaticEvent && definitions["aegis"].PlayTargets.Count == 0 &&
            definitions["pact"].PlayTargets.SequenceEqual(new[] { AbilityTargetType.Enemy, AbilityTargetType.Ally }) &&
            definitions["channel"].PlayTargets.SequenceEqual(new[] { AbilityTargetType.Enemy }),
            "星幕应自动发动，双生契须先敌后友，导引术的施法者不占敌方目标槽。");
        foreach (string id in ExpectedDeck.Keys)
        {
            var card = definitions[id];
            Require(card.CardAffiliation.IsNeutral && card.CardRarity == CardRarity.Standard &&
                card.BaseCost.Spirituality == 0 && card.BaseCost.Gold == (id == "guard" || id == "adept" ? 2 : 1),
                $"{id} 归属、稀有度或打出费用错误。");
        }

        var self = new[] { AbilityTargetType.Self };
        var ally = new[] { AbilityTargetType.Ally };
        var enemy = new[] { AbilityTargetType.Enemy };
        var first = new[] { AbilityTargetType.FirstAlly };
        CheckEntry("guard", "unseal", AbilityTrigger.Unseal, self, (EffectType.Armor, 2, 0));
        CheckEntry("guard", "echoes", AbilityTrigger.Echoes, first, (EffectType.Armor, 2, 0));
        CheckEntry("scout", "echoes", AbilityTrigger.Echoes, first, (EffectType.Armor, 2, 0));
        CheckEntry("ward", "unseal", AbilityTrigger.Unseal, ally, (EffectType.Armor, 3, 0));
        CheckEntry("aegis", "unseal", AbilityTrigger.Unseal, first, (EffectType.Armor, 2, 0));
        CheckEntry("pact", "unseal", AbilityTrigger.Unseal, new[] { AbilityTargetType.Enemy, AbilityTargetType.Ally },
            (EffectType.Damage, 3, 0), (EffectType.Armor, 2, 1));
        CheckEntry("channel", "unseal", AbilityTrigger.Unseal, enemy, (EffectType.Damage, 3, 0));
        CheckEntry("adept", "unseal", AbilityTrigger.Unseal, self, (EffectType.Armor, 1, 0));
        CheckEntry("adept", "shot", AbilityTrigger.Activate, enemy, (EffectType.Damage, 3, 0), (EffectType.AddStatus, 0, 0));
        CheckEntry("adept", "heal", AbilityTrigger.Activate, ally, (EffectType.Heal, 5, 0));
        CheckEntry("adept", "cleanse", AbilityTrigger.Activate, ally, (EffectType.Cleanse, 0, 0));
        CheckEntry("adept", "mark", AbilityTrigger.Activate, enemy, (EffectType.AddStatus, 0, 0));
        CheckEntry("adept", "link", AbilityTrigger.Activate, new[] { AbilityTargetType.Enemy, AbilityTargetType.Ally },
            (EffectType.Damage, 3, 0), (EffectType.Heal, 5, 1));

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

        void CheckUnit(string id, int health, int attack, int armor, ActionType type, int entries)
        {
            var unit = definitions[id] as UnitDefinition;
            Require(unit != null && unit.ActionType == type && unit.Abilities.Count == entries &&
                unit.CreatureTypes.SequenceEqual(new[] { CreatureType.Human }) && unit.BaseMaxHealth == health &&
                unit.BaseAttack == attack && unit.BaseArmor == armor && unit.BaseMovementRange == 2 &&
                unit.BaseMovesPerTurn == 1 && unit.BaseAttacksPerTurn == 2 && unit.BaseAbilityRange == 3,
                $"{id} 基础属性、行动类型、能力数或生物标签错误。");
        }

        void CheckEntry(string id, string entry, AbilityTrigger trigger, AbilityTargetType[] targets,
            params (EffectType type, int amount, int slot)[] effects)
        {
            var ability = definitions[id].Abilities.SingleOrDefault(a => a.EntryId == entry);
            int templateId = trigger == AbilityTrigger.Unseal ? 1 : trigger == AbilityTrigger.Echoes ? 2 : 3;
            Require(ability != null && ability.Trigger == trigger && ability.AbilityId == templateId &&
                ability.Cost.Gold == 0 && ability.Cost.Spirituality == (trigger == AbilityTrigger.Activate ? 1 : 0) &&
                ability.Targets.SequenceEqual(targets) && ability.Effects.Count == effects.Length,
                $"{id}.{entry} 模板、费用、目标槽或效果数量错误。");

            for (int i = 0; i < effects.Length; i++)
            {
                var effect = ability.Effects[i];
                Require((effect.Type, effect.Amount, effect.TargetIndex) == effects[i],
                    $"{id}.{entry} 效果 [{i}] 类型、数值或目标槽错误。");
                if (effect.Type == EffectType.AddStatus)
                    Require(effect.StatusId == "mark" && effect.Duration == 2 && effect.Modifiers.Attack == -1,
                        $"{id}.{entry} 标记参数错误。");
            }
        }
    }

    private static void CheckPortraits(CombatSetup_SO setup)
    {
        // 同一张图集中的不同切片可分别用于角色。双方英雄只检查一次。
        var portraits = new HashSet<Sprite>();
        foreach (string id in ExpectedDeck.Keys.Append(CombatSetup_SO.HeroCardId))
        {
            var sprite = id == CombatSetup_SO.HeroCardId ? setup.heroArtwork :
                setup.cards.Single(card => card.CardId == id).Artwork;
            Require(sprite && sprite.texture && AssetDatabase.Contains(sprite), $"{id} 未绑定有效的 Sprite 资产。");
            Require(portraits.Add(sprite), $"{id} 与其他测试图重复引用同一张 Sprite。");
        }
    }

    private static void CheckTables(StringTable[] tables, CardData_SO[] cards)
    {
        var terms = Pair("GameTerms", "test.switchMap", "test.reloadUI", "test.hand", "test.deck", "test.newCard",
            "test.emptyHand", "test.noCards", "test.deploymentFull", "test.openingHint", "test.nextFatigue",
            "test.deployment", "test.dropUnit", "test.dropSpell", "test.dropNext", "test.dragAlly", "test.dragEnemy",
            "test.castArea", "test.pickCaster", "test.dropCaster", "test.spellRange", "test.dropCasterNow",
            "test.canMove", "test.canAttack", "test.zoom", "test.dragOnly", "test.skillHint",
            "test.hero", "test.victory", "test.draw", "test.restart",
            "test.review", "test.result", "test.finished", "test.heroFell", "test.bothFell",
            "test.sequence", "test.heroRule", "test.heroGoal", "test.heroSummary",
            "test.enter", "test.withdraw", "test.return", "test.firstEntry",
            "test.heroCost", "test.backRow", "test.rowFull", "test.returnBlocked",
            "test.pickEntry", "test.enterHint", "test.withdrawHint", "test.returnHint",
            "test.reserveHint", "test.reserveHero", "test.selectReserve",
            "test.skills", "test.noSkills", "test.self", "test.allyTarget", "test.enemyTarget",
            "test.ongoing", "test.statusSingle", "test.state",
            "test.chooseAbility", "test.rotateAbility", "test.journal", "test.journalEmpty",
            "test.journalAttack", "test.journalCast", "test.journalScroll", "test.dragHero",
            "test.dragReturn", "test.dropHero", "test.dropWithdraw", "test.dragWithdraw",
            "test.dragBoard", "test.clickSkill", "test.playOrEnter",
            "test.rightSkill", "test.orderUnit", "test.clickMove", "test.clickAttack",
            "test.planPath", "test.confirmPath", "test.undoPath", "test.openSkills",
            "map.classic", "map.twilight", "rarity.Standard", "ratity.Grade3", "ratity.Grade2", "rarity.Grade1", "rarity.Grade0");
        var names = Pair("AbilityName", "cardAbility.Unseal", "cardAbility.Echoes", "cardAbility.Activate");
        Pair("EffectName", "effect.Damage", "effect.Armor", "effect.Posion", "effect.bleed");

        foreach (FailureReason reason in Enum.GetValues(typeof(FailureReason)))
            if (reason != FailureReason.None)
                Require(terms.Contains($"fail.{reason}"), $"缺少 fail.{reason}。");
        foreach (string kind in Enum.GetNames(typeof(BattleEventType)))
            Require(terms.Contains($"log.{kind}"), $"缺少 log.{kind}。");

        foreach (var card in cards)
        {
            CheckKey(card.CardName, terms, $"test.{card.CardId}");
            CheckKey(card.Description, terms, $"test.{card.CardId}.desc");
            foreach (var entry in card.CardAbilities)
            {
                var template = entry.Template;
                CheckKey(template.AbilityName, names, $"cardAbility.{template.Trigger}");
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

            foreach (var item in shared.Entries)
            foreach (var table in pair)
                Require(!string.IsNullOrWhiteSpace(table.GetEntry(item.Id)?.LocalizedValue), $"{table.name} 缺少 {item.Key}。");
            return shared;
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
        Require(battle.TurnNumber == 1 && battle.CurrentPlayer == setup.firstPlayer, "开局回合或先手不符。");
        Require(BoardState.Rows == 7 && BoardState.Columns == 7 && BoardState.HomeRows == 2 &&
            Enumerable.Range(0, BoardState.Size).Count(cell => battle.Board.At(cell) != null) == setup.OpeningUnits.Length,
            "测试战区或实际初始单位数与配置不符。");
        Require(battle.HasDecks, "测试开局必须使用有限牌组。");
        for (int id = 0; id < 2; id++)
        {
            var player = battle.Player(id);
            var cards = (id == 0 ? setup.p1Deck : setup.p2Deck).CardIds(setup.cards).ToArray();
            int count = cards.Length;
            Require(count == ExpectedDeck.Values.Sum() && ExpectedDeck.All(pair => cards.Count(c => c == pair.Key) == pair.Value),
                $"P{id + 1} 测试牌组应保留原四种牌各五张，另有三种新魔法各两张。");
            int total = setup.openingHand + (id == setup.firstPlayer && setup.firstPlayerDraws ? setup.drawsPerTurn : 0);
            Require(player.Hand.All(copy => copy.OwnerId == id && definitions[copy.Card.CardId] == copy.Card) &&
                player.Hand.Count == Math.Min(Math.Min(total, count), setup.handLimit) &&
                player.DeckCount == Math.Max(0, count - total) && player.MaxGold == setup.gold &&
                player.Gold == setup.gold && player.MaxSpirituality == setup.spiritCap, $"P{id + 1} 首回合手牌或资源不符。");
        }

        foreach (var entry in setup.OpeningUnits)
        {
            var unit = battle.Board.At(BoardState.Index(entry.row, entry.column));
            Require(unit != null && entry.row == BoardState.DeploymentRow(entry.ownerId, unit.Definition.ActionType),
                $"开局单位 {entry.card.name} 应在己方对应的前排或后排。");
            Require(unit != null && unit.OwnerId == entry.ownerId && unit.Card.CardId == entry.card.CardId,
                $"初始布置 ({entry.row},{entry.column}) 的单位或归属不符。");
        }

        Require(!battle.IsFinished && !definitions.ContainsKey(CombatSetup_SO.HeroCardId),
            "开局不应已结束，英雄不能出现在可打出的测试卡表。");
        CheckHero(0, setup.p1Hero);
        CheckHero(1, setup.p2Hero);
        Require(!ReferenceEquals(battle.Hero(0).Definition, battle.Hero(1).Definition),
            "两方的英雄配置须各自构建。");
        var restart = setup.CreateBattle(definitions);
        Require(!ReferenceEquals(restart.Hero(0), battle.Hero(0)) && !ReferenceEquals(restart.Hero(1), battle.Hero(1)),
            "重开测试局应创建新的英雄实例。");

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
                hero.MovementRange == 2 && hero.MaxMovesPerTurn == 1 && hero.MaxAttacksPerTurn == 2,
                $"P{owner + 1} 英雄开局数值、移动或普攻次数不符。");
        }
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

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = ScenePaths,
            target = BuildTarget.StandaloneOSX,
            locationPathName = args[index + 1],
            extraScriptingDefines = new[] { "COMBAT_CHECKS" }
        });
        Require(report.summary.result == BuildResult.Succeeded, $"macOS 测试构建失败，错误数 {report.summary.totalErrors}。");
    }
}
