#!/usr/bin/env python3
"""Run Ghayl AI on loopback against an existing PostgreSQL database.

Requires .NET 11 SDK, Node with npm, Python 3, PostgreSQL 18.7, and llama-server.
Set DatabaseOptions__ConnectionString privately before running this command.
"""
from pathlib import Path
import argparse
import os
import shutil
import signal
import socket
import subprocess
import sys
import time
import urllib.request

ROOT = Path(__file__).resolve().parents[1]

PRIVATE_KEYS = {
    "DatabaseOptions__ConnectionString", "DEMO_PASSWORD", "JWT_SIGNING_KEY",
    "POSTGRES_PASSWORD", "PGPASSWORD", "HANGFIRE_PASSWORD", "JwtOptions__SigningKey",
    "Seed__DefaultAdminPassword", "Seed__DemoPassword", "HangfireOptions__Password",
}


def tool_environment(source):
    # Windows uppercases names in os.environ. Never pass differently cased
    # copies of app credentials to the frontend, model servers or version probes.
    private = {key.casefold() for key in PRIVATE_KEYS}
    return {key: value for key, value in source.items() if key.casefold() not in private}


def check_host(args, tools, dotnet, npm):
    """Probe local dependencies only, without starting services or migrating."""
    def probe(label, command, prefix=None):
        try:
            result = subprocess.run(command, cwd=ROOT, env=tools, timeout=20,
                                    stdin=subprocess.DEVNULL, stdout=subprocess.PIPE if prefix else subprocess.DEVNULL,
                                    stderr=subprocess.DEVNULL, check=True)
        except (OSError, subprocess.SubprocessError):
            raise RuntimeError(f"{label} check failed. Check installation and permissions.") from None
        if prefix and not result.stdout.strip().startswith(prefix):
            raise RuntimeError(f"{label} version does not match the project.")

    probe(".NET SDK 11", [dotnet, "--version"], b"11.")
    # Match the engine constraint of Vite in clients/dashboard/package-lock.json.
    probe("Node.js (use Node 24)", ["node", "-e",
          "const [m,n]=process.versions.node.split('.').map(Number);"
          "process.exit((m===20&&n>=19)||(m===22&&n>=12)||m>22?0:1)"])
    probe("npm", [npm, "--version"])
    probe("llama-server", [str(Path(args.llama_server).resolve()), "--version"])
    ports = [5080, 5174, 8099]
    if args.retrieval_mode != "lexical":
        ports.append(8100)
    for port in ports:
        with socket.socket() as sock:
            try:
                sock.bind(("127.0.0.1", port))
            except OSError:
                raise RuntimeError(f"Loopback port {port} unavailable. Stop the conflicting service.") from None
    if args.check_backup:
        archive = args.check_backup.resolve()
        if not archive.is_file():
            raise RuntimeError("Supply a PostgreSQL archive file for --check-backup.")
        probe("PostgreSQL archive listing (pg_restore)", ["pg_restore", "--list", str(archive)])
        print("Archive catalog readable. Test a full restore separately.")
    print("Local checks passed. Database connectivity, migrations and model inference are untested.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--llama-server", required=True, help="Path to the local llama-server executable")
    parser.add_argument("--chat-gpu-layers", type=int, choices=range(0, 100), metavar="0..99",
                        help="Explicit llama.cpp generation offload. Embeddings run on CPU to leave GPU memory for generation.")
    parser.add_argument("--model", default=str(ROOT / ".data/models/ghayl.gguf"))
    parser.add_argument("--embedding-model", default=str(ROOT / ".data/models/embedding.gguf"))
    parser.add_argument("--embedding-profile", choices=("E5", "Qwen3"), default="Qwen3")
    parser.add_argument("--embedding-dimensions", type=int)
    parser.add_argument("--embedding-tokens", type=int)
    parser.add_argument("--minimum-semantic-score", type=float)
    parser.add_argument("--reasoning-budget", type=int, default=128, help="Local thinking token budget; 0 disables thinking for compatible custom models.")
    parser.add_argument("--retrieval-mode", choices=("lexical", "semantic", "hybrid"), default="semantic")
    parser.add_argument("--seed-demo", action="store_true", help="Explicitly create synthetic demo tenants/accounts")
    parser.add_argument("--no-build", action="store_true", help="Use existing compiled API and migrator")
    parser.add_argument("--check", action="store_true", help="Check local prerequisites and ports, then exit")
    parser.add_argument("--check-backup", type=Path, metavar="ARCHIVE",
                        help="Also run pg_restore --list on a local archive. Implies --check.")
    args = parser.parse_args()
    if not 0 <= args.reasoning_budget <= 512:
        parser.error("--reasoning-budget must be between 0 and 512.")
    embedding_tokens = args.embedding_tokens or (2048 if args.embedding_profile == "Qwen3" else 512)
    embedding_dimensions = args.embedding_dimensions or (1024 if args.embedding_profile == "Qwen3" else 768)
    semantic_floor = args.minimum_semantic_score if args.minimum_semantic_score is not None else (0 if args.embedding_profile == "Qwen3" else 0.72)
    env = os.environ.copy()
    # os.environ is case-insensitive on Windows but its plain dict copy is not.
    connection = os.environ.get("DatabaseOptions__ConnectionString")
    if not connection or not connection.strip():
        parser.error("Set DatabaseOptions__ConnectionString to an existing local test PostgreSQL database.")
    private = ROOT / "deploy/local/.env"
    if not private.exists():
        parser.error("Run python scripts/prepare-local.py first to generate local secrets and the model.")
    settings = {}
    for number, line in enumerate(private.read_text(encoding="utf-8-sig").splitlines(), 1):
        if line.strip() and not line.lstrip().startswith("#"):
            key, separator, value = line.partition("=")
            if not separator or not key.strip():
                parser.error(f"Malformed local configuration at line {number}. Expected KEY=value.")
            settings[key] = value  # literal data, never shell evaluation
    for key in ("JWT_SIGNING_KEY", "DEMO_PASSWORD", "HANGFIRE_PASSWORD"):
        if not settings.get(key, "").strip():
            parser.error(f"Missing {key} in local configuration")
    dotnet, npm = shutil.which("dotnet"), shutil.which("npm")
    if not dotnet or not npm:
        parser.error("Install .NET SDK 11.0.100 or a compatible patch, and Node/npm.")
    if not Path(args.llama_server).is_file() or not os.access(args.llama_server, os.X_OK):
        parser.error("Supply a local executable with --llama-server.")
    models = [args.model] if args.retrieval_mode == "lexical" else [args.model, args.embedding_model]
    for model in models:
        if not Path(model).is_file():
            parser.error("Missing local model. Run prepare-local.py or supply the required model paths.")
        with Path(model).open("rb") as stream:
            if stream.read(4) != b"GGUF":
                parser.error("Expected a GGUF model. Verify the model downloads before starting.")
    if args.no_build:
        for host in ("GhaylAI.Api", "GhaylAI.DbMigrator"):
            if not (ROOT / f"src/Host/{host}/bin/Debug/net11.0/{host}.dll").is_file():
                parser.error(f"Missing {host} build. Run without --no-build.")
    tool_env = tool_environment(os.environ)
    if args.check or args.check_backup:
        check_host(args, tool_env, dotnet, npm)
        return
    env.update({
        "DOTNET_ENVIRONMENT": "Development", "ASPNETCORE_ENVIRONMENT": "Development",
        "DOTNET_CLI_TELEMETRY_OPTOUT": "true", "DOTNET_CLI_USE_MSBUILD_SERVER": "0",
        "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "true", "AWS_EC2_METADATA_DISABLED": "true",
        "ASPNETCORE_URLS": "http://127.0.0.1:5080", "CachingOptions__Redis": "",
        "JwtOptions__SigningKey": settings["JWT_SIGNING_KEY"],
        "Seed__DefaultAdminPassword": settings["DEMO_PASSWORD"],
        "Seed__DemoPassword": settings["DEMO_PASSWORD"],
        "HangfireOptions__Username": "admin", "HangfireOptions__Password": settings["HANGFIRE_PASSWORD"],
        "TenantLifecycle__EnforceExpiration": "false",
        "Knowledge__Generation__Endpoint": "http://127.0.0.1:8099/v1",
        "Knowledge__Generation__Model": "ghayl-local",
        "Knowledge__Retrieval__Mode": args.retrieval_mode,
        "Knowledge__Retrieval__MinimumSemanticScore": str(semantic_floor),
        "Knowledge__Embedding__Endpoint": "http://127.0.0.1:8100/v1",
        "Knowledge__Embedding__Model": "ghayl-embed",
        "Knowledge__Embedding__Profile": args.embedding_profile,
        "Knowledge__Embedding__Dimensions": str(embedding_dimensions),
        "Knowledge__Embedding__MaxInputTokens": str(embedding_tokens),
        "VITE_API_BASE_URL": "http://127.0.0.1:5080",
        "CorsOptions__AllowAll": "false",
        "FrontendOptions__DefaultOrigin": "http://localhost:5174",
        "MailOptions__Smtp__Host": "127.0.0.1", "MailOptions__Smtp__Port": "1025",
        "MailOptions__Smtp__Security": "None",
    })
    # Operators can override each optional local service without changing source files.
    media_root = ROOT / ".data/meetings"
    whisper_cli = media_root / "whisper.cpp-96ec4d9823e9d0211944172da35f9f29134af990/build/bin/whisper-cli"
    defaults = {
        "DOTNET_PROCESSOR_COUNT": "2",
        "Knowledge__Ocr__Enabled": "true",
        "Knowledge__Ocr__TessdataDirectory": str(ROOT / ".data/ocr/tessdata"),
        "Knowledge__Meetings__Enabled": "true",
        "Knowledge__Meetings__WhisperCliPath": str(whisper_cli),
        "Knowledge__Meetings__ModelPath": str(media_root / "ggml-base.bin"),
        "Knowledge__Meetings__FfmpegPath": shutil.which("ffmpeg") or "ffmpeg",
    }
    for key, value in defaults.items():
        if key not in os.environ:
            env[key] = value

    # Only the API and migrator need database credentials and generated application secrets.
    if os.name == "nt":
        # Avoid duplicate .NET options if a user supplied a differently cased key.
        env = {key.upper(): value for key, value in env.items()}
    tool_env["VITE_API_BASE_URL"] = env["VITE_API_BASE_URL"]

    def execute(command, cwd=ROOT, *, app=False):
        subprocess.run(command, cwd=cwd, env=env if app else tool_env, check=True)

    if not args.no_build:
        for host in ("GhaylAI.Api", "GhaylAI.DbMigrator"):
            project = f"src/Host/{host}/{host}.csproj"
            execute([dotnet, "restore", project, "--locked-mode", "--configfile", "NuGet.Config", "--disable-build-servers", "-m:1"])
            execute([dotnet, "build", project, "--no-restore", "--disable-build-servers", "-m:1", "-p:UseSharedCompilation=false"])
    if not (ROOT / "clients/dashboard/node_modules").exists():
        execute([npm, "ci"], ROOT / "clients/dashboard")
    migrator = ROOT / "src/Host/GhaylAI.DbMigrator/bin/Debug/net11.0/GhaylAI.DbMigrator.dll"
    command = [dotnet, str(migrator)] + (["seed-demo"] if args.seed_demo else ["apply", "--seed"])
    execute(command, app=True)

    processes = []
    logs = []
    data = ROOT / ".data/logs"
    data.mkdir(mode=0o700, parents=True, exist_ok=True)

    def launch(name, command, cwd=ROOT):
        stream = (data / f"{name}.log").open("w", encoding="utf-8")
        logs.append(stream)
        process = subprocess.Popen(command, cwd=cwd, env=env if name == "api" else tool_env, stdout=stream, stderr=subprocess.STDOUT,
                                   start_new_session=os.name != "nt")
        processes.append(process)
        return process

    def ready(url, process, seconds=120):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            if process.poll() is not None:
                raise RuntimeError("A service stopped; inspect .data/logs locally.")
            try:
                with urllib.request.urlopen(url, timeout=2) as response:
                    if response.status == 200:
                        return
            except (OSError, ValueError):
                pass
            time.sleep(0.5)
        raise TimeoutError(f"Service did not become ready: {url}")

    try:
        placement = [] if args.chat_gpu_layers is None else ["-ngl", str(args.chat_gpu_layers)]
        model = launch("model", [str(Path(args.llama_server).resolve()), "-m", str(Path(args.model).resolve()),
            "--host", "127.0.0.1", "--port", "8099", "--alias", "ghayl-local", "-c", "8192", "-t", "4",
            "-np", "1", "--cache-ram", "0", "--cache-type-k", "q8_0", "--cache-type-v", "q8_0",
            "--flash-attn", "on", "--no-webui", "--chat-template-kwargs",
            '{"enable_thinking":true}' if args.reasoning_budget else '{"enable_thinking":false}',
            "--reasoning", "on" if args.reasoning_budget else "off", "--reasoning-budget", str(args.reasoning_budget),
            "--reasoning-format", "deepseek", *placement])
        ready("http://127.0.0.1:8099/health", model)
        if args.retrieval_mode != "lexical":
            embedding = launch("embedding", [str(Path(args.llama_server).resolve()), "-m", str(Path(args.embedding_model).resolve()),
                "--host", "127.0.0.1", "--port", "8100", "-ngl", "0", "--alias", "ghayl-embed", "--embedding", "--pooling",
                # llama.cpp requires one free context token beyond the input window.
                "last" if args.embedding_profile == "Qwen3" else "mean", "-c", str(embedding_tokens + 1),
                "-b", str(embedding_tokens), "-ub", str(embedding_tokens), "-t", "2", "-np", "1", "--cache-ram", "0", "--no-webui"])
            ready("http://127.0.0.1:8100/health", embedding)
        api = launch("api", [dotnet, str(ROOT / "src/Host/GhaylAI.Api/bin/Debug/net11.0/GhaylAI.Api.dll")], ROOT / "src/Host/GhaylAI.Api")
        ready("http://127.0.0.1:5080/health/live", api)
        frontend = launch("dashboard", [npm, "run", "dev", "--", "--host", "127.0.0.1", "--strictPort"], ROOT / "clients/dashboard")
        ready("http://127.0.0.1:5174", frontend)
        print("Ghayl AI: http://localhost:5174 — Ctrl+C stops this launcher.", flush=True)
        account = "acme / admin@acme.com" if args.seed_demo else "root / admin@root.com"
        print(f"First setup: {account}. Use the private DEMO_PASSWORD only for the initial sign-in.", flush=True)
        print("Check Model & services for OCR and meeting tool availability.", flush=True)
        print("Native mail workflows need a local SMTP catcher on port 1025. No real mail is configured.", flush=True)
        while all(process.poll() is None for process in processes):
            time.sleep(1)
        raise RuntimeError("A service stopped. Inspect .data/logs locally.")
    except KeyboardInterrupt:
        print("Stopping local services.")
    finally:
        for process in reversed(processes):
            try:
                if os.name != "nt":
                    os.killpg(process.pid, signal.SIGTERM)
                elif process.poll() is None:
                    process.terminate()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    if os.name != "nt":
                        os.killpg(process.pid, signal.SIGKILL)
                    else:
                        process.kill()
            except ProcessLookupError:
                pass
        for stream in logs:
            stream.close()


if __name__ == "__main__":
    try:
        main()
    except (OSError, RuntimeError, subprocess.CalledProcessError) as error:
        print(f"Startup failed: {error}", file=sys.stderr)
        sys.exit(1)
