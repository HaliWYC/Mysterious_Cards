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
        private readonly RectTransform surface;
        private readonly RawImage portrait;
        private readonly Image trim;
        private readonly Text attack;
        private readonly Text health;
        private readonly Text armor;
        private Sprite artwork;
        private float aspect;
        private int lastAttack = -1, lastHealth = -1, lastArmor = -1;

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

            trim = Graphic<Image>("Team", Width / 2, Height / 2, Width, Height);
            portrait = Graphic<RawImage>("Portrait", Width / 2, Height / 2, Width - 6, Height - 6);
            var shade = Graphic<RawImage>("Gradient", Width / 2, 151, Width - 6, 108);
            shade.texture = overlay.CaptionFade;
            shade.color = new Color32(7, 13, 23, 245);
            Graphic<Image>("Shield", 131, 146, 49, 32).color = new Color32(8, 19, 33, 208);
            attack = Number("Attack", 29, 183, 40, new Color32(255, 216, 134, 255));
            health = Number("Health", 131, 183, 40, Color.white);
            armor = Number("Armor", 131, 146, 32, new Color32(142, 218, 255, 255));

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

        public void Refresh(UnitState state, Sprite sprite, float ratio)
        {
            trim.color = state.OwnerId == 0 ? new Color32(226, 129, 105, 255) : new Color32(81, 206, 184, 255);
            if (artwork != sprite || !Mathf.Approximately(aspect, ratio))
            {
                aspect = ratio;
                artwork = sprite;
                portrait.texture = sprite ? sprite.texture : null;
                portrait.uvRect = sprite ? BoardOverlay.Crop(sprite, ratio) : new Rect(0, 0, 1, 1);
            }
            portrait.color = sprite ? Color.white : new Color32(33, 46, 59, 255);
            health.color = BoardView.HealthColor(state);
            SetNumber(attack, ref lastAttack, state.Attack);
            SetNumber(health, ref lastHealth, state.CurrentHealth);
            SetNumber(armor, ref lastArmor, state.CurrentArmor);
        }

        private static void SetNumber(Text label, ref int previous, int value)
        {
            if (value == previous)
                return;

            previous = value;
            label.text = value.ToString();
        }

        public void Clear()
        {
            artwork = null;
            aspect = 0;
            if (portrait)
                portrait.texture = null;
        }
    }
}
