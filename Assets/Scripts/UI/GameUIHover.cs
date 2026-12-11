using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;

public class GameUIHover : MonoBehaviour, IPointerEnterHandler
{
    public Action entered;
    public UnityEvent onEnter = new UnityEvent();
    public void OnPointerEnter(PointerEventData eventData) { onEnter.Invoke(); entered?.Invoke(); }
}
