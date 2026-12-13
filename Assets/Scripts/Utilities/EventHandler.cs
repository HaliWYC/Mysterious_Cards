using System;
using Mysterious_Cards.Cards;
using UnityEngine;

public static class EventHandler 
{
   #region Ability

   public static event Action<CardData_SO> AfterCardUsedEvent;

   public static void CallAfterCardUsedEvent(CardData_SO card)
   {
      AfterCardUsedEvent?.Invoke(card);
   }
   public static event Action<CardData_SO> AfterCardDestroyedEvent;

   public static void CallAfterCardDestroyedEvent(CardData_SO card)
   {
      AfterCardDestroyedEvent?.Invoke(card);
   }
   #endregion
}
