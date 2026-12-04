using UnityEngine;

public class KunciRotasiTranslasiGlobal : MonoBehaviour
{
    [Header("Kunci Rotasi Global (Centang = Terkunci)")]
    public bool kunciRotX = false; // Centang agar tidak memiringkan badan (Pitch)
    public bool kunciRotY = false; // Centang agar tidak memutar hadap (Yaw)
    public bool kunciRotZ = false; // Centang agar tidak oleng (Roll)

    [Header("Kunci Translasi Global (Centang = Terkunci)")]
    public bool kunciPosX = false; // Centang agar posisi X tidak berubah (terkunci di tempat)
    public bool kunciPosY = false; // Centang agar posisi Y tidak berubah (tidak bisa naik/turun)
    public bool kunciPosZ = false; // Centang agar posisi Z tidak berubah

    // Simpan nilai awal saat game dimulai
    private Vector3 _rotasiAwalGlobal;
    private Vector3 _posisiAwalGlobal;

    void Start()
    {
        // Ambil rotasi & posisi global saat pertama kali script berjalan
        _rotasiAwalGlobal = transform.eulerAngles;
        _posisiAwalGlobal = transform.position;
    }

    // Pakai LateUpdate agar dieksekusi SETELAH parent selesai memutar/menggeser anaknya
    void LateUpdate()
    {
        // ==========================================
        // 1. PROSES KUNCI ROTASI GLOBAL
        // ==========================================
        Vector3 rotasiSekarang = transform.eulerAngles;

        // Jika tidak dikunci, dia boleh ikut berputar mengikuti parent.
        // Jika dikunci, paksa balik ke rotasi awal.
        float finalRotX = kunciRotX ? _rotasiAwalGlobal.x : rotasiSekarang.x;
        float finalRotY = kunciRotY ? _rotasiAwalGlobal.y : rotasiSekarang.y;
        float finalRotZ = kunciRotZ ? _rotasiAwalGlobal.z : rotasiSekarang.z;

        // Terapkan rotasi global yang sudah dikunci
        transform.eulerAngles = new Vector3(finalRotX, finalRotY, finalRotZ);

        // ==========================================
        // 2. PROSES KUNCI TRANSLASI (POSISI) GLOBAL
        // ==========================================
        Vector3 posisiSekarang = transform.position;

        // Jika tidak dikunci, posisi boleh berubah mengikuti parent.
        // Jika dikunci, posisi dikembalikan ke posisi awal (statis).
        float finalPosX = kunciPosX ? _posisiAwalGlobal.x : posisiSekarang.x;
        float finalPosY = kunciPosY ? _posisiAwalGlobal.y : posisiSekarang.y;
        float finalPosZ = kunciPosZ ? _posisiAwalGlobal.z : posisiSekarang.z;

        // Terapkan posisi global yang sudah dikunci
        transform.position = new Vector3(finalPosX, finalPosY, finalPosZ);
    }
}