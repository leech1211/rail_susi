using System;
using UnityEngine;

namespace Sushi.Features.CloseCall
{
    public readonly struct CloseCallAward
    {
        public readonly int Points;        // 최종 점수 (배율 적용)
        public readonly int BasePoints;    // 아슬아슬함까지 반영한 기본 점수
        public readonly int Combo;         // 몇 번째 연속인지 (1부터)
        public readonly float Multiplier;
        public readonly float Gap;
        public CloseCallAward(int points, int basePoints, int combo, float mult, float gap)
        { Points = points; BasePoints = basePoints; Combo = combo; Multiplier = mult; Gap = gap; }
    }

    /// <summary>
    /// [기능 모듈: 충돌 직전 회피] 점수·콤보 규칙 담당.
    /// - 기본 점수: 틈이 좁을수록 높음 (nearGap → 1배, 0m → tightBonusMax배)
    /// - 연속 성공: 실패 없이 다음 회피를 성공하면 콤보 +1 → 배율 증가
    /// - 콤보 끊김: 앞 초밥에 부딪힘 / 탈락 / (comboTimeout > 0이면) 시간 초과
    /// 점수는 핵심 ScoreBoard에 출처 "CloseCall"로 더한다.
    /// </summary>
    public class CloseCallCombo : MonoBehaviour
    {
        public const string ScoreSource = "CloseCall";

        [SerializeField] CloseCallDetector detector;
        [SerializeField] SushiMover player;
        [SerializeField] ScoreBoard scoreBoard;
        [SerializeField] CloseCallSettings settings;

        float lastSuccessTime = -999f;

        public int Combo { get; private set; }
        public bool HasTimeout => settings != null && settings.comboTimeout > 0f;
        public float ComboTimeLeft => Combo > 0 && HasTimeout ? Mathf.Max(0f, settings.comboTimeout - (Time.time - lastSuccessTime)) : 0f;
        bool TimedOut => HasTimeout && Time.time - lastSuccessTime > settings.comboTimeout;

        public event Action<CloseCallAward> Awarded;
        /// <summary>(끊기기 전 콤보 수, 이유)</summary>
        public event Action<int, string> ComboBroken;

        void OnEnable()
        {
            if (detector != null) detector.CloseCall += OnCloseCall;
            if (player != null) { player.Bumped += OnBumped; player.Eliminated += OnEliminated; }
            if (scoreBoard != null) scoreBoard.ScoreReset += ResetCombo;
        }

        void OnDisable()
        {
            if (detector != null) detector.CloseCall -= OnCloseCall;
            if (player != null) { player.Bumped -= OnBumped; player.Eliminated -= OnEliminated; }
            if (scoreBoard != null) scoreBoard.ScoreReset -= ResetCombo;
        }

        void Update()
        {
            if (Combo > 0 && TimedOut) Break("timeout");
        }

        void OnCloseCall(CloseCallEvent e)
        {
            if (Combo > 0 && TimedOut) Combo = 0;
            Combo++;
            lastSuccessTime = Time.time;

            float tight = 1f - Mathf.Clamp01(e.Gap / Mathf.Max(0.01f, settings.nearGap));
            int basePts = Mathf.RoundToInt(settings.basePoints * Mathf.Lerp(1f, settings.tightBonusMax, tight));
            float mult = settings.MultiplierFor(Combo);
            int pts = Mathf.RoundToInt(basePts * mult);

            if (scoreBoard != null) scoreBoard.Add(ScoreSource, pts);
            Awarded?.Invoke(new CloseCallAward(pts, basePts, Combo, mult, e.Gap));
        }

        void OnBumped(SushiMover other) => Break("bump");
        void OnEliminated(SushiMover s, EliminationReason r) => Break("eliminated");

        void Break(string reason)
        {
            if (Combo == 0) return;
            int was = Combo;
            Combo = 0;
            ComboBroken?.Invoke(was, reason);
        }

        void ResetCombo() { Combo = 0; lastSuccessTime = -999f; }
    }
}
