using UnityEngine;
using TMPro;

// Pasang di objek Impact Wrench (objek yang sama dengan ItemEquip).
// Tahan klik kanan (saat wrench ada di tangan kanan) = "bor" jalan: suara bermain & objek getar bergetar.
// Lepas klik kanan = suara berhenti & getaran berhenti. Mekanik ini TERPISAH dari ItemEquip/Inventaris.
// PSEUDO-HAPTIC (komponen pilihan B, Pertemuan 4): tidak ada aktuator/motor getar sama sekali.
// Sensasi getaran alat digantikan umpan balik visual (objek/tangan bergetar di layar) + audio (suara bor).
// Besar getaran diatur lewat amplitudoPosisi, amplitudoRotasi, dan frekuensi (bisa dibandingkan saat uji).
// DUA LAPIS (Pertemuan 4): LAPIS SIMULASI (input, damage, raycast zona, poin) hanya mengisi 3 nilai JEMBATAN:
// jembatanIntensitas (0..1), jembatanTahanPandang, jembatanTeks. LAPIS UMPAN (getar, suara, Animator,
// tahan pandangan, teks) hanya MEMBACA ketiganya dan tidak tahu dari mana nilainya berasal.
// Dijalankan setelah Inventaris (urutan 100) supaya getaran ditambahkan SETELAH posisi item ditempel.
[DefaultExecutionOrder(100)]
public class ImpactWrench : MonoBehaviour
{
    [Header("Referensi")]
    [Tooltip("Kosong = dicari otomatis di scene.")]
    public Inventaris inventaris; // Untuk cek wrench sedang di tangan kanan
    [Tooltip("Kosong = ambil ItemEquip di objek ini.")]
    public ItemEquip item; // ItemEquip milik wrench ini

    [Header("Kontrol")]
    public KeyCode tombolBor = KeyCode.Mouse1; // Tahan klik kanan untuk mengebor
    [Tooltip("Centang = hanya bisa mengebor saat wrench dipegang di tangan kanan.")]
    public bool wajibDipegang = true;

    [System.Serializable]
    public class AturanSlot
    {
        public ItemEquip.JenisSlot slot; // Slot wajib (kalau kosong saat mengebor = kena damage)
        [Min(0f)] public float damagePerInterval = 5f; // Damage tiap interval jika slot ini kosong
        [Tooltip("Centang = damage slot ini hanya kena saat sedang memasang (membaut zona yang cocok). Kosong = kena tiap wrench menyala.")]
        public bool hanyaSaatMemasang = false; // Hanya saat memasang?
    }

    [Header("Bahaya (Damage Saat Mengebor)")]
    [Tooltip("Satu slot = satu aturan. Slot yang KOSONG saat mengebor memberi damage. Slot terisi = aman.")]
    public AturanSlot[] aturanSlot; // Daftar slot wajib + damage-nya
    [Tooltip("Centang = damage langsung kena sekali saat mulai mengebor.")]
    public bool damageOnContact = true; // Berlaku untuk semua slot
    [Min(0.01f)] public float intervalDamage = 1f; // Tiap berapa detik damage diberikan (sama untuk semua slot)
    [Tooltip("Kosong = dicari otomatis di scene.")]
    public Nyawa_Figur nyawa; // Penerima damage

    [Header("Pemasangan Steel (Zona Baut)")]
    [Tooltip("Kosong = dicari otomatis di scene.")]
    public ManajerPemasangan manajer; // Pengatur alur pemasangan
    [Tooltip("Kosong = dicari otomatis di scene.")]
    public Penggerak_Figur penggerak; // Untuk menahan pandangan saat membaut
    [Tooltip("Kosong = Camera.main.")]
    public Camera kamera; // Asal raycast zona
    [Tooltip("Layer tempat collider ujung steel (kotak hijau) berada.")]
    public LayerMask layerZona = 0; // Layer zona
    [Min(0.1f)] public float jarakZona = 3f; // Jarak raycast zona
    [Min(0.001f)] public float intervalPoin = 0.01f; // Tiap berapa detik poin bertambah
    [Min(0f)] public float poinPerInterval = 1f; // Poin tiap interval (target ada di TempatPasang)
    public TMP_Text textProgres; // Teks progres / pesan (kosong = tidak tampil)
    public string pesanTidakCocok = "tidak cocok, pindah ke posisi lain"; // Pesan saat steel tidak cocok

    [Header("Kekuatan Umpan (jembatan simulasi -> umpan)")]
    [Tooltip("Intensitas umpan (0..1) saat bor menyala tapi belum memasang. Saat memasang zona cocok = 1. Isi 1 = sama seperti sebelumnya (getar & suara penuh). Turunkan untuk membandingkan sensasi saat uji.")]
    [Range(0f, 1f)] public float intensitasBorKosong = 1f;

    [Header("Getaran (PSEUDO-HAPTIC visual)")]
    [Tooltip("Objek yang bergetar saat mengebor (misal tangan kanan). Boleh lebih dari satu.")]
    public Transform[] objekGetar; // Objek yang digetarkan
    [Tooltip("Besar getar posisi (meter, tiap sumbu lokal). 0 = tidak bergetar posisi.")]
    public Vector3 amplitudePosisi = new Vector3(0.005f, 0.005f, 0.005f);
    [Tooltip("Besar getar rotasi (derajat, tiap sumbu lokal). 0 = tidak bergetar rotasi.")]
    public Vector3 amplitudeRotasi = new Vector3(1f, 1f, 1f);
    [Min(0f)] public float frekuensi = 40f; // Kecepatan getar (makin besar makin cepat)

    [Header("Suara (PSEUDO-HAPTIC audio)")]
    public AudioSource audioSource; // Kosong = ambil/buat otomatis di objek ini
    public AudioClip suaraBor; // Suara selama klik kanan ditahan (boleh kosong)
    [Range(0f, 1f)] public float volumeSuaraBor = 1f; // Volume suara bor
    [Tooltip("Centang = suara diulang terus selama ditahan (disarankan).")]
    public bool loopSuara = true;

    [Header("Animasi (Animator, opsional)")]
    [Tooltip("Animator ujung wrench yang berputar. Kosong = tanpa animasi. Pasang Animator di pivot ujung, BUKAN di objek utama wrench.")]
    public Animator animator;
    [Tooltip("Parameter Bool di Animator: true saat bor menyala, false saat berhenti.")]
    public string parameterMenyala = "menyala";

    // BARU: objek yang hanya terlihat saat impact wrench menyala
    [Header("Objek Saat Menyala (opsional)")]
    [Tooltip("Objek yang HANYA terlihat saat impact wrench menyala (bor ditahan). Otomatis mati saat bor berhenti. Boleh lebih dari satu. Jangan isi objek wrench ini sendiri atau induknya.")]
    public GameObject[] objekSaatMenyala;

    private bool sedangBor = false; // Status bor sekarang
    private int idMenyala; // Hash parameter animator
    private Vector3[] offsetPosisiTerakhir; // Getar posisi yang sedang menempel (untuk dikembalikan)
    private Quaternion[] offsetRotasiTerakhir; // Getar rotasi yang sedang menempel (untuk dikembalikan)
    private float acak; // Biji acak supaya getarnya tidak selalu sama
    private float timerDamage = 0f; // Akumulator interval damage
    private float timerPoin = 0f; // Akumulator interval poin
    private bool sedangMemasang = false; // Sedang membaut zona yang cocok? (diisi ProsesZona)

    // ===== JEMBATAN: satu-satunya nilai yang menyeberang dari lapis simulasi ke lapis umpan =====
    private float jembatanIntensitas = 0f; // 0..1: kekuatan umpan (0 = semua umpan mati)
    private bool jembatanTahanPandang = false; // Pandangan pemain ditahan?
    private string jembatanTeks = null; // Teks progres / pesan (null = sembunyi)
    private bool umpanAktif = false; // Status lapis umpan (untuk mendeteksi baru nyala / baru mati)

    void Awake()
    {
        if (item == null) item = GetComponent<ItemEquip>(); // Cari ItemEquip otomatis
        if (inventaris == null) inventaris = FindObjectOfType<Inventaris>(); // Cari Inventaris otomatis
        if (nyawa == null) nyawa = FindObjectOfType<Nyawa_Figur>(); // Cari Nyawa otomatis
        if (manajer == null) manajer = FindObjectOfType<ManajerPemasangan>(); // Cari manajer otomatis
        if (penggerak == null) penggerak = FindObjectOfType<Penggerak_Figur>(); // Cari penggerak otomatis
        if (kamera == null) kamera = Camera.main; // Kamera utama
        if (audioSource == null) audioSource = GetComponent<AudioSource>(); // Cari AudioSource otomatis
        if (audioSource == null && suaraBor != null) audioSource = gameObject.AddComponent<AudioSource>(); // Buat jika perlu
        if (audioSource != null) audioSource.playOnAwake = false; // Jangan bunyi sendiri
        idMenyala = Animator.StringToHash(parameterMenyala); // Hash parameter animator
        PeriksaParameterAnimator(); // Peringatan kalau nama parameter salah

        int n = objekGetar != null ? objekGetar.Length : 0;
        offsetPosisiTerakhir = new Vector3[n];
        offsetRotasiTerakhir = new Quaternion[n];
        for (int i = 0; i < n; i++) offsetRotasiTerakhir[i] = Quaternion.identity;
        acak = Random.value * 100f; // Biji acak

        AturObjekMenyala(false); // BARU: awalnya semua objek "saat menyala" disembunyikan
    }

    void Update()
    {
        KembalikanGetar(); // Buang getar frame lalu (sebelum frame ini dihitung)

        bool bolehBor = !wajibDipegang || (inventaris != null && item != null && inventaris.peganganTanganKanan == item);
        bool mau = bolehBor && Input.GetKey(tombolBor); // Tombol ditahan & syarat terpenuhi

        if (mau && !sedangBor) MulaiBor(); // Baru mulai
        else if (!mau && sedangBor) HentikanBor(); // Baru berhenti

        if (sedangBor) ProsesDamage(); // Damage selama mengebor
        ProsesZona(bolehBor); // Baut zona yang ditatap (lapis simulasi selesai di sini)

        // JEMBATAN: ubah keadaan simulasi jadi intensitas 0..1 (0 = diam, penuh saat memasang)
        jembatanIntensitas = !sedangBor ? 0f : (sedangMemasang ? 1f : intensitasBorKosong);

        TerapkanUmpan(); // LAPIS UMPAN: hanya membaca nilai jembatan
    }

    // Raycast ujung steel: kumpulkan poin kalau steel cocok, tahan pandangan saat membaut
    void ProsesZona(bool bolehBor)
    {
        TempatPasang tempat = null; // Tempat pasang yang ditatap
        int ujung = -1;             // Ujung yang ditatap (0 = A, 1 = B)
        if (bolehBor && manajer != null && kamera != null &&
            Physics.Raycast(kamera.transform.position, kamera.transform.forward, out RaycastHit hit,
                            jarakZona, layerZona, QueryTriggerInteraction.Collide))
        {
            tempat = hit.collider.GetComponentInParent<TempatPasang>();
            if (tempat != null) ujung = tempat.IndeksUjung(hit.collider);
            if (ujung < 0) tempat = null; // Bukan collider ujung
        }

        bool tahan = false; // Pandangan ditahan?
        string teks = null; // Teks yang ditampilkan

        if (tempat != null)
        {
            ManajerPemasangan.HasilCek hasil = manajer.Periksa(tempat, ujung);

            if (hasil == ManajerPemasangan.HasilCek.Cocok)
            {
                if (sedangBor) // Kumpulkan poin per interval
                {
                    tahan = true; // Pseudo-haptic: pandangan berat saat membaut
                    timerPoin += Time.deltaTime;
                    int jaga = 0; // Cegah loop panjang saat lag
                    while (timerPoin >= intervalPoin && !tempat.Penuh(ujung) && jaga++ < 200)
                    {
                        timerPoin -= intervalPoin;
                        manajer.MulaiPasang(tempat); // Poin pertama: hook terkunci, steel snap
                        tempat.TambahPoin(ujung, poinPerInterval);
                    }
                }
                teks = tempat.TeksProgres();
            }
            else if (hasil == ManajerPemasangan.HasilCek.Selesai) teks = tempat.TeksProgres(); // Sudah penuh
            else if (hasil == ManajerPemasangan.HasilCek.TidakCocok) teks = pesanTidakCocok; // ID beda
            // TidakDiSini: steel belum di tempat ini, tidak ada pesan

            if (hasil != ManajerPemasangan.HasilCek.Cocok) timerPoin = 0f;
        }
        else timerPoin = 0f;

        sedangMemasang = tahan; // Memasang = sedang membaut zona yang cocok
        jembatanTahanPandang = tahan; // Ke jembatan: umpan yang menahan pandangan
        jembatanTeks = teks; // Ke jembatan: umpan yang menampilkan teks
    }

    // Tampil/sembunyi teks progres
    void TampilTeks(string teks)
    {
        if (textProgres == null) return;
        if (string.IsNullOrEmpty(teks)) { if (textProgres.gameObject.activeSelf) textProgres.gameObject.SetActive(false); return; }
        if (!textProgres.gameObject.activeSelf) textProgres.gameObject.SetActive(true);
        textProgres.text = teks;
    }

    // PSEUDO-HAPTIC visual: getaran ditambahkan di LateUpdate (setelah Inventaris menempel item)
    // Ini pengganti getaran fisik: pemain "merasakan" lewat gerak tangan di layar, bukan lewat perangkat.
    void LateUpdate()
    {
        if (jembatanIntensitas <= 0f || objekGetar == null) return; // Lapis umpan: hanya baca jembatan

        float t = Time.time * frekuensi; // Waktu getar
        for (int i = 0; i < objekGetar.Length; i++)
        {
            Transform o = objekGetar[i];
            if (o == null) continue;

            // Getar acak halus (-1..1) per sumbu, beda tiap objek
            float s = acak + i * 17f;
            Vector3 pos = new Vector3(Acak(t, s), Acak(t, s + 5f), Acak(t, s + 10f));
            Vector3 rot = new Vector3(Acak(t, s + 15f), Acak(t, s + 20f), Acak(t, s + 25f));

            Vector3 offP = Vector3.Scale(pos, amplitudePosisi) * jembatanIntensitas; // Getar posisi (lokal), ikut intensitas
            Quaternion offR = Quaternion.Euler(Vector3.Scale(rot, amplitudeRotasi) * jembatanIntensitas); // Getar rotasi (lokal), ikut intensitas

            o.localPosition += offP; // Terapkan posisi
            o.localRotation = o.localRotation * offR; // Terapkan rotasi

            offsetPosisiTerakhir[i] = offP; // Simpan untuk dikembalikan
            offsetRotasiTerakhir[i] = offR;
        }
    }

    // Mulai bor (LAPIS SIMULASI): hanya mengubah status & damage. Umpan menyala sendiri lewat jembatan.
    void MulaiBor()
    {
        sedangBor = true;
        timerDamage = 0f; // Interval mulai dari awal
        if (damageOnContact) Terapkan(HitungDamage()); // Damage instan saat mulai
    }

    // Berhenti bor (LAPIS SIMULASI): umpan mati sendiri karena intensitas jembatan jadi 0
    void HentikanBor()
    {
        sedangBor = false;
        sedangMemasang = false; // Berhenti bor = tidak memasang
        timerPoin = 0f; // Poin tersimpan di zona, hanya akumulator yang di-nol-kan
    }

    // ===== LAPIS UMPAN (PSEUDO-HAPTIC) =====
    // Hanya membaca nilai jembatan. Tidak tahu soal damage, zona, poin, atau Inventaris.
    // Getaran visual ada di LateUpdate (juga membaca jembatanIntensitas).
    void TerapkanUmpan()
    {
        bool aktif = jembatanIntensitas > 0f; // Ada umpan?

        if (aktif && !umpanAktif) MulaiUmpan(); // Baru menyala
        else if (!aktif && umpanAktif) HentikanUmpan(); // Baru mati
        umpanAktif = aktif;

        // Volume suara bor ikut intensitas (intensitas 1 = volume penuh sesuai field)
        if (aktif && audioSource != null && suaraBor != null && audioSource.clip == suaraBor)
            audioSource.volume = volumeSuaraBor * jembatanIntensitas;

        if (penggerak != null) penggerak.TahanPandang(jembatanTahanPandang); // Kunci/lepas pandangan
        TampilTeks(jembatanTeks); // Teks progres / pesan
    }

    // Umpan baru menyala: ujung wrench berputar + suara bor mulai
    void MulaiUmpan()
    {
        AturAnimator(true); // Ujung wrench mulai berputar
        AturObjekMenyala(true); // BARU: tampilkan objek yang hanya terlihat saat menyala
        if (audioSource != null && suaraBor != null)
        {
            audioSource.clip = suaraBor; // Set suara
            audioSource.loop = loopSuara; // Loop sesuai pilihan
            audioSource.volume = volumeSuaraBor * jembatanIntensitas; // Atur volume
            audioSource.Play(); // Mulai bunyi
        }
    }

    // Umpan baru mati: ujung wrench berhenti + suara bor berhenti (getaran dikembalikan di Update)
    void HentikanUmpan()
    {
        AturAnimator(false); // Ujung wrench berhenti berputar
        AturObjekMenyala(false); // BARU: sembunyikan objek yang hanya terlihat saat menyala
        if (audioSource != null && audioSource.clip == suaraBor) audioSource.Stop(); // Matikan suara
    }

    //Tampil/sembunyikan semua objek di array objekSaatMenyala
    void AturObjekMenyala(bool tampil)
    {
        if (objekSaatMenyala == null) return;
        foreach (GameObject o in objekSaatMenyala)
            if (o != null && o.activeSelf != tampil) o.SetActive(tampil);
    }

    // Nyalakan/matikan animasi putar ujung wrench lewat parameter Bool
    void AturAnimator(bool menyala)
    {
        if (animator == null || !animator.isActiveAndEnabled) return; // Tanpa animator / objek mati: abaikan
        animator.SetBool(idMenyala, menyala);
    }

    // Pastikan parameter ada di controller (SetBool nama salah tidak memunculkan error)
    void PeriksaParameterAnimator()
    {
        if (animator == null) return;
        foreach (var p in animator.parameters)
            if (p.name == parameterMenyala && p.type == AnimatorControllerParameterType.Bool) return;
        Debug.LogWarning("[ImpactWrench] Parameter '" + parameterMenyala + "' (Bool) tidak ada di Animator Controller. Cek ejaan.", this);
    }

    // Tambah timer, beri damage tiap interval
    void ProsesDamage()
    {
        timerDamage += Time.deltaTime;
        if (timerDamage < intervalDamage) return;
        timerDamage -= intervalDamage;
        Terapkan(HitungDamage());
    }

    // Jumlah damage dari semua slot wajib yang KOSONG
    float HitungDamage()
    {
        if (aturanSlot == null || inventaris == null) return 0f;
        float total = 0f;
        foreach (AturanSlot a in aturanSlot)
        {
            if (a == null || inventaris.SlotTerisi(a.slot)) continue; // Slot terisi = aman
            if (a.hanyaSaatMemasang && !sedangMemasang) continue; // Aturan khusus memasang: lewati kalau tidak sedang memasang
            total += a.damagePerInterval; // Slot kosong = kena
        }
        return total;
    }

    // Kirim damage ke Nyawa_Figur (sekali panggil, jadi efek layar muncul sekali)
    void Terapkan(float damage)
    {
        if (damage > 0f && nyawa != null) nyawa.KurangiHealth(damage);
    }

    // Buang getar yang masih menempel supaya objek tidak melenceng/menumpuk
    void KembalikanGetar()
    {
        if (objekGetar == null) return;
        for (int i = 0; i < objekGetar.Length; i++)
        {
            Transform o = objekGetar[i];
            if (o == null) continue;
            if (offsetPosisiTerakhir[i] == Vector3.zero && offsetRotasiTerakhir[i] == Quaternion.identity) continue;

            o.localPosition -= offsetPosisiTerakhir[i]; // Kembalikan posisi
            o.localRotation = o.localRotation * Quaternion.Inverse(offsetRotasiTerakhir[i]); // Kembalikan rotasi
            offsetPosisiTerakhir[i] = Vector3.zero;
            offsetRotasiTerakhir[i] = Quaternion.identity;
        }
    }

    // Nilai acak halus -1..1 dari Perlin noise
    float Acak(float t, float seed)
    {
        return Mathf.PerlinNoise(t, seed) * 2f - 1f;
    }

    // Jaga-jaga: objek dimatikan saat mengebor -> bersihkan getar & suara
    void OnDisable()
    {
        if (sedangBor) HentikanBor(); // Simulasi berhenti
        jembatanIntensitas = 0f; // Jembatan dinolkan
        jembatanTahanPandang = false;
        jembatanTeks = null;
        TerapkanUmpan(); // Umpan ikut mati: suara, Animator, tahan pandangan, teks
        KembalikanGetar();
    }
}