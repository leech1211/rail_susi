using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 꾸미기 화면의 초밥 미리보기. 맵에서 멀리 떨어진 작은 무대(접시 + 초밥 + 전용 카메라)를
/// RenderTexture로 찍어 RawImage에 보여 준다. 화면이 열려 있을 때만 카메라를 켠다 (WebGL 비용 절약).
/// 무대의 초밥은 SushiAppearance(내 꾸미기 따라가기)를 쓰므로 부품을 고르면 바로 바뀐다.
/// </summary>
public class SushiPreview : MonoBehaviour
{
    [SerializeField] Camera previewCamera;
    [Tooltip("돌릴 대상 (미리보기 초밥)")]
    [SerializeField] Transform turntable;
    [SerializeField] RawImage target;
    [SerializeField] int textureSize = 512;
    [Tooltip("초당 회전 (도)")]
    [SerializeField] float spinSpeed = 40f;
    [Tooltip("씬이 열리자마자 보이기 (인트로 등 열고 닫을 화면이 없는 곳)")]
    [SerializeField] bool visibleOnStart = false;

    RenderTexture rt;

    void Awake()
    {
        rt = new RenderTexture(textureSize, textureSize, 16) { name = "SushiPreviewRT", antiAliasing = 2 };
        previewCamera.targetTexture = rt;
        if (target != null) target.texture = rt;
        SetVisible(visibleOnStart);
    }

    void OnDestroy()
    {
        if (previewCamera != null) previewCamera.targetTexture = null;
        if (rt != null) rt.Release();
    }

    public void SetVisible(bool on)
    {
        previewCamera.enabled = on;
        if (turntable != null) turntable.gameObject.SetActive(on);
    }

    void Update()
    {
        // 결과 화면 중에도 돌도록 실제 시간 사용 (timeScale과 무관)
        if (previewCamera.enabled && turntable != null)
            turntable.Rotate(0f, spinSpeed * Time.unscaledDeltaTime, 0f, Space.World);
    }
}
