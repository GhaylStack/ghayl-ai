#!/usr/bin/env python3
"""Prepare a private local preview: random secrets and a checksum-verified GGUF.

Only public upstream artifacts are downloaded. No API key or paid account is used.
Existing configuration and models are never silently overwritten.
"""
from pathlib import Path
import argparse
import hashlib
import os
import secrets
import subprocess
import sys
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
MODEL_URL = "https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF/resolve/a06e946bb6b655725eafa393f4a9745d460374c9/Qwen3-4B-Instruct-2507-Q4_K_M.gguf"
MODEL_SHA = "3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597"
EMBEDDING_URL = "https://huggingface.co/keisuke-miyako/multilingual-e5-base-gguf-q8_0/resolve/f9d31a534c1f17dd08be3b13a14f358610ad1de5/multilingual-e5-base-Q8_0.gguf"
EMBEDDING_SHA = "dc1414a859deff8e3bdd22f70e5f81b2fad7566605f0107d35574408720bc104"
TESSDATA_REVISION = "87416418657359cb625c412a48b6e1d6d41c29bd"
OCR_LANGUAGES = {
    "ara": "e3206d3dc87fd50c24a0fb9f01838615911d25168f4e64415244b67d2bb3e729",
    "eng": "7d4322bd2a7749724879683fc3912cb542f19906c83bcc1a52132556427170b2",
}


def digest(path: Path) -> str:
    sha = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            sha.update(block)
    return sha.hexdigest()


def prepare_model(path: Path, url: str, expected: str, label: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    if path.exists():
        if digest(path) != expected:
            raise SystemExit(f"Existing {label} differs from the pinned model; kept it unchanged. Use --skip-model for custom models.")
        print(f"Verified existing {label} checksum.")
        return
    partial = path.with_suffix(".download")
    print(f"Downloading {label}; first setup needs internet.", flush=True)
    try:
        urllib.request.urlretrieve(url, partial)
        if digest(partial) != expected:
            raise SystemExit(f"{label} checksum mismatch; refusing to use download.")
        partial.replace(path)
    finally:
        partial.unlink(missing_ok=True)
    print(f"{label} downloaded and verified.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--skip-model", action="store_true", help="Skip chat and embedding downloads; supply both GGUF files separately.")
    parser.add_argument("--skip-media", action="store_true", help="Keep custom OCR/transcription assets unchanged; supply them separately.")
    parser.add_argument("--build-whisper", action="store_true", help="Build the pinned local transcription CLI for native startup; requires CMake and a C++ toolchain.")
    args = parser.parse_args()
    if args.skip_media and args.build_whisper:
        parser.error("--build-whisper cannot be combined with --skip-media.")
    env_file = ROOT / "deploy/local/.env"
    if not env_file.exists():
        env_file.parent.mkdir(parents=True, exist_ok=True)
        password = "Ghayl!" + secrets.token_hex(12) + "9a"
        text = (
            f"POSTGRES_PASSWORD={secrets.token_hex(24)}\n"
            f"JWT_SIGNING_KEY={secrets.token_hex(48)}\n"
            f"DEMO_PASSWORD={password}\n"
            f"HANGFIRE_PASSWORD={secrets.token_hex(24)}\n"
            "DASHBOARD_URL=http://localhost:5174\n"
            "API_URL=http://localhost:8080\n"
        )
        descriptor = os.open(env_file, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
        with os.fdopen(descriptor, "w", encoding="utf-8") as stream:
            stream.write(text)
        print("Created private configuration: deploy/local/.env")
    else:
        print("Kept existing deploy/local/.env")
    model = ROOT / ".data/models/ghayl.gguf"
    model.parent.mkdir(parents=True, exist_ok=True)
    if not args.skip_model:
        prepare_model(model, MODEL_URL, MODEL_SHA, "Qwen3 4B Instruct 2507 Q4_K_M (~2.50 GB, Apache-2.0)")
        prepare_model(ROOT / ".data/models/embedding.gguf", EMBEDDING_URL, EMBEDDING_SHA,
                      "multilingual-e5-base Q8_0 (~303 MB, upstream MIT)")
    if not args.skip_media:
        for language, expected in OCR_LANGUAGES.items():
            prepare_model(ROOT / f".data/ocr/tessdata/{language}.traineddata",
                          f"https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/{TESSDATA_REVISION}/{language}.traineddata",
                          expected, f"Tesseract {language} language data (Apache-2.0)")
        command = [sys.executable, str(ROOT / "scripts/prepare-meetings.py")]
        if args.build_whisper:
            command += ["--build-whisper", "--jobs", "1"]
        subprocess.run(command, check=True)
    print("Start: docker compose --env-file deploy/local/.env -f deploy/local/compose.yml up --build -d")
    print("Open http://localhost:5174 ; tenant acme ; user admin@acme.com")
    print("Read DEMO_PASSWORD from deploy/local/.env locally. Do not commit or share that file.")
    print("Native OCR/audio conversion also requires Tesseract, pdftoppm and FFmpeg; see START-HERE.md.")


if __name__ == "__main__":
    main()
