using UnityEngine;
using TMPro;

// Pengatur alur pemasangan steel: menghubungkan crane, steel, acuan, tracker, tempat pasang, tali & timer.
// SistemCrane tidak tahu soal steel; manajer ini yang mendengarkan event crane.
// Alur: hook sentuh detektor -> steel pindah ke acuan (diikuti tracker) -> hook tiba di tempat pasang
//  -> wrench mulai baut (cocok) -> tracker mati, steel snap ke dudukan, hook terkunci
//  -> kedua ujung penuh -> E lepas tali -> crane lanjut siklus. Timer jalan dari Mulai sampai tali terakhir dicopot.
public class ManajerPemasangan : MonoBehaviour
{
    public enum HasilCek { TidakDiSini, Cocok, TidakCocok, Selesai } // TidakDiSini = steel belum di tempat ini (tidak ada pesan)

    [Header("Crane & Acuan")]
    public SistemCrane crane;                        // Kosong = dicari otomatis
    [Tooltip("Anak hook (kosong, trigger BoxCollider). Kosong = dibuat otomatis.")]
    public Transform acuan;
    public Vector3 ukuranAcuan = Vector3.one;        // Ukuran trigger acuan kalau dibuat otomatis
    public TrackerGenerik tracker;                   // Tracker pengikut acuan

    [Header("Detektor Ambil Steel")]
    [Tooltip("Collider trigger di atas storage steel. Acuan menyentuhnya = steel terdekat dipindah ke acuan.")]
    public Collider detektorAmbil;

    [Header("Tali Steel (hook -> steel)")]
    [Tooltip("Objek tali (anak acuan, mesh + collider trigger di Layer Tali). Tampil hanya saat steel dibawa.")]
    public Transform taliSteel;
    public string pesanBisaCopot = "Tekan {0} untuk lepas tali";
    public string pesanBelumBisa = "Selesaikan baut di kedua ujung dulu";

    [Header("Steel & Tempat Pasang")]
    public SteelBalok[] steel;                       // 4 steel di storage (ID tetap)
    [Tooltip("Urut sesuai kolom crane: elemen 0 = kolom 2, ... elemen 3 = kolom 5.")]
    public TempatPasang[] tempat;
    [Min(0.01f)] public float durasiSnapDudukan = 0.5f; // Waktu steel bergeser halus ke dudukan
    [Tooltip("Collider yang diabaikan steel (mis. CharacterController pemain) agar tidak menabrak pemain.")]
    public Collider[] abaikanTabrakan;

    [Header("Timer")]
    public TMP_Text textTimer;                       // Tampilan mm:ss
    [Min(1f)] public float batasWaktuDetik = 300f;   // Lewat dari ini = terlambat
    public Color warnaNormal = Color.white;
    public Color warnaTerlambat = Color.red;
    public string tandaTerlambat = " (TERLAMBAT)";

    [Header("Debug")]
    public bool tampilkanLog = true;

    public bool BisaCopotTali { get { return pemasanganMulai && tempatAktif != null && tempatAktif.Selesai; } }
    public bool TaliTerlihat { get { return taliSteel != null && taliSteel.gameObject.activeInHierarchy; } }
    public float WaktuTimer { get { return waktuTimer; } }
    public bool Terlambat { get { return waktuTimer > batasWaktuDetik; } }

    private SteelBalok dibawa;                       // Steel yang sedang dibawa
    private TempatPasang tempatAktif;                // Tempat yang sedang dipasang
    private Collider acuanCollider;                  // Collider acuan (untuk cek detektor)
    private bool pemasanganMulai = false;            // Baut sudah mulai (hook terkunci)
    private bool timerJalan = false;                 // Timer berjalan
    private float waktuTimer = 0f;                   // Detik berjalan

    void Awake()
    {
        if (crane == null) crane = FindObjectOfType<SistemCrane>();
        if (crane == null) { Debug.LogError("[ManajerPemasangan] SistemCrane tidak ditemukan.", this); enabled = false; return; }

        SiapkanAcuan();
        TampilkanTali(false); // Tali sembunyi di awal

        for (int i = 0; i < tempat.Length; i++) // Kolom crane tiap tempat (1..4)
            if (tempat[i] != null) tempat[i].kolomCrane = i + 1;

        foreach (SteelBalok s in steel) // Abaikan tabrakan dengan pemain
        {
            if (s == null) continue;
            foreach (Collider cs in s.GetComponentsInChildren<Collider>())
                foreach (Collider ca in abaikanTabrakan)
                    if (ca != null) Physics.IgnoreCollision(cs, ca, true);
        }

        AcakId();
        SembunyiTimer();
    }

    void OnEnable()
    {
        if (crane == null) return;
        crane.SaatMulai += SaatMulai;
        crane.SaatSemuaTerpasang += SaatSemuaTerpasang;
        crane.SaatUlang += SaatUlang;
    }

    void OnDisable()
    {
        if (crane == null) return;
        crane.SaatMulai -= SaatMulai;
        crane.SaatSemuaTerpasang -= SaatSemuaTerpasang;
        crane.SaatUlang -= SaatUlang;
    }

    void Update()
    {
        CekDetektor();
        if (!timerJalan) return;
        waktuTimer += Time.deltaTime;
        TampilTimer();
    }

    // ================= SETUP =================
    // Buat acuan otomatis kalau belum ada
    void SiapkanAcuan()
    {
        if (acuan == null && crane.hook != null)
        {
            GameObject go = new GameObject("Acuan");
            go.transform.SetParent(crane.hook, false);
            acuan = go.transform;
        }
        if (acuan == null) return;
        acuanCollider = acuan.GetComponent<Collider>();
        if (acuanCollider == null) { BoxCollider b = acuan.gameObject.AddComponent<BoxCollider>(); b.size = ukuranAcuan; acuanCollider = b; }
        acuanCollider.isTrigger = true; // Acuan tidak boleh padat
    }

    // Acak ID detektor tiap tempat (tiap steel dapat satu tempat unik)
    void AcakId()
    {
        int n = Mathf.Min(steel.Length, tempat.Length);
        int[] ids = new int[n];
        for (int i = 0; i < n; i++) ids[i] = steel[i] != null ? steel[i].id : i + 1;
        for (int i = n - 1; i > 0; i--) // Fisher-Yates
        {
            int j = Random.Range(0, i + 1);
            int tmp = ids[i]; ids[i] = ids[j]; ids[j] = tmp;
        }
        for (int i = 0; i < n; i++) if (tempat[i] != null) tempat[i].idDetektor = ids[i];
        Log("ID tempat diacak.");
    }

    // ================= AMBIL STEEL =================
    // Cek tumpang tindih acuan & detektor (tanpa Rigidbody). Hanya saat hook sedang bergerak dan tangan kosong.
    void CekDetektor()
    {
        if (dibawa != null || detektorAmbil == null || acuanCollider == null) return;
        if (crane.StatusSekarang != SistemCrane.Status.Bergerak) return;

        Vector3 arah; float jarak;
        bool kena = Physics.ComputePenetration(
            acuanCollider, acuanCollider.transform.position, acuanCollider.transform.rotation,
            detektorAmbil, detektorAmbil.transform.position, detektorAmbil.transform.rotation,
            out arah, out jarak);
        if (kena) AmbilSteel();
    }

    // Steel terdekat (dari gudang) pindah ke acuan
    void AmbilSteel()
    {
        SteelBalok terdekat = null;
        float jarak = float.MaxValue;
        foreach (SteelBalok s in steel)
        {
            if (s == null || s.KondisiSekarang != SteelBalok.Kondisi.Gudang) continue;
            float d = (s.transform.position - acuan.position).sqrMagnitude;
            if (d < jarak) { jarak = d; terdekat = s; }
        }
        if (terdekat == null) return; // Storage kosong

        dibawa = terdekat;
        dibawa.Dibawa(); // Kinematik
        dibawa.transform.SetPositionAndRotation(acuan.position, acuan.rotation); // Teleport ke acuan
        if (tracker != null) tracker.Ikuti(acuan, dibawa.transform);
        TampilkanTali(true);
        Log("Steel ID " + dibawa.id + " diambil.");
    }

    // ================= WRENCH =================
    // Dipanggil wrench saat meraycast sebuah ujung (0 = A, 1 = B)
    public HasilCek Periksa(TempatPasang t, int ujung)
    {
        if (t == null || ujung < 0 || t.terpasang || dibawa == null) return HasilCek.TidakDiSini;

        // Pesan hanya muncul kalau steel sudah ada di tempat ini (hook menunggu/terkunci di kolom ini)
        bool hookDiSini = crane.KolomSekarang == t.kolomCrane &&
            (crane.StatusSekarang == SistemCrane.Status.MenungguPasang || crane.StatusSekarang == SistemCrane.Status.Terkunci);
        if (!hookDiSini) return HasilCek.TidakDiSini;

        if (dibawa.id != t.idDetektor) return HasilCek.TidakCocok; // ID beda
        if (t.Penuh(ujung)) return HasilCek.Selesai;
        return HasilCek.Cocok;
    }

    // Poin pertama masuk: tracker mati, steel snap ke dudukan, hook terkunci
    public void MulaiPasang(TempatPasang t)
    {
        if (pemasanganMulai || dibawa == null || t == null) return;
        pemasanganMulai = true;
        tempatAktif = t;
        if (tracker != null) tracker.Berhenti();
        if (t.titikDuduk != null) dibawa.PindahHalus(t.titikDuduk, durasiSnapDudukan);
        crane.KunciPemasangan();
        Log("Pemasangan dimulai di kolom " + (t.kolomCrane + 1));
    }

    // ================= TALI STEEL =================
    // Apakah collider yang ditatap adalah tali steel? (dipakai DeteksiInteraksi)
    public bool MilikTali(Transform t) { return taliSteel != null && t.IsChildOf(taliSteel); }

    // Teks prompt saat tali ditatap
    public string PesanTali(KeyCode tombol)
    {
        return BisaCopotTali ? string.Format(pesanBisaCopot, tombol) : pesanBelumBisa;
    }

    // Tombol E pada tali: lepas tali, steel jadi diam & padat, crane lanjut
    public bool CopotTali()
    {
        if (!BisaCopotTali) return false;

        TampilkanTali(false);
        dibawa.Terpasang();
        tempatAktif.terpasang = true;
        dibawa = null;
        tempatAktif = null;
        pemasanganMulai = false;
        crane.TaliDicopot(); // Boleh memicu SaatSemuaTerpasang (timer berhenti)
        return true;
    }

    void TampilkanTali(bool tampil)
    {
        if (taliSteel != null) taliSteel.gameObject.SetActive(tampil);
    }

    // ================= EVENT CRANE =================
    void SaatMulai()
    {
        waktuTimer = 0f;
        timerJalan = true;
        if (textTimer != null) textTimer.gameObject.SetActive(true);
        TampilTimer();
    }

    void SaatSemuaTerpasang()
    {
        timerJalan = false; // Berhenti walau crane belum kembali; tampilan tetap
        TampilTimer();
        Log("Selesai dalam " + FormatWaktu(waktuTimer) + (Terlambat ? " (terlambat)" : ""));
    }

    // Reset: steel balik ke storage, ID diacak ulang, timer hilang
    void SaatUlang()
    {
        if (tracker != null) tracker.Berhenti();
        foreach (SteelBalok s in steel) if (s != null) s.KembalikanAwal();
        foreach (TempatPasang t in tempat) if (t != null) t.KembalikanAwal();
        TampilkanTali(false);
        dibawa = null;
        tempatAktif = null;
        pemasanganMulai = false;
        timerJalan = false;
        waktuTimer = 0f;
        AcakId();
        SembunyiTimer();
    }

    // ================= TIMER =================
    void SembunyiTimer()
    {
        if (textTimer != null) textTimer.gameObject.SetActive(false);
    }

    void TampilTimer()
    {
        if (textTimer == null) return;
        bool telat = Terlambat;
        textTimer.text = FormatWaktu(waktuTimer) + (telat ? tandaTerlambat : "");
        textTimer.color = telat ? warnaTerlambat : warnaNormal;
    }

    static string FormatWaktu(float detik)
    {
        int total = Mathf.FloorToInt(detik);
        return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
    }

    void Log(string pesan)
    {
        if (tampilkanLog) Debug.Log("[ManajerPemasangan] " + pesan, this);
    }
}