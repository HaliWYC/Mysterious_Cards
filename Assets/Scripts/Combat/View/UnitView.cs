using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 池编号独立于对局实例 ID。启用或隐藏对象不会创建或重置单位。
    [DisallowMultipleComponent]
    public sealed class UnitView : MonoBehaviour
    {
        private Renderer face;
        internal BoardCard Surface { get; private set; }

        public UnitState State { get; private set; }
        public int Id { get; private set; }
        public int Cell { get; private set; } = -1;

        internal void Initialize(int id, Renderer renderer, BoardCard surface)
        {
            Id = id;
            face = renderer;
            Surface = surface;
        }

        internal void Bind(UnitState state, int cell, Transform parent, Material material)
        {
            State = state;
            Cell = cell;
            string side = state.IsNeutralCreature ? "Neutral" : $"P{state.OwnerId + 1}";
            name = $"{side}  #{state.Id}  {state.Definition.CardId}  ({cell / BoardState.Columns}, {cell % BoardState.Columns})";
            transform.SetParent(parent, false);
            face.sharedMaterial = material;
            gameObject.SetActive(true);
        }

        internal void Unbind(Transform pool)
        {
            ClearState();
            gameObject.SetActive(false);
            face.sharedMaterial = null;
            name = $"Pooled Unit {Id}";
            transform.SetParent(pool, false);
        }

        internal void ClearState()
        {
            Surface?.Clear();
            State = null;
            Cell = -1;
        }

        private void OnDestroy()
        {
            ClearState();
        }
    }
}
