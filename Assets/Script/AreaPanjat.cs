using UnityEngine;

// Area panjat/terbang: di dalam collider ini pemain bisa naik/turun tanpa gravitasi.
// Pasang script ini di objek yang punya Collider (collider harus di objek yang SAMA dengan script ini).
// - Gerak kiri/kanan (WASD, teleport) tetap seperti biasa.
// - Di dalam area pemain dianggap menyentuh tanah (tidak dianggap melayang), jadi aman untuk Nyawa_Figur & AlternatifGerak.
// - Benda Rigidbody lain tidak terpengaruh.
public class AreaPanjat : MonoBehaviour
{
    [Header("Area")]
    [Tooltip("Collider area. Kosong = ambil collider di objek ini.")]
    public Collider area;
    [Tooltip("Centang = collider otomatis dijadikan IsTrigger (wajib agar pemain bisa masuk).")]
    public bool jadikanTrigger = true;

    [Header("Tombol")]
    public KeyCode tombolNaikMulus = KeyCode.I; // Naik mulus (tahan)
    public KeyCode tombolTurunMulus = KeyCode.K; // Turun mulus (tahan)
    public KeyCode tombolNaikPutus = KeyCode.O; // Naik putus-putus
    public KeyCode tombolTurunPutus = KeyCode.L; // Turun putus-putus

    [Header("Gerak Mulus")]
    [Min(0f)] public float kecepatanNaikMulus = 3f; // Kecepatan naik (m/s)
    [Min(0f)] public float kecepatanTurunMulus = 3f; // Kecepatan turun (m/s)

    [Header("Gerak Putus-putus")]
    [Min(0f)] public float jarakNaikPutus = 0.5f; // Jarak naik tiap langkah (meter)
    [Min(0f)] public float jarakTurunPutus = 0.5f; // Jarak turun tiap langkah (meter)
    [Tooltip("Jeda antar langkah saat tombol ditahan. 0 = tidak mengulang (satu tekan satu langkah).")]
    [Min(0f)] public float jedaLangkah = 0.35f;

    private float timerNaik; // Sisa jeda langkah naik
    private float timerTurun; // Sisa jeda langkah turun
    private Penggerak_Figur pemainDidalam; // Pemain yang sedang di area ini
    private Collider colliderPemain; // Collider pemain yang masuk (untuk cek masih di dalam)

    void Awake()
    {
        if (area == null) area = GetComponent<Collider>(); // Cari collider otomatis
        if (area == null) { Debug.LogWarning("[AreaPanjat] Tidak ada Collider di objek ini.", this); return; }
        if (area.gameObject != gameObject) Debug.LogWarning("[AreaPanjat] Collider harus di objek yang sama dengan script ini.", this);
        if (jadikanTrigger) area.isTrigger = true; // Jadikan trigger supaya pemain bisa masuk
    }

    // Dipanggil Penggerak_Figur tiap frame selama pemain di dalam area
    // kecepatan = naik/turun mulus (m/s, positif = naik). langkah = loncatan putus-putus (meter, positif = naik)
    public void BacaInput(out float kecepatan, out float langkah)
    {
        kecepatan = 0f;
        langkah = 0f;

        if (Input.GetKey(tombolNaikMulus)) kecepatan += kecepatanNaikMulus; // Mulus naik
        if (Input.GetKey(tombolTurunMulus)) kecepatan -= kecepatanTurunMulus; // Mulus turun

        timerNaik -= Time.deltaTime;
        timerTurun -= Time.deltaTime;

        // Putus-putus: tekan = satu langkah, ditahan = mengulang tiap jedaLangkah
        bool naik = Input.GetKeyDown(tombolNaikPutus) || (jedaLangkah > 0f && Input.GetKey(tombolNaikPutus) && timerNaik <= 0f);
        bool turun = Input.GetKeyDown(tombolTurunPutus) || (jedaLangkah > 0f && Input.GetKey(tombolTurunPutus) && timerTurun <= 0f);

        if (naik) { langkah += jarakNaikPutus; timerNaik = jedaLangkah; }
        if (turun) { langkah -= jarakTurunPutus; timerTurun = jedaLangkah; }
    }

    void OnTriggerEnter(Collider other)
    {
        Penggerak_Figur p = other.GetComponentInParent<Penggerak_Figur>(); // Hanya pemain yang terpengaruh
        if (p == null) return;
        pemainDidalam = p;
        colliderPemain = other;
        p.MasukAreaPanjat(this);
    }

    void OnTriggerExit(Collider other)
    {
        Penggerak_Figur p = other.GetComponentInParent<Penggerak_Figur>();
        if (p == null) return;
        p.KeluarAreaPanjat(this);
        if (pemainDidalam == p) pemainDidalam = null;
    }

    void Update()
    {
        // Teleport (mati / checkpoint) mematikan collider pemain sehingga OnTriggerExit tidak terkirim.
        // Kalau pemain ternyata sudah tidak di dalam area, lepaskan dari area ini.
        if (pemainDidalam != null && !MasihDiDalam())
        {
            pemainDidalam.KeluarAreaPanjat(this);
            pemainDidalam = null;
            colliderPemain = null;
        }
    }

    // Pemain masih menumpuk area ini? (cek kasar lewat bounds: tidak pernah salah menganggap keluar)
    bool MasihDiDalam()
    {
        if (colliderPemain == null || !colliderPemain.enabled || !colliderPemain.gameObject.activeInHierarchy) return false;
        if (area == null) return true; // Tidak bisa dicek: percaya event trigger
        return area.bounds.Intersects(colliderPemain.bounds);
    }

    void OnDisable()
    {
        if (pemainDidalam != null) pemainDidalam.KeluarAreaPanjat(this); // Area dimatikan saat pemain di dalam
        pemainDidalam = null;
    }
}