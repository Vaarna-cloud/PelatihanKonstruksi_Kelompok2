using UnityEngine;
using System.Collections.Generic;

// Player menggunakan CharacterController, bukan Rigidbody.
public class Penggerak_Figur : MonoBehaviour
{
    [Header("Referensi Transform")]
    public Transform figure;                                      // Badan karakter
    public Transform kepala;                                      // Kepala karakter

    [Header("Tombol Translasi")]
    public KeyCode tombolMaju = KeyCode.W;                        // Tombol maju
    public KeyCode tombolMundur = KeyCode.S;                      // Tombol mundur
    public KeyCode tombolKiri = KeyCode.A;                        // Tombol geser kiri
    public KeyCode tombolKanan = KeyCode.D;                       // Tombol geser kanan

    [Header("Kecepatan")]
    public float kecepatanGerak = 5f;                             // Kecepatan gerak horizontal normal
    public KeyCode tombolPerlambat = KeyCode.Q;                   // Tombol untuk memperlambat
    [Range(0f, 1f)] public float faktorPerlambat = 0.5f;          // Persentase perlambatan (0.5 = setengah kecepatan)

    [Header("Kecepatan Udara")]
    [Range(0f, 1f)] public float faktorGerakUdara = 0.1f;        // Pengali kecepatan saat di udara (10% dari normal)
    [Min(0f)] public float toleransiJatuh = 0.15f;               // Waktu jeda sebelum gerakan udara diperlambat
    [Min(0.01f)] public float durasiPerlambatanUdara = 0.35f;    // Durasi transisi perlambatan di udara

    [Header("Gravitasi (manual, bisa diatur)")]
    public float gravitasi = -9.81f;                             // Gaya gravitasi (negatif = ke bawah)

    [Header("Mouse")]
    public float sensitivitasMouse = 2f;                          // Seberapa sensitif gerakan mouse
    public KeyCode tombolMenoleh = KeyCode.Mouse0;               // Tahan klik kiri untuk menoleh (dipakai kalau kursor di tengah dimatikan)
    [Tooltip("Centang = kursor dikunci di tengah & disembunyikan, menoleh otomatis tanpa klik. Kosong = menoleh dengan tahan klik kiri.")]
    public bool kursorDiTengah = true;                           // Mode kursor terkunci di tengah
    [Tooltip("Tombol melepas kursor (misal untuk klik UI). Klik kiri di game untuk mengunci lagi.")]
    public KeyCode tombolLepasKursor = KeyCode.Escape;           // Lepas kunci kursor

    [Header("Tahanan Pandangan (PSEUDO-HAPTIC saat membaut)")]
    [Tooltip("Seberapa berat pandangan saat ditahan: 0 = bebas, 1 = terkunci total. Ditahan oleh ImpactWrench saat membaut.")]
    [Range(0f, 1f)] public float kekuatanTahanPandang = 1f;      // Kekuatan tahanan (1 = terkunci)

    [Header("Batas Kepala")]
    public float batasAtasKepala = -80f;                         // Batas maksimal mendongak (derajat)
    public float batasBawahKepala = 80f;                         // Batas maksimal menunduk (derajat)

    [Header("Deteksi Tanah (untuk teleport)")]
    [Tooltip("Jarak cek tanah ke bawah kaki. Dipakai teleport supaya tetap bisa walau tali menahan pemain (isGrounded false).")]
    [Min(0f)] public float jarakProbeTanah = 0.2f;               // Jarak cek tanah ke bawah (meter)

    [Header("Tanjakan")]
    public float batasSudutTanjakan = 50f;                       // Batas kemiringan lantai yang bisa didaki

    [Header("Dorong Benda (CharacterController)")]
    [Min(0f)] public float pengaliDorongGlobal = 4f;             // Seberapa kuat pemain mendorong benda
    [Min(0f)] public float pengaliTahananGlobal = 1f;            // Seberapa berat benda yang didorong
    public bool dorongSkalaKecepatan = false;                    // Jika true, dorongan tergantung kecepatan lari
    [Min(0.01f)] public float durasiDorongKontinu = 0.15f;       // Seberapa lama dorongan diterapkan

    // ===== State internal =====
    private CharacterController controller;                      // Referensi ke komponen CharacterController
    private float pitchKepala = 0f;                              // Rotasi vertikal kepala (atas/bawah)
    private float yawFigure = 0f;                                // Rotasi horizontal badan (kiri/kanan)
    private float velocityY = 0f;                                // Kecepatan vertikal (untuk jatuh/lompat)
    private float waktuDiUdara = 0f;                             // Waktu selama berada di udara
    private bool tahanPandang = false;                           // Pandangan sedang ditahan?

    // ===== Ayunan tali lanyard (pendulum) =====
    [Header("Ayunan Tali (Lanyard)")]
    [Min(0f)] public float redamanAyun = 0.3f;                   // Peredam ayunan saat di udara (besar = cepat berhenti)
    [Min(0f)] public float gesekanAyunDiTanah = 8f;              // Peredam ayunan saat menyentuh tanah
    private Vector3 kecepatanAyun = Vector3.zero;                // Kecepatan horizontal sisa ayunan (inersia)

    // ===== Area panjat (naik/turun tanpa gravitasi) =====
    private readonly List<AreaPanjat> daftarArea = new List<AreaPanjat>(); // Area panjat yang sedang dimasuki
    private AreaPanjat AreaAktif { get { return daftarArea.Count > 0 ? daftarArea[daftarArea.Count - 1] : null; } } // Yang terakhir dimasuki

    // ===== Dorongan dari hazard =====
    private Vector3 doronganAktif = Vector3.zero;                // Kekuatan dorongan yang sedang aktif
    private float peluruhanDorongan = 5f;                        // Seberapa cepat dorongan menghilang

    // ===== State Meluncur (Super Dash) =====
    private bool _sedangMeluncur = false;                        // Apakah sedang dalam mode meluncur
    private Vector3 _targetMeluncur;                             // Titik tujuan meluncur
    private float _kecepatanMeluncur;                            // Kecepatan saat meluncur

    // ===== Data untuk sistem Nyawa_Figur =====
    public bool DiTanah { get; private set; }                    // Status apakah karakter menginjak tanah
    public float KecepatanJatuhTerakhir { get; private set; }    // Kecepatan saat menghantam tanah (untuk damage)
    public float KecepatanTurun { get { return Mathf.Max(0f, -velocityY); } } // Kecepatan jatuh SAAT INI (m/s, 0 jika naik) untuk suara jatuh

    void Start()
    {
        if (figure == null) figure = transform;                  // Jika figure belum diisi, pakai objek ini

        controller = figure.GetComponent<CharacterController>(); // Ambil komponen CharacterController
        if (controller == null)
        {
            Debug.LogError("[Penggerak_Figur] Figure tidak punya CharacterController!"); // Error jika tidak ada
            enabled = false;                                     // Matikan script
            return;
        }

        controller.slopeLimit = batasSudutTanjakan;              // Atur batas tanjakan sesuai field

        if (kursorDiTengah) KunciKursor(true);                   // Mulai dengan kursor terkunci di tengah

        if (kepala != null)
        {
            pitchKepala = kepala.localEulerAngles.x;             // Ambil rotasi awal kepala
            if (pitchKepala > 180f) pitchKepala -= 360f;         // Konversi 350 menjadi -10
        }

        yawFigure = figure.eulerAngles.y;                        // Ambil arah hadap awal badan
        DiTanah = controller.isGrounded;                         // Cek apakah awal game menginjak tanah
    }

    void Update()
    {
        // --- 1. Menoleh dengan mouse ---
        if (kursorDiTengah) // Mode kursor di tengah: lepas/kunci kursor
        {
            if (Input.GetKeyDown(tombolLepasKursor)) KunciKursor(false); // Lepas kursor
            else if (Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0)) KunciKursor(true); // Klik = kunci lagi
        }

        // Menoleh: kursor terkunci = selalu menoleh; mode lama = tahan klik kiri
        bool menoleh = kursorDiTengah ? Cursor.lockState == CursorLockMode.Locked : Input.GetKey(tombolMenoleh);
        if (menoleh)
        {
            float mouseX = Input.GetAxis("Mouse X") * sensitivitasMouse * PengaliPandang; // Baca gerakan mouse X
            float mouseY = Input.GetAxis("Mouse Y") * sensitivitasMouse * PengaliPandang; // Baca gerakan mouse Y

            yawFigure += mouseX;                                 // Putar badan horizontal
            pitchKepala = Mathf.Clamp(pitchKepala - mouseY, batasAtasKepala, batasBawahKepala); // Putar kepala vertikal (dibatasi)

            if (kepala != null) kepala.localRotation = Quaternion.Euler(pitchKepala, 0f, 0f); // Terapkan ke kepala
        }

        if (controller == null) return;                          // Hentikan jika controller tidak ada

        // --- 2. Rotasi badan ---
        figure.rotation = Quaternion.Euler(0f, yawFigure, 0f);   // Terapkan rotasi horizontal ke badan

        // --- 3. LOGIKA MELUNCUR (SUPER DASH) ---
        if (_sedangMeluncur)
        {
            Vector3 posisiSekarang = transform.position;         // Posisi saat ini
            Vector3 arahKeTarget = _targetMeluncur - posisiSekarang; // Arah menuju target
            arahKeTarget.y = 0f;                                 // Abaikan Y, fokus horizontal

            float jarakTersisa = arahKeTarget.magnitude;         // Hitung sisa jarak

            if (jarakTersisa < 0.1f || _kecepatanMeluncur <= 0f) // Jika sudah dekat atau berhenti
            {
                _sedangMeluncur = false;                         // Matikan mode meluncur
            }
            else
            {
                float langkah = _kecepatanMeluncur * Time.deltaTime; // Hitung jarak langkah frame ini
                if (langkah > jarakTersisa) langkah = jarakTersisa; // Jangan overshoot

                controller.Move(arahKeTarget.normalized * langkah); // Gerakkan secara fisika

                if ((controller.collisionFlags & CollisionFlags.Sides) != 0) // Jika nabrak tembok di samping
                {
                    _sedangMeluncur = false;                     // Berhenti meluncur
                }

                velocityY += gravitasi * Time.deltaTime;         // Tetap kena gravitasi (agar jatuh jika di udara)
            }

            if (_sedangMeluncur) return;                         // Jika masih meluncur, skip gerakan normal
        }

        // --- 4. Membaca arah gerakan (WASD Normal) ---
        Vector3 arah = Vector3.zero;                             // Inisialisasi arah nol
        if (!GamePasang.Aktif && Input.GetKey(tombolMaju)) arah += figure.forward;     // Tambah vektor maju
        if (!GamePasang.Aktif && Input.GetKey(tombolMundur)) arah -= figure.forward;   // Tambah vektor mundur
        if (!GamePasang.Aktif && Input.GetKey(tombolKanan)) arah += figure.right;      // Tambah vektor kanan
        if (!GamePasang.Aktif && Input.GetKey(tombolKiri)) arah -= figure.right;       // Tambah vektor kiri

        arah.y = 0f;                                             // Pastikan hanya horizontal
        Vector3 arahNormalWASD = arah.normalized;                // Normalisasi agar diagonal tidak lebih cepat

        // --- 5. Mengatur kecepatan gerak ---
        float kecepatanSkrg = kecepatanGerak;                    // Mulai dari kecepatan dasar
        if (!GamePasang.Aktif && Input.GetKey(tombolPerlambat)) kecepatanSkrg *= (1f - Mathf.Clamp01(faktorPerlambat)); // Perlambat jika tahan Q

        // --- 5b. Area panjat ---
        daftarArea.RemoveAll(a => a == null);                    // Buang area yang sudah dihancurkan
        AreaPanjat area = AreaAktif;                             // Area panjat yang aktif (null = tidak sedang di area)
        bool diArea = area != null;                              // Sedang di dalam area panjat?
        bool diTanahEfektif = controller.isGrounded || diArea;   // Di area dianggap menyentuh tanah (tidak melayang)
        float kecepatanPanjat = 0f;                              // Kecepatan naik/turun mulus (m/s)
        float langkahPanjat = 0f;                                // Langkah naik/turun putus-putus (meter)
        if (diArea) area.BacaInput(out kecepatanPanjat, out langkahPanjat); // Baca tombol area

        // --- 6. Gravitasi ---
        if (diArea) velocityY = 0f;                              // Di area panjat: tidak terpengaruh gravitasi
        else if (controller.isGrounded && velocityY < 0f)             // Jika di tanah dan sedang turun
            velocityY = -2f;                                     // Tempelkan ke tanah (cegah melayang)
        else
            velocityY += gravitasi * Time.deltaTime;             // Tambah kecepatan jatuh jika di udara

        // --- 7. Menghitung waktu di udara ---
        if (diTanahEfektif) waktuDiUdara = 0f;            // Reset waktu jika di tanah
        else waktuDiUdara += Time.deltaTime;                     // Tambah waktu jika di udara

        // --- 8. Perlambatan gerakan horizontal di udara ---
        float progresJatuh = 0f;                                 // Progres transisi ke kecepatan udara
        if (durasiPerlambatanUdara > 0f)
        {
            progresJatuh = Mathf.Clamp01((waktuDiUdara - toleransiJatuh) / durasiPerlambatanUdara); // Hitung progres
        }

        float pengaliUdara = Mathf.Lerp(1f, Mathf.Clamp01(faktorGerakUdara), progresJatuh * progresJatuh); // Interpolasi kecepatan
        kecepatanSkrg *= pengaliUdara;                           // Terapkan pengali udara

        // --- 9. Menggabungkan gerakan ---
        Vector3 gerak = arahNormalWASD * kecepatanSkrg;          // Gabungkan arah dan kecepatan
        gerak.y = velocityY + kecepatanPanjat;                                     // Masukkan kecepatan vertikal (gravitasi)

        gerak += doronganAktif;                                  // Tambahkan dorongan dari hazard
        doronganAktif = Vector3.Lerp(doronganAktif, Vector3.zero, peluruhanDorongan * Time.deltaTime); // Kurangi dorongan perlahan

        gerak.x += kecepatanAyun.x;                              // Tambahkan inersia ayunan tali
        gerak.z += kecepatanAyun.z;
        float redamAyun = diTanahEfektif ? gesekanAyunDiTanah : redamanAyun; // Di tanah lebih cepat berhenti
        kecepatanAyun = Vector3.Lerp(kecepatanAyun, Vector3.zero, Mathf.Clamp01(redamAyun * Time.deltaTime)); // Redam ayunan

        bool sebelumnyaDiTanah = diTanahEfektif;          // Simpan status tanah sebelum bergerak
        float kecepatanSebelumMendarat = velocityY;              // Simpan kecepatan sebelum bergerak

        if (langkahPanjat != 0f) controller.Move(Vector3.up * langkahPanjat); // Langkah putus-putus (sekali loncat)
        controller.Move(gerak * Time.deltaTime);                 // Eksekusi gerakan

        // --- 10. Mendeteksi pendaratan ---
        DiTanah = controller.isGrounded || diArea;                         // Update status tanah (di area = dianggap di tanah)

        if (!sebelumnyaDiTanah && DiTanah)                       // Jika baru saja mendarat
        {
            KecepatanJatuhTerakhir = Mathf.Max(0f, -kecepatanSebelumMendarat); // Simpan kecepatan jatuh
            velocityY = -2f;                                     // Reset kecepatan vertikal
            waktuDiUdara = 0f;                                   // Reset timer udara
        }
    }

    // Pengali gerak pandangan: 1 = bebas, 0 = terkunci (dipengaruhi tahanan)
    private float PengaliPandang { get { return tahanPandang ? 1f - Mathf.Clamp01(kekuatanTahanPandang) : 1f; } }

    // Tahan/lepas pandangan (dipanggil ImpactWrench saat membaut) - pseudo-haptic: tangan "berat"
    public void TahanPandang(bool aktif) { tahanPandang = aktif; }

    // Kunci/lepas kursor di tengah layar
    void KunciKursor(bool kunci)
    {
        Cursor.lockState = kunci ? CursorLockMode.Locked : CursorLockMode.None; // Kunci ke tengah / bebas
        Cursor.visible = !kunci;                                 // Sembunyikan kursor saat terkunci
    }

    // ===== Area panjat: dipanggil AreaPanjat saat pemain masuk/keluar =====
    public void MasukAreaPanjat(AreaPanjat a) { if (a != null && !daftarArea.Contains(a)) daftarArea.Add(a); }
    public void KeluarAreaPanjat(AreaPanjat a) { daftarArea.Remove(a); }

    // Dianggap di tanah: menyentuh tanah ATAU sedang di area panjat (dipakai AlternatifGerak)
    // Di udara SEKARANG: status controller terakhir (termasuk gerakan tambahan dari SistemLanyard setelah Update ini).
    // Beda dengan DiTanah yang dicatat sekali per frame tepat setelah Move di Update (bisa "tanah" padahal tali mengangkat pemain).
    public bool DiUdaraSekarang { get { return controller != null && !controller.isGrounded && AreaAktif == null; } }

    // Ditambah cek fisik ke bawah kaki: saat tali tegang, isGrounded bisa false padahal kaki masih di tanah
    public bool DianggapDiTanah { get { return controller != null && (controller.isGrounded || AreaAktif != null || ProbeTanah()); } }

    // Cek ada lantai (tidak terlalu miring) tepat di bawah kaki, tidak bergantung isGrounded
    bool ProbeTanah()
    {
        float r = Mathf.Max(0.01f, controller.radius * 0.9f);                       // Radius bola cek (sedikit lebih kecil dari badan)
        Vector3 pusat = figure.TransformPoint(controller.center);                   // Pusat kapsul di dunia
        float turun = controller.height * 0.5f - r + jarakProbeTanah;               // Jarak dari pusat bola ke bawah kaki + toleransi
        if (Physics.SphereCast(pusat, r, Vector3.down, out RaycastHit h, turun, ~0, QueryTriggerInteraction.Ignore))
            return Vector3.Angle(h.normal, Vector3.up) <= batasSudutTanjakan;       // Lantai, bukan dinding
        return false;
    }

    // Fungsi untuk menerima dorongan dari HazardArea
    public void TerapkanDorongan(Vector3 arah, float kekuatan, float peluruhan)
    {
        if (arah.sqrMagnitude < 0.001f) return;                  // Jika arah nol, abaikan
        doronganAktif = arah.normalized * kekuatan;              // Set vektor dorongan
        peluruhanDorongan = Mathf.Max(0.01f, peluruhan);         // Set kecepatan peluruhan
    }

    // Fungsi untuk mendorong benda mati yang punya Rigidbody
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        BisaDidorong target = hit.collider.GetComponentInParent<BisaDidorong>(); // Cari script BisaDidorong
        if (target == null || target.rb == null) return;         // Jika tidak ada, abaikan

        Vector3 arah = target.rb.position - figure.position;     // Hitung arah dorong (menjauhi pemain)
        arah.y = 0f;                                             // Hanya horizontal
        if (arah.sqrMagnitude < 0.0001f) return;                 // Jika terlalu dekat, abaikan
        arah.Normalize();                                        // Normalisasi arah

        float kekuatan = pengaliDorongGlobal * target.kekuatanDorong; // Hitung kekuatan dorong

        if (dorongSkalaKecepatan)                                // Jika dorongan tergantung kecepatan
        {
            float kecepatanPemain = new Vector3(controller.velocity.x, 0f, controller.velocity.z).magnitude; // Kecepatan horizontal
            kekuatan *= Mathf.Clamp01(kecepatanPemain / Mathf.Max(0.01f, kecepatanGerak)); // Skala kekuatan
        }

        float tahananEfektif = pengaliTahananGlobal * target.tahanan; // Hitung tahanan benda
        if (tahananEfektif >= kekuatan) return;                  // Jika benda terlalu berat, tidak bergerak

        float doronganBersih = kekuatan - tahananEfektif;        // Hitung sisa kekuatan
        target.rb.AddForce(arah * doronganBersih * durasiDorongKontinu, ForceMode.VelocityChange); // Terapkan gaya

        if (target.batasKecepatanHorizontal > 0f)                // Jika ada batas kecepatan
        {
            Vector3 v = target.rb.velocity;                      // Ambil kecepatan saat ini
            Vector3 horizontal = new Vector3(v.x, 0f, v.z);      // Ambil komponen horizontal
            if (horizontal.magnitude > target.batasKecepatanHorizontal) // Jika melebihi batas
            {
                horizontal = horizontal.normalized * target.batasKecepatanHorizontal; // Batasi
                target.rb.velocity = new Vector3(horizontal.x, v.y, horizontal.z); // Terapkan kembali
            }
        }
    }

    // Fungsi untuk menambah yaw (dipanggil Snap Turn)
    public void TambahYaw(float derajat) { yawFigure += derajat * PengaliPandang; }

    // Fungsi untuk menambah pitch (dipanggil Pitch Tombol)
    public void TambahPitch(float derajat)
    {
        pitchKepala = Mathf.Clamp(pitchKepala + derajat * PengaliPandang, batasAtasKepala, batasBawahKepala); // Batasi pitch
        if (kepala != null) kepala.localRotation = Quaternion.Euler(pitchKepala, 0f, 0f); // Terapkan ke kepala
    }

    // Dipanggil SistemLanyard saat tali tegang. arahKeSumber = arah (unit) dari pemain ke titik Sumber.
    // Membuang kecepatan yang menjauhi Sumber, sisanya (menyamping) menjadi ayunan pendulum.
    public void TahanTali(Vector3 arahKeSumber)
    {
        Vector3 v = new Vector3(kecepatanAyun.x, velocityY, kecepatanAyun.z); // Kecepatan pemain saat ini
        float keluar = -Vector3.Dot(v, arahKeSumber);            // Positif = sedang menjauhi Sumber
        if (keluar > 0f) v += arahKeSumber * keluar;             // Buang komponen yang menjauh
        kecepatanAyun = new Vector3(v.x, 0f, v.z);               // Simpan sisa horizontal sebagai ayunan
        velocityY = v.y;                                         // Simpan sisa vertikal
    }

    // Fungsi untuk memulai mode meluncur (Super Dash)
    public void MulaiMeluncur(Vector3 target, float kecepatan)
    {
        _targetMeluncur = target;                                // Set target
        _kecepatanMeluncur = kecepatan;                          // Set kecepatan
        _sedangMeluncur = true;                                  // Aktifkan mode
        velocityY = 1f;                                          // Beri sedikit lompatan agar tidak nyangkut
    }
}