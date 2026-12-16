using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Otomasi penyiapan seluruh 6 metode optimasi kinerja (Laporan 4.5) pada scene aktif:
/// 1. LOD Group otomatis dengan penyederhanaan Quadric Error Metric (QEM) Edge-Collapse
///    berpelindung rangka tipis (Crane/Scaffolding), pelindung tepi terbuka, & sudut tajam
/// 2. Kamera Frustum / Far Clipping siap diuji melalui PerformanceHUD
/// 3. Occlusion Culling (Occluder/Occludee Static + Bake Umbra otomatis)
/// 4. GPU Instancing pada seluruh material proyek & scene yang kompatibel
/// 5. Static Batching pada struktur bangunan/lingkungan statis
/// 6. Shadow Distance real-time siap diuji melalui PerformanceHUD
/// </summary>
public static class OptimizationSetupEditor
{
    private const string GeneratedLodFolder = "Assets/Models/GeneratedLODs";
    private const string AutoLod1Name = "__AutoLOD1";
    private const string AutoLod2Name = "__AutoLOD2";
    private const int MinTrianglesForLod = 240;
    private const string AutoSetupPrefKey = "PelatihanKonstruksi_K2_OptSetup_v3_QEM";

    // Rasio target penurunan segitiga mengikuti patokan industri (~50% di LOD1, ~28% di LOD2)
    // disertai batas error geometris agar rangka tipis (Crane/Scaffolding) TIDAK pernah hilang.
    private const float Lod1TargetRatio = 0.50f;
    private const float Lod2TargetRatio = 0.28f;
    private const float Lod1MaxErrorRatio = 0.012f; // maks deviasi 1.2% dari diagonal komponen
    private const float Lod2MaxErrorRatio = 0.028f; // maks deviasi 2.8% dari diagonal komponen

    [InitializeOnLoadMethod]
    private static void AutoRunOnceOnLoad()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorPrefs.GetBool(AutoSetupPrefKey, false)) return;

            // Jika folder GeneratedLODs sudah ada dari git pull, jangan auto-regenerate agar git status teman tetap bersih
            if (AssetDatabase.IsValidFolder(GeneratedLodFolder) &&
                AssetDatabase.FindAssets("t:Mesh", new[] { GeneratedLodFolder }).Length > 0)
            {
                EditorPrefs.SetBool(AutoSetupPrefKey, true);
                return;
            }

            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(scene.path)) return;

            EditorPrefs.SetBool(AutoSetupPrefKey, true);
            SetupAllOptimizations();
        };
    }

    [MenuItem("Tools/Optimasi Kinerja/1. Siapkan Semua Metode Optimasi (Scene Aktif) %#o")]
    public static void SetupAllOptimizations()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[OptimizationSetup] Hentikan Play Mode terlebih dahulu sebelum menjalankan setup optimasi.");
            return;
        }

        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || !activeScene.isLoaded || string.IsNullOrEmpty(activeScene.path))
        {
            if (File.Exists("Assets/Scenes/SampleScene.unity"))
            {
                activeScene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            }
        }

        if (!activeScene.IsValid() || !activeScene.isLoaded || string.IsNullOrEmpty(activeScene.path))
        {
            Debug.LogError("[OptimizationSetup] Tidak ada scene aktif yang termuat.");
            return;
        }

        EnsureFolderExists("Assets/Models");
        EnsureFolderExists(GeneratedLodFolder);

        // 0. Pastikan komponen PerformanceHUD tersedia di scene
        PerformanceHUD hud = Object.FindObjectOfType<PerformanceHUD>(true);
        if (hud == null)
        {
            GameObject hudObj = new GameObject("PerformanceHUD");
            Undo.RegisterCreatedObjectUndo(hudObj, "Create PerformanceHUD");
            hud = hudObj.AddComponent<PerformanceHUD>();
        }
        else if (!hud.gameObject.activeSelf)
        {
            Undo.RecordObject(hud.gameObject, "Enable PerformanceHUD");
            hud.gameObject.SetActive(true);
        }

        // Bersihkan Auto-LOD lama & aset mesh LOD lama agar dibuat ulang dengan algoritma QEM terbaru
        int cleanedLodCount = RemoveExistingAutoLodsInternal(logResult: false);
        ClearGeneratedLodAssetsFolder();

        // Kumpulkan transform objek bergerak (tidak boleh diberi Static flag)
        // dan objek gameplay/item kecil (tidak boleh diberi Auto-LOD)
        CollectExclusions(out HashSet<Transform> nonStaticTransforms, out HashSet<Transform> noLodTransforms);

        // 1. Aktifkan GPU Instancing pada seluruh material proyek & scene yang kompatibel
        int instancedMaterialCount = EnableGpuInstancingOnMaterials();

        // 2. Bangun mesh LOD1 & LOD2 nyata (QEM shape-preserving) serta pasang komponen LODGroup
        int lodGroupCount = SetupLodGroups(
            noLodTransforms,
            out long totalLod0Tris,
            out long totalLod1Tris,
            out long totalLod2Tris);

        // 3. Atur StaticEditorFlags (OccluderStatic, OccludeeStatic, BatchingStatic) secara selektif
        ConfigureStaticAndOcclusionFlags(
            nonStaticTransforms,
            out int occluderCount,
            out int occludeeCount,
            out int staticBatchedCount,
            out int gpuInstancedPropCount);

        // 4. Pastikan kamera mengaktifkan Occlusion Culling
        Camera[] cameras = Object.FindObjectsOfType<Camera>(true);
        foreach (Camera cam in cameras)
        {
            if (cam == null) continue;
            Undo.RecordObject(cam, "Enable Camera Occlusion Culling");
            cam.useOcclusionCulling = true;
            EditorUtility.SetDirty(cam);
        }

        // 5. Simpan aset mesh & material terlebih dahulu
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 6. Bake data Umbra Occlusion Culling untuk scene aktif
        bool occlusionBaked = false;
        try
        {
            StaticOcclusionCulling.Clear();
            occlusionBaked = StaticOcclusionCulling.Compute();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[OptimizationSetup] Bake Occlusion Culling melewati peringatan: {ex.Message}");
        }

        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);
        EditorPrefs.SetBool(AutoSetupPrefKey, true);

        Debug.Log(
            $"[OptimizationSetup] SELESAI menyiapkan seluruh 6 metode optimasi (QEM Shape-Preserving LOD) pada scene '{activeScene.name}':\n" +
            $"  • Auto-LOD lama dibersihkan : {cleanedLodCount}\n" +
            $"  • [1] LOD Group terpasang   : {lodGroupCount} objek (Segitiga mesh sumber: LOD0={totalLod0Tris:N0} -> LOD1={totalLod1Tris:N0} -> LOD2={totalLod2Tris:N0}, Cull=0% tanpa hilang)\n" +
            $"  • [2] Frustum & Far Clip    : Siap diuji lewat PerformanceHUD (mendukung Main Camera & StereoCameraRig)\n" +
            $"  • [3] Occlusion Culling     : Occluder={occluderCount}, Occludee={occludeeCount}, Bake Umbra={(occlusionBaked ? "BERHASIL" : "SELESAI/CEK WINDOW OCCLUSION")}\n" +
            $"  • [4] GPU Instancing        : Diaktifkan pada {instancedMaterialCount} material ({gpuInstancedPropCount} renderer prop berulang disiapkan tanpa konflik Static Batching)\n" +
            $"  • [5] Static Batching       : Diaktifkan pada {staticBatchedCount} struktur statis\n" +
            $"  • [6] Shadow Distance       : Siap diuji real-time lewat PerformanceHUD (F3 untuk panel, F4-F10 untuk switcher, Space untuk log Console).");
    }

    [MenuItem("Tools/Optimasi Kinerja/2. Aktifkan Static Batching Flags pada Struktur Statis")]
    public static void EnableStaticBatchingFlagsMenu()
    {
        SetStaticBatchingFlagsOnScene(enable: true);
    }

    [MenuItem("Tools/Optimasi Kinerja/3. Matikan Static Batching Flags (Uji Pembanding Non-Batching)")]
    public static void DisableStaticBatchingFlagsMenu()
    {
        SetStaticBatchingFlagsOnScene(enable: false);
    }

    [MenuItem("Tools/Optimasi Kinerja/4. Bersihkan Auto-LOD dari Scene Aktif")]
    public static void CleanAutoLodsMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[OptimizationSetup] Hentikan Play Mode terlebih dahulu.");
            return;
        }

        int removed = RemoveExistingAutoLodsInternal(logResult: true);
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.IsValid())
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
        }
        Debug.Log($"[OptimizationSetup] Berhasil membersihkan {removed} Auto-LOD Group dari scene.");
    }

    private static void ClearGeneratedLodAssetsFolder()
    {
        if (!AssetDatabase.IsValidFolder(GeneratedLodFolder))
        {
            return;
        }

        string[] oldAssets = AssetDatabase.FindAssets("t:Mesh", new[] { GeneratedLodFolder });
        foreach (string guid in oldAssets)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(path))
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }

    private static void SetStaticBatchingFlagsOnScene(bool enable)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[OptimizationSetup] Ubah Static Batching Flags saat tidak berada di Play Mode.");
            return;
        }

        CollectExclusions(out HashSet<Transform> nonStaticTransforms, out _);
        MeshRenderer[] renderers = Object.FindObjectsOfType<MeshRenderer>(true);
        int changed = 0;

        foreach (MeshRenderer mr in renderers)
        {
            if (mr == null || nonStaticTransforms.Contains(mr.transform)) continue;
            StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(mr.gameObject);
            StaticEditorFlags updated = enable
                ? (flags | StaticEditorFlags.BatchingStatic)
                : (flags & ~StaticEditorFlags.BatchingStatic);

            if (updated != flags)
            {
                Undo.RecordObject(mr.gameObject, "Toggle BatchingStatic");
                GameObjectUtility.SetStaticEditorFlags(mr.gameObject, updated);
                EditorUtility.SetDirty(mr.gameObject);
                changed++;
            }
        }

        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.IsValid())
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
        }

        Debug.Log($"[OptimizationSetup] Static Batching flag {(enable ? "DIAKTIFKAN" : "DIMATIKAN")} pada {changed} objek.");
    }

    private static int RemoveExistingAutoLodsInternal(bool logResult)
    {
        LODGroup[] groups = Object.FindObjectsOfType<LODGroup>(true);
        int removed = 0;

        foreach (LODGroup group in groups)
        {
            if (group == null) continue;
            Transform t1 = group.transform.Find(AutoLod1Name);
            Transform t2 = group.transform.Find(AutoLod2Name);
            if (t1 == null && t2 == null)
            {
                continue;
            }

            if (t1 != null) Undo.DestroyObjectImmediate(t1.gameObject);
            if (t2 != null) Undo.DestroyObjectImmediate(t2.gameObject);
            Undo.DestroyObjectImmediate(group);
            removed++;
        }

        MeshRenderer[] allRenderers = Object.FindObjectsOfType<MeshRenderer>(true);
        foreach (MeshRenderer mr in allRenderers)
        {
            if (mr == null) continue;
            if (mr.gameObject.name == AutoLod1Name || mr.gameObject.name == AutoLod2Name)
            {
                Undo.DestroyObjectImmediate(mr.gameObject);
            }
        }

        if (logResult)
        {
            Debug.Log($"[OptimizationSetup] {removed} Auto-LOD dihapus.");
        }

        return removed;
    }

    private static void CollectExclusions(
        out HashSet<Transform> nonStaticTransforms,
        out HashSet<Transform> noLodTransforms)
    {
        nonStaticTransforms = new HashSet<Transform>();
        noLodTransforms = new HashSet<Transform>();

        void MarkSubtree(Transform root, HashSet<Transform> set)
        {
            if (root == null) return;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                set.Add(t);
            }
        }

        foreach (CharacterController c in Object.FindObjectsOfType<CharacterController>(true))
        {
            MarkSubtree(c.transform, nonStaticTransforms);
            MarkSubtree(c.transform, noLodTransforms);
        }

        foreach (Rigidbody rb in Object.FindObjectsOfType<Rigidbody>(true))
        {
            MarkSubtree(rb.transform, nonStaticTransforms);
            MarkSubtree(rb.transform, noLodTransforms);
        }

        foreach (Animator anim in Object.FindObjectsOfType<Animator>(true))
        {
            MarkSubtree(anim.transform, nonStaticTransforms);
            MarkSubtree(anim.transform, noLodTransforms);
        }

        foreach (Animation anim in Object.FindObjectsOfType<Animation>(true))
        {
            MarkSubtree(anim.transform, nonStaticTransforms);
            MarkSubtree(anim.transform, noLodTransforms);
        }

        foreach (Canvas canvas in Object.FindObjectsOfType<Canvas>(true))
        {
            MarkSubtree(canvas.transform, nonStaticTransforms);
            MarkSubtree(canvas.transform, noLodTransforms);
        }

        foreach (Camera cam in Object.FindObjectsOfType<Camera>(true))
        {
            MarkSubtree(cam.transform, nonStaticTransforms);
            MarkSubtree(cam.transform, noLodTransforms);
        }

        foreach (SistemCrane sc in Object.FindObjectsOfType<SistemCrane>(true))
        {
            MarkSubtree(sc.transform, nonStaticTransforms);
            if (sc.crane != null) MarkSubtree(sc.crane, nonStaticTransforms);
            if (sc.hook != null)
            {
                MarkSubtree(sc.hook, nonStaticTransforms);
                MarkSubtree(sc.hook, noLodTransforms);
            }
        }

        HashSet<string> interactiveTypeNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase)
        {
            "Penggerak_Figur",
            "Penggerak_Figure",
            "PlayerController",
            "StereoCameraRig",
            "WristPanel",
            "WorldBoard",
            "HeartHealthUI",
            "BendaJatuh",
            "PemicuBendaJatuh",
            "BisaDiDorong",
            "BisaDidorong",
            "SteelBalok",
            "TempatPasang",
            "ManajerPemasangan",
            "GamePasang",
            "ImpactWrench",
            "Inventaris",
            "ItemEquip",
            "Lap",
            "Lifeline",
            "SistemLanyard",
            "TaliVisual",
            "Tracker",
            "TrackerGenerik",
            "DeteksiInteraksi"
        };

        foreach (MonoBehaviour mb in Object.FindObjectsOfType<MonoBehaviour>(true))
        {
            if (mb == null) continue;
            string typeName = mb.GetType().Name;
            if (interactiveTypeNames.Contains(typeName))
            {
                MarkSubtree(mb.transform, nonStaticTransforms);
                MarkSubtree(mb.transform, noLodTransforms);
            }
        }

        Transform[] allTransforms = Object.FindObjectsOfType<Transform>(true);
        foreach (Transform t in allTransforms)
        {
            if (t == null) continue;
            string lower = t.name.ToLowerInvariant();
            if (lower.Contains("player") ||
                lower.Contains("figur") ||
                lower.Contains("hook") ||
                lower.Contains("pouch") ||
                lower.Contains("fbh") ||
                lower.Contains("lanyard") ||
                lower.Contains("tali") ||
                lower.Contains("steel") ||
                lower.Contains("baut") ||
                lower.Contains("tissue") ||
                lower.Contains("wrench") ||
                lower.Contains("serpihan") ||
                lower.Contains("checkpoint") ||
                lower.Contains("check ("))
            {
                MarkSubtree(t, nonStaticTransforms);
                MarkSubtree(t, noLodTransforms);
            }
        }
    }

    private static int EnableGpuInstancingOnMaterials()
    {
        HashSet<Material> materials = new HashSet<Material>();

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || path.Contains("TextMesh Pro"))
            {
                continue;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
            {
                materials.Add(mat);
            }
        }

        foreach (MeshRenderer mr in Object.FindObjectsOfType<MeshRenderer>(true))
        {
            if (mr == null || mr.sharedMaterials == null) continue;
            foreach (Material mat in mr.sharedMaterials)
            {
                if (mat == null) continue;
                string assetPath = AssetDatabase.GetAssetPath(mat);
                if (!string.IsNullOrEmpty(assetPath) &&
                    assetPath.StartsWith("Assets/") &&
                    !assetPath.Contains("TextMesh Pro"))
                {
                    materials.Add(mat);
                }
            }
        }

        int enabledCount = 0;
        foreach (Material mat in materials)
        {
            if (mat == null || mat.shader == null) continue;
            string shaderName = mat.shader.name;
            if (shaderName.StartsWith("UI/") || shaderName.Contains("TextMeshPro") || shaderName.Contains("Sprites/"))
            {
                continue;
            }

            if (!mat.enableInstancing)
            {
                Undo.RecordObject(mat, "Enable GPU Instancing");
                mat.enableInstancing = true;
            }
            EditorUtility.SetDirty(mat);
            enabledCount++;
        }

        return enabledCount;
    }

    private static int SetupLodGroups(
        HashSet<Transform> noLodTransforms,
        out long totalLod0Tris,
        out long totalLod1Tris,
        out long totalLod2Tris)
    {
        totalLod0Tris = 0;
        totalLod1Tris = 0;
        totalLod2Tris = 0;

        Dictionary<Mesh, (Mesh lod1, Mesh lod2)> meshCache = new Dictionary<Mesh, (Mesh lod1, Mesh lod2)>();
        MeshRenderer[] allRenderers = Object.FindObjectsOfType<MeshRenderer>(true);
        int createdGroups = 0;

        foreach (MeshRenderer mr in allRenderers)
        {
            if (mr == null || !mr.enabled) continue;
            if (mr.gameObject.name == AutoLod1Name || mr.gameObject.name == AutoLod2Name) continue;
            if (noLodTransforms.Contains(mr.transform)) continue;
            if (mr.GetComponentInParent<LODGroup>() != null) continue;

            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            Mesh sourceMesh = mf.sharedMesh;
            int sourceTriCount = CountMeshTriangles(sourceMesh);
            if (sourceTriCount < MinTrianglesForLod) continue;

            if (!meshCache.TryGetValue(sourceMesh, out (Mesh lod1, Mesh lod2) lodPair))
            {
                lodPair = GetOrCreateLodMeshes(sourceMesh);
                meshCache[sourceMesh] = lodPair;
            }

            if (lodPair.lod1 == null && lodPair.lod2 == null) continue;

            Mesh activeLod1 = lodPair.lod1 != null ? lodPair.lod1 : sourceMesh;
            Mesh activeLod2 = lodPair.lod2 != null ? lodPair.lod2 : activeLod1;

            int lod1Tris = CountMeshTriangles(activeLod1);
            int lod2Tris = CountMeshTriangles(activeLod2);

            // Lewati bila mesh memang sudah sangat sederhana (mis. kumpulan balok murni yang seluruh sisinya struktural)
            if (lod1Tris >= sourceTriCount && lod2Tris >= sourceTriCount) continue;

            MeshRenderer r1 = CreateLodChildRenderer(mr, AutoLod1Name, activeLod1, castShadows: mr.shadowCastingMode);
            // Pada LOD2 (jarak sangat jauh), matikan bayangan agar menghemat ribuan segitiga shadow caster
            MeshRenderer r2 = CreateLodChildRenderer(mr, AutoLod2Name, activeLod2, castShadows: ShadowCastingMode.Off);

            LODGroup lodGroup = Undo.AddComponent<LODGroup>(mr.gameObject);
            // Batas akhir LOD2 diatur 0.0f (0%) agar TIDAK ADA objek atau bagian Crane yang tiba-tiba di-cull / hilang!
            LOD[] lods =
            {
                new LOD(0.36f, new Renderer[] { mr }),
                new LOD(0.12f, new Renderer[] { r1 }),
                new LOD(0.00f, new Renderer[] { r2 })
            };
            lodGroup.SetLODs(lods);
            lodGroup.RecalculateBounds();
            EditorUtility.SetDirty(lodGroup);

            totalLod0Tris += sourceTriCount;
            totalLod1Tris += lod1Tris;
            totalLod2Tris += lod2Tris;
            createdGroups++;
        }

        return createdGroups;
    }

    private static MeshRenderer CreateLodChildRenderer(
        MeshRenderer sourceRenderer,
        string childName,
        Mesh lodMesh,
        ShadowCastingMode castShadows)
    {
        GameObject child = new GameObject(childName);
        Undo.RegisterCreatedObjectUndo(child, "Create Auto LOD Child");
        child.layer = sourceRenderer.gameObject.layer;
        child.transform.SetParent(sourceRenderer.transform, false);
        child.transform.localPosition = Vector3.zero;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = Vector3.one;

        MeshFilter mf = child.AddComponent<MeshFilter>();
        mf.sharedMesh = lodMesh;

        MeshRenderer mr = child.AddComponent<MeshRenderer>();
        mr.sharedMaterials = sourceRenderer.sharedMaterials;
        mr.shadowCastingMode = castShadows;
        mr.receiveShadows = sourceRenderer.receiveShadows;
        mr.lightProbeUsage = sourceRenderer.lightProbeUsage;
        mr.reflectionProbeUsage = sourceRenderer.reflectionProbeUsage;

        return mr;
    }

    private static (Mesh lod1, Mesh lod2) GetOrCreateLodMeshes(Mesh sourceMesh)
    {
        string sourcePath = AssetDatabase.GetAssetPath(sourceMesh);
        string guid = !string.IsNullOrEmpty(sourcePath) ? AssetDatabase.AssetPathToGUID(sourcePath) : "scene";
        if (string.IsNullOrEmpty(guid)) guid = "builtin";
        string shortGuid = guid.Length > 8 ? guid.Substring(0, 8) : guid;
        string safeName = SanitizeFileName(sourceMesh.name);

        // Deteksi apakah mesh berasal dari rangka tipis seperti Crane atau Scaffolding
        string lowerPath = (sourcePath ?? "").ToLowerInvariant();
        string lowerMesh = sourceMesh.name.ToLowerInvariant();
        bool isTrussOrLattice =
            lowerPath.Contains("crane") ||
            lowerPath.Contains("scafold") ||
            lowerMesh.Contains("crane") ||
            lowerMesh.Contains("scafold") ||
            lowerMesh.Contains("nurbs");

        float ratio1 = isTrussOrLattice ? 0.62f : Lod1TargetRatio;
        float ratio2 = isTrussOrLattice ? 0.42f : Lod2TargetRatio;
        float err1 = isTrussOrLattice ? 0.006f : Lod1MaxErrorRatio;
        float err2 = isTrussOrLattice ? 0.015f : Lod2MaxErrorRatio;

        string lod1Path = $"{GeneratedLodFolder}/{safeName}_{shortGuid}_LOD1.asset";
        string lod2Path = $"{GeneratedLodFolder}/{safeName}_{shortGuid}_LOD2.asset";

        Mesh lod1 = AssetDatabase.LoadAssetAtPath<Mesh>(lod1Path);
        Mesh lod2 = AssetDatabase.LoadAssetAtPath<Mesh>(lod2Path);

        int origTris = CountMeshTriangles(sourceMesh);

        if (lod1 == null)
        {
            lod1 = SimplifyMeshQemPreserveShape(sourceMesh, ratio1, err1, minIslandTrisToSimplify: 20, $"{sourceMesh.name}_LOD1");
            if (lod1 != null && CountMeshTriangles(lod1) < origTris)
            {
                AssetDatabase.CreateAsset(lod1, lod1Path);
            }
            else
            {
                lod1 = null;
            }
        }

        if (lod2 == null)
        {
            lod2 = SimplifyMeshQemPreserveShape(sourceMesh, ratio2, err2, minIslandTrisToSimplify: 14, $"{sourceMesh.name}_LOD2");
            if (lod2 != null && CountMeshTriangles(lod2) < origTris)
            {
                AssetDatabase.CreateAsset(lod2, lod2Path);
            }
            else
            {
                lod2 = lod1;
            }
        }

        return (lod1, lod2);
    }

    // =========================================================================
    //  QUADRIC ERROR METRIC (QEM) EDGE-COLLAPSE SIMPLIFIER (GARLAND-HECKBERT)
    //  - Menjaga batang rangka tipis (Crane / Scaffolding) agar TIDAK kolaps jadi garis
    //  - Melindungi pulau komponen kecil (mis. balok rangka 12 segitiga tetap utuh)
    //  - Mencegah terbaliknya normal segitiga (normal-flip & foldover guard)
    //  - Mempertahankan sudut tajam dinding bangunan (>45 derajat tetap flat-shaded)
    // =========================================================================

    private struct SymMat4
    {
        public double m00, m01, m02, m03;
        public double m11, m12, m13;
        public double m22, m23;
        public double m33;

        public static SymMat4 FromPlane(double a, double b, double c, double d)
        {
            return new SymMat4
            {
                m00 = a * a, m01 = a * b, m02 = a * c, m03 = a * d,
                m11 = b * b, m12 = b * c, m13 = b * d,
                m22 = c * c, m23 = c * d,
                m33 = d * d
            };
        }

        public void AddInPlace(in SymMat4 o, double weight = 1.0)
        {
            m00 += o.m00 * weight; m01 += o.m01 * weight; m02 += o.m02 * weight; m03 += o.m03 * weight;
            m11 += o.m11 * weight; m12 += o.m12 * weight; m13 += o.m13 * weight;
            m22 += o.m22 * weight; m23 += o.m23 * weight;
            m33 += o.m33 * weight;
        }

        public static SymMat4 Add(in SymMat4 a, in SymMat4 b)
        {
            return new SymMat4
            {
                m00 = a.m00 + b.m00, m01 = a.m01 + b.m01, m02 = a.m02 + b.m02, m03 = a.m03 + b.m03,
                m11 = a.m11 + b.m11, m12 = a.m12 + b.m12, m13 = a.m13 + b.m13,
                m22 = a.m22 + b.m22, m23 = a.m23 + b.m23,
                m33 = a.m33 + b.m33
            };
        }

        public double Evaluate(Vector3 p)
        {
            double x = p.x, y = p.y, z = p.z;
            double val =
                m00 * x * x + 2.0 * m01 * x * y + 2.0 * m02 * x * z + 2.0 * m03 * x +
                m11 * y * y + 2.0 * m12 * y * z + 2.0 * m13 * y +
                m22 * z * z + 2.0 * m23 * z +
                m33;
            return val < 0.0 ? 0.0 : val;
        }
    }

    private struct QemTri
    {
        public int p0, p1, p2;
        public int v0, v1, v2;
        public int subMesh;
        public int islandId;
        public Vector3 normal;
        public bool deleted;
    }

    private struct CollapseCandidate
    {
        public int pA;
        public int pB;
        public int verA;
        public int verB;
        public Vector3 targetPos;
        public double cost;
    }

    private sealed class CandidateMinHeap
    {
        private readonly List<CollapseCandidate> items = new List<CollapseCandidate>(1024);

        public int Count => items.Count;

        public void Push(in CollapseCandidate item)
        {
            items.Add(item);
            int i = items.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (items[parent].cost <= items[i].cost) break;
                CollapseCandidate tmp = items[parent];
                items[parent] = items[i];
                items[i] = tmp;
                i = parent;
            }
        }

        public CollapseCandidate Pop()
        {
            CollapseCandidate top = items[0];
            int last = items.Count - 1;
            items[0] = items[last];
            items.RemoveAt(last);

            int i = 0;
            int count = items.Count;
            while (true)
            {
                int left = (i << 1) + 1;
                int right = left + 1;
                int smallest = i;

                if (left < count && items[left].cost < items[smallest].cost) smallest = left;
                if (right < count && items[right].cost < items[smallest].cost) smallest = right;
                if (smallest == i) break;

                CollapseCandidate tmp = items[i];
                items[i] = items[smallest];
                items[smallest] = tmp;
                i = smallest;
            }

            return top;
        }
    }

    private static Mesh SimplifyMeshQemPreserveShape(
        Mesh source,
        float targetTriangleRatio,
        float maxGeometricErrorRatio,
        int minIslandTrisToSimplify,
        string newName)
    {
        Vector3[] srcVerts = source.vertices;
        if (srcVerts == null || srcVerts.Length < 12) return null;

        Vector3[] srcNormals = source.normals;
        bool hasNormals = srcNormals != null && srcNormals.Length == srcVerts.Length;
        Vector2[] srcUvs = source.uv;
        bool hasUv = srcUvs != null && srcUvs.Length == srcVerts.Length;

        Bounds bounds = source.bounds;
        float diag = bounds.size.magnitude;
        if (diag <= 1e-5f) return null;

        // 1. Satukan posisi 3D yang berhimpit (welding) agar sudut tajam 90 derajat & batas submesh menyatu secara topologi
        float weldCell = Mathf.Max(1e-6f, diag * 1e-5f);
        float invWeld = 1f / weldCell;
        Vector3 bMin = bounds.min;

        Dictionary<Vector3Int, int> weldMap = new Dictionary<Vector3Int, int>(srcVerts.Length);
        List<Vector3> posCoords = new List<Vector3>(srcVerts.Length);
        int[] vertToPos = new int[srcVerts.Length];

        for (int i = 0; i < srcVerts.Length; i++)
        {
            Vector3 rel = srcVerts[i] - bMin;
            Vector3Int key = new Vector3Int(
                Mathf.RoundToInt(rel.x * invWeld),
                Mathf.RoundToInt(rel.y * invWeld),
                Mathf.RoundToInt(rel.z * invWeld));

            if (!weldMap.TryGetValue(key, out int pIdx))
            {
                pIdx = posCoords.Count;
                weldMap[key] = pIdx;
                posCoords.Add(srcVerts[i]);
            }
            vertToPos[i] = pIdx;
        }

        int posCount = posCoords.Count;
        int subMeshCount = Mathf.Max(1, source.subMeshCount);
        List<QemTri> tris = new List<QemTri>(srcVerts.Length);

        for (int s = 0; s < subMeshCount; s++)
        {
            int[] idx = source.GetTriangles(s);
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                int v0 = idx[t], v1 = idx[t + 1], v2 = idx[t + 2];
                int p0 = vertToPos[v0], p1 = vertToPos[v1], p2 = vertToPos[v2];
                if (p0 == p1 || p1 == p2 || p0 == p2) continue;

                Vector3 e1 = posCoords[p1] - posCoords[p0];
                Vector3 e2 = posCoords[p2] - posCoords[p0];
                Vector3 cross = Vector3.Cross(e1, e2);
                float len = cross.magnitude;
                if (len <= 1e-10f) continue;

                tris.Add(new QemTri
                {
                    p0 = p0, p1 = p1, p2 = p2,
                    v0 = v0, v1 = v1, v2 = v2,
                    subMesh = s,
                    normal = cross / len,
                    deleted = false
                });
            }
        }

        int initialTriCount = tris.Count;
        if (initialTriCount < 16) return null;

        // 2. Identifikasi komponen terhubung (Connected Islands) menggunakan Union-Find
        //    agar batang-batang rangka balok kecil (mis. <= 12-20 segitiga per batang) dijaga utuh 100%!
        int[] ufParent = new int[posCount];
        for (int i = 0; i < posCount; i++) ufParent[i] = i;

        int FindRoot(int x)
        {
            while (ufParent[x] != x)
            {
                ufParent[x] = ufParent[ufParent[x]];
                x = ufParent[x];
            }
            return x;
        }

        void Union(int a, int b)
        {
            int ra = FindRoot(a), rb = FindRoot(b);
            if (ra != rb) ufParent[ra] = rb;
        }

        for (int t = 0; t < initialTriCount; t++)
        {
            QemTri tr = tris[t];
            Union(tr.p0, tr.p1);
            Union(tr.p1, tr.p2);
        }

        Dictionary<int, int> rootToIsland = new Dictionary<int, int>();
        List<int> islandRemainingTris = new List<int>();
        List<Bounds> islandBounds = new List<Bounds>();

        for (int t = 0; t < initialTriCount; t++)
        {
            QemTri tr = tris[t];
            int root = FindRoot(tr.p0);
            if (!rootToIsland.TryGetValue(root, out int isl))
            {
                isl = islandRemainingTris.Count;
                rootToIsland[root] = isl;
                islandRemainingTris.Add(0);
                islandBounds.Add(new Bounds(posCoords[tr.p0], Vector3.zero));
            }

            islandRemainingTris[isl]++;
            Bounds ib = islandBounds[isl];
            ib.Encapsulate(posCoords[tr.p0]);
            ib.Encapsulate(posCoords[tr.p1]);
            ib.Encapsulate(posCoords[tr.p2]);
            islandBounds[isl] = ib;

            tr.islandId = isl;
            tris[t] = tr;
        }

        bool[] lockedPos = new bool[posCount];
        int[] posIsland = new int[posCount];
        for (int t = 0; t < initialTriCount; t++)
        {
            QemTri tr = tris[t];
            posIsland[tr.p0] = tr.islandId;
            posIsland[tr.p1] = tr.islandId;
            posIsland[tr.p2] = tr.islandId;

            // Pulau kecil (seperti 1 batang balok rangka 12 segitiga pada Crane/Scaffolding) dikunci agar tidak pernah hilang!
            if (islandRemainingTris[tr.islandId] <= minIslandTrisToSimplify)
            {
                lockedPos[tr.p0] = true;
                lockedPos[tr.p1] = true;
                lockedPos[tr.p2] = true;
            }
        }

        // 3. Bangun matriks Quadric Q untuk tiap posisi + penalti tepi terbuka (boundary edges)
        SymMat4[] quadrics = new SymMat4[posCount];
        double[] vertAreaWeight = new double[posCount];
        List<int>[] incidentTris = new List<int>[posCount];
        for (int i = 0; i < posCount; i++) incidentTris[i] = new List<int>(8);

        Dictionary<(int, int), int> edgeUseCount = new Dictionary<(int, int), int>(initialTriCount * 2);
        Dictionary<(int, int), int> edgeOwnerTri = new Dictionary<(int, int), int>(initialTriCount * 2);

        static (int, int) MakeEdgeKey(int a, int b) => a < b ? (a, b) : (b, a);

        for (int t = 0; t < initialTriCount; t++)
        {
            QemTri tr = tris[t];
            incidentTris[tr.p0].Add(t);
            incidentTris[tr.p1].Add(t);
            incidentTris[tr.p2].Add(t);

            Vector3 p0 = posCoords[tr.p0];
            Vector3 n = tr.normal;
            double d = -Vector3.Dot(n, p0);
            float triArea = 0.5f * Vector3.Cross(posCoords[tr.p1] - p0, posCoords[tr.p2] - p0).magnitude;
            double w = System.Math.Max(1e-8, triArea);

            SymMat4 q = SymMat4.FromPlane(n.x, n.y, n.z, d);
            quadrics[tr.p0].AddInPlace(in q, w);
            quadrics[tr.p1].AddInPlace(in q, w);
            quadrics[tr.p2].AddInPlace(in q, w);

            vertAreaWeight[tr.p0] += w;
            vertAreaWeight[tr.p1] += w;
            vertAreaWeight[tr.p2] += w;

            (int, int) e0 = MakeEdgeKey(tr.p0, tr.p1);
            (int, int) e1 = MakeEdgeKey(tr.p1, tr.p2);
            (int, int) e2 = MakeEdgeKey(tr.p2, tr.p0);

            edgeUseCount.TryGetValue(e0, out int c0); edgeUseCount[e0] = c0 + 1; edgeOwnerTri[e0] = t;
            edgeUseCount.TryGetValue(e1, out int c1); edgeUseCount[e1] = c1 + 1; edgeOwnerTri[e1] = t;
            edgeUseCount.TryGetValue(e2, out int c2); edgeUseCount[e2] = c2 + 1; edgeOwnerTri[e2] = t;
        }

        // Penalti bidang batas pada tepi terbuka (open boundary) supaya lembaran tipis / atap tidak menyusut
        foreach (KeyValuePair<(int, int), int> kvp in edgeUseCount)
        {
            if (kvp.Value != 1) continue;
            int a = kvp.Key.Item1;
            int b = kvp.Key.Item2;
            QemTri owner = tris[edgeOwnerTri[kvp.Key]];
            Vector3 edgeDir = posCoords[b] - posCoords[a];
            Vector3 borderNormal = Vector3.Cross(edgeDir, owner.normal);
            float bnLen = borderNormal.magnitude;
            if (bnLen <= 1e-8f) continue;

            borderNormal /= bnLen;
            double bd = -Vector3.Dot(borderNormal, posCoords[a]);
            double bw = edgeDir.sqrMagnitude * 40.0;
            SymMat4 bq = SymMat4.FromPlane(borderNormal.x, borderNormal.y, borderNormal.z, bd);
            quadrics[a].AddInPlace(in bq, bw);
            quadrics[b].AddInPlace(in bq, bw);
        }

        int[] posVersion = new int[posCount];
        int[] posRedirect = new int[posCount];
        for (int i = 0; i < posCount; i++) posRedirect[i] = i;

        int ResolvePos(int p)
        {
            while (posRedirect[p] != p)
            {
                posRedirect[p] = posRedirect[posRedirect[p]];
                p = posRedirect[p];
            }
            return p;
        }

        CollapseCandidate EvaluateEdge(int a, int b)
        {
            SymMat4 qSum = SymMat4.Add(in quadrics[a], in quadrics[b]);
            Vector3 pa = posCoords[a];
            Vector3 pb = posCoords[b];
            Vector3 pm = (pa + pb) * 0.5f;

            // Pilih titik terbaik di antara pa, pb, dan titik tengah pm:
            // menjamin sudut tajam kotak/gedung menempel tepat di pojok (tanpa spike keluar bentuk!)
            double ca = qSum.Evaluate(pa);
            double cb = qSum.Evaluate(pb);
            double cm = qSum.Evaluate(pm);

            Vector3 bestPos = pa;
            double bestQuadric = ca;
            if (cb < bestQuadric) { bestQuadric = cb; bestPos = pb; }
            if (cm < bestQuadric * 0.98) { bestQuadric = cm; bestPos = pm; }

            // Normalisasi terhadap bobot luas sekitar agar error merepresentasikan kuadrat jarak geometris (meter^2)
            double areaSum = System.Math.Max(1e-8, (vertAreaWeight[a] + vertAreaWeight[b]) * 0.5);
            double geomErrSq = bestQuadric / areaSum;
            // Tambahkan bias sangat kecil terhadap panjang sisi agar sisi pendek dirapikan lebih dulu pada bidang datar
            double edgeLenSq = (pa - pb).sqrMagnitude;
            double cost = geomErrSq + edgeLenSq * 1e-6;

            return new CollapseCandidate
            {
                pA = a,
                pB = b,
                verA = posVersion[a],
                verB = posVersion[b],
                targetPos = bestPos,
                cost = cost
            };
        }

        CandidateMinHeap heap = new CandidateMinHeap();
        foreach (KeyValuePair<(int, int), int> kvp in edgeUseCount)
        {
            int a = kvp.Key.Item1;
            int b = kvp.Key.Item2;
            if (lockedPos[a] || lockedPos[b]) continue;
            heap.Push(EvaluateEdge(a, b));
        }

        int targetTris = Mathf.Max(8, Mathf.RoundToInt(initialTriCount * targetTriangleRatio));
        int currentTris = initialTriCount;
        double globalMaxErrSq = (diag * maxGeometricErrorRatio) * (diag * maxGeometricErrorRatio);

        int maxIterations = edgeUseCount.Count * 5 + 100;
        int iter = 0;
        HashSet<int> neighborSet = new HashSet<int>();

        while (heap.Count > 0 && currentTris > targetTris && iter < maxIterations)
        {
            iter++;
            CollapseCandidate cand = heap.Pop();

            int a = cand.pA;
            int b = cand.pB;
            if (a == b) continue;
            if (posRedirect[a] != a || posRedirect[b] != b) continue;
            if (posVersion[a] != cand.verA || posVersion[b] != cand.verB) continue;
            if (lockedPos[a] || lockedPos[b]) continue;

            // Cek batas error geometris per-pulau maupun global agar siluet & batang tipis tidak pernah rusak
            int isl = posIsland[a];
            float islDiag = Mathf.Max(islandBounds[isl].size.magnitude, diag * 0.08f);
            double allowedErrSq = System.Math.Min(
                globalMaxErrSq,
                (islDiag * maxGeometricErrorRatio * 1.5) * (islDiag * maxGeometricErrorRatio * 1.5));

            if (cand.cost > allowedErrSq)
            {
                // Karena menggunakan min-heap, tetapi allowedErrSq bisa berbeda per-pulau, lewati kandidat yang melebihi batas pulau ini
                if (cand.cost > globalMaxErrSq)
                {
                    break;
                }
                continue;
            }

            // Jangan runtuhkan pulau komponen hingga di bawah 6 segitiga (menjaga volume tertutup minimal prisma/balok)
            int removedByThisCollapse = 0;
            bool wouldFlipOrCollapseTube = false;
            Vector3 newP = cand.targetPos;

            // Cek seluruh segitiga di sekitar 'a' dan 'b' terhadap terbaliknya normal (foldover guard)
            for (int pass = 0; pass < 2 && !wouldFlipOrCollapseTube; pass++)
            {
                List<int> list = pass == 0 ? incidentTris[a] : incidentTris[b];
                for (int i = 0; i < list.Count; i++)
                {
                    int tIdx = list[i];
                    QemTri tr = tris[tIdx];
                    if (tr.deleted) continue;

                    bool hasA = tr.p0 == a || tr.p1 == a || tr.p2 == a;
                    bool hasB = tr.p0 == b || tr.p1 == b || tr.p2 == b;
                    if (hasA && hasB)
                    {
                        if (pass == 0) removedByThisCollapse++;
                        continue;
                    }

                    Vector3 q0 = (tr.p0 == a || tr.p0 == b) ? newP : posCoords[tr.p0];
                    Vector3 q1 = (tr.p1 == a || tr.p1 == b) ? newP : posCoords[tr.p1];
                    Vector3 q2 = (tr.p2 == a || tr.p2 == b) ? newP : posCoords[tr.p2];

                    Vector3 cross = Vector3.Cross(q1 - q0, q2 - q0);
                    float area2 = cross.magnitude;
                    if (area2 <= 1e-9f)
                    {
                        wouldFlipOrCollapseTube = true;
                        break;
                    }

                    Vector3 newNormal = cross / area2;
                    // Tolak jika permukaan berputar > 55 derajat (mencegah pipa/tiang 3-4 sisi terlipat jadi gepeng!)
                    if (Vector3.Dot(tr.normal, newNormal) < 0.57f)
                    {
                        wouldFlipOrCollapseTube = true;
                        break;
                    }
                }
            }

            if (wouldFlipOrCollapseTube || removedByThisCollapse == 0)
            {
                continue;
            }

            if (islandRemainingTris[isl] - removedByThisCollapse < 6)
            {
                continue;
            }

            // Eksekusi collapse: gabungkan b -> a pada posisi newP
            posCoords[a] = newP;
            posRedirect[b] = a;
            quadrics[a].AddInPlace(in quadrics[b]);
            vertAreaWeight[a] += vertAreaWeight[b];
            posVersion[a]++;
            posVersion[b]++;

            neighborSet.Clear();

            // Perbarui segitiga di sekitar b & a
            List<int> listB = incidentTris[b];
            for (int i = 0; i < listB.Count; i++)
            {
                int tIdx = listB[i];
                if (tris[tIdx].deleted) continue;
                incidentTris[a].Add(tIdx);
            }
            listB.Clear();

            List<int> listA = incidentTris[a];
            int writeIdx = 0;
            for (int i = 0; i < listA.Count; i++)
            {
                int tIdx = listA[i];
                QemTri tr = tris[tIdx];
                if (tr.deleted) continue;

                if (tr.p0 == b) tr.p0 = a;
                if (tr.p1 == b) tr.p1 = a;
                if (tr.p2 == b) tr.p2 = a;

                if (tr.p0 == tr.p1 || tr.p1 == tr.p2 || tr.p0 == tr.p2)
                {
                    tr.deleted = true;
                    tris[tIdx] = tr;
                    currentTris--;
                    islandRemainingTris[tr.islandId]--;
                    continue;
                }

                Vector3 c = Vector3.Cross(posCoords[tr.p1] - posCoords[tr.p0], posCoords[tr.p2] - posCoords[tr.p0]);
                float cl = c.magnitude;
                if (cl > 1e-10f)
                {
                    tr.normal = c / cl;
                }
                tris[tIdx] = tr;

                if (tr.p0 != a) neighborSet.Add(tr.p0);
                if (tr.p1 != a) neighborSet.Add(tr.p1);
                if (tr.p2 != a) neighborSet.Add(tr.p2);

                // Hindari duplikasi indeks segitiga di listA
                bool duplicate = false;
                for (int k = 0; k < writeIdx; k++)
                {
                    if (listA[k] == tIdx) { duplicate = true; break; }
                }
                if (!duplicate)
                {
                    listA[writeIdx++] = tIdx;
                }
            }
            if (writeIdx < listA.Count)
            {
                listA.RemoveRange(writeIdx, listA.Count - writeIdx);
            }

            foreach (int nb in neighborSet)
            {
                if (nb == a || lockedPos[nb] || posRedirect[nb] != nb) continue;
                heap.Push(EvaluateEdge(a, nb));
            }
        }

        if (currentTris >= initialTriCount)
        {
            return null;
        }

        // 4. Bangun kembali Mesh Unity dengan menjaga sudut tajam (>45 derajat tetap terpisah normalnya)
        //    agar dinding gedung tidak menghitam (flat-shading tetap rapi) & seluruh submesh terjaga!
        List<Vector3> outVerts = new List<Vector3>(currentTris * 2);
        List<Vector2> outUvs = hasUv ? new List<Vector2>(currentTris * 2) : null;
        List<int>[] outSubTris = new List<int>[subMeshCount];
        for (int s = 0; s < subMeshCount; s++) outSubTris[s] = new List<int>();

        // Cache wedge per finalPosId agar permukaan melengkung halus (silinder/bola) tetap berbagi vertex,
        // sedangkan sudut tajam gedung (>45 derajat) atau beda UV tetap terpisah normalnya!
        Dictionary<int, List<(int outIdx, Vector3 refNormal, Vector2 refUv)>> wedgeMap =
            new Dictionary<int, List<(int outIdx, Vector3 refNormal, Vector2 refUv)>>(posCount);

        int GetOrAddWedge(int origVertIdx, int finalPosId, Vector3 faceNormal)
        {
            Vector3 targetNormal = hasNormals && srcNormals[origVertIdx].sqrMagnitude > 0.01f
                ? srcNormals[origVertIdx].normalized
                : faceNormal;
            Vector2 targetUv = hasUv ? srcUvs[origVertIdx] : Vector2.zero;

            if (!wedgeMap.TryGetValue(finalPosId, out var list))
            {
                list = new List<(int, Vector3, Vector2)>(4);
                wedgeMap[finalPosId] = list;
            }
            else
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var w = list[i];
                    // Gabungkan hanya jika arah normal masih searah (< 42 derajat) dan UV berdekatan
                    if (Vector3.Dot(w.refNormal, targetNormal) >= 0.74f &&
                        (!hasUv || (w.refUv - targetUv).sqrMagnitude <= 0.0004f))
                    {
                        return w.outIdx;
                    }
                }
            }

            int newIdx = outVerts.Count;
            outVerts.Add(posCoords[finalPosId]);
            if (hasUv) outUvs.Add(targetUv);
            list.Add((newIdx, targetNormal, targetUv));
            return newIdx;
        }

        int totalOutIndices = 0;
        for (int t = 0; t < tris.Count; t++)
        {
            QemTri tr = tris[t];
            if (tr.deleted) continue;

            int fp0 = ResolvePos(tr.p0);
            int fp1 = ResolvePos(tr.p1);
            int fp2 = ResolvePos(tr.p2);
            if (fp0 == fp1 || fp1 == fp2 || fp0 == fp2) continue;

            int o0 = GetOrAddWedge(tr.v0, fp0, tr.normal);
            int o1 = GetOrAddWedge(tr.v1, fp1, tr.normal);
            int o2 = GetOrAddWedge(tr.v2, fp2, tr.normal);
            if (o0 == o1 || o1 == o2 || o0 == o2) continue;

            outSubTris[tr.subMesh].Add(o0);
            outSubTris[tr.subMesh].Add(o1);
            outSubTris[tr.subMesh].Add(o2);
            totalOutIndices += 3;
        }

        if (totalOutIndices < 3 || outVerts.Count < 3)
        {
            return null;
        }

        Mesh result = new Mesh
        {
            name = newName,
            indexFormat = outVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
        };

        result.SetVertices(outVerts);
        if (hasUv)
        {
            result.SetUVs(0, outUvs);
        }

        result.subMeshCount = subMeshCount;
        for (int s = 0; s < subMeshCount; s++)
        {
            result.SetTriangles(outSubTris[s], s, calculateBounds: false);
        }

        result.RecalculateNormals();
        result.RecalculateBounds();
        return result;
    }

    // =========================================================================

    private static void ConfigureStaticAndOcclusionFlags(
        HashSet<Transform> nonStaticTransforms,
        out int occluderCount,
        out int occludeeCount,
        out int staticBatchedCount,
        out int gpuInstancedPropCount)
    {
        occluderCount = 0;
        occludeeCount = 0;
        staticBatchedCount = 0;
        gpuInstancedPropCount = 0;

        MeshRenderer[] renderers = Object.FindObjectsOfType<MeshRenderer>(true);

        Dictionary<(Mesh, Material), int> instanceCounts = new Dictionary<(Mesh, Material), int>();
        foreach (MeshRenderer mr in renderers)
        {
            if (mr == null || nonStaticTransforms.Contains(mr.transform)) continue;
            if (mr.gameObject.name == AutoLod1Name || mr.gameObject.name == AutoLod2Name) continue;

            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || mr.sharedMaterial == null) continue;

            var key = (mf.sharedMesh, mr.sharedMaterial);
            instanceCounts.TryGetValue(key, out int current);
            instanceCounts[key] = current + 1;
        }

        foreach (MeshRenderer mr in renderers)
        {
            if (mr == null) continue;

            if (nonStaticTransforms.Contains(mr.transform))
            {
                StaticEditorFlags existing = GameObjectUtility.GetStaticEditorFlags(mr.gameObject);
                if (existing != 0)
                {
                    Undo.RecordObject(mr.gameObject, "Clear Dynamic Object Static Flags");
                    GameObjectUtility.SetStaticEditorFlags(mr.gameObject, 0);
                    EditorUtility.SetDirty(mr.gameObject);
                }
                continue;
            }

            bool isAutoLodChild = mr.gameObject.name == AutoLod1Name || mr.gameObject.name == AutoLod2Name;
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            Material mat = mr.sharedMaterial;

            int repeatCount = 0;
            if (mesh != null && mat != null)
            {
                instanceCounts.TryGetValue((mesh, mat), out repeatCount);
            }

            float boundsSize = mr.bounds.size.magnitude;
            bool isLargeOccluder = !isAutoLodChild && boundsSize >= 4.0f;
            bool preferGpuInstancing = !isAutoLodChild && repeatCount >= 5 && boundsSize < 8.0f;

            StaticEditorFlags flags = StaticEditorFlags.OccludeeStatic;
            occludeeCount++;

            if (isLargeOccluder)
            {
                flags |= StaticEditorFlags.OccluderStatic;
                occluderCount++;
            }

            if (preferGpuInstancing)
            {
                gpuInstancedPropCount++;
            }
            else
            {
                flags |= StaticEditorFlags.BatchingStatic;
                staticBatchedCount++;
            }

            Undo.RecordObject(mr.gameObject, "Set Optimization Static Flags");
            GameObjectUtility.SetStaticEditorFlags(mr.gameObject, flags);
            EditorUtility.SetDirty(mr.gameObject);
        }
    }

    private static int CountMeshTriangles(Mesh mesh)
    {
        if (mesh == null) return 0;
        int total = 0;
        int subCount = mesh.subMeshCount;
        for (int s = 0; s < subCount; s++)
        {
            total += (int)mesh.GetIndexCount(s) / 3;
        }
        return total;
    }

    private static void EnsureFolderExists(string assetFolderPath)
    {
        if (AssetDatabase.IsValidFolder(assetFolderPath))
        {
            return;
        }

        string parent = Path.GetDirectoryName(assetFolderPath)?.Replace('\\', '/');
        string name = Path.GetFileName(assetFolderPath);
        if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
        {
            AssetDatabase.CreateFolder(parent, name);
        }
    }

    private static string SanitizeFileName(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "Mesh";
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            raw = raw.Replace(c, '_');
        }
        return raw.Replace(' ', '_');
    }
}
