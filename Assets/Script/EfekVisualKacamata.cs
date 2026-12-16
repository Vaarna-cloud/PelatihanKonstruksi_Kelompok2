using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(ItemEquip))] // Pastikan objek ini selalu punya ItemEquip
public class EfekVisualKacamata : MonoBehaviour
{
    [System.Serializable]
    public class AreaEfek
    {
        public string nama = "Area"; // Nama area untuk identifikasi
        public Collider area; // Collider pemicu (dicek posisinya)
        public Color targetWarnaOverlay = Color.white; // Warna RGB target overlay kamera
        [Range(0f, 1f)] public float targetAlphaOverlay = 0.8f; // Opasitas maksimal overlay

        public Color targetWarnaObjek = Color.white; // Warna RGB target lensa fisik
        [Range(0f, 1f)] public float targetAlphaObjek = 1f; // Opasitas maksimal lensa fisik

        public float durasiMasuk = 1f; // Detik fade in ke target
        public float durasiKeluar = 1f; // Detik fade out ke normal
    }

    [Header("Referensi")]
    public Inventaris inventaris; // Referensi ke script Inventaris di Figure
    public Image overlayKamera; // Image UI full-screen untuk efek kacamata

    [Header("Warna Normal (Baseline)")]
    public Color warnaNormalOverlay = Color.white; // Warna dasar UI (hanya RGB)
    [Range(0f, 1f)] public float alphaNormalOverlay = 1f; // Alpha dasar UI saat di luar area
    public Color warnaNormalObjek = Color.white; // Warna dasar lensa (hanya RGB)
    [Range(0f, 1f)] public float alphaNormalObjek = 1f; // Alpha dasar lensa saat di luar area

    [Header("Objek Fisik yang Berubah (2 lensa)")]
    public Renderer[] objekFisik; // Daftar renderer lensa yang warnanya diubah
    [Tooltip("Urutan slot material lensa di renderer (mulai dari 0). Lihat daftar Materials di Mesh Renderer. -1 = semua material diubah.")]
    public int indeksMaterialLensa = -1; // Untuk 1 objek dengan 2 material: isi slot milik lensa
    public string namaPropertyWarna = "_Color"; // Nama properti shader (Standar = _Color, URP = _BaseColor)

    [Header("Area Efek")]
    public AreaEfek[] daftarArea; // Daftar area yang mempengaruhi efek

    // ===== State internal =====
    private ItemEquip itemEquip; // Komponen item equip
    private bool terEquip = false; // Status apakah sedang dipakai di slot mata

    // State transisi
    private float alphaOverlaySaatIni = 0f; // Alpha UI saat frame ini
    private float alphaObjekSaatIni = 0f; // Alpha lensa saat frame ini
    private Color warnaOverlaySaatIni; // Warna RGB UI saat frame ini
    private Color warnaObjekSaatIni; // Warna RGB lensa saat frame ini

    private int indeksAreaAktif = -1; // Area yang saat ini mempengaruhi
    private int indeksAreaTerakhir = -1; // Area terakhir (untuk durasi keluar)

    private MaterialPropertyBlock mpb; // Untuk ubah warna tanpa instansiasi material

    void Awake()
    {
        itemEquip = GetComponent<ItemEquip>(); // Ambil komponen otomatis
        mpb = new MaterialPropertyBlock(); // Inisialisasi properti block

        // Inisialisasi state awal dengan warna & alpha normal
        warnaOverlaySaatIni = warnaNormalOverlay; // Set warna awal UI
        alphaOverlaySaatIni = alphaNormalOverlay; // Set alpha awal UI
        warnaObjekSaatIni = warnaNormalObjek; // Set warna awal lensa
        alphaObjekSaatIni = alphaNormalObjek; // Set alpha awal lensa

        TerapkanSemua(); // Terapkan visual awal

        if (overlayKamera != null)
        {
            overlayKamera.gameObject.SetActive(false); // Mulai dengan UI mati (belum equip)
        }
    }

    void Update()
    {
        // 1. Cek status equip (hanya untuk nyalain/matiin UI Image)
        bool equipSekarang = inventaris != null && inventaris.mata == itemEquip;
        if (equipSekarang != terEquip)
        {
            terEquip = equipSekarang; // Simpan status
            if (overlayKamera != null)
                overlayKamera.gameObject.SetActive(terEquip); // UI nyala hanya jika di-equip
        }

        // 2. Deteksi Area (cek posisi masuk/keluar)
        indeksAreaAktif = CariAreaAktif(); // Cari apakah ada area yang aktif
        if (indeksAreaAktif >= 0)
            indeksAreaTerakhir = indeksAreaAktif; // Ingat area ini untuk durasi keluar

        // 3. Tentukan Target Alpha & Durasi
        bool diDalamArea = indeksAreaAktif >= 0;
        float targetAlphaOverlay = alphaNormalOverlay; // Target default: alpha normal UI
        float targetAlphaObjek = alphaNormalObjek; // Target default: alpha normal lensa
        float durasi = 1f; // Durasi default

        if (diDalamArea)
        {
            // Jika di dalam area, update warna target SEKARANG (agar langsung berubah warnanya)
            AreaEfek a = daftarArea[indeksAreaAktif];
            targetAlphaOverlay = a.targetAlphaOverlay;
            targetAlphaObjek = a.targetAlphaObjek;
            warnaOverlaySaatIni = a.targetWarnaOverlay; // Set warna UI saat ini ke target area
            warnaObjekSaatIni = a.targetWarnaObjek; // Set warna lensa saat ini ke target area
            durasi = a.durasiMasuk;
        }
        else
        {
            // Jika di luar area, warna DIBIARKAN (tetap warna area terakhir)
            // Hanya alpha yang bergerak mundur ke normal.
            if (indeksAreaTerakhir >= 0 && indeksAreaTerakhir < daftarArea.Length)
                durasi = daftarArea[indeksAreaTerakhir].durasiKeluar;
        }

        // 4. Rumus Transisi Alpha (Persis HazardArea)
        if (durasi <= 0f)
        {
            alphaOverlaySaatIni = targetAlphaOverlay;
            alphaObjekSaatIni = targetAlphaObjek;
        }
        else
        {
            // Kecepatan perubahan = (Target Maksimal / Durasi) * deltaTime
            float langkahOverlay = (targetAlphaOverlay > 0 ? targetAlphaOverlay : 1f) / durasi * Time.deltaTime;
            float langkahObjek = (targetAlphaObjek > 0 ? targetAlphaObjek : 1f) / durasi * Time.deltaTime;

            // Gerakkan alpha mendekati target
            alphaOverlaySaatIni = Mathf.MoveTowards(alphaOverlaySaatIni, targetAlphaOverlay, langkahOverlay);
            alphaObjekSaatIni = Mathf.MoveTowards(alphaObjekSaatIni, targetAlphaObjek, langkahObjek);
        }

        // 5. Terapkan ke Visual
        TerapkanSemua(); // Update semua visual
    }

    int CariAreaAktif()
    {
        if (daftarArea == null || daftarArea.Length == 0) return -1; // Tidak ada area

        // Cek dari Figure kalau di equip, kalau tidak dari posisi kacamata
        Vector3 posisiAcuan = terEquip && inventaris != null && inventaris.figure != null
            ? inventaris.figure.position // Pakai posisi karakter
            : transform.position; // Pakai posisi kacamata di lantai

        int hasil = -1; // Default tidak ada area
        for (int i = 0; i < daftarArea.Length; i++)
        {
            Collider col = daftarArea[i].area; // Ambil collider area
            if (col == null) continue; // Skip jika kosong
            // Cek apakah posisi acuan ada di dalam collider
            if (col.ClosestPoint(posisiAcuan) == posisiAcuan) hasil = i;
        }
        return hasil; // Kembalikan area terakhir yang cocok
    }

    void TerapkanSemua()
    {
        // Terapkan ke UI Overlay
        if (overlayKamera != null)
        {
            Color c = warnaOverlaySaatIni; // Ambil warna saat ini (bisa tetap warna area)
            c.a = terEquip ? alphaOverlaySaatIni : 0f; // Alpha UI hanya aktif kalau ter-equip
            overlayKamera.color = c; // Set warna UI
        }

        // Terapkan ke Objek Fisik
        if (objekFisik != null)
        {
            foreach (Renderer r in objekFisik) // Loop semua lensa
            {
                if (r == null) continue; // Skip jika kosong
                int jumlah = r.sharedMaterials.Length; // Jumlah slot material
                bool satuSlot = indeksMaterialLensa >= 0 && indeksMaterialLensa < jumlah; // Hanya 1 slot?
                if (satuSlot) r.GetPropertyBlock(mpb, indeksMaterialLensa); // Ambil properti block slot lensa
                else r.GetPropertyBlock(mpb); // Ambil properti block seluruh renderer

                Color c = warnaObjekSaatIni; // Ambil warna saat ini (bisa tetap warna area)
                c.a = alphaObjekSaatIni; // Update alpha-nya

                mpb.SetColor(namaPropertyWarna, c); // Set warna baru
                if (satuSlot) r.SetPropertyBlock(mpb, indeksMaterialLensa); // Terapkan hanya ke slot lensa
                else r.SetPropertyBlock(mpb); // Terapkan ke semua material
            }
        }
    }

    public void ResetEfek()
    {
        // Instan balik ke kondisi normal saat ini (buat fungsi Lap)
        alphaOverlaySaatIni = alphaNormalOverlay; // Balik ke alpha normal UI
        alphaObjekSaatIni = alphaNormalObjek; // Balik ke alpha normal lensa
        warnaOverlaySaatIni = warnaNormalOverlay; // Balik warna UI normal
        warnaObjekSaatIni = warnaNormalObjek; // Balik warna lensa normal

        TerapkanSemua(); // Terapkan instan
    }
}