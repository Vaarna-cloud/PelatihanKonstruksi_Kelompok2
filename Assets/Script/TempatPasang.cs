using UnityEngine;

// Satu tempat pasang steel (baris 2, kolom 2-5 crane). Punya 2 ujung (2 collider trigger = kotak hijau).
// Poin tiap ujung dikumpulkan ImpactWrench dan TERSIMPAN walau wrench dilepas.
// ID detektor diacak oleh ManajerPemasangan; steel hanya bisa dipasang kalau ID-nya sama.
public class TempatPasang : MonoBehaviour
{
    [Header("Ujung Steel (collider trigger, anak objek ini)")]
    public Collider ujungA;                          // Kotak hijau ujung pertama
    public Collider ujungB;                          // Kotak hijau ujung kedua
    public string namaA = "Ujung A";                 // Label teks progres
    public string namaB = "Ujung B";
    [Min(1f)] public float poinTarget = 200f;        // Poin agar satu ujung penuh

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