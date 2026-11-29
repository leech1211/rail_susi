using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 플레이어 입력(좌우·대시·점프)을 SushiMover에 전달.
/// 입력 바인딩은 InputActionAsset(Assets/InputSystem_Actions)에서 관리 → 코드 수정 없이 키 변경 가능.
/// </summary>
[RequireComponent(typeof(SushiMover))]
public class PlayerSushiInput : MonoBehaviour
{
    [Header("Input Actions (Player 맵)")]
    [Tooltip("Player/Move — x축만 사용 (A/D, ←/→, 왼쪽 스틱)")]
    [SerializeField] InputActionReference move;
    [Tooltip("Player/Jump — Space, 게임패드 South")]
    [SerializeField] InputActionReference jump;
    [Tooltip("Player/Sprint — Left Shift, 왼쪽 스틱 누르기")]
    [SerializeField] InputActionReference dash;

    [Tooltip("스틱 미세 입력 무시 범위")]
    [SerializeField, Range(0f, 0.5f)] float deadZone = 0.2f;

    SushiMover mover;

    void Awake() => mover = GetComponent<SushiMover>();

    void OnEnable()
    {
        Bind(move, null);
        Bind(jump, OnJump);
        Bind(dash, OnDash);
    }

    void OnDisable()
    {
        Unbind(jump, OnJump);
        Unbind(dash, OnDash);
        if (mover != null) mover.SetLateralInput(0f);
    }

    void Update()
    {
        float x = move != null ? move.action.ReadValue<Vector2>().x : 0f;
        if (Mathf.Abs(x) < deadZone) x = 0f;
        mover.SetLateralInput(x);
    }

    void OnJump(InputAction.CallbackContext _) => mover.TryJump();
    void OnDash(InputAction.CallbackContext _) => mover.TryDash();

    static void Bind(InputActionReference r, System.Action<InputAction.CallbackContext> onPerformed)
    {
        if (r == null || r.action == null) return;
        if (onPerformed != null) r.action.performed += onPerformed;
        r.action.Enable();
    }

    static void Unbind(InputActionReference r, System.Action<InputAction.CallbackContext> onPerformed)
    {
        if (r == null || r.action == null) return;
        r.action.performed -= onPerformed;
        // 공용 에셋의 액션이라 Disable은 하지 않음 (다른 컴포넌트가 쓰는 중일 수 있음)
    }
}
