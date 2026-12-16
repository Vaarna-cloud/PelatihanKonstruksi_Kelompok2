using UnityEngine;
using System.Collections.Generic;

public class TrackerSim : MonoBehaviour
{
    // ===== Satu entri = satu pasangan tracking lengkap =====
    [System.Serializable]
    public class EntriPasangan
    {
        [Header("Objek")]
        public Transform objekAsli;                  // ground truth (yang sebenarnya)
        public Transform tracker;                    // objek virtual yang digerakkan

        [Header("Offset (0 = persis di objek asli)")]
        public Vector3 offsetPosisi = Vector3.zero;   // meter, relatif rotasi objek asli
        public Vector3 offsetRotasi = Vector3.zero;   // derajat
        public Vector3 offsetKalibrasi = Vector3.zero;// mm, ditambahkan ke sampel mentah

        [Header("Galat")]
        public float noisePosisiMm = 0f;              // galat acak posisi (mm)
        public float noiseRotasiDerajat = 0f;         // galat acak rotasi (derajat)
        public float latensiMs = 0f;                  // keterlambatan (ms)
        public float driftMmPerDetik = 0f;            // drift (mm/detik)
        [Range(0f, 1f)]
        public float penghalusan = 0f;                // 0 = responsif, mendekati 1 = halus/beku

        [Header("Status")]
        public bool selaluAktif = false;              // tetap ditracking walau global OFF
    }

    // ===== Daftar pasangan =====
    [Header("Pasangan Tracking")]
    public EntriPasangan[] pasangan;                  // tambah elemen = tambah tracking

    // ===== Global =====
    [Header("Global")]
    public float lajuUpdateHz = 90f;                  // laju update seluruh tracker (Hz)
    public bool trackerAktif = false;                 // toggle B
    public bool tetapIkutiSaatNonaktif = false;       // ikuti persis saat OFF

    [Header("UI")]
    public TMPro.TMP_Text textInfo;                   // panel info
    public string labelPanel = "Tracker";             // label panel

    // ===== State internal per pasangan =====
    private class StatePasangan
    {
        public Vector3 posMentah;                     // sampel setelah latensi
        public Vector3 posFilter;                     // hasil filter
        public Quaternion rotMentah;                  // rotasi setelah latensi
        public Quaternion rotFilter;                  // rotasi setelah filter
        public Vector3 drift;                         // akumulasi drift
        public bool sudahInisialisasi;                // sudah pernah diisi?
        public Queue<Sampel> antrian;                 // antrean latensi
        public float galatPosisi;                     // galat posisi sesaat (mm)
        public float galatRotasi;                     // galat rotasi sesaat (derajat)
    }

    private struct Sampel
    {
        public float t;                               // waktu sampel
        public Vector3 p;                             // posisi
        public Quaternion r;                          // rotasi
    }

    private StatePasangan[] _states;                  // state per pasangan
    private bool[] _diproses;                         // pasangan diproses tick ini?
    private int _jumlahPasangan;                      // jumlah pasangan valid
    private int _jumlahValid;                         // pasangan yang diproses tick ini
    private float _timerUpdate;                       // akumulator Hz
    private float _intervalUpdate;                    // 1/Hz
    private float _galatPosisiRata;                   // rata-rata galat posisi (mm)
    private float _galatRotasiRata;                   // rata-rata galat rotasi (derajat)

    // ===== START =====
    void Start()
    {
        _intervalUpdate = 1f / Mathf.Max(lajuUpdateHz, 1f); // interval dari Hz global

        if (pasangan == null || pasangan.Length == 0)       // tidak ada pasangan?
        {
            Debug.LogError("[TrackerSim] Belum ada pasangan tracking.");
            enabled = false;                                // matikan script, hindari crash
            return;
        }

        _jumlahPasangan = pasangan.Length;                  // hitung pasangan
        _states = new StatePasangan[_jumlahPasangan];       // state sepanjang pasangan
        _diproses = new bool[_jumlahPasangan];              // flag per pasangan

        for (int i = 0; i < _jumlahPasangan; i++)
        {
            _states[i] = new StatePasangan();               // state baru
            _states[i].antrian = new Queue<Sampel>();       // antrean latensi
            if (pasangan[i] == null) pasangan[i] = new EntriPasangan(); // jaga null
        }
    }

    // ===== UPDATE =====
    void Update()
    {
        if (_states == null || _jumlahPasangan == 0) return; // belum siap

        _intervalUpdate = 1f / Mathf.Max(lajuUpdateHz, 1f);  // Hz bisa diubah saat Play

        if (Input.GetKeyDown(KeyCode.B))                    // toggle global
        {
            trackerAktif = !trackerAktif;
            if (!trackerAktif)                              // saat OFF, bersihkan drift & antrean
            {
                for (int i = 0; i < _jumlahPasangan; i++)
                {
                    _states[i].drift = Vector3.zero;
                    _states[i].antrian.Clear();
                }
            }
        }

        if (trackerAktif && Input.GetKeyDown(KeyCode.R))    // reset drift saat ON
        {
            for (int i = 0; i < _jumlahPasangan; i++)
                _states[i].drift = Vector3.zero;
        }

        _timerUpdate += Time.deltaTime;                     // akumulasi waktu
        if (_timerUpdate >= _intervalUpdate)                // sudah waktunya tick?
        {
            _timerUpdate -= _intervalUpdate;                // kurangi, bukan nol

            bool adaYangDiproses = false;                   // ada pasangan yang jalan?
            for (int i = 0; i < _jumlahPasangan; i++)
            {
                _diproses[i] = false;                       // reset flag
                EntriPasangan e = pasangan[i];
                if (e == null || e.objekAsli == null || e.tracker == null) continue; // lewati kosong

                if (trackerAktif || e.selaluAktif)          // global ON atau pasangan always-on
                {
                    ProsesPasangan(i, Time.time);           // jalankan penuh (dengan galat)
                    _diproses[i] = true;                    // tandai diproses
                    adaYangDiproses = true;
                }
                else if (tetapIkutiSaatNonaktif)            // OFF tapi tetap ikuti persis
                {
                    IkutiTanpaData(i);                      // tanpa galat
                }
                else                                        // OFF total
                {
                    if (!e.tracker.gameObject.activeSelf)   // pastikan tracker terlihat
                        e.tracker.gameObject.SetActive(true);
                }
            }

            if (adaYangDiproses)                            // hitung rata-rata hanya yang diproses
            {
                HitungGalatRata();
            }
            else                                            // tidak ada yang jalan
            {
                _galatPosisiRata = 0f;
                _galatRotasiRata = 0f;
                _jumlahValid = 0;
            }
        }

        UpdateUI();                                         // UI tiap frame
    }

    // ===== Proses satu pasangan (penuh dengan galat) =====
    void ProsesPasangan(int i, float now)
    {
        StatePasangan s = _states[i];                       // state pasangan
        EntriPasangan e = pasangan[i];                      // entri pasangan

        // 1. Sampling + noise + drift + kalibrasi
        Vector3 noise = Random.insideUnitSphere * (e.noisePosisiMm / 1000f);   // noise mm -> meter
        Vector3 posisiAsli = e.objekAsli.position + noise + s.drift + (e.offsetKalibrasi / 1000f);

        Quaternion rotasiAsli = e.objekAsli.rotation * Quaternion.Euler(       // rotasi + noise
            Random.Range(-e.noiseRotasiDerajat, e.noiseRotasiDerajat),
            Random.Range(-e.noiseRotasiDerajat, e.noiseRotasiDerajat),
            Random.Range(-e.noiseRotasiDerajat, e.noiseRotasiDerajat));

        // 2. Antrean latensi
        s.antrian.Enqueue(new Sampel { t = now, p = posisiAsli, r = rotasiAsli }); // simpan sampel
        float batas = now - (e.latensiMs / 1000f);          // ambang umur sampel
        while (s.antrian.Count > 0 && s.antrian.Peek().t <= batas) // ambil yang sudah cukup tua
        {
            Sampel sampel = s.antrian.Dequeue();            // keluarkan dari antrean
            s.posMentah = sampel.p;                         // update posisi mentah
            s.rotMentah = sampel.r;                         // update rotasi mentah
        }

        // 3. Inisialisasi / filter
        if (!s.sudahInisialisasi)                           // frame pertama
        {
            s.posFilter = s.posMentah;                      // langsung pakai mentah
            s.rotFilter = s.rotMentah;
            s.sudahInisialisasi = true;
        }
        else                                                // frame berikutnya
        {
            float alpha = 1f - Mathf.Pow(Mathf.Clamp01(e.penghalusan), _intervalUpdate * 60f); // faktor halus
            s.posFilter = Vector3.Lerp(s.posFilter, s.posMentah, alpha);   // lerp posisi
            s.rotFilter = Quaternion.Slerp(s.rotFilter, s.rotMentah, alpha); // slerp rotasi
        }

        // 4. Galat sesaat
        s.galatPosisi = Vector3.Distance(e.objekAsli.position, s.posFilter) * 1000f; // mm
        s.galatRotasi = Quaternion.Angle(e.objekAsli.rotation, s.rotFilter);         // derajat

        // 5. Terapkan ke tracker (offset relatif rotasi objek asli)
        Vector3 offsetPos = e.objekAsli.rotation * e.offsetPosisi;                     // offset lokal
        Quaternion offsetRot = Quaternion.Euler(e.offsetRotasi);                       // offset rotasi
        Vector3 posisiAkhir = s.posFilter + offsetPos;                                 // posisi final
        Quaternion rotasiAkhir = s.rotFilter * offsetRot;                              // rotasi final

        if (!e.tracker.gameObject.activeSelf) e.tracker.gameObject.SetActive(true);    // pastikan aktif
        e.tracker.position = posisiAkhir;                                              // terapkan
        e.tracker.rotation = rotasiAkhir;

        // 6. Akumulasi drift per tick (pakai interval, bukan deltaTime)
        if (e.driftMmPerDetik > 0f)                                                    // kalau ada drift
        {
            Vector3 arahAcak = Random.insideUnitSphere.normalized;                     // arah acak
            s.drift += arahAcak * (e.driftMmPerDetik / 1000f) * _intervalUpdate;       // tambah drift
        }
    }

    // ===== Ikuti persis (saat OFF + tetapIkutiSaatNonaktif ON) =====
    void IkutiTanpaData(int i)
    {
        EntriPasangan e = pasangan[i];
        if (!e.tracker.gameObject.activeSelf) e.tracker.gameObject.SetActive(true);    // pastikan terlihat
        e.tracker.position = e.objekAsli.position + e.objekAsli.rotation * e.offsetPosisi; // posisi persis
        e.tracker.rotation = e.objekAsli.rotation * Quaternion.Euler(e.offsetRotasi);      // rotasi persis
    }

    // ===== Rata-rata galat (hanya pasangan yang diproses tick ini) =====
    void HitungGalatRata()
    {
        float totalPosisi = 0f, totalRotasi = 0f;           // akumulator
        int jumlah = 0;                                     // hitungan valid

        for (int i = 0; i < _jumlahPasangan; i++)
        {
            if (!_diproses[i]) continue;                    // lewati yang tidak diproses
            totalPosisi += _states[i].galatPosisi;          // tambah galat posisi
            totalRotasi += _states[i].galatRotasi;          // tambah galat rotasi
            jumlah++;
        }

        _jumlahValid = jumlah;                              // simpan jumlah valid

        if (jumlah > 0)                                     // hindari bagi nol
        {
            _galatPosisiRata = totalPosisi / jumlah;
            _galatRotasiRata = totalRotasi / jumlah;
        }
        else
        {
            _galatPosisiRata = 0f;
            _galatRotasiRata = 0f;
        }
    }

    // ===== UI =====
    void UpdateUI()
    {
        if (textInfo == null) return;                       // tidak ada UI?

        string statusAktif;
        if (trackerAktif) statusAktif = "AKTIF";                                     // global ON
        else if (_jumlahValid > 0) statusAktif = $"NON-AKTIF ({_jumlahValid} tetap)"; // some always-on
        else statusAktif = "NON-AKTIF";                                              // OFF total

        if (_jumlahValid > 0)                               // ada yang diproses?
        {
            textInfo.text =
                $"=== {labelPanel} ===\n" +
                $"Tracker      : {statusAktif}\n" +
                $"Status       : TRACKING OK\n" +
                $"Galat Posisi : {_galatPosisiRata:F2} mm\n" +
                $"Galat Rotasi : {_galatRotasiRata:F2}°\n" +
                $"Pasangan     : {_jumlahValid}\n" +
                $"Laju Update  : {lajuUpdateHz:F0} Hz";
        }
        else                                                // tidak ada yang jalan
        {
            textInfo.text =
                $"=== {labelPanel} ===\n" +
                $"Tracker      : {statusAktif}\n" +
                $"Status       : -\n" +
                $"Galat Posisi : 0.00 mm\n" +
                $"Galat Rotasi : 0.00°\n" +
                $"Pasangan     : 0\n" +
                $"Laju Update  : 0 Hz";
        }
    }
}