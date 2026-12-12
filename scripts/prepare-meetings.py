#!/usr/bin/env python3
"""Download pinned, free local transcription artifacts and optionally build whisper.cpp."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tarfile
import urllib.request

WHISPER_REVISION = "96ec4d9823e9d0211944172da35f9f29134af990"
WHISPER_ARCHIVE_SHA256 = "4d46e659151f31535b3947e322a58b0c604d3cbe93dfb284294e989a19d25ad7"
MODEL_REVISION = "5359861c739e955e79d9a303bcbc70fb988958b1"
MODEL_SHA256 = "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"
MODEL_BYTES = 147951465


def digest(path: Path) -> str:
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def download(url: str, target: Path, expected_sha256: str, maximum_bytes: int) -> None:
    if target.exists():
        if digest(target) != expected_sha256:
            raise SystemExit(f"Existing file differs from its pin; move it explicitly before retrying: {target}")
        return
    partial = target.with_suffix(target.suffix + ".partial")
    try:
        with urllib.request.urlopen(url, timeout=60) as response, partial.open("xb") as output:
            size = 0
            while chunk := response.read(1024 * 1024):
                size += len(chunk)
                if size > maximum_bytes:
                    raise ValueError("Downloaded artifact exceeds its pinned size bound")
                output.write(chunk)
        if digest(partial) != expected_sha256:
            raise ValueError("Downloaded artifact failed SHA-256 verification")
        partial.replace(target)
    finally:
        partial.unlink(missing_ok=True)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--directory", type=Path, default=Path(__file__).resolve().parents[1] / ".data/meetings")
    parser.add_argument("--build-whisper", action="store_true", help="Build the pinned CPU CLI with an installed C++ toolchain and CMake")
    parser.add_argument("--cmake", default="cmake")
    parser.add_argument("--jobs", type=int, choices=range(1, 5), default=2)
    args = parser.parse_args()
    folder = args.directory.resolve()
    folder.mkdir(parents=True, exist_ok=True)
    model = folder / "ggml-base.bin"
    archive = folder / "whisper-v1.9.6.tar.gz"
    download(f"https://huggingface.co/ggerganov/whisper.cpp/resolve/{MODEL_REVISION}/ggml-base.bin", model,
             MODEL_SHA256, MODEL_BYTES)
    download(f"https://codeload.github.com/ggml-org/whisper.cpp/tar.gz/{WHISPER_REVISION}", archive,
             WHISPER_ARCHIVE_SHA256, 10070481)
    source = folder / f"whisper.cpp-{WHISPER_REVISION}"
    if not source.exists():
        with tarfile.open(archive) as package:
            package.extractall(folder, filter="data")
    cli = source / "build/bin/whisper-cli"
    if args.build_whisper:
        cmake = shutil.which(args.cmake)
        if cmake is None:
            raise SystemExit("Install CMake and a C++ toolchain, or pass --cmake /absolute/path/to/cmake")
        subprocess.run([cmake, "-S", str(source), "-B", str(source / "build"), "-DCMAKE_BUILD_TYPE=Release",
                        "-DBUILD_SHARED_LIBS=OFF", "-DWHISPER_BUILD_TESTS=OFF", "-DGGML_CUDA=OFF",
                        "-DGGML_VULKAN=OFF", "-DGGML_METAL=OFF", "-DGGML_NATIVE=OFF"], check=True)
        subprocess.run([cmake, "--build", str(source / "build"), "--target", "whisper-cli",
                        "--config", "Release", "-j", str(args.jobs)], check=True)
        if not cli.exists() and (source / "build/bin/Release/whisper-cli.exe").exists():
            cli = source / "build/bin/Release/whisper-cli.exe"
    print(json.dumps({"model_sha256_verified": MODEL_SHA256, "whisper_source_revision": WHISPER_REVISION,
                      "whisper_cli_exists": cli.exists(), "environment": {
                          "Knowledge__Meetings__Enabled": "true" if cli.exists() else "false",
                          "Knowledge__Meetings__WhisperCliPath": str(cli),
                          "Knowledge__Meetings__ModelPath": str(model),
                          "Knowledge__Meetings__FfmpegPath": shutil.which("ffmpeg") or ""},
                      "runtime_fixture": str(source / "samples/jfk.wav")}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
