// NavMeshAgentで指定されたWayPointを順番に通り、各地点の速度・待ち時間・向きを制御する。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
namespace RpgEventSystem
{
public class NavMeshWaypointRoute : MonoBehaviour
{
    [Serializable] public class RoutePoint {
        public Transform point;
        [Min(0)] public float speed = 3f;
        [Min(0)] public float waitSeconds;
        public bool usePointRotation;
    }
    public NavMeshAgent agent;
    public List<RoutePoint> routePoints = new();
    [Min(1)] public float timeoutPerPoint = 30f;
    [Min(0.1f)] public float sampleRadius = 1f;
    public bool IsMoving {get;private set;}
    public bool Succeeded {get;private set;}
    // Inspectorのメニューからルート単体を確認する。
    [ContextMenu("Test Route")]
    private void TestRoute() { if (Application.isPlaying) Begin(); }
    // ルート移動を開始する。
    public void Begin() { if (!IsMoving) StartCoroutine(PlayRoute()); }
    // すべての地点に到着するまで順番に移動する。
    public IEnumerator PlayRoute() {
        if(IsMoving) yield break;
        Succeeded=false;
        if(agent==null || !agent.enabled || !agent.isOnNavMesh || routePoints.Count==0) { Debug.LogError("Route / NavMeshAgent unavailable: "+name); yield break; }
        IsMoving=true;
        float oldSpeed=agent.speed;
        bool oldBrake=agent.autoBraking;
        agent.autoBraking=true;
        bool ok=true;
        foreach(var p in routePoints) {
            if(p==null || p.point==null || !NavMesh.SamplePosition(p.point.position,out var hit,sampleRadius,agent.areaMask)) {ok=false;break;}
            agent.speed=p.speed>0?p.speed:oldSpeed;
            agent.isStopped=false;
            if(!agent.SetDestination(hit.position)) {ok=false;break;}
            float elapsed=0;
            yield return null;
            while(true) {
                elapsed+=Time.deltaTime;
                if(!agent.enabled || !agent.isOnNavMesh || elapsed>timeoutPerPoint) {ok=false;break;}
                if(!agent.pathPending) {
                    if(agent.pathStatus!=NavMeshPathStatus.PathComplete) {ok=false;break;}
                    if(!float.IsInfinity(agent.remainingDistance) && agent.remainingDistance<=agent.stoppingDistance+0.08f && (!agent.hasPath || agent.velocity.sqrMagnitude<0.05f)) break;
                }
                yield return null;
            }
            if(!ok) break;
            agent.ResetPath();
            if(p.usePointRotation) agent.transform.rotation=Quaternion.Euler(0,p.point.eulerAngles.y,0);
            if(p.waitSeconds>0) yield return new WaitForSeconds(p.waitSeconds);
        }
        if(agent.enabled && agent.isOnNavMesh) {agent.ResetPath();agent.isStopped=true;}
        agent.speed=oldSpeed;agent.autoBraking=oldBrake;IsMoving=false;Succeeded=ok;
        if(!ok) Debug.LogError("Route failed or timed out: "+name,this);
    }
    private void OnDrawGizmosSelected(){ Gizmos.color=Color.cyan; Transform prev=null;foreach(var p in routePoints){if(p==null||p.point==null)continue;Gizmos.DrawSphere(p.point.position+Vector3.up*.15f,.18f);if(prev!=null)Gizmos.DrawLine(prev.position,p.point.position);prev=p.point;}}
}
}
