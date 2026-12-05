#!/usr/bin/env python3
"""Run the native acceptance suite with isolated local services in one process tree.

This creates only synthetic data in .data/acceptance/pgdata. It requires compiled
API/migrator binaries and explicitly supplied PostgreSQL/llama.cpp/model paths.
All ports bind to loopback. No external model or mail provider is configured.
"""
from __future__ import annotations

import argparse
import hashlib
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import secrets
import shutil
import signal
import subprocess
import sys
import time
import urllib.request

ROOT = Path(__file__).resolve().parents[1]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--postgres-bin', required=True)
    parser.add_argument('--llama-server', required=True)
    parser.add_argument('--chat-model', required=True)
    parser.add_argument('--embedding-model', required=True)
    parser.add_argument('--embedding-dimensions', type=int, default=768)
    parser.add_argument('--generation', choices=['off', 'smoke', 'full'], default='full')
    parser.add_argument('--retrieval-mode', choices=['lexical', 'semantic', 'hybrid'], default='semantic')
    parser.add_argument('--with-ui', action='store_true')
    parser.add_argument('--fresh-database', action='store_true',
                        help='Initialize an isolated database inside this run directory; useful after an interrupted run.')
    parser.add_argument('--skip-evaluation', action='store_true')
    parser.add_argument('--with-features', action='store_true', help='Exercise real OCR, recording ingestion and configured-folder/workflow APIs.')
    parser.add_argument('--feature-generation', action='store_true', help='Also exercise the local answer model through meeting and workflow tasks.')
    media = ROOT / '.data/meetings'
    whisper_source = media / 'whisper.cpp-96ec4d9823e9d0211944172da35f9f29134af990'
    parser.add_argument('--whisper-cli', default=str(whisper_source / 'build/bin/whisper-cli'))
    parser.add_argument('--whisper-model', default=str(media / 'ggml-base.bin'))
    parser.add_argument('--meeting-fixture', default=str(whisper_source / 'samples/jfk.wav'))
    parser.add_argument('--tessdata-directory', default=str(ROOT / '.data/ocr/tessdata'))
    parser.add_argument('--output', default=str(ROOT / 'validation/native-acceptance.json'))
    args = parser.parse_args()
    if args.feature_generation and not args.with_features:
        parser.error('--feature-generation requires --with-features.')
    needs_generation = args.with_ui or args.feature_generation or (not args.skip_evaluation and args.generation != 'off')
    if os.environ.get('GHAYL_AI_TEST_ALLOW_MUTATIONS') != '1':
        parser.error('Set GHAYL_AI_TEST_ALLOW_MUTATIONS=1 to create local synthetic acceptance data.')
    dotnet, npm = shutil.which('dotnet'), shutil.which('npm')
    if not dotnet or (args.with_ui and not npm):
        parser.error('The configured .NET SDK and (for UI tests) npm must be on PATH.')
    pg = Path(args.postgres_bin).resolve()
    for item in [pg/'initdb', pg/'postgres', pg/'psql', pg/'pg_isready',
                 Path(args.llama_server), Path(args.chat_model), Path(args.embedding_model)]:
        if not item.is_file():
            parser.error(f'Required local file is missing: {item}')
    if args.with_features:
        for item in [Path(args.whisper_cli), Path(args.whisper_model), Path(args.meeting_fixture),
                     Path(args.tessdata_directory) / 'ara.traineddata', Path(args.tessdata_directory) / 'eng.traineddata']:
            if not item.is_file():
                parser.error(f'Required local feature artifact is missing: {item}')

    state = ROOT / '.data/acceptance'
    state.mkdir(parents=True, exist_ok=True)
    state.chmod(0o700)
    private = state/'private.json'
    if not private.exists():
        credentials = {'database': secrets.token_hex(24), 'jwt': secrets.token_hex(48),
                       'demo': 'Ghayl!'+secrets.token_hex(20)+'9a', 'jobs': secrets.token_hex(24)}
        with os.fdopen(os.open(private, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600), 'w') as stream:
            json.dump(credentials, stream)
    credentials = json.loads(private.read_text())
    logs = state / datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S')
    logs.mkdir(parents=True, exist_ok=True)
    env = os.environ.copy()
    env.update({
        'DOTNET_ENVIRONMENT':'Development', 'ASPNETCORE_ENVIRONMENT':'Development',
        'DOTNET_CLI_TELEMETRY_OPTOUT':'true', 'DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE':'true',
        'DOTNET_CLI_USE_MSBUILD_SERVER':'0', 'MSBUILDDISABLENODEREUSE':'1',
        'DOTNET_PROCESSOR_COUNT':'2',
        'AWS_EC2_METADATA_DISABLED':'true', 'AZURE_TOKEN_CREDENTIALS':'EnvironmentCredential',
        'ASPNETCORE_URLS':'http://127.0.0.1:5080',
        'DatabaseOptions__ConnectionString':f"Host=127.0.0.1;Port=55433;Database=ghaylai;Username=ghaylai;Password={credentials['database']};GSS Encryption Mode=Disable",
        'PGPASSWORD':credentials['database'], 'JwtOptions__SigningKey':credentials['jwt'],
        'Seed__DefaultAdminPassword':credentials['demo'], 'Seed__DemoPassword':credentials['demo'],
        'HangfireOptions__Username':'admin', 'HangfireOptions__Password':credentials['jobs'],
        'CachingOptions__Redis':'', 'TenantLifecycle__EnforceExpiration':'false',
        'Knowledge__Generation__Endpoint':'http://127.0.0.1:8099/v1', 'Knowledge__Generation__Model':'ghayl-local',
        'Knowledge__Retrieval__Mode':args.retrieval_mode,
        'Knowledge__Embedding__Endpoint':'http://127.0.0.1:8100/v1', 'Knowledge__Embedding__Model':'ghayl-embed',
        'Knowledge__Embedding__Dimensions':str(args.embedding_dimensions),
        'GHAYL_AI_TEST_CHAT_CONTEXT_TOKENS':'8192', 'GHAYL_AI_TEST_KV_CACHE_TYPE':'q8_0',
        'GHAYL_AI_TEST_FLASH_ATTENTION':'on', 'GHAYL_AI_TEST_PROMPT_CACHE_RAM_MIB':'0',
        'FrontendOptions__DefaultOrigin':'http://localhost:5174',
        'CorsOptions__AllowAll':'false', 'CorsOptions__AllowedOrigins__0':'http://localhost:5174',
        'MailOptions__Smtp__Host':'127.0.0.1', 'MailOptions__Smtp__Port':'1025',
        'MailOptions__Smtp__Security':'None', 'MailOptions__From':'noreply@example.invalid',
        'OpenTelemetryOptions__Exporter__Otlp__Enabled':'false',
        'Logging__LogLevel__Microsoft.EntityFrameworkCore':'Warning',
        'Serilog__MinimumLevel__Default':'Warning',
        'GHAYL_AI_TEST_ADMIN_PASSWORD':credentials['demo'], 'VITE_API_BASE_URL':'http://127.0.0.1:5080',
        'GHAYL_AI_E2E_EMAIL':'admin@acme.com', 'GHAYL_AI_E2E_PASSWORD':credentials['demo'],
        'GHAYL_AI_E2E_TENANT':'acme', 'GHAYL_AI_E2E_START_VITE':'true',
    })
    if args.with_features:
        source_directory = logs / 'approved-source'
        source_directory.mkdir(mode=0o700)
        env.update({
            'Knowledge__Ocr__Enabled':'true',
            'Knowledge__Ocr__TessdataDirectory':str(Path(args.tessdata_directory).resolve()),
            'Knowledge__Meetings__Enabled':'true',
            'Knowledge__Meetings__WhisperCliPath':str(Path(args.whisper_cli).resolve()),
            'Knowledge__Meetings__ModelPath':str(Path(args.whisper_model).resolve()),
            'Knowledge__Meetings__FfmpegPath':shutil.which('ffmpeg') or '',
            'Automation__AllowedRoots__0':str(source_directory.resolve()),
            'Automation__LocalSources__0__Id':'acceptance-source',
            'Automation__LocalSources__0__Label':'Synthetic acceptance folder',
            'Automation__LocalSources__0__Path':str(source_directory.resolve()),
            'Automation__LocalSources__0__TenantIds__0':env.get('GHAYL_AI_TEST_TENANT_A', 'acme'),
            'GHAYL_AUTOMATION_TEST_SOURCE_DIRECTORY':str(source_directory.resolve()),
        })
    for name, supplied_path in [('CHAT', args.chat_model), ('EMBEDDING', args.embedding_model)]:
        artifact = Path(supplied_path)
        env[f'GHAYL_AI_TEST_{name}_ARTIFACT'] = artifact.name
        with artifact.open('rb') as stream:
            env[f'GHAYL_AI_TEST_{name}_SHA256'] = hashlib.file_digest(stream, 'sha256').hexdigest()
    processes, streams = [], []

    def redact(text: str) -> str:
        for secret in credentials.values():
            text = text.replace(secret, '[redacted]')
        return text

    def execute(name, command, cwd=ROOT, timeout=300):
        print('STEP: '+name, flush=True)
        with (logs/(name+'.log')).open('w') as stream:
            result = subprocess.run(command, cwd=cwd, env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=timeout)
        if result.returncode:
            print(redact((logs/(name+'.log')).read_text(errors='replace')[-10000:]), flush=True)
            raise RuntimeError(f'{name} failed with exit code {result.returncode}')

    def launch(name, command, cwd=ROOT):
        stream = (logs/(name+'.log')).open('w')
        streams.append(stream)
        process = subprocess.Popen(command, cwd=cwd, env=env, stdout=stream, stderr=subprocess.STDOUT,
                                   start_new_session=True)
        processes.append((name, process))
        return process

    def ready(url, process, seconds=120):
        deadline = time.monotonic()+seconds
        while time.monotonic()<deadline:
            if process.poll() is not None:
                raise RuntimeError('A local service stopped during startup.')
            try:
                with urllib.request.urlopen(url, timeout=2) as response:
                    if response.status == 200:
                        return
            except (OSError, ValueError):
                pass
            time.sleep(0.3)
        raise TimeoutError('Local service readiness timed out: '+url)

    try:
        data = logs/'pgdata' if args.fresh_database else state/'pgdata'
        if not (data/'PG_VERSION').exists():
            password_file = state/'database-password'
            with os.fdopen(os.open(password_file, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600), 'w') as stream:
                stream.write(credentials['database']+'\n')
            execute('initdb', [str(pg/'initdb'), '-D', str(data), '-U', 'ghaylai', '--pwfile='+str(password_file),
                               '--auth-host=scram-sha-256', '--auth-local=scram-sha-256', '--encoding=UTF8', '--locale=C.UTF-8'])
            password_file.unlink()
        postgres = launch('postgres', [str(pg/'postgres'), '-D', str(data), '-h', '127.0.0.1', '-p', '55433', '-k', ''])
        for _ in range(120):
            check = subprocess.run([str(pg/'pg_isready'), '-h', '127.0.0.1', '-p', '55433'], stdout=subprocess.DEVNULL,
                                   stderr=subprocess.DEVNULL)
            if check.returncode == 0:
                break
            if postgres.poll() is not None:
                raise RuntimeError('Test PostgreSQL stopped.')
            time.sleep(0.25)
        else:
            raise TimeoutError('Test PostgreSQL readiness timed out.')
        psql = [str(pg/'psql'), '-h', '127.0.0.1', '-p', '55433', '-U', 'ghaylai', '-d', 'postgres', '-v', 'ON_ERROR_STOP=1']
        exists = subprocess.run(psql+['-tAc', "SELECT 1 FROM pg_database WHERE datname='ghaylai'"], env=env,
                                check=True, capture_output=True, text=True)
        fresh_database = exists.stdout.strip() != '1'
        if fresh_database:
            execute('create-database', psql+['-c', 'CREATE DATABASE ghaylai'])

        migrator = ROOT/'src/Host/GhaylAI.DbMigrator/bin/Debug/net11.0/GhaylAI.DbMigrator.dll'
        execute('migrate-and-seed', [dotnet, str(migrator), 'seed-demo'])
        # Apply twice to verify idempotency; report whether this run used a fresh database.
        execute('migrate-repeat', [dotnet, str(migrator), 'apply'])
        migration_scope = 'fresh database migration' if fresh_database else 'existing database migration'
        print(f'PASS: {migration_scope}, seed, and repeated migration', flush=True)

        if needs_generation:
            model = launch('model', [args.llama_server, '-m', args.chat_model, '--host', '127.0.0.1', '--port', '8099',
                '--alias', 'ghayl-local', '-c', '8192', '-t', '4', '-np', '1', '--cache-ram', '0',
                '--cache-type-k', 'q8_0', '--cache-type-v', 'q8_0', '--flash-attn', 'on', '--no-webui',
                '--chat-template-kwargs', '{"enable_thinking":false}'])
            ready('http://127.0.0.1:8099/health', model)
        embedding = launch('embedding', [args.llama_server, '-m', args.embedding_model, '--host', '127.0.0.1',
            '--port', '8100', '--alias', 'ghayl-embed', '--embedding', '--pooling', 'mean', '-c', '512',
            '-b', '512', '-ub', '512', '-t', '2', '-np', '1', '--no-webui'])
        ready('http://127.0.0.1:8100/health', embedding)
        api = launch('api', [dotnet, str(ROOT/'src/Host/GhaylAI.Api/bin/Debug/net11.0/GhaylAI.Api.dll')],
                     ROOT/'src/Host/GhaylAI.Api')
        ready('http://127.0.0.1:5080/health/live', api)
        print('PASS: PostgreSQL, local embeddings and API are ready; chat service ' +
              ('ready' if needs_generation else 'not started because no selected check requires generation'), flush=True)

        codes = []
        if args.with_features:
            execute('ocr-api', [sys.executable, str(ROOT / 'validation/ocr_api_acceptance.py')], timeout=300)
            # Acquire the ephemeral test token in memory; do not put it in an argument or report.
            from knowledge_api_acceptance import Client
            tenant = env.get('GHAYL_AI_TEST_TENANT_A', 'acme')
            test_client = Client('http://127.0.0.1:5080', tenant).login(
                env.get('GHAYL_AI_TEST_ADMIN_EMAIL_A', f'admin@{tenant}.com'), credentials['demo'])
            env['GHAYL_MEETING_TEST_TOKEN'] = test_client.token
            env['GHAYL_MEETING_TEST_TENANT'] = tenant
            try:
                meeting_command = [sys.executable, str(ROOT / 'validation/meeting_api_acceptance.py'), '--fixture', args.meeting_fixture]
                if args.feature_generation:
                    meeting_command.append('--exercise-assistant')
                execute('meeting-api', meeting_command, timeout=1500)
            finally:
                env.pop('GHAYL_MEETING_TEST_TOKEN', None)
            automation_command = [sys.executable, str(ROOT / 'validation/automation_api_acceptance.py')]
            if args.feature_generation:
                automation_command.append('--with-generation')
            execute('automation-api', automation_command, timeout=900)
        if not args.skip_evaluation:
            result = subprocess.run([sys.executable, str(ROOT/'validation/knowledge_api_acceptance.py'),
                '--generation', args.generation, '--retrieval-mode', args.retrieval_mode,
                '--compare-retrieval', '--output', args.output], env=env, cwd=ROOT)
            codes.append(result.returncode)
        if args.with_ui:
            print('STEP: real browser integration test', flush=True)
            result = subprocess.run([npm, 'run', 'test:live'], env=env, cwd=ROOT/'clients/dashboard', timeout=900)
            codes.append(result.returncode)
        return max(codes, default=0)
    except (OSError, RuntimeError, subprocess.SubprocessError) as error:
        print('FAILED: '+redact(str(error)), file=sys.stderr, flush=True)
        for name, process in processes:
            if process.poll() is not None:
                print(name+': '+redact((logs/(name+'.log')).read_text(errors='replace')[-7000:]), file=sys.stderr)
        return 1
    finally:
        for _, process in reversed(processes):
            if process.poll() is None:
                os.killpg(process.pid, signal.SIGTERM)
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    os.killpg(process.pid, signal.SIGKILL)
                    process.wait()
        for stream in streams:
            stream.close()
        print('Stopped local test services. Private logs: '+str(logs), flush=True)


if __name__ == '__main__':
    sys.exit(main())
