using UnityEngine;

// Satu tempat pasang steel (baris 2, kolom 2-5 crane). Punya 2 ujung (2 collider trigger = kotak hijau).
// Poin tiap ujung dikumpulkan ImpactWrench dan TERSIMPAN walau wrench dilepas.
// ID detektor diacak oleh ManajerPemasangan; steel hanya bisa dipasang kalau ID-nya sama.
// Baut (opsional): tiap ujung punya daftar baut. Baut muncul berurutan sesuai progres ujung itu
// (mis. 8 baut = tiap 12,5%). Animasi masuknya ada di Animator milik baut (di luar script):
// script hanya mengaktifkan objek baut, lalu Animator memutar clip-nya sekali.
// DUA LAPIS: bagian DATA (poin, persen, TambahPoin) tidak menyentuh baut/suara. Bagian TAMPILAN BAUT
// (SinkronkanBaut di Update) hanya MEMBACA poin lalu menyalakan baut + suara; ia tidak mengubah poin.
public class TempatPasang : MonoBehaviour
{
    [Header("Ujung Steel (collider trigger, anak objek ini)")]
    public Collider ujungA;                          // Kotak hijau ujung pertama
    public Collider ujungB;                          // Kotak hijau ujung kedua
    public string namaA = "Ujung A";                 // Label teks progres
    public string namaB = "Ujung B";
    [Min(1f)] public float poinTarget = 200f;        // Poin agar satu ujung penuh

    [Header("Baut (opsional, kosong = tanpa baut)")]
    [Tooltip("Objek baut ujung A (nonaktif otomatis saat mulai). Muncul sesuai urutan daftar, rata di sepanjang progres ujung A.")]
    public GameObject[] bautA;
    [Tooltip("Objek baut ujung B (sama seperti ujung A).")]
    public GameObject[] bautB;
    public AudioClip suaraBaut;                      // Suara tiap baut muncul (kosong = tanpa suara)
    [Range(0f, 1f)] public float volumeSuaraBaut = 1f; // Volume suara baut

    [Header("Dudukan")]
    [Tooltip("Titik pas steel saat terpasang (posisi & rotasi akhir steel).")]
    public Transform titikDuduk;

    [Header("Gizmo")]
    public Color warnaGizmo = new Color(0f, 1f, 0f, 0.35f);

    [Header("Info (diisi otomatis)")]
    public int idDetektor = 0;                       // ID acak (diatur manajer)
    [HideInInspector] public int kolomCrane = 0;     // 1..4 (diatur manajer sesuai urutan)
    [HideInInspector] public bool terpasang = false; // Steel sudah terpasang & tali dicopot

    private float poinA = 0f, poinB = 0f;            // Poin tersimpan
    private int munculA = 0, munculB = 0;            // Jumlah baut yang sudah muncul per ujung

    void Awake()
    {
        SembunyikanBaut(); // Baut awalnya tidak ada
    }

    // Lapis tampilan: selaraskan baut dengan poin terbaru (poin dihitung di tempat lain)
    void Update()
    {
        SinkronkanBaut(0);
        SinkronkanBaut(1);
    }

    // Kedua ujung penuh?
    public bool Selesai { get { return Penuh(0) && Penuh(1); } }

    // Collider ini ujung yang mana? 0 = A, 1 = B, -1 = bukan milik tempat ini
    public int IndeksUjung(Collider c)
    {
        if (c == null) return -1;
        if (c == ujungA) return 0;
        if (c == ujungB) return 1;
        return -1;
    }

    public bool Penuh(int ujung) { return Poin(ujung) >= poinTarget; }
    public float Poin(int ujung) { return ujung == 0 ? poinA : poinB; }
    public float Persen(int ujung) { return Mathf.Clamp01(Poin(ujung) / Mathf.Max(1f, poinTarget)) * 100f; }

    // Tambah poin ke satu ujung (dibatasi target)
    public void TambahPoin(int ujung, float jumlah)
    {
        float baru = Mathf.Min(poinTarget, Poin(ujung) + Mathf.Max(0f, jumlah));
        if (ujung == 0) poinA = baru; else poinB = baru;
    }

    // Selaraskan baut dengan poin (urut daftar, rata sepanjang progres ujung).
    // Poin naik = munculkan baut baru (+ suara). Poin turun (reset) = sembunyikan baut yang kelebihan.
    void SinkronkanBaut(int ujung)
    {
        GameObject[] daftar = ujung == 0 ? bautA : bautB;
        if (daftar == null || daftar.Length == 0) return; // Tanpa baut: pasang biasa

        int seharusnya = Mathf.Clamp(Mathf.FloorToInt(Poin(ujung) / Mathf.Max(1f, poinTarget) * daftar.Length + 0.0001f), 0, daftar.Length);
        int sudah = ujung == 0 ? munculA : munculB;
        if (seharusnya == sudah) return; // Sudah selaras

        for (int i = sudah; i < seharusnya; i++) // Bisa lebih dari satu kalau lompatan poin besar
        {
            if (daftar[i] == null) continue;
            daftar[i].SetActive(true); // Animator baut langsung memutar clip sekali
            if (suaraBaut != null) AudioSource.PlayClipAtPoint(suaraBaut, daftar[i].transform.position, volumeSuaraBaut);
        }

        for (int i = seharusnya; i < sudah; i++) // Poin turun (reset): sembunyikan baut yang kelebihan
        {
            if (daftar[i] != null) daftar[i].SetActive(false);
        }

        if (ujung == 0) munculA = seharusnya; else munculB = seharusnya;
    }

    // Matikan semua baut dan ulang hitungan
    void SembunyikanBaut()
    {
        munculA = 0;
        munculB = 0;
        if (bautA != null) foreach (var b in bautA) if (b != null) b.SetActive(false);
        if (bautB != null) foreach (var b in bautB) if (b != null) b.SetActive(false);
    }

    // Teks progres kedua ujung, mis. "Ujung A 45%  |  Ujung B 0%"
    public string TeksProgres()
    {
        return namaA + " " + Persen(0).ToString("0") + "%  |  " + namaB + " " + Persen(1).ToString("0") + "%";
    }

    // Kosongkan lagi (dipakai saat reset)
    public void KembalikanAwal()
    {
        terpasang = false;
        poinA = 0f;
        poinB = 0f;
        // Baut hilang lagi otomatis lewat SinkronkanBaut di Update (muncul lagi dari awal saat dipasang ulang)
    }

    // Kotak hijau & label ID di Scene view
    void OnDrawGizmos()
    {
        GambarKotak(ujungA);
        GambarKotak(ujungB);
#if UNITY_EDITOR
        Transform t = titikDuduk != null ? titikDuduk : transform;
        UnityEditor.Handles.Label(t.position + Vector3.up * 0.5f, "ID detektor: " + idDetektor);
#endif
    }

    void GambarKotak(Collider c)
    {
        BoxCollider b = c as BoxCollider;
        if (b == null) return;
        Gizmos.matrix = b.transform.localToWorldMatrix;
        Gizmos.color = warnaGizmo;
        Gizmos.DrawCube(b.center, b.size);
        Gizmos.color = new Color(warnaGizmo.r, warnaGizmo.g, warnaGizmo.b, 1f);
        Gizmos.DrawWireCube(b.center, b.size);
        Gizmos.matrix = Matrix4x4.identity;
    }
}