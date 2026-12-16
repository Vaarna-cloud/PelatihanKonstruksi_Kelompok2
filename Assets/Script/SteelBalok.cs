using UnityEngine;
using System.Collections;

// Satu balok steel. Rigidbody tetap ada; hanya isKinematic/gravity yang diganti:
//  - Gudang    : fisika nyala (jatuh/menumpuk di storage)
//  - Dibawa    : kinematik (digerakkan tracker)
//  - Terpasang : kinematik, collider TIDAK trigger (diam, tapi padat)
[RequireComponent(typeof(Rigidbody))]
public class SteelBalok : MonoBehaviour
{
    public enum Kondisi { Gudang, Dibawa, Terpasang }

    [Header("Identitas")]
    [Tooltip("ID tetap steel ini (unik, mis. 1-4). Dicocokkan dengan ID detektor tempat pasang.")]
    public int id = 1;

    public Kondisi KondisiSekarang { get { return kondisi; } }

    private Rigidbody rb;                     // Rigidbody steel
    private Vector3 posisiAwal;               // Posisi di storage
    private Quaternion rotasiAwal;            // Rotasi di storage
    private RigidbodyInterpolation interpolasiAwal; // Interpolasi asli
    private Kondisi kondisi = Kondisi.Gudang; // Kondisi sekarang
    private Transform targetSnap;             // Dudukan tujuan (kalau sedang snap)

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        posisiAwal = transform.position;
        rotasiAwal = transform.rotation;
        interpolasiAwal = rb.interpolation;
    }

    // Fisika nyala (di storage)
    public void Gudang()
    {
        kondisi = Kondisi.Gudang;
        rb.interpolation = interpolasiAwal;
        rb.isKinematic = false;
        rb.useGravity = true;
    }

    // Kinematik, diikuti tracker
    public void Dibawa()
    {
        kondisi = Kondisi.Dibawa;
        BuangKecepatan();
        rb.interpolation = RigidbodyInterpolation.None; // Digerakkan lewat transform, matikan interpolasi
        rb.useGravity = false;
        rb.isKinematic = true;
    }

    // Diam & padat di dudukan
    public void Terpasang()
    {
        StopAllCoroutines();
        if (targetSnap != null) transform.SetPositionAndRotation(targetSnap.position, targetSnap.rotation); // Pas di dudukan
        targetSnap = null;
        kondisi = Kondisi.Terpasang;
        rb.interpolation = RigidbodyInterpolation.None;
        rb.useGravity = false;
        rb.isKinematic = true;
    }

    // Kembalikan ke storage & fisika nyala
    public void KembalikanAwal()
    {
        StopAllCoroutines();
        targetSnap = null;
        BuangKecepatan();
        transform.SetPositionAndRotation(posisiAwal, rotasiAwal);
        Gudang();
    }

    // Geser halus ke dudukan (dipakai saat pemasangan dimulai)
    public void PindahHalus(Transform tujuan, float durasi)
    {
        if (tujuan == null) return;
        StopAllCoroutines();
        targetSnap = tujuan;
        StartCoroutine(Halus(tujuan, Mathf.Max(0.01f, durasi)));
    }

    IEnumerator Halus(Transform tujuan, float durasi)
    {
        Vector3 p0 = transform.position;
        Quaternion r0 = transform.rotation;
        float t = 0f;
        while (t < durasi)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / durasi); // Halus di awal & akhir
            transform.SetPositionAndRotation(Vector3.Lerp(p0, tujuan.position, k), Quaternion.Slerp(r0, tujuan.rotation, k));
            yield return null;
        }
        transform.SetPositionAndRotation(tujuan.position, tujuan.rotation); // Pas
    }

    // Nol-kan kecepatan (hanya boleh saat tidak kinematik)
    void BuangKecepatan()
    {
        if (rb.isKinematic) return;
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }
}