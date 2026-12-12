"""Mesin pengenal suara lokal (Vosk, faster-whisper, dan simulator uji)."""

from __future__ import annotations

import json
import math
import re
from dataclasses import dataclass
from difflib import SequenceMatcher
from pathlib import Path
from typing import Dict, List, Optional, Tuple

from audio_features import AdaptiveSignalMeter, EnergyUtteranceSegmenter, FrameMetrics

# Tanda baca (titik, koma, tanda tanya, dll.) diganti spasi sebelum dicocokkan
_PUNCTUATION = re.compile(r"[^\w' ]+")


def _is_number(text: str) -> bool:
    try:
        float(text)
    except ValueError:
        return False
    return True


@dataclass(frozen=True)
class RecognitionResult:
    """Hasil tafsir akustik beserta ukuran kelayakan yang dihitung dari data."""

    token: str
    utterance: str
    confidence: float
    margin: float
    signal_level: float
    signal_to_noise_db: float
    is_active: bool


class CommandVocabMatcher:
    """Memetakan teks transkripsi ke token perintah netral beserta margin kemiripan."""

    def __init__(self, config_path: Path) -> None:
        raw = json.loads(config_path.read_text(encoding="utf-8"))
        self.tokens: Dict[str, List[str]] = {}
        self.alias_to_token: Dict[str, str] = {}
        self.replace_tokens(
            {token: entry["aliases"] for token, entry in raw["tokens"].items()}
        )

    def replace_tokens(self, tokens: Dict[str, List[str]]) -> None:
        """Mengganti seluruh pemetaan token -> kata (dipakai saat sinkronisasi kosakata)."""
        new_tokens: Dict[str, List[str]] = {}
        new_alias_to_token: Dict[str, str] = {}

        for token, aliases in tokens.items():
            cleaned: List[str] = []
            for alias in aliases:
                norm = " ".join(str(alias).lower().split())
                if norm and norm not in cleaned:
                    cleaned.append(norm)
            if not cleaned:
                continue
            new_tokens[token] = cleaned
            for alias in cleaned:
                # Kata ganda di dua token: token pertama yang dipakai
                new_alias_to_token.setdefault(alias, token)

        # Tukar referensi sekaligus agar pembaca di thread lain tidak melihat data setengah jadi
        self.alias_to_token = new_alias_to_token
        self.tokens = new_tokens

    def grammar_words(self) -> List[str]:
        """Mengembalikan daftar kata terbatas untuk grammar Vosk."""
        words = sorted(self.alias_to_token.keys())
        words.append("[unk]")
        return words

    def initial_prompt(self) -> str:
        """Mengembalikan daftar kata acuan untuk decoder Whisper."""
        return ", ".join(sorted(self.alias_to_token.keys()))

    def match(self, text: str) -> Tuple[str, float, float]:
        """Mencocokkan teks ke token terbaik.

        Mengembalikan (token, best_similarity, margin_ke_peringkat_kedua).
        """
        raw_words = [w for w in text.lower().split() if w != "[unk]"]
        cleaned = " ".join(_PUNCTUATION.sub(" ", " ".join(raw_words)).split())
        if not cleaned:
            return "UNKNOWN", 0.0, 0.0

        # Cek kecocokan persis seluruh frasa (mendukung kata majemuk, mis. 'go up')
        if cleaned in self.alias_to_token:
            best_token = self.alias_to_token[cleaned]
            second_score = self._best_other_similarity(cleaned, best_token)
            return best_token, 1.0, max(0.0, round(1.0 - second_score, 4))

        # Cek kecocokan kata/frasa utuh di dalam kalimat (mis. 'coba dari awal dong')
        padded = f" {cleaned} "
        matched_tokens: Dict[str, str] = {}
        for alias, token in self.alias_to_token.items():
            if f" {alias} " in padded:
                if token not in matched_tokens or len(alias) > len(matched_tokens[token]):
                    matched_tokens[token] = alias

        if len(matched_tokens) == 1:
            best_token, matched_alias = next(iter(matched_tokens.items()))
            second_score = self._best_other_similarity(matched_alias, best_token)
            return best_token, 1.0, max(0.0, round(1.0 - second_score, 4))
        if len(matched_tokens) > 1:
            # Lebih dari satu kelas perintah muncul bersamaan -> tandai ambigu (margin = 0)
            best_token = max(matched_tokens.items(), key=lambda item: len(item[1]))[0]
            return best_token, 1.0, 0.0

        # Jika tidak persis sama, hitung kemiripan teks per token
        token_scores: List[Tuple[str, float]] = []
        for token, aliases in self.tokens.items():
            best_alias_score = max(
                SequenceMatcher(None, cleaned, alias).ratio()
                for alias in aliases
            )
            token_scores.append((token, best_alias_score))

        token_scores.sort(key=lambda item: item[1], reverse=True)
        if not token_scores:
            return "UNKNOWN", 0.0, 0.0

        best_token, best_score = token_scores[0]
        second_score = token_scores[1][1] if len(token_scores) > 1 else 0.0
        margin = max(0.0, round(best_score - second_score, 4))

        if best_score < 0.65:
            return "UNKNOWN", round(best_score, 4), margin
        return best_token, round(best_score, 4), margin

    def _best_other_similarity(self, word: str, excluded_token: str) -> float:
        best = 0.0
        for token, aliases in self.tokens.items():
            if token == excluded_token:
                continue
            for alias in aliases:
                ratio = SequenceMatcher(None, word, alias).ratio()
                if ratio > best:
                    best = ratio
        return best


class BaseRecognizerEngine:
    """Antarmuka dasar mesin pengenal suara."""

    matcher: CommandVocabMatcher

    def apply_vocabulary(self, tokens: Dict[str, List[str]]) -> List[str]:
        """Memasang kosakata baru. Mengembalikan daftar kata yang ditolak."""
        self.matcher.replace_tokens(tokens)
        return []

    def process_frame(
        self, pcm_bytes: bytes, metrics: FrameMetrics
    ) -> Optional[RecognitionResult]:
        raise NotImplementedError


class VoskRecognizerEngine(BaseRecognizerEngine):
    """Mesin pengenal berbasis Vosk lokal dengan grammar terbatas dan word confidence."""

    def __init__(
        self,
        model_path: Path,
        matcher: CommandVocabMatcher,
        sample_rate: int = 16000,
    ) -> None:
        from vosk import KaldiRecognizer, Model, SetLogLevel

        SetLogLevel(-1)
        if not model_path.exists():
            raise FileNotFoundError(
                f"Folder model Vosk tidak ditemukan di: {model_path}"
            )

        self.matcher = matcher
        self.model = Model(str(model_path))
        grammar_json = json.dumps(matcher.grammar_words())
        self.recognizer = KaldiRecognizer(self.model, sample_rate, grammar_json)
        self.recognizer.SetWords(True)
        self._peak_rms = 0.0
        self._peak_snr = -60.0

        # Saring kata bawaan yang tidak ada di kamus model
        rejected = self.apply_vocabulary(dict(matcher.tokens))
        if rejected:
            print(f"[VOCAB] Kata tidak ada di kamus model, diabaikan: {', '.join(rejected)}")

    def apply_vocabulary(self, tokens: Dict[str, List[str]]) -> List[str]:
        """Memasang kosakata baru dan menyusun ulang grammar terbatas.

        Kata yang tidak ada di kamus model ditolak karena tidak mungkin dikenali.
        """
        accepted: Dict[str, List[str]] = {}
        rejected: List[str] = []
        for token, aliases in tokens.items():
            keep: List[str] = []
            for alias in aliases:
                norm = " ".join(str(alias).lower().split())
                words = norm.split()
                if words and all(self.model.vosk_model_find_word(w) >= 0 for w in words):
                    keep.append(norm)
                elif norm:
                    rejected.append(norm)
            accepted[token] = keep

        self.matcher.replace_tokens(accepted)
        self.recognizer.SetGrammar(json.dumps(self.matcher.grammar_words()))
        return rejected

    def process_frame(
        self, pcm_bytes: bytes, metrics: FrameMetrics
    ) -> Optional[RecognitionResult]:
        if metrics.is_speech:
            self._peak_rms = max(self._peak_rms, metrics.rms)
            self._peak_snr = max(self._peak_snr, metrics.snr_db)

        if not self.recognizer.AcceptWaveform(pcm_bytes):
            return None

        payload = json.loads(self.recognizer.Result())
        raw_text = payload.get("text", "").strip()
        word_entries = payload.get("result", [])

        peak_rms = max(self._peak_rms, metrics.rms)
        peak_snr = max(self._peak_snr, metrics.snr_db)
        self._peak_rms = 0.0
        self._peak_snr = -60.0

        if not raw_text:
            return None

        token, text_sim, margin = self.matcher.match(raw_text)

        # Ambil rata-rata word confidence asli dari decoder Vosk untuk kata non-[unk]
        valid_confs = [
            float(item.get("conf", 0.0))
            for item in word_entries
            if item.get("word") and item.get("word") != "[unk]"
        ]

        if token == "UNKNOWN" or not valid_confs:
            return RecognitionResult(
                token="UNKNOWN",
                utterance=raw_text,
                confidence=round(0.25 * text_sim, 4),
                margin=0.0,
                signal_level=round(peak_rms, 5),
                signal_to_noise_db=round(peak_snr, 2),
                is_active=True,
            )

        acoustic_conf = sum(valid_confs) / len(valid_confs)
        snr_quality = AdaptiveSignalMeter.snr_to_quality(peak_snr)
        composite_conf = acoustic_conf * text_sim * (0.75 + 0.25 * snr_quality)
        composite_conf = max(0.0, min(1.0, composite_conf))

        return RecognitionResult(
            token=token,
            utterance=raw_text,
            confidence=round(composite_conf, 4),
            margin=round(margin, 4),
            signal_level=round(peak_rms, 5),
            signal_to_noise_db=round(peak_snr, 2),
            is_active=True,
        )


class WhisperRecognizerEngine(BaseRecognizerEngine):
    """Mesin pengenal berbasis faster-whisper lokal dengan segmentasi VAD."""

    def __init__(
        self,
        model_size: str,
        matcher: CommandVocabMatcher,
        sample_rate: int = 16000,
        device: str = "cpu",
        compute_type: str = "int8",
        language: Optional[str] = "id",
    ) -> None:
        from faster_whisper import WhisperModel

        self.matcher = matcher
        self.sample_rate = sample_rate
        self.language = language or None
        self.segmenter = EnergyUtteranceSegmenter(sample_rate=sample_rate)
        self.model = WhisperModel(model_size, device=device, compute_type=compute_type)

    def process_frame(
        self, pcm_bytes: bytes, metrics: FrameMetrics
    ) -> Optional[RecognitionResult]:
        utterance = self.segmenter.push(pcm_bytes, metrics)
        if utterance is None:
            return None

        audio_bytes, peak_rms, peak_snr = utterance
        import numpy as np

        audio_np = (
            np.frombuffer(audio_bytes, dtype=np.int16).astype(np.float32) / 32768.0
        )

        segments, _ = self.model.transcribe(
            audio_np,
            language=self.language,
            beam_size=2,
            best_of=1,
            temperature=0.0,
            condition_on_previous_text=False,
            initial_prompt=self.matcher.initial_prompt(),
            vad_filter=False,
        )

        seg_list = list(segments)
        if not seg_list:
            return None

        text = " ".join(seg.text.strip() for seg in seg_list).strip()
        if not text:
            return None

        # Hitung probabilitas ucapan asli dari keluaran segmen Whisper
        avg_logprob = sum(seg.avg_logprob for seg in seg_list) / len(seg_list)
        no_speech_prob = max(seg.no_speech_prob for seg in seg_list)

        decoder_prob = math.exp(max(avg_logprob, -5.0))
        decoder_prob = max(0.0, min(1.0, decoder_prob))
        speech_likelihood = max(0.0, min(1.0, 1.0 - no_speech_prob))

        token, text_sim, margin = self.matcher.match(text)
        snr_quality = AdaptiveSignalMeter.snr_to_quality(peak_snr)

        if token == "UNKNOWN":
            conf = round(0.3 * decoder_prob * speech_likelihood, 4)
        else:
            conf = (
                decoder_prob
                * speech_likelihood
                * text_sim
                * (0.75 + 0.25 * snr_quality)
            )
            conf = round(max(0.0, min(1.0, conf)), 4)

        return RecognitionResult(
            token=token,
            utterance=text,
            confidence=conf,
            margin=round(margin, 4),
            signal_level=round(peak_rms, 5),
            signal_to_noise_db=round(peak_snr, 2),
            is_active=True,
        )


class MockRecognizerEngine:
    """Simulator input terminal untuk menguji jembatan dan ambang tanpa mikrofon."""

    def __init__(self, matcher: CommandVocabMatcher) -> None:
        self.matcher = matcher

    def evaluate_manual_input(self, line: str) -> Optional[RecognitionResult]:
        """Memparsing input teks seperti: 'up 0.88', 'tolong periksa 0.62 12', atau '2 0.45 4.0'.

        Angka di akhir baris = [confidence] [snr_db]; sisanya = teks ucapan.
        """
        parts = line.strip().split()
        if not parts:
            return None

        numbers: List[float] = []
        while len(parts) > 1 and len(numbers) < 2 and _is_number(parts[-1]):
            numbers.insert(0, float(parts.pop()))

        raw_text = " ".join(parts).lower()
        # Mendukung shortcut angka 1..5
        shortcut_map = {
            "1": "CMD_1",
            "2": "CMD_2",
            "3": "CMD_3",
            "4": "CMD_4",
            "5": "CMD_5",
        }

        if raw_text in shortcut_map:
            token = shortcut_map[raw_text]
            aliases = self.matcher.tokens.get(token)
            utterance = aliases[0] if aliases else token
            margin = 0.85
        else:
            token, text_sim, margin = self.matcher.match(raw_text)
            utterance = raw_text
            if token == "UNKNOWN" and not numbers:
                return RecognitionResult(
                    token="UNKNOWN",
                    utterance=utterance,
                    confidence=round(0.25 * text_sim, 4),
                    margin=round(margin, 4),
                    signal_level=0.04,
                    signal_to_noise_db=5.0,
                    is_active=True,
                )

        confidence = numbers[0] if numbers else 0.88
        snr_db = numbers[1] if len(numbers) >= 2 else 16.0
        confidence = max(0.0, min(1.0, confidence))

        return RecognitionResult(
            token=token,
            utterance=utterance,
            confidence=round(confidence, 4),
            margin=round(margin, 4),
            signal_level=0.09 if snr_db >= 6.0 else 0.02,
            signal_to_noise_db=round(snr_db, 2),
            is_active=True,
        )
