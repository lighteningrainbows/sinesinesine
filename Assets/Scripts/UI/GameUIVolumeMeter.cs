using UnityEngine;
using UnityEngine.UI;

public class GameUIVolumeMeter : MonoBehaviour
{
    [SerializeField] private Sprite filledSprite;
    [SerializeField] private Sprite emptySprite;
    [SerializeField] private Image[] cells;
    [SerializeField, Range(0f, 1f)] private float value = 1f;
    public int SegmentCount => cells.Length;
    public int FilledSegments => Mathf.Clamp(Mathf.RoundToInt(value * SegmentCount), 0, SegmentCount);
    public float Value => value;
    public void SetValue(float normalized)
    {
        value = Mathf.Clamp01(normalized);
        RefreshImages();
    }
    private void RefreshImages()
    {
        if (cells == null) return;
        int filled = FilledSegments;
        for (int i = 0; i < cells.Length; i++)
            if (cells[i] != null) cells[i].sprite = i < filled ? filledSprite : emptySprite;
    }
#if UNITY_EDITOR
    public void Configure(Sprite filled, Sprite empty, Image[] images)
    {
        filledSprite = filled; emptySprite = empty; cells = images;
        RefreshImages();
        UnityEditor.EditorUtility.SetDirty(this);
    }
    private void OnValidate() => RefreshImages();
#endif
}
