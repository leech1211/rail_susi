using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 난이도 곡선 데이터 (맵마다 하나). 경과 시간별 "단계" 값을 적어 두면, 단계 사이는 부드럽게 보간된다.
/// 맵(레일 모양·분위기)이 달라지면 이 에셋만 새로 만들어 연결 → 코드 수정 없이 맵별 난이도.
/// </summary>
[CreateAssetMenu(menuName = "Sushi/Difficulty Profile", fileName = "DifficultyProfile")]
public class DifficultyProfile : ScriptableObject
{
    [Serializable]
    public struct Level
    {
        [Tooltip("이 단계가 시작되는 생존 시간 (초)")]
        public float time;
        [Header("신선도")]
        [Tooltip("신선도 감소 배율 (1 = 초당 -2)")]
        public float drainMultiplier;
        [Header("쉐프 (초밥 추가)")]
        [Tooltip("레일 위 AI 초밥 목표 개수")]
        public int aiTargetCount;
        [Tooltip("쉐프가 하나 놓은 뒤 다음까지 간격 (초)")]
        public float placeInterval;
        [Header("손님 (초밥 퇴장 + 위협)")]
        [Tooltip("자리에 앉아 있는 손님 수")]
        public int customerCount;
        [Tooltip("손님 공격 간격 배율 (작을수록 자주)")]
        public float attackIntervalScale;
        [Tooltip("젓가락 경고 시간 (초, 작을수록 빠름)")]
        public float warningTime;
        [Tooltip("젓가락이 집는 원 반지름 (m)")]
        public float grabRadius;
        [Tooltip("손님 손이 닿는 레일 앞뒤 범위 (m)")]
        public float reach;
    }

    [Tooltip("시간 순서대로. 첫 단계는 time = 0")]
    public List<Level> levels = new();

    [Tooltip("마지막 단계 이후 1분마다 신선도 감소 배율에 더하는 값 → 아무리 잘해도 언젠가는 끝남")]
    public float overtimeDrainPerMinute = 0.6f;

    public int LevelIndexAt(float t)
    {
        int idx = 0;
        for (int i = 0; i < levels.Count; i++) if (t >= levels[i].time) idx = i;
        return idx;
    }

    /// <summary>t초 시점의 값 (단계 사이 선형 보간, 개수는 반올림, 마지막 단계 이후 신선도 감소 계속 증가).</summary>
    public Level Evaluate(float t)
    {
        if (levels.Count == 0) return default;
        int i = LevelIndexAt(t);
        var a = levels[i];
        if (i >= levels.Count - 1)
        {
            a.drainMultiplier += Mathf.Max(0f, t - a.time) / 60f * overtimeDrainPerMinute;
            return a;
        }
        var b = levels[i + 1];
        float k = Mathf.InverseLerp(a.time, b.time, t);
        return new Level
        {
            time = t,
            drainMultiplier = Mathf.Lerp(a.drainMultiplier, b.drainMultiplier, k),
            aiTargetCount = Mathf.RoundToInt(Mathf.Lerp(a.aiTargetCount, b.aiTargetCount, k)),
            placeInterval = Mathf.Lerp(a.placeInterval, b.placeInterval, k),
            customerCount = a.customerCount,   // 손님은 단계가 바뀔 때 한 명씩 등장 (보간하지 않음)
            attackIntervalScale = Mathf.Lerp(a.attackIntervalScale, b.attackIntervalScale, k),
            warningTime = Mathf.Lerp(a.warningTime, b.warningTime, k),
            grabRadius = Mathf.Lerp(a.grabRadius, b.grabRadius, k),
            reach = Mathf.Lerp(a.reach, b.reach, k),
        };
    }
}
