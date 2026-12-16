using UnityEngine;
using UnityEngine.UI;

// Area hazard generik: cek slot wajib, fade overlay, damage interval, dorongan.
public class HazardArea : MonoBehaviour
{
    [Header("Identitas")]
    public string namaHazard = "Area Hazard";                    // Nama untuk Debug.Log

    [Header("Syarat Aman")]
    public ItemEquip.JenisSlot[] slotWajib;                      // Slot yang harus terisi agar aman

    [Header("Overlay Visual")]
    public Image overlayHazard;                                  // Image full-screen khusus hazard ini
    public float tingkatBuramMaks = 0.8f;                        // Alpha maksimum overlay (0..1)
    public float durasiMasuk = 1f;                               // Detik fade in (0 -> maks)
    public float durasiKeluar = 1f;                              // Detik fade out (maks -> 0)

    [Header("Efek: Damage")]
    public bool aktifkanDamage = false;                          // Centang kalau hazard menyakiti
    public bool damageOnContact = true;                          // Damage instan saat pertama kali tidak aman
    public float damagePerInterval = 5f;                         // HP yang dikurangi tiap interval
    public float intervalDamage = 1f;                            // Tiap berapa detik damage diberikan

    [Header("Efek: Dorongan")]
    public bool aktifkanDorongan = false;                        // Centang kalau hazard mendorong pemain
    public bool doronganOnContact = true;                        // Dorongan instan saat pertama kali tidak aman
    public float kekuatanDorongan = 3f;                          // Kekuatan dorongan (m/s)
    public float cooldownDorongan = 1f;                          // Jeda antar dorongan (detik)
    public float peluruhanDorongan = 5f;                         // Seberapa cepat dorongan mereda

    [Header("Referensi")]
    public Inventaris inventaris;                                // Drag dari Figure
    public Penggerak_Figur penggerak;                            // Drag dari Figure
    public Nyawa_Figur nyawa;                                    // Drag dari Figure

    // ===== State internal =====
    private bool pemainDiDalam = false;                          // Apakah pemain di dalam trigger
    private bool sedangTampil = false;                           // Apakah efek sedang aktif
    private float alphaSaatIni = 0f;                             // Alpha overlay saat ini
    private float timerDamage = 0f;                              // Akumulator interval damage
    private float timerDorongan = 0f;                            // Akumulator cooldown dorongan
    private bool sudahDamageKontak = false;                      // Supaya damage on contact tidak berulang
    private bool sudahDoronganKontak = false;                    // Supaya dorongan on contact tidak berulang
    private bool sudahLaporAman = false;                         // Supaya log "Aman" tidak spam
    private Collider colliderPemain;                             // Collider pemain yang masuk (untuk cek masih di dalam)
    private Collider[] colliderArea;                             // Collider area hazard ini

    void Start()
    {
        colliderArea = GetComponentsInChildren<Collider>(true);  // Simpan collider area untuk cek posisi pemain
        if (overlayHazard != null)                               // Kalau overlay diisi
        {
            Color c = overlayHazard.color;                       // Ambil warna
            c.a = 0f;                                            // Mulai transparan
            overlayHazard.color = c;                             // Terapkan
            overlayHazard.gameObject.SetActive(true);            // Pastikan aktif
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<Inventaris>() == null) return; // Bukan pemain
        pemainDiDalam = true;                                    // Tandai masuk
        colliderPemain = other;                                  // Simpan collider pemain
        sudahLaporAman = false;                                  // Reset status lapor
    }

    void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<Inventaris>() == null) return; // Bukan pemain
        pemainDiDalam = false;                                   // Tandai keluar
    }

    void Update()
    {
        if (inventaris == null) return;                          // Guard referensi

        // Teleport (mati / checkpoint) mematikan collider pemain sehingga OnTriggerExit tidak terkirim.
        // Kalau pemain ternyata sudah tidak di dalam area, anggap keluar.
        if (pemainDiDalam && !MasihDiDalam()) pemainDiDalam = false;

        // ===== Tentukan status aman secara sederhana =====
        bool aman = true;                                        // Default: aman
        if (pemainDiDalam && !CekAman())                         // Di dalam DAN tidak aman
            aman = false;                                        // Baru dianggap tidak aman

        bool seharusnyaTampil = !aman;                           // Efek aktif kalau tidak aman

        // ===== Deteksi perubahan kondisi untuk on-contact & log =====
        if (seharusnyaTampil && !sedangTampil)                    // Baru jadi tidak aman
        {
            Debug.Log($"[Hazard] {namaHazard}: Butuh {SlotKurang()}"); // Lapor slot kurang
            timerDamage = 0f;                                    // Reset interval damage
            timerDorongan = 0f;                                  // Reset cooldown dorongan
            sudahDamageKontak = false;                           // Belum damage kontak
            sudahDoronganKontak = false;                         // Belum dorongan kontak
        }
        else if (!seharusnyaTampil && sedangTampil)              // Baru jadi aman / keluar
        {
            if (pemainDiDalam && !sudahLaporAman)                 // Masih di dalam tapi jadi aman
            {
                sudahLaporAman = true;                           // Tandai
                Debug.Log($"[Hazard] {namaHazard}: Aman");       // Lapor aman
            }
            timerDamage = 0f;                                    // Hentikan damage
            timerDorongan = 0f;                                  // Hentikan dorongan
        }

        // ===== Terapkan efek =====
        if (seharusnyaTampil)
        {
            // Damage on contact: sekali saat pertama kali tidak aman
            if (aktifkanDamage && damageOnContact && !sudahDamageKontak && nyawa != null)
            {
                nyawa.KurangiHealth(damagePerInterval);          // Damage instan sekali
                sudahDamageKontak = true;                        // Tandai sudah
            }

            // Damage interval
            if (aktifkanDamage && nyawa != null)
            {
                timerDamage += Time.deltaTime;                   // Akumulasi
                if (timerDamage >= intervalDamage)               // Waktunya damage
                {
                    timerDamage -= intervalDamage;               // Kurangi interval
                    nyawa.KurangiHealth(damagePerInterval);      // Kurangi HP
                }
            }

            // Dorongan on contact: sekali saat pertama kali tidak aman
            if (aktifkanDorongan && doronganOnContact && !sudahDoronganKontak && penggerak != null)
            {
                Vector3 arahKontak = (penggerak.transform.position - transform.position).normalized; // Menjauh dari pusat
                arahKontak.y = 0f;                               // Hanya horizontal
                penggerak.TerapkanDorongan(arahKontak, kekuatanDorongan, peluruhanDorongan); // Dorong sekali
                sudahDoronganKontak = true;                      // Tandai sudah
            }

            // Dorongan interval
            if (aktifkanDorongan && penggerak != null)
            {
                timerDorongan += Time.deltaTime;                 // Akumulasi
                if (timerDorongan >= cooldownDorongan)           // Waktunya dorong
                {
                    timerDorongan -= cooldownDorongan;           // Kurangi cooldown
                    Vector3 arah = (penggerak.transform.position - transform.position).normalized; // Menjauh dari pusat
                    arah.y = 0f;                                 // Hanya horizontal
                    penggerak.TerapkanDorongan(arah, kekuatanDorongan, peluruhanDorongan); // Panggil
                }
            }
        }

        // ===== Update overlay & simpan status =====
        sedangTampil = seharusnyaTampil;                         // Simpan status untuk frame berikutnya
        UpdateOverlay();                                         // Fade overlay
    }

    // Pemain masih menumpuk area hazard ini? (cek kasar lewat bounds: tidak pernah salah menganggap keluar)
    bool MasihDiDalam()
    {
        if (colliderPemain == null || !colliderPemain.enabled || !colliderPemain.gameObject.activeInHierarchy) return false;
        if (colliderArea == null) return true;                   // Tidak bisa dicek: percaya event trigger
        foreach (var c in colliderArea)
            if (c != null && c.enabled && c.bounds.Intersects(colliderPemain.bounds)) return true;
        return false;
    }

    // Atur alpha overlay sesuai fade in/out
    void UpdateOverlay()
    {
        if (overlayHazard == null) return;                       // Tidak ada overlay

        float target = sedangTampil ? tingkatBuramMaks : 0f;     // Target alpha
        float durasi = sedangTampil ? durasiMasuk : durasiKeluar; // Durasi sesuai arah

        if (durasi <= 0f)                                        // Durasi 0 = langsung
            alphaSaatIni = target;                               // Langsung ke target
        else
        {
            float langkah = (tingkatBuramMaks / durasi) * Time.deltaTime; // Kecepatan perubahan
            alphaSaatIni = Mathf.MoveTowards(alphaSaatIni, target, langkah); // Bergerak menuju target
        }

        Color c = overlayHazard.color;                           // Ambil warna
        c.a = alphaSaatIni;                                      // Set alpha
        overlayHazard.color = c;                                 // Terapkan
    }

    // Cek apakah semua slot wajib terisi (HANYA dipanggil saat di dalam)
    bool CekAman()
    {
        if (slotWajib == null || slotWajib.Length == 0) return true; // Tidak ada syarat = aman
        foreach (ItemEquip.JenisSlot slot in slotWajib)          // Loop slot wajib
            if (!SlotTerisi(slot)) return false;                 // Ada yang kosong = tidak aman
        return true;                                             // Semua terisi = aman
    }

    // Cek satu slot terisi atau tidak
    bool SlotTerisi(ItemEquip.JenisSlot slot)
    {
        switch (slot)
        {
            case ItemEquip.JenisSlot.PeganganTanganKanan: return inventaris.peganganTanganKanan != null;
            case ItemEquip.JenisSlot.Mata: return inventaris.mata != null;
            case ItemEquip.JenisSlot.HidungMulut: return inventaris.hidungMulut != null;
            case ItemEquip.JenisSlot.Kepala: return inventaris.kepala != null;
            case ItemEquip.JenisSlot.Kuping: return inventaris.kuping != null;
            case ItemEquip.JenisSlot.TanganKeduaKiri: return inventaris.tanganKeduaKiri != null;
            case ItemEquip.JenisSlot.TanganKeduaKanan: return inventaris.tanganKeduaKanan != null;
            case ItemEquip.JenisSlot.KakiKiri: return inventaris.kakiKiri != null;
            case ItemEquip.JenisSlot.KakiKanan: return inventaris.kakiKanan != null;
            default: return true;
        }
    }

    // Susun daftar slot yang kurang untuk Debug.Log (hanya saat di dalam)
    string SlotKurang()
    {
        if (slotWajib == null) return "-";                       // Tidak ada syarat
        string hasil = "";
        foreach (ItemEquip.JenisSlot slot in slotWajib)          // Loop slot wajib
            if (!SlotTerisi(slot)) hasil += slot + " ";          // Tambahkan yang kosong
        return hasil.Trim();                                     // Hapus spasi akhir
    }
}