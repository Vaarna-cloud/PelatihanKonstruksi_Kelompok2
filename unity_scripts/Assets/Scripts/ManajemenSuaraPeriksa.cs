using UnityEngine;
using TMPro;
using System.Text;

// Manajemen suara untuk pemeriksaan kerapatan. Di sini ditentukan KATA APA yang dianggap "periksa",
// lalu perintahnya diteruskan ke PemeriksaKerapatan. PemeriksaKerapatan tidak perlu diubah.
// Ini hanya PENANGKAP hasil dari luar (Python/Vosk), bukan AI-nya.
//
// UNTUK YANG MENYAMBUNGKAN KE PYTHON: cukup panggil salah satu fungsi publik ini dengan hasil pengenalan:
//   TerimaTeks("please check", 0.92f)     -> teks hasil Vosk + keyakinan (0..1)
//   TerimaPerintah(0.92f)                 -> kalau Python sudah memutuskan ini perintah periksa
//   AturStatusKoneksi(true/false)         -> laporkan Python tersambung / terputus (untuk tampilan)
// Cara menyambung (UDP, socket, file, dll) bebas, ditaruh di tempat yang diberi tanda "TITIK SAMBUNG".
public class ManajemenSuaraPeriksa : MonoBehaviour
{
    [Header("Referensi (kosong = dicari otomatis)")]
    public PemeriksaKerapatan pemeriksa;                      // Script pemeriksa

    [Header("Kata yang Dianggap (default bahasa Inggris untuk Vosk, isi sesukamu)")]
    [Tooltip("Kata/kalimat yang berarti PERIKSA. Huruf besar-kecil dan tanda baca diabaikan.")]
    public string[] kataPeriksa = { "check", "inspect", "check gear", "check harness" };

    [Header("Cara Mencocokkan")]
    [Tooltip("Centang = seluruh ucapan harus sama persis dengan salah satu kata. Kosong = cukup MENGANDUNG kata utuh (mis. 'please check now' cocok dengan 'check').")]
    public bool hanyaPersis = false;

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
    public string teksUji = "check";
    [Range(0f, 1f)] public float yakinUji = 0.95f;

    [Header("Debug")]
    public bool tampilkanLog = true;

    private float waktuPerintahTerakhir = -999f;              // Untuk jeda
    private float waktuTeks = -999f;                          // Waktu textHasil diisi

    void Awake()
    {
        if (pemeriksa == null) pemeriksa = FindObjectOfType<PemeriksaKerapatan>();
        if (pemeriksa == null) Debug.LogError("[ManajemenSuaraPeriksa] PemeriksaKerapatan tidak ditemukan.", this);
        AturStatusKoneksi(false); // Awal: belum tersambung
    }

    // =====================================================================
    // TITIK SAMBUNG (diisi temanmu): terima hasil dari Python di sini,
    // lalu panggil TerimaTeks(...) atau TerimaPerintah(...) di bawah.
    // =====================================================================

    // ================= FUNGSI PUBLIK UNTUK PYTHON =================
    // Hasil Vosk berupa teks. Mengembalikan true kalau pemeriksaan dimulai.
    public bool TerimaTeks(string teks, float yakin = 1f)
    {
        string norm = Normalisasi(teks);
        if (norm == "") return false;

        if (yakin < batasYakin) { Info(Kutip(teks) + " kurang yakin (" + Persen(yakin) + ")"); return false; }
        if (!AdaKata(norm)) { Info(Kutip(teks) + " tidak dikenal"); return false; }

        return Jalankan(Kutip(teks) + " (" + Persen(yakin) + ")");
    }

    // Python sudah memutuskan ini perintah periksa.
    public bool TerimaPerintah(float yakin = 1f)
    {
        if (yakin < batasYakin) { Info("check kurang yakin (" + Persen(yakin) + ")"); return false; }
        return Jalankan("check (" + Persen(yakin) + ")");
    }

    // Laporkan Python tersambung atau tidak (hanya untuk tampilan; keyboard tetap bisa jadi jalan lain)
    public void AturStatusKoneksi(bool terhubung)
    {
        if (textStatus == null) return;
        textStatus.text = terhubung ? "Suara: terhubung" : "Suara: terputus (pakai keyboard)";
        textStatus.color = terhubung ? warnaTerhubung : warnaTerputus;
    }

    // ================= LOGIKA =================
    bool Jalankan(string terdengar)
    {
        if (pemeriksa == null) return false;
        if (Time.time - waktuPerintahTerakhir < jedaAntarPerintah) { Info(terdengar + " diabaikan (jeda)"); return false; }

        bool sedangPeriksa = pemeriksa.SedangMemeriksa; // Dicatat sebelum Mulai() untuk alasan penolakan
        bool berhasil = pemeriksa.Mulai();
        waktuPerintahTerakhir = Time.time;

        string alasan = sedangPeriksa ? "sedang memeriksa" : "terlalu jauh dari rekan";
        Info(terdengar + (berhasil ? ": pemeriksaan dimulai" : ": ditolak (" + alasan + ")"));
        return berhasil;
    }

    // Ucapan cocok dengan salah satu kata?
    bool AdaKata(string norm)
    {
        if (kataPeriksa == null) return false;
        string bungkus = " " + norm + " "; // Spasi di tepi supaya yang dicocokkan kata utuh
        foreach (string kata in kataPeriksa)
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
        if (tampilkanLog) Debug.Log("[ManajemenSuaraPeriksa] " + teks, this);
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
