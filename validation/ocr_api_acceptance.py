#!/usr/bin/env python3
"""Real local HTTP OCR/version checks on committed synthetic fixtures, without generation."""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import hashlib
import ipaddress
import json
import os
from pathlib import Path
import secrets
from urllib.parse import urlparse

from knowledge_api_acceptance import ApiError, Client, KNOWLEDGE, compact

ROOT = Path(__file__).resolve().parents[1]


def edit_distance(expected, actual):
    previous = list(range(len(actual) + 1))
    for i, left in enumerate(expected, 1):
        current = [i]
        for j, right in enumerate(actual, 1):
            current.append(min(current[j - 1] + 1, previous[j] + 1, previous[j - 1] + (left != right)))
        previous = current
    return previous[-1]


def mixed_pdf(jpeg):
    """Two physical pages: embedded text followed by the unchanged synthetic JPEG."""
    objects = []
    def add(value):
        objects.append(value.encode('ascii') if isinstance(value, str) else value)
        return len(objects)
    add('<< /Type /Catalog /Pages 2 0 R >>')
    add(b'')
    font = add('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>')
    image = add(b'<< /Type /XObject /Subtype /Image /Width 1800 /Height 360 /ColorSpace /DeviceRGB '
                b'/BitsPerComponent 8 /Filter /DCTDecode /Length ' + str(len(jpeg)).encode() +
                b' >>\nstream\n' + jpeg + b'\nendstream')
    page_ids = []
    for content, resources in [
        (b'BT /F1 12 Tf 40 700 Td (Embedded text remains intact.) Tj ET', f'<< /Font << /F1 {font} 0 R >> >>'),
        (b'q 540 0 0 108 28 650 cm /Im0 Do Q', f'<< /XObject << /Im0 {image} 0 R >> >>'),
    ]:
        stream = add(b'<< /Length ' + str(len(content)).encode() + b' >>\nstream\n' + content + b'\nendstream')
        page_ids.append(add(f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources {resources} /Contents {stream} 0 R >>'))
    objects[1] = f'<< /Type /Pages /Count 2 /Kids [{" ".join(str(p) + " 0 R" for p in page_ids)}] >>'.encode()
    data = bytearray(b'%PDF-1.4\n%\xe2\xe3\xcf\xd3\n')
    offsets = [0]
    for index, value in enumerate(objects, 1):
        offsets.append(len(data))
        data.extend(f'{index} 0 obj\n'.encode() + value + b'\nendobj\n')
    position = len(data)
    data.extend(f'xref\n0 {len(objects) + 1}\n0000000000 65535 f \n'.encode())
    for offset in offsets[1:]:
        data.extend(f'{offset:010d} 00000 n \n'.encode())
    data.extend(f'trailer\n<< /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{position}\n%%EOF\n'.encode())
    return bytes(data)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base-url', default='http://127.0.0.1:5080')
    parser.add_argument('--output', type=Path, default=ROOT / 'validation/ocr-api-acceptance.json')
    args = parser.parse_args()
    parsed = urlparse(args.base_url)
    try:
        local = ipaddress.ip_address(parsed.hostname or '').is_loopback
    except ValueError:
        local = parsed.hostname == 'localhost'
    if not local or parsed.scheme not in ('http', 'https') or parsed.username or parsed.password:
        parser.error('Only a loopback test API without URL credentials is allowed.')
    password = os.environ.get('GHAYL_AI_TEST_ADMIN_PASSWORD')
    if os.environ.get('GHAYL_AI_TEST_ALLOW_MUTATIONS') != '1' or not password:
        parser.error('Set the explicit mutation flag and a local test administrator password in the environment.')
    report = {'started_at_utc': datetime.now(timezone.utc).isoformat(), 'status': 'RUNNING',
              'scope': 'Real HTTP ingestion, OCR provenance, source isolation and optimistic document replacement on synthetic fixtures.',
              'generation': 'NOT_RUN', 'general_ocr_accuracy': 'NOT_ASSESSED', 'checks': [], 'cleanup_errors': []}
    collection = None
    admin = None
    def check(name, condition):
        report['checks'].append({'name': name, 'status': 'PASS' if condition else 'FAIL'})
        if not condition:
            raise AssertionError(name)
    try:
        tenant = os.environ.get('GHAYL_AI_TEST_TENANT_A', 'acme')
        other_tenant = os.environ.get('GHAYL_AI_TEST_TENANT_B', 'globex')
        admin = Client(args.base_url, tenant).login(os.environ.get('GHAYL_AI_TEST_ADMIN_EMAIL_A', f'admin@{tenant}.com'), password)
        other = Client(args.base_url, other_tenant).login(os.environ.get('GHAYL_AI_TEST_ADMIN_EMAIL_B', f'admin@{other_tenant}.com'),
                                                        os.environ.get('GHAYL_AI_TEST_ADMIN_PASSWORD_B', password))
        code, _ = Client(args.base_url, tenant).request('GET', KNOWLEDGE + '/status', expected=(401, 403))
        check('anonymous_access_denied', code in (401, 403))
        _, status = admin.request('GET', KNOWLEDGE + '/status')
        capability = status.get('ocr', {})
        report['reported_ocr_capability'] = capability
        check('local_ocr_and_pdf_renderer_available', capability.get('imagesAvailable') and capability.get('scannedPdfAvailable'))
        check('arabic_and_english_language_data_available', {'ara', 'eng'} <= set(capability.get('languages', [])))
        check('image_formats_advertised', {'png', 'jpg', 'jpeg'} <= set(status.get('supportedFormats', [])))
        _, collection = admin.request('POST', KNOWLEDGE + '/collections',
            {'name': 'OCR API fixture ' + secrets.token_hex(4), 'visibility': 'private', 'allowedUserIds': []})
        fixtures = ROOT / 'src/Tests/Knowledge.Tests/Fixtures/Ocr'
        manifest = json.loads((fixtures / 'fixtures.json').read_text())
        documents = []
        for fixture in manifest['fixtures']:
            data = (fixtures / fixture['file']).read_bytes()
            check(f'{fixture["file"]}_fixture_checksum', hashlib.sha256(data).hexdigest() == fixture['sha256'])
            _, document = admin.upload(collection['id'], 'Synthetic OCR ' + fixture['file'], fixture['file'], data)
            documents.append(document)
            _, source = admin.request('GET', KNOWLEDGE + f'/documents/{document["id"]}?version=1')
            text = compact(' '.join(section['text'] for section in source['sections']))
            tolerance = 3 if fixture['file'] == 'arabic.png' else 0
            check(f'{fixture["file"]}_known_text_recognized', edit_distance(fixture['expected_text'], text) <= tolerance)
            if fixture['file'] == 'arabic.png':
                check('arabic_fixture_quantity_retained', 'سبع' in text)
            check(f'{fixture["file"]}_ocr_provenance', all(section['pageNumber'] == 1 and 'OCR' in section['section'] for section in source['sections']))
            code, _ = other.request('GET', KNOWLEDGE + f'/documents/{document["id"]}', expected=(403, 404))
            check(f'{fixture["file"]}_other_tenant_denied', code in (403, 404))
        _, pdf = admin.upload(collection['id'], 'Mixed PDF OCR fixture', 'mixed.pdf', mixed_pdf((fixtures / 'english.jpg').read_bytes()))
        _, source = admin.request('GET', KNOWLEDGE + f'/documents/{pdf["id"]}')
        check('pdf_embedded_page_preserved', any(s['pageNumber'] == 1 and s['text'] == 'Embedded text remains intact.' and 'OCR' not in s['section'] for s in source['sections']))
        check('pdf_scanned_page_preserves_physical_page', any(s['pageNumber'] == 2 and 'seven years' in s['text'] and 'OCR' in s['section'] for s in source['sections']))
        document = documents[0]
        path = KNOWLEDGE + f'/collections/{collection["id"]}/documents/text'
        corrected = {'title': 'Reviewed correction', 'text': 'This reviewed fixture retains records for seven years.', 'documentId': document['id'], 'expectedVersion': 1}
        _, changed = admin.request('POST', path, corrected)
        check('matching_expected_version_publishes_next_version', changed['id'] == document['id'] and changed['version'] == 2)
        code, _ = admin.request('POST', path, corrected | {'text': 'Stale text must not be saved.'}, expected=(409,))
        check('stale_text_replacement_conflicts', code == 409)
        code, _ = admin.upload(collection['id'], 'Stale image', 'english.jpg', (fixtures / 'english.jpg').read_bytes(),
                               document['id'], expected=(409,), expected_version=1)
        check('stale_upload_replacement_conflicts', code == 409)
        _, preserved = admin.request('GET', KNOWLEDGE + f'/documents/{document["id"]}?version=2')
        check('conflicts_preserve_reviewed_version', preserved['version'] == 2 and corrected['text'] in ' '.join(s['text'] for s in preserved['sections']))
        code, _ = admin.request('GET', KNOWLEDGE + f'/documents/{document["id"]}?version=1', expected=(404,))
        check('old_source_version_is_unavailable', code == 404)
        report['status'] = 'PASS_AUTOMATED_SCOPE_ONLY'
    except (ApiError, AssertionError, OSError, ValueError, KeyError, TypeError) as error:
        report['status'] = 'FAIL'
        report['error_type'] = type(error).__name__
        if isinstance(error, ApiError): report['error_http_status'] = error.status
        if isinstance(error, AssertionError): report['failed_check'] = str(error)
    finally:
        if admin is not None and collection:
            try:
                admin.request('DELETE', KNOWLEDGE + '/collections/' + collection['id'], expected=(204,))
                report['checks'].append({'name': 'temporary_collection_deleted', 'status': 'PASS'})
            except (ApiError, OSError, ValueError) as error:
                report['cleanup_errors'].append(type(error).__name__)
                report['status'] = 'FAIL'
        report['finished_at_utc'] = datetime.now(timezone.utc).isoformat()
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
    print(json.dumps({'status': report['status'], 'checks': len(report['checks']), 'cleanup_errors': len(report['cleanup_errors'])}))
    return 0 if report['status'] == 'PASS_AUTOMATED_SCOPE_ONLY' else 1


if __name__ == '__main__':
    raise SystemExit(main())
