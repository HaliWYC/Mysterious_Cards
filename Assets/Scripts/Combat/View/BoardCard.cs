using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace Mysterious_Cards.Combat
{
    // 局部 XY 贴合牌片的 XZ 顶面。只显示数据，不参与 EventSystem 或物理命中。
    internal sealed class BoardCard
    {
        private const float Width = 160;
        private const float Height = 208;
        private const float ShieldBleed = 3;
        internal static readonly Rect ShieldUV = ShieldBounds(new Rect(0, 0, 1, 1));

        // 牌面四角仍对应 UV 0..1。额外的负 UV 和大于 1 的 UV 只画框外的光晕。
        internal static Rect ShieldBounds(Rect face)
        {
            float x = face.width * ShieldBleed / Width;
            float y = face.height * ShieldBleed / Height;
            return Rect.MinMaxRect(face.xMin - x, face.yMin - y, face.xMax + x, face.yMax + y);
        }

        private readonly RectTransform surface;
        private readonly RawImage portrait;
        private readonly RawImage fire;
        private readonly RawImage shield;
        internal CardFrame Frame { get; }
        private readonly RawImage attackIcon;
        private readonly Text attack;
        private readonly Text health;
        private readonly RawImage armorIcon;
        private readonly Text armor;
        private readonly Text charges;
        private readonly Text stealthTurns;
        private Sprite artwork;
        private Color baseColor;
        private Color feedbackColor;
        private float aspect;
        private int lastAttack = -1, lastHealth = -1, lastArmor = -1, lastCharges = -1, lastStealth = -1;

        public BoardCard(Transform parent, Camera camera, BoardOverlay overlay, Font font)
        {
            var face = new GameObject("Card Surface", typeof(RectTransform), typeof(Canvas));
            surface = (RectTransform)face.transform;
            surface.SetParent(parent, false);
            var canvas = face.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            surface.sizeDelta = new Vector2(Width, Height);
            surface.localPosition = Vector3.up * 0.5f;
            surface.localRotation = Quaternion.Euler(90, 0, 0);
            surface.localScale = new Vector3(1 / Width, 1 / Height, 1);

            portrait = Graphic<RawImage>("Portrait", Width / 2, Height / 2, Width, Height);
            var shade = Graphic<RawImage>("Gradient", Width / 2, 167, Width - 6, 76);
            shade.texture = overlay.CaptionFade;
            shade.color = new Color32(7, 13, 23, 245);
            if (overlay.CardFireMaterial)
            {
                fire = Graphic<RawImage>("Ground Fire", Width / 2, Height / 2, Width, Height);
                fire.material = overlay.CardFireMaterial;
                fire.enabled = false;
            }
            Frame = Graphic<CardFrame>("Team", Width / 2, Height / 2, Width, Height);
            // 护罩和阵营框同心，光晕略超出边框，数值保持在最上层。
            if (overlay.ShieldMaterial)
            {
                var outer = ShieldBounds(new Rect(0, 0, Width, Height));
                shield = Graphic<RawImage>("Shield", Width / 2, Height / 2, outer.width, outer.height);
                shield.uvRect = ShieldUV;
                shield.material = overlay.ShieldMaterial;
                shield.enabled = false;
            }
            attackIcon = Icon(CombatSymbol.Attack, 29, 179, 49);
            Icon(CombatSymbol.Health, 131, 179, 49);
            armorIcon = Icon(CombatSymbol.Armor, 131, 134, 39);
            attack = Number("Attack", 29, 179, 30, new Color32(255, 228, 161, 255));
            health = Number("Health", 131, 177, 29, Color.white);
            armor = Number("Armor", 131, 132, 25, new Color32(180, 232, 255, 255));
            charges = Number("Charges", 137, 20, 25, new Color32(235, 206, 255, 255));
            charges.rectTransform.sizeDelta = new Vector2(36, 32);
            charges.resizeTextMinSize = 8;
            charges.enabled = false;
            stealthTurns = Number("StealthTurns", 53, 132, 24, CardFrame.MistLight);
            stealthTurns.rectTransform.sizeDelta = new Vector2(28, 32);
            stealthTurns.resizeTextMinSize = 9;
            stealthTurns.enabled = false;

            RawImage Icon(CombatSymbol symbol, float x, float y, float size)
            {
                var icon = Graphic<RawImage>(symbol + " Icon", x, y, size, size);
                icon.texture = overlay.Symbols;
                icon.enabled = icon.texture;
                icon.uvRect = BoardOverlay.UV(symbol);
                return icon;
            }

            Text Number(string name, float x, float y, int size, Color color)
            {
                var label = Graphic<Text>(name, x, y, 54, 46);
                label.font = font;
                label.fontSize = size;
                label.fontStyle = FontStyle.Bold;
                label.color = color;
                label.alignment = TextAnchor.MiddleCenter;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 18;
                label.resizeTextMaxSize = size;
                var shadow = label.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color32(0, 0, 0, 215);
                shadow.effectDistance = new Vector2(1, -2);
                return label;
            }
        }

        private T Graphic<T>(string name, float x, float y, float width, float height) where T : Graphic
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(T));
            var rect = (RectTransform)item.transform;
            rect.SetParent(surface, false);
            rect.sizeDelta = new Vector2(width, height);
            // 略高于不透明牌底，避免相同深度的片元闪烁。
            rect.localPosition = new Vector3(x - Width / 2, Height / 2 - y, -0.06f);
            var graphic = item.GetComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }

        internal void SetBurning(bool burning)
        {
            if (fire)
                fire.enabled = burning;
        }

        public void Refresh(UnitState state, Sprite sprite, float ratio, bool friendly,
            (UnitActions remaining, UnitActions ready) actions, bool burning)
        {
            SetBurning(burning);
            // 材料只借用阵营框，既非休眠单位，也没有可消耗的行动。
            Frame.SetUnit(state, friendly, state.IsIngredient ? default : actions);
            Frame.SetTarget(false, false, false, false);
            charges.enabled = Frame.ShowCharges;
            SetNumber(charges, ref lastCharges, state.Charges);
            stealthTurns.enabled = state.StealthTurns > 0;
            if (stealthTurns.enabled)
                SetNumber(stealthTurns, ref lastStealth, state.StealthTurns);
            if (artwork != sprite || !Mathf.Approximately(aspect, ratio))
            {
                aspect = ratio;
                artwork = sprite;
                portrait.texture = sprite ? sprite.texture : null;
                portrait.uvRect = sprite ? BoardOverlay.Crop(sprite, ratio, state.IsIngredient) : new Rect(0, 0, 1, 1);
            }
            feedbackColor = baseColor = sprite ? Color.white : new Color32(33, 46, 59, 255);
            ApplyTint();
            if (shield)
                shield.enabled = state.HasShield;
            health.color = BoardView.HealthColor(state);
            attack.enabled = !state.IsIngredient;
            attackIcon.enabled = attack.enabled && attackIcon.texture;
            SetNumber(attack, ref lastAttack, state.Attack);
            SetNumber(health, ref lastHealth, state.CurrentHealth);
            // 视图会复用。护甲耗尽或重新获得时，图案和数字一起更新。
            armor.enabled = state.CurrentArmor > 0;
            armorIcon.enabled = armor.enabled && armorIcon.texture;
            SetNumber(armor, ref lastArmor, state.CurrentArmor);
        }

        private static void SetNumber(Text label, ref int previous, int value)
        {
            if (value == previous)
                return;

            previous = value;
            label.text = value.ToString();
        }

        // 行动、瞄准与跳字分别计算，反馈结束后仍恢复牌面应有的亮度。
        internal void Tint(Color color, float strength)
        {
            feedbackColor = Color.Lerp(baseColor, color, strength);
            ApplyTint();
        }

        internal void Preview(bool eligible, bool focused, bool dimmed, bool targeting, bool watchLinked)
        {
            bool changed = Frame.Dimmed != dimmed || Frame.Targeting != targeting;
            Frame.SetTarget(eligible, focused, dimmed, targeting, watchLinked);
            charges.enabled = Frame.ShowCharges;
            if (changed)
                ApplyTint();
        }

        private void ApplyTint()
        {
            var color = feedbackColor;
            if (Frame.Dimmed)
                color *= new Color(0.43f, 0.46f, 0.52f, 1);
            else if (Frame.Exhausted && !Frame.Targeting)
                color *= new Color(0.64f, 0.67f, 0.73f, 1);
            portrait.color = color;
        }

        public void Clear()
        {
            artwork = null;
            aspect = 0;
            if (shield)
                shield.enabled = false;
            if (fire)
                fire.enabled = false;
            if (portrait)
                portrait.texture = null;
            if (charges)
                charges.enabled = false;
            if (stealthTurns)
                stealthTurns.enabled = false;
        }
    }
}
