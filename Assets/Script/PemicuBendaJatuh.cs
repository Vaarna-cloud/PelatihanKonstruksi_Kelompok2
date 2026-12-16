using UnityEngine;

// Pasang di objek yang punya Collider. Saat pemain menyentuh collider, benda-benda di daftar MUNCUL
// di posisi (objek ini + offset) dan mulai berfisika dari diam (atur offset Y untuk tinggi jatuh).
// Isi daftar dengan prefab (dari Project) ATAU objek di scene (otomatis disembunyikan saat Play).
public class PemicuBendaJatuh : MonoBehaviour
{
    [System.Serializable]
    public class BendaSpawn
    {
        [Tooltip("Prefab (Project) atau objek di scene. Objek scene disembunyikan saat Play lalu dimunculkan.")]
        public GameObject benda;
        [Tooltip("Posisi muncul relatif terhadap objek ini (sumbu dunia). Contoh: Y = 10 untuk jatuh dari 10 m.")]
        public Vector3 offsetPosisi = new Vector3(0f, 5f, 0f);
        public Vector3 offsetRotasi = Vector3.zero;               // Rotasi awal benda (derajat)
    }

    [Header("Area Pemicu")]
    [Tooltip("Collider pemicu. Kosong = ambil collider di objek ini (harus di objek yang sama dengan script).")]
    public Collider area;
    [Tooltip("Centang = collider otomatis dijadikan IsTrigger (wajib agar pemain bisa masuk).")]
    public bool jadikanTrigger = true;
    [Tooltip("Centang = hanya memicu sekali. Kosong = memicu lagi tiap pemain masuk (prefab akan menumpuk).")]
    public bool sekaliSaja = true;

    [Header("Benda yang Muncul")]
    public BendaSpawn[] daftarBenda;

    private bool sudahDipicu = false;                             // Sudah pernah memicu?

    void Awake()
    {
        if (area == null) area = GetComponent<Collider>();        // Cari collider otomatis
        if (area == null) { Debug.LogWarning("[PemicuBendaJatuh] Tidak ada Collider di objek ini.", this); }
        else
        {
            if (area.gameObject != gameObject) Debug.LogWarning("[PemicuBendaJatuh] Collider harus di objek yang sama dengan script ini.", this);
            if (jadikanTrigger) area.isTrigger = true;            // Jadikan trigger supaya pemain bisa masuk
        }

        // Objek scene disembunyikan dulu (belum "ada" saat Play); prefab tidak perlu
        if (daftarBenda == null) return;
        foreach (var b in daftarBenda)
            if (b != null && b.benda != null && b.benda.scene.IsValid()) b.benda.SetActive(false);
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<Penggerak_Figur>() == null) return; // Hanya pemain
        if (sekaliSaja && sudahDipicu) return;
        sudahDipicu = true;

        if (daftarBenda == null) return;
        foreach (var b in daftarBenda)
        {
            if (b == null || b.benda == null) continue;

            Vector3 posisi = transform.position + b.offsetPosisi; // Posisi muncul
            Quaternion rotasi = Quaternion.Euler(b.offsetRotasi);

            GameObject obj;
            if (b.benda.scene.IsValid())
            {
                obj = b.benda;                                    // Objek scene: dipindahkan lalu diaktifkan
                obj.transform.SetPositionAndRotation(posisi, rotasi);
            }
            else
            {
                obj = Instantiate(b.benda, posisi, rotasi);       // Prefab: dibuat baru
            }

            Rigidbody rb = obj.GetComponent<Rigidbody>();
            if (rb == null) rb = obj.AddComponent<Rigidbody>();   // Pastikan berfisika
            if (obj.GetComponent<BendaJatuh>() == null) obj.AddComponent<BendaJatuh>(); // Pasang pendeteksi benturan

            obj.SetActive(true);                                  // Muncul
            rb.isKinematic = false;                               // Fisika nyala
            rb.velocity = Vector3.zero;                           // Mulai dari diam (kecepatan 0)
            rb.angularVelocity = Vector3.zero;
        }
    }
}
