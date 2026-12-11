using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[CreateAssetMenu(menuName = "Game/UI/Theme")]
public class GameUITheme : ScriptableObject
{
    public TMP_FontAsset font;
    public Sprite[] sprites;
    public Sprite Get(string name) => sprites.FirstOrDefault(s => s != null && s.name == (name == "MapPlayer" ? "Player" : name));
    public Sprite Portrait(GameObject character)
    {
        if (character.GetComponent<PlayerHealth>() != null) return Get("Portrait_Player");
        string n = character.name.ToLowerInvariant();
        // Bird/crab currently have primitive stand-ins, so use their supplied attribute icons until face art arrives.
        return Get(n.Contains("tiger") ? "Portrait_Tiger" : n.Contains("crab") ? "Shell" : "Fly");
    }
}

public static class GameUIElements
{
    public static readonly Color Cyan = new Color32(0, 176, 240, 255);
    public static readonly Color Dark = new Color32(12, 24, 39, 255);
    #if UNITY_EDITOR
    public static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
        return r;
    }
    public static Image Image(Transform parent, string name, Sprite sprite, float x, float y, float w, float h, Color? color = null)
    {
        var image = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color ?? Color.white;
        image.raycastTarget = false;
        return image;
    }
    public static TMP_Text Text(Transform parent, string name, string value, GameUITheme theme, float x, float y, float w, float h, float size = 24)
    {
        var t = Rect(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = theme.font;
        t.text = value;
        t.fontSize = size;
        t.color = Color.white;
        t.raycastTarget = false;
        t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }
    public static Button Button(Transform parent, string name, Sprite sprite, float x, float y, float w, float h, Action clicked)
    {
        Image image = Image(parent, name, sprite, x, y, w, h);
        image.raycastTarget = true;
        var b = image.gameObject.AddComponent<Button>();
        b.targetGraphic = image;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener(() => clicked?.Invoke());
        return b;
    }
    public static Image Fill(Transform parent, string name, Sprite sprite, float x, float y, float w, float h)
    {
        var image = Image(parent, name, sprite, x, y, w, h);
        image.type = UnityEngine.UI.Image.Type.Filled;
        image.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
        image.fillOrigin = 0;
        return image;
    }
    #endif
}
