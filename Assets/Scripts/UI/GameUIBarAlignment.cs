using System;
using UnityEngine;
using UnityEngine.UI;

// Geometry is authored once. Changing HP/EXP only changes Image.fillAmount.
/// <summary>HP・経験値の塗り画像を枠内へ配置する。値の増減はfillAmount、位置は枠ごとの設定で管理する。</summary>
[DisallowMultipleComponent]
public class GameUIBarAlignment : MonoBehaviour
{
    // 枠画像によって元PNGの余白が違うため、通常・選択・出撃中などを別々に設定する。
    [Serializable] public struct Layout
    {
        public Sprite frameSprite;
        [Tooltip("Fill rectangle within the frame, normalized with a top-left origin.")]
        // 枠の左上を原点とする0～1の範囲。x/yは位置、width/heightは枠に対する大きさの割合。
        public Rect bounds;
    }
    [SerializeField] private Image frame;
    [SerializeField] private Image fill;
    [SerializeField] private Layout[] layouts;
    private Sprite appliedSprite;
    public Image Frame => frame;
    public Image Fill => fill;
    public Layout[] Layouts => layouts;
    private void OnEnable() => Refresh();
    // HPや経験値の変化では配置し直さず、枠画像が切り替わったときだけ更新する。
    private void LateUpdate() { if (frame != null && frame.sprite != appliedSprite) Refresh(); }
    /// <summary>現在の枠画像に対応する位置を適用する。HP・経験値の割合そのものは変更しない。</summary>
    public void Refresh()
    {
        if (frame == null || fill == null || layouts == null) return;
        foreach (var layout in layouts)
        {
            if (layout.frameSprite != frame.sprite) continue;
            Rect b = layout.bounds;
            var rect = fill.rectTransform;
            // 設定は左上原点、Unityのアンカーは左下原点なのでYを反転する。
            // 枠の子として両端のアンカーを指定し、枠の移動や拡縮にも追従させる。
            rect.anchorMin = new Vector2(b.xMin, 1f - b.yMax);
            rect.anchorMax = new Vector2(b.xMax, 1f - b.yMin);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            appliedSprite = frame.sprite;
            return;
        }
    }
#if UNITY_EDITOR
    /// <summary>Editorで参照と配置を保存する。部品はシーンに保存され、実行中に作り直さない。</summary>
    public void Configure(Image background, Image foreground, Layout[] variants)
    {
        frame = background; fill = foreground; layouts = variants;
        fill.rectTransform.SetParent(frame.transform, false);
        fill.rectTransform.localRotation = Quaternion.identity;
        fill.rectTransform.localScale = Vector3.one;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = 0;
        // 枠に合わせた幅・高さを優先する。塗り画像がボタンのクリックを遮らないようにもする。
        fill.preserveAspect = false;
        fill.raycastTarget = false;
        Refresh();
        UnityEditor.EditorUtility.SetDirty(this);
    }
    private void OnValidate() => Refresh();
#endif
}
