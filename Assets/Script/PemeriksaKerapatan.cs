using UnityEngine;
using TMPro;
using System.Collections;
using System.Collections.Generic;

// Pemeriksaan kerapatan perlengkapan ("buddy check"): rekan memeriksa FBH dan Tujuan pemain.
// Sumber tidak diperiksa. Tiap benda diperiksa dengan jeda waktunya sendiri, lalu hasilnya muncul
// ("Full Body Harness Rapat", "Tujuan Pertama Tidak Rapat", ...) dan memudar setelah beberapa detik.
// Script ini TIDAK membaca tombol: pemicunya script lain (mis. InputManualPeriksa) lewat Mulai().
// Pemain harus berada di dalam Area Pemeriksa (collider trigger milik rekan).
public class PemeriksaKerapatan : MonoBehaviour
{
    [Header("Referensi (kosong = dicari otomatis)")]
    public Inventaris inventaris;                            // Untuk cek FBH dipakai
    public Penggerak_Figur penggerak;                        // Untuk posisi pemain

    [Header("Area Pemeriksa (dekat rekan)")]
    [Tooltip("Collider (Is Trigger). Pemain harus berada di dalamnya agar bisa minta diperiksa. Kosong = bisa dari mana saja.")]
    public Collider areaPemeriksa;
    public string pesanJauh = "Dekati rekan untuk diperiksa";

    [Header("Waktu Pemeriksaan (detik per benda)")]
    [Min(0f)] public float waktuFBH = 2f;                    // Lama memeriksa FBH
    [Tooltip("Lama tiap Tujuan, urut dari yang pertama dipasang. Kalau Tujuan lebih banyak dari isi daftar, elemen terakhir dipakai.")]
    public float[] waktuTujuan = { 2f, 2f };

    [Header("Pesan")]
    public string pesanMemeriksa = "Memeriksa kerapatan perlengkapan...";
    public string pesanSelesai = "Hasil pemeriksaan:";       // Kosong = tetap pakai pesan memeriksa
    public string namaFBH = "Full Body Harness";
    public string namaTujuan = "Tujuan";
    [Tooltip("Dipakai bila Tujuan terpasang lebih dari satu. Urut dari yang pertama dipasang.")]
    public string[] namaUrutan = { "Pertama", "Kedua", "Ketiga", "Keempat" };
    public string akhiranRapat = "Rapat";
    public string akhiranTidakRapat = "Tidak Rapat";
    public string pesanFBHBelumDipakai = "Full Body Harness belum dipakai";
    public string pesanTanpaTujuan = "Tidak ada Tujuan yang terpasang";
    public Color warnaRapat = new Color(0.4f, 0.9f, 0.4f);   // Warna baris hasil rapat
    public Color warnaTidakRapat = new Color(1f, 0.4f, 0.3f); // Warna baris hasil tidak rapat

    [Header("Tampilan")]
    public TMP_Text textPesan;                               // Teks pesan
    [Min(0f)] public float durasiTampil = 4f;                // Lama hasil bertahan sebelum memudar (detik)
    [Min(0f)] public float durasiFade = 1f;                  // Lama memudar (detik)

    public bool SedangMemeriksa { get { return sedang; } }

    private bool sedang = false;                             // Sedang memeriksa?
    private Coroutine rutin;                                 // Coroutine pesan aktif
    private CharacterController cc;                          // CharacterController pemain

    void Awake()
    {
        if (inventaris == null) inventaris = FindObjectOfType<Inventaris>();
        if (penggerak == null) penggerak = FindObjectOfType<Penggerak_Figur>();
        if (penggerak != null && penggerak.figure != null) cc = penggerak.figure.GetComponent<CharacterController>();
        if (areaPemeriksa != null && !areaPemeriksa.isTrigger) Debug.LogWarning("[PemeriksaKerapatan] Area Pemeriksa sebaiknya Is Trigger.", this);
        if (textPesan != null) textPesan.gameObject.SetActive(false);
    }

    // ================= PERINTAH PUBLIK =================
    // Minta diperiksa. False kalau sedang memeriksa atau pemain terlalu jauh dari rekan.
    public bool Mulai()
    {
        if (sedang) return false;
        if (!DiAreaPemeriksa())
        {
            Tampilkan(pesanJauh);
            MulaiMemudar();
            return false;
        }
        if (rutin != null) StopCoroutine(rutin);
        rutin = StartCoroutine(Periksa());
        return true;
    }

    // ================= PEMERIKSAAN =================
    IEnumerator Periksa()
    {
        sedang = true;
        List<string> baris = new List<string>();
        Tampilkan(Susun(pesanMemeriksa, baris));

        // 1. Full Body Harness
        yield return new WaitForSeconds(waktuFBH);
        if (inventaris == null || inventaris.fullBodyHarness == null)
        {
            baris.Add(pesanFBHBelumDipakai); // FBH tidak dipakai: Tujuan tidak mungkin terpasang
        }
        else
        {
            baris.Add(BarisHasil(namaFBH, FBHRapat()));
            Tampilkan(Susun(pesanMemeriksa, baris));

            // 2. Tujuan (urut dari yang pertama dipasang)
            List<SistemLanyard> tujuan = DaftarTujuan();
            if (tujuan.Count == 0) baris.Add(pesanTanpaTujuan);
            for (int i = 0; i < tujuan.Count; i++)
            {
                yield return new WaitForSeconds(WaktuUntuk(i));
                string nama = tujuan.Count == 1 ? namaTujuan : namaTujuan + " " + NamaUrutan(i);
                baris.Add(BarisHasil(nama, tujuan[i] != null && tujuan[i].TujuanRapat));
                Tampilkan(Susun(pesanMemeriksa, baris));
            }
        }

        Tampilkan(Susun(string.IsNullOrEmpty(pesanSelesai) ? pesanMemeriksa : pesanSelesai, baris));
        sedang = false;
        yield return MemudarSetelahTampil();
    }

    // FBH rapat kalau semua lanyard melaporkan FBH rapat
    bool FBHRapat()
    {
        foreach (SistemLanyard l in SistemLanyard.SemuaLanyard())
            if (l != null && !l.FBHRapat) return false;
        return true;
    }

    // Tujuan yang menempel di FBH, urut dari yang pertama dipasang
    List<SistemLanyard> DaftarTujuan()
    {
        List<SistemLanyard> daftar = new List<SistemLanyard>();
        foreach (SistemLanyard l in SistemLanyard.SemuaLanyard())
            if (l != null && l.TujuanTerpasang) daftar.Add(l);
        daftar.Sort((a, b) => a.WaktuPasangTujuan.CompareTo(b.WaktuPasangTujuan));
        return daftar;
    }

    float WaktuUntuk(int i)
    {
        if (waktuTujuan == null || waktuTujuan.Length == 0) return 0f;
        return Mathf.Max(0f, waktuTujuan[Mathf.Min(i, waktuTujuan.Length - 1)]);
    }

    string NamaUrutan(int i)
    {
        if (namaUrutan != null && i < namaUrutan.Length && !string.IsNullOrEmpty(namaUrutan[i])) return namaUrutan[i];
        return (i + 1).ToString();
    }

    // Satu baris hasil berwarna, mis. "Tujuan Pertama Rapat"
    string BarisHasil(string nama, bool rapat)
    {
        Color w = rapat ? warnaRapat : warnaTidakRapat;
        return "<color=#" + ColorUtility.ToHtmlStringRGB(w) + ">" + nama + " " + (rapat ? akhiranRapat : akhiranTidakRapat) + "</color>";
    }

    string Susun(string judul, List<string> baris)
    {
        return baris.Count == 0 ? judul : judul + "\n" + string.Join("\n", baris.ToArray());
    }

    // ================= TAMPILAN =================
    void Tampilkan(string teks)
    {
        if (textPesan == null) return;
        textPesan.gameObject.SetActive(true);
        textPesan.canvasRenderer.SetAlpha(1f); // Penuh (batalkan fade sebelumnya)
        textPesan.text = teks;
    }

    void MulaiMemudar()
    {
        if (rutin != null) StopCoroutine(rutin);
        rutin = StartCoroutine(MemudarSetelahTampil());
    }

    // Tunggu durasi tampil, lalu pudar dan sembunyikan
    IEnumerator MemudarSetelahTampil()
    {
        yield return new WaitForSeconds(durasiTampil);
        if (textPesan != null)
        {
            float t = 0f;
            while (t < durasiFade)
            {
                t += Time.deltaTime;
                textPesan.canvasRenderer.SetAlpha(1f - Mathf.Clamp01(t / durasiFade));
                yield return null;
            }
            textPesan.gameObject.SetActive(false);
        }
        rutin = null;
    }

    // ================= AREA =================
    // Pusat badan pemain di dalam collider area? (Box/Sphere/Capsule/Mesh convex). Kosong = tidak dibatasi.
    bool DiAreaPemeriksa()
    {
        if (areaPemeriksa == null) return true;
        if (penggerak == null || penggerak.figure == null) return false;
        Vector3 p = cc != null ? cc.bounds.center : penggerak.figure.position;
        return (areaPemeriksa.ClosestPoint(p) - p).sqrMagnitude < 0.0001f;
    }
}
