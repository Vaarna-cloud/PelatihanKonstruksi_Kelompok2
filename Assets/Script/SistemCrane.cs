using UnityEngine;
using System.Collections.Generic;

// Sistem crane berbentuk graf 2 baris x 5 kolom.
//  - Kolom  = rotasi crane (5 field sudut, berlaku untuk baris 1 dan 2).
//  - Elemen = posisi hook (10 field posisi lokal, bukan jarak perpindahan).
//  - Baris 1 = jalur atas (kolom 1-5 saling tersambung). Baris 2 = posisi turun.
//    Kolom 1 baris 2 = tempat ambil steel. Kolom 2-5 baris 2 = tempat pasang.
// Hook hanya boleh bergerak lewat jalur graf (naik dulu ke baris 1, geser, baru turun).
// Script ini TIDAK tahu soal suara/AI: ia hanya punya perintah publik (Mulai, KolomSelanjutnya, dst).
public class SistemCrane : MonoBehaviour
{
    public enum Status { Diam, Bergerak, MenungguPasang, Terkunci, Selesai }

    [Header("Referensi")]
    [Tooltip("Objek crane yang berputar. Kosong = objek ini.")]
    public Transform crane;
    [Tooltip("Hook. Harus ANAK LANGSUNG dari crane.")]
    public Transform hook;

    [Header("Rotasi Crane per Kolom (derajat, lokal X Y Z)")]
    [Tooltip("Elemen 0 = kolom 1 ... elemen 4 = kolom 5. Pakai sudut konsisten (mis. -30, bukan 330).")]
    public Vector3[] rotasiKolom = new Vector3[5];

    [Header("Posisi Hook (lokal terhadap crane)")]
    [Tooltip("Baris 1 (atas). Elemen 0 = kolom 1 ... elemen 4 = kolom 5.")]
    public Vector3[] posisiAtas = new Vector3[5];
    [Tooltip("Baris 2 (bawah). Elemen 0 = tempat ambil steel, elemen 1-4 = tempat pasang.")]
    public Vector3[] posisiBawah = new Vector3[5];

    [Header("Waktu & Gerak")]
    [Min(0.01f)] public float durasiPerpindahan = 1f;     // Waktu satu ruas (antar kolom di baris 1, naik/turun kolom 2-5)
    [Min(0.01f)] public float durasiVertikalKolom1 = 3f;  // Waktu naik/turun di kolom 1 (panjang)
    [Tooltip("Kurva halus gerak. Dipakai ke SATU gerakan menerus (rangkaian ruas horizontal tidak berhenti di tiap kolom).")]
    public AnimationCurve kurvaGerak = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Area Perintah (dekat supervisor)")]
    [Tooltip("Collider (Is Trigger). Pemain harus berada di dalamnya agar perintah crane (mulai, kiri, kanan, ulang) diterima. Kosong = bisa dari mana saja.")]
    public Collider areaPerintah;
    [Tooltip("Kosong = dicari otomatis di scene.")]
    public Penggerak_Figur penggerak;
    public string pesanJauh = "Dekati supervisor untuk memberi perintah";

    [Header("Bantuan Editor (klik kanan judul komponen)")]
    [Range(1, 5)] public int kolomRekam = 1;              // Kolom yang direkam / dipratinjau
    public bool tampilkanGizmo = true;                    // Gambar 10 titik & jalur di Scene view
    [Min(0.01f)] public float ukuranGizmo = 0.2f;         // Besar bola gizmo

    [Header("Debug")]
    public bool tampilkanLog = true;                      // Log perintah diterima/ditolak

    // ===== Event untuk script lain =====
    public event System.Action SaatMulai;                 // Mulai diterima
    public event System.Action<int> SaatTiba;             // Hook tiba di baris 2 (isi = indeks kolom 1..4 = tempat pasang)
    public event System.Action SaatTerkunci;              // Pemasangan dimulai, hook tidak bisa pindah lagi
    public event System.Action SaatSemuaTerpasang;        // Tali terakhir dicopot (semua kolom terisi)
    public event System.Action SaatSelesaiKembali;        // Hook sudah balik ke (1,1) setelah semua terpasang
    public event System.Action SaatUlang;                 // Reset dijalankan
    public event System.Action<string> SaatPerintahDitolak; // Alasan perintah ditolak

    // ===== State publik (baca-saja) =====
    public Status StatusSekarang { get { return status; } }
    public int KolomSekarang { get { return simpulSekarang.kolom; } }          // 0 = kolom ambil, 1..4 = tempat pasang
    public bool KolomTerisi(int kolom) { return kolom >= 0 && kolom < 5 && kolomTerisi[kolom]; }

    // ===== Internal =====
    private struct Simpul
    {
        public int baris;   // 0 = baris 1 (atas), 1 = baris 2 (bawah)
        public int kolom;   // 0..4
        public Simpul(int b, int k) { baris = b; kolom = k; }
    }

    private class Gerakan
    {
        public List<Simpul> simpul = new List<Simpul>(); // Titik yang dilewati (min 2)
        public float[] durasiRuas;                       // Durasi tiap ruas
        public float total;                              // Jumlah durasi
    }

    private enum AksiAkhir { TungguPasang, KembaliSelesai }

    private Status status = Status.Diam;
    private Simpul simpulSekarang = new Simpul(0, 0);     // Posisi hook terakhir (di simpul)
    private readonly bool[] kolomTerisi = new bool[5];    // Baris 2 sudah terpasang steel? (kolom 0 tidak pernah terisi)
    private readonly Queue<Gerakan> antrean = new Queue<Gerakan>();
    private Gerakan gerakanAktif;
    private float waktuGerak;
    private AksiAkhir aksiAkhir;
    private bool siap = false;                            // Referensi & posisi sudah lengkap

    // ================= SETUP =================
    void OnValidate()
    {
        PastikanLima(ref rotasiKolom); // Array selalu 5 elemen
        PastikanLima(ref posisiAtas);
        PastikanLima(ref posisiBawah);
    }

    static void PastikanLima(ref Vector3[] a)
    {
        if (a == null) a = new Vector3[5];
        else if (a.Length != 5) System.Array.Resize(ref a, 5);
    }

    void Start()
    {
        if (crane == null) crane = transform;
        if (hook == null) { Debug.LogError("[SistemCrane] Hook belum diisi.", this); enabled = false; return; }
        if (areaPerintah != null)
        {
            if (!areaPerintah.isTrigger) Debug.LogWarning("[SistemCrane] Area Perintah sebaiknya Is Trigger.", this);
            if (penggerak == null) penggerak = FindObjectOfType<Penggerak_Figur>(); // Cari pemain otomatis
        }
        if (hook.parent != crane) Debug.LogWarning("[SistemCrane] Hook harus anak langsung dari crane, kalau tidak posisi lokal tidak cocok.", this);

        if (!PosisiSudahDiisi())
        {
            Debug.LogWarning("[SistemCrane] Posisi hook belum diisi (semua nol). Isi dulu 10 posisi & 5 rotasi. Crane tidak digerakkan.", this);
            return; // siap tetap false: perintah akan ditolak
        }

        siap = true;
        SnapKe(new Simpul(0, 0)); // Awal: hook di baris 1 kolom 1, diam
        status = Status.Diam;
    }

    bool PosisiSudahDiisi()
    {
        for (int i = 0; i < 5; i++)
            if (posisiAtas[i] != Vector3.zero || posisiBawah[i] != Vector3.zero) return true;
        return false;
    }

    // ================= PERINTAH PUBLIK =================
    // Mulai: hanya saat hook diam di (1,1) sebelum mulai (sekali di awal). Ambil steel lalu menuju kolom kosong.
    public bool Mulai()
    {
        if (!DiAreaPerintah()) return Tolak(pesanJauh);
        if (!siap) return Tolak("Crane belum siap (isi posisi dulu).");
        if (status != Status.Diam) return Tolak("Mulai hanya bisa saat hook diam di titik awal.");

        int target = CariKolomKosong(0, +1); // Kolom kosong paling kiri (kolom 2..5)
        if (target < 0) return Tolak("Semua kolom sudah terisi.");

        List<Simpul> jalur = new List<Simpul>();
        jalur.Add(new Simpul(0, 0));
        jalur.Add(new Simpul(1, 0));   // Turun ambil steel
        jalur.Add(new Simpul(0, 0));   // Naik lagi
        TambahHorizontal(jalur, 0, target);
        jalur.Add(new Simpul(1, target)); // Turun di tempat pasang

        MulaiRute(jalur, AksiAkhir.TungguPasang);
        Log("Mulai -> kolom " + (target + 1));
        if (SaatMulai != null) SaatMulai();
        return true;
    }

    public bool KolomSelanjutnya() { return PindahKolom(+1); }   // Kolom kosong terdekat ke arah indeks bertambah
    public bool KolomSebelumnya() { return PindahKolom(-1); }    // Kolom kosong terdekat ke arah indeks berkurang

    // Dipanggil saat impact wrench mulai memasang (poin pertama): hook tidak bisa pindah lagi
    public bool KunciPemasangan()
    {
        if (status != Status.MenungguPasang) return Tolak("Kunci hanya bisa saat hook menunggu di tempat pasang.");
        status = Status.Terkunci;
        Log("Terkunci di kolom " + (simpulSekarang.kolom + 1));
        if (SaatTerkunci != null) SaatTerkunci();
        return true;
    }

    // Dipanggil saat tali steel dicopot (setelah kedua ujung selesai): kolom ditandai terisi, siklus lanjut
    public bool TaliDicopot()
    {
        if (!siap) return Tolak("Crane belum siap.");
        if (status != Status.Terkunci) return Tolak("Tali hanya bisa dicopot setelah pemasangan dimulai.");

        int k = simpulSekarang.kolom;
        kolomTerisi[k] = true;
        int target = CariKolomKosong(0, +1); // Kosong paling kiri (dicari dari ujung, bukan dari kolom tadi)

        List<Simpul> jalur = new List<Simpul>();
        jalur.Add(new Simpul(1, k));
        jalur.Add(new Simpul(0, k));       // Naik
        TambahHorizontal(jalur, k, 0);     // Kembali ke kolom 1 (baris 1)

        if (target < 0) // Semua terpasang: balik diam di (1,1)
        {
            MulaiRute(jalur, AksiAkhir.KembaliSelesai);
            Log("Semua terpasang, kembali ke titik awal.");
            if (SaatSemuaTerpasang != null) SaatSemuaTerpasang(); // Waktu berhenti di sini
        }
        else // Ambil steel baru lalu ke kolom kosong
        {
            jalur.Add(new Simpul(1, 0));
            jalur.Add(new Simpul(0, 0));
            TambahHorizontal(jalur, 0, target);
            jalur.Add(new Simpul(1, target));
            MulaiRute(jalur, AksiAkhir.TungguPasang);
            Log("Tali dicopot, lanjut ke kolom " + (target + 1));
        }
        return true;
    }

    // Reset: hanya boleh setelah semuanya selesai (hook sudah kembali ke titik awal)
    public bool Ulang()
    {
        if (!DiAreaPerintah()) return Tolak(pesanJauh);
        if (!siap) return Tolak("Crane belum siap.");
        if (status != Status.Selesai) return Tolak("Reset hanya bisa setelah semua selesai.");

        for (int i = 0; i < kolomTerisi.Length; i++) kolomTerisi[i] = false;
        SnapKe(new Simpul(0, 0));
        status = Status.Diam;
        Log("Reset.");
        if (SaatUlang != null) SaatUlang();
        return true;
    }

    // Pemain cukup dekat supervisor? Pusat badan pemain harus di dalam collider area (Box/Sphere/Capsule/Mesh convex).
    // Kosong = tidak dibatasi. Hanya dipakai untuk 4 perintah pemain, bukan KunciPemasangan/TaliDicopot.
    bool DiAreaPerintah()
    {
        if (areaPerintah == null) return true;
        if (penggerak == null || penggerak.figure == null) return false;
        CharacterController cc = penggerak.figure.GetComponent<CharacterController>();
        Vector3 p = cc != null ? cc.bounds.center : penggerak.figure.position;
        return (areaPerintah.ClosestPoint(p) - p).sqrMagnitude < 0.0001f;
    }

    // ================= LOGIKA GRAF =================
    bool PindahKolom(int arah)
    {
        if (!DiAreaPerintah()) return Tolak(pesanJauh);
        if (!siap) return Tolak("Crane belum siap.");
        if (status != Status.MenungguPasang) return Tolak("Perintah diabaikan: hook sedang bergerak / terkunci / belum mulai.");

        int k = simpulSekarang.kolom;
        int target = CariKolomKosong(k, arah); // Kolom saat ini tidak dihitung
        if (target < 0) return Tolak("Tidak ada kolom kosong ke arah itu.");

        List<Simpul> jalur = new List<Simpul>();
        jalur.Add(new Simpul(1, k));
        jalur.Add(new Simpul(0, k));       // Naik dulu
        TambahHorizontal(jalur, k, target); // Geser lewat baris 1 (kolom terisi boleh dilewati)
        jalur.Add(new Simpul(1, target));  // Turun di kolom kosong

        MulaiRute(jalur, AksiAkhir.TungguPasang);
        Log("Pindah ke kolom " + (target + 1));
        return true;
    }

    // Cari kolom (1..4) yang baris 2-nya masih kosong, mulai dari 'dari' ke arah 'arah' (kolom 'dari' tidak dihitung)
    int CariKolomKosong(int dari, int arah)
    {
        for (int c = dari + arah; c >= 1 && c <= 4; c += arah)
            if (!kolomTerisi[c]) return c;
        return -1;
    }

    // Tambah simpul baris 1 dari kolom 'dari' (tidak dimasukkan) sampai 'ke' (dimasukkan)
    void TambahHorizontal(List<Simpul> jalur, int dari, int ke)
    {
        int langkah = ke > dari ? 1 : -1;
        for (int c = dari + langkah; c != ke + langkah && dari != ke; c += langkah)
            jalur.Add(new Simpul(0, c));
    }

    // ================= GERAK =================
    void MulaiRute(List<Simpul> jalur, AksiAkhir aksi)
    {
        SusunGerakan(jalur);
        aksiAkhir = aksi;
        status = Status.Bergerak;
        waktuGerak = 0f;
        gerakanAktif = antrean.Dequeue();
    }

    // Pecah jalur jadi gerakan: ruas vertikal berdiri sendiri, ruas horizontal berurutan digabung (menerus, tidak berhenti)
    void SusunGerakan(List<Simpul> jalur)
    {
        antrean.Clear();
        int i = 0;
        while (i < jalur.Count - 1)
        {
            Gerakan g = new Gerakan();
            g.simpul.Add(jalur[i]);
            g.simpul.Add(jalur[i + 1]);
            bool horizontal = jalur[i].kolom != jalur[i + 1].kolom;
            i++;
            if (horizontal) // Gabungkan ruas horizontal berikutnya
            {
                while (i < jalur.Count - 1 && jalur[i].kolom != jalur[i + 1].kolom)
                {
                    g.simpul.Add(jalur[i + 1]);
                    i++;
                }
            }

            int jumlahRuas = g.simpul.Count - 1;
            g.durasiRuas = new float[jumlahRuas];
            for (int r = 0; r < jumlahRuas; r++)
            {
                bool vertikal = g.simpul[r].kolom == g.simpul[r + 1].kolom;
                float d = (vertikal && g.simpul[r].kolom == 0) ? durasiVertikalKolom1 : durasiPerpindahan;
                g.durasiRuas[r] = Mathf.Max(0.01f, d);
                g.total += g.durasiRuas[r];
            }
            antrean.Enqueue(g);
        }
    }

    void Update()
    {
        if (status != Status.Bergerak || gerakanAktif == null) return;

        waktuGerak += Time.deltaTime;

        // Selesaikan gerakan yang sudah habis waktunya (sisa waktu dibawa ke gerakan berikutnya)
        while (gerakanAktif != null && waktuGerak >= gerakanAktif.total)
        {
            waktuGerak -= gerakanAktif.total;
            Simpul akhir = gerakanAktif.simpul[gerakanAktif.simpul.Count - 1];
            SnapKe(akhir); // Pas di titik akhir
            if (antrean.Count > 0) gerakanAktif = antrean.Dequeue();
            else { gerakanAktif = null; SelesaiRute(); return; }
        }

        if (gerakanAktif != null)
        {
            float u = Mathf.Clamp01(waktuGerak / gerakanAktif.total);
            float k = kurvaGerak != null ? Mathf.Clamp01(kurvaGerak.Evaluate(u)) : u; // Kurva halus
            TerapkanGerakan(gerakanAktif, k * gerakanAktif.total);
        }
    }

    // Terapkan pose pada waktu t (0..total) di dalam satu gerakan (interpolasi per ruas)
    void TerapkanGerakan(Gerakan g, float t)
    {
        float mulai = 0f;
        for (int i = 0; i < g.durasiRuas.Length; i++)
        {
            float akhir = mulai + g.durasiRuas[i];
            if (t <= akhir || i == g.durasiRuas.Length - 1)
            {
                float s = Mathf.Clamp01((t - mulai) / g.durasiRuas[i]);
                Simpul a = g.simpul[i], b = g.simpul[i + 1];
                TerapkanPose(Vector3.Lerp(RotasiSimpul(a), RotasiSimpul(b), s),
                             Vector3.Lerp(PosisiSimpul(a), PosisiSimpul(b), s));
                return;
            }
            mulai = akhir;
        }
    }

    void SelesaiRute()
    {
        if (aksiAkhir == AksiAkhir.TungguPasang)
        {
            status = Status.MenungguPasang;
            Log("Tiba di kolom " + (simpulSekarang.kolom + 1) + ", menunggu pemasangan.");
            if (SaatTiba != null) SaatTiba(simpulSekarang.kolom);
        }
        else
        {
            status = Status.Selesai;
            Log("Selesai, hook kembali ke titik awal.");
            if (SaatSelesaiKembali != null) SaatSelesaiKembali();
        }
    }

    // ================= POSE =================
    Vector3 PosisiSimpul(Simpul s) { return s.baris == 0 ? posisiAtas[s.kolom] : posisiBawah[s.kolom]; }
    Vector3 RotasiSimpul(Simpul s) { return rotasiKolom[s.kolom]; } // Sama untuk baris 1 dan 2

    void SnapKe(Simpul s)
    {
        simpulSekarang = s;
        TerapkanPose(RotasiSimpul(s), PosisiSimpul(s));
    }

    void TerapkanPose(Vector3 rotasiLokal, Vector3 posisiLokal)
    {
        crane.localRotation = Quaternion.Euler(rotasiLokal);
        hook.localPosition = posisiLokal;
    }

    // ================= BANTUAN =================
    bool Tolak(string alasan)
    {
        Log("Ditolak: " + alasan);
        if (SaatPerintahDitolak != null) SaatPerintahDitolak(alasan);
        return false;
    }

    void Log(string pesan)
    {
        if (tampilkanLog) Debug.Log("[SistemCrane] " + pesan, this);
    }

    // ================= EDITOR: REKAM & PRATINJAU =================
    static float Sudut(float a) { a %= 360f; if (a > 180f) a -= 360f; if (a < -180f) a += 360f; return a; }

    [ContextMenu("Rekam Rotasi Crane saat ini ke Kolom Terpilih")]
    void RekamRotasi()
    {
        if (crane == null) crane = transform;
        Vector3 e = crane.localEulerAngles;
        rotasiKolom[kolomRekam - 1] = new Vector3(Sudut(e.x), Sudut(e.y), Sudut(e.z));
    }

    [ContextMenu("Rekam Posisi Hook saat ini ke Baris 1 (Atas) Kolom Terpilih")]
    void RekamAtas() { if (hook != null) posisiAtas[kolomRekam - 1] = hook.localPosition; }

    [ContextMenu("Rekam Posisi Hook saat ini ke Baris 2 (Bawah) Kolom Terpilih")]
    void RekamBawah() { if (hook != null) posisiBawah[kolomRekam - 1] = hook.localPosition; }

    [ContextMenu("Pratinjau Baris 1 (Atas) Kolom Terpilih")]
    void PratinjauAtas() { Pratinjau(0); }

    [ContextMenu("Pratinjau Baris 2 (Bawah) Kolom Terpilih")]
    void PratinjauBawah() { Pratinjau(1); }

    void Pratinjau(int baris)
    {
        if (crane == null) crane = transform;
        if (hook == null) return;
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(crane, "Pratinjau Crane");
        UnityEditor.Undo.RecordObject(hook, "Pratinjau Crane");
#endif
        Simpul s = new Simpul(baris, kolomRekam - 1);
        crane.localRotation = Quaternion.Euler(RotasiSimpul(s));
        hook.localPosition = PosisiSimpul(s);
    }

    // Gizmo: 10 titik (kuning = atas, cyan = bawah) + jalur graf
    void OnDrawGizmos()
    {
        if (!tampilkanGizmo) return;
        Transform c = crane != null ? crane : transform;
        if (rotasiKolom == null || posisiAtas == null || posisiBawah == null) return;
        if (rotasiKolom.Length != 5 || posisiAtas.Length != 5 || posisiBawah.Length != 5) return;

        for (int k = 0; k < 5; k++)
        {
            Vector3 a = TitikDunia(c, k, posisiAtas[k]);
            Vector3 b = TitikDunia(c, k, posisiBawah[k]);

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(a, ukuranGizmo);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(b, ukuranGizmo);
            Gizmos.color = Color.white;
            Gizmos.DrawLine(a, b); // Jalur vertikal

            if (k < 4)
                Gizmos.DrawLine(a, TitikDunia(c, k + 1, posisiAtas[k + 1])); // Jalur baris 1

#if UNITY_EDITOR
            UnityEditor.Handles.Label(a + Vector3.up * ukuranGizmo * 1.5f, "1," + (k + 1));
            UnityEditor.Handles.Label(b + Vector3.up * ukuranGizmo * 1.5f, "2," + (k + 1));
#endif
        }
    }

    // Posisi dunia sebuah titik lokal-hook bila crane berotasi sesuai kolom 'k'
    Vector3 TitikDunia(Transform c, int k, Vector3 lokal)
    {
        Matrix4x4 m = Matrix4x4.TRS(c.localPosition, Quaternion.Euler(rotasiKolom[k]), c.localScale);
        if (c.parent != null) m = c.parent.localToWorldMatrix * m;
        return m.MultiplyPoint3x4(lokal);
    }
}