using System;
using System.Linq;
using Mysterious_Cards.Combat;
using UnityEngine;
using Goal = SoloTutorial.Goal;

internal sealed class SoloGame
{
    private const int Computer = 0;
    private readonly CombatManager manager;
    private readonly bool tutorial;
    private BattleRules battle;
    private SoloStrategy strategy;
    private SoloTutorial lesson;
    private GUIStyle text;
    private int turn, instructions;
    private float next, completedAt;
    private float Now => (float)manager.View.Overlay.PresentationTime;

    internal SoloGame(CombatManager manager, bool tutorial)
    {
        this.manager = manager;
        this.tutorial = tutorial;
        Begin();
    }

    private void Begin()
    {
        battle = manager.Battle;
        strategy = new SoloStrategy(battle, Computer);
        lesson = tutorial ? new SoloTutorial() : null;
        completedAt = 0;
        turn = 0;

        // 教学直接装备灵摆，占卜留给玩家自行尝试。普通人机保留玩家自己的开局选择。
        ChooseOpening();
    }

    private void ChooseOpening()
    {
        for (int i = 0; i < 2 && battle.OpeningPlayer >= 0; i++)
        {
            int id = battle.OpeningPlayer;
            if (id != Computer && !tutorial)
                break;
            var options = battle.Hero(id).Card.Abilities;
            var selected = options.FirstOrDefault(a => id == Computer ? a.IsDream : a.Effects[0].Type == EffectType.Scry);
            manager.ChooseOpening(id, (selected ?? options[0]).EntryId);
        }
    }

    internal void Tick()
    {
        if (battle != manager.Battle)
            Begin();
        if (battle.IsFinished)
            return;
        if (battle.OpeningPlayer >= 0)
        {
            ChooseOpening();
            return;
        }

        if (lesson != null && !lesson.Complete && !battle.HasPendingScry)
        {
            lesson.Observe(battle);
            if (lesson.Complete)
                completedAt = Now;
        }

        if (battle.CurrentPlayer != Computer)
            return;
        if (turn != battle.TurnNumber)
        {
            turn = battle.TurnNumber;
            instructions = 0;
            next = Now + 0.82f;
        }
        if (Now < next)
            return;
        var overlay = manager.View?.Overlay;
        // 动画由 OnGUI 推进。无图形回归和窗口最小化时仍须能完成电脑回合。
        if (Now < next + 3f && overlay != null && (overlay.ShowingOverflow || overlay.ShowingCountered ||
            overlay.OwnDraws > 0 || overlay.OtherDraws > 0))
            return;

        // 兼容将来调试配置给电脑指定卡牌占卜或灵摆。电脑只处理自己获准看到的候选。
        if (battle.HasPendingScry)
        {
            ResolveGuess();
            return;
        }

        // 防止未来零消耗、可重复的能力让电脑无限走棋。
        var action = battle.HasPendingGoldTarget ? strategy.Next() : instructions >= 48 ? null :
            lesson is { Complete: false } ? lesson.Spar(battle) : strategy.Next();
        if (action == null)
        {
            manager.NextTurn();
            return;
        }
        instructions++;
        manager.SubmitLocal(action);
        if (battle.HasPendingScry)
            ResolveGuess();
        next = Now + (action.Kind == ActionKind.Move ? 0.53f : 0.93f);
    }

    private void ResolveGuess()
    {
        var choice = battle.ScryFor(Computer);
        if (choice == null)
            return;
        if (choice.IsDiscovery)
        {
            manager.GuessScry(SoloStrategy.DiscoverIndex(choice));
            return;
        }
        if (!choice.Correct.HasValue)
        {
            int pick = turn % choice.Cards.Count;
            manager.GuessScry(pick == choice.RejectedIndex ? (pick + 1) % choice.Cards.Count : pick);
            if (!choice.Correct.HasValue)
                return;
        }
        bool correct = choice.Correct == true;
        var order = correct && !choice.ReadsHand
            ? Enumerable.Range(0, choice.Cards.Count).OrderBy(i => choice.Cards[i].BaseCost.Gold).ToArray()
            : Array.Empty<int>();
        manager.FinishScry(correct && choice.ReadsHand, order);
    }

    internal void Draw(Font font, Rect screen)
    {
        if (Event.current.type != EventType.Repaint || battle.IsFinished || battle.HasPendingScry ||
            battle.OpeningPlayer >= 0 || screen.width <= 0 || screen.height <= 0)
            return;
        bool thinking = battle.CurrentPlayer == Computer;
        bool guided = lesson != null && (!lesson.Complete || Now < completedAt + 9f);
        if (!guided && !thinking)
            return;

        var scene = TransitionManager.Instance;
        var ui = scene ? scene.UI : null;
        bool en = scene && scene.English;
        var (title, body) = guided && !thinking ? Prompt(en) :
            (en ? "Opponent's turn" : "电脑回合", guided ? (en ? "Watch the red unit move." : "观察红框单位，等它靠近。") : "");
        const float width = 272;
        float scale = Mathf.Min(screen.width / 1440f, screen.height / 900f);
        float height = guided ? 144 : 45;
        var area = new Rect(720 + screen.width / (2 * scale) - width - 23, 450 + 104, width, height);
        if (ui && (ui.Advancement != null || ui.Carousel != null || area.Overlaps(ui.TooltipBounds)))
            return;
        var matrix = GUI.matrix;
        var previous = GUI.color;
        try
        {
            // 置于结束回合与牌库之间，使用与战斗界面相同的等比缩放。
            GUI.matrix = Matrix4x4.TRS(new Vector3(screen.xMax - (width + 23) * scale, screen.center.y + 104 * scale),
                Quaternion.identity, Vector3.one * scale);
            var ink = new Color32(11, 23, 36, 242);
            var gold = new Color32(228, 184, 112, 255);
            var jade = new Color32(101, 227, 206, 255);
            var paper = new Color32(248, 240, 224, 255);
            Fill(new Rect(0, 0, width, height), ink);
            Fill(new Rect(0, 0, 3, height), guided && lesson.Complete ? jade : gold);
            text ??= new GUIStyle { wordWrap = true };
            text.font = font;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 19;
            text.normal.textColor = guided && lesson.Complete ? jade : gold;
            GUI.Label(new Rect(18, 10, width - 32, 28), title, text);
            if (!guided)
                return;
            text.fontSize = 16;
            text.fontStyle = FontStyle.Normal;
            text.normal.textColor = paper;
            GUI.Label(new Rect(18, 43, width - 32, 86), body, text);
            for (int i = 0; i < 5; i++)
                Fill(new Rect(18 + i * 48, 130, 44, 3), i < (int)lesson.Current ? jade :
                    i == (int)lesson.Current ? gold : new Color32(60, 73, 87, 255));
        }
        finally
        {
            GUI.color = previous;
            GUI.matrix = matrix;
        }
    }

    private static void Fill(Rect rect, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private (string, string) Prompt(bool en)
    {
        if (en)
            return lesson.Current switch
            {
                Goal.Deploy when lesson.Deployable => ("01   Deploy a unit", "Hover over your hand. Drag the 1-gold Scout to a lit tile on your front row."),
                Goal.Deploy => ("01   Enter the field", "Drag your hero portrait to the back row, or end your turn to draw another card."),
                Goal.Pass => ("02   End your turn", "New units need a turn to wake up. Press End Turn on the right."),
                Goal.Move => ("03   Move forward", "Click a teal unit, then a lit tile towards the enemy. Right-click to cancel."),
                Goal.Approach => ("04   Wait for contact", "End your turn. Your opponent will approach without attacking."),
                Goal.Strike => ("05   Attack", "Click a teal unit, then a red target in reach. You can also drag to attack."),
                _ => ("Lesson complete", "Defeat the enemy hero or return home. Right-click your hero to use an ability.")
            };

        return lesson.Current switch
        {
            Goal.Deploy when lesson.Deployable => ("01   部署单位", "悬停查看手牌。把 1 金镑的斥候拖到己方前排任一亮格，松手部署。"),
            Goal.Deploy => ("01   进入战场", "试着把左下角英雄头像拖到己方最后一排，或结束回合，等待抽牌。"),
            Goal.Pass => ("02   结束回合", "新上场的单位要等下一回合才能行动。点击右侧「结束回合」。"),
            Goal.Move => ("03   向前移动", "左键选中青框单位，点击朝敌人方向的亮格。右键可以取消选中。"),
            Goal.Approach => ("04   等待接敌", "这一步已完成。点击「结束回合」，陪练会靠近你，等你先出手。"),
            Goal.Strike => ("05   发起普攻", "选中青框单位，再点击能攻击的红框敌人。也可以直接拖向敌人。"),
            _ => ("教学完成", "接下来试着击败敌方英雄，或点击「返回大厅」。右键己方英雄可占卜。")
        };
    }
}
