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
import tempfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
MODEL_URL = "https://huggingface.co/unsloth/Qwen3.5-4B-GGUF/resolve/e87f176479d0855a907a41277aca2f8ee7a09523/Qwen3.5-4B-Q4_K_M.gguf"
MODEL_SHA = "00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4"
EMBEDDING_URL = "https://huggingface.co/Qwen/Qwen3-Embedding-0.6B-GGUF/resolve/370f27d7550e0def9b39c1f16d3fbaa13aa67728/Qwen3-Embedding-0.6B-Q8_0.gguf"
EMBEDDING_SHA = "06507c7b42688469c4e7298b0a1e16deff06caf291cf0a5b278c308249c3e439"
PREVIOUS_BUNDLED_MODELS = {
    "ghayl.gguf": {"3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597"},
    "embedding.gguf": {"dc1414a859deff8e3bdd22f70e5f81b2fad7566605f0107d35574408720bc104"},
}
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


def prepare_model(path: Path, url: str, expected: str, label: str, upgrade_bundled: bool = False) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    if path.is_symlink() and not path.exists():
        raise SystemExit(f"Existing {label} is a broken symbolic link; kept it unchanged.")
    backup = None
    if path.exists():
        existing = digest(path)
        if existing == expected:
            print(f"Verified existing {label} checksum.")
            return
        if upgrade_bundled and existing in PREVIOUS_BUNDLED_MODELS.get(path.name, set()):
            backup = path.with_name(f"{path.stem}.previous-{existing[:12]}{path.suffix}")
            if backup.exists() or backup.is_symlink():
                raise SystemExit(f"Previous-model backup already exists: {backup.name}; kept the current file unchanged.")
        else:
            raise SystemExit(f"Existing {label} differs from the pinned model; kept it unchanged. Use --upgrade-bundled-models for a recognized earlier bundle, or --skip-model for custom models.")
    descriptor, temporary_name = tempfile.mkstemp(prefix=f".{path.name}.", suffix=".download", dir=path.parent)
    os.close(descriptor)
    partial = Path(temporary_name)
    print(f"Downloading {label}; first setup needs internet.", flush=True)
    try:
        urllib.request.urlretrieve(url, partial)
        if digest(partial) != expected:
            raise SystemExit(f"{label} checksum mismatch; refusing to use download.")
        if backup is not None:
            if backup.exists() or backup.is_symlink():
                raise SystemExit(f"Previous-model backup already exists: {backup.name}; kept the current file unchanged.")
            path.rename(backup)
        try:
            partial.replace(path)
        except OSError:
            if backup is not None and not path.exists() and not path.is_symlink():
                backup.rename(path)
            raise
        if backup is not None:
            print(f"Preserved the previous bundled model as {backup.name}.")
    finally:
        partial.unlink(missing_ok=True)
    print(f"{label} downloaded and verified.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--skip-model", action="store_true", help="Skip chat and embedding downloads; supply both GGUF files separately.")
    parser.add_argument("--upgrade-bundled-models", action="store_true", help="Preserve recognized earlier bundled models under backup names, then install the current pinned candidates. Custom models are never replaced.")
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
        prepare_model(model, MODEL_URL, MODEL_SHA, "Qwen3.5 4B Q4_K_M (~2.74 GB, Apache-2.0)", args.upgrade_bundled_models)
        prepare_model(ROOT / ".data/models/embedding.gguf", EMBEDDING_URL, EMBEDDING_SHA,
                      "Qwen3 Embedding 0.6B Q8_0 (~639 MB, Apache-2.0)", args.upgrade_bundled_models)
    if not args.skip_media:
        for language, expected in OCR_LANGUAGES.items():
            prepare_model(ROOT / f".data/ocr/tessdata/{language}.traineddata",
                          f"https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/{TESSDATA_REVISION}/{language}.traineddata",
                          expected, f"Tesseract {language} language data (Apache-2.0)")
        command = [sys.executable, str(ROOT / "scripts/prepare-meetings.py")]
        if args.build_whisper:
            command += ["--build-whisper", "--jobs", "1"]
        subprocess.run(command, check=True)
    print("Native startup: see START-HERE.md for PostgreSQL, llama-server and first sign-in.")
    print("Optional local demo: docker compose --env-file deploy/local/.env -f deploy/local/compose.yml up --build -d")
    print("For the seeded demo, open http://localhost:5174 and sign in to acme as admin@acme.com.")
    print("Read DEMO_PASSWORD from deploy/local/.env locally. Do not commit or share that file.")
    print("Native OCR/audio conversion also requires Tesseract, pdftoppm and FFmpeg; see START-HERE.md.")


if __name__ == "__main__":
    main()
