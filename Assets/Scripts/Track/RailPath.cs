using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// SplineContainer 래퍼. 진행도(0~1) + 좌우 오프셋(m) → 월드 좌표·방향.
/// 레일 자체의 속성(폭, 컨베이어 속도)도 여기서 관리한다 — 트랙이 바뀌면 이 값만 바꾸면 됨.
/// </summary>
[RequireComponent(typeof(SplineContainer))]
public class RailPath : MonoBehaviour
{
    [Tooltip("레일 폭 (좌우 이동 범위, m). 중심 기준 ±HalfWidth")]
    [SerializeField] float width = 3.4f;

    [Tooltip("컨베이어(레일)가 1바퀴 도는 시간(초). AI 초밥은 이 속도로 이동하고, 플레이어는 SushiMover의 배율만큼 더 빠름")]
    [SerializeField, Min(1f)] float beltLapSeconds = 30f;

    SplineContainer container;
    float length = -1f;

    public SplineContainer Container => container != null ? container : (container = GetComponent<SplineContainer>());
    public float Width => width;
    public float HalfWidth => width * 0.5f;

    /// <summary>레일 1바퀴 길이(m, 월드 기준).</summary>
    public float Length
    {
        get
        {
            if (length < 0f) length = Container.CalculateLength();
            return length;
        }
    }

    /// <summary>컨베이어 속도(m/s) = 레일 길이 / 1바퀴 시간.</summary>
    public float BeltSpeed => Length / beltLapSeconds;

    void OnValidate() => length = -1f;

    /// <summary>스플라인이 편집됐을 때 길이 캐시를 다시 계산.</summary>
    public void InvalidateLength() => length = -1f;

    /// <param name="progress">진행도. 0~1 바깥 값은 루프로 감싼다.</param>
    /// <param name="lateralOffset">좌우 오프셋(m). +가 진행방향 기준 오른쪽. ±HalfWidth로 제한.</param>
    public void Evaluate(float progress, float lateralOffset,
                         out Vector3 position, out Vector3 forward, out Vector3 up)
    {
        float t = Mathf.Repeat(progress, 1f);
        Container.Evaluate(t, out float3 pos, out float3 tan, out float3 upv);

        forward = math.lengthsq(tan) > 1e-8f ? (Vector3)math.normalize(tan) : transform.forward;
        up = math.lengthsq(upv) > 1e-8f ? (Vector3)math.normalize(upv) : Vector3.up;
        Vector3 right = Vector3.Cross(up, forward).normalized;

        float offset = Mathf.Clamp(lateralOffset, -HalfWidth, HalfWidth);
        position = (Vector3)pos + right * offset;
    }

    /// <summary>오프셋 제한 없이 평가 (레일 가장자리 바깥 메쉬 생성용).</summary>
    public void EvaluateUnclamped(float progress, float lateralOffset,
                                  out Vector3 position, out Vector3 forward, out Vector3 up, out Vector3 right)
    {
        Evaluate(progress, 0f, out var center, out forward, out up);
        right = Vector3.Cross(up, forward).normalized;
        position = center + right * lateralOffset;
    }

    public Vector3 GetPosition(float progress, float lateralOffset = 0f)
    {
        Evaluate(progress, lateralOffset, out var p, out _, out _);
        return p;
    }
}
