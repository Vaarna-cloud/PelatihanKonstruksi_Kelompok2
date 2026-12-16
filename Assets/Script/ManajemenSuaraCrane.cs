using UnityEngine;
using TMPro;
using System.Text;

// Manajemen suara untuk crane. Di sini ditentukan KATA APA yang dianggap Kiri, Kanan, Mulai, atau Ulang,
// lalu perintahnya diteruskan ke SistemCrane. SistemCrane tidak perlu diubah.
//
// UNTUK YANG MENYAMBUNGKAN KE PYTHON: cukup panggil salah satu fungsi publik ini dengan hasil pengenalan:
//   TerimaTeks("please start", 0.92f)          -> teks hasil Vosk + keyakinan (0..1)
//   TerimaKategori(Perintah.Kiri, 0.92f)       -> kalau Python sudah memilihkan kategorinya
//   AturStatusKoneksi(true/false)              -> laporkan Python tersambung / terputus (untuk tampilan)
// Cara menyambung (UDP, socket, file, dll) bebas, ditaruh di tempat yang diberi tanda "TITIK SAMBUNG".
public class ManajemenSuaraCrane : MonoBehaviour
{
    public enum Perintah { Mulai, Kiri, Kanan, Ulang }

    [Header("Referensi (kosong = dicari otomatis)")]
    public SistemCrane crane;                                 // Crane yang diperintah

    [Header("Kata yang Dianggap (default bahasa Inggris untuk Vosk, isi sesukamu)")]
    [Tooltip("Kata/kalimat yang berarti MULAI. Huruf besar-kecil dan tanda baca diabaikan.")]
    public string[] kataMulai = { "start", "begin", "run" };
    [Tooltip("Kata/kalimat yang berarti KIRI (kolom sebelumnya).")]
    public string[] kataKiri = { "left", "go left", "previous" };
    [Tooltip("Kata/kalimat yang berarti KANAN (kolom selanjutnya).")]
    public string[] kataKanan = { "right", "go right", "next" };
    [Tooltip("Kata/kalimat yang berarti ULANG dari awal.")]
    public string[] kataUlang = { "reset", "repeat", "retry" };

    [Header("Cara Mencocokkan")]
    [Tooltip("Centang = seluruh ucapan harus sama persis dengan salah satu kata. Kosong = cukup MENGANDUNG kata utuh (mis. 'please start now' cocok dengan 'start').")]
    public bool hanyaPersis = false;
    [Tooltip("Centang = Kiri dan Kanan ditukar (kalau arah kolom di sceneku terbalik dari arah kiri-kanan pemain).")]
    public bool tukarKiriKanan = false;

    [Header("Batas Bertindak")]
    [Range(0f, 1f)] public float batasYakin = 0.7f;           // Keyakinan di bawah ini diabaikan
    [Min(0f)] public float jedaAntarPerintah = 1f;            // Jeda minimum antar dua perintah (detik)

    [Header("UI (opsional)")]
    public TMP_Text textHasil;                                // Teks terdengar + hasil / alasan ditolak
    public TMP_Text textStatus;                               // Status koneksi Python
    [Min(0.5f)] public float durasiTeks = 3f;                 // Lama textHasil tampil (detik)
    public Color warnaTerhubung = new Color(0.4f, 0.9f, 0.4f);
    public Color warnaTerputus = new Color(1f, 0.4f, 0.3f);

    [Header("Uji Tanpa Python")]
    [Tooltip("Isi lalu klik kanan judul komponen > 'Uji: kirim teks ini'.")]
    public string teksUji = "start";
    [Range(0f, 1f)] public float yakinUji = 0.95f;

    [Header("Debug")]
    public bool tampilkanLog = true;

    private float waktuPerintahTerakhir = -999f;              // Untuk jeda
    private string alasanTolak = "";                          // Alasan penolakan dari crane
    private float waktuTeks = -999f;                          // Waktu textHasil diisi

    void Awake()
    {
        if (crane == null) crane = FindObjectOfType<SistemCrane>();
        if (crane == null) Debug.LogError("[ManajemenSuaraCrane] SistemCrane tidak ditemukan.", this);
        AturStatusKoneksi(false); // Awal: belum tersambung
    }

    void OnEnable() { if (crane != null) crane.SaatPerintahDitolak += CatatAlasan; }
    void OnDisable() { if (crane != null) crane.SaatPerintahDitolak -= CatatAlasan; }
    void CatatAlasan(string alasan) { alasanTolak = alasan; }

    // =====================================================================
    // TITIK SAMBUNG (diisi temanmu): terima hasil dari Python di sini,
    // lalu panggil TerimaTeks(...) atau TerimaKategori(...) di bawah.
    // =====================================================================

    // ================= FUNGSI PUBLIK UNTUK PYTHON =================
    // Hasil Vosk berupa teks. Mengembalikan true kalau perintah dijalankan crane.
    public bool TerimaTeks(string teks, float yakin = 1f)
    {
        string norm = Normalisasi(teks);
        if (norm == "") return false;

        if (yakin < batasYakin) { Info(Kutip(teks) + " kurang yakin (" + Persen(yakin) + ")"); return false; }

        int kategori = Cocokkan(norm); // -1 = tidak ada, -2 = ambigu
        if (kategori == -1) { Info(Kutip(teks) + " tidak dikenal"); return false; }
        if (kategori == -2) { Info(Kutip(teks) + " cocok dengan lebih dari satu perintah"); return false; }

        return Jalankan((Perintah)kategori, Kutip(teks) + " (" + Persen(yakin) + ")");
    }

    // Python sudah memilihkan kategorinya sendiri.
    public bool TerimaKategori(Perintah perintah, float yakin = 1f)
    {
        if (yakin < batasYakin) { Info(perintah + " kurang yakin (" + Persen(yakin) + ")"); return false; }
        return Jalankan(perintah, perintah + " (" + Persen(yakin) + ")");
    }

    // Laporkan Python tersambung atau tidak (hanya untuk tampilan; keyboard tetap bisa jadi jalan lain)
    public void AturStatusKoneksi(bool terhubung)
    {
        if (textStatus == null) return;
        textStatus.text = terhubung ? "Suara: terhubung" : "Suara: terputus (pakai keyboard)";
        textStatus.color = terhubung ? warnaTerhubung : warnaTerputus;
    }

    // ================= LOGIKA =================
    // Teruskan ke crane. Kiri/Kanan memakai KolomSebelumnya/KolomSelanjutnya.
    bool Jalankan(Perintah perintah, string terdengar)
    {
        if (crane == null) return false;
        if (Time.time - waktuPerintahTerakhir < jedaAntarPerintah) { Info(terdengar + " diabaikan (jeda)"); return false; }

        alasanTolak = "";
        bool berhasil;
        switch (perintah)
        {
            case Perintah.Mulai: berhasil = crane.Mulai(); break;
            case Perintah.Ulang: berhasil = crane.Ulang(); break;
            case Perintah.Kiri: berhasil = tukarKiriKanan ? crane.KolomSelanjutnya() : crane.KolomSebelumnya(); break;
            default: berhasil = tukarKiriKanan ? crane.KolomSebelumnya() : crane.KolomSelanjutnya(); break; // Kanan
        }

        waktuPerintahTerakhir = Time.time; // Jeda dihitung dari perintah yang diproses (berhasil atau ditolak)
        Info(terdengar + " -> " + perintah + (berhasil ? ": dijalankan" : ": ditolak (" + alasanTolak + ")"));
        return berhasil;
    }

    // Cari kategori yang kata-katanya cocok. -1 = tidak ada, -2 = lebih dari satu kategori
    int Cocokkan(string norm)
    {
        int ditemukan = -1;
        string[][] semua = { kataMulai, kataKiri, kataKanan, kataUlang }; // Urutan = nilai enum Perintah
        for (int k = 0; k < semua.Length; k++)
        {
            if (!AdaKata(norm, semua[k])) continue;
            if (ditemukan != -1) return -2; // Cocok dengan kategori lain juga
            ditemukan = k;
        }
        return ditemukan;
    }

    // Ucapan cocok dengan salah satu kata di daftar?
    bool AdaKata(string norm, string[] daftar)
    {
        if (daftar == null) return false;
        string bungkus = " " + norm + " "; // Spasi di tepi supaya yang dicocokkan kata utuh
        foreach (string kata in daftar)
        {
            string n = Normalisasi(kata);
            if (n == "") continue;
            if (hanyaPersis ? norm == n : bungkus.Contains(" " + n + " ")) return true;
        }
        return false;
    }

    // Huruf kecil, tanda baca jadi spasi, spasi ganda dirapikan
    static string Normalisasi(string teks)
    {
        if (string.IsNullOrEmpty(teks)) return "";
        StringBuilder sb = new StringBuilder();
        bool spasi = true;
        foreach (char c in teks.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) { sb.Append(c); spasi = false; }
            else if (!spasi) { sb.Append(' '); spasi = true; }
        }
        return sb.ToString().Trim();
    }

    static string Kutip(string teks) { return "\"" + teks + "\""; }
    static string Persen(float yakin) { return (yakin * 100f).ToString("0") + "%"; }

    // ================= UI =================
    void Info(string teks)
    {
        if (tampilkanLog) Debug.Log("[ManajemenSuaraCrane] " + teks, this);
        if (textHasil == null) return;
        textHasil.text = "Terdengar: " + teks;
        textHasil.gameObject.SetActive(true);
        waktuTeks = Time.time;
    }

    void Update()
    {
        if (textHasil != null && textHasil.gameObject.activeSelf && Time.time - waktuTeks > durasiTeks)
            textHasil.gameObject.SetActive(false); // Sembunyikan setelah beberapa detik
    }

    // ================= UJI =================
    [ContextMenu("Uji: kirim teks ini")]
    void UjiKirimTeks()
    {
        TerimaTeks(teksUji, yakinUji);
    }
}
