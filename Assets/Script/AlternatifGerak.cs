using UnityEngine;

public class AlternatifGerak : MonoBehaviour
{
    [Header("Referensi")]
    public Penggerak_Figur penggerak;                             // Referensi ke script gerak utama
    public Transform kamera;                                      // Kamera untuk menentukan arah
    public CharacterController controller;                        // CharacterController pemain

    [Header("Tombol Teleport")]
    public KeyCode tombolIsiDaya = KeyCode.Z;                     // Tahan untuk menambah jarak
    public KeyCode tombolTeleport = KeyCode.X;                    // Tekan untuk meluncur

    [Header("Pengaturan Teleport (Super Dash)")]
    [Tooltip("Jarak maksimal meluncur jika daya penuh.")]
    public float jarakSorotMaks = 10f;                            // Jarak maksimal
    [Tooltip("Kecepatan meluncur ke target (m/s).")]
    public float kecepatanMeluncur = 100f;                        // Kecepatan dash
    [Tooltip("Waktu (detik) yang dibutuhkan untuk mencapai jarak maksimal dari 0.")]
    public float waktuIsiPenuh = 1f;                              // Waktu charge penuh
    [Tooltip("Waktu (detik) yang dibutuhkan untuk turun dari maksimal ke 0.")]
    public float waktuTurunPenuh = 1f;                            // Waktu turun daya
    public LayerMask lapisanHalangan = ~0;                        // Layer penghalang (tembok/lantai)

    [Header("Visual Penanda Teleport")]
    public GameObject prefabPenanda;                              // Prefab persegi panjang
    [Tooltip("Titik awal munculnya penanda (misal: taruh empty object di kaki player).")]
    public Transform titikAwalPenanda;                            // Posisi asal penanda
    public Vector3 offsetPosisiPenanda = Vector3.zero;            // Offset posisi penanda
    public Vector3 offsetRotasiPenanda = Vector3.zero;            // Offset rotasi penanda
    public enum SumbuPanjang { X, Y, Z }                          // Pilihan sumbu stretch
    public SumbuPanjang sumbuPanjang = SumbuPanjang.Z;            // Default sumbu Z

    private GameObject penandaAktif;                              // Instance penanda
    private Vector3 _skalaAwalPenanda;                            // Simpan skala awal prefab

    [Header("Pengaturan Putar (Snap Turn)")]
    public KeyCode tombolPutarKiri = KeyCode.LeftArrow;           // Tombol putar kiri (snap)
    public KeyCode tombolPutarKanan = KeyCode.RightArrow;         // Tombol putar kanan (snap)
    public float sudutSnap = 45f;                                 // Sudut putaran
    public float jedaSnap = 0.2f;                                 // Jeda antar putaran

    [Header("Pengaturan Pitch (Atas/Bawah)")]
    public KeyCode tombolPitchAtas = KeyCode.UpArrow;             // Tombol pitch atas
    public KeyCode tombolPitchBawah = KeyCode.DownArrow;          // Tombol pitch bawah
    public float sudutSnapPitch = 15f;                            // Sudut tiap langkah pitch (derajat)
    public float jedaSnapPitch = 0.2f;                            // Jeda antar langkah pitch (detik)

    // State internal
    private float timerSnap = 0f;                                 // Timer untuk snap turn
    private float timerSnapPitch = 0f;                            // Timer untuk snap pitch
    private float _dayaTeleport = 0f;                             // Nilai daya (0 sampai 1)
    private Vector3 _targetTeleport;                              // Titik akhir teleport
    private Vector3 _arahHorizontal;                              // Arah horizontal sorotan

    void Start()
    {
        if (penggerak == null) penggerak = GetComponent<Penggerak_Figur>(); // Cari komponen otomatis
        if (controller == null) controller = GetComponent<CharacterController>(); // Cari CC otomatis
        if (kamera == null && Camera.main != null) kamera = Camera.main.transform; // Cari kamera utama

        if (prefabPenanda != null)
        {
            penandaAktif = Instantiate(prefabPenanda);            // Buat instance penanda
            _skalaAwalPenanda = penandaAktif.transform.localScale; // Simpan skala awal
            penandaAktif.SetActive(false);                        // Sembunyikan di awal
        }
    }

    void Update()
    {
        if (penggerak == null || kamera == null || controller == null) return; // Guard

        ProsesPutar();                                            // Proses putar kiri/kanan
        ProsesPitch();                                            // Proses pitch atas/bawah
        ProsesTeleport();                                         // Proses teleport
    }

    void ProsesPutar()
    {
        timerSnap -= Time.deltaTime;                              // Kurangi timer snap

        if (Input.GetKey(tombolPutarKiri) && timerSnap <= 0f)     // Jika tombol kiri ditekan & cooldown habis
        {
            penggerak.TambahYaw(-sudutSnap);                      // Putar ke kiri
            timerSnap = jedaSnap;                                 // Reset cooldown
        }
        else if (Input.GetKey(tombolPutarKanan) && timerSnap <= 0f) // Jika tombol kanan ditekan & cooldown habis
        {
            penggerak.TambahYaw(sudutSnap);                       // Putar ke kanan
            timerSnap = jedaSnap;                                 // Reset cooldown
        }
    }

    void ProsesPitch()
    {
        timerSnapPitch -= Time.deltaTime;                         // Kurangi timer snap pitch

        float input = 0f;                                         // Inisialisasi input pitch
        if (Input.GetKey(tombolPitchAtas)) input += 1f;           // Tambah jika atas
        if (Input.GetKey(tombolPitchBawah)) input -= 1f;          // Kurang jika bawah

        if (input != 0f && timerSnapPitch <= 0f)                  // Ada input & cooldown habis
        {
            penggerak.TambahPitch(-input * sudutSnapPitch);       // Pitch satu langkah (putus-putus)
            timerSnapPitch = jedaSnapPitch;                       // Reset cooldown
        }
    }

    void ProsesTeleport()
    {
        // 1. LOGIKA ISI DAYA (CHARGE)
        if (Input.GetKey(tombolIsiDaya))                          // Jika tombol charge ditahan
        {
            _dayaTeleport += Time.deltaTime / Mathf.Max(0.01f, waktuIsiPenuh); // Tambah daya
        }
        else                                                      // Jika dilepas
        {
            _dayaTeleport -= Time.deltaTime / Mathf.Max(0.01f, waktuTurunPenuh); // Kurangi daya
        }
        _dayaTeleport = Mathf.Clamp01(_dayaTeleport);             // Batasi antara 0 dan 1

        // 2. UPDATE TARGET & VISUAL PENANDA
        UpdatePenandaDanTarget();                                 // Update visual & target

        // 3. EKSEKUSI TELEPORT (SAAT TOMBOL DITEKAN)
        if (Input.GetKeyDown(tombolTeleport) && _dayaTeleport > 0.05f) // Jika tombol teleport ditekan & daya cukup
        {
            // SYARAT MUTLAK: HARUS DI TANAH
            if (penggerak.DianggapDiTanah)                            // Cek apakah karakter sedang menyentuh tanah
            {
                penggerak.MulaiMeluncur(_targetTeleport, kecepatanMeluncur); // Eksekusi meluncur

                _dayaTeleport = 0f;                               // Reset daya
                if (penandaAktif != null) penandaAktif.SetActive(false); // Sembunyikan penanda
            }
            else
            {
                Debug.LogWarning("Tidak bisa teleport: Karakter sedang di udara / jatuh!"); // Peringatan
            }
        }
    }

    void UpdatePenandaDanTarget()
    {
        if (_dayaTeleport <= 0.01f)                               // Jika daya terlalu kecil
        {
            if (penandaAktif != null) penandaAktif.SetActive(false); // Sembunyikan penanda
            return;
        }

        if (penandaAktif != null) penandaAktif.SetActive(true);   // Tampilkan penanda

        // Tentukan arah horizontal dari kamera (abaikan pitch atas/bawah)
        _arahHorizontal = kamera.forward;                         // Ambil arah kamera
        _arahHorizontal.y = 0f;                                   // Abaikan Y (horizontal saja)
        if (_arahHorizontal.sqrMagnitude < 0.01f) _arahHorizontal = transform.forward; // Fallback jika nol
        _arahHorizontal.Normalize();                              // Normalisasi

        // Hitung jarak berdasarkan daya saat ini (0 s/d Maksimal)
        float jarakAktual = jarakSorotMaks * _dayaTeleport;       // Jarak proporsional dengan daya

        // Cek apakah ada tembok di depan (jika iya, jarak berhenti di tembok)
        if (Physics.Raycast(transform.position, _arahHorizontal, out RaycastHit hit, jarakAktual, lapisanHalangan, QueryTriggerInteraction.Ignore))
        {
            if (Vector3.Angle(hit.normal, Vector3.up) > 45f)      // Jika itu dinding tegak
            {
                jarakAktual = hit.distance;                       // Berhenti di dinding
            }
        }

        // Tentukan titik target di ujung jarak
        _targetTeleport = transform.position + _arahHorizontal * jarakAktual; // Hitung titik akhir

        // Update Visual Penanda (Persegi Panjang)
        Vector3 asalPenanda = titikAwalPenanda != null ? titikAwalPenanda.position : transform.position; // Tentukan titik asal
        Vector3 posisiTengah = asalPenanda + (_arahHorizontal * (jarakAktual / 2f)); // Letakkan di tengah

        penandaAktif.transform.position = posisiTengah + offsetPosisiPenanda; // Terapkan offset posisi
        penandaAktif.transform.rotation = Quaternion.LookRotation(_arahHorizontal) * Quaternion.Euler(offsetRotasiPenanda); // Terapkan offset rotasi

        // Panjangkan (Stretch) sumbu yang dipilih
        switch (sumbuPanjang)
        {
            case SumbuPanjang.X:
                penandaAktif.transform.localScale = new Vector3(jarakAktual, _skalaAwalPenanda.y, _skalaAwalPenanda.z); // Panjangkan X
                break;
            case SumbuPanjang.Y:
                penandaAktif.transform.localScale = new Vector3(_skalaAwalPenanda.x, jarakAktual, _skalaAwalPenanda.z); // Panjangkan Y
                break;
            case SumbuPanjang.Z:
                penandaAktif.transform.localScale = new Vector3(_skalaAwalPenanda.x, _skalaAwalPenanda.y, jarakAktual); // Panjangkan Z
                break;
        }
    }
}