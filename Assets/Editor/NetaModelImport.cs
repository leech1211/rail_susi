using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 고품질 네타 모델(Tripo H3.1) 가져오기 + 확인 캡처 — 아부리에서 확정한 절차를 상태 이름만 바꿔 재사용한다.
/// (개발 일지 「📐 고품질 모델 제작 · 가져오기 절차」 4·5·7단계)
///
/// 준비: GLB를 Assets/Art/Models/Sushi/SalmonNeta_{State}.glb 에 두고
///       python Tools/glb_extract.py <glb> Assets/Art/Textures/Sushi/T_SalmonNeta_{State}
/// 배치: Unity.exe -batchmode -projectPath . -executeMethod CookedNetaCapture.RunBatchNetaModel -netaState Smoked
/// 결과: 머티리얼 Assets/Materials/M_SalmonNeta_{State}.mat
///       Docs/DevLog/images/model_{state}_asis.png (왼쪽 GLB 원본 머티리얼 / 오른쪽 M_* — 같아야 함)
///       model_{state}_test.png (생 / 아부리 / 새 상태, 초밥 위) · model_{state}_side.png
/// </summary>
public static partial class CookedNetaCapture
{
    const string ModelDir = "Assets/Art/Models/Sushi";
    const string TexDir = "Assets/Art/Textures/Sushi";
    const string MatDir = "Assets/Materials";

    public static void RunBatchNetaModel()
    {
        int code = 0;
        try
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-netaState");
            if (i < 0 || i + 1 >= args.Length) throw new System.Exception("-netaState <State> 필요 (예: Smoked)");
            CaptureNetaModel(args[i + 1]);
        }
        catch (System.Exception e) { Debug.LogException(e); code = 1; }
        EditorApplication.Exit(code);
    }

    /// <summary>
    /// GLB 머티리얼을 그대로 복사하고 텍스처만 1024 추출본으로 교체한 M_*를 만든다 (값·셰이더는 그대로).
    /// 텍스처: Color = sRGB, MetalRough·Normal = 선형 Default (glTFast 셰이더는 Unity NormalMap 형식을 쓰지 않음).
    /// </summary>
    public static Material EnsureNetaModelMaterial(string glbPath, string texPrefix, string matPath)
    {
        string color = FindTex(texPrefix + "_Color"), mr = FindTex(texPrefix + "_MetalRough"), normal = FindTex(texPrefix + "_Normal");
        SetTextureImport(color, false);
        if (mr != null) SetTextureImport(mr, false, linear: true);
        if (normal != null) SetTextureImport(normal, false, linear: true);

        Material imported = null;
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(glbPath))
            if (o is Material m) imported = m;
        if (imported == null) throw new System.Exception("GLB 머티리얼을 찾지 못함: " + glbPath);

        var mat = new Material(imported) { name = Path.GetFileNameWithoutExtension(matPath) };
        mat.SetTexture("baseColorTexture", AssetDatabase.LoadAssetAtPath<Texture2D>(color));
        if (mr != null) mat.SetTexture("metallicRoughnessTexture", AssetDatabase.LoadAssetAtPath<Texture2D>(mr));
        if (normal != null) mat.SetTexture("normalTexture", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
        var existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (existing == null) AssetDatabase.CreateAsset(mat, matPath);
        else { existing.shader = mat.shader; existing.CopyPropertiesFromMaterial(mat); existing.shaderKeywords = mat.shaderKeywords; mat = existing; }
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static string FindTex(string pathNoExt)
    {
        foreach (var ext in new[] { ".jpg", ".png" })
            if (File.Exists(pathNoExt + ext)) return pathNoExt + ext;
        return null;
    }

    public static void CaptureNetaModel(string state)
    {
        string glb = $"{ModelDir}/SalmonNeta_{state}.glb";
        string texPrefix = $"{TexDir}/T_SalmonNeta_{state}";
        string matPath = $"{MatDir}/M_SalmonNeta_{state}.mat";
        string tag = state.ToLowerInvariant();
        ShaderUtil.allowAsyncCompilation = false;

        // 텍스처 설정·머티리얼을 먼저 만들고(재가져오기 완료) 새 씬을 연다
        var mat = EnsureNetaModelMaterial(glb, texPrefix, matPath);
        AssetDatabase.Refresh();

        // 1) 원본 그대로 비교: 왼쪽 GLB 원본 머티리얼 / 오른쪽 M_*
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
        var orig = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        orig.transform.position = new Vector3(-0.6f, 0f, 0f);
        var mine = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        mine.transform.position = new Vector3(0.6f, 0f, 0f);
        foreach (var r in mine.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
        SetupLighting();
        Directory.CreateDirectory(OutDir);
        Shoot(new Vector3(0f, 2.8f, -0.7f), Vector3.zero, 35f, 1400, 600, Path.Combine(OutDir, $"model_{tag}_asis.png"));
        Shoot(new Vector3(0.25f, 0.7f, -2.6f), Vector3.zero, 35f, 1400, 600, Path.Combine(OutDir, $"model_{tag}_asis_front.png"));

        // 2) 초밥 위: 생 / 아부리 / 새 상태 (모두 비율 유지)
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        var catalog = AssetDatabase.LoadAssetAtPath<SushiCatalog>(CatalogPath);
        var raw = catalog.Find(SushiCatalog.Slot.Core, "salmon");
        var parts = new[]
        {
            new SushiCatalog.Part { id = "raw", mesh = raw.mesh, material = raw.material, modelYaw = raw.modelYaw },
            new SushiCatalog.Part { id = "aburi", mesh = LoadMesh(AburiModelPath), material = AssetDatabase.LoadAssetAtPath<Material>(AburiModelMatPath), modelYaw = raw.modelYaw, keepProportions = true },
            new SushiCatalog.Part { id = tag, mesh = LoadMesh(glb), material = mat, modelYaw = raw.modelYaw, keepProportions = true },
        };
        SetupLighting();
        var plateMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        plateMat.SetColor("_BaseColor", new Color(0.93f, 0.92f, 0.9f));
        const float spacing = 0.95f;
        for (int k = 0; k < parts.Length; k++)
            MakeSushi(catalog, parts[k], new Vector3((k - 1) * spacing, 0f, 0f), plateMat);
        Shoot(new Vector3(0f, 1.55f, -2.05f), new Vector3(0f, 0.12f, 0.05f), 27f, 1800, 720, Path.Combine(OutDir, $"model_{tag}_test.png"));
        Shoot(new Vector3(spacing + 1.3f, 0.35f, 0f), new Vector3(spacing, 0.05f, 0f), 30f, 1200, 700, Path.Combine(OutDir, $"model_{tag}_side.png"));
        Debug.Log($"[NetaModel] {state} 완료 bounds={parts[2].mesh.bounds.size}");
    }
}
