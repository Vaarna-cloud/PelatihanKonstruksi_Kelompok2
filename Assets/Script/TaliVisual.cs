using UnityEngine;

// Tali visual murni (garis lurus, tanpa fisika/pendulum): menghubungkan tiap pasangan Sumber -> Tujuan.
// Panjang otomatis menyesuaikan jarak. Contoh: 2 tali dari crane ke hook.
// Tiap pasangan dibuatkan LineRenderer sendiri (anak objek ini) saat Play.
[DefaultExecutionOrder(200)] // Paling akhir: tali digambar setelah crane, hook & tracker selesai bergerak
public class TaliVisual : MonoBehaviour
{
    [System.Serializable]
    public class PasanganTali
    {
        public string nama = "Tali";                       // Label di Inspector
        public Transform sumber;                           // Ujung 1 (mis. crane)
        public Vector3 offsetSumber = Vector3.zero;        // Geser ujung 1 (lokal terhadap sumber)
        public Transform tujuan;                           // Ujung 2 (mis. hook)
        public Vector3 offsetTujuan = Vector3.zero;        // Geser ujung 2 (lokal terhadap tujuan)
    }

    [Header("Daftar Tali")]
    public PasanganTali[] daftarTali = new PasanganTali[] { new PasanganTali(), new PasanganTali() };

    [Header("Visual Tali")]
    public Material materialTali;                          // Kosong = dibuatkan otomatis (Lit, berwarna warnaTali)
    public Color warnaTali = new Color(0.1f, 0.1f, 0.1f);
    [Min(0.001f)] public float lebarTali = 0.03f;
    public bool bayangan = true;                           // Tali melempar & menerima bayangan (butuh shader Lit)

    private LineRenderer[] garis;                          // Satu LineRenderer per pasangan
    private Material materialOtomatis;                     // Material buatan sendiri (dibersihkan saat objek dihancurkan)

    void Awake()
    {
        Material mat = materialTali;
        if (mat == null) { materialOtomatis = BuatMaterialDefault(); mat = materialOtomatis; } // Tanpa material tali berwarna ungu

        int n = daftarTali != null ? daftarTali.Length : 0;
        garis = new LineRenderer[n];
        for (int i = 0; i < n; i++)
        {
            GameObject go = new GameObject("Tali_" + i);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.sharedMaterial = mat;
            lr.startColor = warnaTali;
            lr.endColor = warnaTali;
            lr.widthMultiplier = lebarTali;
            lr.alignment = LineAlignment.View;
            lr.shadowCastingMode = bayangan ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = bayangan;
            lr.enabled = false; // Nyala setelah ujungnya lengkap
            garis[i] = lr;
        }
    }

    // Material default kalau materialTali kosong
    Material BuatMaterialDefault()
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        Material m = new Material(sh);
        m.color = warnaTali;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", warnaTali); // URP memakai _BaseColor
        return m;
    }

    // LateUpdate: setelah crane/hook selesai bergerak di Update
    void LateUpdate()
    {
        if (garis == null) return;
        for (int i = 0; i < garis.Length; i++)
        {
            PasanganTali p = daftarTali[i];
            LineRenderer lr = garis[i];
            if (p == null || p.sumber == null || p.tujuan == null) { lr.enabled = false; continue; } // Ujung belum lengkap

            lr.enabled = true;
            lr.SetPosition(0, Titik(p.sumber, p.offsetSumber));
            lr.SetPosition(1, Titik(p.tujuan, p.offsetTujuan));
        }
    }

    static Vector3 Titik(Transform t, Vector3 offset)
    {
        return t.position + t.rotation * offset; // Offset ikut rotasi objek
    }

    void OnDestroy()
    {
        if (materialOtomatis != null) Destroy(materialOtomatis);
    }

    // Pratinjau tali di Scene view tanpa Play
    void OnDrawGizmosSelected()
    {
        if (daftarTali == null) return;
        Gizmos.color = warnaTali;
        foreach (PasanganTali p in daftarTali)
        {
            if (p == null || p.sumber == null || p.tujuan == null) continue;
            Gizmos.DrawLine(Titik(p.sumber, p.offsetSumber), Titik(p.tujuan, p.offsetTujuan));
        }
    }
}