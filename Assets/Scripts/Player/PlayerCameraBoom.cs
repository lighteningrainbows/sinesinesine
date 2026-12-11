using UnityEngine;

[DefaultExecutionOrder(200)]
public class PlayerCameraBoom : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField] private Transform player;
    [SerializeField, Min(.1f)] private float distance = 3.2f;
    [SerializeField, Min(.01f)] private float probeRadius = .18f;
    private Renderer[] bodyRenderers;
    public float CurrentDistance { get; private set; }
    public Camera ViewCamera => viewCamera;

    private void Awake()
    {
        var model = player.Find("PlayerVisual");
        bodyRenderers = model != null ? model.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
    }

    private void LateUpdate()
    {
        float clearDistance = distance;
        foreach (RaycastHit hit in Physics.SphereCastAll(transform.position, probeRadius, -transform.forward,
                     distance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform == player || hit.collider.transform.IsChildOf(player)) continue;
            clearDistance = Mathf.Min(clearDistance, Mathf.Max(.15f, hit.distance - .08f));
        }
        CurrentDistance = clearDistance;
        viewCamera.transform.localPosition = Vector3.back * clearDistance;
        viewCamera.transform.localRotation = Quaternion.identity;
        foreach (Renderer renderer in bodyRenderers)
            if (renderer != null) renderer.forceRenderingOff = clearDistance < .65f;
    }

    private void OnDisable()
    {
        if (bodyRenderers == null) return;
        foreach (Renderer renderer in bodyRenderers)
            if (renderer != null) renderer.forceRenderingOff = false;
    }
}
