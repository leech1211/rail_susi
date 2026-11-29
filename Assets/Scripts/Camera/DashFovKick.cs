using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 대시 중 카메라 시야각(FOV)을 넓혀 속도감을 키운다. 실제 속도는 그대로.
/// 빠르게 넓어지고(riseTime) 대시가 끝나면 천천히 돌아온다(fallTime).
/// </summary>
[RequireComponent(typeof(CinemachineCamera))]
public class DashFovKick : MonoBehaviour
{
    [SerializeField] SushiMover mover;
    [Tooltip("대시 중 추가되는 시야각 (도)")]
    [SerializeField] float fovKick = 8f;
    [Tooltip("넓어지는 데 걸리는 시간 (초)")]
    [SerializeField] float riseTime = 0.12f;
    [Tooltip("원래대로 돌아오는 데 걸리는 시간 (초)")]
    [SerializeField] float fallTime = 0.35f;

    CinemachineCamera cam;
    float baseFov;
    float kick;

    void Awake()
    {
        cam = GetComponent<CinemachineCamera>();
        baseFov = cam.Lens.FieldOfView;
    }

    void Update()
    {
        if (mover == null) return;
        float target = mover.IsDashing ? fovKick : 0f;
        float duration = target > kick ? riseTime : fallTime;
        // duration 동안 목표의 약 99%에 도달하는 지수 보간
        kick = Mathf.Lerp(kick, target, 1f - Mathf.Exp(-4.6f * Time.deltaTime / Mathf.Max(0.01f, duration)));
        cam.Lens.FieldOfView = baseFov + kick;
    }

    void OnDisable()
    {
        if (cam != null) cam.Lens.FieldOfView = baseFov;
    }
}
