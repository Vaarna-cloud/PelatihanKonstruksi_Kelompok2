using UnityEngine;
using TMPro;
using System;
using System.Collections.Generic;
using System.Text;

// Game pemasangan: pemain harus mengetik "password" (urutan huruf acak) lalu menekan Enter.
// Password persis benar -> hasil RAPAT. Salah / kurang / lebih / waktu habis -> TIDAK rapat.
// Pemain TIDAK diberi tahu benar atau salah, dan huruf yang ia tekan tidak ditampilkan.
// Selama game aktif, Penggerak_Figur (WASDQ) dan DeteksiInteraksi (E) membaca GamePasang.Aktif
// dan mengabaikan tombolnya, jadi tombol itu bebas dipakai sebagai huruf password.
// Script ini hanya MEMBACA input dan mengembalikan hasil lewat callback. Pemasangan barang dilakukan pemanggil.
public class GamePasang : MonoBehaviour
{
    public enum Jenis { FBH, Sumber, Tujuan } // Jenis barang yang dipasang

    // Setelan satu jenis barang (berlaku untuk semua barang sejenis)
    [Serializable]
    public class Pengaturan
    {
        [Min(1)] public int jumlahHuruf = 5;        // Panjang password
        [Min(0.5f)] public float batasWaktu = 8f;   // Batas waktu (detik)
    }

    [Header("Setelan per Jenis")]
    public Pengaturan pengaturanFBH = new Pengaturan();
    public Pengaturan pengaturanSumber = new Pengaturan();
    public Pengaturan pengaturanTujuan = new Pengaturan();

    [Header("Input")]
    [Tooltip("Huruf yang boleh jadi password (dan satu-satunya tombol yang dicatat). Tombol lain, termasuk Backspace, diabaikan.")]
    public KeyCode[] hurufPassword = { KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.Q, KeyCode.E };
    public KeyCode[] tombolEnter = { KeyCode.Return, KeyCode.KeypadEnter }; // Konfirmasi password

    [Header("Tampilan")]
    public TMP_Text textPesan;                                         // Teks di layar (kosong = tanpa tampilan)
    [Tooltip("{0} = password. Contoh hasil: Tekan W S S Q D berurutan lalu Enter")]
    public string kalimat = "Tekan {0} berurutan lalu Enter";
    public string pemisahHuruf = " ";                                  // Pemisah antar huruf di teks
    public bool tampilkanSisaWaktu = true;                             // Tampilkan sisa waktu
    [Tooltip("{0:0.0} = sisa waktu (detik, satu desimal)")]
    public string formatWaktu = "Sisa waktu: {0:0.0} detik";           // Format sisa waktu (baris kedua)

    // ===== STATUS (untuk script lain) =====
    public static bool Aktif { get; private set; }                      // Game sedang berjalan? (input WSADQE diblokir)
    public static GamePasang Instance { get; private set; }            // Satu game per scene

    private readonly List<KeyCode> target = new List<KeyCode>();       // Password yang benar
    private readonly List<KeyCode> masukan = new List<KeyCode>();      // Huruf yang ditekan pemain
    private float sisaWaktu;                                           // Sisa waktu
    private int frameMulai = -1;                                       // Frame game dimulai (tombol pemicu diabaikan)
    private string teksPassword = "";                                  // Password dalam bentuk teks
    private Action<bool> saatSelesai;                                  // Callback hasil (true = rapat)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic() { Aktif = false; Instance = null; }      // Jaga-jaga kalau Domain Reload dimatikan

    void Awake()
    {
        if (textPesan != null) textPesan.enabled = false; // Sembunyi di awal
    }

    void OnEnable() { Instance = this; }

    void OnDisable()
    {
        if (Instance == this) Instance = null;
        if (Aktif) { Aktif = false; Sembunyi(); } // Batal tanpa hasil
    }

    // Mulai game. Return false kalau game lain masih berjalan.
    // selesai(true) = password benar (rapat), selesai(false) = tidak rapat.
    public bool Mulai(Jenis jenis, Action<bool> selesai)
    {
        if (Aktif) return false;

        Pengaturan p = Ambil(jenis);
        int jumlah = Mathf.Max(1, p.jumlahHuruf);
        if (hurufPassword == null || hurufPassword.Length == 0) { Debug.LogWarning("[GamePasang] hurufPassword kosong.", this); return false; }

        // Buat password acak (huruf boleh berulang)
        target.Clear();
        var sb = new StringBuilder();
        for (int i = 0; i < jumlah; i++)
        {
            KeyCode k = hurufPassword[UnityEngine.Random.Range(0, hurufPassword.Length)];
            target.Add(k);
            if (i > 0) sb.Append(pemisahHuruf);
            sb.Append(k.ToString());
        }
        teksPassword = sb.ToString();

        masukan.Clear();
        sisaWaktu = Mathf.Max(0.5f, p.batasWaktu);
        saatSelesai = selesai;
        frameMulai = Time.frameCount;
        Aktif = true;

        if (textPesan != null) textPesan.enabled = true;
        PerbaruiTeks();
        return true;
    }

    void Update()
    {
        if (!Aktif) return;

        sisaWaktu -= Time.deltaTime;
        if (sisaWaktu <= 0f) { Selesai(false); return; } // Waktu habis: terpasang tapi tidak rapat

        // Tombol pemicu (E / T) masih terbaca di frame yang sama: abaikan frame itu
        if (Time.frameCount != frameMulai)
        {
            foreach (var e in tombolEnter)
                if (Input.GetKeyDown(e)) { Selesai(Cocok()); return; } // Enter: periksa password

            foreach (var h in hurufPassword)
                if (Input.GetKeyDown(h)) masukan.Add(h); // Catat huruf (tombol lain diabaikan)
        }

        PerbaruiTeks();
    }

    // Password persis sama (jumlah dan urutan)?
    bool Cocok()
    {
        if (masukan.Count != target.Count) return false;
        for (int i = 0; i < target.Count; i++)
            if (masukan[i] != target[i]) return false;
        return true;
    }

    void Selesai(bool rapat)
    {
        Aktif = false;
        Sembunyi(); // Pesan langsung hilang (tanpa fade)
        var cb = saatSelesai;
        saatSelesai = null;
        if (cb != null) cb(rapat);
    }

    void Sembunyi()
    {
        if (textPesan != null) textPesan.enabled = false;
    }

    void PerbaruiTeks()
    {
        if (textPesan == null) return;
        string t = string.Format(kalimat, teksPassword);
        if (tampilkanSisaWaktu) t += "\n" + string.Format(formatWaktu, Mathf.Max(0f, sisaWaktu));
        textPesan.text = t;
    }

    Pengaturan Ambil(Jenis j)
    {
        switch (j)
        {
            case Jenis.FBH: return pengaturanFBH;
            case Jenis.Sumber: return pengaturanSumber;
            default: return pengaturanTujuan;
        }
    }
}