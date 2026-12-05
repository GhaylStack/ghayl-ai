#!/usr/bin/env python3
"""Exercise Automation against a disposable local API and an approved empty folder.

The runner must configure sourceId=acceptance-source for tenant A and expose the
same empty folder through GHAYL_AUTOMATION_TEST_SOURCE_DIRECTORY. Only uniquely
named files and API entities created by this invocation are modified or removed.
Generation is opt-in with --with-generation; lexical retrieval needs no model.
Passwords are accepted only through environment variables and are never logged.
"""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import secrets
import stat
import sys
import time
from urllib.parse import urlparse
import uuid

from knowledge_api_acceptance import ApiError, Client, IDENTITY, KNOWLEDGE

ROOT = Path(__file__).resolve().parent.parent
AUTOMATION = '/api/v1/automation'
SOURCE_ID = 'acceptance-source'


class CheckFailed(Exception):
    """An already recorded assertion failed; stop dependent fixture operations."""


class AutomationHarness:
    def __init__(self, args):
        self.args = args
        self.run_id = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S') + '-' + secrets.token_hex(4)
        self.started_at = datetime.now(timezone.utc).isoformat()
        self.checks = []
        self.cleanup_errors = []
        self.created_entities = []
        self.created_files = {}
        self.conversation_ids = []
        self.phases = {name: 'NOT_RUN' for name in (
            'setup', 'connector_import_and_idempotence', 'workflow_crud_and_retrieval',
            'tenant_and_owner_isolation', 'generation_and_message_history',
            'source_version_and_access_revocation', 'missing_source_and_deletion')}
        self.model_status = None
        self.generation = {'requested': args.with_generation, 'workflow_requests': 0,
                           'completed_answer_steps': 0, 'evidence': None,
                           'status': 'NOT_RUN' if args.with_generation else 'NOT_REQUESTED'}

    def check(self, name, condition, **details):
        outcome = 'PASS' if condition else 'FAIL'
        self.checks.append({'name': name, 'status': outcome, **details})
        print(f'{outcome}: {name}', flush=True)
        if not condition:
            raise CheckFailed(name)

    def phase(self, name, action):
        self.phases[name] = 'RUNNING'
        started = time.monotonic()
        try:
            action()
        except Exception:
            self.phases[name] = 'FAIL'
            raise
        self.phases[name] = 'PASS'
        print(f'PHASE: {name}: {time.monotonic() - started:.2f}s', flush=True)

    def remember(self, client, path):
        self.created_entities.append((client, path))

    def remove_entity(self, client, path):
        client.request('DELETE', path, expected=(200, 204, 404))
        self.created_entities.remove((client, path))

    def prepare_source_directory(self):
        configured = os.environ.get('GHAYL_AUTOMATION_TEST_SOURCE_DIRECTORY')
        if not configured:
            raise ValueError('GHAYL_AUTOMATION_TEST_SOURCE_DIRECTORY is required.')
        directory = Path(configured)
        if not directory.is_absolute() or not directory.is_dir():
            raise ValueError('The test source must be an existing absolute directory.')
        for part in [directory, *directory.parents]:
            if part.is_symlink():
                raise ValueError('The test source and its ancestors must not be symbolic links.')
        if any(directory.iterdir()):
            raise ValueError('The test source must be empty and dedicated to this invocation.')
        self.directory = directory
        self.filename = f'automation-{self.run_id}.txt'
        self.source_file = directory / self.filename
        self.marker_v1 = 'AUTO-' + secrets.token_hex(8) + '-V1'
        self.marker_v2 = 'AUTO-' + secrets.token_hex(8) + '-V2'
        self.text_v1 = ('Automation acceptance retention policy.\n'
                        f'The approval code is {self.marker_v1}.\n'
                        'The retention period is seven working days.\n')
        self.text_v2 = ('Automation acceptance retention policy.\n'
                        f'The approval code is {self.marker_v2}.\n'
                        'The retention period is nine working days.\n')

    def write_source(self, text):
        path = self.source_file
        flags = os.O_WRONLY | getattr(os, 'O_NOFOLLOW', 0)
        creating = path not in self.created_files
        if creating:
            flags |= os.O_CREAT | os.O_EXCL
        descriptor = os.open(path, flags, 0o600)
        with os.fdopen(descriptor, 'wb') as output:
            current = os.fstat(output.fileno())
            identity = (current.st_dev, current.st_ino)
            if not stat.S_ISREG(current.st_mode):
                raise ValueError('The synthetic source file is no longer a regular file.')
            if creating:
                self.created_files[path] = identity
            elif identity != self.created_files[path]:
                raise ValueError('The synthetic source file was replaced outside this test.')
            output.truncate(0)
            output.write(text.encode('utf-8'))

    def remove_file(self, path):
        try:
            current = path.lstat()
        except FileNotFoundError:
            self.created_files.pop(path, None)
            return
        if not stat.S_ISREG(current.st_mode) or (current.st_dev, current.st_ino) != self.created_files[path]:
            raise ValueError('Refused to remove a file no longer owned by this test invocation.')
        path.unlink()
        del self.created_files[path]

    def setup(self):
        self.prepare_source_directory()
        password = os.environ.get('GHAYL_AI_TEST_ADMIN_PASSWORD')
        if not password:
            raise ValueError('GHAYL_AI_TEST_ADMIN_PASSWORD is required; no password argument is accepted.')
        tenant_a = os.environ.get('GHAYL_AI_TEST_TENANT_A', 'acme')
        tenant_b = os.environ.get('GHAYL_AI_TEST_TENANT_B', 'globex')
        if tenant_a == tenant_b:
            raise ValueError('Two different tenants are required for the isolation checks.')
        self.admin = Client(self.args.base_url, tenant_a, timeout=self.args.timeout).login(
            os.environ.get('GHAYL_AI_TEST_ADMIN_EMAIL_A', f'admin@{tenant_a}.com'),
            os.environ.get('GHAYL_AI_TEST_ADMIN_PASSWORD_A', password))
        self.foreign = Client(self.args.base_url, tenant_b, timeout=self.args.timeout).login(
            os.environ.get('GHAYL_AI_TEST_ADMIN_EMAIL_B', f'admin@{tenant_b}.com'),
            os.environ.get('GHAYL_AI_TEST_ADMIN_PASSWORD_B', password))
        anonymous = Client(self.args.base_url, tenant_a, timeout=self.args.timeout)
        anonymous.request('GET', AUTOMATION + '/workflows', expected=(401, 403))
        self.check('Unauthenticated Automation access is denied', True)
        _, sources = self.admin.request('GET', AUTOMATION + '/sources')
        approved = [source for source in sources if source.get('id') == SOURCE_ID]
        self.check('The configured acceptance source is exposed by ID and label only',
                   len(approved) == 1 and set(approved[0]) == {'id', 'label'})
        username = 'gaiauto' + secrets.token_hex(7)
        reader_password = 'Qa7!' + secrets.token_urlsafe(24)
        email = username + '@example.invalid'
        _, user = self.admin.request('POST', IDENTITY + '/register', {
            'firstName': 'Synthetic', 'lastName': 'Automation', 'email': email,
            'userName': username, 'password': reader_password, 'confirmPassword': reader_password,
        }, expected=(201,), headers={'Idempotency-Key': str(uuid.uuid4())})
        self.reader_id = user['userId']
        self.remember(self.admin, IDENTITY + '/users/' + self.reader_id)
        self.admin.request('POST', IDENTITY + f'/users/{self.reader_id}/confirm-email', expected=(204,))
        self.reader = Client(self.args.base_url, tenant_a, timeout=self.args.timeout).login(email, reader_password)
        _, permissions = self.reader.request('GET', IDENTITY + '/permissions')
        needed = {'Permissions.Automation.Read', 'Permissions.Automation.Manage',
                  'Permissions.Automation.Execute', 'Permissions.Knowledge.Read', 'Permissions.Knowledge.Ask'}
        self.check('A newly seeded basic user has workflow permissions without connector administration',
                   needed.issubset(set(permissions)) and 'Permissions.Automation.Connectors' not in permissions)
        _, self.collection = self.admin.request('POST', KNOWLEDGE + '/collections', {
            'name': 'Automation QA ' + self.run_id,
            'description': 'Disposable synthetic acceptance fixture.',
            'visibility': 'private', 'allowedUserIds': [self.reader_id],
        })
        self.cid = self.collection['id']
        self.remember(self.admin, KNOWLEDGE + '/collections/' + self.cid)
        self.write_source(self.text_v1)

    def documents(self):
        return self.admin.request('GET', KNOWLEDGE + f'/collections/{self.cid}/documents')[1]

    def sync(self):
        _, result = self.admin.request('POST', AUTOMATION + f'/connectors/{self.connector_id}/sync')
        self.check('Manual sync completed: ' + result['id'], result.get('status') == 'completed',
                   sync_status=result.get('status'), error_code=result.get('errorCode'))
        self.sync_ids.append(result['id'])
        return result

    def connector_import_and_idempotence(self):
        body = {'name': 'Acceptance connector ' + self.run_id, 'sourceId': SOURCE_ID, 'collectionId': self.cid}
        _, connector = self.admin.request('POST', AUTOMATION + '/connectors', body)
        self.connector_id = connector['id']
        self.remember(self.admin, AUTOMATION + '/connectors/' + self.connector_id)
        self.sync_ids = []
        self.check('Connector binds only the approved source and owned collection',
                   connector['sourceId'] == SOURCE_ID and connector['collectionId'] == self.cid)
        self.admin.request('POST', AUTOMATION + '/connectors', body, expected=(409,))
        self.check('Duplicate source and destination bindings are rejected', True)
        self.admin.request('POST', AUTOMATION + '/connectors',
                           {**body, 'sourceId': '../not-configured'}, expected=(400, 422))
        self.check('An arbitrary path cannot be used as a source ID', True)
        first = self.sync()
        documents = self.documents()
        self.check('The first sync imports exactly one document', first['imported'] == 1 and
                   first['updated'] == first['unchanged'] == first['missing'] == 0 and len(documents) == 1)
        self.document = documents[0]
        self.did = self.document['id']
        _, detail = self.admin.request('GET', KNOWLEDGE + '/documents/' + self.did)
        self.check('Version one contains the exact synthetic source', self.document['version'] == 1 and
                   self.marker_v1 in '\n'.join(section['text'] for section in detail['sections']))
        second = self.sync()
        unchanged = self.documents()
        self.check('An unchanged sync keeps the same document ID and version', second['unchanged'] == 1 and
                   second['imported'] == second['updated'] == second['missing'] == 0 and
                   len(unchanged) == 1 and unchanged[0]['id'] == self.did and unchanged[0]['version'] == 1)
        _, syncs = self.admin.request('GET', AUTOMATION + f'/connectors/{self.connector_id}/syncs')
        self.check('Sync history contains the two real completed executions',
                   set(self.sync_ids).issubset({item['id'] for item in syncs}) and
                   all(item['status'] == 'completed' for item in syncs))
        _, connectors = self.admin.request('GET', AUTOMATION + '/connectors')
        current = next(item for item in connectors if item['id'] == self.connector_id)
        _, renamed = self.admin.request('PUT', AUTOMATION + '/connectors/' + self.connector_id,
                                         {**body, 'name': body['name'] + ' renamed', 'revision': current['revision']})
        self.check('Connector rename preserves immutable scope and advances its revision',
                   renamed['sourceId'] == SOURCE_ID and renamed['collectionId'] == self.cid and
                   renamed['revision'] == current['revision'] + 1)
        self.admin.request('PUT', AUTOMATION + '/connectors/' + self.connector_id,
                           {**body, 'revision': current['revision']}, expected=(409,))
        self.check('A stale connector revision is rejected', True)

    def retrieve_step(self):
        return {'name': 'Find retention rule', 'task': 'retrieve',
                'prompt': 'automation acceptance retention policy approval code',
                'collectionId': self.cid, 'documentId': None, 'usePreviousDocument': False,
                'language': 'en', 'retrievalMode': 'lexical'}

    def create_workflow(self, client, name, steps):
        _, workflow = client.request('POST', AUTOMATION + '/workflows', {'name': name, 'steps': steps})
        self.remember(client, AUTOMATION + '/workflows/' + workflow['id'])
        return workflow

    def execute(self, client, workflow):
        return client.request('POST', AUTOMATION + f'/workflows/{workflow["id"]}/runs')[1]

    def assert_retrieved(self, name, run, version, marker):
        steps = run.get('steps', [])
        citations = steps[0].get('citations', []) if steps else []
        self.check(name, run.get('status') == 'completed' and len(steps) == 1 and
                   steps[0].get('status') == 'completed' and not steps[0].get('accessRevoked') and
                   bool(citations) and all(source['documentId'] == self.did and source['documentVersion'] == version for source in citations) and
                   marker in ' '.join(source['quote'] for source in citations))

    def workflow_crud_and_retrieval(self):
        self.workflow = self.create_workflow(self.admin, 'Owner workflow ' + self.run_id, [self.retrieve_step()])
        original_revision = self.workflow['revision']
        request = {'name': self.workflow['name'] + ' revised', 'steps': self.workflow['steps'], 'revision': original_revision}
        _, self.workflow = self.admin.request('PUT', AUTOMATION + '/workflows/' + self.workflow['id'], request)
        self.check('Workflow update persists explicit steps and advances revision',
                   self.workflow['revision'] == original_revision + 1 and len(self.workflow['steps']) == 1 and
                   all(self.workflow['steps'][0].get(key) == value for key, value in self.retrieve_step().items()))
        self.admin.request('PUT', AUTOMATION + '/workflows/' + self.workflow['id'], request, expected=(409,))
        self.check('A stale workflow revision is rejected', True)
        self.retrieve_run = self.execute(self.admin, self.workflow)
        self.assert_retrieved('Lexical workflow retrieves the real version-one source without generation',
                              self.retrieve_run, 1, self.marker_v1)
        _, history = self.admin.request('GET', AUTOMATION + f'/workflows/{self.workflow["id"]}/runs')
        self.check('Run history persists the exact saved workflow revision', any(
            run['id'] == self.retrieve_run['id'] and run['workflowRevision'] == self.workflow['revision'] for run in history))
        _, reread = self.admin.request('GET', AUTOMATION + '/runs/' + self.retrieve_run['id'])
        self.check('A repeated history read preserves the original step and citations', reread['steps'] == self.retrieve_run['steps'])
        self.reader_workflow = self.create_workflow(self.reader, 'Basic user workflow ' + self.run_id, [self.retrieve_step()])
        self.reader_run = self.execute(self.reader, self.reader_workflow)
        self.assert_retrieved('A basic user can run an owned workflow against an explicitly shared collection',
                              self.reader_run, 1, self.marker_v1)

    def tenant_and_owner_isolation(self):
        for label, client in [('another owner', self.reader), ('another tenant', self.foreign)]:
            _, workflows = client.request('GET', AUTOMATION + '/workflows')
            self.check(f'{label}: private workflow is absent from lists', all(item['id'] != self.workflow['id'] for item in workflows))
            client.request('GET', AUTOMATION + '/runs/' + self.retrieve_run['id'], expected=(404,))
            client.request('POST', AUTOMATION + f'/workflows/{self.workflow["id"]}/runs', expected=(404,))
            client.request('DELETE', AUTOMATION + '/workflows/' + self.workflow['id'], expected=(404,))
            self.check(f'{label}: guessed workflow and run IDs remain inaccessible', True)
        self.reader.request('GET', AUTOMATION + '/sources', expected=(403,))
        self.reader.request('POST', AUTOMATION + f'/connectors/{self.connector_id}/sync', expected=(403,))
        self.check('A basic workflow user cannot enumerate sources or synchronize connectors', True)
        _, foreign_sources = self.foreign.request('GET', AUTOMATION + '/sources')
        _, foreign_connectors = self.foreign.request('GET', AUTOMATION + '/connectors')
        self.check('Configured source and connector stay within the bound tenant',
                   all(source['id'] != SOURCE_ID for source in foreign_sources) and
                   all(item['id'] != self.connector_id for item in foreign_connectors))
        self.foreign.request('GET', AUTOMATION + f'/connectors/{self.connector_id}/syncs', expected=(404,))
        self.foreign.request('POST', AUTOMATION + f'/connectors/{self.connector_id}/sync', expected=(404,))
        self.check('A different tenant cannot read sync history or trigger import', True)

    def generation_and_message_history(self):
        if not self.args.with_generation:
            self.phases['generation_and_message_history'] = 'NOT_REQUESTED'
            return
        _, self.model_status = self.reader.request('GET', KNOWLEDGE + '/status')
        self.check('The configured generation provider reports available', self.model_status.get('modelAvailable') is True)
        answer_step = {**self.retrieve_step(), 'name': 'Answer from the selected source', 'task': 'answer',
                       'prompt': 'What is the retention period? State the period and cite the source.',
                       'usePreviousDocument': True}
        self.generation_workflow = self.create_workflow(self.reader, 'Generated workflow ' + self.run_id,
                                                       [self.retrieve_step(), answer_step])
        self.generation['workflow_requests'] += 1
        self.generation['status'] = 'REQUESTED'
        self.generated_run = self.execute(self.reader, self.generation_workflow)
        for step in self.generated_run.get('steps', []):
            if step.get('conversationId'):
                self.conversation_ids.append(step['conversationId'])
        answer = self.generated_run.get('steps', [])[-1:]
        answer = answer[0] if answer else {}
        self.generation['evidence'] = answer
        completed = (self.generated_run.get('status') == 'completed' and answer.get('task') == 'answer' and
                     answer.get('status') == 'completed' and bool(answer.get('answer')) and bool(answer.get('citations')))
        self.generation['completed_answer_steps'] = int(completed)
        self.generation['status'] = 'COMPLETED_VIA_CONFIGURED_PROVIDER' if completed else 'FAILED_OR_REFUSED'
        self.check('Retrieve followed by answer executes with a sourced generated result', completed,
                   run_status=self.generated_run.get('status'), step_status=answer.get('status'),
                   error_code=answer.get('errorCode'))
        self.check('Generated citations refer only to the authorized current source', all(
            citation['documentId'] == self.did and citation['documentVersion'] == 1 for citation in answer['citations']))
        self.generated_conversation = answer['conversationId']
        _, conversation = self.reader.request('GET', KNOWLEDGE + '/conversations/' + self.generated_conversation)
        self.original_message_id = conversation['messages'][0]['id']
        # A unique unmatched lexical query produces a new refusal turn without invoking
        # the model again. It still exercises the continuation/history identity boundary.
        _, continuation = self.reader.request('POST', KNOWLEDGE + '/ask', {
            'question': 'ZXQNOMATCH' + secrets.token_hex(18), 'collectionId': self.cid,
            'conversationId': self.generated_conversation, 'language': 'en', 'retrievalMode': 'lexical',
        })
        self.check('A later no-evidence turn is an explicit refusal without model generation',
                   continuation.get('refused') is True and continuation.get('generationMode') == 'refusal')
        _, history = self.reader.request('GET', AUTOMATION + '/runs/' + self.generated_run['id'])
        self.check('Continuing a conversation cannot replace the original workflow answer',
                   history['steps'] == self.generated_run['steps'])

    def assert_redacted(self, name, client, run):
        _, history = client.request('GET', AUTOMATION + '/runs/' + run['id'])
        self.check(name, bool(history['steps']) and all(step['accessRevoked'] and
                   not step['answer'] and not step['citations'] for step in history['steps']))

    def source_version_and_access_revocation(self):
        self.write_source(self.text_v2)
        changed = self.sync()
        documents = self.documents()
        self.check('A changed file creates version two on the original document', changed['updated'] == 1 and
                   changed['imported'] == changed['unchanged'] == changed['missing'] == 0 and len(documents) == 1 and
                   documents[0]['id'] == self.did and documents[0]['version'] == 2)
        _, current = self.admin.request('GET', KNOWLEDGE + '/documents/' + self.did)
        text = '\n'.join(section['text'] for section in current['sections'])
        self.check('The current document contains only the new synthetic version',
                   self.marker_v2 in text and self.marker_v1 not in text)
        self.admin.request('GET', KNOWLEDGE + f'/documents/{self.did}?version=1', expected=(404,))
        self.check('A superseded source URL is no longer readable', True)
        self.assert_redacted('Owner retrieval history hides its superseded source', self.admin, self.retrieve_run)
        self.assert_redacted('Shared-user retrieval history hides its superseded source', self.reader, self.reader_run)
        if self.args.with_generation:
            self.assert_redacted('Generated workflow history hides answers and citations after source replacement',
                                 self.reader, self.generated_run)
            _, conversation = self.reader.request('GET', KNOWLEDGE + '/conversations/' + self.generated_conversation)
            original = next(message for message in conversation['messages'] if message['id'] == self.original_message_id)
            self.check('The original Knowledge turn is also purged and marked revoked', original['accessRevoked'] and
                       not original['answer'] and not original['citations'])
        self.current_reader_run = self.execute(self.reader, self.reader_workflow)
        self.assert_retrieved('A fresh run reads version two while access is still granted',
                              self.current_reader_run, 2, self.marker_v2)
        _, self.collection = self.admin.request('PUT', KNOWLEDGE + '/collections/' + self.cid, {
            'name': self.collection['name'], 'description': self.collection['description'], 'visibility': 'private',
            'allowedUserIds': [], 'revision': self.collection['revision'],
        })
        self.assert_redacted('Revoking membership immediately hides an owned run sourced from that collection',
                             self.reader, self.current_reader_run)
        self.reader.request('POST', AUTOMATION + f'/workflows/{self.reader_workflow["id"]}/runs', expected=(404,))
        self.check('A revoked source prevents a new workflow execution', True)

    def missing_source_and_deletion(self):
        self.remove_file(self.source_file)
        missing = self.sync()
        self.check('A missing source is counted and the imported document is retained', missing['missing'] == 1 and
                   missing['imported'] == missing['updated'] == missing['unchanged'] == 0 and len(self.documents()) == 1)
        self.remove_entity(self.admin, AUTOMATION + '/connectors/' + self.connector_id)
        self.admin.request('GET', AUTOMATION + f'/connectors/{self.connector_id}/syncs', expected=(404,))
        self.check('Deleting a connector removes its history and retains imported knowledge', len(self.documents()) == 1)
        self.remove_entity(self.admin, AUTOMATION + '/workflows/' + self.workflow['id'])
        self.admin.request('GET', AUTOMATION + '/runs/' + self.retrieve_run['id'], expected=(404,))
        self.check('Deleting a workflow removes its Automation run records', True)

    def cleanup(self):
        for client, path in reversed(self.created_entities):
            try:
                client.request('DELETE', path, expected=(200, 204, 404))
            except Exception as error:
                self.cleanup_errors.append({'entity': path, 'error': str(error) if isinstance(error, ApiError) else type(error).__name__})
        for path in list(self.created_files):
            try:
                self.remove_file(path)
            except Exception as error:
                self.cleanup_errors.append({'file': path.name, 'error': type(error).__name__})

    def report(self):
        failed = any(check['status'] == 'FAIL' for check in self.checks) or bool(self.cleanup_errors)
        failed = failed or any(state in ('FAIL', 'RUNNING', 'NOT_RUN') for name, state in self.phases.items()
                               if name != 'generation_and_message_history' or self.args.with_generation)
        result = {
            'run_id': self.run_id, 'started_at_utc': self.started_at,
            'finished_at_utc': datetime.now(timezone.utc).isoformat(),
            'result': 'FAIL' if failed else 'PASS', 'base_url': self.args.base_url,
            'source_id': SOURCE_ID, 'retrieval_mode': 'lexical', 'generation': self.generation,
            'model_status': self.model_status, 'phases': self.phases,
            'checks': self.checks, 'cleanup_errors': self.cleanup_errors,
            'cleanup_scope': 'Only source files and API entities created by this run are removed; the approved source directory is left for its runner.',
            'conversation_metadata_ids': self.conversation_ids,
            'conversation_cleanup_note': 'Knowledge exposes no conversation-delete endpoint. Removing the fixture collection purges its generated answers and quotes; conversation identifiers and synthetic question metadata may remain.',
            'factual_accuracy': 'MANUAL_REVIEW_REQUIRED' if self.args.with_generation else 'NOT_EVALUATED_MODEL_NOT_REQUESTED',
            'exit_code_scope': 'Exit 0 establishes these synthetic API behavior and access checks only. It does not establish model factual accuracy, load capacity or production readiness.',
        }
        output = Path(self.args.output)
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n')
        print(json.dumps({'run_id': self.run_id, 'result': result['result'], 'generation': self.generation['status'],
                          'checks': len(self.checks), 'cleanup_errors': len(self.cleanup_errors)}, indent=2), flush=True)
        return 1 if failed else 0

    def run(self):
        try:
            for name in self.phases:
                if name == 'generation_and_message_history' and not self.args.with_generation:
                    self.phases[name] = 'NOT_REQUESTED'
                    continue
                self.phase(name, getattr(self, name))
        except CheckFailed:
            pass
        except Exception as error:
            record = {'name': 'Harness setup or runtime', 'status': 'FAIL', 'error': type(error).__name__}
            if isinstance(error, ApiError):
                record.update(error=str(error), http_status=error.status)
            elif isinstance(error, ValueError):
                record['error'] = str(error)
            self.checks.append(record)
            print('FAIL: ' + record['error'], flush=True)
        finally:
            self.cleanup()
        return self.report()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base-url', default=os.environ.get('GHAYL_AI_TEST_BASE_URL', 'http://127.0.0.1:5080'))
    parser.add_argument('--with-generation', action='store_true', help='Run one generated answer step; without this flag no generation request is made.')
    parser.add_argument('--timeout', type=int, default=630)
    parser.add_argument('--output', default=str(ROOT / 'validation/automation-api-acceptance.json'))
    args = parser.parse_args()
    parsed = urlparse(args.base_url)
    if parsed.scheme not in ('http', 'https') or parsed.hostname not in ('127.0.0.1', 'localhost', '::1') or parsed.username or parsed.password:
        parser.error('This mutating runner requires a local disposable API URL without credentials.')
    if os.environ.get('GHAYL_AI_TEST_ALLOW_MUTATIONS') != '1':
        parser.error('Set GHAYL_AI_TEST_ALLOW_MUTATIONS=1 only for a disposable test database with local or disabled mail.')
    if not 1 <= args.timeout <= 900:
        parser.error('--timeout must be between 1 and 900 seconds.')
    return AutomationHarness(args).run()


if __name__ == '__main__':
    sys.exit(main())
