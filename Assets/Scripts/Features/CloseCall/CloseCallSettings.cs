using UnityEngine;

namespace Sushi.Features.CloseCall
{
    /// <summary>
    /// [기능 모듈: 충돌 직전 회피] 튜닝 값. 에셋 하나로 판정·점수·콤보 규칙을 모두 조정한다.
    /// </summary>
    [CreateAssetMenu(menuName = "Sushi/Close Call Settings", fileName = "CloseCallSettings")]
    public class CloseCallSettings : ScriptableObject
    {
        [Header("판정")]
        [Tooltip("앞 초밥과의 틈(꼬리~머리)이 이 거리 이하일 때 옆으로 빠지면 '충돌 직전 회피' (m)")]
        public float nearGap = 0.5f;
        [Tooltip("앞 초밥에 다가가는 속도가 이 이상일 때만 인정 (m/s). 멈춰 붙어 있다가 빠지는 것 방지")]
        public float minClosingSpeed = 0.1f;
        [Tooltip("같은 초밥으로 다시 점수를 받으려면 이만큼 멀어지거나 앞질러야 함 (m)")]
        public float rearmDistance = 4f;

        [Header("점수")]
        public int basePoints = 100;
        [Tooltip("틈이 0일 때(가장 아슬아슬) 기본 점수에 곱하는 배율. nearGap일 때는 1배")]
        public float tightBonusMax = 2f;

        [Header("콤보")]
        [Tooltip("콤보 시간 제한 (초). 0 = 시간 제한 없음 → 부딪히거나 탈락할 때만 끊김.\n" +
                 "현재 밀도(레일 63m에 초밥 5개, 따라잡는 속도 0.2m/s)에선 회피 간격이 10~27초라 시간 제한을 두면 콤보가 이어지지 않음")]
        public float comboTimeout = 0f;
        [Tooltip("콤보 단계별 배율. 1번째, 2번째, ... 마지막 값이 상한")]
        public float[] comboMultipliers = { 1f, 1.5f, 2f, 2.5f, 3f };

        public float MultiplierFor(int combo)
        {
            if (comboMultipliers == null || comboMultipliers.Length == 0) return 1f;
            return comboMultipliers[Mathf.Clamp(combo - 1, 0, comboMultipliers.Length - 1)];
        }
    }
}
