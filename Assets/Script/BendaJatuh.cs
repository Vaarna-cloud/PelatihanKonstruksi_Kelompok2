using UnityEngine;

// Otomatis ditambahkan oleh PemicuBendaJatuh ke benda yang di-spawn.
// Saat benda (Rigidbody) menabrak pemain, kirim massa & kecepatan benturan ke Nyawa_Figur.
[RequireComponent(typeof(Rigidbody))]
public class BendaJatuh : MonoBehaviour
{
    [Header("Umur Benda")]
    [Tooltip("Berapa detik benda bertahan sejak MUNCUL, lalu otomatis hilang (Destroy). Isi 0 atau negatif = tidak pernah hilang.")]
    public float durasiHidup = 10f;

    private Rigidbody rb;                                         // Rigidbody benda (untuk massa)
    private float waktuTerakhirKena = -999f;                      // Waktu terakhir benda ini mengenai pemain

    void Awake()
    {
        rb = GetComponent<Rigidbody>();                           // Ambil Rigidbody
    }

    void Start()
    {
        // Mulai hitung umur sejak benda aktif/muncul. Kalau durasiHidup > 0, jadwalkan Destroy.
        if (durasiHidup > 0f)
            Destroy(gameObject, durasiHidup);
    }

    void OnCollisionEnter(Collision tabrakan)
    {
        Nyawa_Figur nyawa = tabrakan.collider.GetComponentInParent<Nyawa_Figur>(); // Hanya pemain yang punya Nyawa_Figur
        if (nyawa == null) return;

        if (Time.time - waktuTerakhirKena < nyawa.jedaImpactPerBenda) return; // Cegah damage berulang saat memantul
        waktuTerakhirKena = Time.time;

        nyawa.TerimaImpact(rb.mass, tabrakan.relativeVelocity.magnitude); // Massa x kecepatan benturan
    }
}