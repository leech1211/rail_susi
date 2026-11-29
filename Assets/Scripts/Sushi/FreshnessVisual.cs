using UnityEngine;

/// <summary>
/// 신선도가 낮아지면 초밥 색이 칙칙한 초록빛으로 변하는 연출. 신선도 로직과 분리된 선택 컴포넌트.
/// 머티리얼 에셋을 바꾸지 않도록 MaterialPropertyBlock으로 색만 덮어쓴다.
/// </summary>
[RequireComponent(typeof(Freshness))]
public class FreshnessVisual : MonoBehaviour
{
    [SerializeField] Renderer target;
    [Tooltip("이 비율 아래부터 색이 변하기 시작")]
    [SerializeField, Range(0f, 1f)] float startBelow = 0.4f;
    [SerializeField] Color spoiledColor = new(0.45f, 0.5f, 0.3f);
    [Tooltip("신선도 25% 아래에서 깜빡이는 경고")]
    [SerializeField, Range(0f, 1f)] float blinkBelow = 0.25f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    Freshness freshness;
    MaterialPropertyBlock mpb;
    Color baseColor;

    void Awake()
    {
        freshness = GetComponent<Freshness>();
        mpb = new MaterialPropertyBlock();
        baseColor = target != null && target.sharedMaterial != null && target.sharedMaterial.HasProperty(BaseColorId)
            ? target.sharedMaterial.GetColor(BaseColorId) : Color.white;
    }

    void LateUpdate()
    {
        if (target == null) return;
        float n = freshness.Normalized;
        float spoil = 1f - Mathf.Clamp01(n / Mathf.Max(0.01f, startBelow));   // startBelow → 0: 0 → 1
        Color c = Color.Lerp(baseColor, spoiledColor, spoil);
        if (n < blinkBelow && n > 0f)
        {
            float blink = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(18f, 8f, n / blinkBelow));
            c = Color.Lerp(c, Color.white, blink * 0.35f);
        }
        target.GetPropertyBlock(mpb);
        mpb.SetColor(BaseColorId, c);
        target.SetPropertyBlock(mpb);
    }
}
