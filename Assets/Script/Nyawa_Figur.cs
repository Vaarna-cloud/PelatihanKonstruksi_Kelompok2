using UnityEngine;
using UnityEngine.UI;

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

    [Header("Damage Impact Benda (benda Rigidbody yang mengenai pemain)")]
    [Tooltip("Damage = massa benda x angka ini x kecepatan benturan (m/s).")]
    [Min(0f)] public float pengaliDamageMass = 10f;
    [Tooltip("Benturan di bawah kecepatan ini (m/s) diabaikan (benda yang cuma menempel/menggelinding pelan).")]
    [Min(0f)] public float kecepatanMinimumImpact = 1f;
    [Tooltip("Jeda minimal (detik) antar damage dari benda yang SAMA (mencegah damage berulang saat benda memantul).")]
    [Min(0f)] public float jedaImpactPerBenda = 0.5f;
    [Tooltip("Pengali damage kalau pakai helm (slot Kepala terisi). 0 = kebal, 1 = damage penuh.")]
    [Min(0f)] public float pengaliDamageHelm = 0f;
    public Inventaris inventaris;                                 // Untuk cek helm (kosong = dicari otomatis)
    public AudioSource audioSource;                               // Kosong = pakai AudioSource milik Inventaris
    public AudioClip suaraImpactTanpaHelm;                        // Suara benda mengenai pemain tanpa helm
    public AudioClip suaraImpactDenganHelm;                       // Suara benda mengenai pemain yang pakai helm

    [Header("Efek Penglihatan Saat Kena Damage (Opsional)")]
    public Image gambarEfekDamage;                                // Image full-screen (warna diatur di Image). Boleh kosong
    [Min(0f)] public float lamaEfek = 0.5f;                       // Lama efek memudar dari opasitas penuh ke 0 (detik)
    [Range(0f, 1f)] public float opasitasEfek = 1f;               // Opasitas awal efek saat kena damage

    private float sisaEfek = 0f;                                  // Sisa waktu efek damage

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

        if (inventaris == null) inventaris = GetComponent<Inventaris>();          // Cari Inventaris otomatis
        if (inventaris == null) inventaris = GetComponentInParent<Inventaris>();

        if (gambarEfekDamage != null)                             // Siapkan efek penglihatan (mulai transparan)
        {
            Color c = gambarEfekDamage.color;
            c.a = 0f;
            gambarEfekDamage.color = c;
            gambarEfekDamage.gameObject.SetActive(true);
        }
    }

    void Update()
    {
        if (penggerak == null) return;

        UpdateEfekDamage();                                       // Fade efek penglihatan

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
        TerapkanDamage(damage);                                  // Kurangi HP + efek penglihatan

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
        TerapkanDamage(jumlah);                                  // Kurangi HP + efek penglihatan

        Debug.Log($"[Nyawa] Kena damage hazard: -{jumlah:F1} | Sisa HP={healthSaatIni:F1}");

        if (healthSaatIni <= 0f)
            Debug.Log("[Nyawa] Karakter Mati (HP 0)");
    }

    // Dipanggil BendaJatuh saat benda Rigidbody mengenai pemain
    public void TerimaImpact(float massa, float kecepatan)
    {
        if (kecepatan < kecepatanMinimumImpact) return;           // Terlalu pelan, abaikan

        bool pakaiHelm = inventaris != null && inventaris.kepala != null; // Slot Kepala terisi = pakai helm
        float damage = massa * pengaliDamageMass * kecepatan;     // Makin berat & makin cepat, makin sakit
        if (pakaiHelm) damage *= pengaliDamageHelm;               // Pakai helm: damage dikali pengali helm

        PutarSuara(pakaiHelm ? suaraImpactDenganHelm : suaraImpactTanpaHelm); // Suara sesuai helm

        if (damage > 0f) TerapkanDamage(damage);                  // Kurangi HP (dan efek penglihatan)

        Debug.Log(
            $"[Nyawa] Kena benda! Massa={massa:F1} | Kecepatan={kecepatan:F2} m/s | " +
            $"Helm={(pakaiHelm ? "ya" : "tidak")} | Damage={damage:F2} | Sisa HP={healthSaatIni:F1}"
        );

        if (healthSaatIni <= 0f)
            Debug.Log("[Nyawa] Karakter Mati (HP 0)");
    }

    // Kurangi HP dan picu efek penglihatan (dipakai fall damage, hazard, dan impact benda)
    void TerapkanDamage(float jumlah)
    {
        healthSaatIni = Mathf.Max(0f, healthSaatIni - jumlah);    // Kurangi, jangan sampai negatif
        if (jumlah > 0f) sisaEfek = lamaEfek;                     // Mulai efek penglihatan
    }

    // Efek penglihatan: opasitas awal = opasitasEfek, lalu turun linear ke 0 selama lamaEfek
    void UpdateEfekDamage()
    {
        if (gambarEfekDamage == null) return;                     // Opsional: kosong = tidak ada efek

        float alpha = 0f;
        if (sisaEfek > 0f)
        {
            sisaEfek -= Time.deltaTime;                           // Waktu berjalan
            alpha = opasitasEfek * Mathf.Clamp01(sisaEfek / Mathf.Max(0.0001f, lamaEfek));
        }

        Color c = gambarEfekDamage.color;
        if (!Mathf.Approximately(c.a, alpha))                     // Hanya tulis kalau berubah
        {
            c.a = alpha;
            gambarEfekDamage.color = c;
        }
    }

    // Putar suara (AudioSource sendiri > milik Inventaris > suara di posisi pemain)
    void PutarSuara(AudioClip clip)
    {
        if (clip == null) return;
        AudioSource src = audioSource != null ? audioSource : (inventaris != null ? inventaris.audioSource : null);
        if (src != null) src.PlayOneShot(clip);
        else AudioSource.PlayClipAtPoint(clip, transform.position);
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