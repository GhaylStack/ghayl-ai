#!/usr/bin/env python3
"""Small negative/contract tests for publication blocking; fixtures are synthetic, never release evidence."""
import copy
import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

spec=importlib.util.spec_from_file_location('site_validator',Path(__file__).with_name('validate.py'))
validator=importlib.util.module_from_spec(spec);spec.loader.exec_module(validator)


class PublicationContractTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory(prefix='ghayl-site-gate-test-');self.root=Path(self.temp.name)
        self.addCleanup(self.temp.cleanup)
        self.commit='a'*40
        self.write('content/source-map.json',{'reviewedCommit':self.commit})
        self.evidence=self.pin('evidence/synthetic-runtime.json',{'fixtureOnly':True})
        self.review=self.pin('evidence/synthetic-review.json',{'fixtureOnly':True,'method':'isolated validator fixture, not model grading'})
        self.report={'schemaVersion':1,'applicationSourceCommit':self.commit,'result':'PASS',
            'evaluation':{'planned':50,'attempted':50,'completed':50,'requestErrors':0,'cleanupErrors':0,'accessViolations':0,'citationViolations':0,
                'functionalAccess':'PASS','retrieval':{'passed':36,'total':40},
                'factualStrict':{'passed':36,'total':40,'basis':'answer_and_cited_text_review','method':'Synthetic contract test only','evidence':self.review['path']},
                'abstention':{'passed':9,'total':10},'evidence':self.evidence['path']},
            'artifacts':[self.evidence,self.review],
            'gates':{name:{'status':'PASS','scope':'Synthetic contract fixture only','evidence':self.evidence['path']}for name in validator.REQUIRED_GATES},
            'installations':{'native':{'status':'PASS','evidence':self.evidence['path']},'compose':{'status':'NOT_RUN'}}}
        self.report['gates']['apiFeatures']['features']={name:'PASS'for name in validator.REQUIRED_API_FEATURES}
        self.report['r3Gates'] = {name: {'status': 'PASS', 'applicationSourceCommit': self.commit,
                                         'evidence': self.evidence['path']} for name in validator.PRE_PUBLICATION_GATES}
        captures=[]
        for language in ('ar','en'):
            record=self.pin(f'assets/captures/synthetic-{language}.png',b'not-a-real-capture-contract-test-only')
            captures.append({**record,'language':language,'reviewed':True,'applicationSourceCommit':self.commit,'description':'Synthetic validator fixture; never published.'})
        self.release={'publicationAllowed':True,'stage':'release','applicationRelease':{'version':'synthetic-test','applicationSourceCommit':self.commit},
            'supportedInstallations':['native'],'verifiedUiCaptures':captures}
        self.save()
    def write(self,name,value):
        p=self.root/name;p.parent.mkdir(parents=True,exist_ok=True)
        p.write_bytes(value if isinstance(value,bytes)else json.dumps(value).encode())
    def pin(self,name,value):
        self.write(name,value);return{'path':name,'sha256':hashlib.sha256((self.root/name).read_bytes()).hexdigest()}
    def save(self):
        self.release['acceptanceReport']=self.pin('evidence/synthetic-summary.json',self.report)
        self.write('assets/release.json',self.release)
    def test_complete_prepublication_records_can_be_checked_before_deployment(self):
        self.assertEqual([],validator.release_errors(self.root))
    def test_each_r3_prepublication_gate_requires_pinned_evidence_on_the_same_candidate(self):
        for name in validator.PRE_PUBLICATION_GATES:
            original = self.report['r3Gates'].pop(name)
            self.save()
            with self.subTest(missing=name):
                self.assertTrue(any(name in error for error in validator.release_errors(self.root)))
            self.report['r3Gates'][name] = {**original, 'applicationSourceCommit': 'b'*40}
            self.save()
            with self.subTest(stale=name):
                self.assertTrue(any(name in error for error in validator.release_errors(self.root)))
            self.report['r3Gates'][name] = original
    def test_non_object_json_records_fail_closed_with_a_clear_error(self):
        for name in ('assets/release.json','content/source-map.json','evidence/synthetic-summary.json'):
            original=(self.root/name).read_bytes()
            for invalid in ([],None):
                with self.subTest(record=name,invalid=invalid):
                    self.write(name,invalid)
                    if name.startswith('evidence/'):
                        self.release['acceptanceReport']['sha256']=hashlib.sha256((self.root/name).read_bytes()).hexdigest()
                        self.write('assets/release.json',self.release)
                    self.assertTrue(any('JSON object'in error for error in validator.release_errors(self.root)))
            (self.root/name).write_bytes(original)
            self.save()
    def test_closed_gate_cannot_publish_even_with_other_valid_records(self):
        self.release['publicationAllowed']=False;self.save()
        self.assertTrue(any('publicationAllowed'in error for error in validator.release_errors(self.root)))
    def test_quality_thresholds_and_completion_are_enforced_separately(self):
        original=copy.deepcopy(self.report)
        for field,value in [('completed',49),('attempted',49),('requestErrors',1),('cleanupErrors',1),('accessViolations',1),('citationViolations',1)]:
            with self.subTest(field=field):
                self.report=copy.deepcopy(original);self.report['evaluation'][field]=value;self.save();self.assertTrue(validator.release_errors(self.root))
        for name,passed in [('retrieval',35),('factualStrict',35),('abstention',8)]:
            with self.subTest(measure=name):
                self.report=copy.deepcopy(original);self.report['evaluation'][name]['passed']=passed;self.save();self.assertTrue(validator.release_errors(self.root))
    def test_citation_validity_is_not_a_factual_review(self):
        self.report['evaluation']['factualStrict']['basis']='citation_ids_only';self.save()
        self.assertTrue(any('Factual review'in error for error in validator.release_errors(self.root)))
    def test_pinned_files_and_source_identity_cannot_be_replaced(self):
        self.write(self.evidence['path'],{'changed':True})
        self.assertTrue(any('SHA-256'in error for error in validator.release_errors(self.root)))
        self.write('content/source-map.json',{'reviewedCommit':'b'*40})
        self.assertTrue(any('source map'in error for error in validator.release_errors(self.root)))
    def test_missing_live_feature_and_unreviewed_capture_block_release(self):
        self.report['gates']['apiFeatures']['features']['meetings']='NOT_RUN'
        self.release['verifiedUiCaptures'][0]['reviewed']=False;self.save()
        errors=validator.release_errors(self.root)
        self.assertTrue(any('meetings'in error for error in errors));self.assertTrue(any('unreviewed'in error for error in errors))
    def test_evidence_cannot_escape_export_or_reuse_summary_as_proof(self):
        self.release['acceptanceReport']['path']='../outside.json';self.write('assets/release.json',self.release)
        self.assertTrue(any('permitted directory'in error for error in validator.release_errors(self.root)))
        self.save();self.report['evaluation']['factualStrict']['evidence']=self.evidence['path'];self.save()
        self.assertTrue(any('separately'in error for error in validator.release_errors(self.root)))
    def test_broken_local_fragment_is_detected_by_static_validation(self):
        with tempfile.TemporaryDirectory(prefix='ghayl-site-link-test-')as directory:
            import shutil
            root=Path(directory)/'site';shutil.copytree(validator.SITE,root,ignore=shutil.ignore_patterns('__pycache__'))
            page = root / 'ar/index.html'
            broken_link = '<a href="../docs/ar/knowledge/#not-an-existing-section">Broken</a>'
            page.write_text(page.read_text(encoding='utf-8') + broken_link, encoding='utf-8')
            self.assertTrue(any('missing local anchor'in error for error in validator.validate_site(root)['errors']))


if __name__=='__main__':unittest.main()
