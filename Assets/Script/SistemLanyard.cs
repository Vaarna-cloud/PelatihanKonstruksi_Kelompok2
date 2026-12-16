using UnityEngine;
using System.Collections.Generic;

// Sistem lanyard: 1 script = 1 lanyard (1 Sumber + 1 Tujuan + 1 tali). Pasang di objek parent "Lanyard".
// Untuk lanyard kedua, pasang script ini lagi di objek Lanyard lain (referensi utama disamakan).
// Urutan eksekusi -50: LateUpdate di sini jalan SEBELUM Inventaris.LateUpdate:
//   Fase A (LateUpdate)          : sinkron status, tarikan Lifeline, copot, tahan pemain, seret benda lepas.
//   Fase B (event SetelahTempel) : tempelkan ujung ke FBH + gambar tali (setelah posisi item final).
[RequireComponent(typeof(LineRenderer))] // Wajib ada LineRenderer
[DefaultExecutionOrder(-50)]
public class SistemLanyard : MonoBehaviour
{
    public enum Mode { Bebas, Tangan, Lifeline, FBH } // Posisi sebuah ujung tali saat ini

    // ===== DATA UJUNG (Sumber & Tujuan berbagi logika yang sama) =====
    [System.Serializable]
    public class Ujung
    {
        [Tooltip("Rapat (kencang) atau longgar (ujung ini yang copot saat tali ditarik melewati batas). Default TIDAK rapat; diatur otomatis oleh GamePasang saat dipasang dan kembali tidak rapat saat dilepas.")]
        public bool rapat = false;
        [Tooltip("Posisi ujung tali relatif terhadap objek ini (ikut rotasi objek).")]
        public Vector3 offsetTitikTali = Vector3.zero;
        [Header("Posisi saat menempel di FBH (relatif terhadap FBH)")]
        public Vector3 offsetPosisiDiFBH = Vector3.zero;
        public Vector3 offsetRotasiDiFBH = Vector3.zero;

        // ----- state runtime -----
        [System.NonSerialized] public Mode mode;           // Sedang di mana
        [System.NonSerialized] public Lifeline lifeline;   // Sumber: Lifeline tempat terpasang
        [System.NonSerialized] public float tLifeline;     // Sumber: posisi di sepanjang Lifeline
        [System.NonSerialized] public Transform tf;        // Transform objek
        [System.NonSerialized] public Rigidbody rb;        // Rigidbody objek (fisika saat lepas)
        [System.NonSerialized] public Collider[] cols;     // Semua collider objek
        [System.NonSerialized] public float waktuPasang;   // Waktu terakhir ujung ini dipasang ke FBH
    }

    [System.Serializable]
    public class UjungSumber : Ujung
    {
        [Header("Referensi Sumber")]
        public ItemEquip item; // ItemEquip Sumber (slot = PeganganTanganKanan)
    }

    [System.Serializable]
    public class UjungTujuan : Ujung
    {
        [Header("Referensi Tujuan")]
        public Transform objek; // Objek Tujuan (butuh Rigidbody + Collider, bukan ItemEquip)
    }

    [Header("Referensi Utama (samakan di semua lanyard)")]
    public Inventaris inventaris; // Referensi ke Inventaris
    public Transform figure; // Transform Player (harus punya CharacterController)
    public Penggerak_Figur penggerak; // Script gerak pemain (kosong = dicari di figure)
    public Camera kamera; // Kamera pemain (untuk menatap Tujuan)
    public ItemEquip fullBodyHarness; // Item FBH (ItemEquip slot FullBodyHarness)
    [Tooltip("FBH rapat atau tidak (tidak rapat = FBH yang copot dari pemain saat tali ditarik melewati batas). Default TIDAK rapat; diatur otomatis oleh GamePasang saat dipakai dan kembali tidak rapat saat dilepas.")]
    public bool rapatFBH = false;

    [Header("Ujung Tali")]
    public UjungSumber sumber = new UjungSumber();
    public UjungTujuan tujuan = new UjungTujuan();

    [Header("Tombol & Jangkauan (yang dipakai: lanyard paling pertama aktif di scene)")]
    public KeyCode tombolTujuan = KeyCode.T; // Pasang (menatap Tujuan) / copot (tidak menatap Tujuan)
    public KeyCode tombolSumber = KeyCode.Y; // Pasang Sumber di tangan ke FBH / ambil Sumber dari FBH ke tangan
    public float jarakPasang = 3f; // Jarak maksimal menatap Tujuan
    public float radiusTatap = 0.15f; // Radius bola saat menatap Tujuan
    public LayerMask layerTatap = ~0; // Layer yang ikut terdeteksi saat menatap

    [Header("Pengaturan Tarikan")]
    public float batasJarakTali = 5f; // Jarak maksimum antara dua ujung tali
    [Tooltip("Saklar utama: centang = pemain ditahan saat semua rapat dan Sumber sudah mentok di ujung Lifeline.")]
    public bool tahanPlayer = true;
    [Tooltip("Centang = saat kaki pemain di/dekat lantai, tali hanya menahan MENDATAR (pemain tidak terangkat/melayang). Saat di udara tetap 3D (ayunan). Kosong = perilaku lama (selalu 3D).")]
    public bool tarikMendatarDiTanah = true;

    [Header("Visual Tali")]
    public Material materialTali; // Kosong = dibuatkan otomatis (Lit, berwarna warnaTali)
    public Color warnaTali = new Color(0.95f, 0.65f, 0.1f);
    [Min(0.001f)] public float lebarTali = 0.02f;
    public bool bayangan = true; // Tali melempar & menerima bayangan (butuh material bershader Lit)

    [Header("Suara (Opsional)")]
    public AudioSource audioSource; // Kosong = pakai AudioSource milik Inventaris
    public AudioClip suaraAmbilSumber; // Sumber dipasang ke FBH
    [Range(0f, 1f)] public float volumeSuaraAmbilSumber = 1f; // Volume suara Sumber dipasang
    public AudioClip suaraLepasSumber; // Sumber dicopot dari FBH
    [Range(0f, 1f)] public float volumeSuaraLepasSumber = 1f; // Volume suara Sumber dicopot
    public AudioClip suaraAmbilTujuan; // Tujuan dipasang ke FBH
    [Range(0f, 1f)] public float volumeSuaraAmbilTujuan = 1f; // Volume suara Tujuan dipasang
    public AudioClip suaraLepasTujuan; // Tujuan dicopot dari FBH
    [Range(0f, 1f)] public float volumeSuaraLepasTujuan = 1f; // Volume suara Tujuan dicopot

    // Daftar semua lanyard aktif di scene (supaya tombol T/Y & DeteksiInteraksi bisa mengatur semuanya)
    private static readonly List<SistemLanyard> daftar = new List<SistemLanyard>();

    private LineRenderer lr; // LineRenderer tali
    private CharacterController controller; // CharacterController pemain
    private bool fbhDipakaiSebelumnya; // Untuk mendeteksi FBH baru lepas
    private float waktuTertahan = -999f; // Waktu terakhir pemain benar-benar tertahan tali

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic() { daftar.Clear(); } // Jaga-jaga kalau Domain Reload dimatikan

    // ================= SETUP =================
    void Awake()
    {
        if (sumber == null) sumber = new UjungSumber();
        if (tujuan == null) tujuan = new UjungTujuan();

        lr = GetComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.sharedMaterial = materialTali != null ? materialTali : BuatMaterialDefault(); // Tanpa material tali berwarna ungu
        lr.startColor = warnaTali; // Dipakai shader yang membaca vertex color
        lr.endColor = warnaTali;
        lr.widthMultiplier = lebarTali;
        lr.alignment = LineAlignment.View;
        lr.shadowCastingMode = bayangan ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = bayangan;
        lr.enabled = false; // Mati sampai referensi lengkap
    }

    // Material default kalau materialTali kosong
    Material BuatMaterialDefault()
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh);
        m.color = warnaTali;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", warnaTali); // URP memakai _BaseColor
        return m;
    }

    void Start()
    {
        if (figure != null)
        {
            controller = figure.GetComponent<CharacterController>();
            if (penggerak == null) penggerak = figure.GetComponent<Penggerak_Figur>();
        }

        // Ambil Rigidbody & Collider tiap ujung (di Start supaya ItemEquip.Awake sudah selesai)
        if (sumber.item != null)
        {
            sumber.tf = sumber.item.transform;
            sumber.rb = sumber.item.rb != null ? sumber.item.rb : sumber.item.GetComponent<Rigidbody>();
            sumber.cols = new List<Collider>(sumber.item.ColliderValid()).ToArray();
            sumber.mode = (inventaris != null && inventaris.SedangDipegang(sumber.item)) ? Mode.Tangan : Mode.Bebas;
            AbaikanPemain(sumber, true);
        }
        if (tujuan.objek != null)
        {
            tujuan.tf = tujuan.objek;
            tujuan.rb = tujuan.objek.GetComponent<Rigidbody>();
            tujuan.cols = tujuan.objek.GetComponentsInChildren<Collider>();
            tujuan.mode = Mode.Bebas;
            AbaikanPemain(tujuan, true);
        }
    }

    void OnEnable()
    {
        if (!daftar.Contains(this)) daftar.Add(this);
        if (inventaris != null) inventaris.SetelahTempel += SetelahInventarisTempel;
    }

    void OnDisable()
    {
        daftar.Remove(this);
        if (inventaris != null) inventaris.SetelahTempel -= SetelahInventarisTempel;
    }

    // Lanyard ini sudah punya semua referensi yang dibutuhkan?
    bool Siap { get { return inventaris != null && sumber.item != null && sumber.tf != null && tujuan.objek != null && tujuan.tf != null; } }

    // ================= STATUS HELPER =================
    bool FBHDipakai { get { return fullBodyHarness != null && inventaris != null && inventaris.fullBodyHarness == fullBodyHarness; } }

    // Ujung ini menempel di FBH yang sedang dipakai pemain?
    bool DiPemain(Ujung u) { return u.mode == Mode.FBH && FBHDipakai; }

    // Pose FBH: kalau dipakai = pose dari titik pegang (sama dengan Inventaris.Tempel), kalau lepas = transformnya sendiri
    bool PoseFBH(out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero; rot = Quaternion.identity;
        if (fullBodyHarness == null) return false;
        Transform titik = inventaris != null ? inventaris.titikPegangFullBodyHarness : null;
        if (FBHDipakai && titik != null)
        {
            pos = titik.position + titik.rotation * fullBodyHarness.offsetPosisi;
            rot = titik.rotation * Quaternion.Euler(fullBodyHarness.offsetRotasi);
            return true;
        }
        pos = fullBodyHarness.transform.position;
        rot = fullBodyHarness.transform.rotation;
        return true;
    }

    // Posisi (dunia) ujung tali sebuah ujung
    Vector3 TitikTali(Ujung u)
    {
        if (u.mode == Mode.FBH && PoseFBH(out Vector3 p, out Quaternion r))
        {
            Vector3 pe = p + r * u.offsetPosisiDiFBH; // Pose ujung di FBH
            Quaternion re = r * Quaternion.Euler(u.offsetRotasiDiFBH);
            return pe + re * u.offsetTitikTali;
        }
        return u.tf.position + u.tf.rotation * u.offsetTitikTali;
    }

    // Rigidbody yang boleh digeser tali (benda lepas). Null = ujung ini jangkar (tidak bergeser)
    Rigidbody BodyDari(Ujung u)
    {
        if (u.mode == Mode.Bebas && u.rb != null && !u.rb.isKinematic) return u.rb;
        if (u.mode == Mode.FBH && !FBHDipakai && fullBodyHarness != null
            && fullBodyHarness.rb != null && !fullBodyHarness.rb.isKinematic) return fullBodyHarness.rb;
        return null;
    }

    // Sumber lanyard ini sedang di tangan kanan?
    bool SumberDiTanganIni()
    {
        return inventaris != null && sumber.item != null && inventaris.peganganTanganKanan == sumber.item;
    }

    // ================= FUNGSI UNTUK SCRIPT LAIN (DeteksiInteraksi) =================
    // Pemain sedang menggantung di lanyard mana pun? (Sumber di Lifeline + Tujuan di FBH, semua rapat, tali kencang)
    // Jeda 0.2 detik supaya tidak berkedip antar frame saat berayun
    public static bool SedangMenggantungSemua()
    {
        foreach (var l in daftar) if (l != null && Time.time - l.waktuTertahan < 0.2f) return true;
        return false;
    }

    // ===== Info untuk pemeriksaan kerapatan (Sumber sengaja tidak termasuk) =====
    public static SistemLanyard[] SemuaLanyard() { return daftar.ToArray(); } // Semua lanyard aktif
    public bool FBHRapat { get { return rapatFBH; } }                       // FBH rapat?
    public bool TujuanTerpasang { get { return tujuan.mode == Mode.FBH; } } // Tujuan menempel di FBH?
    public bool TujuanRapat { get { return tujuan.rapat; } }                // Tujuan rapat?
    public float WaktuPasangTujuan { get { return tujuan.waktuPasang; } }   // Kapan Tujuan dipasang

    // Tangan sedang memegang Sumber milik lanyard mana pun?
    public static bool SumberDiTanganSemua()
    {
        foreach (var l in daftar) if (l != null && l.SumberDiTanganIni()) return true;
        return false;
    }

    // Pasang Sumber di tangan ke Lifeline: jalankan game dulu, Sumber baru terpasang setelah game selesai
    public static bool PasangKeLifelineSemua(Lifeline lf, Vector3 titikTatap)
    {
        foreach (var l in daftar)
        {
            if (l == null || !l.Siap || !l.SumberDiTanganIni()) continue;
            SistemLanyard ls = l;
            JalankanGame(GamePasang.Jenis.Sumber, rapat =>
            {
                if (!ls.SumberDiTanganIni()) return; // Keadaan berubah selama game: batal
                if (ls.PasangSumberKeLifeline(lf, titikTatap)) ls.sumber.rapat = rapat; // Rapat hanya kalau password benar
            });
            return true;
        }
        return false;
    }

    // Atur status rapat FBH di SEMUA lanyard (FBH hanya satu, lanyard punya salinan masing-masing)
    public static void AturRapatFBHSemua(bool rapat)
    {
        foreach (var l in daftar) if (l != null) l.rapatFBH = rapat;
    }

    // Jalankan game pemasangan. Tanpa GamePasang di scene: langsung selesai dengan hasil tidak rapat.
    static void JalankanGame(GamePasang.Jenis jenis, System.Action<bool> selesai)
    {
        GamePasang g = GamePasang.Instance;
        if (g == null)
        {
            Debug.LogWarning("[SistemLanyard] Tidak ada GamePasang di scene: dipasang langsung dan tidak rapat.");
            selesai(false);
            return;
        }
        g.Mulai(jenis, selesai);
    }

    // Pesan prompt kalau collider yang ditatap adalah Tujuan lepas (null = bukan Tujuan)
    public static string PesanTatapSemua(Collider c)
    {
        foreach (var l in daftar)
        {
            if (l == null) continue;
            string p = l.PesanTatap(c);
            if (p != null) return p;
        }
        return null;
    }

    bool PasangSumberKeLifeline(Lifeline lf, Vector3 titikTatap)
    {
        if (!Siap || lf == null || !SumberDiTanganIni()) return false;

        inventaris.PindahkanDariTangan(sumber.item); // Keluar dari tangan tanpa dilempar
        sumber.mode = Mode.Lifeline;
        sumber.lifeline = lf;
        sumber.tLifeline = lf.Proyeksi(titikTatap);
        SetFisikaUjung(sumber, true, true); // Kinematic, collider nyala (supaya bisa diambil lagi)
        AbaikanPemain(sumber, true);
        lf.Tempatkan(sumber.tf, sumber.tLifeline);
        return true;
    }

    string PesanTatap(Collider c)
    {
        if (!Siap || tujuan.mode != Mode.Bebas || !LiputanTujuan(c)) return null;
        if (!FBHDipakai) return "Pakai FBH dulu untuk memasang Tujuan";
        return $"Tekan {tombolTujuan} untuk pasang Tujuan";
    }

    // Collider ini bagian dari objek Tujuan lanyard ini?
    bool LiputanTujuan(Collider c)
    {
        return c != null && tujuan.tf != null && c.transform.IsChildOf(tujuan.tf);
    }

    // ================= PASANG / COPOT =================
    void AbaikanPemain(Ujung u, bool abaikan)
    {
        if (u.cols == null || inventaris == null || inventaris.colliderFigure == null) return;
        foreach (var c in u.cols)
            if (c != null) Physics.IgnoreCollision(c, inventaris.colliderFigure, abaikan);
    }

    void AbaikanFBH()
    {
        if (fullBodyHarness == null || inventaris == null || inventaris.colliderFigure == null) return;
        foreach (var c in fullBodyHarness.ColliderValid())
            Physics.IgnoreCollision(c, inventaris.colliderFigure, true);
    }

    // Atur fisika ujung: kinematic atau tidak, collider nyala atau tidak
    void SetFisikaUjung(Ujung u, bool kinematic, bool colliderNyala)
    {
        if (u.rb != null)
        {
            if (kinematic && !u.rb.isKinematic) u.rb.velocity = Vector3.zero; // Hindari peringatan Unity
            u.rb.isKinematic = kinematic;
        }
        if (u.cols != null)
            foreach (var c in u.cols) if (c != null) c.enabled = colliderNyala;
    }

    // Pasang ujung ke FBH (Sumber & Tujuan sama): kinematic, collider mati
    void PasangKeFBH(Ujung u, AudioClip suara, float volume)
    {
        u.mode = Mode.FBH;
        u.waktuPasang = Time.time; // Catat urutan pemasangan (untuk pemeriksaan kerapatan)
        u.lifeline = null;
        SetFisikaUjung(u, true, false);
        PutarSuara(suara, volume);
    }

    // Copot ujung dari FBH jadi benda lepas (fisika nyala)
    void LepasDariFBH(Ujung u, AudioClip suara, float volume)
    {
        u.mode = Mode.Bebas;
        SetFisikaUjung(u, false, true);
        if (u.rb != null) u.rb.velocity = Vector3.zero;
        AbaikanPemain(u, true);
        PutarSuara(suara, volume);
    }

    // FBH dicopot paksa dari pemain (fisika FBH nyala; ujung yang menempel tetap kinematic & ikut FBH)
    void CopotFBHPaksa()
    {
        if (!FBHDipakai) return;
        inventaris.Unequip(ItemEquip.JenisSlot.FullBodyHarness); // Dilempar oleh Inventaris
        if (fullBodyHarness.rb != null) fullBodyHarness.rb.velocity = Vector3.zero; // Jatuh/menggantung, tidak terlempar
        AbaikanFBH();
        fbhDipakaiSebelumnya = false;
    }

    // ================= INPUT =================
    // Tombol dibaca HANYA oleh lanyard pertama di daftar, tapi berlaku untuk semua lanyard
    void Update()
    {
        if (inventaris == null || daftar.Count == 0 || daftar[0] != this) return;
        if (GamePasang.Aktif) return; // Selama game, tombol T/Y tidak aktif
        ProsesTombolTujuan();
        ProsesTombolSumber();
    }

    // T: menatap Tujuan lepas = pasang ke FBH. Tidak menatap Tujuan = copot salah satu dari FBH.
    void ProsesTombolTujuan()
    {
        if (!Input.GetKeyDown(tombolTujuan) || !FBHDipakai) return; // Hanya bisa kalau FBH dipakai

        // Cek apakah sedang menatap Tujuan yang lepas (milik lanyard mana pun)
        if (kamera != null && Physics.SphereCast(kamera.transform.position, radiusTatap, kamera.transform.forward,
                out RaycastHit hit, jarakPasang, layerTatap, QueryTriggerInteraction.Ignore))
        {
            foreach (var l in daftar)
            {
                if (l == null || !l.Siap || l.tujuan.mode != Mode.Bebas || !l.LiputanTujuan(hit.collider)) continue;
                SistemLanyard lt = l;
                JalankanGame(GamePasang.Jenis.Tujuan, rapat => // Pasang setelah game selesai
                {
                    if (!lt.FBHDipakai || lt.tujuan.mode != Mode.Bebas) return; // Keadaan berubah selama game: batal
                    lt.PasangKeFBH(lt.tujuan, lt.suaraAmbilTujuan, lt.volumeSuaraAmbilTujuan);
                    lt.tujuan.rapat = rapat; // Rapat hanya kalau password benar
                });
                return;
            }
        }

        foreach (var l in daftar) // Tidak menatap Tujuan: copot satu (prioritas bebas, urut dari pertama)
        {
            if (l != null && l.Siap && l.tujuan.mode == Mode.FBH) { l.LepasDariFBH(l.tujuan, l.suaraLepasTujuan, l.volumeSuaraLepasTujuan); return; }
        }
    }

    // Tombol Sumber: Sumber di tangan -> pasang ke FBH. Tangan kosong -> ambil satu Sumber dari FBH ke tangan.
    void ProsesTombolSumber()
    {
        if (!Input.GetKeyDown(tombolSumber) || !FBHDipakai) return; // Hanya bisa kalau FBH dipakai

        foreach (var l in daftar) // Pasang Sumber yang dipegang ke FBH
        {
            if (l == null || !l.Siap || !l.SumberDiTanganIni()) continue;
            inventaris.PindahkanDariTangan(l.sumber.item);
            l.PasangKeFBH(l.sumber, l.suaraAmbilSumber, l.volumeSuaraAmbilSumber);
            return;
        }

        if (inventaris.peganganTanganKanan != null) return; // Tangan harus kosong untuk mengambil Sumber dari FBH

        foreach (var l in daftar)
        {
            if (l == null || !l.Siap || l.sumber.mode != Mode.FBH) continue;
            inventaris.Equip(l.sumber.item); // Pindah ke tangan lewat Inventaris
            if (inventaris.peganganTanganKanan == l.sumber.item) // Berhasil masuk tangan
            {
                l.sumber.mode = Mode.Tangan;
                l.PutarSuara(l.suaraLepasSumber, l.volumeSuaraLepasSumber);
            }
            return;
        }
    }

    // ================= FASE A: sebelum Inventaris menempelkan item =================
    void LateUpdate()
    {
        if (!Siap) return;

        SinkronStatus();

        if (sumber.mode == Mode.Lifeline && sumber.lifeline != null)
            sumber.lifeline.Tempatkan(sumber.tf, sumber.tLifeline); // Sumber di Lifeline selalu di posisinya

        if (sumber.mode == Mode.Lifeline && DiPemain(tujuan)) ProsesTarik(); // Tarik-menarik dengan pemain
        else BatasiPasangan(sumber, tujuan); // Selain itu: benda lepas ditarik/menggantung/terseret
    }

    // Samakan status ujung dengan kejadian di luar script ini (E, buang, FBH dilepas)
    void SinkronStatus()
    {
        bool dipegang = inventaris.SedangDipegang(sumber.item);
        if (dipegang)
        {
            if (sumber.mode != Mode.Tangan) { sumber.mode = Mode.Tangan; sumber.lifeline = null; } // Diambil (E) dari Lifeline/tanah
        }
        else if (sumber.mode == Mode.Tangan)
        {
            sumber.mode = Mode.Bebas; // Dilempar dari tangan (E)
            AbaikanPemain(sumber, true);
        }

        // Default tidak rapat: rapat hanya berlaku selagi barang terpasang
        if (!FBHDipakai) rapatFBH = false;
        if (tujuan.mode != Mode.FBH) tujuan.rapat = false;
        if (sumber.mode != Mode.Lifeline) sumber.rapat = false;

        bool dipakai = FBHDipakai;
        if (dipakai != fbhDipakaiSebelumnya)
        {
            fbhDipakaiSebelumnya = dipakai;
            if (!dipakai) AbaikanFBH(); // FBH baru lepas: jangan menabrak pemain
        }
    }

    // Sumber di Lifeline + Tujuan di FBH yang dipakai
    void ProsesTarik()
    {
        Vector3 pT = TitikTali(tujuan);
        Vector3 pS = TitikTali(sumber);
        if (Vector3.Distance(pS, pT) <= batasJarakTali) return; // Tali masih longgar, tidak ada tarikan

        // 1. Sumber ikut tertarik sepanjang Lifeline
        sumber.tLifeline = sumber.lifeline.HitungTarik(sumber.tLifeline, pT, sumber.offsetTitikTali, batasJarakTali);
        sumber.lifeline.Tempatkan(sumber.tf, sumber.tLifeline);

        pS = TitikTali(sumber);
        if (Vector3.Distance(pS, pT) <= batasJarakTali + 0.001f) return; // Sumber masih bisa mengikuti pemain

        // 2. Sumber mentok tapi pemain masih terlalu jauh -> tentukan yang copot
        //    Prioritas: FBH longgar -> Tujuan longgar -> Sumber longgar -> semua rapat (pemain tertahan)
        if (!rapatFBH) { CopotFBHPaksa(); return; }

        if (!tujuan.rapat) { LepasDariFBH(tujuan, suaraLepasTujuan, volumeSuaraLepasTujuan); return; }

        if (!sumber.rapat) // Sumber copot dari Lifeline, jadi benda berfisika dan diseret pemain
        {
            sumber.lifeline = null;
            sumber.mode = Mode.Bebas;
            SetFisikaUjung(sumber, false, true);
            if (sumber.rb != null) sumber.rb.velocity = Vector3.zero;
            AbaikanPemain(sumber, true);
            return;
        }

        if (tahanPlayer) { waktuTertahan = Time.time; TahanPlayer(pS, pT); } // Semua rapat: pemain tertahan (catat waktunya)
    }

    // Tahan pemain di dalam bola berjari-jari batasJarakTali dari Sumber (3D: jatuh pun tertahan dan berayun)
    void TahanPlayer(Vector3 pS, Vector3 pT)
    {
        Vector3 d = pT - pS;
        float jarak = d.magnitude;
        if (jarak <= batasJarakTali || jarak < 0.0001f) return;

        Vector3 keSumber = -d / jarak; // Arah dari pemain ke Sumber

        // Kaki di/dekat lantai: tahan MENDATAR saja (pemain tidak terangkat), gravitasi tidak dibuang
        if (tarikMendatarDiTanah && controller != null && penggerak != null && penggerak.DianggapDiTanah)
        {
            TahanMendatar(d);
            return;
        }

        Vector3 delta = keSumber * (jarak - batasJarakTali); // Geser pemain masuk ke dalam bola

        if (controller != null)
        {
            // Sedikit ke bawah supaya isGrounded tidak berkedip saat ditarik mendatar di tanah
            if (controller.isGrounded && delta.y <= 0.001f && delta.y > -0.05f) delta.y = -0.05f;
            controller.Move(delta); // Lewat CharacterController supaya tidak menembus dinding
        }
        else if (figure != null) figure.position += delta;

        if (penggerak != null) penggerak.TahanTali(keSumber); // Buang kecepatan menjauh, sisanya jadi ayunan
    }

    // Mode di tanah: geser pemain hanya mendatar ke arah Sumber sampai jarak 3D <= batasJarakTali
    void TahanMendatar(Vector3 d)
    {
        Vector3 datar = new Vector3(d.x, 0f, d.z); // Selisih mendatar (Sumber -> Tujuan)
        float h = datar.magnitude; // Jarak mendatar sekarang
        if (h < 0.0001f) return;
        float hMaks = Mathf.Sqrt(Mathf.Max(0f, batasJarakTali * batasJarakTali - d.y * d.y)); // Jarak mendatar maksimum yang diizinkan
        if (h <= hMaks) return; // Sudah dalam batas

        Vector3 delta = -datar / h * (h - hMaks); // Geser mendatar ke arah Sumber
        if (controller.isGrounded) delta.y = -0.05f; // Tempel ke tanah supaya isGrounded tidak berkedip
        controller.Move(delta); // Lewat CharacterController supaya tidak menembus dinding
    }

    // Batasi jarak dua ujung: benda lepas (Sumber/Tujuan/FBH berfisika) ditarik masuk. Jangkar tidak bergeser.
    void BatasiPasangan(Ujung a, Ujung b)
    {
        if (a.mode == Mode.FBH && b.mode == Mode.FBH) return; // Keduanya di FBH yang sama

        Vector3 pA = TitikTali(a);
        Vector3 pB = TitikTali(b);
        Vector3 d = pB - pA;
        float jarak = d.magnitude;
        if (jarak <= batasJarakTali || jarak < 0.0001f) return;

        Rigidbody ra = BodyDari(a);
        Rigidbody rb2 = BodyDari(b);
        if (ra == null && rb2 == null) return; // Dua-duanya jangkar (mis. dua-duanya di pemain)

        Vector3 arah = d / jarak; // Dari A ke B
        float lebih = jarak - batasJarakTali;

        if (ra != null && rb2 != null)
        {
            Geser(ra, arah * (lebih * 0.5f), arah); // Dua-duanya bergeser setengah
            Geser(rb2, -arah * (lebih * 0.5f), -arah);
        }
        else if (ra != null) Geser(ra, arah * lebih, arah);
        else Geser(rb2, -arah * lebih, -arah);
    }

    // Geser benda lepas lalu buang kecepatan yang menjauhi ujung lawan (sisanya = ayunan pendulum)
    void Geser(Rigidbody body, Vector3 delta, Vector3 arahKeLawan)
    {
        body.transform.position += delta;
        float k = Vector3.Dot(body.velocity, arahKeLawan);
        if (k < 0f) body.velocity -= arahKeLawan * k;
    }

    // ================= FASE B: setelah Inventaris menempelkan item =================
    void SetelahInventarisTempel()
    {
        if (!Siap) { lr.enabled = false; return; }

        // Ujung yang menempel di FBH mengikuti FBH (FBH dipakai maupun lepas)
        if (PoseFBH(out Vector3 p, out Quaternion r))
        {
            TempelKeFBH(sumber, p, r);
            TempelKeFBH(tujuan, p, r);
        }

        if (sumber.mode == Mode.Lifeline && sumber.lifeline != null) // Pastikan Sumber di posisinya
            sumber.lifeline.Tempatkan(sumber.tf, sumber.tLifeline);

        // Gambar tali: selalu lurus dari ujung Sumber ke ujung Tujuan
        lr.enabled = true;
        lr.SetPosition(0, TitikTali(sumber));
        lr.SetPosition(1, TitikTali(tujuan));
    }

    void TempelKeFBH(Ujung u, Vector3 posFBH, Quaternion rotFBH)
    {
        if (u.mode != Mode.FBH || u.tf == null) return;
        SetFisikaUjung(u, true, false); // Pastikan kinematic & collider mati selama menempel
        u.tf.position = posFBH + rotFBH * u.offsetPosisiDiFBH;
        u.tf.rotation = rotFBH * Quaternion.Euler(u.offsetRotasiDiFBH);
    }

    // Fungsi untuk memutar suara
    void PutarSuara(AudioClip clip, float volume)
    {
        AudioSource src = audioSource != null ? audioSource : (inventaris != null ? inventaris.audioSource : null);
        if (clip == null || src == null) return;
        src.PlayOneShot(clip, volume); // Sesuai volume field
    }
}