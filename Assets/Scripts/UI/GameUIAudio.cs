using System.Collections.Generic;
using UnityEngine;

public class GameUIAudio : MonoBehaviour
{
    private readonly Dictionary<AudioSource, float> originals = new Dictionary<AudioSource, float>();
    private float nextScan;
    public static float Music { get; private set; } = 1f;
    public static float Effects { get; private set; } = 1f;
    private void Awake()
    {
        Music = Mathf.Clamp01(PlayerPrefs.GetFloat("GameUI.Music", 1f));
        Effects = Mathf.Clamp01(PlayerPrefs.GetFloat("GameUI.Effects", 1f));
        Apply();
    }
    private void Update()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + .5f;
        Apply();
    }
    public void SetVolume(bool music, float value)
    {
        if (music) Music = Mathf.Clamp01(value); else Effects = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(music ? "GameUI.Music" : "GameUI.Effects", Mathf.Clamp01(value));
        PlayerPrefs.Save();
        Apply();
    }
    public void Apply()
    {
        foreach (var source in FindObjectsByType<AudioSource>())
        {
            if (!originals.ContainsKey(source)) originals.Add(source, source.volume);
            string n = source.name.ToLowerInvariant();
            bool music = source.loop || n.Contains("bgm") || n.Contains("music");
            source.volume = originals[source] * (music ? Music : Effects);
        }
    }
    private void OnDestroy()
    {
        foreach (var item in originals) if (item.Key != null) item.Key.volume = item.Value;
    }
}
