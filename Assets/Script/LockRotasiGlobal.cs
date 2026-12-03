using UnityEngine;

public class KunciRotasiGlobal : MonoBehaviour
{
    [Header("Kunci Rotasi Global (Centang = Terkunci)")]
    public bool kunciX = false; // Centang agar tidak memiringkan badan (Pitch)
    public bool kunciY = false; // Centang agar tidak memutar hadap (Yaw)
    public bool kunciZ = false; // Centang agar tidak oleng (Roll)

    // Simpan rotasi global awal saat game dimulai
    private Vector3 _rotasiAwalGlobal;

    void Start()
    {
        // Ambil rotasi global saat pertama kali script berjalan
        _rotasiAwalGlobal = transform.eulerAngles;
    }

    // Pakai LateUpdate agar dieksekusi SETELAH parent selesai memutar/menggeser anaknya
    void LateUpdate()
    {
        // Ambil rotasi global saat ini
        Vector3 rotasiSekarang = transform.eulerAngles;

        // Jika tidak dikunci, dia boleh ikut berputar mengikuti parent
        // Jika dikunci, paksa balik ke rotasi awal
        float finalX = kunciX ? _rotasiAwalGlobal.x : rotasiSekarang.x;
        float finalY = kunciY ? _rotasiAwalGlobal.y : rotasiSekarang.y;
        float finalZ = kunciZ ? _rotasiAwalGlobal.z : rotasiSekarang.z;

        // Terapkan rotasi global yang sudah dikunci
        transform.eulerAngles = new Vector3(finalX, finalY, finalZ);
    }
}