using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/*
 * File :   UseItemData.cs
 * Desc :   소모품(힐템/음식/음료) 아이템 데이터
 */

[Serializable]
public class UseItemData : ItemData
{
    public Define.UseType useType = Define.UseType.Unknown;
    public int useValue = 0;
    public int maxUseValue = 0;
    public int currentValue = 0;

    // 교차 효과
    public Define.UseType subEffectType = Define.UseType.Unknown;
    public int subEffectValue = 0;

    // 스팀/각성제(Stim) 전용 - useValue는 "버프 동안 추가되는 초당 스태미나 회복 속도"로 재사용하고,
    // 지속시간 2개만 별도 필드로 둔다 (버프 지속시간, 그 이후 이어지는 부작용 지속시간).
    public float stimBuffDuration = 0f;
    public float stimSideEffectDuration = 0f;

    // 스팀 부작용을 1초 겪을 때 쌓이는 면역(Immunity) 경험치. 
    const float IMMUNITY_EXP_PER_SIDE_EFFECT_SEC = 0.5f;

    // 지혈대(Tourniquet) 전용 - 압박 유지 시간(이 시간 동안 해당 사지 이동 페널티).
    public float tourniquetDuration = 0f;

    // 메디킷이 출혈을 치료할 때 용량(HP 풀)에서 깎이는 비용. 타르코프 IFAK 기준(가벼운 출혈 30, 심한 출혈 210).
    public const int LightBleedCost = 30;
    public const int HeavyBleedCost = 210;

    // 사용 채널링(시전) 시간(초).
    // 음식/음료(Food/Drink)는 0이라 MedicalService가 즉시 적용한다.
    public float ChannelDuration => useType switch
    {
        Define.UseType.Bandage => 3f,
        Define.UseType.Splint => 3.5f,
        Define.UseType.MediKit => 3f,
        Define.UseType.PainKiller => 1.5f,
        Define.UseType.SurgeryKit => 15f,
        Define.UseType.Tourniquet => 3f,   // 타르코프 CAT 지혈대 사용 시간 3초
        _ => 0f,
    };
    public enum UseResult
    {
        Failed,         // 사용 조건 미충족 (부위 미지정, 이미 빈 아이템 등)
        UsedRemaining,  // 사용됨, 아직 용량이 남음
        UsedDepleted,   // 사용됨, 이번 사용으로 용량이 바닥남 (인벤토리에서 제거)
    }

    // 아이템 사용
    public UseResult UseItem(Define.BodyPart? targetPart)
    {
        if (currentValue <= 0)
            return UseResult.Failed;

        switch (useType)
        {
            // 붕대 - 상태만 제거, 용량은 "횟수" 취급이라 1씩 소모
            case Define.UseType.Bandage:
                if (targetPart == null) return UseResult.Failed;
                Managers.Game.GetPart(targetPart.Value).RemoveState(Define.BodyState.LightBleed);
                return Consume(1);

            case Define.UseType.Tourniquet:
                if (targetPart == null) return UseResult.Failed;
                Managers.Game.Health.ApplyTourniquet(targetPart.Value, tourniquetDuration);
                return Consume(1);

            // 부목
            case Define.UseType.Splint:
                if (targetPart == null) return UseResult.Failed;
                Managers.Game.GetPart(targetPart.Value).RemoveState(Define.BodyState.Fracture);
                return Consume(1);

            // 메디킷 (타르코프 방식) - 사용하면 대상 부위의 출혈부터 자동 치료한다(심한 출혈 -> 가벼운 출혈).
            // 출혈 치료 비용만큼 용량(HP 풀)이 깎이고, 용량이 모자라면 그 출혈은 치료하지 못한다.
            // 남은 용량으로 1회 최대 useValue까지, 부위가 잃은 체력만큼만 회복한다 (이미 가득 찬 부위에 용량을 낭비하지 않음).
            // 실제 회복량은 Vitality 스킬 효율(HealEfficiencyMultiplier)만큼 더 붙는다.
            case Define.UseType.MediKit:
                {
                    if (targetPart == null) return UseResult.Failed;
                    BodyPartHealth bp = Managers.Game.GetPart(targetPart.Value);
                    int spent = 0;

                    if (bp.HasState(Define.BodyState.HeavyBleed) && currentValue - spent >= HeavyBleedCost)
                    {
                        bp.RemoveState(Define.BodyState.HeavyBleed);
                        spent += HeavyBleedCost;
                    }

                    if (bp.HasState(Define.BodyState.LightBleed) && currentValue - spent >= LightBleedCost)
                    {
                        bp.RemoveState(Define.BodyState.LightBleed);
                        spent += LightBleedCost;
                    }

                    int missingHp = Mathf.Max(0, bp.maxHp - bp.currentHp);
                    int poolAmount = Mathf.Min(Mathf.Min(useValue, currentValue - spent), missingHp);
                    if (poolAmount > 0)
                    {
                        int healAmount = Mathf.RoundToInt(poolAmount * Managers.Game.HealEfficiencyMultiplier);
                        bp.Heal(healAmount);
                        Managers.Game.AddVitalitySkillExp(poolAmount);
                        spent += poolAmount;
                    }

                    if (spent <= 0) return UseResult.Failed;
                    return Consume(spent);
                }

            // 수술킷 - 파괴된 부위 복구. 최대 체력 30% 영구 삭감 후 1 HP로 부활.
            case Define.UseType.SurgeryKit:
                {
                    if (targetPart == null) return UseResult.Failed;
                    BodyPartHealth bp = Managers.Game.GetPart(targetPart.Value);
                    if (!bp.SurgeryRevive(0.3f)) return UseResult.Failed;
                    return Consume(1);
                }

            // 진통제 - 지속시간(ChannelDuration의 3배 정도로 실제 효과는 더 오래감) 동안
            // 골절로 인한 이동속도 페널티를 무시한다. 출혈 자체는 멈추지 않음(지혈제/붕대의 역할).
            case Define.UseType.PainKiller:
                // 면역 스킬이 높을수록 진통제가 더 오래간다.
                Managers.Game.Health.ApplyPainKiller(
                    (useValue > 0 ? useValue : 60f) * Managers.Game.Stats.PainKillerDurationMultiplier);
                return Consume(1);

            // 스팀 - 버프(stimBuffDuration) 뒤에 부작용(stimSideEffectDuration)이 이어진다.
            // 면역 스킬이 높을수록 부작용이 짧아지고, 부작용을 겪을 만큼 면역 경험치가 쌓인다.
            case Define.UseType.Stim:
                {
                    float buffSec = stimBuffDuration > 0f ? stimBuffDuration : 60f;
                    float rawSideEffectSec = Mathf.Max(0f, stimSideEffectDuration);
                    float sideEffectSec = rawSideEffectSec * Managers.Game.Stats.NegativeEffectDurationMultiplier;

                    // useValue = 버프 동안 추가되는 초당 스태미나 회복 속도
                    Managers.Game.Health.ApplyStim(buffSec, sideEffectSec, useValue);
                    Managers.Game.Stats.AddImmunitySkillExp(rawSideEffectSec * IMMUNITY_EXP_PER_SIDE_EFFECT_SEC);
                    return Consume(1);
                }

            // 음식 - useValue만큼 허기 회복, 그만큼 용량 차감. 회복량만큼 신진대사 경험치 누적.
            // subEffectType이 Drink로 지정돼 있으면(예: 통조림) 갈증도 같이 회복
            case Define.UseType.Food:
                {
                    int amount = Mathf.Min(useValue, currentValue);
                    // 신진대사 스킬이 높을수록 회복 효과가 커진다 (경험치는 소모한 기본 회복량 기준).
                    Managers.Game.Hunger += Mathf.RoundToInt(amount * Managers.Game.Stats.FoodDrinkEffectMultiplier);
                    ApplySubEffect(amount);
                    Managers.Game.AddMetabolismSkillExp(amount);
                    return Consume(amount);
                }

            // 음료 - useValue만큼 갈증 회복, 그만큼 용량 차감. 회복량만큼 신진대사 경험치 누적.
            // subEffectType이 Food로 지정돼 있으면(예: 우유) 허기도 같이 회복
            case Define.UseType.Drink:
                {
                    int amount = Mathf.Min(useValue, currentValue);
                    // 신진대사 스킬이 높을수록 회복 효과가 커진다 (경험치는 소모한 기본 회복량 기준).
                    Managers.Game.Thirst += Mathf.RoundToInt(amount * Managers.Game.Stats.FoodDrinkEffectMultiplier);
                    ApplySubEffect(amount);
                    Managers.Game.AddMetabolismSkillExp(amount);
                    return Consume(amount);
                }
        }

        return UseResult.Failed;
    }

    // 이 부위에 이 아이템을 쓸 수 있는지 (부위 자동 선정과 HealthPanel 드롭 지정이 같은 기준을 쓴다).
    // 부위가 필요 없는 타입(음식/음료/진통제/스팀)은 부위와 무관하므로 호출하지 않는다.
    public bool CanUseOn(Define.BodyPart part)
    {
        BodyPartHealth bp = Managers.Game.GetPart(part);

        if (useType == Define.UseType.SurgeryKit)
            return bp.IsDestroyed;

        if (bp.IsDestroyed) return false;

        switch (useType)
        {
            case Define.UseType.Bandage: return bp.HasState(Define.BodyState.LightBleed);
            case Define.UseType.Tourniquet: return bp.HasState(Define.BodyState.HeavyBleed);
            case Define.UseType.Splint: return bp.HasState(Define.BodyState.Fracture);
            case Define.UseType.MediKit:
                return bp.currentHp < bp.maxHp
                    || (bp.HasState(Define.BodyState.HeavyBleed) && currentValue >= HeavyBleedCost)
                    || (bp.HasState(Define.BodyState.LightBleed) && currentValue >= LightBleedCost);
            default: return false;
        }
    }

    public override bool CanQuickSlot => true;

    public override void OnQuickSlot()
    {
        Managers.Game.Medical.TryStartTreatment(this);
    }


    UseResult Consume(int amount)
    {
        currentValue = Mathf.Max(0, currentValue - amount);
        return currentValue <= 0 ? UseResult.UsedDepleted : UseResult.UsedRemaining;
    }

    // amount는 이번에 실제로 적용된 주 효과량(useValue를 다 못 채운 마지막 사용일 수도 있음).
    // 교차 효과도 같은 비율로 깎아서 적용한다 (예: 용량이 반만 남았으면 교차 효과도 반만).
    // subEffectValue가 음수면 반대편 수치를 깎는다 (0은 무시, 허기/갈증은 0~Max로 클램프됨).
    void ApplySubEffect(int amount)
    {
        if (subEffectType == Define.UseType.Unknown || subEffectValue == 0 || useValue <= 0)
            return;

        int scaledAmount = Mathf.RoundToInt(subEffectValue * ((float)amount / useValue));
        if (scaledAmount == 0)
            return;

        switch (subEffectType)
        {
            case Define.UseType.Food:
                Managers.Game.Hunger += scaledAmount;
                break;
            case Define.UseType.Drink:
                Managers.Game.Thirst += scaledAmount;
                break;
        }
    }

    public UseItemData UseClone()
    {
        UseItemData useItem = new UseItemData();
        useItem.useType = this.useType;
        useItem.useValue = this.useValue;
        useItem.maxUseValue = this.maxUseValue;
        useItem.subEffectType = this.subEffectType;
        useItem.subEffectValue = this.subEffectValue;
        useItem.stimBuffDuration = this.stimBuffDuration;
        useItem.stimSideEffectDuration = this.stimSideEffectDuration;
        useItem.tourniquetDuration = this.tourniquetDuration;
        useItem.currentValue = this.maxUseValue;

        return useItem;
    }
}