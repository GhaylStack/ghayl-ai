#!/usr/bin/env python3
"""Validate local site files; --require-release also enforces the documented application acceptance contract.

This script makes no network calls and never publishes. Passing it does not execute
application tests or independently verify the factual claims inside a supplied report.
"""
from __future__ import annotations

import argparse
from collections import Counter
import hashlib
from html.parser import HTMLParser
import json
from pathlib import Path
import re
import subprocess
import sys
from urllib.parse import unquote, urlsplit

SITE = Path(__file__).resolve().parents[1]
TOPICS = ('quickstart', 'knowledge', 'processing', 'security', 'automation', 'models', 'validation')
REQUIRED_GATES = ('build', 'migrations', 'accessBoundaries', 'apiFeatures', 'liveUi')
PRE_PUBLICATION_GATES = tuple(f'G{number:02d}' for number in range(1, 16))
REQUIRED_API_FEATURES = ('knowledge', 'ocr', 'meetings', 'automation')
SHA = re.compile(r'[0-9a-f]{64}\Z')
COMMIT = re.compile(r'[0-9a-f]{40}\Z')


def read_json(path):
    return json.loads(path.read_text(encoding='utf-8'))


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def site_file(root, name, prefix=None):
    if not isinstance(name, str) or not name or '\\' in name:
        raise ValueError('Expected a local site-relative file path.')
    url = urlsplit(name)
    if url.scheme or url.netloc or url.query or url.fragment or name.startswith('/'):
        raise ValueError('A release evidence path must be site-relative, without URL parameters.')
    relative = Path(unquote(name))
    if '..' in relative.parts or (prefix and relative.parts[0] != prefix):
        raise ValueError('A release evidence path is outside its permitted directory.')
    path = root / relative
    if not path.resolve().is_relative_to(root.resolve()) or not path.is_file():
        raise ValueError('The referenced local release file is missing or outside the site.')
    if any(part.is_symlink() for part in [path, *path.parents] if part != root.parent and part.is_relative_to(root)):
        raise ValueError('Release evidence cannot use symbolic links.')
    return path


def pinned_file(root, record, prefix):
    if not isinstance(record, dict) or not isinstance(record.get('sha256'), str) or not SHA.fullmatch(record['sha256']):
        raise ValueError('A release evidence file needs an explicit SHA-256.')
    path = site_file(root, record.get('path'), prefix)
    if digest(path) != record['sha256']:
        raise ValueError('A release evidence file does not match its recorded SHA-256.')
    return path


def release_errors(root):
    errors = []
    try:
        release = read_json(root/'assets/release.json')
        source = read_json(root/'content/source-map.json')
    except (OSError, ValueError, TypeError) as exc:
        return [f'Release records cannot be read: {exc}']
    if not isinstance(release, dict) or not isinstance(source, dict):
        return ['The release record and source map must be JSON objects.']
    if release.get('publicationAllowed') is not True:
        errors.append('publicationAllowed is not true; publication remains blocked.')
    if release.get('stage') != 'release':
        errors.append('The release stage has not been set to release.')
    application = release.get('applicationRelease')
    if not isinstance(application, dict):
        return errors + ['applicationRelease is missing.']
    commit = application.get('applicationSourceCommit')
    if not isinstance(commit, str) or not COMMIT.fullmatch(commit):
        errors.append('applicationSourceCommit must identify the tested application source with a full commit SHA.')
    if not isinstance(application.get('version'), str) or not application['version'].strip():
        errors.append('The application release version is missing.')
    if source.get('reviewedCommit') != commit:
        errors.append('The reviewed source map and tested applicationSourceCommit differ.')
    # Deliberately do not compare with current git HEAD: reports and site files may be committed later.
    try:
        report_path = pinned_file(root, release.get('acceptanceReport'), 'evidence')
        report = read_json(report_path)
    except (OSError, ValueError, TypeError) as exc:
        return errors + [f'Pinned acceptance report: {exc}']
    if not isinstance(report, dict):
        return errors + ['The pinned acceptance report must be a JSON object.']
    if report.get('applicationSourceCommit') != commit:
        errors.append('The acceptance report identifies a different application source commit.')
    if report.get('schemaVersion') != 1 or report.get('result') != 'PASS':
        errors.append('The acceptance report must have schemaVersion=1 and result=PASS.')
    evaluation = report.get('evaluation', {})
    if not isinstance(evaluation, dict): evaluation = {}
    for name in ('planned', 'attempted', 'completed'):
        if type(evaluation.get(name)) is not int or evaluation[name] != 50:
            errors.append(f'evaluation.{name} must record 50, without treating unexecuted cases as completed.')
    for name in ('requestErrors', 'cleanupErrors', 'accessViolations', 'citationViolations'):
        if type(evaluation.get(name)) is not int or evaluation[name] != 0:
            errors.append(f'evaluation.{name} must be zero in the completed run.')
    if evaluation.get('functionalAccess') != 'PASS':
        errors.append('The functional/access gate must pass.')
    for name, total, minimum in [('retrieval',40,36), ('factualStrict',40,36), ('abstention',10,9)]:
        measure = evaluation.get(name, {})
        if not isinstance(measure, dict): measure = {}
        passed = measure.get('passed')
        if type(measure.get('total')) is not int or measure['total'] != total or type(passed) is not int or not minimum <= passed <= total:
            errors.append(f'evaluation.{name} must record at least {minimum}/{total}.')
    factual = evaluation.get('factualStrict', {})
    if not isinstance(factual, dict) or factual.get('basis') != 'answer_and_cited_text_review':
        errors.append('Factual review must compare the actual answer and cited text, separately from citation validity.')
    elif not isinstance(factual.get('method'), str) or not factual['method'].strip():
        errors.append('Factual review must describe its review method and scope.')
    artifacts = report.get('artifacts', [])
    evidence_paths = set()
    if not isinstance(artifacts, list) or not artifacts:
        errors.append('The acceptance summary needs independently retained, pinned evidence artifacts.')
    else:
        for artifact in artifacts:
            try:
                path = pinned_file(root, artifact, 'evidence')
                if path == report_path: raise ValueError('The acceptance summary cannot cite itself as its execution evidence.')
                evidence_paths.add(path.relative_to(root).as_posix())
            except (OSError, ValueError, TypeError) as exc:
                errors.append(f'Acceptance artifact: {exc}')
    def evidence_reference(record, label):
        if not isinstance(record, dict) or record.get('evidence') not in evidence_paths:
            errors.append(f'{label} must reference one of the pinned evidence artifacts.')
    evidence_reference(evaluation, 'evaluation')
    evidence_reference(factual, 'factualStrict')
    if isinstance(factual, dict) and factual.get('evidence') == evaluation.get('evidence'):
        errors.append('The strict content review must be retained separately from the automated evaluation report.')
    gates = report.get('gates', {})
    if not isinstance(gates, dict): gates = {}
    for name in REQUIRED_GATES:
        gate = gates.get(name, {})
        if not isinstance(gate, dict) or gate.get('status') != 'PASS' or not isinstance(gate.get('scope'), str) or not gate['scope'].strip():
            errors.append(f'gates.{name} must pass with an explicit executed scope.')
        evidence_reference(gate, f'gates.{name}')
    # R3 verifies G16 against the deployed release, after owner approval.
    # Each preceding gate needs executed evidence from this application revision.
    release_gates = report.get('r3Gates', {})
    if not isinstance(release_gates, dict):
        release_gates = {}
    for name in PRE_PUBLICATION_GATES:
        gate = release_gates.get(name)
        if not isinstance(gate, dict) or gate.get('status') != 'PASS' or gate.get('applicationSourceCommit') != commit:
            errors.append(f'r3Gates.{name} needs a passing result for the tested application source.')
        evidence_reference(gate, f'r3Gates.{name}')
    api_features = gates.get('apiFeatures', {}).get('features', {}) if isinstance(gates.get('apiFeatures'), dict) else {}
    for name in REQUIRED_API_FEATURES:
        if not isinstance(api_features, dict) or api_features.get(name) != 'PASS':
            errors.append(f'The actual API feature check for {name} has not passed.')
    installations = release.get('supportedInstallations', [])
    if not isinstance(installations, list) or not installations or any(name not in ('native','compose') for name in installations):
        errors.append('Declare at least one verified supported installation: native or compose.')
    else:
        actual = report.get('installations', {})
        if not isinstance(actual, dict):actual = {}
        for name in installations:
            evidence = actual.get(name, {})
            if not isinstance(evidence, dict) or evidence.get('status') != 'PASS':
                errors.append(f'The advertised {name} installation has no passing result.')
            evidence_reference(evidence, f'installations.{name}')
        # Advertised installation profiles are checked in addition to production evidence under G12.
    captures = release.get('verifiedUiCaptures', [])
    languages = set()
    if not isinstance(captures, list) or not captures:
        errors.append('Real reviewed product captures with provenance are missing.')
    else:
        for capture in captures:
            try:
                path = pinned_file(root, capture, 'assets')
                if not path.relative_to(root).as_posix().startswith('assets/captures/') or path.suffix.lower() not in ('.png','.webp','.jpg','.jpeg'):
                    raise ValueError('Product captures must be images under assets/captures/.')
                if capture.get('reviewed') is not True or capture.get('applicationSourceCommit') != commit:
                    raise ValueError('A capture is unreviewed or belongs to a different application source.')
                if capture.get('language') not in ('ar','en') or not isinstance(capture.get('description'),str) or not capture['description'].strip():
                    raise ValueError('Capture language and an accurate description are required.')
                languages.add(capture['language'])
            except (OSError, ValueError, TypeError) as exc:
                errors.append(f'Product capture: {exc}')
        if languages != {'ar','en'}:errors.append('Reviewed Arabic and English product captures are required.')
    for path in (root/'ar/index.html',root/'en/index.html'):
        if path.is_file() and 'capture-placeholder' in path.read_text(encoding='utf-8'):
            errors.append(f'{path.relative_to(root)} still contains a screenshot placeholder.')
    return errors


class Document(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.ids=[];self.refs=[];self.text=[];self.lang=None;self.direction=None;self.h1=0;self.main=0;self.title=0;self.buttons=[];self.stack=[]
    def handle_starttag(self,tag,attrs):
        a=dict(attrs)
        if tag=='html':self.lang=a.get('lang');self.direction=a.get('dir')
        if tag=='h1':self.h1+=1
        if tag=='main':self.main+=1
        if tag=='title':self.title+=1
        if 'id'in a:self.ids.append(a['id'])
        for key in ('href','src','poster'):
            if a.get(key):self.refs.append((tag,key,a[key],a))
        if a.get('data-search-index'):self.refs.append((tag,'data-search-index',a['data-search-index'],a))
        for key in ('data-redirect-ar','data-redirect-en'):
            if a.get(key):self.refs.append((tag,key,a[key],a))
        if tag=='button':self.buttons.append({'attrs':a,'text':[]});self.stack.append(self.buttons[-1])
    def handle_endtag(self,tag):
        if tag=='button'and self.stack:self.stack.pop()
    def handle_data(self,data):
        self.text.append(data)
        for item in self.stack:item['text'].append(data)


def validate_site(root,source_root=None):
    errors=[];counts=Counter();documents={};external=set();source_status='NOT_REQUESTED'
    try:
        release=read_json(root/'assets/release.json');source=read_json(root/'content/source-map.json')
        if not isinstance(release,dict)or not isinstance(source,dict):raise ValueError('The release record and source map must be JSON objects.')
        if release.get('schemaVersion')!=1 or release.get('projectBase')!='/ghayl-ai-site/':errors.append('The release schema or project base is invalid.')
        if type(release.get('publicationAllowed'))is not bool:errors.append('publicationAllowed must be an explicit boolean.')
        base=release.get('projectBase','/ghayl-ai-site/')
        if source.get('visibility')=='public':
            pinned=source.get('publicPinnedBase','')
            expected='/blob/'+str(source.get('reviewedCommit',''))+'/'
            if not isinstance(pinned,str)or not pinned.startswith('https://github.com/')or not pinned.endswith(expected):
                errors.append('Public source links must use the reviewed full commit, not a moving branch.')
    except (OSError,ValueError,TypeError)as exc:return {'errors':[f'Missing site records: {exc}'],'counts':{},'externalUrls':[],'sourceVerification':source_status}
    for path in sorted(root.rglob('*')):
        relative=path.relative_to(root)
        if '.git'in relative.parts or '__pycache__'in relative.parts:continue
        if path.is_symlink():errors.append(f'Symbolic link is outside the standalone export policy: {relative}')
        if any(part in ('src','clients','evals','.data','node_modules')for part in relative.parts)or path.name.startswith('.env')or path.suffix.lower()in('.gguf','.dll','.pdb'):
            errors.append(f'Application/private/runtime material found inside the public site: {relative}')
    for path in sorted(root.rglob('*.html')):
        parser=Document()
        try:parser.feed(path.read_text(encoding='utf-8'))
        except (OSError,UnicodeError)as exc:errors.append(f'{path.relative_to(root)}: {exc}');continue
        documents[path.resolve()]=parser;counts['htmlPages']+=1
        if parser.lang not in ('ar','en')or parser.direction!=('rtl'if parser.lang=='ar'else'ltr'):errors.append(f'{path.relative_to(root)}: invalid language/direction.')
        if parser.h1!=1 or parser.main!=1 or parser.title!=1:errors.append(f'{path.relative_to(root)}: expected one h1, main and title.')
        duplicates=[ident for ident,n in Counter(parser.ids).items()if n>1]
        if duplicates:errors.append(f'{path.relative_to(root)}: duplicate IDs {duplicates}.')
        for button in parser.buttons:
            if not button['attrs'].get('aria-label')and not ''.join(button['text']).strip():errors.append(f'{path.relative_to(root)}: unnamed button.')
    def reference(url,origin,label):
        parsed=urlsplit(url)
        if parsed.scheme or parsed.netloc:
            if parsed.scheme not in ('https','http','mailto'):errors.append(f'{label}: unexpected URL scheme {url}')
            external.add(url);return
        decoded=unquote(parsed.path)
        if '\\'in decoded:errors.append(f'{label}: backslash in local URL.');return
        if decoded.startswith('/'):
            if not decoded.startswith(base):errors.append(f'{label}: root-relative URL loses the project base: {url}');return
            target=root/decoded[len(base):]
        else:target=origin.parent/decoded if decoded else origin
        target=target.resolve()
        if not target.is_relative_to(root.resolve()):errors.append(f'{label}: local URL escapes the site: {url}');return
        if target.is_dir():target=target/'index.html'
        if not target.is_file():errors.append(f'{label}: missing local target {url}');return
        if parsed.fragment and target in documents and unquote(parsed.fragment)not in documents[target].ids:errors.append(f'{label}: missing local anchor {url}')
        counts['localReferences']+=1
    for path,doc in documents.items():
        for tag,key,url,attrs in doc.refs:
            reference(url,path,path.relative_to(root))
            remote=bool(urlsplit(url).scheme or urlsplit(url).netloc)
            if remote and(tag in('script','img','iframe','source')or(tag=='link'and attrs.get('rel')=='stylesheet')):errors.append(f'{path.relative_to(root)}: unexpected remote runtime asset {url}')
    for path in root.rglob('*.css'):
        for url in re.findall(r'url\(\s*[\"\']?([^\"\')]+)',path.read_text(encoding='utf-8')):
            reference(url,path,path.relative_to(root))
            if urlsplit(url).scheme or urlsplit(url).netloc:errors.append(f'{path.relative_to(root)}: unexpected remote CSS asset.')
    for lang in ('ar','en'):
        found={p.stem for p in(root/'content'/lang).glob('*.json')}
        if found!=set(TOPICS):errors.append(f'{lang}: topic content must match the seven-topic catalog.')
        try:index=read_json(root/f'docs/search-{lang}.json')
        except(OSError,ValueError)as exc:errors.append(f'{lang}: search index unreadable: {exc}');continue
        if not isinstance(index,list)or{item.get('id')for item in index if isinstance(item,dict)}!=set(TOPICS)or len(index)!=7:errors.append(f'{lang}: search index topic set is invalid.');continue
        for slug in TOPICS:
            path=root/f'docs/{lang}/{slug}/index.html';doc=documents.get(path.resolve())
            try:
                page=read_json(root/f'content/{lang}/{slug}.json')
                pair=read_json(root/f'content/{"en"if lang=="ar"else"ar"}/{slug}.json')
                if not doc or doc.lang!=lang:errors.append(f'{lang}/{slug}: independent localized HTML missing.');continue
                body=' '.join(doc.text)
                if page['title']not in body:errors.append(f'{lang}/{slug}: stale generated title.')
                if [b['type']for b in page['blocks']]!=[b['type']for b in pair['blocks']]:errors.append(f'{lang}/{slug}: locale structures differ.')
                for block,other in zip(page['blocks'],pair['blocks']):
                    if block['type']=='code'and block.get('text')!=other.get('text'):errors.append(f'{lang}/{slug}: code examples differ between languages.')
                    if len(block.get('items',[]))!=len(other.get('items',[]))or len(block.get('rows',[]))!=len(other.get('rows',[]))or len(block.get('headers',[]))!=len(other.get('headers',[])):
                        errors.append(f'{lang}/{slug}: translated lists/tables have different dimensions.')
                for block in page['blocks']:
                    if block.get('text')and re.sub(r'\s+',' ',block['text'])not in re.sub(r'\s+',' ',body):errors.append(f'{lang}/{slug}: generated content is stale.')
                entry=next(item for item in index if item.get('id')==slug)
                if entry.get('url')!=f'{slug}/'or entry.get('title')!=page['title']or not isinstance(entry.get('text'),str)or len(entry['text'])<len(page['description']):errors.append(f'{lang}/{slug}: stale or incomplete search entry.')
                indexed=re.sub(r'\s+',' ',entry.get('text',''))
                for block in page['blocks']:
                    parts=[block.get('text',''),*block.get('headers',[])]
                    parts.extend(item if isinstance(item,str)else item['text']for item in block.get('items',[]))
                    parts.extend(cell for row in block.get('rows',[])for cell in row)
                    if any(re.sub(r'\s+',' ',part)not in indexed for part in parts):errors.append(f'{lang}/{slug}: full article text is missing from search.')
                reference(entry['url'],root/f'docs/{lang}/index.html',f'{lang} search index')
                counts['localizedTopics']+=1;counts['searchEntries']+=1
            except(OSError,ValueError,KeyError,TypeError,StopIteration)as exc:errors.append(f'{lang}/{slug}: invalid content/index: {exc}')
    if not(root/'404.html').is_file()or not(root/'.nojekyll').is_file():errors.append('The Pages recovery page or .nojekyll is missing.')
    if source_root:
        source_status='PASS_PINNED_COMMIT'
        commit=source.get('reviewedCommit','')
        if not COMMIT.fullmatch(commit):errors.append('Source map commit is not a full SHA.')
        for paths in source.get('references',{}).values():
            for name in paths:
                if not isinstance(name,str)or Path(name).is_absolute()or'..'in Path(name).parts:errors.append('Invalid source-map file path.');continue
                check=subprocess.run(['git','-C',str(source_root),'cat-file','-e',f'{commit}:{name}'],capture_output=True,timeout=5)
                if check.returncode:errors.append(f'Pinned source reference missing: {name}');source_status='FAIL'
                counts['sourceReferences']+=1
    return {'errors':errors,'counts':dict(counts),'externalUrls':sorted(external),'sourceVerification':source_status}


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--site-root',type=Path,default=SITE)
    parser.add_argument('--source-root',type=Path,help='Optional private checkout for read-only, pinned source-file checks.')
    parser.add_argument('--require-release',action='store_true',help='Fail unless the actual release evidence contract passes.')
    parser.add_argument('--report',type=Path,help='Write a local JSON validation summary; this is never application acceptance.')
    args=parser.parse_args();root=args.site_root.resolve()
    try:
        result=validate_site(root,args.source_root)
        blocked=release_errors(root)
    except(OSError,ValueError,TypeError,subprocess.SubprocessError)as exc:
        print(f'FAIL: site validation could not complete: {exc}',file=sys.stderr);return 1
    errors=result['errors']+(blocked if args.require_release else[])
    report={'schemaVersion':1,'result':'PASS'if not errors else'FAIL',**result,'publicationGate':'BLOCKED'if blocked else'PASS','publicationBlockers':blocked,'requireRelease':args.require_release,'scope':'Static HTML/content/language/link/search/release-record checks only. No browser, network, application test or factual-review execution.','errors':errors}
    if args.report:
        args.report.parent.mkdir(parents=True,exist_ok=True);args.report.write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({key:report[key]for key in('result','counts','sourceVerification','publicationGate')},ensure_ascii=False,indent=2))
    for error in errors:print('FAIL: '+error,file=sys.stderr)
    if blocked and not args.require_release:print('Publication remains blocked; use --require-release as the mandatory pre-publication check.')
    return 1 if errors else 0


if __name__=='__main__':
    sys.exit(main())
