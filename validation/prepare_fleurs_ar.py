#!/usr/bin/env python3
"""Prepare three pinned Arabic read-speech fixtures; never runs an ASR model."""

from __future__ import annotations

import argparse
import csv
import hashlib
import io
import json
import os
from pathlib import Path, PurePosixPath
import re
import struct
import tarfile
import urllib.request

REVISION = "70bb2e84b976b7e960aa89f1c648e09c59f894dd"
BASE = f"https://huggingface.co/datasets/google/fleurs/resolve/{REVISION}/"
ARCHIVE_URL = BASE + "data/ar_eg/audio/test.tar.gz"
ARCHIVE_BYTES = 243_532_527
ARCHIVE_PUBLISHED_SHA256 = "787dc348725c0924ff58c8e379d4ef41a7e488dc2ab2990a0eba4a063856edb1"
TSV_SHA256 = "af9b9aa3f99c39f90e7f8417f10f2f45a7f783441c6a27abfc2c1bededed4af1"
TSV_GIT_BLOB_SHA1 = "2ba16a9f43f6fee262819f2bee5fd6662a748d98"
LOADER_REVISION = "4683b04af03d2d9549064c7d72060a9a94bb6046"
FLORES_REVISION = "172ce452dea2aa81b8164279812116731f7b86a5"
MAX_COMPRESSED_BYTES = 16 * 1024 * 1024
MAX_WAVE_BYTES = 8 * 1024 * 1024
SELECTION = "First three regular .wav members in the pinned archive's order, selected before inference."
# Recorded from the first partial download, before any inference. These are local
# artifact fingerprints, not published upstream per-WAV checksums.
SAMPLE_FINGERPRINTS = [
    ("10019390257075855641.wav", "40d979a6239fc08951f387c671fb5fc46fffdc5df823ed1dbdb809bc75e26620"),
    ("10035416633083120372.wav", "318e95704f15e5050d5f3703172415c5e9d7f83495c3589590e8c4ca8b2628f6"),
    ("10080665469720750912.wav", "cca59df14be2fc8fd0f064dd7ad524878db5e976b03634db7833f0268e18a058"),
]
SOURCES = [
    ("test.tsv", BASE + "data/ar_eg/test.tsv", TSV_SHA256),
    ("README.md", BASE + "README.md", "688f79f2a5c731af3796e9f683eb02f9b3f09d040decd8c5625d0f37098e71c6"),
    ("fleurs-loader.py", f"https://huggingface.co/datasets/google/fleurs/resolve/{LOADER_REVISION}/fleurs.py", "25b9b502e29e82d64af85b0f12f6d20825a5b09c29696cb5f3de4fecee45d788"),
    ("FLORES-101-README.md", f"https://raw.githubusercontent.com/facebookresearch/flores/{FLORES_REVISION}/README.md", "3645338f66700fa09adc73841f4dc1500b1543fedecd940abbe7a2976ac935e9"),
    ("FLORES-101-LICENSE", f"https://raw.githubusercontent.com/facebookresearch/flores/{FLORES_REVISION}/LICENSE", "387de84dbfb3abdbf918f748b5bf74f9c3d8ee64d13cd61af00fc68db88cdc35"),
]


def sha256(value: bytes) -> str:
    return hashlib.sha256(value).hexdigest()


def private_write(path: Path, data: bytes) -> None:
    """Create or verify a fixture, without following a destination symlink."""
    if path.is_symlink():
        raise ValueError(f"Refusing a symlink: {path.name}")
    if path.exists():
        if path.read_bytes() != data:
            raise ValueError(f"Existing fixture differs: {path.name}; use an empty directory.")
        path.chmod(0o600)
        return
    flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, "O_NOFOLLOW", 0)
    with os.fdopen(os.open(path, flags, 0o600), "wb") as output:
        output.write(data)


def fetch_source(directory: Path, filename: str, url: str, expected: str) -> dict:
    path = directory / filename
    if path.is_symlink():
        raise ValueError(f"Refusing a symlink: {filename}")
    if path.exists():
        data = path.read_bytes()
    else:
        request = urllib.request.Request(url, headers={"Accept-Encoding": "identity", "User-Agent": "GhaylAI-fixture-preparation/1"})
        with urllib.request.urlopen(request, timeout=45) as response:
            data = response.read(2 * 1024 * 1024 + 1)
    if len(data) > 2 * 1024 * 1024 or sha256(data) != expected:
        raise ValueError(f"Pinned source SHA-256 mismatch: {filename}")
    private_write(path, data)
    return {"file": filename, "url": url, "bytes": len(data), "sha256": expected, "sha256_verified": True}


def tsv_rows(data: bytes) -> dict[str, dict]:
    if sha256(data) != TSV_SHA256:
        raise ValueError("Pinned TSV SHA-256 mismatch")
    git_blob = hashlib.sha1(b"blob " + str(len(data)).encode("ascii") + b"\0" + data).hexdigest()
    if git_blob != TSV_GIT_BLOB_SHA1:
        raise ValueError("TSV Git blob does not match pinned Hugging Face tree metadata")
    rows = {}
    for columns in csv.reader(io.StringIO(data.decode("utf-8")), delimiter="\t"):
        if len(columns) != 7:
            raise ValueError("Unexpected official TSV schema")
        identifier, filename, raw, normalized, _, samples, gender = columns
        if not re.fullmatch(r"[0-9]+\.wav", filename) or filename in rows:
            raise ValueError("Invalid or duplicate fixture filename")
        rows[filename] = {"id": int(identifier), "raw_transcription": raw,
                          "transcription": normalized, "num_samples": int(samples), "gender": gender}
    return rows


def wave_info(data: bytes) -> dict:
    """Inspect PCM/IEEE-float WAV headers without decoding or changing audio."""
    if len(data) < 44 or data[:4] != b"RIFF" or data[8:12] != b"WAVE":
        raise ValueError("Expected RIFF WAVE fixture")
    if struct.unpack_from("<I", data, 4)[0] + 8 != len(data):
        raise ValueError("Truncated or trailing WAV bytes")
    position, audio_format, channels, rate, align, bits, payload_size = 12, None, None, None, None, None, None
    while position + 8 <= len(data):
        kind = data[position:position + 4]
        size = struct.unpack_from("<I", data, position + 4)[0]
        start = position + 8
        if start + size > len(data):
            raise ValueError("Truncated WAV chunk")
        if kind == b"fmt ":
            if audio_format is not None or size < 16:
                raise ValueError("Invalid WAV format chunk")
            audio_format, channels, rate, byte_rate, align, bits = struct.unpack_from("<HHIIHH", data, start)
            if audio_format not in (1, 3) or channels != 1 or rate != 16000 or bits not in (16, 32):
                raise ValueError("Unexpected fixture audio format")
            if align != channels * bits // 8 or byte_rate != rate * align:
                raise ValueError("Inconsistent WAV rate or alignment")
        elif kind == b"data":
            if payload_size is not None:
                raise ValueError("Multiple WAV data chunks")
            payload_size = size
        position = start + size + (size % 2)
    if None in (audio_format, channels, rate, align, bits, payload_size) or payload_size % align:
        raise ValueError("Incomplete WAV fixture")
    frames = payload_size // align
    return {"format": "PCM" if audio_format == 1 else "IEEE_FLOAT", "sample_rate": rate,
            "channels": channels, "bits_per_sample": bits, "num_samples": frames,
            "duration_seconds": frames / rate}


class CountedReader:
    def __init__(self, response):
        self.response = response
        self.consumed = 0
        self.digest = hashlib.sha256()

    def read(self, size: int = -1) -> bytes:
        remaining = MAX_COMPRESSED_BYTES - self.consumed
        if remaining <= 0:
            raise ValueError("Three WAV members were not found within the compressed prefix limit")
        data = self.response.read(min(remaining, 10240 if size < 0 else size))
        self.consumed += len(data)
        self.digest.update(data)
        return data


def prepare(directory: Path) -> dict:
    if directory.is_symlink():
        raise ValueError("Use a real private fixture directory")
    directory.mkdir(parents=True, exist_ok=True, mode=0o700)
    directory.chmod(0o700)
    audio_dir = directory / "audio"
    if audio_dir.is_symlink():
        raise ValueError("Audio directory must not be a symlink")
    audio_dir.mkdir(exist_ok=True, mode=0o700)
    audio_dir.chmod(0o700)
    sources = [fetch_source(directory, *source) for source in SOURCES]
    rows = tsv_rows((directory / "test.tsv").read_bytes())
    existing = directory / "manifest.json"
    if existing.exists():
        manifest = json.loads(existing.read_text("utf-8"))
        if manifest.get("dataset_revision") != REVISION or len(manifest.get("samples", [])) != 3:
            raise ValueError("Existing manifest does not describe this fixed three-sample selection")
        for index, sample in enumerate(manifest["samples"]):
            filename = sample["file"]
            if not re.fullmatch(r"audio/[0-9]+\.wav", filename):
                raise ValueError("Unsafe manifest sample path")
            path = directory / filename
            if path.is_symlink() or sha256(path.read_bytes()) != sample["sha256"] or (path.name, sample["sha256"]) != SAMPLE_FINGERPRINTS[index]:
                raise ValueError("Existing audio SHA-256 mismatch")
            if sample["reference"] != rows[path.name] or sample["audio"] != wave_info(path.read_bytes()):
                raise ValueError("Existing fixture metadata differs from its pinned source")
        return manifest

    request = urllib.request.Request(ARCHIVE_URL, headers={
        "Accept-Encoding": "identity", "User-Agent": "GhaylAI-fixture-preparation/1",
        "Range": f"bytes=0-{MAX_COMPRESSED_BYTES - 1}"})
    samples = []
    with urllib.request.urlopen(request, timeout=45) as response:
        status = response.status
        content_range = response.headers.get("Content-Range")
        if status not in (200, 206) or (status == 206 and not (content_range or "").startswith("bytes 0-")):
            raise ValueError("Audio response is not a prefix of the pinned archive")
        counted = CountedReader(response)
        with tarfile.open(fileobj=counted, mode="r|gz") as archive:
            for member in archive:
                if not member.isfile() or not member.name.lower().endswith(".wav"):
                    continue
                name = PurePosixPath(member.name).name
                if not re.fullmatch(r"[0-9]+\.wav", name) or name not in rows or any(s["file"] == "audio/" + name for s in samples):
                    raise ValueError("First WAV member is unsafe, duplicated, or absent from the pinned TSV")
                if member.size <= 0 or member.size > MAX_WAVE_BYTES:
                    raise ValueError("Fixture exceeds the per-file byte limit")
                stream = archive.extractfile(member)
                if stream is None:
                    raise ValueError("Cannot read a regular WAV member")
                with stream:
                    data = stream.read(MAX_WAVE_BYTES + 1)
                if len(data) != member.size:
                    raise ValueError("Incomplete WAV member")
                if (name, sha256(data)) != SAMPLE_FINGERPRINTS[len(samples)]:
                    raise ValueError("First-three selection differs from the recorded pre-inference fingerprints")
                info, row = wave_info(data), rows[name]
                if info["num_samples"] != row["num_samples"]:
                    raise ValueError("WAV frame count differs from its official TSV row")
                private_write(audio_dir / name, data)
                samples.append({"selection_index": len(samples) + 1, "archive_member": member.name,
                                "file": "audio/" + name, "bytes": len(data), "sha256": sha256(data),
                                "audio": info, "reference": row,
                                "reference_sha256": sha256(row["transcription"].encode("utf-8"))})
                print(json.dumps({"prepared": name, "duration_seconds": info["duration_seconds"], "sha256": sha256(data)}), flush=True)
                if len(samples) == 3:
                    break
    if len(samples) != 3:
        raise ValueError("Pinned archive contained fewer than three usable WAV members")
    manifest = {
        "schema_version": 1, "status": "PREPARED_NOT_INFERRED", "dataset": "google/fleurs",
        "dataset_revision": REVISION, "configuration": "ar_eg", "split": "test", "selection": SELECTION,
        "selection_depends_on_model_output": False, "sample_count": 3,
        "archive": {"url": ARCHIVE_URL, "published_bytes": ARCHIVE_BYTES,
                    "published_sha256": ARCHIVE_PUBLISHED_SHA256, "full_archive_sha256_verified": False,
                    "gzip_full_crc_verified": False, "http_status": status, "content_range": content_range,
                    "compressed_bytes_consumed_by_reader": counted.consumed,
                    "consumed_prefix_sha256": counted.digest.hexdigest(),
                    "note": "Only a gzip/tar prefix was consumed, stopping after three WAV members. Per-WAV hashes are local measurements, not independent upstream per-file checksums. Reader bytes do not measure network buffering."},
        "sources": sources, "tsv_git_blob_sha1_verified": TSV_GIT_BLOB_SHA1,
        "tsv_columns": ["id", "file_name", "raw_transcription", "transcription", "character_sequence", "num_samples", "gender"],
        "tsv_schema_reference_revision": LOADER_REVISION,
        "attribution": {
            "fleurs": "Conneau, Ma, Khanuja, Zhang, Axelrod, Dalmia, Riesa, Rivera and Bapna (2022), FLEURS: Few-shot Learning Evaluation of Universal Representations of Speech.",
            "fleurs_paper": "https://arxiv.org/abs/2205.12446",
            "fleurs_card_license": "CC-BY-4.0", "fleurs_license_url": "https://creativecommons.org/licenses/by/4.0/",
            "text_origin": "FLORES-101; Goyal, Gao, Chaudhary, Chen, Wenzek, Ju, Krishnan, Ranzato, Guzman and Fan (2022).",
            "flores101_license": "CC-BY-SA-4.0", "flores101_license_url": "https://creativecommons.org/licenses/by-sa/4.0/",
            "flores101_license_evidence": f"https://github.com/facebookresearch/flores/blob/{FLORES_REVISION}/LICENSE",
            "changes": "Three complete WAV files extracted without audio edits. Raw and normalized text columns are copied unchanged from the pinned official TSV. Later evaluation normalization is disclosed separately.",
            "endorsement": "No endorsement by the dataset authors, Google, Meta or OpenAI is implied."},
        "scope_limits": ["Three read-speech samples are not a representative Arabic meeting benchmark.",
                         "The ar_eg dataset configuration and forced ASR language ar do not measure automatic language detection or all Arabic dialects.",
                         "No Whisper inference or transcription-quality measurement has been performed by this preparation script.",
                         "Audio and reference text remain outside Git; application-code licensing does not relicense these datasets."],
        "samples": samples,
    }
    private_write(existing, (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
    return manifest


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--directory", type=Path, required=True, help="Private ignored directory for audio, references and manifest")
    args = parser.parse_args()
    try:
        manifest = prepare(args.directory.absolute())
    except (OSError, ValueError, tarfile.TarError) as exc:
        parser.exit(1, f"Fixture preparation failed: {exc}\n")
    print(json.dumps({"status": manifest["status"], "samples": len(manifest["samples"]),
                      "seconds": sum(s["audio"]["duration_seconds"] for s in manifest["samples"]),
                      "full_archive_sha256_verified": False,
                      "compressed_bytes_consumed": manifest["archive"]["compressed_bytes_consumed_by_reader"]}))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
