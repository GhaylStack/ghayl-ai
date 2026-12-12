# Run Ghayl AI 1.0.0

[العربية](START-HERE.md) · [Features](README.md) · [Support scope](docs/release-scope.md)

## Prepare the local host

The native source installation targets Linux x86-64. Use Bash, a writable private directory, Python 3.11 or newer, .NET SDK 11.0.101, Node 24 with npm and PostgreSQL 18.7. Acquire a compatible [llama.cpp server](https://github.com/ggml-org/llama.cpp/releases/tag/b12977) for your operating system and CPU or CUDA build. We used b12977. Keep its shared libraries together and check `llama-server --version`. The tested Linux binary needs the OpenMP runtime `libgomp.so.1` (Debian/Ubuntu package `libgomp1`). If it fails to start, inspect missing libraries with `ldd /absolute/path/to/llama-server`. The measured setup is described in [the verification notes](docs/release-scope.md). It is not a minimum hardware specification.

Download the source package and SHA256SUMS from the same release. Run these commands in their directory. Stop if the checksum fails. For a Git checkout, start with the preparation command at the repository root.

[Download the Linux source package](https://github.com/GhaylStack/ghayl-ai/releases/download/v1.0.0/ghayl-ai-1.0.0.tar.gz) · [SHA256SUMS](https://github.com/GhaylStack/ghayl-ai/releases/download/v1.0.0/SHA256SUMS)

```sh
sha256sum -c SHA256SUMS
tar -xzf ghayl-ai-1.0.0.tar.gz
cd ghayl-ai-1.0.0
python3 scripts/prepare-local.py --skip-media
```

The preparation script creates `deploy/local/.env` with random secrets and downloads the two pinned GGUF files into `.data/models`. It preserves existing configuration. Keep the private file out of Git. Setup needs connectivity for dependencies and artifacts unless staged locally. For a disconnected host, transfer the verified files as `ghayl.gguf` and `embedding.gguf`, supply the same runtimes, npm and NuGet caches, then rerun preparation to check the hashes. No cloud account is required for inference.

## Start and sign in

Create a new PostgreSQL database and a dedicated login that owns it and can create the application schemas. Never use a shared production database for a demonstration. Supply a private Npgsql connection string in the form `Host=127.0.0.1;Port=5432;Database=ghaylai;Username=ROLE;Password=SECRET` when prompted. Substitute the full server path in every launch command.

```sh
read -rs -p 'DatabaseOptions__ConnectionString: ' DatabaseOptions__ConnectionString
echo
export DatabaseOptions__ConnectionString
```

For a checkout whose `python3 scripts/run-native.py --help` lists `--check`, run this before starting or upgrading. The original v1.0.0 archive lacks these flags.

```sh
python3 scripts/run-native.py --llama-server /absolute/path/to/llama-server --check
```

The check probes the SDK, Node, npm and server executable. It checks required settings, GGUF file signatures and free loopback ports 5080, 5174, 8099 and 8100. Lexical mode skips the embedding model and port 8100. Use the same model and retrieval options as your launch command. Resolve any errors first. This step does not install packages, connect to PostgreSQL, migrate data or run inference. Run the following command separately to start the application.

```sh
python3 scripts/run-native.py --llama-server /absolute/path/to/llama-server
```

The launcher restores pinned dependencies, builds the API and migrator, runs `apply --seed`, starts model services, then the API and dashboard. Visit [localhost:5174](http://localhost:5174). On first setup choose tenant `root`, user `admin@root.com` and the generated `DEMO_PASSWORD` stored in the private file. Change the password. Restarting does not reset it. Only for a disposable demonstration, add `--seed-demo` and use `acme` and `admin@acme.com`. The local configuration uses development endpoints and an optional SMTP catcher on port 1025. Do not expose the development server or send real mail from it.

Check **Model & services** for each service. API liveness at [5080](http://127.0.0.1:5080/health/live) is separate from generation on 8099 and embedding on 8100. Use `--retrieval-mode lexical` to skip the embedding server. The launcher still requires generation weights. For the measured CUDA configuration add `--chat-gpu-layers 99`. Embeddings stay on CPU. Keep other GPU workloads off the machine while measuring. Check private logs under `.data/logs` for missing executables, port conflicts or failed startup. Never share raw logs.

## Check your first answer

1. In **Knowledge library**, create a private collection called **Company policies**.
2. Add a text document titled **Records retention policy**. Paste “Keep records for seven years from the date the file is closed.” Save it and search for **seven years** to check that you can find it.
3. In **Ask Ghayl**, select **Company policies** and ask “How long do we keep records, and when does that period start?”
4. Open **Records retention policy** below the answer. Check the version and confirm both details in the passage. The seven years start when the file closes.

![Ask Ghayl with a question, an answer and a link to the policy](branding/showcase/ask-en-light.png)

*The screenshot uses a simulated response. Your local model may phrase the answer differently.*

## Optional services

Install Tesseract, Poppler's pdftoppm, FFmpeg, CMake, Make and a C++ compiler. Debian package names are `tesseract-ocr poppler-utils ffmpeg cmake make g++`. Then run the following from the application root and restart.

```sh
python3 scripts/prepare-local.py --build-whisper
```

The script verifies Arabic and English OCR data, the multilingual Whisper base model and the pinned whisper.cpp source. The CLI build is local. Review transcript text before using it as evidence. Recording translation is disabled by default. The optional [single-file importer](docs/features/cloud-import.md#import-one-cloud-document) uses temporary authorization without linking an account. See [connector limits](docs/features/connector-simulation.md).

## Restart

Stop with Ctrl+C. Keep the same source directory, database, application secrets, stored files and key ring. Set the connection string again in a new shell. Reuse existing builds only for unchanged code.

```sh
python3 scripts/run-native.py --llama-server /absolute/path/to/llama-server --no-build
```

## Upgrade and restore

For a checkout with the new flags, use `python3 scripts/run-native.py --llama-server /absolute/path/to/llama-server --check-backup ghaylai.dump` after creating the backup and preparing the new directory. It includes the local checks and verifies that `pg_restore` can read the archive catalog. Complete the isolated restore below to test the actual data. If preparation detects earlier bundled weights, `python3 scripts/prepare-local.py --skip-media --upgrade-bundled-models` preserves each recognized old file under a checksum-based name before replacement. For custom weights, use `--skip-model` and pass explicit model paths to the launcher.

1. Stop writers. Record the version, database owner, storage provider and configuration. Back up PostgreSQL with `pg_dump -Fc -f ghaylai.dump ghaylai` using your private PostgreSQL login. Verify with `pg_restore --list ghaylai.dump`. Back up local API storage under `src/Host/GhaylAI.Api/wwwroot`, the active ASP.NET Data Protection key ring, private environment file and operator settings together. Secure the originals of documents and audio separately. Protect backup hashes and encrypted copies outside the web root.
2. Test in an isolated directory and a **new empty** database first. Restore with `pg_restore --exit-on-error --no-owner -d ghaylai_restore ghaylai.dump` as its owner. Restore the matching keys, stored files and configuration. Use the restored database in the connection string. For a new version start without `--no-build` and without demo seeding. The migrator applies pending schema changes.
3. Verify sign-in, source versions, an authorized private file, denial for an unauthorized user and a second start. Switch traffic only after checking the results. To roll back, restore the previous code, database snapshot, files and keys together. Do not point old binaries at a new schema.

[Production Compose](deploy/production/README.md) has its own image, TLS, secret and storage requirements. See the documented differences before choosing that deployment.
