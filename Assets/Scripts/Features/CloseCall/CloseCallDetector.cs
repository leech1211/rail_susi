using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sushi.Features.CloseCall
{
    public readonly struct CloseCallEvent
    {
        public readonly SushiMover Other;
        public readonly float Gap;            // 옆으로 빠지기 직전 앞 초밥과의 틈 (m)
        public readonly float ClosingSpeed;   // 다가가던 속도 (m/s)
        public CloseCallEvent(SushiMover other, float gap, float closing) { Other = other; Gap = gap; ClosingSpeed = closing; }
    }

    /// <summary>
    /// [기능 모듈: 충돌 직전 회피] 판정만 담당.
    /// "앞 초밥과 같은 줄에서 다가가다가(틈 ≤ nearGap) 부딪히기 전에 옆 줄로 빠짐"을 감지해 이벤트로 알린다.
    /// 점수·콤보는 모른다 (CloseCallCombo가 담당) → 판정은 효과음·연출 등 다른 용도로도 재사용 가능.
    /// 핵심 코드(SushiMover 등)는 이 클래스를 전혀 참조하지 않는다 → 이 폴더째 지워도 게임이 동작함.
    /// </summary>
    [DefaultExecutionOrder(200)]   // 모든 초밥 이동(0) 이후에 판정
    public class CloseCallDetector : MonoBehaviour
    {
        [SerializeField] SushiMover player;
        [SerializeField] CloseCallSettings settings;

        class Track
        {
            public bool threatening;   // 지난 프레임에 "부딪힐 듯 다가가는 중"이었는지
            public float gap;
            public bool spoiled;       // 이번 접근 중 실제로 부딪혔으면 무효
            public bool awarded;       // 이번 접근으로 이미 인정됨
        }

        readonly Dictionary<SushiMover, Track> tracks = new();

        public event Action<CloseCallEvent> CloseCall;

        void OnEnable()
        {
            if (player == null) return;
            player.Bumped += OnBumped;
            player.Eliminated += OnEliminated;
        }

        void OnDisable()
        {
            if (player == null) return;
            player.Bumped -= OnBumped;
            player.Eliminated -= OnEliminated;
        }

        void OnBumped(SushiMover other) => Get(other).spoiled = true;
        void OnEliminated(SushiMover s, EliminationReason r) => tracks.Clear();

        Track Get(SushiMover o)
        {
            if (!tracks.TryGetValue(o, out var t)) { t = new Track(); tracks[o] = t; }
            return t;
        }

        void Update()
        {
            if (player == null || settings == null || player.IsEliminated || player.Rail == null) return;
            float len = player.Rail.Length;

            foreach (var o in SushiMover.All)
            {
                if (o == player || o.IsEliminated || o.Rail != player.Rail) continue;
                var t = Get(o);

                float along = SushiMover.WrapDistance(o.Distance - player.Distance, len);   // +면 상대가 앞
                float bodies = player.HalfLength + o.HalfLength;
                float gap = along - bodies;
                bool sameLane = Mathf.Abs(player.Lateral - o.Lateral) < player.HalfWidth + o.HalfWidth;
                float closing = player.CurrentSpeed - o.CurrentSpeed;

                // 앞질렀거나 충분히 멀어지면 다음 접근을 위해 초기화
                if (along < -bodies || along > settings.rearmDistance) { t.awarded = false; t.spoiled = false; }

                bool threatening = sameLane && along > 0f && gap <= settings.nearGap
                                   && closing >= settings.minClosingSpeed && !player.IsAirborne;

                // 지난 프레임엔 같은 줄에서 다가가는 중 → 이번 프레임에 옆 줄로 빠짐 = 충돌 직전 회피
                // (상대가 비켜 준 경우는 제외: 플레이어가 실제로 옆으로 움직이고 있어야 함)
                bool playerSteered = Mathf.Abs(player.LateralVelocity) > 0.5f;
                if (t.threatening && !sameLane && along > 0f && !t.spoiled && !t.awarded && playerSteered)
                {
                    t.awarded = true;
                    CloseCall?.Invoke(new CloseCallEvent(o, Mathf.Max(0f, t.gap), closing));
                }

                // 같은 줄을 벗어나면 이번 접근은 끝 → 부딪힘 기록 초기화
                if (!sameLane) t.spoiled = false;

                t.threatening = threatening;
                if (threatening) t.gap = gap;
            }
        }
    }
}
