using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static GameUIElements;

[DefaultExecutionOrder(500)]
public class GameUIWorldMarkers : MonoBehaviour
{
    [SerializeField] private GameUITheme theme;
    [SerializeField] private PlayerHealth player;
    [SerializeField] private RectTransform root;
    [SerializeField] private Image lockOn;
    [SerializeField] private Camera view;
    [SerializeField] private Marker[] enemySlots;
    [SerializeField] private Popup[] damageSlots;
    private float nextScan;
    private int popupSequence;
    private readonly Dictionary<EnemyHealth, Marker> markers = new Dictionary<EnemyHealth, Marker>();
    private readonly List<Popup> popups = new List<Popup>();
    public int DamagePopupCount => popups.Count;
    [System.Serializable] private class Marker
    {
        public RectTransform root;
        public Image fill, attribute;
        public TMP_Text hp, archetype;
        [System.NonSerialized] public bool occupied;
    }
    [System.Serializable] private class Popup
    {
        public RectTransform root;
        public Image accent;
        public TMP_Text label;
        public CanvasGroup group;
        [System.NonSerialized] public Vector3 position;
        [System.NonSerialized] public float born;
        [System.NonSerialized] public bool occupied;
    }
    public void Initialize()
    {
        markers.Clear(); popups.Clear();
        foreach (var slot in enemySlots) { slot.occupied = false; slot.root.gameObject.SetActive(false); }
        foreach (var slot in damageSlots) { slot.occupied = false; slot.root.gameObject.SetActive(false); }
        lockOn.gameObject.SetActive(false);
        nextScan = 0; popupSequence = 0;
        BattleSystem.DamageApplying -= ShowDamage;
        BattleSystem.DamageApplying += ShowDamage;
    }
#if UNITY_EDITOR
    public void BakeLayout(GameUITheme assets, PlayerHealth target, Canvas owner)
    {
        if (Application.isPlaying) throw new System.InvalidOperationException("Bake UI outside Play Mode.");
        theme = assets; player = target;
        root = Rect(transform, "WorldMarkers", 0, 0, 1920, 1080);
        root.SetAsFirstSibling();
        lockOn = Image(root, "LockOn", theme.Get("RockOn"), 0, 0, 90, 90);
        Centre(lockOn.rectTransform); lockOn.gameObject.SetActive(false);
        view = player.GetComponentInChildren<Camera>();
        var enemyRoot = Rect(root, "EnemyHPPool", 0, 0, 1920, 1080);
        enemySlots = new Marker[64];
        for (int i = 0; i < enemySlots.Length; i++)
        {
            var rect = Rect(enemyRoot, "EnemyHP_" + i.ToString("00"), 0, 0, 215, 50); Centre(rect);
            Image(rect, "Frame", theme.Get("EnemyHPBar1"), 0, 0, 215, 50);
            var fill = Fill(rect, "HPFill", theme.Get("EnemyHPBar2"), 16, 30, 185, 15);
            var hp = Text(rect, "HPNumber", "", theme, 15, 2, 110, 24, 19);
            var attribute = Image(rect, "Attribute", theme.Get("Beast"), -44, -1, 51, 51);
            var archetype = Text(rect, "Archetype", "標準", theme, 129, 3, 77, 23, 17);
            enemySlots[i] = new Marker { root = rect, fill = fill, hp = hp, attribute = attribute, archetype = archetype };
            rect.gameObject.SetActive(false);
        }
        var damageRoot = Rect(root, "DamagePopupPool", 0, 0, 1920, 1080);
        damageSlots = new Popup[48];
        for (int i = 0; i < damageSlots.Length; i++)
        {
            var rect = Rect(damageRoot, "DamagePopup_" + i.ToString("00"), 0, 0, 175, 52); Centre(rect);
            var group = rect.gameObject.AddComponent<CanvasGroup>();
            var accent = Image(rect, "Accent", theme.Get("DamageRed"), 0, 0, 175, 45);
            var label = Text(rect, "Damage", "", theme, 32, 4, 118, 44, 32);
            label.alignment = TextAlignmentOptions.Center;
            label.fontStyle = FontStyles.Bold;
            label.outlineColor = new Color32(245, 245, 245, 255); label.outlineWidth = .14f;
            damageSlots[i] = new Popup { root = rect, group = group, accent = accent, label = label };
            rect.gameObject.SetActive(false);
        }
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
    private void Centre(RectTransform rect)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
    }
    private void Place(RectTransform rect, Vector3 point)
    {
        Vector3 screen = view.WorldToScreenPoint(point);
        bool visible = screen.z > 0 && screen.x > -100 && screen.x < Screen.width + 100 && screen.y > -100 && screen.y < Screen.height + 100;
        rect.gameObject.SetActive(visible && !(GameUIController.Instance != null && GameUIController.Instance.MenuOpen));
        rect.position = new Vector3(screen.x, screen.y, 0);
    }
    private void LateUpdate()
    {
        if (view == null || theme == null) return;
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + .2f;
            foreach (var health in FindObjectsByType<EnemyHealth>())
            {
                if (health.CurrentHP <= 0 || markers.ContainsKey(health)) continue;
                foreach (var legacy in health.GetComponentsInChildren<EnemyHUD>(true))
                {
                    var legacyCanvas = legacy.GetComponentInParent<Canvas>();
                    if (legacyCanvas != null) legacyCanvas.enabled = false;
                }
                var marker = enemySlots.FirstOrDefault(slot => !slot.occupied);
                if (marker == null) continue;
                var data = health.EnemyData;
                string type = data != null && data.Type1 != null ? data.Type1.Abbreviation : "";
                string icon = type == "h" ? "Fly" : type == "s" ? "Water" : type == "k" ? "Shell" : type == "j" ? "Beast" : "Worm";
                marker.attribute.sprite = theme.Get(icon);
                marker.archetype.text = data == null ? "" : data.Archetype == EnemyArchetype.Power ? "近距離" : data.Archetype == EnemyArchetype.Gun ? "遠距離" : "標準";
                marker.occupied = true;
                markers.Add(health, marker);
            }
        }
        foreach (var entry in markers.ToArray())
        {
            var health = entry.Key;
            if (health == null || !health.gameObject.activeInHierarchy || health.CurrentHP <= 0)
            {
                entry.Value.root.gameObject.SetActive(false); entry.Value.occupied = false; markers.Remove(entry.Key); continue;
            }
            var marker = entry.Value;
            marker.fill.fillAmount = health.MaxHP > 0 ? (float)health.CurrentHP / health.MaxHP : 0;
            marker.hp.text = $"{health.CurrentHP}/{health.MaxHP}";
            Place(marker.root, health.transform.position + Vector3.up * 2.2f);
            if ((health.transform.position - player.transform.position).sqrMagnitude > 1600) marker.root.gameObject.SetActive(false);
        }
        var target = LockonManager.Instance != null ? LockonManager.Instance.CurrentTarget : null;
        lockOn.gameObject.SetActive(target != null && target.gameObject.activeInHierarchy);
        if (target != null)
        {
            var collider = target.GetComponentInParent<Collider>();
            Place(lockOn.rectTransform, collider != null ? collider.bounds.center : target.position);
        }
        for (int i = popups.Count - 1; i >= 0; i--)
        {
            Popup popup = popups[i];
            float age = Time.time - popup.born;
            if (age >= .9f) { popup.root.gameObject.SetActive(false); popup.occupied = false; popups.RemoveAt(i); continue; }
            Place(popup.root, popup.position + Vector3.up * age * .8f);
            popup.group.alpha = Mathf.Clamp01((.9f - age) * 4f);
        }
    }
    public static Color DamageColor(bool incoming, TypeRelation relation) => incoming ? new Color32(108, 0, 0, 255) :
        relation == TypeRelation.Advantage ? new Color32(219, 214, 0, 255) : relation == TypeRelation.Disadvantage ? Cyan : new Color32(166, 166, 166, 255);
    private void ShowDamage(GameObject attacker, GameObject target, int amount, TypeRelation relation)
    {
        if (amount <= 0) return;
        Popup popup = damageSlots.FirstOrDefault(slot => !slot.occupied);
        if (popup == null) return;
        bool incoming = target.GetComponent<EnemyHealth>() == null;
        string accent = incoming ? "DamageRed" : relation == TypeRelation.Advantage ? "DamageYellow" : relation == TypeRelation.Disadvantage ? "DamageBlue" : "";
        popup.accent.gameObject.SetActive(accent.Length > 0);
        if (accent.Length > 0) popup.accent.sprite = theme.Get(accent);
        popup.label.text = amount.ToString();
        popup.label.color = DamageColor(incoming, relation);
        popup.position = target.transform.position + Vector3.up * 1.7f + Vector3.right * ((popupSequence++ % 5 - 2) * .08f);
        popup.born = Time.time; popup.occupied = true; popup.group.alpha = 1f;
        popups.Add(popup);
        Place(popup.root, popup.position);
    }
    private void OnDestroy() => BattleSystem.DamageApplying -= ShowDamage;
}
