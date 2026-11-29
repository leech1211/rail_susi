using UnityEngine;

/// <summary>
/// 레일 바닥의 컨베이어 판 무늬를 컨베이어 속도(= AI 초밥 속도)로 흘려보낸다.
/// 실제 이동 속도를 올리지 않고도 "앞으로 가고 있다"는 감각을 준다.
/// 머티리얼 에셋을 직접 바꾸지 않도록 MaterialPropertyBlock으로 타일링·오프셋만 덮어쓴다.
/// RailRibbonMesh의 UV v축 = 레일 진행 거리(m) 기준.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(RailPath), typeof(MeshRenderer))]
public class ConveyorScroller : MonoBehaviour
{
    [Tooltip("1m당 컨베이어 판 개수")]
    [SerializeField] float slatsPerMeter = 2f;
    [Tooltip("컨베이어 속도 배율 (1 = 레일 BeltSpeed)")]
    [SerializeField] float speedScale = 1f;

    static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
    RailPath rail;
    MeshRenderer rend;
    MaterialPropertyBlock mpb;
    float offset;

    void OnEnable()
    {
        rail = GetComponent<RailPath>();
        rend = GetComponent<MeshRenderer>();
        mpb ??= new MaterialPropertyBlock();
        Apply();
    }

    void Update()
    {
        if (Application.isPlaying)
        {
            // 텍스처 오프셋을 줄이면 무늬가 +v(진행 방향)로 흐른다
            offset = Mathf.Repeat(offset - rail.BeltSpeed * speedScale * slatsPerMeter * Time.deltaTime, 1f);
        }
        Apply();
    }

    void Apply()
    {
        if (rend == null) return;
        rend.GetPropertyBlock(mpb);
        mpb.SetVector(BaseMapST, new Vector4(1f, slatsPerMeter, 0f, offset));
        rend.SetPropertyBlock(mpb);
    }
}
