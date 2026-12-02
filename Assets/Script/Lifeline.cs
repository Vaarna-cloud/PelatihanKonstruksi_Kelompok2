using UnityEngine;

// Lifeline: jalur tempat Sumber (anchor) terpasang dan bergeser 1 sumbu.
// Sumbu dan panjang gerak ditentukan oleh collider Lifeline.
// State Sumber (terpasang di mana, posisinya) disimpan di SistemLanyard, bukan di sini.
public class Lifeline : MonoBehaviour
{
    public enum SumbuGerak { Otomatis, X, Y, Z }

    [Header("Collider Lifeline (menentukan sumbu & panjang gerak Sumber)")]
    public Collider colliderLifeline; // Kosong = ambil collider di objek ini
    [Tooltip("Otomatis = sumbu terpanjang collider. X/Y/Z = sumbu lokal collider.")]
    public SumbuGerak sumbu = SumbuGerak.Otomatis;
    [Min(0f)] public float marginUjung = 0.1f; // Jarak aman dari kedua ujung collider

    [Header("Posisi Sumber Saat Terpasang")]
    public Vector3 offsetPosisiSumber = Vector3.zero; // Geser Sumber dari garis Lifeline (arah lokal Lifeline)
    public Vector3 offsetRotasiSumber = Vector3.zero; // Rotasi Sumber relatif Lifeline

    void Awake()
    {
        if (colliderLifeline == null) colliderLifeline = GetComponent<Collider>();
    }

    // Hitung garis gerak Sumber: titik awal, arah (dunia), dan panjang yang boleh dipakai
    public bool HitungSegmen(out Vector3 awal, out Vector3 arah, out float panjang)
    {
        awal = transform.position;
        arah = Vector3.right;
        panjang = 0f;
        if (colliderLifeline == null) return false;

        Transform tr = colliderLifeline.transform;
        Vector3 skala = new Vector3(Mathf.Abs(tr.lossyScale.x), Mathf.Abs(tr.lossyScale.y), Mathf.Abs(tr.lossyScale.z));

        Vector3 pusat;
        Vector3 arahDunia;
        float panjangPenuh;

        if (colliderLifeline is BoxCollider box)
        {
            Vector3 ukuran = Vector3.Scale(box.size, skala);
            int idx = PilihIndeks(ukuran);
            pusat = tr.TransformPoint(box.center);
            arahDunia = tr.TransformDirection(AxisLokal(idx)).normalized;
            panjangPenuh = ukuran[idx];
        }
        else if (colliderLifeline is CapsuleCollider kapsul)
        {
            int d = kapsul.direction; // Arah memanjang kapsul
            int idx = sumbu == SumbuGerak.Otomatis ? d : (int)sumbu - 1;
            float skalaRadius = Mathf.Max(skala[(d + 1) % 3], skala[(d + 2) % 3]);
            float diameter = 2f * kapsul.radius * skalaRadius;
            float tinggi = Mathf.Max(kapsul.height * skala[d], diameter);
            pusat = tr.TransformPoint(kapsul.center);
            arahDunia = tr.TransformDirection(AxisLokal(idx)).normalized;
            panjangPenuh = (idx == d) ? tinggi : diameter;
        }
        else
        {
            // Collider lain: pakai bounds dunia (sumbu dunia)
            Bounds b = colliderLifeline.bounds;
            Vector3 ukuran = b.size;
            int idx = PilihIndeks(ukuran);
            pusat = b.center;
            arahDunia = AxisLokal(idx);
            panjangPenuh = ukuran[idx];
        }

        float efektif = Mathf.Max(0f, panjangPenuh - 2f * marginUjung);
        arah = arahDunia;
        awal = pusat - arahDunia * (efektif * 0.5f);
        panjang = efektif;
        return true;
    }

    int PilihIndeks(Vector3 ukuran)
    {
        if (sumbu != SumbuGerak.Otomatis) return (int)sumbu - 1;
        if (ukuran.x >= ukuran.y && ukuran.x >= ukuran.z) return 0;
        if (ukuran.y >= ukuran.z) return 1;
        return 2;
    }

    Vector3 AxisLokal(int idx)
    {
        if (idx == 0) return Vector3.right;
        if (idx == 1) return Vector3.up;
        return Vector3.forward;
    }

    Quaternion RotasiSumber()
    {
        return transform.rotation * Quaternion.Euler(offsetRotasiSumber);
    }

    // Selisih (dunia) antara titik di garis Lifeline dan ujung tali Sumber
    Vector3 OffsetTaliDunia(Vector3 offsetTitikTali)
    {
        return transform.rotation * offsetPosisiSumber + RotasiSumber() * offsetTitikTali;
    }

    // Ubah sebuah titik dunia menjadi posisi (jarak dari ujung awal) di garis Lifeline
    public float Proyeksi(Vector3 titik)
    {
        if (!HitungSegmen(out Vector3 awal, out Vector3 arah, out float panjang)) return 0f;
        return Mathf.Clamp(Vector3.Dot(titik - awal, arah), 0f, panjang);
    }

    // Letakkan Sumber di posisi t pada garis Lifeline
    public void Tempatkan(Transform sumber, float t)
    {
        if (sumber == null) return;
        if (!HitungSegmen(out Vector3 awal, out Vector3 arah, out float panjang)) return;

        t = Mathf.Clamp(t, 0f, panjang);
        sumber.position = awal + arah * t + transform.rotation * offsetPosisiSumber;
        sumber.rotation = RotasiSumber();
    }

    // Hitung posisi baru Sumber supaya ujung tali-nya berjarak <= batas dari titikTarget.
    // Kalau tidak cukup (mentok di ujung Lifeline), Sumber berhenti di titik terjauh yang bisa dicapai.
    public float HitungTarik(float tSekarang, Vector3 titikTarget, Vector3 offsetTitikTali, float batas)
    {
        if (!HitungSegmen(out Vector3 awal, out Vector3 arah, out float panjang)) return tSekarang;

        Vector3 p = titikTarget - OffsetTaliDunia(offsetTitikTali); // Target relatif ke garis Lifeline
        float tq = Vector3.Dot(p - awal, arah); // Proyeksi target pada sumbu (belum di-clamp)
        Vector3 q = awal + arah * tq;
        float jarakTegakLurus = Vector3.Distance(p, q);

        float tBaru;
        if (jarakTegakLurus >= batas)
        {
            tBaru = tq; // Tidak ada titik yang cukup dekat, ambil yang terdekat
        }
        else
        {
            float setengah = Mathf.Sqrt(batas * batas - jarakTegakLurus * jarakTegakLurus);
            tBaru = Mathf.Clamp(tSekarang, tq - setengah, tq + setengah); // Geser seperlunya saja
        }

        return Mathf.Clamp(tBaru, 0f, panjang); // Mentok di ujung Lifeline
    }

    void OnDrawGizmosSelected()
    {
        if (!HitungSegmen(out Vector3 awal, out Vector3 arah, out float panjang)) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(awal, awal + arah * panjang);
        Gizmos.DrawSphere(awal, 0.05f);
        Gizmos.DrawSphere(awal + arah * panjang, 0.05f);
    }
}