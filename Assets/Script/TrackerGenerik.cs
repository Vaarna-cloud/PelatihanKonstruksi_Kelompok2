using UnityEngine;
using System.Collections.Generic;

// Tracker generik: objek "terlacak" mengikuti objek "asli" dengan galat buatan
// (noise, latensi, drift, penghalusan, laju update). Satu pasangan per komponen.
// Tidak tahu apa yang diikuti: pemakai cukup memanggil Ikuti(asli, terlacak) dan Berhenti().
// Contoh pakai: steel (terlacak) mengikuti acuan di hook (asli).
[DefaultExecutionOrder(50)] // Setelah crane bergerak di Update
public class TrackerGenerik : MonoBehaviour
{
    [Header("Offset (0 = persis di objek asli)")]
    public Vector3 offsetPosisi = Vector3.zero;      // Meter, relatif rotasi objek asli
    public Vector3 offsetRotasi = Vector3.zero;      // Derajat
    public Vector3 offsetKalibrasiMm = Vector3.zero; // Milimeter, ditambah ke sampel mentah

    [Header("Galat")]
    [Min(0f)] public float noisePosisiMm = 0f;       // Galat acak posisi (mm)
    [Min(0f)] public float noiseRotasiDerajat = 0f;  // Galat acak rotasi (derajat)
    [Min(0f)] public float latensiMs = 0f;           // Keterlambatan (ms)
    [Min(0f)] public float driftMmPerDetik = 0f;     // Drift (mm/detik)
    [Range(0f, 1f)] public float penghalusan = 0f;   // 0 = responsif, mendekati 1 = halus/lambat

    [Header("Update")]
    [Min(1f)] public float lajuUpdateHz = 90f;       // Laju update tracker (Hz)

    [Header("Info (baca-saja)")]
    public float galatPosisiMm;                      // Galat posisi sesaat (mm)
    public float galatRotasiDerajat;                 // Galat rotasi sesaat (derajat)

    public bool Aktif { get { return aktif; } }      // Sedang mengikuti?

    private struct Sampel { public float t; public Vector3 p; public Quaternion r; } // Sampel antrean latensi

    private Transform asli;                          // Ground truth
    private Transform terlacak;                      // Objek yang digerakkan
    private bool aktif = false;                      // Status ikuti
    private readonly Queue<Sampel> antrean = new Queue<Sampel>(); // Antrean latensi
    private Vector3 posMentah, posFilter, drift;     // State posisi
    private Quaternion rotMentah = Quaternion.identity, rotFilter = Quaternion.identity; // State rotasi
    private bool sudahInisialisasi = false;          // Sudah ada sampel pertama?
    private float timerUpdate = 0f;                  // Akumulator Hz

    // Mulai mengikuti: state lama dibuang
    public void Ikuti(Transform objekAsli, Transform objekTerlacak)
    {
        if (objekAsli == null || objekTerlacak == null) return;
        asli = objekAsli;
        terlacak = objekTerlacak;
        antrean.Clear();
        drift = Vector3.zero;
        sudahInisialisasi = false;
        timerUpdate = 0f;
        aktif = true;
        Proses(Time.time); // Langsung dapat satu sampel (tidak tertinggal di tempat lama)
    }

    // Berhenti mengikuti: objek terlacak dibiarkan di posisi terakhirnya
    public void Berhenti()
    {
        aktif = false;
        antrean.Clear();
    }

    void LateUpdate()
    {
        if (!aktif || asli == null || terlacak == null) return;

        float interval = 1f / Mathf.Max(lajuUpdateHz, 1f); // Interval dari Hz
        timerUpdate += Time.deltaTime;
        if (timerUpdate < interval) return; // Belum waktunya tick
        timerUpdate = Mathf.Min(timerUpdate - interval, interval); // Kurangi, jangan menumpuk
        Proses(Time.time);
    }

    // Satu tick: sampling -> latensi -> filter -> terapkan
    void Proses(float now)
    {
        float interval = 1f / Mathf.Max(lajuUpdateHz, 1f);

        // 1. Sampling + noise + drift + kalibrasi
        Vector3 noise = Random.insideUnitSphere * (noisePosisiMm / 1000f);
        Vector3 pos = asli.position + noise + drift + (offsetKalibrasiMm / 1000f);
        Quaternion rot = asli.rotation * Quaternion.Euler(
            Random.Range(-noiseRotasiDerajat, noiseRotasiDerajat),
            Random.Range(-noiseRotasiDerajat, noiseRotasiDerajat),
            Random.Range(-noiseRotasiDerajat, noiseRotasiDerajat));

        // 2. Antrean latensi
        antrean.Enqueue(new Sampel { t = now, p = pos, r = rot });
        float batas = now - (latensiMs / 1000f);
        while (antrean.Count > 0 && antrean.Peek().t <= batas)
        {
            Sampel s = antrean.Dequeue();
            posMentah = s.p;
            rotMentah = s.r;
            if (!sudahInisialisasi) { posFilter = posMentah; rotFilter = rotMentah; sudahInisialisasi = true; } // Sampel pertama
        }
        if (!sudahInisialisasi) return; // Masih menunggu latensi: belum ada data

        // 3. Filter (penghalusan)
        float alpha = 1f - Mathf.Pow(Mathf.Clamp01(penghalusan), interval * 60f);
        posFilter = Vector3.Lerp(posFilter, posMentah, alpha);
        rotFilter = Quaternion.Slerp(rotFilter, rotMentah, alpha);

        // 4. Galat sesaat
        galatPosisiMm = Vector3.Distance(asli.position, posFilter) * 1000f;
        galatRotasiDerajat = Quaternion.Angle(asli.rotation, rotFilter);

        // 5. Terapkan (offset relatif rotasi objek asli)
        terlacak.position = posFilter + asli.rotation * offsetPosisi;
        terlacak.rotation = rotFilter * Quaternion.Euler(offsetRotasi);

        // 6. Drift per tick
        if (driftMmPerDetik > 0f)
            drift += Random.insideUnitSphere.normalized * (driftMmPerDetik / 1000f) * interval;
    }
}
