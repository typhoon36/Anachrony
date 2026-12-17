/*
 * 몬스터 추적 상태
 */

public sealed class MonsterChaseState : IMonsterState
{
    readonly MonsterContext _context;

    readonly MonsterMemory _memory;

    readonly MonsterMoveAction _moveAction;

    public MonsterChaseState(MonsterContext context, MonsterMemory memory, MonsterMoveAction moveAction)
    {
        _context = context;
        _memory = memory;
        _moveAction = moveAction;
    }

    public void Enter() { _context.Voice.OnSpotted(); }

    public void Tick()
    {
        if (!_memory.HasTarget) return;

        // 목표 위치로 이동
        // 공격 사거리의 80% 지점에서 멈춰 CharacterController와 겹치지 않게 한다 (겹치면 플레이어가 밀려남)
        _moveAction.MoveTo(_memory.CurrentTarget.position, 1f, _context.Monster.AttackRange * 0.8f);
    }

    public void Exit() { }
}