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
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
MODEL_URL = "https://huggingface.co/ggml-org/Qwen3-1.7B-GGUF/resolve/daeb8e2d528a760970442092f6bf1e55c3b659eb/Qwen3-1.7B-Q4_K_M.gguf"
MODEL_SHA = "d2387ca2dbfee2ffabce7120d3770dadca0b293052bc2f0e138fdc940d9bc7b5"


def digest(path: Path) -> str:
    sha = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            sha.update(block)
    return sha.hexdigest()


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--skip-model", action="store_true", help="Prepare secrets only; supply a GGUF separately.")
    args = parser.parse_args()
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
        if model.exists():
            if digest(model) != MODEL_SHA:
                raise SystemExit("Existing model differs from the pinned test model; kept it unchanged. Use --skip-model for a custom model.")
            print("Verified existing model checksum.")
        else:
            partial = model.with_suffix(".download")
            print("Downloading Qwen3 1.7B Q4_K_M (~1.2 GB), Apache-2.0; first setup needs internet.", flush=True)
            try:
                urllib.request.urlretrieve(MODEL_URL, partial)
                if digest(partial) != MODEL_SHA:
                    raise SystemExit("Model checksum mismatch; refusing to use download.")
                partial.replace(model)
            finally:
                partial.unlink(missing_ok=True)
            print("Model downloaded and verified.")
    print("Start: docker compose --env-file deploy/local/.env -f deploy/local/compose.yml up --build -d")
    print("Open http://localhost:5174 ; tenant acme ; user admin@acme.com")
    print("Read DEMO_PASSWORD from deploy/local/.env locally. Do not commit or share that file.")


if __name__ == "__main__":
    main()
