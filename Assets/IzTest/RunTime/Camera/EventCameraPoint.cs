// イベントカメラの到着位置・角度・移動時間・速度・画角を設定する。
using UnityEngine;

namespace RpgEventSystem
{
    [DisallowMultipleComponent]
    public class EventCameraPoint : MonoBehaviour
    {
        public enum TravelMode { Duration, Speed }

        [Header("移動方式")]
        public TravelMode mode = TravelMode.Duration;
        [Min(0f)] public float seconds = 2f;
        [Min(0.01f)] public float moveSpeed = 3f;
        [Min(0.01f)] public float rotationSpeed = 90f;
        [Tooltip("Duration時に加速・減速を滑らかにする")]
        public bool smoothDuration = true;

        [Header("画角")]
        public bool changeFov = true;
        [Range(1f, 179f)] public float fieldOfView = 45f;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, 0.2f);
            Gizmos.DrawRay(transform.position, transform.forward * 2f);
        }
    }
}
