using UnityEngine;
using UnityEngine.AI;

/*
 * 몬스터 이동 액션
 */
public sealed class MonsterMoveAction
{
    readonly MonsterContext _context;

    public MonsterMoveAction(MonsterContext context)
    {
        _context = context;
    }

    /// <summary> 사망/파괴 후 호출돼도 에러가 나지 않도록 Agent 상태를 먼저 확인</summary>
    static bool Usable(NavMeshAgent agent) => agent != null && agent.enabled && agent.isOnNavMesh;

    /// <param name="stopDistance">목표 앞에서 멈출 거리. 추적 시 플레이어 몸통과 겹쳐 밀어내지 않게 사거리 안쪽으로 준다.</param>
    public void MoveTo(Vector3 position, float speedRatio = 1f, float stopDistance = 0f)
    {
        NavMeshAgent agent = _context.Agent;
        if (!Usable(agent)) return;

        agent.speed = _context.Monster.BaseSpeed * speedRatio;
        agent.stoppingDistance = stopDistance;
        agent.isStopped = false;
        agent.SetDestination(position);
    }

    public void Stop()
    {
        NavMeshAgent agent = _context.Agent;
        if (!Usable(agent)) return;
        agent.isStopped = true;
        agent.velocity = Vector3.zero; // 가속도로 미끄러져 플레이어와 겹치는 것 방지
    }
}