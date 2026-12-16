# Komponen Kecerdasan & Pelacakan Suara (Kelompok 2 - ARVR)

**Penanggung Jawab:** Bayu Aji Prakoso (`2510511140`)  
**Peran:** Kecerdasan dan Pelacakan (Bagian 4.2, 4.3, dan Bagian 5)  
**Target:** Python 3.12 + Unity 2022.3 LTS (Jalur VR — Pelatihan Keselamatan Konstruksi Bangunan Tinggi)

---

## 1. Struktur Berkas

```text
arvr-kelompok2-kecerdasan/
├── python_ai/                         # Lapis Penghasil Data (terpisah dari dunia Unity)
│   ├── requirements.txt               # Daftar paket Python 3.12 & versinya
│   ├── vocab_config.json              # Pemetaan 5 kelas perintah suara -> token netral
│   ├── audio_features.py              # RMS, noise floor adaptif, SNR (dB), & VAD energi
│   ├── recognizers.py                 # Mesin Vosk, faster-whisper lokal, & Mock tester
│   ├── udp_emitter.py                 # Pengirim paket JSON + heartbeat via UDP (port 5055)
│   ├── vocab_sync.py                  # Penerima kosakata dari Inspector Unity via UDP (port 5056)
│   ├── main.py                        # Program utama CLI
│   └── tests/
│       └── test_ai_layer.py           # Unit test & audit pemisahan dua lapis (Bagian 4.6)
└── unity_scripts/
    └── Assets/Scripts/
        ├── ManajemenSuaraCrane.cs     # Penangkap teks crane (default Inggris untuk Vosk)
        ├── ManajemenSuaraPeriksa.cs   # Penangkap teks pemeriksaan (default Inggris untuk Vosk)
        └── Intelligence/              # Lapis Pemakai di Unity 2022.3 LTS
            ├── SignalContract.cs          # Kontrak data JSON, enum ConstructionIntent & DecisionState
            ├── SignalReceiver.cs          # Thread penerima UDP + watchdog heartbeat
            ├── VoiceDecisionEngine.cs     # Evaluasi kelayakan, batas bertindak, histeresis, fail-safe & fallback
            ├── VoiceCommandVocabulary.cs  # Atur kata suara per perintah dari Inspector (dikirim ke Python)
            ├── PenyambungSuaraGame.cs     # Jembatan keputusan ke ManajemenSuaraCrane & ManajemenSuaraPeriksa
            └── IntelligenceHudView.cs     # Helper tampilan Confidence Bar & status (#E08A16)
```

---

## 2. Daftar 5 Kelas Perintah (Memenuhi Syarat Kelompok 2: Kelas Minimum = 4)

| Token Netral | Kata Suara Utama | Sinonim yang Dikenali | Target & Aksi di Unity | Tombol Jalan Lain (Keyboard) |
|---|---|---|---|---|
| `CMD_C1` | `start` | `begin`, `run` | `ManajemenSuaraCrane` → `SistemCrane.Mulai()` | `Enter` |
| `CMD_C2` | `left` | `go left`, `previous` | `ManajemenSuaraCrane` → `SistemCrane.KolomSebelumnya()` | `[` |
| `CMD_C3` | `right` | `go right`, `next` | `ManajemenSuaraCrane` → `SistemCrane.KolomSelanjutnya()` | `]` |
| `CMD_C4` | `reset` | `repeat`, `retry` | `ManajemenSuaraCrane` → `SistemCrane.Ulang()` *(saat `Status.Selesai`)* | `Backspace` |
| `CMD_P1` | `check` | `inspect`, `check gear`, `check harness` | `ManajemenSuaraPeriksa` → `PemeriksaKerapatan.Mulai()` | `P` |

*(Catatan: Untuk demo kubus terpisah menggunakan `VoiceDecisionEngine` + `DummyCubeTester` tanpa script game tim, nilai awal `vocab_config.json` masih memakai 5 kelas `CMD_1..CMD_5`: `up`, `down`, `stop`, `cancel`, `confirm` dengan tombol cadangan `1–5`.)*

---

## 3. Cara Menjalankan Lapis Python 3.12

### Langkah 1: Buat Virtual Environment & Instal Dependensi
Di Linux (pastikan `portaudio19-dev` terpasang untuk `sounddevice`):
```bash
sudo apt install portaudio19-dev ffmpeg
```

Lalu masuk ke folder `python_ai`:
```bash
cd python_ai
python3.12 -m venv .venv
source .venv/bin/activate        # Di Windows: .venv\Scripts\activate
pip install -r requirements.txt
```

### Langkah 2: Pilih Mode yang Dijalankan

1. **Mode `mock` (untuk langsung tes sambungan ke Unity tanpa mikrofon/model):**
   ```bash
   python main.py --engine mock
   ```
   Ketik `1` atau `1 0.90` atau `2 0.58` (untuk menguji zona ragu-ragu / konfirmasi) atau `2 0.35` (untuk menguji sistem menahan diri).

2. **Mode `vosk` (direkomendasikan: ringan di CPU, latensi cepat, grammar terbatas):**
   Unduh model Vosk lokal `vosk-model-small-en-us-0.15` dari `alphacephei.com/vosk/models`, ekstrak ke `python_ai/models/vosk-model-small-en-us-0.15`, lalu jalankan:
   ```bash
   python main.py --engine vosk
   ```

3. **Mode `whisper` (`faster-whisper` lokal, tahan variasi pelafalan Indonesia):**
   Model akan otomatis diunduh ke cache lokal saat pertama kali dijalankan:
   ```bash
   python main.py --engine whisper --whisper-size tiny
   ```

### Menjalankan Unit Test & Audit Bagian 4.6
```bash
python3 -m unittest discover -s python_ai/tests -v
```

---

## 4. Cara Pasang di Unity 2022.3 LTS (Untuk Integrator & Tim)

1. Salin seluruh isi folder `unity_scripts/Assets/Scripts/Intelligence/` ke dalam proyek Unity di `Assets/Scripts/Intelligence/`.
2. Buat satu GameObject kosong bernama `IntelligenceManager` di Scene.
3. Pasang komponen:
   - `SignalReceiver` (Port default: `5055`, Heartbeat Timeout: `2.5` detik)
   - `VoiceDecisionEngine` (drag `SignalReceiver` ke field `Signal Receiver`)
   - `VoiceCommandVocabulary` (opsional) untuk mengatur kata suara tiap perintah dari Inspector (lihat bagian 4.1)
4. **Untuk tim lain (Ketua / Objek & Animasi / Antarmuka):**
   - **Objek/Crane & Supervisor:** Hubungkan method `Supervisor/Crane` ke event `VoiceDecisionEngine.onIntentExecuted`, `onIntentNeedsConfirmation`, `onSafetyGateBlocked`, dan `onFailSafeHoldTriggered`.
   - **Fisika/Harness Collider:** Panggil `voiceDecisionEngine.SetHarnessAttached(true/false)` dan `voiceDecisionEngine.SetDropZoneClear(true/false)` saat pemain mengaitkan *harness* atau ada objek masuk zona jatuh.
   - **Antarmuka (Tombol Jalan Lain & Bar Kelayakan):**
     - Pasang `IntelligenceHudView` pada Canvas untuk menampilkan `confidenceFillBar` (warna utama `#E08A16`), persentase kelayakan, dan status koneksi.
     - Pada 5 tombol UI *world-space* (minimal sudut pandang `>= 2°`), hubungkan `OnClick` ke `VoiceDecisionEngine.TriggerFallbackByIndex(1..5)`.

---

## 4.1 Mengatur Kata Perintah dari Inspector

Alur data: suara → teks (`"left"`) oleh Vosk/Whisper → token netral (`CMD_2`) oleh `CommandVocabMatcher` → JSON UDP `5055` → `VoiceDecisionEngine` memetakan `CMD_2` → `LowerMaterial` → event `onIntentExecuted` → objek bergerak.

Komponen `VoiceCommandVocabulary` berisi 5 daftar kata (`Raise Words`, `Lower Words`, `Hold Words`, `Cancel Words`, `Confirm Words`). Isinya dikirim tiap 2 detik (dan langsung saat diubah ketika Play) ke Python di UDP `5056`, lalu Python menyusun ulang grammar pengenalnya. Jadi `vocab_config.json` hanya dipakai sebagai nilai awal sebelum Unity tersambung.

- Contoh: isi `Lower Words` = `left` → mengucapkan **"left"** membuat objek turun, dan "down" tidak dikenali lagi.
- Pakai kata bahasa Inggris umum (huruf a-z, boleh frasa seperti `go up`). Kata yang tidak ada di kamus model ditolak dan ditampilkan di field `Rejected Words`.
- `Is Synced` = centang berarti Python sudah memakai revisi kosakata terbaru dari Inspector.
- Matikan sinkronisasi di Python dengan `python main.py --no-vocab-sync`.

---

## 4.2 Integrasi ke Script Tim (`ManajemenSuaraCrane` & `ManajemenSuaraPeriksa`)

Gunakan [PenyambungSuaraGame.cs](unity_scripts/Assets/Scripts/Intelligence/PenyambungSuaraGame.cs) agar `ManajemenSuaraCrane.cs` dan `ManajemenSuaraPeriksa.cs` **tetap murni penangkap teks** tanpa perlu diubah:

1. Di proyek Unity game tim (branch `proyek-asli` yang sudah memiliki `SistemCrane.cs` dan `PemeriksaKerapatan.cs`), salin:
   - `unity_scripts/Assets/Scripts/ManajemenSuaraCrane.cs` & `ManajemenSuaraPeriksa.cs` ke `Assets/Script/`
   - `SignalContract.cs`, `SignalReceiver.cs`, dan `PenyambungSuaraGame.cs` ke `Assets/Script/Intelligence/`.
   *(Jangan salin `PenyambungSuaraGame.cs` ke proyek demo terpisah yang tidak punya kedua script tim tersebut.)*
2. Buat GameObject kosong (mis. `PengendaliSuaraAI`), pasang **`ManajemenSuaraCrane`**, **`ManajemenSuaraPeriksa`**, **`SignalReceiver`**, dan **`PenyambungSuaraGame`**.
   - `PenyambungSuaraGame` otomatis mencari `SignalReceiver`, `ManajemenSuaraCrane`, dan `ManajemenSuaraPeriksa` di Scene (bisa juga di-drag manual di Inspector).
   - Jangan pasang `VoiceCommandVocabulary` bersamaan di Scene yang sama supaya pengiriman kosakata ke port `5056` tidak saling menimpa.
3. `PenyambungSuaraGame` otomatis membaca daftar kata dari Inspector `ManajemenSuaraCrane` (`kataMulai`, `kataKiri`, `kataKanan`, `kataUlang`) dan `ManajemenSuaraPeriksa` (`kataPeriksa`), mengirimnya ke Python (UDP `5056`), mengevaluasi kelayakan (`batasLangsung`, `batasRagu`, `minMargin`, `minSnrDb`, zona ragu ulang dalam 4 detik, dan status terputus), lalu memanggil `TerimaTeks(...)` serta `AturStatusKoneksi(...)`.
4. **Daftar kata default (bahasa Inggris, 100% cocok dengan model lokal Vosk `vosk-model-small-en-us-0.15`):**
   - **Mulai (`kataMulai`):** `start`, `begin`, `run`
   - **Kiri (`kataKiri`):** `left`, `go left`, `previous`
   - **Kanan (`kataKanan`):** `right`, `go right`, `next`
   - **Ulang (`kataUlang`):** `reset`, `repeat`, `retry`
   - **Periksa (`kataPeriksa`):** `check`, `inspect`, `check gear`, `check harness`
   - Langsung jalankan Python dengan:
     ```bash
     python main.py --engine vosk
     ```
   - *(Jika suatu saat daftar kata diubah ke bahasa Indonesia di Inspector, gunakan `python main.py --engine whisper --whisper-size tiny --whisper-language id`.)*

---

## 5. Panduan Jawaban Presentasi untuk Bayu (Pedoman Bagian 7 & 5.2)

Penguji akan bertanya: *"Tunjukkan bagaimana sistem Anda memutuskan kapan bertindak dan kapan menahan diri, lalu jelaskan apa yang terjadi saat salah menduga."*

1. **Ukuran Kelayakan (Asli dari Data):**
   - Di **Vosk**, nilai dihitung dari rata-rata probabilitas kata (`conf` per kata non-`[unk]`) dikombinasikan dengan kecocokan kosakata dan kualitas `SNR` (`signal_to_noise_db`) terhadap *noise floor* adaptif.
   - Di **Whisper**, nilai dihitung dari $\exp(\text{avg\_logprob}) \times (1 - \text{no\_speech\_prob})$ dikombinasikan dengan skor kemiripan teks dan `SNR`.
   - Nilai ini dikirim ke Unity dan **ditampilkan langsung** pada HUD kelayakan.
2. **Kapan Bertindak vs Kapan Menahan Diri (Batas Bertindak):**
   - **Bertindak langsung:** `confidence >= 0.75`, `margin >= 0.15`, `SNR >= 6 dB`, dan tidak dalam masa `cooldown` (`1.5s`).
   - **Menahan diri (minta konfirmasi):** Jika `confidence` berada di zona abu-abu (`0.55–0.75`), atau perintah berisiko tinggi (`TURUN`), atau sedang melepaskan status `TAHAN` dengan keyakinan `< 0.82` (histeresis dua ambang). Sistem masuk ke `NeedsConfirmation` menunggu kata `KONFIRMASI` atau `BATAL`.
   - **Menahan diri (tolak):** Jika `confidence < 0.55`, `SNR < 6 dB` (terlalu bising), `margin < 0.15` (ambigu), atau token `UNKNOWN`.
3. **Kestabilan Keputusan:**
   - Satu paket buruk tidak pernah membatalkan status `TAHAN` yang aktif (butuh ambang lepas lebih tinggi `0.82` atau konfirmasi eksplisit).
   - Ada `cooldownSeconds = 1.5s` agar gema suara tidak memicu dua kali.
   - Jika koneksi Python terputus (`> 2.5s` tanpa *heartbeat*), sistem masuk ke mode **fail-safe (`EmergencyHold`)** sehingga crane berhenti otomatis.
4. **Apa yang Terjadi Saat Salah Menduga:**
   - Di konstruksi gedung tinggi, salah menafsirkan `"TAHAN"` menjadi `"TURUN"` sangat mahal karena berisiko menjatuhkan material ke pekerja/perancah. Karena itu perintah `TURUN` dilindungi gerbang konfirmasi dan gerbang K3 (*harness* & zona bawah). Jika terlanjur keliru, pekerja bisa langsung mengucapkan **`BATAL`** atau **`TAHAN`**, atau menekan tombol fisik **Jalan Lain** pada panel radio / keyboard `1–5`.
