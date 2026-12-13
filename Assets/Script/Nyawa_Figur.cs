using UnityEngine;
using UnityEngine.UI;

public class Nyawa_Figur : MonoBehaviour
{
    [Header("Referensi (Otomatis dari Figure)")]
    public Penggerak_Figur penggerak;                             // Referensi script gerakan karakter

    [Header("Health")]
    public float healthMaks = 100f;                               // HP maksimal
    public float healthSaatIni = 100f;                            // HP saat ini
    public bool tampilkanTeksHP = false;                          // Centang = tampilkan tulisan HP lama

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
    [Range(0f, 1f)] public float volumeSuaraImpactTanpaHelm = 1f; // Volume suara impact tanpa helm
    public AudioClip suaraImpactDenganHelm;                       // Suara benda mengenai pemain yang pakai helm
    [Range(0f, 1f)] public float volumeSuaraImpactDenganHelm = 1f; // Volume suara impact dengan helm

    [Header("Suara Kena Damage (Tiap Hit, Tidak Loop)")]
    [Tooltip("Diputar tiap kena damage (jatuh, hazard, wrench). Impact benda punya suara sendiri di atas.")]
    public AudioClip suaraKenaDamage;                             // Suara tiap hit
    [Range(0f, 1f)] public float volumeSuaraKenaDamage = 1f;     // Volume suara hit

    [Header("Suara Jatuh (Saat Melayang)")]
    [Tooltip("Diputar saat di udara dan damage jatuh kalau mendarat SEKARANG >= ambang. Berhenti saat menyentuh tanah atau menggantung.")]
    public AudioClip suaraJatuh;                                  // Suara saat jatuh
    [Range(0f, 1f)] public float volumeSuaraJatuh = 1f;          // Volume suara jatuh
    public bool loopSuaraJatuh = true;                            // Centang = diulang selama jatuh
    [Tooltip("Suara mulai bila damage jatuh (jika mendarat saat ini) sudah sebesar ini atau lebih.")]
    [Min(0f)] public float ambangDamageSuaraJatuh = 10f;

    [Header("Suara Mati (Sekali per Run)")]
    public AudioClip suaraMati;                                   // Diputar sekali saat HP menyentuh 0
    [Range(0f, 1f)] public float volumeSuaraMati = 1f;           // Volume suara mati

    [Header("Efek Penglihatan Saat Kena Damage (Opsional)")]
    public Image gambarEfekDamage;                                // Image full-screen (warna diatur di Image). Boleh kosong
    [Min(0f)] public float lamaEfek = 0.5f;                       // Lama efek memudar dari opasitas penuh ke 0 (detik)
    [Range(0f, 1f)] public float opasitasEfek = 1f;               // Opasitas awal efek saat kena damage

    private float sisaEfek = 0f;                                  // Sisa waktu efek damage
    private AudioSource srcJatuh;                                 // AudioSource khusus suara jatuh (supaya bisa di-Stop)
    private bool suaraJatuhAktif = false;                         // Suara jatuh sedang berjalan (untuk fall ini)
    private bool sudahMati = false;                               // Suara mati sudah diputar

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

        srcJatuh = gameObject.AddComponent<AudioSource>();        // AudioSource khusus suara jatuh
        srcJatuh.playOnAwake = false;                             // Tidak bunyi sendiri
        srcJatuh.spatialBlend = 0f;                               // 2D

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
        UpdateSuaraJatuh();                                       // Suara jatuh (mulai/berhenti)

        bool sekarangDiTanah = penggerak.DiTanah;                 // Baca kondisi tanah terbaru

        if (!sebelumnyaDiTanah && sekarangDiTanah)
            ProsesMendarat();                                     // Hitung damage ketika baru mendarat

        sebelumnyaDiTanah = sekarangDiTanah;                     // Simpan kondisi untuk frame berikutnya
    }

    void ProsesMendarat()
    {
        float kecepatanJatuh = penggerak.KecepatanJatuhTerakhir;  // Ambil kecepatan benturan aktual

        // Hitung damage jatuh (rumus ada di HitungDamageJatuh, dipakai juga oleh suara jatuh)
        float damage = HitungDamageJatuh(kecepatanJatuh, out float kecepatanAcuan, out float persentaseKecepatan, out int jumlahPengali);
        if (damage <= 0f) return;                                 // Belum mencapai ambang = tidak ada damage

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

    // Rumus damage jatuh dari kecepatan jatuh (0 = tidak ada damage)
    float HitungDamageJatuh(float kecepatanJatuh, out float kecepatanAcuan, out float persentaseKecepatan, out int jumlahPengali)
    {
        persentaseKecepatan = 0f;
        jumlahPengali = 0;

        // Kecepatan acuan = besar gravitasi x 1 detik
        kecepatanAcuan = Mathf.Abs(penggerak.gravitasi) * 1f;

        if (kecepatanAcuan <= 0f) return 0f;                      // Hindari pembagian dengan nol

        // Ubah kecepatan benturan menjadi persentase dari acuan
        persentaseKecepatan = kecepatanJatuh / kecepatanAcuan;

        // Belum mencapai ambang awal = tidak mendapatkan damage
        if (persentaseKecepatan < persenKecepatanAwalDamage)
            return 0f;

        // Hitung berapa tingkat kenaikan yang sudah dicapai
        float selisihPersen = persentaseKecepatan - persenKecepatanAwalDamage;

        jumlahPengali = Mathf.FloorToInt(
            (selisihPersen + 0.00001f) / kenaikanPersenKecepatan
        );

        // Hitung damage berdasarkan jumlah tingkat yang dicapai
        return damageAwal * Mathf.Pow(pengaliDamage, jumlahPengali);
    }

    // Suara jatuh: mulai kalau di udara & damage jatuh (jika mendarat sekarang) >= ambang.
    // Berhenti otomatis saat menyentuh tanah atau menggantung di tali.
    void UpdateSuaraJatuh()
    {
        bool menggantung = SistemLanyard.SedangMenggantungSemua();   // Tertahan tali = bukan jatuh bebas
        if (penggerak.DiTanah || menggantung)
        {
            BerhentiSuaraJatuh();                                 // Mendarat / menggantung: matikan suara
            return;
        }

        if (suaraJatuhAktif || suaraJatuh == null || srcJatuh == null) return; // Sudah bunyi / tidak ada suara

        float damageSekarang = HitungDamageJatuh(penggerak.KecepatanTurun, out _, out _, out _); // Damage jika mendarat sekarang
        if (damageSekarang > 0f && damageSekarang >= ambangDamageSuaraJatuh)
        {
            srcJatuh.clip = suaraJatuh;                           // Set suara
            srcJatuh.loop = loopSuaraJatuh;                       // Loop sesuai pilihan
            srcJatuh.volume = volumeSuaraJatuh;                   // Atur volume
            srcJatuh.Play();                                      // Mulai bunyi
            suaraJatuhAktif = true;                               // Tandai (tidak mulai ulang di fall yang sama)
        }
    }

    // Hentikan suara jatuh & izinkan fall berikutnya memicu lagi
    void BerhentiSuaraJatuh()
    {
        if (!suaraJatuhAktif) return;
        if (srcJatuh != null) srcJatuh.Stop();
        suaraJatuhAktif = false;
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

        PutarSuara(pakaiHelm ? suaraImpactDenganHelm : suaraImpactTanpaHelm,
                   pakaiHelm ? volumeSuaraImpactDenganHelm : volumeSuaraImpactTanpaHelm); // Suara sesuai helm

        if (damage > 0f) TerapkanDamage(damage, false);           // Kurangi HP (suara hit umum tidak diputar: impact punya suara sendiri)

        Debug.Log(
            $"[Nyawa] Kena benda! Massa={massa:F1} | Kecepatan={kecepatan:F2} m/s | " +
            $"Helm={(pakaiHelm ? "ya" : "tidak")} | Damage={damage:F2} | Sisa HP={healthSaatIni:F1}"
        );

        if (healthSaatIni <= 0f)
            Debug.Log("[Nyawa] Karakter Mati (HP 0)");
    }

    // Kurangi HP dan picu efek penglihatan (dipakai fall damage, hazard, dan impact benda)
    void TerapkanDamage(float jumlah, bool suaraHit = true)
    {
        healthSaatIni = Mathf.Max(0f, healthSaatIni - jumlah);    // Kurangi, jangan sampai negatif
        if (jumlah > 0f)
        {
            sisaEfek = lamaEfek;                                  // Mulai efek penglihatan
            if (suaraHit) PutarSuara(suaraKenaDamage, volumeSuaraKenaDamage); // Suara tiap hit (tidak loop)
        }

        if (healthSaatIni <= 0f && !sudahMati)                    // HP menyentuh 0: suara mati SEKALI per run
        {
            sudahMati = true;
            PutarSuara(suaraMati, volumeSuaraMati);
        }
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
    void PutarSuara(AudioClip clip, float volume)
    {
        if (clip == null) return;
        AudioSource src = audioSource != null ? audioSource : (inventaris != null ? inventaris.audioSource : null);
        if (src != null) src.PlayOneShot(clip, volume);           // Sesuai volume field
        else AudioSource.PlayClipAtPoint(clip, transform.position, volume);
    }

    // --- Tampilan HP sementara ---
    private GUIStyle gayaHP;                                     // Simpan style agar tidak dibuat setiap frame

    void OnGUI()
    {
        if (!tampilkanTeksHP) return;
        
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