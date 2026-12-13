using UnityEngine;

// Penghubung script -> Animator untuk badan pemain (kaki berayun + tangan kanan).
// Script ini TIDAK berisi gerakan apa pun: hanya mengisi parameter Animator. Clip, state, dan panah
// dibuat di jendela Animation / Animator (di luar script). Hanya MEMBACA Penggerak_Figur dan Inventaris.
//
// Parameter yang harus ada di Animator Controller (nama bisa diubah di field, tapi harus persis sama):
//   berjalan  (Bool)  : true saat bergerak mendatar di tanah  -> kaki berayun
//   laju      (Float) : 0..1 (kecepatan sekarang / kecepatan normal), Q ditahan = kecil -> pengali kecepatan clip Jalan
//   memegang  (Bool)  : true saat tangan kanan memegang barang -> tangan naik dan menahan
public class AnimasiPemain : MonoBehaviour
{
    [Header("Referensi (kosong = dicari otomatis)")]
    public Animator animator;                                  // Animator badan (punya layer Kaki dan TanganKanan)
    public Penggerak_Figur penggerak;                          // Untuk kecepatan dan status udara
    public Inventaris inventaris;                              // Untuk cek tangan kanan memegang

    [Header("Nama Parameter Animator (harus persis sama)")]
    public string parameterBerjalan = "berjalan";              // Bool
    public string parameterLaju = "laju";                      // Float
    public string parameterMemegang = "memegang";              // Bool

    [Header("Kapan Kaki Berayun")]
    [Min(0f)] public float ambangMulai = 0.3f;                 // Kecepatan mendatar (m/s) untuk mulai berayun
    [Min(0f)] public float ambangBerhenti = 0.15f;             // Di bawah ini kaki berhenti (lebih kecil = tidak berkedip)
    [Min(1f)] public float batasLajuWajar = 1.5f;              // Lebih cepat dari ini x kecepatan normal (mis. teleport) = bukan jalan
    [Min(0f)] public float redamanLaju = 0.1f;                 // Kehalusan perubahan laju (detik)

    [Header("Debug")]
    public bool periksaParameter = true;                       // Peringatan merah kalau nama parameter salah

    private CharacterController controller;                    // CharacterController pemain
    private bool berjalan;                                     // Status berayun sekarang
    private int idBerjalan, idLaju, idMemegang;                // Hash parameter (lebih cepat dari teks)
    private bool siap;                                         // Semua referensi lengkap

    void Start()
    {
        if (penggerak == null) penggerak = FindObjectOfType<Penggerak_Figur>();
        if (inventaris == null) inventaris = FindObjectOfType<Inventaris>();

        if (animator == null || penggerak == null || penggerak.figure == null)
        {
            Debug.LogError("[AnimasiPemain] Animator / Penggerak_Figur belum terisi.", this);
            return;
        }
        controller = penggerak.figure.GetComponent<CharacterController>();
        if (controller == null) { Debug.LogError("[AnimasiPemain] Figure tidak punya CharacterController.", this); return; }

        idBerjalan = Animator.StringToHash(parameterBerjalan);
        idLaju = Animator.StringToHash(parameterLaju);
        idMemegang = Animator.StringToHash(parameterMemegang);

        if (periksaParameter) PeriksaNama();
        animator.SetFloat(idLaju, 1f); // Awal: kecepatan normal
        siap = true;
    }

    // Pastikan nama + tipe parameter ada di controller (SetBool nama salah tidak memunculkan error)
    void PeriksaNama()
    {
        CekParameter(parameterBerjalan, AnimatorControllerParameterType.Bool);
        CekParameter(parameterLaju, AnimatorControllerParameterType.Float);
        CekParameter(parameterMemegang, AnimatorControllerParameterType.Bool);
    }

    void CekParameter(string nama, AnimatorControllerParameterType tipe)
    {
        foreach (var p in animator.parameters)
            if (p.name == nama && p.type == tipe) return;
        Debug.LogWarning("[AnimasiPemain] Parameter '" + nama + "' (" + tipe + ") tidak ada di Animator Controller. Cek ejaan (huruf kecil semua).", this);
    }

    void Update()
    {
        if (!siap) return;

        // ===== KAKI =====
        Vector3 v = controller.velocity;
        float datar = new Vector3(v.x, 0f, v.z).magnitude;            // Kecepatan mendatar (m/s)
        float normal = Mathf.Max(0.01f, penggerak.kecepatanGerak);    // Kecepatan jalan normal

        bool diTanah = !penggerak.DiUdaraSekarang;                    // Melayang / jatuh / menggantung = kaki diam
        bool wajar = datar <= normal * batasLajuWajar;                // Teleport / terlempar bukan berjalan

        // Histeresis: mulai di ambangMulai, berhenti di ambangBerhenti
        float ambang = berjalan ? ambangBerhenti : ambangMulai;
        berjalan = diTanah && wajar && datar > ambang;

        animator.SetBool(idBerjalan, berjalan);
        // Q ditahan -> kecepatan lebih kecil -> laju kecil -> clip Jalan ikut melambat (lewat Multiplier di Animator)
        float laju = berjalan ? Mathf.Clamp01(datar / normal) : 1f;
        animator.SetFloat(idLaju, laju, redamanLaju, Time.deltaTime);

        // ===== TANGAN KANAN =====
        bool memegang = inventaris != null && inventaris.peganganTanganKanan != null;
        animator.SetBool(idMemegang, memegang);
    }
}
