using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;

/// <summary>
/// Panel pengukuran performa & Runtime Optimization Switcher untuk Play Mode (Laporan 4.5).
/// - F3    : Tampilkan / sembunyikan panel
/// - Space : Catat sampel lengkap (beserta posisi kamera & mode optimasi aktif) ke Console
/// - F4    : Baseline (Matikan semua optimasi runtime -> kondisi Sebelum Optimasi)
/// - F5    : [1] Siklus Mode LOD (OFF: Force LOD0 Penuh -> ON: Auto Distance -> ON: Force LOD1)
/// - F6    : [2] Toggle Far Clipping Plane Kamera (Frustum Culling otomatis + batas jarak pandang)
/// - F7    : [3] Toggle Occlusion Culling pada seluruh kamera aktif
/// - F8    : [4] Toggle GPU Instancing pada material scene
/// - [5]   : Indikator status Static Batching aktif pada mesh statis scene
/// - F9    : [6] Toggle Pengurangan Jarak Bayangan Real-time (Shadow Distance & Cascades)
/// - F10   : Aktifkan SEMUA optimasi runtime sekaligus
/// - F11   : Simpan / hapus patokan Baseline untuk melihat selisih Sebelum vs Sesudah secara langsung
/// </summary>
public class PerformanceHUD : MonoBehaviour
{
    public enum LodSwitchMode
    {
        OffForceLod0 = 0,
        OnAutoDistance = 1,
        OnForceLod1 = 2
    }

    private const float AverageWindowSeconds = 0.25f;
    private const float ReferenceWidth = 1920f;
    private const float ReferenceHeight = 1080f;

    [Header("Panel & Tombol Utama")]
    [SerializeField] private KeyCode toggleKey = KeyCode.F3;
    [SerializeField] private KeyCode recordKey = KeyCode.Space;
    [SerializeField] private bool showOnStart = true;
    [SerializeField] private bool startWithBaselineUnoptimized = false;
    [Tooltip("Skala ukuran proporsional panel HUD (1.0 = ukuran standar).")]
    [SerializeField, Range(0.5f, 1.5f)] private float hudScale = 1.0f;
    [Tooltip("Jarak margin dari pojok kanan-atas layar (X = jarak dari kanan, Y = jarak dari atas).")]
    [SerializeField] private Vector2 topRightMargin = new Vector2(12f, 12f);

    [Header("Anggaran (Target Perangkat & Kelompok)")]
    [SerializeField, Min(1f)] private float frameBudgetMs = 11.11f; // 90 Hz VR
    [SerializeField, Min(1)] private int triangleBudget = 150000;

    [Header("Tombol Switcher Optimasi (Bebas Bentrok Tombol Gameplay)")]
    [SerializeField] private KeyCode toggleMethodsKey = KeyCode.F2;
    [SerializeField] private KeyCode baselineAllOffKey = KeyCode.F4;
    [SerializeField] private KeyCode lodCycleKey = KeyCode.F5;
    [SerializeField] private KeyCode farClipToggleKey = KeyCode.F6;
    [SerializeField] private KeyCode occlusionToggleKey = KeyCode.F7;
    [SerializeField] private KeyCode gpuInstancingToggleKey = KeyCode.F8;
    [SerializeField] private KeyCode shadowDistanceToggleKey = KeyCode.F9;
    [SerializeField] private KeyCode allOptimizationsOnKey = KeyCode.F10;
    [SerializeField] private KeyCode captureBaselineKey = KeyCode.F11;
    [SerializeField] private KeyCode finalOptimizationKey = KeyCode.F12;

    [Header("Parameter Optimasi Runtime (Live saat Play Mode)")]
    [Tooltip("LOD Bias saat mode Auto LOD aktif (0.05 = cepat pindah ke LOD1/LOD2, 3.0 = tahan LOD0 sampai jauh).")]
    [SerializeField, Range(0.05f, 3f)] private float optimizedLodBias = 0.85f;
    [Tooltip("Batas Far Clipping Plane kamera saat optimasi jarak pandang aktif (meter).")]
    [SerializeField, Range(15f, 500f)] private float optimizedFarClipPlane = 80f;
    [Tooltip("Jarak bayangan real-time saat optimasi bayangan aktif (meter). Ultra default = 150m.")]
    [SerializeField, Range(0f, 150f)] private float optimizedShadowDistance = 30f;
    [Tooltip("Jumlah Shadow Cascades saat optimasi bayangan aktif (0, 2, atau 4). Ultra default = 4.")]
    [SerializeField, Range(0, 4)] private int optimizedShadowCascades = 2;

    // Profiler Recorders
    private ProfilerRecorder cpuMainThreadTime;
    private ProfilerRecorder gpuFrameTime;
    private ProfilerRecorder triangles;
    private ProfilerRecorder batches;
    private ProfilerRecorder drawCalls;
    private ProfilerRecorder shadowCasters;

    // State pengukuran
    private bool isVisible;
    private bool showSwitcherSection = true;
    private bool showOptimizationMethods = false;
    private float windowElapsed;
    private float frameTimeTotalMs;
    private int frameSamples;
    private long trianglePeak;
    private long batchesPeak;
    private long drawCallsPeak;
    private long shadowCastersPeak;

    private float averageFrameTimeMs = -1f;
    private long peakTriangles = -1;
    private long peakBatches = -1;
    private long peakDrawCalls = -1;
    private long peakShadowCasters = -1;

    // Snapshot patokan (Baseline Sebelum Optimasi)
    private bool hasSavedBaseline;
    private float savedBaselineFrameMs;
    private long savedBaselineTriangles;
    private long savedBaselineBatches;
    private string savedBaselineLabel = "";

    // State Switcher Optimasi
    private LodSwitchMode lodMode = LodSwitchMode.OnAutoDistance;
    private bool farClipOptimized;
    private bool occlusionCullingEnabled = true;
    private bool gpuInstancingEnabled = true;
    private bool shadowDistanceOptimized;

    // Cache referensi & nilai awal (agar dapat dikembalikan persis saat OFF / keluar Play Mode)
    private bool originalGlobalsCaptured;
    private float originalShadowDistance;
    private int originalShadowCascades;
    private float originalLodBias;

    private readonly List<LODGroup> sceneLodGroups = new List<LODGroup>();
    private readonly Dictionary<Camera, float> originalCameraFarClips = new Dictionary<Camera, float>();
    private readonly Dictionary<Camera, bool> originalCameraOcclusion = new Dictionary<Camera, bool>();
    private readonly Dictionary<MonoBehaviour, float> originalStereoRigFarClips = new Dictionary<MonoBehaviour, float>();
    private FieldInfo stereoRigFarClipField;
    private readonly Dictionary<Material, bool> originalMaterialInstancing = new Dictionary<Material, bool>();
    private readonly List<Material> switchableMaterials = new List<Material>();

    private int staticBatchedRendererCount;
    private int totalSceneRendererCount;
    private int lastKnownCameraCount = -1;
    private float appliedLodBias = -1f;
    private float appliedFarClip = -1f;
    private float appliedShadowDist = -1f;
    private int appliedShadowCascades = -1;

    // GUI Styles
    private GUIStyle titleStyle;
    private GUIStyle sectionStyle;
    private GUIStyle labelStyle;
    private GUIStyle smallStyle;
    private GUIStyle buttonOnStyle;
    private GUIStyle buttonOffStyle;
    private GUIStyle actionButtonStyle;

    private void Awake()
    {
        CaptureOriginalGlobals();
    }

    private void OnEnable()
    {
        isVisible = showOnStart;
        CaptureOriginalGlobals();

        cpuMainThreadTime = ProfilerRecorder.StartNew(
            ProfilerCategory.Internal, "CPU Main Thread Frame Time", 1);
        gpuFrameTime = ProfilerRecorder.StartNew(
            ProfilerCategory.Internal, "GPU Frame Time", 1);
        triangles = ProfilerRecorder.StartNew(
            ProfilerCategory.Render, "Triangles Count", 1);
        batches = ProfilerRecorder.StartNew(
            ProfilerCategory.Render, "Batches Count", 1);
        drawCalls = ProfilerRecorder.StartNew(
            ProfilerCategory.Render, "Draw Calls Count", 1);
        shadowCasters = ProfilerRecorder.StartNew(
            ProfilerCategory.Render, "Shadow Casters Count", 1);
    }

    private void Start()
    {
        RefreshSceneTargets();

        if (startWithBaselineUnoptimized)
        {
            ApplyAllBaselineOff(logChange: false);
        }
        else
        {
            // Sinkronkan state awal dari scene
            lodMode = sceneLodGroups.Count > 0 ? LodSwitchMode.OnAutoDistance : LodSwitchMode.OffForceLod0;
            occlusionCullingEnabled = AnyCameraUsesOcclusion();
            gpuInstancingEnabled = AnySwitchableMaterialInstanced();
            farClipOptimized = false;
            shadowDistanceOptimized = false;
            ApplyAllCurrentOptimizationStates();
        }
    }

    private void OnDisable()
    {
        DisposeRecorder(ref cpuMainThreadTime);
        DisposeRecorder(ref gpuFrameTime);
        DisposeRecorder(ref triangles);
        DisposeRecorder(ref batches);
        DisposeRecorder(ref drawCalls);
        DisposeRecorder(ref shadowCasters);

        RestoreEngineGlobalsAndAssets();
    }

    private void OnDestroy()
    {
        RestoreEngineGlobalsAndAssets();
    }

    private void Update()
    {
        HandleHotkeysInUpdate();
        SyncInspectorParameterChangesLive();

        // Pantau apabila ada kamera baru (mis. Camera_Left / Camera_Right dari StereoCameraRig)
        int currentCamCount = Camera.allCamerasCount;
        if (currentCamCount != lastKnownCameraCount)
        {
            RefreshCamerasAndStereoRigs();
            ApplyFarClipState();
            ApplyOcclusionState();
        }

        // Pengukuran waktu bingkai (ms) & puncak segitiga/batches tiap jendela 0,25 detik
        float deltaMs = Time.unscaledDeltaTime * 1000f;
        frameTimeTotalMs += deltaMs;
        frameSamples++;
        windowElapsed += Time.unscaledDeltaTime;

        if (triangles.Valid && triangles.LastValue >= 0)
        {
            trianglePeak = Math.Max(trianglePeak, triangles.LastValue);
        }

        if (batches.Valid && batches.LastValue >= 0)
        {
            batchesPeak = Math.Max(batchesPeak, batches.LastValue);
        }

        if (drawCalls.Valid && drawCalls.LastValue >= 0)
        {
            drawCallsPeak = Math.Max(drawCallsPeak, drawCalls.LastValue);
        }

        if (shadowCasters.Valid && shadowCasters.LastValue >= 0)
        {
            shadowCastersPeak = Math.Max(shadowCastersPeak, shadowCasters.LastValue);
        }

        if (windowElapsed >= AverageWindowSeconds)
        {
            if (frameSamples > 0)
            {
                averageFrameTimeMs = frameTimeTotalMs / frameSamples;
            }

            if (triangles.Valid) peakTriangles = trianglePeak;
            if (batches.Valid) peakBatches = batchesPeak;
            if (drawCalls.Valid) peakDrawCalls = drawCallsPeak;
            if (shadowCasters.Valid) peakShadowCasters = shadowCastersPeak;

            ResetSamplingAccumulators();
        }
    }

    private void HandleHotkeysInUpdate()
    {
        if (Input.GetKeyDown(toggleKey))
        {
            isVisible = !isVisible;
        }

        if (!isVisible)
        {
            return;
        }

        if (Input.GetKeyDown(recordKey))
        {
            RecordMeasurement();
        }
        else if (Input.GetKeyDown(toggleMethodsKey))
        {
            showSwitcherSection = true;
            showOptimizationMethods = !showOptimizationMethods;
        }
        else if (Input.GetKeyDown(baselineAllOffKey))
        {
            ApplyAllBaselineOff(logChange: true);
        }
        else if (Input.GetKeyDown(lodCycleKey))
        {
            CycleLodMode();
        }
        else if (Input.GetKeyDown(farClipToggleKey))
        {
            ToggleFarClipOptimization();
        }
        else if (Input.GetKeyDown(occlusionToggleKey))
        {
            ToggleOcclusionCulling();
        }
        else if (Input.GetKeyDown(gpuInstancingToggleKey))
        {
            ToggleGpuInstancing();
        }
        else if (Input.GetKeyDown(shadowDistanceToggleKey))
        {
            ToggleShadowDistanceOptimization();
        }
        else if (Input.GetKeyDown(allOptimizationsOnKey))
        {
            ApplyAllOptimizationsOn(logChange: true);
        }
        else if (Input.GetKeyDown(finalOptimizationKey))
        {
            ApplyFinalOptimizationPreset(logChange: true);
        }
        else if (Input.GetKeyDown(captureBaselineKey))
        {
            ToggleBaselineSnapshot();
        }
    }

    private void OnGUI()
    {
        if (!isVisible)
        {
            return;
        }

        EnsureStyles();

        // Layout ramping memanjang ke bawah di pojok kanan atas
        float panelWidth = 340f;
        float w = panelWidth - 20f;

        string modeText = "Mode Aktif: " + BuildActiveOptimizationSummary();
        float modeHeight = Mathf.Max(18f, smallStyle.CalcHeight(new GUIContent(modeText), w));

        bool showBaselineDiff = hasSavedBaseline && peakTriangles >= 0 && averageFrameTimeMs >= 0f;
        float baseHeight = 8f   // padding atas
                         + 26f  // header
                         + 36f  // frame time (2 baris vertikal)
                         + 38f  // segitiga scene (2 baris vertikal)
                         + 57f  // batches/draw calls, shadow casters, cpu/gpu (3 baris)
                         + modeHeight + 4f // mode aktif (auto-wrap)
                         + (showBaselineDiff ? 36f : 0f) // selisih patokan
                         + 34f; // keterangan pintasan (2 baris)

        float switcherHeight = !showSwitcherSection
            ? 8f
            : (showOptimizationMethods ? 276f : 114f);
        float totalPanelHeight = baseHeight + switcherHeight;

        // Jangan mengecilkan HUD di bawah ukuran asli (1.0x) selama muat di tinggi layar,
        // namun tetap perbesar otomatis pada resolusi tinggi (QHD / 4K).
        Matrix4x4 previousMatrix = GUI.matrix;
        float highResScale = Mathf.Max(1f, Mathf.Min(Screen.width / ReferenceWidth, Screen.height / ReferenceHeight));
        float finalScale = highResScale * hudScale;
        float topY = Mathf.Max(4f, topRightMargin.y);

        // Jika tinggi jendela sangat pendek saat daftar metode dibuka, sesuaikan sedikit agar tombol bawah tidak keluar layar
        if ((topY + totalPanelHeight) * finalScale > Screen.height - 6f)
        {
            finalScale = Mathf.Max(0.55f, (Screen.height - 12f) / (topY + totalPanelHeight));
        }

        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(finalScale, finalScale, 1f));

        float scaledScreenWidth = Screen.width / finalScale;
        float panelX = Mathf.Max(4f, scaledScreenWidth - panelWidth - topRightMargin.x);
        Rect panel = new Rect(panelX, topY, panelWidth, totalPanelHeight);

        Color previousColor = GUI.color;
        GUI.color = new Color(0.04f, 0.05f, 0.07f, 0.91f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = Color.white;

        float x = panel.x + 10f;
        float y = panel.y + 8f;

        // Header
        GUI.Label(new Rect(x, y, w - 138f, 22f), "KINERJA & OPTIMASI", titleStyle);
        if (GUI.Button(new Rect(panel.xMax - 144f, y, 134f, 21f), $"[{toggleKey}] Buka / Tutup HUD", actionButtonStyle))
        {
            isVisible = false;
        }
        y += 26f;

        // Metrik Utama 1: Frame Time (disusun vertikal agar ramping)
        Color frameColor = averageFrameTimeMs < 0f
            ? Color.white
            : (averageFrameTimeMs <= frameBudgetMs
                ? new Color(0.35f, 1f, 0.45f)
                : new Color(1f, 0.38f, 0.38f));
        GUI.color = frameColor;
        GUI.Label(new Rect(x, y, w, 18f), FormatFrameTimeValueLine(), labelStyle);
        y += 17f;
        GUI.Label(new Rect(x, y, w, 17f), FormatFrameTimeStatusLine(), smallStyle);
        y += 19f;

        // Metrik Utama 2: Segitiga Scene (disusun vertikal agar ramping)
        Color triColor = peakTriangles < 0
            ? Color.white
            : (peakTriangles <= triangleBudget
                ? new Color(0.35f, 1f, 0.45f)
                : new Color(1f, 0.38f, 0.38f));
        GUI.color = triColor;
        GUI.Label(new Rect(x, y, w, 18f), FormatTrianglesValueLine(), labelStyle);
        y += 17f;
        GUI.Label(new Rect(x, y, w, 17f), FormatTrianglesStatusLine(), smallStyle);
        y += 21f;

        // Metrik Tambahan: disusun 3 baris vertikal yang rapi
        GUI.color = new Color(0.85f, 0.92f, 1f);
        GUI.Label(
            new Rect(x, y, w, 18f),
            $"Batches: {(peakBatches >= 0 ? peakBatches.ToString("N0") : "-")}   |   Draw Calls: {(peakDrawCalls >= 0 ? peakDrawCalls.ToString("N0") : "-")}",
            labelStyle);
        y += 18f;
        GUI.Label(
            new Rect(x, y, w, 18f),
            $"Shadow Casters: {(peakShadowCasters >= 0 ? peakShadowCasters.ToString("N0") : "-")}",
            labelStyle);
        y += 19f;

        GUI.color = Color.white;
        GUI.Label(
            new Rect(x, y, w, 18f),
            $"CPU main: {FormatMilliseconds(cpuMainThreadTime)}   |   GPU: {FormatMilliseconds(gpuFrameTime)}",
            labelStyle);
        y += 20f;

        // Ringkasan Mode Aktif (otomatis turun baris jika panjang)
        GUI.color = new Color(1f, 0.92f, 0.55f);
        GUI.Label(new Rect(x, y, w, modeHeight), modeText, smallStyle);
        y += modeHeight + 4f;

        // Perbandingan terhadap Patokan Baseline (bila disimpan dengan F11)
        if (showBaselineDiff)
        {
            long triDiff = peakTriangles - savedBaselineTriangles;
            float triPct = savedBaselineTriangles > 0 ? (triDiff * 100f / savedBaselineTriangles) : 0f;
            float msDiff = averageFrameTimeMs - savedBaselineFrameMs;
            long batchDiff = (peakBatches >= 0 && savedBaselineBatches >= 0) ? (peakBatches - savedBaselineBatches) : 0;

            GUI.color = triDiff <= 0 ? new Color(0.45f, 1f, 0.65f) : new Color(1f, 0.6f, 0.45f);
            GUI.Label(
                new Rect(x, y, w, 17f),
                $"Δ vs [{savedBaselineLabel}]: {msDiff:+0.00;-0.00;0.00} ms  |  Batches: {batchDiff:+#,0;-#,0;0}",
                smallStyle);
            y += 17f;
            GUI.Label(
                new Rect(x, y, w, 17f),
                $"Δ Segitiga: {triDiff:+#,0;-#,0;0} ({triPct:+0.0;-0.0;0.0}%)",
                smallStyle);
            y += 19f;
        }

        GUI.color = new Color(0.78f, 0.78f, 0.78f);
        GUI.Label(new Rect(x, y, w, 16f), $"Rata-rata 0,25 dtk  |  {recordKey}: Catat Log Console", smallStyle);
        y += 16f;
        GUI.Label(new Rect(x, y, w, 16f), $"{finalOptimizationKey}: Optimasi Final  |  Esc: Kursor Mouse", smallStyle);
        y += 18f;

        if (showSwitcherSection)
        {
            DrawSwitcherControls(x, y, w);
        }

        GUI.color = previousColor;
        GUI.matrix = previousMatrix;
    }

    private void DrawSwitcherControls(float x, float y, float w)
    {
        // Garis pemisah tipis
        GUI.color = new Color(1f, 1f, 1f, 0.16f);
        GUI.Box(new Rect(x, y, w, 1f), GUIContent.none);
        GUI.color = Color.white;
        y += 6f;

        GUI.Label(new Rect(x, y, w, 18f), "SWITCHER METODE OPTIMASI", sectionStyle);
        y += 21f;

        // Susunan 2x2 agar panel tidak melebar ke samping (warna ke-4 kotak seragam)
        float gap = 6f;
        float halfW = (w - gap) / 2f;

        if (GUI.Button(new Rect(x, y, halfW, 23f), $"[{baselineAllOffKey}] Baseline OFF", actionButtonStyle))
        {
            ApplyAllBaselineOff(logChange: true);
        }
        if (GUI.Button(new Rect(x + halfW + gap, y, halfW, 23f), $"[{allOptimizationsOnKey}] Semua Optimasi ON", actionButtonStyle))
        {
            ApplyAllOptimizationsOn(logChange: true);
        }
        y += 27f;

        if (GUI.Button(new Rect(x, y, halfW, 23f), $"[{finalOptimizationKey}] Optimasi Final", actionButtonStyle))
        {
            ApplyFinalOptimizationPreset(logChange: true);
        }
        if (GUI.Button(new Rect(x + halfW + gap, y, halfW, 23f), $"[{captureBaselineKey}] {(hasSavedBaseline ? "Hapus Patokan" : "Simpan Patokan")}", actionButtonStyle))
        {
            ToggleBaselineSnapshot();
        }
        y += 27f;

        // Kotak buka/tutup daftar pilihan metode optimasi 1-6 di bawah 4 kotak
        string toggleMethodsLabel = showOptimizationMethods
            ? $"[{toggleMethodsKey}] Sembunyikan Metode Optimasi"
            : $"[{toggleMethodsKey}] Tampilkan Metode Optimasi";
        if (GUI.Button(new Rect(x, y, w, 23f), toggleMethodsLabel, actionButtonStyle))
        {
            showOptimizationMethods = !showOptimizationMethods;
        }

        if (!showOptimizationMethods)
        {
            return;
        }
        y += 28f;

        // 1. LOD Group
        bool lodActive = lodMode != LodSwitchMode.OffForceLod0;
        string lodText = lodMode switch
        {
            LodSwitchMode.OnAutoDistance => $"[{lodCycleKey}] 1. LOD ({sceneLodGroups.Count}): ON — Auto (Bias {QualitySettings.lodBias:F2})",
            LodSwitchMode.OnForceLod1 => $"[{lodCycleKey}] 1. LOD ({sceneLodGroups.Count}): ON — Paksa LOD1",
            _ => $"[{lodCycleKey}] 1. LOD ({sceneLodGroups.Count}): OFF — Paksa LOD0 Asli"
        };
        if (GUI.Button(new Rect(x, y, w, 24f), lodText, lodActive ? buttonOnStyle : buttonOffStyle))
        {
            CycleLodMode();
        }
        y += 27f;

        // 2. Frustum Culling + Far Clipping Plane
        float activeFar = GetRepresentativeCameraFarClip();
        string farText = farClipOptimized
            ? $"[{farClipToggleKey}] 2. Far Clip: ON ({activeFar:F0} m | Frustum ON)"
            : $"[{farClipToggleKey}] 2. Far Clip: OFF / Bawaan ({activeFar:F0} m)";
        if (GUI.Button(new Rect(x, y, w, 24f), farText, farClipOptimized ? buttonOnStyle : buttonOffStyle))
        {
            ToggleFarClipOptimization();
        }
        y += 27f;

        // 3. Occlusion Culling
        string occText = occlusionCullingEnabled
            ? $"[{occlusionToggleKey}] 3. Occlusion Kamera: ON (Umbra Aktif)"
            : $"[{occlusionToggleKey}] 3. Occlusion Kamera: OFF";
        if (GUI.Button(new Rect(x, y, w, 24f), occText, occlusionCullingEnabled ? buttonOnStyle : buttonOffStyle))
        {
            ToggleOcclusionCulling();
        }
        y += 27f;

        // 4. GPU Instancing
        string instText = gpuInstancingEnabled
            ? $"[{gpuInstancingToggleKey}] 4. GPU Instancing: ON ({switchableMaterials.Count} material)"
            : $"[{gpuInstancingToggleKey}] 4. GPU Instancing: OFF ({switchableMaterials.Count} material)";
        if (GUI.Button(new Rect(x, y, w, 24f), instText, gpuInstancingEnabled ? buttonOnStyle : buttonOffStyle))
        {
            ToggleGpuInstancing();
        }
        y += 27f;

        // 5. Static Batching (Info Status Build/Scene Load)
        GUI.color = staticBatchedRendererCount > 0 ? new Color(0.65f, 0.95f, 0.75f) : new Color(0.85f, 0.85f, 0.85f);
        GUI.Label(
            new Rect(x + 4f, y + 2f, w - 8f, 20f),
            $"5. Static Batching: {(staticBatchedRendererCount > 0 ? "AKTIF" : "NONAKTIF")} ({staticBatchedRendererCount}/{totalSceneRendererCount} mesh statis)",
            smallStyle);
        GUI.color = Color.white;
        y += 23f;

        // 6. Shadow Distance Real-time
        string shadowText = shadowDistanceOptimized
            ? $"[{shadowDistanceToggleKey}] 6. Bayangan: ON ({QualitySettings.shadowDistance:F0} m, {QualitySettings.shadowCascades} Cascade)"
            : $"[{shadowDistanceToggleKey}] 6. Bayangan: OFF ({QualitySettings.shadowDistance:F0} m, {QualitySettings.shadowCascades} Cascade)";
        if (GUI.Button(new Rect(x, y, w, 24f), shadowText, shadowDistanceOptimized ? buttonOnStyle : buttonOffStyle))
        {
            ToggleShadowDistanceOptimization();
        }
    }

    // ================= LOGIKA SWITCHER OPTIMASI =================

    public void ApplyAllBaselineOff(bool logChange)
    {
        RefreshSceneTargets();
        lodMode = LodSwitchMode.OffForceLod0;
        farClipOptimized = false;
        occlusionCullingEnabled = false;
        gpuInstancingEnabled = false;
        shadowDistanceOptimized = false;

        ApplyAllCurrentOptimizationStates();
        ResetDisplayedMeasurements();

        if (logChange)
        {
            Debug.Log("[PerformanceHUD] Switcher -> BASELINE (Semua optimasi runtime DIMATIKAN / kondisi Sebelum Optimasi).");
        }
    }

    public void ApplyAllOptimizationsOn(bool logChange)
    {
        RefreshSceneTargets();
        // Jika sebelumnya dari preset Optimasi Final (Shadow 0m / Bias 0.4), kembalikan parameter standar Semua ON (Bias 0.85, Shadow 30m)
        if (Mathf.Approximately(optimizedShadowDistance, 0f) && Mathf.Approximately(optimizedLodBias, 0.4f))
        {
            optimizedLodBias = 0.85f;
            optimizedFarClipPlane = 80f;
            optimizedShadowDistance = 30f;
            optimizedShadowCascades = 2;
        }

        lodMode = sceneLodGroups.Count > 0 ? LodSwitchMode.OnAutoDistance : LodSwitchMode.OffForceLod0;
        farClipOptimized = true;
        occlusionCullingEnabled = true;
        gpuInstancingEnabled = true;
        shadowDistanceOptimized = true;

        ApplyAllCurrentOptimizationStates();
        ResetDisplayedMeasurements();

        if (logChange)
        {
            Debug.Log("[PerformanceHUD] Switcher -> SEMUA OPTIMASI RUNTIME DIAKTIFKAN.");
        }
    }

    public void ApplyFinalOptimizationPreset(bool logChange)
    {
        RefreshSceneTargets();

        // Set parameter runtime sesuai konfigurasi Optimasi Final:
        // LOD Bias = 0.4, Far Clip = 80 (posisi OFF), Occlusion = OFF, GPU Instancing = ON, Shadow Distance = ON (0 m, 2 Cascade)
        optimizedLodBias = 0.4f;
        optimizedFarClipPlane = 80f;
        optimizedShadowDistance = 0f;
        optimizedShadowCascades = 2;

        lodMode = sceneLodGroups.Count > 0 ? LodSwitchMode.OnAutoDistance : LodSwitchMode.OffForceLod0;
        farClipOptimized = false;
        occlusionCullingEnabled = false;
        gpuInstancingEnabled = true;
        shadowDistanceOptimized = true;

        ApplyAllCurrentOptimizationStates();
        ResetDisplayedMeasurements();

        if (logChange)
        {
            Debug.Log("[PerformanceHUD] Switcher -> OPTIMASI FINAL DIAKTIFKAN (LOD Auto Bias=0.40, FarClip=OFF, Occlusion=OFF, GPUInst=ON, Shadow=0m/2c).");
        }
    }

    public void CycleLodMode()
    {
        RefreshLodGroups();
        if (sceneLodGroups.Count == 0)
        {
            Debug.LogWarning("[PerformanceHUD] Belum ada komponen LODGroup di scene. Jalankan menu 'Tools > Optimasi Kinerja > 1. Siapkan Semua Metode Optimasi' di Unity Editor terlebih dahulu.");
            lodMode = LodSwitchMode.OffForceLod0;
            return;
        }

        lodMode = lodMode switch
        {
            LodSwitchMode.OffForceLod0 => LodSwitchMode.OnAutoDistance,
            LodSwitchMode.OnAutoDistance => LodSwitchMode.OnForceLod1,
            _ => LodSwitchMode.OffForceLod0
        };

        ApplyLodState();
        ResetDisplayedMeasurements();
        Debug.Log($"[PerformanceHUD] [1] Mode LOD diubah ke: {lodMode} ({sceneLodGroups.Count} LODGroup, LOD Bias={QualitySettings.lodBias:F2}).");
    }

    public void ToggleFarClipOptimization()
    {
        RefreshCamerasAndStereoRigs();
        farClipOptimized = !farClipOptimized;
        ApplyFarClipState();
        ResetDisplayedMeasurements();
        Debug.Log($"[PerformanceHUD] [2] Optimasi Far Clipping Plane: {(farClipOptimized ? $"ON ({optimizedFarClipPlane:F0} m)" : "OFF (kembali ke jarak bawaan)")}.");
    }

    public void ToggleOcclusionCulling()
    {
        RefreshCamerasAndStereoRigs();
        occlusionCullingEnabled = !occlusionCullingEnabled;
        ApplyOcclusionState();
        ResetDisplayedMeasurements();
        Debug.Log($"[PerformanceHUD] [3] Occlusion Culling Kamera: {(occlusionCullingEnabled ? "ON" : "OFF")}.");
    }

    public void ToggleGpuInstancing()
    {
        gpuInstancingEnabled = !gpuInstancingEnabled;
        ApplyGpuInstancingState();
        ResetDisplayedMeasurements();
        Debug.Log($"[PerformanceHUD] [4] GPU Instancing: {(gpuInstancingEnabled ? "ON" : "OFF")} pada {switchableMaterials.Count} material.");
    }

    public void ToggleShadowDistanceOptimization()
    {
        shadowDistanceOptimized = !shadowDistanceOptimized;
        ApplyShadowState();
        ResetDisplayedMeasurements();
        Debug.Log(
            $"[PerformanceHUD] [6] Optimasi Shadow Distance: {(shadowDistanceOptimized ? "ON" : "OFF")} " +
            $"(Shadow Distance = {QualitySettings.shadowDistance:F0} m, Cascades = {QualitySettings.shadowCascades}).");
    }

    private void ToggleBaselineSnapshot()
    {
        if (hasSavedBaseline)
        {
            hasSavedBaseline = false;
            savedBaselineLabel = "";
            Debug.Log("[PerformanceHUD] Patokan Baseline dihapus.");
            return;
        }

        if (averageFrameTimeMs < 0f || peakTriangles < 0)
        {
            Debug.LogWarning("[PerformanceHUD] Tunggu 0,25 detik hingga angka terukur sebelum menyimpan Patokan Baseline.");
            return;
        }

        hasSavedBaseline = true;
        savedBaselineFrameMs = averageFrameTimeMs;
        savedBaselineTriangles = peakTriangles;
        savedBaselineBatches = peakBatches;
        savedBaselineLabel = BuildShortModeTag();

        Debug.Log(
            $"[PerformanceHUD] PATOKAN DISIMPAN [{savedBaselineLabel}] -> " +
            $"Frame time: {savedBaselineFrameMs:F2} ms | Puncak segitiga: {savedBaselineTriangles:N0} | Batches: {savedBaselineBatches:N0}.");
    }

    private void SyncInspectorParameterChangesLive()
    {
        if (lodMode == LodSwitchMode.OnAutoDistance && Mathf.Abs(appliedLodBias - optimizedLodBias) > 0.0001f)
        {
            ApplyLodState();
        }

        if (farClipOptimized && Mathf.Abs(appliedFarClip - optimizedFarClipPlane) > 0.01f)
        {
            ApplyFarClipState();
        }

        if (shadowDistanceOptimized &&
            (Mathf.Abs(appliedShadowDist - optimizedShadowDistance) > 0.01f ||
             appliedShadowCascades != optimizedShadowCascades))
        {
            ApplyShadowState();
        }
    }

    private void ApplyAllCurrentOptimizationStates()
    {
        ApplyLodState();
        ApplyFarClipState();
        ApplyOcclusionState();
        ApplyGpuInstancingState();
        ApplyShadowState();
    }

    private void ApplyLodState()
    {
        if (!originalGlobalsCaptured) CaptureOriginalGlobals();

        switch (lodMode)
        {
            case LodSwitchMode.OffForceLod0:
                QualitySettings.lodBias = originalLodBias;
                foreach (LODGroup lg in sceneLodGroups)
                {
                    if (lg != null) lg.ForceLOD(0);
                }
                break;

            case LodSwitchMode.OnAutoDistance:
                QualitySettings.lodBias = optimizedLodBias;
                appliedLodBias = optimizedLodBias;
                foreach (LODGroup lg in sceneLodGroups)
                {
                    if (lg != null) lg.ForceLOD(-1);
                }
                break;

            case LodSwitchMode.OnForceLod1:
                QualitySettings.lodBias = optimizedLodBias;
                foreach (LODGroup lg in sceneLodGroups)
                {
                    if (lg != null) lg.ForceLOD(1);
                }
                break;
        }
    }

    private void ApplyFarClipState()
    {
        // Perbarui StereoCameraRig terlebih dahulu karena StereoCameraRig.Update() menyalin farClip ke Camera_Left/Right tiap frame
        if (stereoRigFarClipField != null)
        {
            foreach (KeyValuePair<MonoBehaviour, float> kvp in originalStereoRigFarClips)
            {
                if (kvp.Key == null) continue;
                float targetFar = farClipOptimized ? Mathf.Min(kvp.Value, optimizedFarClipPlane) : kvp.Value;
                stereoRigFarClipField.SetValue(kvp.Key, targetFar);
            }
        }

        foreach (KeyValuePair<Camera, float> kvp in originalCameraFarClips)
        {
            Camera cam = kvp.Key;
            if (cam == null) continue;
            cam.farClipPlane = farClipOptimized ? Mathf.Min(kvp.Value, optimizedFarClipPlane) : kvp.Value;
        }
        appliedFarClip = optimizedFarClipPlane;
    }

    private void ApplyOcclusionState()
    {
        foreach (KeyValuePair<Camera, bool> kvp in originalCameraOcclusion)
        {
            if (kvp.Key == null) continue;
            kvp.Key.useOcclusionCulling = occlusionCullingEnabled;
        }
    }

    private void ApplyGpuInstancingState()
    {
        foreach (Material mat in switchableMaterials)
        {
            if (mat == null) continue;
            mat.enableInstancing = gpuInstancingEnabled;
        }
    }

    private void ApplyShadowState()
    {
        if (!originalGlobalsCaptured) CaptureOriginalGlobals();

        if (shadowDistanceOptimized)
        {
            QualitySettings.shadowDistance = optimizedShadowDistance;
            QualitySettings.shadowCascades = optimizedShadowCascades;
            appliedShadowDist = optimizedShadowDistance;
            appliedShadowCascades = optimizedShadowCascades;
        }
        else
        {
            QualitySettings.shadowDistance = originalShadowDistance;
            QualitySettings.shadowCascades = originalShadowCascades;
        }
    }

    // ================= DISCOVERY & PEMULIHAN STATE =================

    private void CaptureOriginalGlobals()
    {
        if (originalGlobalsCaptured)
        {
            return;
        }

        originalShadowDistance = QualitySettings.shadowDistance;
        originalShadowCascades = QualitySettings.shadowCascades;
        originalLodBias = QualitySettings.lodBias;
        originalGlobalsCaptured = true;
    }

    private void RestoreEngineGlobalsAndAssets()
    {
        if (originalGlobalsCaptured)
        {
            QualitySettings.shadowDistance = originalShadowDistance;
            QualitySettings.shadowCascades = originalShadowCascades;
            QualitySettings.lodBias = originalLodBias;
        }

        foreach (KeyValuePair<Material, bool> kvp in originalMaterialInstancing)
        {
            if (kvp.Key != null)
            {
                kvp.Key.enableInstancing = kvp.Value;
            }
        }
    }

    private void RefreshSceneTargets()
    {
        RefreshLodGroups();
        RefreshCamerasAndStereoRigs();
        RefreshMaterialsAndStaticBatchCounts();
    }

    private void RefreshLodGroups()
    {
        sceneLodGroups.Clear();
        LODGroup[] groups = FindObjectsOfType<LODGroup>(true);
        foreach (LODGroup g in groups)
        {
            if (g != null)
            {
                sceneLodGroups.Add(g);
            }
        }
    }

    private void RefreshCamerasAndStereoRigs()
    {
        Camera[] cameras = FindObjectsOfType<Camera>(true);
        foreach (Camera cam in cameras)
        {
            if (cam == null) continue;
            if (!originalCameraFarClips.ContainsKey(cam))
            {
                originalCameraFarClips[cam] = cam.farClipPlane;
            }
            if (!originalCameraOcclusion.ContainsKey(cam))
            {
                originalCameraOcclusion[cam] = cam.useOcclusionCulling;
            }
        }

        // Cari komponen StereoCameraRig tanpa ketergantungan kompilasi langsung
        MonoBehaviour[] behaviours = FindObjectsOfType<MonoBehaviour>(true);
        foreach (MonoBehaviour mb in behaviours)
        {
            if (mb == null) continue;
            Type t = mb.GetType();
            if (t.Name != "StereoCameraRig") continue;

            if (stereoRigFarClipField == null)
            {
                stereoRigFarClipField = t.GetField("farClip", BindingFlags.Public | BindingFlags.Instance);
            }

            if (stereoRigFarClipField != null && !originalStereoRigFarClips.ContainsKey(mb))
            {
                if (stereoRigFarClipField.GetValue(mb) is float farVal)
                {
                    originalStereoRigFarClips[mb] = farVal;
                }
            }
        }

        lastKnownCameraCount = Camera.allCamerasCount;
    }

    private void RefreshMaterialsAndStaticBatchCounts()
    {
        staticBatchedRendererCount = 0;
        totalSceneRendererCount = 0;

        MeshRenderer[] renderers = FindObjectsOfType<MeshRenderer>(false);
        foreach (MeshRenderer mr in renderers)
        {
            if (mr == null) continue;
            totalSceneRendererCount++;
            if (mr.isPartOfStaticBatch)
            {
                staticBatchedRendererCount++;
            }

            Material[] sharedMats = mr.sharedMaterials;
            if (sharedMats == null) continue;

            foreach (Material mat in sharedMats)
            {
                if (mat == null || mat.shader == null) continue;
                string shaderName = mat.shader.name;
                if (shaderName.StartsWith("UI/") || shaderName.Contains("TextMeshPro") || shaderName.Contains("Sprites/"))
                {
                    continue;
                }

                if (!originalMaterialInstancing.ContainsKey(mat))
                {
                    originalMaterialInstancing[mat] = mat.enableInstancing;
                    switchableMaterials.Add(mat);
                }
            }
        }
    }

    private bool AnyCameraUsesOcclusion()
    {
        foreach (KeyValuePair<Camera, bool> kvp in originalCameraOcclusion)
        {
            if (kvp.Key != null && kvp.Key.enabled && kvp.Key.useOcclusionCulling)
            {
                return true;
            }
        }
        return false;
    }

    private bool AnySwitchableMaterialInstanced()
    {
        foreach (Material mat in switchableMaterials)
        {
            if (mat != null && mat.enableInstancing)
            {
                return true;
            }
        }
        return false;
    }

    private float GetRepresentativeCameraFarClip()
    {
        Camera main = Camera.main;
        if (main != null) return main.farClipPlane;

        foreach (KeyValuePair<Camera, float> kvp in originalCameraFarClips)
        {
            if (kvp.Key != null && kvp.Key.enabled)
            {
                return kvp.Key.farClipPlane;
            }
        }
        return optimizedFarClipPlane;
    }

    private void ResetSamplingAccumulators()
    {
        windowElapsed = 0f;
        frameTimeTotalMs = 0f;
        frameSamples = 0;
        trianglePeak = 0;
        batchesPeak = 0;
        drawCallsPeak = 0;
        shadowCastersPeak = 0;
    }

    private void ResetDisplayedMeasurements()
    {
        ResetSamplingAccumulators();
        averageFrameTimeMs = -1f;
        peakTriangles = -1;
        peakBatches = -1;
        peakDrawCalls = -1;
        peakShadowCasters = -1;
    }

    // ================= FORMATTING & PENCATATAN CONSOLE =================

    private string FormatFrameTimeValueLine()
    {
        if (averageFrameTimeMs < 0f)
        {
            return "Frame time: mengumpulkan data...";
        }
        return $"Frame time: {averageFrameTimeMs:F2} ms / {frameBudgetMs:F2} ms";
    }

    private string FormatFrameTimeStatusLine()
    {
        if (averageFrameTimeMs < 0f)
        {
            return "Status frame: menunggu sampel...";
        }
        string status = averageFrameTimeMs <= frameBudgetMs ? "DALAM ANGGARAN" : "MELEBIHI ANGGARAN";
        return $"  → Status: {status}";
    }

    private string FormatTrianglesValueLine()
    {
        if (!triangles.Valid)
        {
            return "Segitiga scene: counter tidak tersedia";
        }
        if (peakTriangles < 0)
        {
            return "Segitiga scene: mengumpulkan data...";
        }
        return $"Segitiga (puncak): {peakTriangles:N0} / {triangleBudget:N0}";
    }

    private string FormatTrianglesStatusLine()
    {
        if (!triangles.Valid || peakTriangles < 0)
        {
            return "Status segitiga: menunggu sampel...";
        }
        string status = peakTriangles <= triangleBudget ? "DALAM ANGGARAN" : "MELEBIHI ANGGARAN";
        return $"  → Status: {status}";
    }

    private static string FormatMilliseconds(ProfilerRecorder recorder)
    {
        if (!recorder.Valid)
        {
            return "tidak tersedia";
        }

        return $"{recorder.LastValue / 1_000_000.0:F2} ms";
    }

    private string BuildShortModeTag()
    {
        List<string> active = new List<string>();
        if (lodMode == LodSwitchMode.OnAutoDistance) active.Add("LOD-Auto");
        else if (lodMode == LodSwitchMode.OnForceLod1) active.Add("LOD1");
        if (farClipOptimized) active.Add($"Far{optimizedFarClipPlane:F0}m");
        if (occlusionCullingEnabled) active.Add("Occ");
        if (gpuInstancingEnabled) active.Add("Inst");
        if (shadowDistanceOptimized) active.Add($"Shad{optimizedShadowDistance:F0}m");

        return active.Count == 0 ? "BASELINE-OFF" : string.Join("+", active);
    }

    private string BuildActiveOptimizationSummary()
    {
        List<string> active = new List<string>();
        if (lodMode == LodSwitchMode.OnAutoDistance) active.Add("LOD(Auto)");
        else if (lodMode == LodSwitchMode.OnForceLod1) active.Add("LOD(Force1)");
        if (farClipOptimized) active.Add($"FarClip({GetRepresentativeCameraFarClip():F0}m)");
        if (occlusionCullingEnabled) active.Add("Occlusion");
        if (gpuInstancingEnabled) active.Add("GPUInst");
        if (staticBatchedRendererCount > 0) active.Add("StaticBatch");
        if (shadowDistanceOptimized) active.Add($"Shadow({QualitySettings.shadowDistance:F0}m/{QualitySettings.shadowCascades}c)");

        return active.Count == 0 ? "BASELINE (Semua Optimasi Runtime OFF)" : string.Join(", ", active);
    }

    private void RecordMeasurement()
    {
        if (averageFrameTimeMs < 0f || peakTriangles < 0)
        {
            Debug.LogWarning("[PerformanceHUD] Data belum siap; tunggu 0,25 detik setelah pindah mode lalu catat lagi.");
            return;
        }

        string cpu = FormatMilliseconds(cpuMainThreadTime);
        string gpu = FormatMilliseconds(gpuFrameTime);
        string camInfo = GetActiveCameraTransformSummary();

        StringBuilder sb = new StringBuilder();
        sb.Append($"[PerformanceHUD] Mode=[{BuildActiveOptimizationSummary()}] | ");
        sb.Append($"Frame time rata-rata: {averageFrameTimeMs:F2} ms (target {frameBudgetMs:F2} ms) | ");
        sb.Append($"Puncak segitiga: {peakTriangles:N0} (anggaran {triangleBudget:N0}) | ");
        sb.Append($"Batches: {(peakBatches >= 0 ? peakBatches.ToString("N0") : "-")} | ");
        sb.Append($"Draw Calls: {(peakDrawCalls >= 0 ? peakDrawCalls.ToString("N0") : "-")} | ");
        sb.Append($"Shadow Casters: {(peakShadowCasters >= 0 ? peakShadowCasters.ToString("N0") : "-")} | ");
        sb.Append($"CPU main: {cpu} | GPU: {gpu} | {camInfo}");

        if (hasSavedBaseline)
        {
            long triDiff = peakTriangles - savedBaselineTriangles;
            float triPct = savedBaselineTriangles > 0 ? (triDiff * 100f / savedBaselineTriangles) : 0f;
            float msDiff = averageFrameTimeMs - savedBaselineFrameMs;
            sb.Append($" | Selisih vs Patokan [{savedBaselineLabel}]: {msDiff:+0.00;-0.00;0.00} ms, Segitiga {triDiff:+#,0;-#,0;0} ({triPct:+0.0;-0.0;0.0}%).");
        }

        Debug.Log(sb.ToString());
    }

    private string GetActiveCameraTransformSummary()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            foreach (KeyValuePair<Camera, float> kvp in originalCameraFarClips)
            {
                if (kvp.Key != null && kvp.Key.enabled && kvp.Key.gameObject.activeInHierarchy)
                {
                    cam = kvp.Key;
                    break;
                }
            }
        }

        if (cam == null)
        {
            return "Kamera: tidak terdeteksi";
        }

        Vector3 p = cam.transform.position;
        Vector3 r = cam.transform.eulerAngles;
        return $"Kamera '{cam.name}' pos=({p.x:F2}, {p.y:F2}, {p.z:F2}) rot=({r.x:F1}, {r.y:F1}, {r.z:F1})";
    }

    private void EnsureStyles()
    {
        if (labelStyle != null)
        {
            return;
        }

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            normal = { textColor = Color.white }
        };

        smallStyle = new GUIStyle(labelStyle)
        {
            fontSize = 11,
            wordWrap = true
        };

        titleStyle = new GUIStyle(labelStyle)
        {
            fontStyle = FontStyle.Bold,
            fontSize = 14
        };

        sectionStyle = new GUIStyle(labelStyle)
        {
            fontStyle = FontStyle.Bold,
            fontSize = 12,
            normal = { textColor = new Color(0.7f, 0.88f, 1f) }
        };

        Texture2D texOn = MakeSolidTexture(new Color(0.14f, 0.44f, 0.22f, 0.95f));
        Texture2D texOnHover = MakeSolidTexture(new Color(0.18f, 0.54f, 0.28f, 0.98f));
        Texture2D texOff = MakeSolidTexture(new Color(0.22f, 0.16f, 0.16f, 0.92f));
        Texture2D texOffHover = MakeSolidTexture(new Color(0.32f, 0.20f, 0.20f, 0.96f));
        Texture2D texAction = MakeSolidTexture(new Color(0.18f, 0.24f, 0.34f, 0.95f));
        Texture2D texActionHover = MakeSolidTexture(new Color(0.25f, 0.33f, 0.46f, 0.98f));

        buttonOnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 11,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(8, 6, 2, 2),
            normal = { background = texOn, textColor = new Color(0.88f, 1f, 0.9f) },
            hover = { background = texOnHover, textColor = Color.white },
            active = { background = texOnHover, textColor = Color.white }
        };

        buttonOffStyle = new GUIStyle(buttonOnStyle)
        {
            normal = { background = texOff, textColor = new Color(1f, 0.85f, 0.85f) },
            hover = { background = texOffHover, textColor = Color.white },
            active = { background = texOffHover, textColor = Color.white }
        };

        actionButtonStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 10,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(3, 3, 2, 2),
            normal = { background = texAction, textColor = Color.white },
            hover = { background = texActionHover, textColor = Color.white },
            active = { background = texActionHover, textColor = Color.white }
        };
    }

    private static Texture2D MakeSolidTexture(Color color)
    {
        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        Color[] pixels = { color, color, color, color };
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static void DisposeRecorder(ref ProfilerRecorder recorder)
    {
        if (recorder.Valid)
        {
            recorder.Dispose();
        }
    }
}
