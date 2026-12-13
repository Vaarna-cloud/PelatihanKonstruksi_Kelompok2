using UnityEngine;

// Pengalih Display 1-4: menggeser display semua kamera aktif.
// N = geser ke display sebelumnya, M = geser ke display selanjutnya (tombol bisa diganti di Inspector).
// Saat mulai, display tiap kamera TIDAK diubah (sesuai Target Display di Inspector kamera).
// Setiap penekanan menggeser SEMUA kamera aktif satu display (susunan antar kamera tetap).
// Canvas (opsional) hanya tampil saat kamera berada di display tertentu (bawaan Display 1).
// Di Editor: ganti dropdown "Display" di Game view untuk melihat display yang dituju.
// Di build: display tambahan otomatis diaktifkan kalau monitornya tersambung.
public class PengalihDisplay : MonoBehaviour
{
    [Header("Tombol")]
    public KeyCode tombolSebelumnya = KeyCode.N;   // Geser ke display sebelumnya
    public KeyCode tombolSelanjutnya = KeyCode.M;  // Geser ke display selanjutnya

    [Header("Pengaturan")]
    [Range(1, 8)] public int jumlahDisplay = 4;    // Berapa display yang dipakai (mulai dari Display 1)
    [Tooltip("Centang = dari display terakhir lanjut ke pertama (dan sebaliknya). Kosong = berhenti di ujung.")]
    public bool berputar = true;

    [Header("Yang Dipindahkan")]
    public Camera[] kamera;                        // Kamera yang digeser (kosong = semua kamera aktif di scene)

    [Header("Canvas (opsional)")]
    public Canvas canvas;                          // Canvas UI (kosong = tidak diatur)
    [Range(1, 8)] public int displayCanvas = 1;    // Canvas hanya tampil saat kamera ada di display ini
    [Tooltip("Kamera yang dicek display-nya. Kosong = kamera aktif pertama. Pilih kamera yang aktif (bukan yang dimatikan).")]
    public Camera kameraAcuan;

    [Header("Debug")]
    public bool tampilkanLog = true;

    void Start()
    {
        // Hanya mengaktifkan display yang sudah dipakai kamera (di build); tidak memindahkan apa pun
        foreach (var c in Daftar()) Aktifkan(c.targetDisplay);
        PerbaruiCanvas(); // Canvas ikut display awal
    }

    void Update()
    {
        if (Input.GetKeyDown(tombolSelanjutnya)) Geser(+1);
        if (Input.GetKeyDown(tombolSebelumnya)) Geser(-1);
    }

    // Kamera yang digeser: daftar manual, atau semua kamera yang aktif
    Camera[] Daftar()
    {
        Camera[] semua = (kamera != null && kamera.Length > 0) ? kamera : FindObjectsOfType<Camera>();
        var hasil = new System.Collections.Generic.List<Camera>();
        foreach (var c in semua)
            if (c != null && c.enabled && c.gameObject.activeInHierarchy) hasil.Add(c); // Kamera mati diabaikan
        return hasil.ToArray();
    }

    // Geser display semua kamera satu langkah
    void Geser(int arah)
    {
        int jumlah = Mathf.Max(1, jumlahDisplay);
        Camera[] daftar = Daftar();

        if (!berputar) // Berhenti di ujung: batal kalau ada kamera yang akan keluar batas
        {
            foreach (var c in daftar)
            {
                int tujuan = c.targetDisplay + arah;
                if (tujuan < 0 || tujuan > jumlah - 1) return;
            }
        }

        foreach (var c in daftar)
        {
            int baru = (c.targetDisplay + arah) % jumlah;
            if (baru < 0) baru += jumlah;                 // Putar di ujung
            c.targetDisplay = baru;
            Aktifkan(baru);
            if (tampilkanLog) Debug.Log("[PengalihDisplay] " + c.name + " -> Display " + (baru + 1), c);
        }

        PerbaruiCanvas(); // Canvas tampil/hilang sesuai display baru
    }

    // Canvas hanya menyala saat kamera acuan berada di displayCanvas
    void PerbaruiCanvas()
    {
        if (canvas == null) return;
        Camera acuan = kameraAcuan;
        if (acuan == null)
        {
            Camera[] daftar = Daftar();
            if (daftar.Length > 0) acuan = daftar[0];
        }
        if (acuan == null) return;
        canvas.enabled = acuan.targetDisplay == displayCanvas - 1; // Dimatikan lewat komponen Canvas, objek tetap aktif
    }

    // Aktifkan display di build (Display 1 selalu aktif; di Editor tidak berpengaruh)
    void Aktifkan(int indeks)
    {
        if (indeks > 0 && indeks < Display.displays.Length) Display.displays[indeks].Activate();
    }
}
