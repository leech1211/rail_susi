using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 조리 상태 머티리얼 시험 캡처 (디자인 문서 2.5 「조리 상태 = 머티리얼 변형」, 0크레딧).
/// 빈 씬에 생 / 아부리 약 / 아부리 연어 초밥을 나란히 놓고 찍어 Docs/DevLog/images/에 PNG로 저장한다.
/// 메뉴: Tools/Sushi/Capture Cooked Neta Test — 배치 모드: -executeMethod CookedNetaCapture.RunBatch
/// 아부리 머티리얼(M_SalmonNeta_Aburi)이 없으면 생 네타 텍스처로 만들어 저장한다.
/// </summary>
public static partial class CookedNetaCapture
{
    const string CatalogPath = "Assets/Data/Customize/SushiCatalog.asset";
    const string AburiMatPath = "Assets/Materials/M_SalmonNeta_AburiShaderTest.mat";
    const string RawTexPath = "Assets/Art/Textures/Sushi/T_SalmonNeta_Raw_Color.png";
    const string OutDir = "Docs/DevLog/images";

    // 아부리 네타 모델 (Tripo H3.1 텍스처·형태 고품질, 18크레딧)
    const string AburiModelPath = "Assets/Art/Models/Sushi/SalmonNeta_Aburi.glb";
    const string AburiColorPath = "Assets/Art/Textures/Sushi/T_SalmonNeta_Aburi_Color.jpg";
    const string AburiMetalRoughPath = "Assets/Art/Textures/Sushi/T_SalmonNeta_Aburi_MetalRough.jpg";
    const string AburiNormalPath = "Assets/Art/Textures/Sushi/T_SalmonNeta_Aburi_Normal.png";
    const string AburiModelMatPath = "Assets/Materials/M_SalmonNeta_Aburi.mat";

    public static void RunBatch()
    {
        int code = 0;
        try { Capture(); }
        catch (System.Exception e) { Debug.LogException(e); code = 1; }
        EditorApplication.Exit(code);
    }

    public static void RunBatchAburiModel()
    {
        int code = 0;
        try { CaptureAburiModel(); }
        catch (System.Exception e) { Debug.LogException(e); code = 1; }
        EditorApplication.Exit(code);
    }

    /// <summary>
    /// 아부리 네타 모델 비교: 지금 생 연어 / 아부리(상자에 늘려 맞춤 — 이전 방식) / 아부리(비율 유지 keepProportions).
    /// 아부리 텍스처 가져오기 설정(1024, 노멀맵)과 머티리얼(M_SalmonNeta_Aburi)도 여기서 만든다.
    /// </summary>
    public static void CaptureAburiModel()
    {
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var catalog = AssetDatabase.LoadAssetAtPath<SushiCatalog>(CatalogPath);
        var raw = catalog.Find(SushiCatalog.Slot.Core, "salmon");
        var aburiMesh = LoadMesh(AburiModelPath);
        var aburiMat = EnsureAburiModelMaterial(raw.material);

        SetupLighting();
        var plateMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        plateMat.SetColor("_BaseColor", new Color(0.93f, 0.92f, 0.9f));

        var parts = new[]
        {
            new SushiCatalog.Part { id = "raw_current", mesh = raw.mesh, material = raw.material, modelYaw = raw.modelYaw },
            new SushiCatalog.Part { id = "aburi_boxfit", mesh = aburiMesh, material = aburiMat, modelYaw = raw.modelYaw },
            new SushiCatalog.Part { id = "aburi_keep", mesh = aburiMesh, material = aburiMat, modelYaw = raw.modelYaw, keepProportions = true },
        };
        const float spacing = 0.95f;
        for (int k = 0; k < parts.Length; k++)
            MakeSushi(catalog, parts[k], new Vector3((k - 1) * spacing, 0f, 0f), plateMat);

        Directory.CreateDirectory(OutDir);
        Shoot(new Vector3(0f, 1.55f, -2.05f), new Vector3(0f, 0.12f, 0.05f), 27f, 1800, 720, Path.Combine(OutDir, "model_aburi_test.png"));
        Shoot(new Vector3(spacing + 0.55f, 0.75f, -0.75f), new Vector3(spacing, 0.2f, 0f), 30f, 1200, 900, Path.Combine(OutDir, "model_aburi_closeup.png"));
        // 옆에서 (두께·밥 덮는 모양 확인)
        Shoot(new Vector3(spacing + 1.3f, 0.35f, 0f), new Vector3(spacing, 0.05f, 0f), 30f, 1200, 700, Path.Combine(OutDir, "model_aburi_side.png"));
        Debug.Log($"[CookedNetaCapture] 아부리 모델 bounds={aburiMesh.bounds.size} 완료");
    }

    public static void RunBatchAburiAsIs()
    {
        int code = 0;
        try { CaptureAburiAsIs(); }
        catch (System.Exception e) { Debug.LogException(e); code = 1; }
        EditorApplication.Exit(code);
    }

    /// <summary>GLB를 손대지 않고(가져온 그대로의 머티리얼 · 비율) 놓고 찍는다 — Higgsfield 미리보기와 비교용.</summary>
    public static void CaptureAburiAsIs()
    {
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AburiModelPath);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.position = new Vector3(-0.6f, 0f, 0f);
        // 같은 원본 메쉬에 추출 텍스처 머티리얼(M_SalmonNeta_Aburi)을 입힌 것 — 머티리얼 차이만 비교
        var mine = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        mine.transform.position = new Vector3(0.6f, 0f, 0f);
        var myMat = EnsureAburiModelMaterial(null);
        foreach (var r in mine.GetComponentsInChildren<Renderer>()) r.sharedMaterial = myMat;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
            foreach (var m in r.sharedMaterials)
                Debug.Log($"[CookedNetaCapture] as-is material {m.name} shader={m.shader.name}");
        SetupLighting();
        Directory.CreateDirectory(OutDir);
        Shoot(new Vector3(0.25f, 0.7f, -2.6f), new Vector3(0f, 0f, 0f), 35f, 1400, 600, Path.Combine(OutDir, "model_aburi_asis_front.png"));
        Shoot(new Vector3(0f, 2.8f, -0.7f), new Vector3(0f, 0f, 0f), 35f, 1400, 600, Path.Combine(OutDir, "model_aburi_asis_top.png"));
        Debug.Log("[CookedNetaCapture] as-is 완료");
    }

    static Mesh LoadMesh(string path)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is Mesh m) return m;
        throw new System.Exception("메쉬를 찾지 못함: " + path);
    }

    static void SetTextureImport(string path, bool normal, bool linear = false)
    {
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.sRGBTexture = !linear;   // 금속·거칠기 같은 데이터 텍스처는 선형
        imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.maxTextureSize = 1024;   // 소품 512보다 크게: 흰 줄·그을음이 흐려지지 않게 (CLAUDE.md 큰 오브젝트 기준)
        imp.textureCompression = TextureImporterCompression.Compressed;
        imp.SaveAndReimport();
    }

    /// <summary>
    /// GLB에서 가져온 머티리얼을 그대로 복사하고 텍스처만 추출본(1024)으로 바꾼다 → Higgsfield 미리보기와 같은 모습.
    /// (GLB 내장 4096 텍스처를 쓰지 않아 웹 빌드가 커지지 않음)
    /// </summary>
    static Material EnsureAburiModelMaterial(Material unused)
    {
        // glTFast 셰이더는 노멀맵·ORM을 일반 텍스처(선형 RGB)로 읽는다 → Unity 노멀맵 형식(DXT5nm)으로 가져오면 얼룩이 생김
        SetTextureImport(AburiColorPath, false);
        SetTextureImport(AburiMetalRoughPath, false, linear: true);
        SetTextureImport(AburiNormalPath, false, linear: true);
        Material imported = null;
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AburiModelPath))
            if (o is Material m) imported = m;
        var mat = new Material(imported) { name = "M_SalmonNeta_Aburi" };
        mat.SetTexture("baseColorTexture", AssetDatabase.LoadAssetAtPath<Texture2D>(AburiColorPath));
        mat.SetTexture("metallicRoughnessTexture", AssetDatabase.LoadAssetAtPath<Texture2D>(AburiMetalRoughPath));
        mat.SetTexture("normalTexture", AssetDatabase.LoadAssetAtPath<Texture2D>(AburiNormalPath));
        var existing = AssetDatabase.LoadAssetAtPath<Material>(AburiModelMatPath);
        if (existing == null) AssetDatabase.CreateAsset(mat, AburiModelMatPath);
        else { existing.shader = mat.shader; existing.CopyPropertiesFromMaterial(mat); existing.shaderKeywords = mat.shaderKeywords; mat = existing; }
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    /// <summary>에디터 메뉴: 열린 씬을 저장할지 묻고, 캡처 후 원래 씬을 다시 연다.</summary>
    [MenuItem("Tools/Sushi/Capture Cooked Neta Test")]
    public static void CaptureFromMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Capture Cooked Neta Test", "플레이 모드를 끈 뒤 다시 실행해 주세요.", "확인");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string prevScene = EditorSceneManager.GetActiveScene().path;
        try { Capture(); }
        finally
        {
            if (!string.IsNullOrEmpty(prevScene)) EditorSceneManager.OpenScene(prevScene);
        }
        EditorUtility.RevealInFinder(Path.Combine(OutDir, "cook_aburi_test.png"));
    }

    public static void Capture()
    {
        ShaderUtil.allowAsyncCompilation = false;   // 셰이더 컴파일 전의 하늘색 대체 화면이 찍히지 않게
        // 새 씬을 먼저 연다: 단일 씬 열기는 씬에서 참조하지 않는 에셋을 내리므로, 먼저 불러 둔 카탈로그가 사라진다
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var catalog = AssetDatabase.LoadAssetAtPath<SushiCatalog>(CatalogPath);
        var raw = catalog.Find(SushiCatalog.Slot.Core, "salmon");
        if (raw == null || raw.mesh == null) throw new System.Exception("연어 네타 모델을 카탈로그에서 찾지 못함");

        var aburiMat = EnsureAburiMaterial();
        // 같은 셰이더로 익히지 않은 생 연어 (기준 그림에 맞춘 생 표현 — 지금 쓰는 glTF 머티리얼과 비교용)
        var newRawMat = new Material(aburiMat) { name = "Raw_NetaCooked" };
        newRawMat.SetFloat("_Cook", 0f);

        SetupLighting();

        var plateMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        plateMat.SetColor("_BaseColor", new Color(0.93f, 0.92f, 0.9f));

        var variants = new (string label, Material mat)[] { ("raw_current", raw.material), ("raw_new", newRawMat), ("aburi", aburiMat) };
        const float spacing = 0.95f;
        for (int k = 0; k < variants.Length; k++)
        {
            var part = new SushiCatalog.Part { id = "salmon_" + variants[k].label, mesh = raw.mesh, material = variants[k].mat, modelYaw = raw.modelYaw };
            MakeSushi(catalog, part, new Vector3((k - 1) * spacing, 0f, 0f), plateMat);
        }

        Directory.CreateDirectory(OutDir);
        // 전체 비교: 살짝 앞·위에서 (3인칭 카메라처럼 윗면이 잘 보이게)
        Shoot(new Vector3(0f, 1.55f, -2.05f), new Vector3(0f, 0.12f, 0.05f), 27f, 1800, 720, Path.Combine(OutDir, "cook_aburi_test.png"));
        // 아부리 가까이
        Shoot(new Vector3(spacing + 0.55f, 0.75f, -0.75f), new Vector3(spacing, 0.2f, 0f), 30f, 1200, 900, Path.Combine(OutDir, "cook_aburi_closeup.png"));
        Debug.Log("[CookedNetaCapture] 완료");
    }

    static Material EnsureAburiMaterial()
    {
        var shader = Shader.Find("Sushi/NetaCooked");
        if (shader == null) throw new System.Exception("Sushi/NetaCooked 셰이더를 찾지 못함");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(AburiMatPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "M_SalmonNeta_AburiShaderTest" };
            AssetDatabase.CreateAsset(mat, AburiMatPath);
        }
        mat.shader = shader;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(RawTexPath));
        mat.SetFloat("_Cook", 1f);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static void SetupLighting()
    {
        var lightGo = new GameObject("Sun");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.25f;
        light.color = new Color(1f, 0.97f, 0.92f);
        light.shadows = LightShadows.Soft;
        lightGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.64f, 0.7f);
        RenderSettings.ambientEquatorColor = new Color(0.5f, 0.5f, 0.52f);
        RenderSettings.ambientGroundColor = new Color(0.32f, 0.3f, 0.28f);
        DynamicGI.UpdateEnvironment();
    }

    static void MakeSushi(SushiCatalog catalog, SushiCatalog.Part core, Vector3 pos, Material plateMat)
    {
        var plate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        plate.name = "Plate";
        plate.transform.position = pos + new Vector3(0f, -0.26f, 0f);
        plate.transform.localScale = new Vector3(0.88f, 0.012f, 0.88f);
        plate.GetComponent<MeshRenderer>().sharedMaterial = plateMat;

        var root = new GameObject("Sushi_" + core.id);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0f, 25f, 0f);
        var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
        visual.name = "Visual";
        Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.transform.SetParent(root.transform, false);
        visual.transform.localScale = new Vector3(0.6f, 0.5f, 0.8f);   // AISushi 프리팹과 같은 크기

        var app = root.AddComponent<SushiAppearance>();
        // 꾸미기 저장값을 따라가지 않고 지정한 부품만 쓰도록 private 직렬화 필드를 직접 채운다
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(SushiAppearance).GetField("catalog", F).SetValue(app, catalog);
        typeof(SushiAppearance).GetField("visual", F).SetValue(app, visual.transform);
        typeof(SushiAppearance).GetField("followPlayerLoadout", F).SetValue(app, false);
        app.Build(core, null, null);
        Debug.Log($"[CookedNetaCapture] {core.id}: catalog={(app.Catalog != null)} visualRenderer={visual.GetComponent<MeshRenderer>().enabled} children={visual.transform.childCount}");
    }

    static void Shoot(Vector3 camPos, Vector3 lookAt, float fov, int w, int h, string path)
    {
        var camGo = new GameObject("CaptureCam");
        var cam = camGo.AddComponent<Camera>();
        cam.transform.position = camPos;
        cam.transform.LookAt(lookAt);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.78f, 0.8f, 0.83f);

        var rt = new RenderTexture(w, h, 24) { antiAliasing = 8 };
        cam.targetTexture = rt;
        cam.Render();   // 첫 장은 셰이더·그림자 준비용
        cam.Render();

        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(path, tex.EncodeToPNG());

        cam.targetTexture = null;
        rt.Release();
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(camGo);
        Debug.Log("[CookedNetaCapture] 저장: " + path);
    }
}
