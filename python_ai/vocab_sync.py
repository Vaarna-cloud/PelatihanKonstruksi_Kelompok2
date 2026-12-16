"""Penerima pembaruan kosakata perintah dari lapis pemakai melalui UDP (port 5056).

Lapis pemakai mengirim paket JSON berbentuk:
    {"type": "vocab", "rev": 3,
     "entries": [{"token": "CMD_1", "aliases": ["up", "lift"]}, ...]}

Lapis ini hanya tahu pasangan token netral -> kata yang harus dikenali,
tanpa tahu arti token tersebut di sisi pemakai.
"""

from __future__ import annotations

import json
import re
import socket
import threading
from typing import Callable, Dict, List, Optional, Tuple

VocabUpdate = Tuple[int, Dict[str, List[str]], List[str]]

# Hanya huruf a-z dan apostrof, boleh berupa frasa beberapa kata (mis. "go up")
_WORD_PATTERN = re.compile(r"^[a-z']+( [a-z']+)*$")


def parse_vocab_message(raw: bytes) -> Optional[VocabUpdate]:
    """Mengurai paket kosakata. Mengembalikan (rev, tokens, kata_tidak_valid) atau None."""
    try:
        data = json.loads(raw.decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError):
        return None

    if not isinstance(data, dict) or data.get("type") != "vocab":
        return None

    try:
        rev = int(data.get("rev", 0))
    except (TypeError, ValueError):
        rev = 0

    tokens: Dict[str, List[str]] = {}
    invalid: List[str] = []
    for entry in data.get("entries") or []:
        if not isinstance(entry, dict):
            continue
        token = str(entry.get("token", "")).strip()
        if not token:
            continue
        aliases = tokens.setdefault(token, [])
        for alias in entry.get("aliases") or []:
            cleaned = " ".join(str(alias).lower().split())
            if not cleaned:
                continue
            if _WORD_PATTERN.match(cleaned):
                if cleaned not in aliases:
                    aliases.append(cleaned)
            else:
                invalid.append(cleaned)

    return rev, tokens, invalid


class VocabSyncListener:
    """Thread latar yang mendengarkan paket kosakata dan menyimpan versi terbarunya."""

    def __init__(self, host: str = "127.0.0.1", port: int = 5056) -> None:
        self._sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self._sock.bind((host, port))
        self._sock.settimeout(0.5)
        self.port: int = self._sock.getsockname()[1]
        self._lock = threading.Lock()
        self._pending: Optional[VocabUpdate] = None
        self._running = True
        self._thread = threading.Thread(target=self._loop, daemon=True)
        self._thread.start()

    def _loop(self) -> None:
        while self._running:
            try:
                data, _ = self._sock.recvfrom(65535)
            except socket.timeout:
                continue
            except ConnectionResetError:
                continue
            except OSError:
                break

            parsed = parse_vocab_message(data)
            if parsed is None:
                continue
            with self._lock:
                self._pending = parsed

    def poll(self) -> Optional[VocabUpdate]:
        """Mengambil pembaruan terbaru (jika ada) lalu mengosongkannya."""
        with self._lock:
            pending, self._pending = self._pending, None
        return pending

    def close(self) -> None:
        self._running = False
        try:
            self._sock.close()
        except OSError:
            pass
        self._thread.join(timeout=1.0)


class VocabSyncCoordinator:
    """Menerapkan pembaruan kosakata hanya jika isinya berubah, lalu mencatat revisinya."""

    def __init__(
        self,
        listener: Optional[VocabSyncListener],
        apply_fn: Callable[[Dict[str, List[str]]], List[str]],
    ) -> None:
        self.listener = listener
        self.apply_fn = apply_fn
        self.applied_rev = 0
        self.rejected: List[str] = []
        self._last_requested: Optional[Dict[str, List[str]]] = None
        self._lock = threading.Lock()

    def process_pending(self) -> bool:
        """Mengembalikan True jika kosakata benar-benar diganti."""
        if self.listener is None:
            return False
        update = self.listener.poll()
        if update is None:
            return False

        rev, tokens, invalid = update
        with self._lock:
            if tokens == self._last_requested:
                # Isi sama (kirim ulang berkala): cukup akui revisinya
                self.applied_rev = rev
                return False

            rejected = list(invalid) + list(self.apply_fn(tokens))
            self._last_requested = tokens
            self.applied_rev = rev
            self.rejected = rejected

        summary = "; ".join(f"{tok}=[{', '.join(words)}]" for tok, words in tokens.items())
        print(f"\n[VOCAB] Revisi {rev} dipasang: {summary}")
        if rejected:
            print(f"[VOCAB] Kata ditolak (tidak bisa dikenali): {', '.join(rejected)}")
        return True
