"""Unit test untuk lapis penghasil data dan audit pemisahan dua lapis (Bagian 4.6)."""

from __future__ import annotations

from array import array
import json
import math
from pathlib import Path
import socket
import sys
import time
import unittest

PYTHON_AI_DIR = Path(__file__).resolve().parents[1]
PROJECT_ROOT = PYTHON_AI_DIR.parent
_CANDIDATE_UNITY_DIRS = [
    PROJECT_ROOT / "unity_scripts" / "Assets" / "Scripts" / "Intelligence",
    PROJECT_ROOT / "Assets" / "Script" / "Intelligence",
]
UNITY_SCRIPTS_DIR = next(
    (d for d in _CANDIDATE_UNITY_DIRS if d.exists()),
    _CANDIDATE_UNITY_DIRS[0],
)

sys.path.insert(0, str(PYTHON_AI_DIR))

from audio_features import AdaptiveSignalMeter, EnergyUtteranceSegmenter  # noqa: E402
from recognizers import CommandVocabMatcher, MockRecognizerEngine  # noqa: E402
from udp_emitter import UdpSignalEmitter  # noqa: E402
from vocab_sync import (  # noqa: E402
    VocabSyncCoordinator,
    VocabSyncListener,
    parse_vocab_message,
)


def _make_tone_pcm(amplitude: int, samples_count: int = 1600) -> bytes:
    buf = array("h")
    for i in range(samples_count):
        val = int(amplitude * math.sin(2.0 * math.pi * 440.0 * i / 16000.0))
        buf.append(val)
    return buf.tobytes()


class TestAudioAndVocabLayer(unittest.TestCase):
    def setUp(self) -> None:
        self.matcher = CommandVocabMatcher(PYTHON_AI_DIR / "vocab_config.json")

    def test_minimum_classes_for_kelompok_2(self) -> None:
        # Kelompok 2 wajib minimal 4 kelas
        self.assertGreaterEqual(len(self.matcher.tokens), 4)

    def test_vocab_matcher_all_tokens_and_unknown(self) -> None:
        expected = {
            "up": "CMD_1",
            "down": "CMD_2",
            "stop": "CMD_3",
            "cancel": "CMD_4",
            "confirm": "CMD_5",
        }
        for word, expected_token in expected.items():
            token, sim, margin = self.matcher.match(word)
            self.assertEqual(token, expected_token)
            self.assertEqual(sim, 1.0)
            self.assertGreater(margin, 0.2)

        unk_token, _, _ = self.matcher.match("xyzabc")
        self.assertEqual(unk_token, "UNKNOWN")

    def test_adaptive_signal_meter_and_vad(self) -> None:
        meter = AdaptiveSignalMeter(initial_noise_floor=0.005)
        quiet_pcm = _make_tone_pcm(amplitude=100, samples_count=1600)
        loud_pcm = _make_tone_pcm(amplitude=12000, samples_count=1600)

        quiet_metrics = meter.update(quiet_pcm)
        self.assertFalse(quiet_metrics.is_speech)

        loud_metrics = meter.update(loud_pcm)
        self.assertTrue(loud_metrics.is_speech)
        self.assertGreater(loud_metrics.snr_db, 10.0)

        segmenter = EnergyUtteranceSegmenter(
            sample_rate=16000,
            min_speech_seconds=0.2,
            hangover_seconds=0.2,
        )
        # 3 frame bicara (300 ms) lalu 3 frame diam (300 ms)
        for _ in range(3):
            self.assertIsNone(segmenter.push(loud_pcm, loud_metrics))
        completed = None
        for _ in range(3):
            res = segmenter.push(quiet_pcm, quiet_metrics)
            if res is not None:
                completed = res
                break
        self.assertIsNotNone(completed)
        audio_bytes, peak_rms, peak_snr = completed
        self.assertGreater(len(audio_bytes), 0)
        self.assertGreater(peak_rms, 0.1)
        self.assertGreater(peak_snr, 10.0)

    def test_mock_recognizer_and_udp_loopback(self) -> None:
        mock = MockRecognizerEngine(self.matcher)
        res = mock.evaluate_manual_input("up 0.91 18.5")
        self.assertIsNotNone(res)
        self.assertEqual(res.token, "CMD_1")
        self.assertAlmostEqual(res.confidence, 0.91, places=3)

        sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        sock.bind(("127.0.0.1", 0))
        sock.settimeout(1.0)
        port = sock.getsockname()[1]

        emitter = UdpSignalEmitter(host="127.0.0.1", port=port)
        try:
            emitter.emit_packet(
                token=res.token,
                utterance=res.utterance,
                confidence=res.confidence,
                margin=res.margin,
                signal_level=res.signal_level,
                signal_to_noise_db=res.signal_to_noise_db,
                is_active=True,
                heartbeat=False,
            )
            data, _ = sock.recvfrom(4096)
            decoded = json.loads(data.decode("utf-8"))
            self.assertEqual(decoded["token"], "CMD_1")
            self.assertEqual(decoded["seq"], 1)
            self.assertFalse(decoded["heartbeat"])
        finally:
            emitter.close()
            sock.close()

    def test_vocab_replace_tokens_remaps_words(self) -> None:
        # Tukar: 'left' sekarang memicu CMD_2, 'down' tidak dikenal lagi
        self.matcher.replace_tokens({
            "CMD_1": ["up"],
            "CMD_2": ["Left "],
            "CMD_3": ["stop"],
            "CMD_4": ["cancel"],
            "CMD_5": ["confirm", "go ahead"],
        })
        token, sim, margin = self.matcher.match("left")
        self.assertEqual(token, "CMD_2")
        self.assertEqual(sim, 1.0)
        self.assertGreater(margin, 0.2)
        self.assertEqual(self.matcher.match("go ahead")[0], "CMD_5")
        self.assertNotEqual(self.matcher.match("down")[0], "CMD_2")
        self.assertIn("left", self.matcher.grammar_words())

        res = MockRecognizerEngine(self.matcher).evaluate_manual_input("2")
        self.assertEqual(res.utterance, "left")

    def test_indonesian_phrases_and_punctuation(self) -> None:
        # Kosakata seperti yang dikirim penyambung game dari Inspector tim
        self.matcher.replace_tokens({
            "CMD_C1": ["mulai", "start", "jalan"],
            "CMD_C2": ["kiri", "ke kiri", "sebelumnya"],
            "CMD_C3": ["kanan", "ke kanan", "selanjutnya"],
            "CMD_C4": ["ulang", "reset", "dari awal"],
            "CMD_P1": ["periksa", "cek", "tolong periksa", "cek perlengkapan"],
        })
        cases = {
            "Kiri.": "CMD_C2",
            "ke kanan!": "CMD_C3",
            "Tolong periksa.": "CMD_P1",
            "tolong mulai sekarang": "CMD_C1",
            "coba dari awal dong": "CMD_C4",
            "[unk] dari awal": "CMD_C4",
        }
        for text, expected in cases.items():
            token, sim, margin = self.matcher.match(text)
            self.assertEqual(token, expected, msg=text)
            self.assertEqual(sim, 1.0, msg=text)
            self.assertGreater(margin, 0.15, msg=text)

        # Dua perintah sekaligus -> margin 0 (ambigu, ditahan di Unity)
        _, _, ambig_margin = self.matcher.match("kiri atau kanan")
        self.assertEqual(ambig_margin, 0.0)

        mock = MockRecognizerEngine(self.matcher)
        res = mock.evaluate_manual_input("tolong periksa 0.62 12")
        self.assertEqual(res.token, "CMD_P1")
        self.assertEqual(res.utterance, "tolong periksa")
        self.assertAlmostEqual(res.confidence, 0.62, places=3)
        self.assertAlmostEqual(res.signal_to_noise_db, 12.0, places=2)

    def test_parse_vocab_message_rejects_invalid_words(self) -> None:
        raw = json.dumps({
            "type": "vocab",
            "rev": 4,
            "entries": [
                {"token": "CMD_1", "aliases": ["UP", "up", "naik!"]},
                {"token": "CMD_2", "aliases": []},
            ],
        }).encode("utf-8")
        rev, tokens, invalid = parse_vocab_message(raw)
        self.assertEqual(rev, 4)
        self.assertEqual(tokens, {"CMD_1": ["up"], "CMD_2": []})
        self.assertEqual(invalid, ["naik!"])
        self.assertIsNone(parse_vocab_message(b"bukan json"))
        self.assertIsNone(parse_vocab_message(b'{"type": "lain"}'))

    def test_vocab_sync_udp_loopback(self) -> None:
        listener = VocabSyncListener(host="127.0.0.1", port=0)
        applied = []

        def apply_fn(tokens):
            applied.append(tokens)
            self.matcher.replace_tokens(tokens)
            return []

        sync = VocabSyncCoordinator(listener, apply_fn)
        sender = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        msg = {
            "type": "vocab",
            "rev": 2,
            "entries": [
                {"token": "CMD_1", "aliases": ["up"]},
                {"token": "CMD_2", "aliases": ["left"]},
            ],
        }
        try:
            for rev in (2, 3):  # kirim ulang dengan isi sama -> tidak dipasang ulang
                msg["rev"] = rev
                sender.sendto(json.dumps(msg).encode("utf-8"), ("127.0.0.1", listener.port))
                for _ in range(40):
                    if sync.process_pending() or sync.applied_rev == rev:
                        break
                    time.sleep(0.05)
                self.assertEqual(sync.applied_rev, rev)
            self.assertEqual(len(applied), 1)
            self.assertEqual(self.matcher.match("left")[0], "CMD_2")
        finally:
            sender.close()
            listener.close()

    def test_pedoman_4_6_two_layer_separation(self) -> None:
        """Memastikan lapis penghasil data dan pemakai tidak saling menyebut isi masing-masing."""
        forbidden_in_python = [
            "crane",
            "supervisor",
            "mandor",
            "harness",
            "scaffolding",
            "konstruksi",
            "material",
            "operator",
            "walkie",
            "pallet",
            "gondola",
            "menu",
            "tokoh",
        ]
        for py_file in PYTHON_AI_DIR.glob("*.py"):
            content = py_file.read_text(encoding="utf-8").lower()
            for word in forbidden_in_python:
                self.assertNotIn(
                    word,
                    content,
                    msg=f"Pelanggaran 4.6: kata '{word}' ditemukan di {py_file.name}",
                )

        forbidden_in_unity = [
            "vosk",
            "whisper",
            "mikrofon",
            "microphone",
            "sounddevice",
            "kaldi",
            "kamera",
            "camera",
            "landmark",
            "sensor",
        ]
        for cs_file in UNITY_SCRIPTS_DIR.glob("*.cs"):
            content = cs_file.read_text(encoding="utf-8").lower()
            for word in forbidden_in_unity:
                self.assertNotIn(
                    word,
                    content,
                    msg=f"Pelanggaran 4.6: kata '{word}' ditemukan di {cs_file.name}",
                )


if __name__ == "__main__":
    unittest.main()
