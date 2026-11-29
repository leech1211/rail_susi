using UnityEngine;

/// <summary>
/// Cinemachine이 따라갈 "카메라 전용 목표점".
/// 초밥을 그대로 따라가면 초밥이 항상 화면 중앙에 고정돼 좌우 이동이 안 보이므로,
/// 레일 중심을 기준으로 좌우 이동·점프 높이를 일부만 반영한 지점을 만든다.
/// → 카메라는 레일을 따라 안정적으로 움직이고, 초밥은 화면 안에서 좌우·위아래로 실제로 움직여 보인다.
/// </summary>
[DefaultExecutionOrder(100)]   // SushiMover(0) 다음, Cinemachine(LateUpdate) 이전
public class RailCameraTarget : MonoBehaviour
{
    [SerializeField] SushiMover target;
    [Tooltip("초밥의 좌우 이동을 카메라가 따라가는 비율 (0 = 레일 중앙 고정, 1 = 초밥에 고정)")]
    [SerializeField, Range(0f, 1f)] float lateralFollow = 0.35f;
    [Tooltip("점프 높이를 카메라가 따라가는 비율")]
    [SerializeField, Range(0f, 1f)] float jumpFollow = 0.3f;

    void Update() => Snap();

    void OnValidate() { if (target != null && target.Rail != null) Snap(); }

    public void Snap()
    {
        if (target == null || target.Rail == null) return;
        target.Rail.Evaluate(target.LapProgress, target.Lateral * lateralFollow,
                             out var pos, out var fwd, out var up);
        transform.SetPositionAndRotation(
            pos + up * (target.HeightOffset + target.JumpOffset * jumpFollow),
            Quaternion.LookRotation(fwd, up));
    }
}
