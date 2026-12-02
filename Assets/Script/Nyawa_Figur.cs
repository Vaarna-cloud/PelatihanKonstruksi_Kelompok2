using UnityEngine;

public class Nyawa_Figur : MonoBehaviour
{
    [Header("Referensi (Otomatis dari Figure)")]
    public Penggerak_Figur penggerak;                             // Referensi script gerakan karakter

    [Header("Health")]
    public float healthMaks = 100f;                               // HP maksimal
    public float healthSaatIni = 100f;                            // HP saat ini

    [Header("Fall Damage (Berdasarkan Kecepatan Jatuh)")]
    [Min(0f)] public float damageAwal = 10f;                      // Damage dasar saat ambang awal tercapai
    [Range(0f, 1f)] public float persenKecepatanAwalDamage = 0.8f; // Damage mulai pada 70% kecepatan acuan
    [Min(0.001f)] public float kenaikanPersenKecepatan = 0.05f;    // Setiap kenaikan 10% menambah satu tingkat
    [Min(1f)] public float pengaliDamage = 1.1f;                  // Pengali damage setiap tingkat

    private bool sebelumnyaDiTanah = true;                        // Untuk mendeteksi pendaratan baru

    void Start()
    {
        healthSaatIni = healthMaks;                               // Mulai dengan HP penuh

        if (penggerak == null)
            penggerak = GetComponent<Penggerak_Figur>();          // Cari script gerakan otomatis

        if (penggerak == null)
        {
            Debug.LogError("[Nyawa_Figur] Penggerak_Figur tidak ditemukan!");
            enabled = false;
            return;
        }

        sebelumnyaDiTanah = penggerak.DiTanah;                   // Ambil kondisi tanah awal
    }

    void Update()
    {
        if (penggerak == null) return;

        bool sekarangDiTanah = penggerak.DiTanah;                 // Baca kondisi tanah terbaru

        if (!sebelumnyaDiTanah && sekarangDiTanah)
            ProsesMendarat();                                     // Hitung damage ketika baru mendarat

        sebelumnyaDiTanah = sekarangDiTanah;                     // Simpan kondisi untuk frame berikutnya
    }

    void ProsesMendarat()
    {
        float kecepatanJatuh = penggerak.KecepatanJatuhTerakhir;  // Ambil kecepatan benturan aktual

        // Kecepatan acuan = besar gravitasi x 1 detik
        float kecepatanAcuan = Mathf.Abs(penggerak.gravitasi) * 1f;

        if (kecepatanAcuan <= 0f) return;                         // Hindari pembagian dengan nol

        // Ubah kecepatan benturan menjadi persentase dari acuan
        float persentaseKecepatan = kecepatanJatuh / kecepatanAcuan;

        // Belum mencapai ambang awal = tidak mendapatkan damage
        if (persentaseKecepatan < persenKecepatanAwalDamage)
            return;

        // Hitung berapa tingkat kenaikan yang sudah dicapai
        float selisihPersen = persentaseKecepatan - persenKecepatanAwalDamage;

        int jumlahPengali = Mathf.FloorToInt(
            (selisihPersen + 0.00001f) / kenaikanPersenKecepatan
        );

        // Hitung damage berdasarkan jumlah tingkat yang dicapai
        float damage = damageAwal * Mathf.Pow(pengaliDamage, jumlahPengali);

        // Kurangi HP dan pastikan tidak kurang dari nol
        healthSaatIni = Mathf.Max(0f, healthSaatIni - damage);

        Debug.Log(
            $"[Nyawa] Mendarat! " +
            $"Kecepatan jatuh={kecepatanJatuh:F2} m/s | " +
            $"Kecepatan acuan={kecepatanAcuan:F2} m/s | " +
            $"Persentase={persentaseKecepatan * 100f:F1}% | " +
            $"Tingkat pengali={jumlahPengali} | " +
            $"Damage={damage:F2} | " +
            $"Sisa HP={healthSaatIni:F1}"
        );

        if (healthSaatIni <= 0f)
            Debug.Log("[Nyawa] Karakter Mati (HP 0)");
    }

    // Dipanggil hazard untuk mengurangi HP (tidak memicu fall damage)
    public void KurangiHealth(float jumlah)
    {
        if (jumlah <= 0f) return;                                // Tidak ada damage
        healthSaatIni = Mathf.Max(0f, healthSaatIni - jumlah);  // Kurangi, jangan sampai negatif

        Debug.Log($"[Nyawa] Kena damage hazard: -{jumlah:F1} | Sisa HP={healthSaatIni:F1}");

        if (healthSaatIni <= 0f)
            Debug.Log("[Nyawa] Karakter Mati (HP 0)");
    }

    // --- Tampilan HP sementara ---
    private GUIStyle gayaHP;                                     // Simpan style agar tidak dibuat setiap frame

    void OnGUI()
    {
        if (gayaHP == null)
        {
            gayaHP = new GUIStyle(GUI.skin.label);
            gayaHP.fontSize = 24;
            gayaHP.normal.textColor = Color.white;
        }

        GUI.Label(
            new Rect(20, 20, 400, 40),
            $"HP: {healthSaatIni:F1} / {healthMaks:F1}",
            gayaHP
        );
    }
}