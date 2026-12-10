using UnityEngine;

public class SistemCheckpoint : MonoBehaviour
{
    [System.Serializable]
    public class CheckpointData
    {
        public Collider areaCheckpoint; // Collider (Box/Sphere) yang jadi area
        public Renderer visualCheckpoint; // Mesh bendera/lampu yang diubah warnanya
        public Transform titikTeleport; // Transform titik kemunculan player
    }

    [Header("Referensi")]
    public Penggerak_Figur penggerak;
    public KeyCode tombolTeleport = KeyCode.C; // Tombol untuk teleport
    public float cooldownTeleport = 5f; // Jeda waktu sebelum bisa teleport lagi
    [Tooltip("Centang = teleport hanya bisa saat pemain menggantung di lanyard (semua rapat, tertahan tali).")]
    public bool wajibMenggantung = true; // Syarat menggantung dari SistemLanyard
    [Tooltip("Centang = teleport hanya bisa kalau pemain sudah di udara terus-menerus selama Durasi Minimal Di Udara (kaki tidak menyentuh tanah).")]
    public bool wajibDiUdara = true; // Syarat di udara
    [Min(0f)] public float durasiMinimalDiUdara = 1f; // Berapa detik harus di udara dulu (menahan kedipan isGrounded)

    [Header("Teleport Offset (Berlaku ke semua)")]
    public Vector3 offsetTeleportPosisi = Vector3.zero; // Geser posisi dari titik teleport
    public Vector3 offsetTeleportRotasi = Vector3.zero; // Rotasi tambahan dari titik teleport

    [Header("Daftar Checkpoint")]
    public CheckpointData[] daftarCheckpoint;

    [Header("Pengaturan Visual")]
    public bool aktifkanVisual = true; // Jika dimatikan, warna tidak akan berubah
    public Color warnaBelumAktif = Color.green; // Warna untuk yang belum disentuh
    [Range(0f, 1f)] public float alphaBelumAktif = 0.5f; // Opasitas belum disentuh

    public Color warnaAktif = Color.green; // Warna untuk yang terakhir disentuh
    [Range(0f, 1f)] public float alphaAktif = 1f; // Opasitas terakhir disentuh

    public string namaPropertyWarna = "_Color"; // Standar = _Color, URP = _BaseColor

    [Header("Debugging")]
    public bool tampilkanDebugLog = true; // Centang untuk lihat log di Console

    // ===== State internal =====
    private int indeksCheckpointAktif = -1; // Menyimpan urutan checkpoint (0, 1, 2, dst)
    private float timerCooldown = 0f; // Timer cooldown
    private float waktuDiUdara = 0f; // Lama pemain terus-menerus di udara
    private MaterialPropertyBlock mpb; // Untuk mengubah warna tanpa instansiasi

    void Start()
    {
        mpb = new MaterialPropertyBlock();

        indeksCheckpointAktif = -1; // Pastikan di awal tidak ada yang aktif
        UpdateSemuaWarnaVisual();
    }

    void Update()
    {
        if (penggerak == null || penggerak.figure == null) return; // Guard jika referensi kosong

        // 1. Kurangi cooldown
        if (timerCooldown > 0f) timerCooldown -= Time.deltaTime;

        // 1b. Hitung lama di udara (reset begitu kaki menyentuh tanah)
        if (penggerak.DiUdaraSekarang) waktuDiUdara += Time.deltaTime; // Pakai status terkini (setelah tarikan tali), bukan DiTanah
        else waktuDiUdara = 0f;

        // 2. Cek posisi pemain
        CekPosisiPemain();

        // 3. Logika Teleport
        if (Input.GetKeyDown(tombolTeleport))
        {
            if (indeksCheckpointAktif >= 0 && timerCooldown <= 0f)
            {
                if (wajibMenggantung && !SistemLanyard.SedangMenggantungSemua()) // Belum menggantung = ditolak
                {
                    if (tampilkanDebugLog) Debug.Log("[Checkpoint] Teleport ditolak: pemain tidak sedang menggantung.");
                }
                else if (wajibDiUdara && waktuDiUdara < durasiMinimalDiUdara) // Belum cukup lama di udara = ditolak
                {
                    if (tampilkanDebugLog) Debug.Log("[Checkpoint] Teleport ditolak: pemain belum cukup lama di udara.");
                }
                else TeleportKeCheckpoint();
            }
        }
    }

    void CekPosisiPemain()
    {
        Vector3 posisiPemain = penggerak.figure.position; // Ambil posisi asli (tanpa offset)
        int checkpointBaru = -1;

        for (int i = 0; i < daftarCheckpoint.Length; i++)
        {
            Collider col = daftarCheckpoint[i].areaCheckpoint;
            if (col == null) continue;

            // Cek apakah posisi pemain ada di dalam kotak Collider
            if (col.bounds.Contains(posisiPemain))
            {
                checkpointBaru = i;
            }
        }

        // Jika masuk ke area checkpoint baru
        if (checkpointBaru != -1 && indeksCheckpointAktif != checkpointBaru)
        {
            indeksCheckpointAktif = checkpointBaru;
            if (aktifkanVisual) UpdateSemuaWarnaVisual();

            if (tampilkanDebugLog)
                Debug.Log($"[Checkpoint] Player menyentuh Checkpoint indeks ke-{indeksCheckpointAktif}");
        }
    }

    void TeleportKeCheckpoint()
    {
        CheckpointData cp = daftarCheckpoint[indeksCheckpointAktif];
        if (cp.titikTeleport == null)
        {
            if (tampilkanDebugLog) Debug.LogWarning("[Checkpoint] Titik Teleport belum diisi!");
            return;
        }

        // Hitung posisi & rotasi target
        Vector3 targetPosisi = cp.titikTeleport.position + offsetTeleportPosisi;
        Quaternion targetRotasi = cp.titikTeleport.rotation * Quaternion.Euler(offsetTeleportRotasi);

        CharacterController cc = penggerak.figure.GetComponent<CharacterController>();

        // Matikan CC sementara agar perpindahan posisi tidak ditolak fisika
        if (cc != null) cc.enabled = false;

        penggerak.figure.position = targetPosisi;
        penggerak.figure.rotation = targetRotasi;

        // Paksa Unity update fisika saat ini juga
        Physics.SyncTransforms();

        // Nyalakan CC lagi
        if (cc != null) cc.enabled = true;

        timerCooldown = cooldownTeleport;

        if (tampilkanDebugLog)
            Debug.Log($"[Checkpoint] Berhasil Teleport ke indeks ke-{indeksCheckpointAktif}");
    }

    void UpdateSemuaWarnaVisual()
    {
        if (!aktifkanVisual) return;

        for (int i = 0; i < daftarCheckpoint.Length; i++)
        {
            CheckpointData cp = daftarCheckpoint[i];
            if (cp.visualCheckpoint == null) continue;

            bool isAktif = (i == indeksCheckpointAktif);
            Color targetColor = isAktif ? warnaAktif : warnaBelumAktif;
            float targetAlpha = isAktif ? alphaAktif : alphaBelumAktif;

            Renderer r = cp.visualCheckpoint;

            // Pengecekan nama property shader
            string prop = namaPropertyWarna;
            if (r.sharedMaterial != null && !r.sharedMaterial.HasProperty(prop))
            {
                if (r.sharedMaterial.HasProperty("_BaseColor")) prop = "_BaseColor";
            }

            Color finalColor = targetColor;
            finalColor.a = targetAlpha;

            r.GetPropertyBlock(mpb); // Ambil property block
            mpb.SetColor(prop, finalColor); // Set warna
            r.SetPropertyBlock(mpb); // Terapkan ke renderer
        }
    }
}