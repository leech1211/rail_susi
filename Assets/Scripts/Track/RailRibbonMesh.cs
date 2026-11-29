using UnityEngine;

/// <summary>
/// RailPath를 따라 레일 폭만큼의 평평한 바닥 메쉬(닫힌 띠)를 생성.
/// 에디터에서도 갱신되도록 ExecuteAlways.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(RailPath), typeof(MeshFilter), typeof(MeshRenderer))]
public class RailRibbonMesh : MonoBehaviour
{
    [SerializeField, Min(8)] int segments = 128;
    [Tooltip("레일 폭 바깥으로 추가할 여백(m, 한쪽)")]
    [SerializeField] float margin = 0.25f;
    [Tooltip("레일 표면을 초밥 기준점보다 살짝 아래로")]
    [SerializeField] float surfaceDrop = 0.02f;

    Mesh mesh;

    void OnEnable() => Rebuild();

#if UNITY_EDITOR
    // 인스펙터 값이 바뀌면 다음 에디터 프레임에 다시 만듦 (OnValidate 안에서 바로 메시를 바꾸면 경고가 나서 미룸)
    bool rebuildPending;
    void OnValidate() => rebuildPending = true;

    void Update()
    {
        if (!Application.isPlaying && rebuildPending) { rebuildPending = false; Rebuild(); }
    }
#endif

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        var rail = GetComponent<RailPath>();
        if (rail == null || rail.Container == null || rail.Container.Spline == null) return;
        rail.InvalidateLength();

        if (mesh == null)
        {
            mesh = new Mesh { name = "RailRibbon" };
            mesh.hideFlags = HideFlags.DontSave;
        }

        float half = rail.HalfWidth + margin;
        var verts = new Vector3[(segments + 1) * 2];
        var uvs = new Vector2[verts.Length];
        var normals = new Vector3[verts.Length];
        var tris = new int[segments * 6];
        Transform tr = transform;

        for (int i = 0; i <= segments; i++)
        {
            float p = (float)i / segments;
            rail.Evaluate(p, 0f, out var center, out var fwd, out var up);
            Vector3 right = Vector3.Cross(up, fwd).normalized;
            Vector3 c = center - up * surfaceDrop;

            verts[i * 2] = tr.InverseTransformPoint(c - right * half);
            verts[i * 2 + 1] = tr.InverseTransformPoint(c + right * half);
            normals[i * 2] = normals[i * 2 + 1] = tr.InverseTransformDirection(up);
            float v = p * rail.Length;
            uvs[i * 2] = new Vector2(0f, v);
            uvs[i * 2 + 1] = new Vector2(1f, v);
        }

        for (int i = 0; i < segments; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            int k = i * 6;
            tris[k] = a; tris[k + 1] = c; tris[k + 2] = b;
            tris[k + 3] = b; tris[k + 4] = c; tris[k + 5] = d;
        }

        mesh.Clear();
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;

        var col = GetComponent<MeshCollider>();
        if (col != null) col.sharedMesh = mesh;
    }
}
