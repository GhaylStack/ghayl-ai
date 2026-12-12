#!/usr/bin/env python3
"""Read-only snapshot of public registry metadata; does not upgrade dependencies."""
from concurrent.futures import ThreadPoolExecutor, as_completed
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import quote
from urllib.request import Request, urlopen
import hashlib
import json
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / 'validation' / 'dependency-metadata.json'

def get(url):
    # Explicit public registry HTTPS URLs only. No credential-discovery providers.
    if not url.startswith(('https://api.nuget.org/v3-flatcontainer/', 'https://registry.npmjs.org/')):
        raise ValueError('Unexpected metadata destination')
    with urlopen(Request(url, headers={'User-Agent':'GhaylAI-ReadOnlyDependencyAudit/0.1'}), timeout=35) as r:
        return r.read()

def numeric(version):
    return tuple(int(x) for x in version.split('.')) if re.fullmatch(r'\d+(?:\.\d+){1,3}', version) else None

def nuget(item):
    name, current = item
    lower = name.lower()
    index_url = f'https://api.nuget.org/v3-flatcontainer/{lower}/index.json'
    nuspec_url = f'https://api.nuget.org/v3-flatcontainer/{lower}/{current}/{lower}.nuspec'
    result = {'ecosystem':'nuget','name':name,'declared_version':current,'index_url':index_url,'license_source':nuspec_url}
    try:
        versions = json.loads(get(index_url))['versions']
        stable = sorted((v for v in versions if numeric(v)), key=numeric)
        current_major = numeric(current)[0]
        same = [v for v in stable if numeric(v)[0] == current_major]
        result.update({'latest_stable': stable[-1] if stable else None,
                       'latest_same_major_candidate': same[-1] if same else None,
                       'declared_version_exists': current.lower() in [v.lower() for v in versions]})
        xml = ET.fromstring(get(nuspec_url))
        for node in xml.iter():
            tag = node.tag.rsplit('}',1)[-1]
            if tag == 'license':
                result['license_type'] = node.get('type')
                result['license_value'] = (node.text or '').strip()
            elif tag == 'licenseUrl' and 'license_value' not in result:
                result['legacy_license_url'] = (node.text or '').strip()
            elif tag == 'repository':
                result['repository'] = node.attrib
        result['status']='metadata_read'
    except Exception as exc:
        result['status']='metadata_incomplete'
        result['error']=f'{type(exc).__name__}: {exc}'
    return result

def npm(item):
    name, requested, resolved = item
    base = 'https://registry.npmjs.org/' + quote(name, safe='')
    result = {'ecosystem':'npm','name':name,'requested_range':requested,'locked_version':resolved,
              'latest_url':base+'/latest','license_source':base+'/'+quote(resolved or '',safe='')}
    try:
        latest = json.loads(get(base+'/latest'))
        current = latest if latest['version'] == resolved else json.loads(get(result['license_source']))
        result.update({'latest_stable_dist_tag':latest['version'],
                       'current_license':current.get('license',current.get('licenses')),
                       'latest_license':latest.get('license',latest.get('licenses')),
                       'latest_engines':latest.get('engines'),
                       'latest_peer_dependencies':latest.get('peerDependencies'),
                       'repository':current.get('repository'),
                       'status':'metadata_read'})
    except Exception as exc:
        result['status']='metadata_incomplete'
        result['error']=f'{type(exc).__name__}: {exc}'
    return result

props_path = ROOT/'src/Directory.Packages.props'
package_path = ROOT/'clients/dashboard/package.json'
lock_path = ROOT/'clients/dashboard/package-lock.json'
props = ET.fromstring(props_path.read_bytes())
nuget_items = [(x.attrib['Include'],x.attrib['Version']) for x in props.iter('PackageVersion')]
pkg = json.loads(package_path.read_text())
lock = json.loads(lock_path.read_text())
npm_items = []
for group in ['dependencies','devDependencies']:
    for name, requested in pkg.get(group,{}).items():
        resolved = lock.get('packages',{}).get('node_modules/'+name,{}).get('version')
        npm_items.append((name,requested,resolved))
snapshot = {'checked_at_utc':datetime.now(timezone.utc).isoformat(),
            'purpose':'Metadata comparison only; same major and registry latest do not prove compatibility.',
            'input_sha256':{str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in [props_path,package_path,lock_path]},
            'nuget':[],'npm':[],'security_audit_status':'not_performed_by_this_metadata_script'}
with ThreadPoolExecutor(max_workers=8) as pool:
    pending = {pool.submit(nuget,item):'nuget' for item in nuget_items}
    pending.update({pool.submit(npm,item):'npm' for item in npm_items})
    for i,future in enumerate(as_completed(pending),1):
        snapshot[pending[future]].append(future.result())
        if i % 25 == 0:
            print(f'Read metadata for {i}/{len(pending)} packages.',flush=True)
for group in ['nuget','npm']:
    snapshot[group].sort(key=lambda x:x['name'].lower())
OUT.write_text(json.dumps(snapshot,ensure_ascii=False,indent=2)+'\n')
incomplete=[x['name'] for group in ['nuget','npm'] for x in snapshot[group] if x['status']!='metadata_read']
updates=[{'name':x['name'],'current':x['declared_version'],'latest_same_major_candidate':x['latest_same_major_candidate']} for x in snapshot['nuget'] if x.get('latest_same_major_candidate') and numeric(x['latest_same_major_candidate'])>numeric(x['declared_version'])]
npm_updates=[{'name':x['name'],'current':x['locked_version'],'latest_stable':x.get('latest_stable_dist_tag')} for x in snapshot['npm'] if x.get('latest_stable_dist_tag')!=x['locked_version']]
print(json.dumps({'nuget_count':len(nuget_items),'npm_count':len(npm_items),'incomplete':incomplete,'nuget_same_major_candidates':updates,'npm_latest_differences':npm_updates,'output':str(OUT)},ensure_ascii=False,indent=2))
