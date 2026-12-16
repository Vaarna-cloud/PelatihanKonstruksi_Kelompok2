using UnityEngine;

// Tempel di Rigidbody yang BOLEH didorong CharacterController.
// Tanpa komponen ini = tidak bisa didorong (default).
// Pasang = pasti terdorong. Besar dorongan diatur oleh kekuatanDorong vs tahanan.
public class BisaDidorong : MonoBehaviour
{
    [Header("Kekuatan Dorong (seberapa 'mental' saat ditabrak)")]
    [Tooltip("Pengali kecepatan awal saat ditabrak. Besar = langsung meluncur kencang.")]
    [Min(0f)] public float kekuatanDorong = 1f;

    [Header("Tahanan (seberapa 'berat' / susah berhenti)")]
    [Tooltip("Pengali redaman setelah dilepas. Besar = cepat berhenti (berat). " +
             "Kecil = meluncur jauh (ringan). " +
             "Kalau tahanan >= kekuatan dorong efektif, benda TIDAK bergerak sama sekali.")]
    [Min(0f)] public float tahanan = 1f;

    [Header("Batas Kecepatan Horizontal")]
    [Tooltip("Kecepatan luncur maksimum. 0 = tanpa batas.")]
    [Min(0f)] public float batasKecepatanHorizontal = 6f;

    // Dipakai internal oleh Penggerak_Figur
    [HideInInspector] public Rigidbody rb;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (rb == null)
        {
            Debug.LogWarning($"[BisaDidorong] '{name}' tidak punya Rigidbody, tidak akan bisa didorong.");
            enabled = false;
        }
    }
}