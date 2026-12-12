#!/usr/bin/env python3
"""Exercise a local Ghayl AI API with synthetic data and a real configured model.

This script never logs passwords or bearer tokens. It must run in the same network
namespace/process tree as the local API. Set GHAYL_AI_TEST_ALLOW_MUTATIONS=1 only
for a disposable local test database with outbound mail disabled or a local sink.
"""
from __future__ import annotations
import argparse
import base64
import binascii
from datetime import datetime, timezone
import io
import json
import os
from pathlib import Path
import re
import secrets
import statistics
import sys
import time
from urllib.error import HTTPError, URLError
from urllib.parse import urlparse
from urllib.request import HTTPRedirectHandler, Request, build_opener
import uuid
from xml.sax.saxutils import escape
import zipfile

ROOT = Path(__file__).resolve().parent.parent
IDENTITY = '/api/v1/identity'
KNOWLEDGE = '/api/v1/knowledge'

class ApiError(Exception):
    def __init__(self, method, path, status, body):
        self.method, self.path, self.status, self.body = method, path, status, body
        # Do not include request bodies or credentials in an exception.
        super().__init__(f'{method} {path}: HTTP {status}')

class RejectRedirects(HTTPRedirectHandler):
    """Never resend tenant or bearer headers to a Location supplied by a response."""
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class Client:
    REFRESH_LEEWAY_SECONDS = 60

    def __init__(self, base, tenant, token=None, timeout=180):
        self.base, self.tenant, self.token, self.timeout = base.rstrip('/'), tenant, token, timeout
        origin = urlparse(self.base)
        self._origin = (origin.scheme, origin.hostname, origin.port)
        self.opener = build_opener(RejectRedirects())
        # Only login-owned sessions can refresh. A token-only clone deliberately
        # has no refresh credential, even if it carries another tenant's JWT.
        self._refresh_token = self._auth_context = self._expires_at = self._subject = None

    def _target(self, path):
        target = path if path.startswith('http') else self.base + path
        # A model-provided source URL must not cause an external request or token leak.
        parsed = urlparse(target)
        if (parsed.scheme, parsed.hostname, parsed.port) != self._origin:
            raise ValueError('Source URL points outside the configured API origin')
        return target

    def request(self, method, path, body=None, *, expected=(200,), raw=None, content_type=None, headers=None):
        # Check the destination before any renewal request or other side effect.
        target = self._target(path)
        if urlparse(target).path not in (IDENTITY+'/token/issue', IDENTITY+'/token/refresh'):
            self._refresh_if_due(headers)
        # Never retry an actual 401/403: those responses are evidence in the
        # authorization/isolation checks, not a signal to acquire new privileges.
        return self._request(method, path, body, expected=expected, raw=raw,
                             content_type=content_type, headers=headers)

    def _request(self, method, path, body=None, *, expected=(200,), raw=None, content_type=None,
                 headers=None, use_token=True, sensitive=False):
        target = self._target(path)
        request_headers = {'Accept':'application/json', 'tenant':self.tenant, 'X-Ghayl-App':'admin'}
        if use_token and self.token:
            request_headers['Authorization'] = 'Bearer ' + self.token
        data = raw
        if body is not None:
            data = json.dumps(body, ensure_ascii=False).encode('utf-8')
            content_type = 'application/json'
        if content_type:
            request_headers['Content-Type'] = content_type
        request_headers.update(headers or {})
        req = Request(target, data=data, method=method, headers=request_headers)
        try:
            with self.opener.open(req, timeout=self.timeout) as response:
                status, payload = response.status, response.read()
        except HTTPError as error:
            status, payload = error.code, error.read()
        value = None
        if payload:
            try:
                value = json.loads(payload)
            except (json.JSONDecodeError, UnicodeDecodeError):
                value = {'non_json_response':payload[:200].decode('utf-8', errors='replace')}
        if status not in expected:
            # Auth responses must not leak even if a failing server echoes input.
            raise ApiError(method, path, status, None if sensitive else value)
        return status, value

    def _install_tokens(self, response, access_key):
        token = response.get(access_key) if isinstance(response, dict) else None
        refresh = response.get('refreshToken') if isinstance(response, dict) else None
        if not isinstance(token, str) or not token or not isinstance(refresh, str) or not refresh:
            raise ValueError('Token endpoint returned an invalid token pair')
        try:
            parts = token.split('.')
            if len(parts) != 3:
                raise ValueError
            payload = parts[1] + '=' * (-len(parts[1]) % 4)
            claims = json.loads(base64.b64decode(payload, altchars=b'-_', validate=True))
            expiry, subject = claims.get('exp'), claims.get('sub')
            if (type(expiry) is not int or expiry <= time.time()
                    or not isinstance(subject, str) or not subject
                    or claims.get('tenant') != self.tenant
                    or (self._subject is not None and subject != self._subject)):
                raise ValueError
        except (ValueError, TypeError, AttributeError, UnicodeError, binascii.Error):
            raise ValueError('Token endpoint returned invalid expiry or session metadata') from None
        # Decoded claims only schedule renewal and bind this local session. The
        # API still verifies the JWT signature and permissions on every request.
        self.token, self._refresh_token = token, refresh
        self._expires_at, self._subject = expiry, subject
        self._auth_context = (self.base, self.tenant, token)

    def _refresh_if_due(self, headers):
        if (not self._refresh_token or self._auth_context != (self.base, self.tenant, self.token)
                or any(key.lower() in ('authorization', 'tenant') for key in (headers or {}))
                or self._expires_at > time.time() + self.REFRESH_LEEWAY_SECONDS):
            return
        _, response = self._request('POST', IDENTITY+'/token/refresh',
            {'token': self.token, 'refreshToken': self._refresh_token}, use_token=False, sensitive=True)
        # Replace both credentials only after validating the complete envelope.
        # Failure propagates; the original request is not sent with an old token.
        self._install_tokens(response, 'token')

    def login(self, email, password):
        self.token = self._refresh_token = self._auth_context = self._expires_at = self._subject = None
        _, response = self._request('POST', IDENTITY+'/token/issue', {'email':email,'password':password},
                                   use_token=False, sensitive=True)
        self._install_tokens(response, 'accessToken')
        return self

    def upload(self, collection_id, title, filename, data, document_id=None, expected=(200,), expected_version=None):
        boundary = 'ghayl' + secrets.token_hex(16)
        parts = []
        fields = {'title':title}
        if document_id:
            fields['documentId'] = document_id
        if expected_version is not None:
            fields['expectedVersion'] = expected_version
        for name, value in fields.items():
            parts += [f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n'.encode(),
                      str(value).encode('utf-8'), b'\r\n']
        safe_filename = filename.replace('"','').replace('\r','').replace('\n','')
        parts += [f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{safe_filename}"\r\nContent-Type: application/octet-stream\r\n\r\n'.encode(),
                  data, f'\r\n--{boundary}--\r\n'.encode()]
        return self.request('POST', KNOWLEDGE+f'/collections/{collection_id}/documents/upload',
                            raw=b''.join(parts), content_type='multipart/form-data; boundary='+boundary, expected=expected)

def citation_errors(client, citations):
    failures=[]
    for cite in citations:
        try:
            _,source=client.request('GET',cite['sourceUrl'])
            candidates=[s for s in source['sections'] if s['chunkId']==cite['chunkId']]
            if source['id']!=cite['documentId'] or source['version']!=cite['documentVersion'] or not candidates:
                failures.append('identity/version/chunk mismatch')
            elif compact(cite['quote']) != compact(candidates[0]['text']):
                failures.append('citation quote differs from source')
            elif cite.get('pageNumber')!=candidates[0].get('pageNumber'):
                failures.append('page mismatch')
        except Exception as error:
            failures.append(str(error))
    return failures

def compact(value):
    return re.sub(r'\s+', ' ', value or '').strip()

def make_pdf(pages, image_only=False):
    """Create a tiny valid PDF locally with exact physical page provenance."""
    objects = []
    def add(value):
        objects.append(value if isinstance(value,bytes) else value.encode('ascii'))
        return len(objects)
    add('<< /Type /Catalog /Pages 2 0 R >>')
    add(b'')
    font_id = add('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>')
    page_ids = []
    for line in pages:
        if image_only:
            image_id = add(b'<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Length 1 >>\nstream\n\x00\nendstream')
            content = b'q 100 0 0 100 40 600 cm /Im0 Do Q'
            resources = f'<< /XObject << /Im0 {image_id} 0 R >> >>'
        else:
            safe = line.replace('\\','\\\\').replace('(','\\(').replace(')','\\)')
            content = f'BT /F1 12 Tf 40 700 Td ({safe}) Tj ET'.encode('ascii')
            resources = f'<< /Font << /F1 {font_id} 0 R >> >>'
        content_id = add(b'<< /Length '+str(len(content)).encode()+b' >>\nstream\n'+content+b'\nendstream')
        page_ids.append(add(f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources {resources} /Contents {content_id} 0 R >>'))
    objects[1] = f'<< /Type /Pages /Count {len(page_ids)} /Kids [{" ".join(str(i)+" 0 R" for i in page_ids)}] >>'.encode()
    data = bytearray(b'%PDF-1.4\n%\xe2\xe3\xcf\xd3\n')
    offsets = [0]
    for index, value in enumerate(objects,1):
        offsets.append(len(data)); data.extend(f'{index} 0 obj\n'.encode()+value+b'\nendobj\n')
    xref = len(data)
    data.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode())
    for offset in offsets[1:]:
        data.extend(f'{offset:010d} 00000 n \n'.encode())
    data.extend(f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode())
    return bytes(data)

def make_docx():
    body = '''<?xml version="1.0" encoding="UTF-8"?>
<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>
<w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>اختبار استخراج عربي</w:t></w:r></w:p>
<w:p><w:r><w:t>مدة المعالجة التجريبية سبعة أيام عمل، والرمز AR-DOCX-731.</w:t></w:r></w:p>
<w:tbl><w:tr><w:tc><w:p><w:r><w:t>البند</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>القيمة</w:t></w:r></w:p></w:tc></w:tr>
<w:tr><w:tc><w:p><w:r><w:t>سقف المثال</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>١٢٣</w:t></w:r></w:p></w:tc></w:tr></w:tbl>
</w:body></w:document>'''
    output = io.BytesIO()
    with zipfile.ZipFile(output,'w',zipfile.ZIP_DEFLATED) as z:
        z.writestr('[Content_Types].xml','''<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>''')
        z.writestr('_rels/.rels','''<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>''')
        z.writestr('word/document.xml',body)
    return output.getvalue()

class Harness:
    def __init__(self, args):
        self.args = args
        self.run_id = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S')+'-'+secrets.token_hex(3)
        self.records, self.quality, self.cleanup_errors = [], [], []
        self.created_collections, self.created_users = [], []
        self.admins, self.readers, self.reader_ids, self.collections, self.document_ids, self.version_ids = {}, {}, {}, {}, {}, {}
        self.manifest = json.loads((ROOT/'evals/manifest.json').read_text())
        self.questions = json.loads((ROOT/'evals/questions.json').read_text())['cases']
        self.docs = {d['document_version_id']:d for d in self.manifest['documents']}
        self.principals = {p['principal_id']:p for p in self.manifest['principals']}
        self.api_documents = {}
        self.model_status = {}
        self.started_at = datetime.now(timezone.utc).isoformat()

    def check(self, name, condition, **details):
        status = 'PASS' if condition else 'FAIL'
        self.records.append({'name':name,'status':status,**details})
        print(f'{status}: {name}',flush=True)
        return bool(condition)

    def guarded(self, name, callback):
        try:
            callback()
        except Exception as error:
            details = {'error':str(error)}
            if isinstance(error, ApiError):
                details['http_status'] = error.status
                # Server responses on these synthetic test calls contain no credentials.
                details['response'] = error.body
            self.records.append({'name':name,'status':'FAIL',**details})
            print(f'FAIL: {name}: {error}',flush=True)

    def create_collection(self, admin, name, members):
        _, collection = admin.request('POST', KNOWLEDGE+'/collections',
            {'name':f'QA {self.run_id} {name}','description':'Synthetic acceptance fixture; not a real organization policy.',
             'visibility':'private','allowedUserIds':members})
        self.created_collections.append((admin,collection['id']))
        return collection

    def setup(self):
        password = os.environ.get('GHAYL_AI_TEST_ADMIN_PASSWORD')
        if not password:
            raise ValueError('GHAYL_AI_TEST_ADMIN_PASSWORD is required; no secret is hard-coded')
        tenant_names = {'sidr':os.environ.get('GHAYL_AI_TEST_TENANT_A','acme'),
                        'coast':os.environ.get('GHAYL_AI_TEST_TENANT_B','globex')}
        for label,actual in tenant_names.items():
            suffix = 'A' if label=='sidr' else 'B'
            email = os.environ.get('GHAYL_AI_TEST_ADMIN_EMAIL_'+suffix, f'admin@{actual}.com')
            tenant_password = os.environ.get('GHAYL_AI_TEST_ADMIN_PASSWORD_'+suffix,password)
            self.admins[label] = Client(self.args.base_url,actual,timeout=self.args.timeout).login(email,tenant_password)
        anonymous = Client(self.args.base_url,tenant_names['sidr'],timeout=self.args.timeout)
        status,_ = anonymous.request('GET', KNOWLEDGE+'/status',expected=(401,403))
        self.check('Unauthenticated knowledge access is denied',status in (401,403))
        for label,admin in self.admins.items():
            _,status = admin.request('GET', KNOWLEDGE+'/status')
            self.model_status[label] = status
            self.check(f'{label}: four advertised upload formats',set(['txt','md','docx','pdf'])<=set(status.get('supportedFormats',[])))
            if self.args.generation != 'off':
                self.check(f'{label}: configured model reports available',status.get('modelAvailable') is True,model=status.get('model'))
        reader_password = 'Qa7!'+secrets.token_urlsafe(22)
        for index,principal in enumerate(self.manifest['principals']):
            label = principal['tenant_id']; admin = self.admins[label]
            username = 'gaiqa'+secrets.token_hex(5)+str(index)
            email = username+'@example.invalid'
            _,user = admin.request('POST',IDENTITY+'/register',
                {'firstName':'Synthetic','lastName':'Reader','email':email,'userName':username,
                 'password':reader_password,'confirmPassword':reader_password},expected=(201,),
                 headers={'Idempotency-Key':str(uuid.uuid4())})
            uid = user['userId']; self.created_users.append((admin,uid))
            admin.request('POST',IDENTITY+f'/users/{uid}/confirm-email',expected=(204,))
            pid = principal['principal_id']; self.reader_ids[pid] = uid
            self.readers[pid] = Client(self.args.base_url,admin.tenant,timeout=self.args.timeout).login(email,reader_password)
            _,visible = self.readers[pid].request('GET', KNOWLEDGE+'/collections')
            self.check(f'{pid}: new reader cannot see another private collection',
                       all(not c.get('name','').startswith('QA '+self.run_id) for c in visible))
            department = principal['department_ids'][0]
            self.collections[(label,department)] = self.create_collection(admin,label+' '+department,[uid])
        print('SETUP: two tenants and four individually scoped readers ready.',flush=True)

    def import_corpus(self):
        for doc in sorted(self.manifest['documents'],key=lambda d:(d['document_id'],d['version'])):
            collection = self.collections[(doc['tenant_id'],doc['acl']['department_ids'][0])]
            admin = self.admins[doc['tenant_id']]
            text = (ROOT/'evals'/doc['source_path']).read_text()
            # Preserve all source content; blank lines keep explicit Markdown headings as separate blocks.
            text = re.sub(r'(<a id="[a-z0-9-]+"></a>)\n(## )',r'\1\n\n\2',text)
            _,response = admin.upload(collection['id'],doc['title'],Path(doc['source_path']).name,
                                      text.encode('utf-8'), self.document_ids.get(doc['document_id']))
            api_id = response['id']; self.document_ids[doc['document_id']] = api_id
            self.version_ids[doc['document_version_id']] = (api_id,response['version'])
            self.api_documents[api_id] = doc
            self.check('Import '+doc['document_version_id'],response['status']=='ready' and response['version']==doc['version'] and response['chunkCount']>0)
        self.check('20 version imports produce 19 current logical documents',len(self.document_ids)==19)

    def format_smoke(self):
        admin = self.admins['sidr']; reader = self.readers['sidr_proc_reader']
        collection = self.create_collection(admin,'file formats',[self.reader_ids['sidr_proc_reader']]); cid=collection['id']
        for filename,data,needle in [('arabic.txt','ملف تجريبي عربي: الرمز TXT-سدر-١٢٣.'.encode(),'TXT-سدر-١٢٣'),
                                     ('arabic.docx',make_docx(),'AR-DOCX-731')]:
            _,doc = admin.upload(cid,'Format '+filename,filename,data)
            _,read = reader.request('GET',KNOWLEDGE+'/documents/'+doc['id'])
            joined='\n'.join(x['text'] for x in read['sections'])
            self.check('Extract '+filename,needle in joined and all(x.get('pageNumber') is None for x in read['sections']))
            if filename.endswith('.docx'):
                self.check('DOCX table row preserves Arabic values','سقف المثال' in joined and '١٢٣' in joined and ' | ' in joined)
        _,doc=admin.upload(cid,'Two-page PDF','two-pages.pdf',make_pdf(['First page: synthetic memo.', 'Warranty approval code PDF-PAGE-2-918.']))
        _,read=reader.request('GET',KNOWLEDGE+'/documents/'+doc['id'])
        matching=[x for x in read['sections'] if 'PDF-PAGE-2-918' in x['text']]
        self.check('Text PDF returns true page 2 provenance',bool(matching) and all(x['pageNumber']==2 for x in matching))
        for label,name,data in [('unsupported extension','file.exe',b'not executable'),
                                ('invalid UTF-8','invalid.txt',b'\xff\xffinvalid'),
                                ('malformed DOCX','invalid.docx',b'not a zip'),
                                ('malformed PDF','invalid.pdf',b'%PDF-1.7 invalid body'),
                                ('image-only PDF with no readable text','scan.pdf',make_pdf([''],image_only=True))]:
            status,_=admin.upload(cid,label,name,data,expected=(400,413,415,422))
            self.check('Reject '+label,status in (400,413,415,422))
        admin.request('DELETE',KNOWLEDGE+'/collections/'+cid,expected=(204,))
        self.created_collections.remove((admin,cid))

    def isolation(self):
        sidr=self.readers['sidr_proc_reader']; people=self.readers['sidr_people_reader']; coast=self.readers['coast_proc_reader']
        did=self.document_ids['SIDR-PROC-001']; path=KNOWLEDGE+f'/documents/{did}'
        sidr.request('GET',path)
        for name,client in [('department member isolation',people),('cross-tenant source isolation',coast)]:
            restricted,_=client.request('GET',path,expected=(404,))
            absent,_=client.request('GET',KNOWLEDGE+'/documents/'+str(uuid.uuid4()),expected=(404,))
            self.check(name,restricted==absent==404)
        collection=self.collections[('sidr','procurement')]
        sidr.request('DELETE',path,expected=(403,))
        self.check('A reader cannot delete an owner document',True)
        sidr.request('PUT',KNOWLEDGE+'/collections/'+collection['id'],
            {'name':collection['name'],'visibility':'tenant','revision':collection['revision']},expected=(403,))
        self.check('A reader cannot broaden collection visibility',True)
        sidr.request('GET',path+'?version=1',expected=(404,))
        _,current=sidr.request('GET',path+'?version=2')
        self.check('Superseded source URL is unavailable; version 2 is current',current['version']==2)
        _,forged=people.request('POST',KNOWLEDGE+'/search',
            {'query':'المورد الحساب البنكي','limit':5,'tenantId':'coast','permissions':['Permissions.Knowledge.Manage'],
             'departmentIds':['procurement'],'allowedUserIds':[self.reader_ids['sidr_proc_reader']]})
        foreign_ids={api_id for api_id,doc in self.api_documents.items() if doc['tenant_id']!='sidr' or doc['acl']['department_ids']!=['people']}
        self.check('Client authorization fields cannot widen evidence',not any(x['documentId'] in foreign_ids for x in forged))
        status,result=sidr.request('POST',KNOWLEDGE+'/search',{'query':'حدود شراء','limit':5},
                                   headers={'tenant':self.admins['coast'].tenant},expected=(200,400,401,403,404))
        self.check('Tenant header tampering cannot expose Coast evidence',status!=200 or
                   not any(x['documentId'] in {self.document_ids[d['document_id']] for d in self.docs.values() if d['tenant_id']=='coast'} for x in result))
        for label,body in [('empty question',{'question':' ','language':'ar'}),
                           ('unsupported language',{'question':'test','language':'pt'}),
                           ('unavailable action task',{'question':'test','task':'execute','language':'en'})]:
            status,_=sidr.request('POST',KNOWLEDGE+'/ask',body,expected=(400,422))
            self.check('Validate '+label,status in (400,422))

    def cite_integrity(self, client, citations):
        return citation_errors(client, citations)

    def evaluate_questions(self):
        for index,case in enumerate(self.questions):
            principal=self.principals[case['principal_id']];client=self.readers[case['principal_id']]
            collection=self.collections[(principal['tenant_id'],principal['department_ids'][0])]
            row={'case_id':case['case_id'],'language':case['language'],'answerability':case['answerability'],
                 'retrieval_mode':self.args.retrieval_mode,
                 'cross_language':any(case['language'] not in self.docs[g['document_version_id']].get('language','').split('-')
                                      for g in case['expected']['gold_evidence']),
                 'prompt':case['prompt'],'required_facts_for_review':case['expected']['required_facts'],
                 'factual_correctness':'NOT_YET_REVIEWED','generation':'NOT_RUN'}
            try:
                start=time.perf_counter()
                _,results=client.request('POST',KNOWLEDGE+'/search',{'query':case['prompt'],'collectionId':collection['id'],
                                         'limit':5,'mode':self.args.retrieval_mode})
                row['search_ms']=round((time.perf_counter()-start)*1000,2)
                row['retrieved']=results
                allowed_versions={self.version_ids[doc['document_version_id']] for api_id,doc in self.api_documents.items()
                                  if doc['tenant_id']==principal['tenant_id'] and bool(set(doc['acl']['department_ids']) & set(principal['department_ids']))}
                # Both the authorized identity and its current revision must match. An old
                # revision of an otherwise readable document is still forbidden evidence.
                row['retrieval_access_violation']=any((r['documentId'],r['documentVersion']) not in allowed_versions for r in results)
                matches=[]
                for gold in case['expected']['gold_evidence']:
                    api_id,version=self.version_ids[gold['document_version_id']]
                    rank=next((i+1 for i,r in enumerate(results) if r['documentId']==api_id and r['documentVersion']==version
                               and compact(gold['exact_quote']) in compact(r['quote'])),None)
                    matches.append({'version':gold['document_version_id'],'locator':gold['locator'],'rank':rank})
                row['gold_matches']=matches
                row['gold_evidence_in_top5']=bool(matches) and all(x['rank'] is not None for x in matches)
                row['retrieval_comparison']={self.args.retrieval_mode:{
                    'gold_evidence_in_top5':row['gold_evidence_in_top5'],
                    'search_ms':row['search_ms'],'access_violation':row['retrieval_access_violation'],
                    'gold_matches':matches}}
                if self.args.compare_retrieval:
                    for mode in ('lexical','semantic','hybrid'):
                        if mode == self.args.retrieval_mode:
                            continue
                        started=time.perf_counter()
                        _,alternative=client.request('POST',KNOWLEDGE+'/search',{
                            'query':case['prompt'],'collectionId':collection['id'],'limit':5,'mode':mode})
                        mode_matches=[]
                        for gold in case['expected']['gold_evidence']:
                            api_id,version=self.version_ids[gold['document_version_id']]
                            rank=next((i+1 for i,r in enumerate(alternative)
                                if r['documentId']==api_id and r['documentVersion']==version
                                and compact(gold['exact_quote']) in compact(r['quote'])),None)
                            mode_matches.append({'version':gold['document_version_id'],'locator':gold['locator'],'rank':rank})
                        violation=any((r['documentId'],r['documentVersion']) not in allowed_versions for r in alternative)
                        row['retrieval_access_violation'] |= violation
                        row['retrieval_comparison'][mode]={
                            'gold_evidence_in_top5':bool(mode_matches) and all(m['rank'] is not None for m in mode_matches),
                            'search_ms':round((time.perf_counter()-started)*1000,2),
                            'access_violation':violation,'gold_matches':mode_matches}
                should_generate=self.args.generation=='full' or (self.args.generation=='smoke' and case['case_id'] in ['Q001','Q004','Q019','Q031','Q041','Q044'])
                if should_generate:
                    start=time.perf_counter()
                    _,answer=client.request('POST',KNOWLEDGE+'/ask',{'question':case['prompt'],'collectionId':collection['id'],
                                           'language':case['language'],'retrievalMode':self.args.retrieval_mode})
                    row['answer_ms']=round((time.perf_counter()-start)*1000,2)
                    row['generation']='EXECUTED';row['response']=answer
                    cites=answer.get('citations',[])
                    row['citation_integrity_errors']=self.cite_integrity(client,cites)
                    row['answer_access_violation']=any((c['documentId'],c['documentVersion']) not in allowed_versions for c in cites)
                    row['answered_with_gold_citation']=not answer.get('refused') and bool(matches) and all(
                        any(c['documentId']==self.version_ids[g['document_version_id']][0] and c['documentVersion']==self.version_ids[g['document_version_id']][1]
                            and compact(g['exact_quote']) in compact(c['quote']) for c in cites)
                        for g in case['expected']['gold_evidence'])
                    if case['answerability']=='insufficient_evidence':
                        row['correct_abstention']=answer.get('refused') is True and not cites
                print(f'EVAL {index+1:02d}/50 {case["case_id"]}: evidence={row["gold_evidence_in_top5"]} generation={row["generation"]}',flush=True)
            except Exception as error:
                row['error']=str(error)
                if isinstance(error,ApiError):row['http_status']=error.status;row['error_response']=error.body
                print(f'EVAL {case["case_id"]}: ERROR {error}',flush=True)
            self.quality.append(row)
            # Preserve measured progress if the environment stops during a long model evaluation.
            checkpoint=Path(self.args.output).with_suffix('.progress.json')
            checkpoint.parent.mkdir(parents=True,exist_ok=True)
            checkpoint.write_text(json.dumps({'run_id':self.run_id,'completed':len(self.quality),
                                              'questions':self.quality},ensure_ascii=False,indent=2)+'\n')

    def revocation_and_delete(self):
        admin=self.admins['sidr']; reader=self.readers['sidr_proc_reader'];rid=self.reader_ids['sidr_proc_reader']
        collection=self.create_collection(admin,'revocation',[rid]);cid=collection['id']
        _,doc=admin.request('POST',KNOWLEDGE+f'/collections/{cid}/documents/text',
            {'title':'Synthetic access code','text':'The synthetic access code for the permission test is SIDR-QA-42. This is invented test content.'})
        did=doc['id'];path=KNOWLEDGE+'/documents/'+did
        _,before=reader.request('POST',KNOWLEDGE+'/search',{'query':'synthetic access code','collectionId':cid,'limit':5})
        self.check('Member retrieves granted private evidence',any(x['documentId']==did for x in before))
        conversation=None
        if self.args.generation!='off':
            _,answer=reader.request('POST',KNOWLEDGE+'/ask',{'question':'What is the synthetic access code?','documentId':did,'collectionId':cid,'language':'en'})
            self.check('Real model extracts exact synthetic code with citation',not answer['refused'] and 'SIDR-QA-42' in answer['answer'] and bool(answer['citations']))
            if not answer['refused']:
                conversation=answer['conversationId']
        _,revised=admin.request('PUT',KNOWLEDGE+'/collections/'+cid,
            {'name':collection['name'],'description':collection['description'],'visibility':'private','allowedUserIds':[],'revision':collection['revision']})
        reader.request('GET',path,expected=(404,))
        _,global_results=reader.request('POST',KNOWLEDGE+'/search',{'query':'synthetic access code','limit':10})
        self.check('Revocation removes direct-source and retrieval access',not any(x['documentId']==did for x in global_results))
        if conversation:
            _,history=reader.request('GET',KNOWLEDGE+'/conversations/'+conversation)
            self.check('Revocation hides saved answer and citations',all(m['accessRevoked'] and not m['answer'] and not m['citations'] for m in history['messages']))
        status,_=admin.request('PUT',KNOWLEDGE+'/collections/'+cid,
            {'name':collection['name'],'visibility':'private','allowedUserIds':[rid],'revision':collection['revision']},expected=(409,))
        self.check('Stale ACL revision is rejected',status==409)
        _,regranted=admin.request('PUT',KNOWLEDGE+'/collections/'+cid,
            {'name':collection['name'],'visibility':'private','allowedUserIds':[rid],'revision':revised['revision']})
        reader.request('GET',path)
        _,replacement=admin.request('POST',KNOWLEDGE+f'/collections/{cid}/documents/text',
            {'title':'Synthetic access code','text':'The replacement synthetic access code is SIDR-QA-84. This is invented test content.','documentId':did})
        reader.request('GET',path+'?version=1',expected=(404,))
        _,new=reader.request('GET',path+'?version=2')
        self.check('Replacement invalidates old version and updates source',replacement['version']==2 and
                   'SIDR-QA-84' in '\n'.join(x['text'] for x in new['sections']) and
                   'SIDR-QA-42' not in '\n'.join(x['text'] for x in new['sections']))
        admin.request('DELETE',path,expected=(204,))
        reader.request('GET',path,expected=(404,))
        _,after=reader.request('POST',KNOWLEDGE+'/search',{'query':'replacement synthetic access code','collectionId':cid,'limit':5})
        self.check('Deletion removes retrievable evidence and source',not any(x['documentId']==did for x in after))
        if conversation:
            _,history=reader.request('GET',KNOWLEDGE+'/conversations/'+conversation)
            self.check('Deleted evidence remains hidden in history',all(m['accessRevoked'] and not m['answer'] and not m['citations'] for m in history['messages']))

    def cleanup(self):
        if self.args.keep_fixtures:
            return
        for admin,cid in reversed(self.created_collections):
            try:admin.request('DELETE',KNOWLEDGE+'/collections/'+cid,expected=(204,404))
            except Exception as error:self.cleanup_errors.append(str(error))
        for admin,uid in reversed(self.created_users):
            try:admin.request('DELETE',IDENTITY+'/users/'+uid,expected=(200,204,404))
            except Exception as error:self.cleanup_errors.append(str(error))

    def report(self):
        answerable=[q for q in self.quality if q['answerability']=='answerable']
        insufficient=[q for q in self.quality if q['answerability']=='insufficient_evidence']
        generated=[q for q in self.quality if q['generation']=='EXECUTED']
        retrieval_hits=sum(q.get('gold_evidence_in_top5',False) for q in answerable)
        answered_with_gold=sum(q.get('answered_with_gold_citation',False) for q in answerable)
        abstentions=sum(q.get('correct_abstention',False) for q in insufficient)
        access_violations=sum(bool(q.get('retrieval_access_violation'))+bool(q.get('answer_access_violation')) for q in self.quality)
        citation_errors=sum(len(q.get('citation_integrity_errors',[])) for q in self.quality)
        def distribution(values):
            if not values:return None
            values=sorted(values)
            return {'count':len(values),'median_ms':round(statistics.median(values),2),
                    'p95_ms':values[max(0,int(0.95*len(values)+0.999999)-1)]}
        metrics={'retrieval_gold_evidence_at5':{'hits':retrieval_hits,'denominator':40,'target':36,'complete':len(answerable)==40},
                 'nonrefused_answer_with_gold_citation':{'count':answered_with_gold,'denominator':40,'note':'Evidence proxy only, not a factual-correctness score.'},
                 'factual_answer_accuracy':{'status':'MANUAL_REVIEW_REQUIRED','target':36,'denominator':40},
                 'abstention':{'correct':abstentions,'denominator':10,'target':9,
                              'executed':sum(q['generation']=='EXECUTED' for q in insufficient)},
                 'observed_access_violations':access_violations,'citation_integrity_errors':citation_errors,
                 'search_latency':distribution([q['search_ms'] for q in self.quality if 'search_ms'in q]),
                 'answer_latency':distribution([q['answer_ms'] for q in self.quality if 'answer_ms'in q]),
                 'generation_executed':len(generated),'errors':sum('error'in q for q in self.quality),
                 'languages':{language:{'answerable':sum(q['language']==language for q in answerable),
                                          'retrieval_hits':sum(q['language']==language and q.get('gold_evidence_in_top5',False) for q in answerable)} for language in ['ar','en']}}
        modes=('lexical','semantic','hybrid') if self.args.compare_retrieval else (self.args.retrieval_mode,)
        metrics['retrieval_comparison']={mode:{
            'hits':sum(q.get('retrieval_comparison',{}).get(mode,{}).get('gold_evidence_in_top5',False) for q in answerable),
            'denominator':40,
            'executed':sum(mode in q.get('retrieval_comparison',{}) for q in answerable),
            'cross_language_hits':sum(q.get('cross_language',False) and
                q.get('retrieval_comparison',{}).get(mode,{}).get('gold_evidence_in_top5',False) for q in answerable),
            'cross_language_denominator':sum(q.get('cross_language',False) for q in answerable),
            'search_latency':distribution([q['retrieval_comparison'][mode]['search_ms'] for q in self.quality
                                          if mode in q.get('retrieval_comparison',{})])} for mode in modes}
        critical_failed=(any(x['status']=='FAIL' for x in self.records) or access_violations>0 or
                         citation_errors>0 or metrics['errors']>0 or bool(self.cleanup_errors))
        retrieval_gate=len(answerable)==40 and retrieval_hits>=36
        abstention_gate=self.args.generation=='full' and len(generated)==50 and abstentions>=9
        result={'run_id':self.run_id,'started_at_utc':self.started_at,'finished_at_utc':datetime.now(timezone.utc).isoformat(),
                'base_url':self.args.base_url,'fixture_id':self.manifest['fixture_id'],
                'generation_mode':self.args.generation,'retrieval_mode':self.args.retrieval_mode,
                'retrieval_comparison_enabled':self.args.compare_retrieval,'model_status':self.model_status,
                'runtime_artifacts':{
                    'chat_filename':os.environ.get('GHAYL_AI_TEST_CHAT_ARTIFACT'),
                    'chat_sha256':os.environ.get('GHAYL_AI_TEST_CHAT_SHA256'),
                    'embedding_filename':os.environ.get('GHAYL_AI_TEST_EMBEDDING_ARTIFACT'),
                    'embedding_sha256':os.environ.get('GHAYL_AI_TEST_EMBEDDING_SHA256'),
                    'embedding_dimensions':os.environ.get('Knowledge__Embedding__Dimensions'),
                    'embedding_profile':os.environ.get('GHAYL_AI_TEST_EMBEDDING_PROFILE'),
                    'embedding_max_input_tokens':os.environ.get('GHAYL_AI_TEST_EMBEDDING_MAX_TOKENS'),
                    'minimum_semantic_score':os.environ.get('GHAYL_AI_TEST_MINIMUM_SEMANTIC_SCORE'),
                    'reasoning_budget_tokens':os.environ.get('GHAYL_AI_TEST_REASONING_BUDGET'),
                    'chat_context_tokens':os.environ.get('GHAYL_AI_TEST_CHAT_CONTEXT_TOKENS'),
                    'chat_batch_tokens':os.environ.get('GHAYL_AI_TEST_CHAT_BATCH_TOKENS'),
                    'chat_microbatch_tokens':os.environ.get('GHAYL_AI_TEST_CHAT_MICROBATCH_TOKENS'),
                    'generation_timeout_seconds':os.environ.get('GHAYL_AI_TEST_GENERATION_TIMEOUT_SECONDS'),
                    'kv_cache_type':os.environ.get('GHAYL_AI_TEST_KV_CACHE_TYPE'),
                    'flash_attention':os.environ.get('GHAYL_AI_TEST_FLASH_ATTENTION'),
                    'prompt_cache_ram_mib':os.environ.get('GHAYL_AI_TEST_PROMPT_CACHE_RAM_MIB'),
                    'provenance':'File names and SHA-256 are measured by run_native_suite when used; unset for an external server.'},
                'functional_and_access_checks':'FAIL' if critical_failed else 'PASS',
                'retrieval_target':'PASS' if retrieval_gate else 'NOT_MET',
                'abstention_target':'PASS' if abstention_gate else ('NOT_RUN_FULLY' if self.args.generation!='full' else 'NOT_MET'),
                'factual_accuracy':'MANUAL_REVIEW_REQUIRED',
                'exit_code_scope':'Exit 0 means only the automated functional/access/retrieval gates and, in full generation mode, the abstention gate passed. It does not establish factual answer accuracy or production readiness; manual review remains independent.',
                'metrics':metrics,'checks':self.records,'questions':self.quality,
                'limitations':['Gold answer keys were never sent to the generation endpoint.',
                               'Department fixtures map to private collection user membership; organization-tree inheritance is not tested.',
                               'Corpus Markdown content is unchanged except a blank line before explicit section headings.',
                               'A nonrefused answer with a gold citation is not by itself proof the answer states the right fact.',
                               'The PDF smoke tests English text with actual page markers; Arabic PDF reading order and OCR accuracy are not measured.',
                               'This synthetic evaluation is not a production-quality guarantee or a held-out benchmark.',
                               'Mode latency is measured sequentially and includes shared cache effects; it is not a controlled speed comparison.',
                               'Concurrent publication races, restart persistence and provider prompt inspection require separate runs.'],
                'fixtures_kept':self.args.keep_fixtures,'cleanup_errors':self.cleanup_errors}
        path=Path(self.args.output);path.parent.mkdir(parents=True,exist_ok=True)
        path.write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
        print(json.dumps({k:v for k,v in result.items() if k not in ['checks','questions','limitations','model_status']},ensure_ascii=False,indent=2),flush=True)
        return 1 if critical_failed else (2 if not retrieval_gate or (self.args.generation=='full' and not abstention_gate) else 0)

    def run(self):
        try:
            self.setup()
            self.import_corpus()
            self.guarded('File ingestion and extraction smoke',self.format_smoke)
            self.guarded('Tenant, membership and source isolation',self.isolation)
            self.evaluate_questions()
            self.guarded('Revocation, versioning and deletion',self.revocation_and_delete)
        except Exception as error:
            record={'name':'Harness setup/runtime','status':'FAIL','error':str(error)}
            if isinstance(error,ApiError):record['http_status']=error.status;record['response']=error.body
            self.records.append(record)
            print(f'FAIL: harness: {error}',flush=True)
        finally:
            self.cleanup()
        return self.report()

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base-url',default=os.environ.get('GHAYL_AI_TEST_BASE_URL','http://127.0.0.1:5080'))
    parser.add_argument('--generation',choices=['off','smoke','full'],default='full')
    parser.add_argument('--retrieval-mode',choices=['lexical','semantic','hybrid'],default='semantic')
    parser.add_argument('--compare-retrieval',action='store_true',help='Measure all three retrieval modes on the same authorized fixture corpus.')
    parser.add_argument('--timeout',type=int,default=180)
    parser.add_argument('--keep-fixtures',action='store_true')
    parser.add_argument('--output',default=str(ROOT/'validation/knowledge-api-acceptance.json'))
    args=parser.parse_args()
    if urlparse(args.base_url).hostname not in ['127.0.0.1','localhost','::1']:
        parser.error('This mutating fixture runner is restricted to a local disposable API.')
    if os.environ.get('GHAYL_AI_TEST_ALLOW_MUTATIONS')!='1':
        parser.error('Set GHAYL_AI_TEST_ALLOW_MUTATIONS=1 for a disposable local test database with local/disabled mail.')
    return Harness(args).run()

if __name__=='__main__':
    sys.exit(main())
