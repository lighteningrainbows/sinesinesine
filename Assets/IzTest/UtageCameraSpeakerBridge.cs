// 宴の話者変更をイベントカメラへ通知する（吹き出し処理とは独立）。
using UnityEngine;
using Utage;

namespace RpgEventSystem
{
    public class UtageCameraSpeakerBridge : MonoBehaviour
    {
        [SerializeField] private CinematicCameraController eventCamera;

        public void OnPostChangeText(AdvMessageWindow window)
        {
            if (eventCamera == null || window == null) return;
            eventCamera.OnSpeakerChanged(window.CharacterLabel);
        }
    }
}
