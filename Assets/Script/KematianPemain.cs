using UnityEngine;

// Saat nyawa pemain mencapai 0, pemain dipindahkan (teleport) ke sebuah titik.
// Hanya MEMBACA Nyawa_Figur; tidak mengubah script lain. Teleport memakai pola yang sama dengan SistemCheckPoint.
public class KematianPemain : MonoBehaviour
{
    [Header("Referensi (kosong = dicari otomatis)")]
    public Nyawa_Figur nyawa;                      // Sumber nyawa pemain
    public Penggerak_Figur penggerak;              // Untuk mengambil Figure (badan pemain)

    [Header("Titik Kemunculan")]
    [Tooltip("Pemain dipindahkan ke posisi titik ini saat nyawa 0.")]
    public Transform titikKemunculan;
    public Vector3 offsetPosisi = Vector3.zero;    // Geser posisi dari titik kemunculan

    [Header("Pengaturan")]
    [Min(0f)] public float jeda = 0f;              // Tunggu sekian detik setelah nyawa 0 sebelum teleport
    [Tooltip("Centang = nyawa dikembalikan penuh setelah teleport. Kosong = nyawa tetap 0.")]
    public bool pulihkanNyawa = true;

    [Header("Debug")]
    public bool tampilkanLog = true;

    private bool sudahDitangani;                   // Kematian ini sudah diproses (reset saat nyawa naik lagi)
    private float waktuMati = -1f;                 // Waktu nyawa menyentuh 0

    void Start()
    {
        if (nyawa == null) nyawa = FindObjectOfType<Nyawa_Figur>();
        if (penggerak == null) penggerak = FindObjectOfType<Penggerak_Figur>();
        if (nyawa == null || penggerak == null) Debug.LogError("[KematianPemain] Nyawa_Figur / Penggerak_Figur tidak ditemukan.", this);
        if (titikKemunculan == null) Debug.LogWarning("[KematianPemain] Titik Kemunculan belum diisi.", this);
    }

    void Update()
    {
        if (nyawa == null || penggerak == null) return;

        if (nyawa.healthSaatIni > 0f) { sudahDitangani = false; waktuMati = -1f; return; } // Hidup: siap untuk kematian berikutnya
        if (sudahDitangani) return;                                                        // Sudah diproses

        if (waktuMati < 0f) waktuMati = Time.time;                                         // Catat saat nyawa 0
        if (Time.time - waktuMati < jeda) return;                                          // Tunggu jeda

        sudahDitangani = true;
        Teleport();
    }

    // Pindahkan Figure ke titik kemunculan
    void Teleport()
    {
        if (titikKemunculan == null || penggerak.figure == null) return;

        CharacterController cc = penggerak.figure.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;                       // Matikan sementara supaya perpindahan tidak ditolak fisika

        penggerak.figure.position = titikKemunculan.position + offsetPosisi;
        Physics.SyncTransforms();                                 // Paksa fisika membaca posisi baru

        if (cc != null) cc.enabled = true;

        if (pulihkanNyawa) nyawa.healthSaatIni = nyawa.healthMaks; // Hidup lagi dengan nyawa penuh

        if (tampilkanLog) Debug.Log("[KematianPemain] Nyawa 0, pemain dipindah ke " + titikKemunculan.name, this);
    }
}
