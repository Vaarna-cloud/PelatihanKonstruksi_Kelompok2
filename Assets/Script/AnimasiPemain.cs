using UnityEngine;

// Penghubung script -> Animator untuk lengan kanan pemain.
// Script ini TIDAK berisi gerakan apa pun: hanya mengisi parameter Animator. Clip, state, dan panah
// dibuat di jendela Animation / Animator (di luar script). Hanya MEMBACA Inventaris.
//
// Parameter yang harus ada di Animator Controller (nama bisa diubah di field, tapi harus persis sama):
//   memegang (Bool) : true saat tangan kanan memegang barang -> lengan naik dan menahan, false -> turun
public class AnimasiPemain : MonoBehaviour
{
    [Header("Referensi (kosong = dicari otomatis)")]
    public Animator animator;                                  // Animator badan (yang menggerakkan Pivot Lengan Kanan)
    public Inventaris inventaris;                              // Untuk cek tangan kanan memegang

    [Header("Nama Parameter Animator (harus persis sama)")]
    public string parameterMemegang = "memegang";              // Bool

    [Header("Debug")]
    public bool periksaParameter = true;                       // Peringatan merah kalau nama parameter salah

    private int idMemegang;                                    // Hash parameter (lebih cepat dari teks)
    private bool siap;                                         // Semua referensi lengkap

    void Start()
    {
        if (inventaris == null) inventaris = FindObjectOfType<Inventaris>();

        if (animator == null || inventaris == null)
        {
            Debug.LogError("[AnimasiPemain] Animator / Inventaris belum terisi.", this);
            return;
        }

        idMemegang = Animator.StringToHash(parameterMemegang);
        if (periksaParameter) CekParameter(parameterMemegang, AnimatorControllerParameterType.Bool);
        siap = true;
    }

    // Pastikan nama + tipe parameter ada di controller (SetBool nama salah tidak memunculkan error)
    void CekParameter(string nama, AnimatorControllerParameterType tipe)
    {
        foreach (var p in animator.parameters)
            if (p.name == nama && p.type == tipe) return;
        Debug.LogWarning("[AnimasiPemain] Parameter '" + nama + "' (" + tipe + ") tidak ada di Animator Controller. Cek ejaan (huruf kecil semua).", this);
    }

    void Update()
    {
        if (!siap) return;

        // Tangan kanan memegang barang -> lengan naik; kosong -> lengan turun (awalnya kosong = pose awal)
        bool memegang = inventaris.peganganTanganKanan != null;
        animator.SetBool(idMemegang, memegang);
    }
}
