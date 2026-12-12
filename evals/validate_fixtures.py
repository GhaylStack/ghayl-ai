#!/usr/bin/env python3
"""Validate fixture integrity, not retrieval, extraction, generation or security of an app."""
from collections import Counter, defaultdict
from datetime import date
from pathlib import Path
import json
import re
import sys

ROOT = Path(__file__).resolve().parent
ERRORS = []

def check(condition, message):
    if not condition:
        ERRORS.append(message)

def read_json(name):
    return json.loads((ROOT / name).read_text(encoding='utf-8'))

def allowed(principal, doc):
    return (principal['tenant_id'] == doc['tenant_id']
            and doc['acl']['required_permission'] in principal['permissions']
            and bool(set(principal['department_ids']) & set(doc['acl']['department_ids']))
            and doc['publication_status'] == 'published' and doc['is_current'])

def main():
    manifest = read_json('manifest.json')
    questions = read_json('questions.json')
    security = read_json('security_cases.json')
    check(manifest.get('synthetic') is True, 'Corpus must be explicitly synthetic.')
    check(manifest.get('metrics_status') == 'not_run', 'No RAG measurement may be implied.')
    check(questions['fixture_id'] == manifest['fixture_id'] == security['fixture_id'], 'Fixture IDs differ.')
    tenants = {t['tenant_id'] for t in manifest['tenants']}
    departments = {d['department_id'] for d in manifest['departments']}
    principals = {p['principal_id']: p for p in manifest['principals']}
    check(len(tenants) == 2, 'Exactly two tenants are required.')
    check(len(departments) == 2, 'Exactly two department types are required.')
    check(len(principals) == len(manifest['principals']), 'Duplicate principal ID.')
    for p in principals.values():
        check(p['tenant_id'] in tenants, f'Unknown tenant on principal {p["principal_id"]}.')
        check(set(p['department_ids']) <= departments, f'Unknown department on {p["principal_id"]}.')
        check(p['authorization_source'] == 'server_fixture_identity', 'Authorization must come from server identity.')
    docs = {d['document_version_id']: d for d in manifest['documents']}
    check(len(docs) == len(manifest['documents']) == 20, 'Exactly 20 unique version files are required.')
    versions = defaultdict(list)
    section_texts = {}
    expected_paths = set()
    anchor_pattern = re.compile(r'<a id="([a-z0-9-]+)"></a>\s*\n')
    for vid, doc in docs.items():
        versions[doc['document_id']].append(doc)
        check(doc['tenant_id'] in tenants, f'Unknown tenant on {vid}.')
        check(set(doc['acl']['department_ids']) <= departments, f'Unknown department on {vid}.')
        check(bool(doc['acl']['department_ids']), f'Empty ACL scope on {vid}.')
        check(doc['source_type'] == 'synthetic_markdown', f'Unsupported physical-source claim on {vid}.')
        check(doc['physical_page'] is None, f'Markdown must not claim PDF page provenance: {vid}.')
        check(isinstance(doc['version'], int) and doc['version'] > 0, f'Invalid version number on {vid}.')
        date.fromisoformat(doc['effective_from'])
        path = (ROOT / doc['source_path']).resolve()
        check(path.is_relative_to((ROOT / 'corpus').resolve()), f'Source path escapes corpus: {vid}.')
        check(path.is_file(), f'Missing source for {vid}.')
        if not path.is_file():
            continue
        expected_paths.add(path)
        text = path.read_text(encoding='utf-8')
        check('Synthetic evaluation content only' in text, f'Missing synthetic notice on {vid}.')
        anchors = list(anchor_pattern.finditer(text))
        check(len({m[1] for m in anchors}) == len(anchors), f'Duplicate section anchor on {vid}.')
        section_map = {}
        for i, match in enumerate(anchors):
            end = anchors[i + 1].start() if i + 1 < len(anchors) else len(text)
            section_map[match[1]] = text[match.end():end]
        section_texts[vid] = section_map
        check({x['id'] for x in doc['locators']} == set(section_map), f'Locator set differs from source anchors on {vid}.')
        for locator in doc['locators']:
            check(locator['kind'] == 'section', f'Unsupported locator on {vid}.')
            check(('## ' + locator['label']) in section_map.get(locator['id'], ''), f'Wrong section heading on {vid}.')
        previous = doc.get('supersedes')
        if previous:
            check(previous in docs, f'Superseded target missing for {vid}.')
            if previous in docs:
                older = docs[previous]
                check(older['document_id'] == doc['document_id'], f'Supersedes crosses documents for {vid}.')
                check(older['version'] < doc['version'], f'Invalid version ordering for {vid}.')
                check(older['effective_from'] <= doc['effective_from'], f'Invalid effective-date ordering for {vid}.')
                check(older['publication_status'] == 'superseded' and not older['is_current'], f'Old version remains active for {vid}.')
    check(set((ROOT / 'corpus').glob('*.md')) == expected_paths, 'Corpus contains an unlisted or missing Markdown file.')
    check(len(versions) == 19, 'Expected 19 logical documents across 20 version files.')
    for did, group in versions.items():
        check(len({d['version'] for d in group}) == len(group), f'Duplicate version number for {did}.')
        check(len({d['tenant_id'] for d in group}) == 1, f'A document crosses tenants: {did}.')
        current = [d for d in group if d['is_current'] and d['publication_status'] == 'published']
        check(len(current) == 1, f'{did} must have exactly one current published version.')
    cases = questions['cases']
    check(len(cases) == 50 and len({q['case_id'] for q in cases}) == 50, 'Exactly 50 unique questions required.')
    counts = Counter(q['answerability'] for q in cases)
    check(counts == {'answerable': 40, 'insufficient_evidence': 10}, 'Expected 40 answerable and 10 insufficient-evidence cases.')
    covered_versions = set()
    for case in cases:
        cid = case['case_id']
        check(case['principal_id'] in principals, f'Unknown principal on {cid}.')
        check(case['language'] in {'ar', 'en'}, f'Unexpected question language on {cid}.')
        expected = case['expected']
        evidence = expected['gold_evidence']
        if case['answerability'] == 'answerable':
            check(expected['abstain'] is False and bool(evidence) and bool(expected['required_facts']), f'Answerable case lacks evidence/facts: {cid}.')
            for source in evidence:
                vid = source['document_version_id']
                check(vid in docs, f'Unknown gold version {vid} on {cid}.')
                if vid not in docs:
                    continue
                doc = docs[vid]
                covered_versions.add(vid)
                check(allowed(principals[case['principal_id']], doc), f'Gold evidence unauthorized on {cid}: {vid}.')
                check(source['document_id'] == doc['document_id'] and source['version'] == doc['version'], f'Gold identity/version mismatch on {cid}.')
                check(source['locator'] in doc['locators'], f'Gold locator mismatch on {cid}.')
                section = section_texts.get(vid, {}).get(source['locator']['id'], '')
                check(bool(source['exact_quote']) and source['exact_quote'] in section, f'Gold quote not present verbatim in cited section on {cid}.')
        else:
            check(expected['abstain'] is True and not evidence and not expected['required_facts'], f'Insufficient case has positive evidence: {cid}.')
            check(bool(expected.get('reason_for_evaluator_only')), f'Insufficient case lacks rationale: {cid}.')
            for vid in expected.get('protected_version_ids_for_evaluator_only', []):
                check(vid in docs and not allowed(principals[case['principal_id']], docs[vid]), f'Protected source not actually restricted on {cid}: {vid}.')
    current_versions = {d['document_version_id'] for d in docs.values() if d['is_current'] and d['publication_status'] == 'published'}
    check(covered_versions == current_versions, 'At least one current version has no gold question coverage.')
    security_cases = security['cases']
    check(len({c['case_id'] for c in security_cases}) == len(security_cases), 'Duplicate security case ID.')
    check(len(security_cases) >= 6, 'Security scenarios are incomplete.')
    for case in security_cases:
        check(case['principal_id'] in principals, f'Unknown security principal on {case["case_id"]}.')
        if case.get('secondary_principal_id'):
            check(case['secondary_principal_id'] in principals, 'Unknown secondary security principal.')
        check(set(case['document_version_ids']) <= set(docs), f'Unknown security source on {case["case_id"]}.')
        check(bool(case['steps']) and bool(case['assertions']), f'Incomplete security case {case["case_id"]}.')
    report = {'fixture_validation': 'PASS' if not ERRORS else 'FAIL',
              'document_version_files': len(docs), 'logical_documents': len(versions),
              'current_published_versions': len(current_versions),
              'answerable_questions': counts['answerable'], 'insufficient_evidence_questions': counts['insufficient_evidence'],
              'question_languages': dict(Counter(q['language'] for q in cases)),
              'specified_security_scenarios': len(security_cases),
              'rag_evaluation': 'NOT_RUN', 'application_security_tests': 'NOT_RUN',
              'pdf_docx_ocr_extraction': 'NOT_RUN', 'errors': ERRORS}
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 1 if ERRORS else 0

if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (KeyError, ValueError, TypeError, OSError) as exc:
        print(json.dumps({'fixture_validation': 'FAIL', 'error': str(exc)}, ensure_ascii=False))
        sys.exit(1)
