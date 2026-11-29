using UnityEngine;

/// <summary>
/// 레일 양쪽 가장자리의 낮은 난간(가드) 메쉬를 스플라인에서 생성.
/// 회전초밥 레일의 스테인리스 테두리 역할 — 레일을 넓혀도 "초밥 레일"로 읽히게 하고,
/// 초밥이 부딪히는 경계를 눈으로 보여 준다.
/// 안쪽 면은 초밥이 멈추는 위치(레일 반폭)에 맞춘다.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class RailEdgeMesh : MonoBehaviour
{
    [SerializeField] RailPath rail;
    [SerializeField, Min(8)] int segments = 128;
    [Tooltip("난간 높이 (m)")]
    [SerializeField] float height = 0.18f;
    [Tooltip("난간 두께 (m)")]
    [SerializeField] float thickness = 0.12f;
    [Tooltip("레일 표면 기준 바닥 높이 보정")]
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
        if (rail == null) rail = GetComponentInParent<RailPath>();
        if (rail == null || rail.Container == null || rail.Container.Spline == null) return;
        rail.InvalidateLength();

        if (mesh == null) { mesh = new Mesh { name = "RailEdges" }; mesh.hideFlags = HideFlags.DontSave; }

        var verts = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();
        Transform tr = transform;
        float inner = rail.HalfWidth;

        for (int side = -1; side <= 1; side += 2)
        {
            // 안쪽 면 / 윗면 / 바깥 면
            AddStrip(verts, tris, tr, side, inner, inner, 0f, height, -side);          // 안쪽 수직면 (레일 중앙을 향함)
            AddStrip(verts, tris, tr, side, inner, inner + thickness, height, height, 0); // 윗면
            AddStrip(verts, tris, tr, side, inner + thickness, inner + thickness, height, 0f, side); // 바깥 수직면
        }

        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    /// <param name="normalSide">원하는 면 방향: 0 = 위, ±1 = 오른쪽 벡터 방향 기준</param>
    void AddStrip(System.Collections.Generic.List<Vector3> verts, System.Collections.Generic.List<int> tris,
                  Transform tr, int side, float offA, float offB, float hA, float hB, int normalSide)
    {
        int start = verts.Count;
        // 면이 바라봐야 할 방향은 레일을 따라 계속 바뀌므로 구간마다 따로 계산
        var desired = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float p = (float)i / segments;
            rail.EvaluateUnclamped(p, 0f, out var c, out _, out var up, out var right);
            c -= up * surfaceDrop;
            verts.Add(tr.InverseTransformPoint(c + right * (side * offA) + up * hA));
            verts.Add(tr.InverseTransformPoint(c + right * (side * offB) + up * hB));
            desired[i] = tr.InverseTransformDirection(normalSide == 0 ? up : right * normalSide);
        }

        for (int i = 0; i < segments; i++)
        {
            int a = start + i * 2, b = a + 1, c = a + 2, d = a + 3;
            Vector3 n = Vector3.Cross(verts[c] - verts[a], verts[b] - verts[a]);
            bool flip = Vector3.Dot(n, desired[i] + desired[i + 1]) < 0f;
            if (!flip) { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
            else       { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
        }
    }
}
