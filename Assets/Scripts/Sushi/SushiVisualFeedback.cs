using UnityEngine;

/// <summary>
/// 초밥 몸체 연출. 실제 이동(SushiMover)은 건드리지 않고, 자식 Visual 트랜스폼만 기울이고 늘였다 줄인다.
/// - 좌우 이동: 진행 방향으로 기울기(roll) + 살짝 방향 틀기(yaw)
/// - 점프: 세로로 늘어남 / 착지: 납작해짐 / 대시 시작: 앞뒤로 늘어남
/// - 가장자리 충돌: 반대쪽으로 출렁임
/// 모든 움직임은 감쇠 스프링으로 계산해 자연스럽게 튕기며 원래대로 돌아온다.
/// </summary>
[DefaultExecutionOrder(50)]   // SushiMover(0) 다음에 실행
public class SushiVisualFeedback : MonoBehaviour
{
    [SerializeField] SushiMover mover;
    [Tooltip("메쉬가 붙어 있는 자식 트랜스폼 (루트가 아닌 자식이어야 이동 판정에 영향 없음)")]
    [SerializeField] Transform visual;

    [Header("Lean (좌우 이동)")]
    [Tooltip("최고 좌우 속도일 때 기울기 (도)")]
    [SerializeField] float maxLean = 12f;
    [Tooltip("최고 좌우 속도일 때 방향 틀기 (도)")]
    [SerializeField] float maxYaw = 6f;
    [SerializeField] float leanFrequency = 4f;
    [SerializeField, Range(0.05f, 1f)] float leanDamping = 0.55f;

    [Header("Squash & Stretch")]
    [Tooltip("점프 순간 세로로 늘어나는 세기 (임펄스라 실제 최고치는 이 값의 약 절반, 0.4 → 약 19%)")]
    [SerializeField] float jumpStretch = 0.4f;
    [Tooltip("착지 순간 납작해지는 비율")]
    [SerializeField] float landSquash = 0.3f;
    [Tooltip("대시 시작 순간 앞뒤로 늘어나는 비율")]
    [SerializeField] float dashStretch = 0.3f;
    [Tooltip("늘었다 줄었다 하는 진동수 (Hz). 너무 크면 한 번에 반대로 넘어가 버려 눈에 잘 안 보임")]
    [SerializeField] float squashFrequency = 2.5f;
    [SerializeField, Range(0.05f, 1f)] float squashDamping = 0.4f;

    [Tooltip("앞 초밥에 부딪힌 순간 앞뒤로 찌그러지는 비율")]
    [SerializeField] float bumpSquash = 0.25f;

    [Tooltip("줄 바꾸기 예고(깜빡이) 중 미리 기우는 각도")]
    [SerializeField] float intentLeanAngle = 8f;

    /// <summary>-1(왼쪽)~+1(오른쪽): 곧 그쪽으로 움직일 거라는 예고. AI 두뇌가 설정.</summary>
    public float IntentLean { get; set; }

    [Header("Edge Bump")]
    [Tooltip("가장자리 충돌 시 출렁임 세기 (도/초)")]
    [SerializeField] float edgeWobble = 220f;

    struct Spring
    {
        public float x, v;
        public void Step(float target, float freq, float damping, float dt)
        {
            float w = 2f * Mathf.PI * freq;
            v += (-w * w * (x - target) - 2f * damping * w * v) * dt;
            x += v * dt;
        }
    }

    Spring roll, yaw, stretchY, stretchZ;
    Vector3 baseScale, basePos;
    float pivotToBottom;   // 피벗에서 메쉬 바닥까지 거리 (스케일 1 기준)

    void Awake()
    {
        if (mover == null) mover = GetComponent<SushiMover>();
        baseScale = visual.localScale;
        basePos = visual.localPosition;
        var mf = visual.GetComponent<MeshFilter>();
        pivotToBottom = mf != null && mf.sharedMesh != null
            ? -(mf.sharedMesh.bounds.center.y - mf.sharedMesh.bounds.extents.y)
            : 0.5f;
    }

    void OnEnable()
    {
        mover.Jumped += OnJumped;
        mover.Landed += OnLanded;
        mover.DashStarted += OnDashStarted;
        mover.EdgeBumped += OnEdgeBumped;
        mover.Bumped += OnBumpedSushi;
    }

    void OnDisable()
    {
        mover.Jumped -= OnJumped;
        mover.Landed -= OnLanded;
        mover.DashStarted -= OnDashStarted;
        mover.EdgeBumped -= OnEdgeBumped;
        mover.Bumped -= OnBumpedSushi;
    }

    // 점프는 순간 변형 대신 속도를 줘서 약 1/4주기(0.1초) 동안 늘어나며 올라가게 한다
    // (속도를 '더하지' 않고 '설정'해서, 이벤트가 연달아 와도 과하게 쌓이지 않게)
    void OnJumped() => stretchY.v = Mathf.Max(stretchY.v, jumpStretch * 2f * Mathf.PI * squashFrequency);
    void OnLanded() => stretchY.x = -landSquash;
    void OnDashStarted() => stretchZ.x = dashStretch;
    // 오른쪽 벽에 부딪히면 몸체 윗부분이 왼쪽(+z 회전)으로 튕김
    void OnEdgeBumped(int side, float strength) => roll.v = Mathf.Clamp(roll.v + side * edgeWobble * strength, -edgeWobble, edgeWobble);
    // 앞 초밥에 부딪히면 앞뒤로 찌그러짐
    void OnBumpedSushi(SushiMover other) => stretchZ.x = -bumpSquash;

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float n = mover.MaxLateralSpeed > 0f ? Mathf.Clamp(mover.LateralVelocity / mover.MaxLateralSpeed, -1f, 1f) : 0f;

        roll.Step(-n * maxLean - IntentLean * intentLeanAngle, leanFrequency, leanDamping, dt);   // 오른쪽 이동 → 오른쪽으로 기움(-z)
        yaw.Step(n * maxYaw, leanFrequency, leanDamping, dt);
        stretchY.Step(0f, squashFrequency, squashDamping, dt);
        stretchZ.Step(0f, squashFrequency, squashDamping, dt);

        // 안전 상한: 어떤 경우에도 과하게 늘어나거나 뒤집히지 않게
        roll.x = Mathf.Clamp(roll.x, -45f, 45f);
        yaw.x = Mathf.Clamp(yaw.x, -30f, 30f);

        // 부피를 대략 유지하며 늘이기: y·z가 늘어나면 나머지 축이 줄어든다
        float sy = 1f + Mathf.Clamp(stretchY.x, -0.6f, 0.8f);
        float sz = 1f + Mathf.Clamp(stretchZ.x, -0.6f, 0.8f);
        float sx = 1f / Mathf.Sqrt(sy * sz);
        float syFinal = sy / Mathf.Sqrt(sz);
        float szFinal = sz / Mathf.Sqrt(sy);

        visual.localRotation = Quaternion.Euler(0f, yaw.x, roll.x);
        visual.localScale = Vector3.Scale(baseScale, new Vector3(sx, syFinal, szFinal));
        // 바닥이 레일에 붙어 있도록 높이 보정
        visual.localPosition = basePos + Vector3.up * (pivotToBottom * baseScale.y * (syFinal - 1f));
    }
}
