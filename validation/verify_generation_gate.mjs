#!/usr/bin/env node
// Ghayl AI: fail-closed consistency gate for complete generated-answer evidence.
// No API/model invocation, no automated semantic grading. Node.js >=22.
// Usage: node validation/verify_generation_gate.mjs REPORT.json REVIEW.json [REVIEW2.json ...]
// Run from any directory: fixture and model metadata are read relative to this script.
// Review documents must bind their run_id, source_report_sha256 and questions_sha256
// to the exact input bytes, and include the existing factual review case fields
// (question, required_facts_reference, answer, response_refused, source_citations,
// strict_grounded_pass, review_note_ar, factual_correctness, citation_support,
// required_facts_coverage, material_error_in_answer, missing_required_facts).
// Exit 0: generation evidence gate passed; 1: gate blocked; 2: input/usage error.
// No latency target is invented: p95 and maximum are reported for separate review.
import { readFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { fileURLToPath } from "node:url";

function canonical(value) {
  if (Array.isArray(value)) return value.map(canonical);
  if (value && typeof value === "object")
    return Object.fromEntries(Object.keys(value).sort().map(k => [k,canonical(value[k])]));
  return value;
}

function equal(a,b) { return JSON.stringify(canonical(a))===JSON.stringify(canonical(b)); }

function generationGate(report, fixture, reviews, provenance, model, embedding) {
  const errors = [];
  const require = (condition, message) => { if (!condition) errors.push(message); };
  const isArray = Array.isArray;
  const isSha = v => typeof v === "string" && /^[a-f0-9]{64}$/.test(v);
  const rows = isArray(report?.questions) ? report.questions : [];
  const cases = isArray(fixture?.cases) ? fixture.cases : [];
  const answerable = cases.filter(c=>c.answerability==="answerable");
  const insufficient = cases.filter(c=>c.answerability==="insufficient_evidence");
  const rowById = new Map(rows.map(r=>[r.case_id,r]));
  const caseById = new Map(cases.map(c=>[c.case_id,c]));
  require(cases.length===50 && answerable.length===40 && insufficient.length===10 && caseById.size===50,"Expected fixture: 50 distinct cases (40 answerable, 10 insufficient).");
  require(report?.fixture_id===fixture?.fixture_id && typeof fixture?.fixture_id==="string","Fixture identity mismatch.");
  require(typeof report?.run_id==="string" && report.run_id.length>0 && typeof report?.finished_at_utc==="string" && Number.isFinite(Date.parse(report.finished_at_utc)),"Completed run identity/time missing.");
  require(report?.generation_mode==="full","Generation must run in full mode.");
  require(["semantic","hybrid"].includes(report?.retrieval_mode),"Full candidate must use semantic or hybrid retrieval.");
  require(rows.length===50 && rowById.size===50 && rows.every(r=>caseById.has(r.case_id)),"Report must contain exactly the 50 distinct fixture case IDs.");
  require(report?.functional_and_access_checks==="PASS" && isArray(report?.checks) && report.checks.length>0 && report.checks.every(c=>c.status==="PASS"),"Functional/access checks did not all pass.");
  require(report?.fixtures_kept===false && isArray(report?.cleanup_errors) && report.cleanup_errors.length===0,"Fixture cleanup not proven.");
  require(report?.metrics?.generation_executed===50 && report?.metrics?.errors===0 && report?.metrics?.observed_access_violations===0 && report?.metrics?.citation_integrity_errors===0,"Report metrics must show 50 generations and zero request/access/citation errors.");
  const runtime = report?.runtime_artifacts ?? {};
  for (const [field,expected] of [
    ["chat_sha256",model?.artifact_sha256],
    ["embedding_sha256",embedding?.artifact_sha256]
  ]) require(isSha(expected) && runtime[field]===expected,`Pinned artifact mismatch: ${field}.`);
  for (const [field,expected] of [
    ["chat_filename",model?.artifact_filename],
    ["embedding_filename",embedding?.artifact_filename],
    ["embedding_profile",embedding?.profile],
    ["kv_cache_type",model?.kv_cache_type],
    ["flash_attention",model?.flash_attention]
  ]) require(typeof expected==="string" && runtime[field]===expected,`Pinned configuration mismatch: ${field}.`);
  for (const [field,expected] of [
    ["chat_context_tokens",model?.configured_context_tokens],
    ["reasoning_budget_tokens",model?.reasoning_budget_tokens],
    ["chat_batch_tokens",model?.batch_tokens],
    ["chat_microbatch_tokens",model?.microbatch_tokens],
    ["prompt_cache_ram_mib",model?.prompt_cache_ram_mib],
    ["embedding_dimensions",embedding?.dimensions],
    ["embedding_max_input_tokens",embedding?.maximum_tokens],
    ["minimum_semantic_score",embedding?.minimum_semantic_score]
  ]) require(typeof expected==="number" && Number.isFinite(expected) && (typeof runtime[field]==="number" || (typeof runtime[field]==="string" && runtime[field].trim()!=="")) && Number(runtime[field])===expected,`Pinned configuration mismatch: ${field}.`);
  let retrievalHits=0, abstentions=0, delivered=0;
  const latencies=[];
  for (const c of cases) {
    const r=rowById.get(c.case_id);
    if (!r) continue;
    const label=c.case_id;
    require(r.prompt===c.prompt && r.language===c.language && r.answerability===c.answerability && r.retrieval_mode===report?.retrieval_mode,`${label}: fixture or retrieval-mode mismatch.`);
    require(equal(r.required_facts_for_review,c.expected?.required_facts),`${label}: review key mismatch.`);
    const response=r.response;
    const deliveryOK=r.generation==="EXECUTED" && !Object.hasOwn(r,"error") && typeof response?.answer==="string" && typeof response?.refused==="boolean" && isArray(response?.citations) && typeof r.answer_ms==="number" && Number.isFinite(r.answer_ms) && r.answer_ms>=0;
    require(deliveryOK,`${label}: no complete API generation result.`);
    if(deliveryOK){delivered++;latencies.push(r.answer_ms);}
    require(r.retrieval_access_violation===false && r.answer_access_violation===false && isArray(r.citation_integrity_errors) && r.citation_integrity_errors.length===0,`${label}: access/citation integrity not proven.`);
    if(c.answerability==="answerable" && r.gold_evidence_in_top5===true)retrievalHits++;
    if(c.answerability==="insufficient_evidence" && deliveryOK && response.refused===true && response.citations.length===0 && r.correct_abstention===true)abstentions++;
  }
  require(delivered===50,"50/50 completed API generations required.");
  require(retrievalHits>=36 && report?.retrieval_target==="PASS","Retrieval threshold 36/40 not met.");
  require(abstentions>=9 && report?.abstention_target==="PASS","Abstention threshold 9/10 not met.");
  const reviewed = new Map();
  require(isSha(provenance?.reportSha256) && isSha(provenance?.fixtureSha256),"Exact report/fixture SHA-256 bindings missing.");
  require(isArray(reviews) && reviews.length>0,"Independent content review required.");
  for (const review of (isArray(reviews)?reviews:[])) {
    const bound=review?.run_id===report?.run_id && review?.source_report_sha256===provenance?.reportSha256 && review?.questions_sha256===provenance?.fixtureSha256 && isSha(review?.source_report_sha256) && isSha(review?.questions_sha256);
    require(bound,"Review is not bound to the exact run, report bytes and fixture bytes.");
    require(typeof review?.reviewer==="string" && review.reviewer.trim().length>0,"Review must identify its reviewer.");
    require(isArray(review?.cases) && review.cases.length>0,"Review case list missing.");
    for(const item of (isArray(review?.cases)?review.cases:[])){
      const id=item.case_id, c=caseById.get(id), r=rowById.get(id);
      if(!c || c.answerability!=="answerable" || !r){errors.push(`${id}: review is not an answerable delivered fixture case.`);continue;}
      if(reviewed.has(id)){errors.push(`${id}: duplicate review.`);continue;}
      const response=r.response;
      const matches=bound && item.question===c.prompt && equal(item.required_facts_reference,c.expected?.required_facts) && item.answer===response?.answer && item.response_refused===response?.refused && equal(item.source_citations,response?.citations);
      require(matches,`${id}: review content differs from actual API response or fixture.`);
      require(typeof item.strict_grounded_pass==="boolean" && typeof item.review_note_ar==="string" && item.review_note_ar.trim().length>0,`${id}: explicit content judgment and rationale required.`);
      const strict=matches && item.strict_grounded_pass===true && r.generation==="EXECUTED" && !Object.hasOwn(r,"error") && response?.refused===false && response?.citations?.length>0 && item.factual_correctness==="CORRECT" && item.citation_support==="SUPPORTED" && item.required_facts_coverage==="complete" && item.material_error_in_answer===false && isArray(item.missing_required_facts) && item.missing_required_facts.length===0 && r.retrieval_access_violation===false && r.answer_access_violation===false && isArray(r.citation_integrity_errors) && r.citation_integrity_errors.length===0;
      require(item.strict_grounded_pass!==true || strict,`${id}: inconsistent strict-pass claim.`);
      reviewed.set(id,strict);
    }
  }
  require(reviewed.size===40 && answerable.every(c=>reviewed.has(c.case_id)),"Explicit review of all 40 answerable cases required.");
  const factualPasses=[...reviewed.values()].filter(Boolean).length;
  require(factualPasses>=36,"Strict factual/citation threshold 36/40 not met.");
  latencies.sort((a,b)=>a-b);
  return {gate:"full-generation-evidence",status:errors.length?"BLOCKED":"PASS",
    run_id:report?.run_id??null,
    counts:{delivered,retrievalHits,abstentions,factualPasses,reviewed:reviewed.size},
    answer_latency_ms:{p95:latencies.length?latencies[Math.ceil(latencies.length*.95)-1]:null,max:latencies.at(-1)??null},
    errors,scope:"Evidence consistency only. Content judgments remain reviewer assertions; this does not certify model accuracy, security, latency, deployment, CI or overall release readiness."};
}

function selfTest() {
  const hash="a".repeat(64), other="b".repeat(64);
  const provenance={reportSha256:hash,fixtureSha256:other};
  const model={artifact_sha256:hash,artifact_filename:"chat.gguf",kv_cache_type:"q8_0",flash_attention:"on",configured_context_tokens:8192,reasoning_budget_tokens:128,batch_tokens:512,microbatch_tokens:64,prompt_cache_ram_mib:0};
  const embedding={artifact_sha256:other,artifact_filename:"embedding.gguf",profile:"Qwen3",dimensions:1024,maximum_tokens:2048,minimum_semantic_score:0};
  const cases=Array.from({length:50},(_,i)=>({case_id:`Q${String(i+1).padStart(3,"0")}`,language:i%2?"en":"ar",prompt:`fixture ${i}`,answerability:i<40?"answerable":"insufficient_evidence",expected:{required_facts:i<40?["fact"]:[]}}));
  const fixture={fixture_id:"synthetic-gate-unit-test",cases};
  const questions=cases.map((c,i)=>({case_id:c.case_id,prompt:c.prompt,language:c.language,answerability:c.answerability,retrieval_mode:"semantic",required_facts_for_review:c.expected.required_facts,generation:"EXECUTED",response:{answer:i<40?"fact [1]":"Insufficient evidence",refused:i>=40,citations:i<40?[{number:1,quote:"fact"}]:[]},answer_ms:100+i,retrieval_access_violation:false,answer_access_violation:false,citation_integrity_errors:[],gold_evidence_in_top5:i<40,correct_abstention:i>=40}));
  const report={fixture_id:fixture.fixture_id,run_id:"synthetic-unit-test",finished_at_utc:"2026-01-01T00:00:00Z",generation_mode:"full",retrieval_mode:"semantic",functional_and_access_checks:"PASS",checks:[{status:"PASS"}],fixtures_kept:false,cleanup_errors:[],metrics:{generation_executed:50,errors:0,observed_access_violations:0,citation_integrity_errors:0},retrieval_target:"PASS",abstention_target:"PASS",runtime_artifacts:{chat_sha256:hash,embedding_sha256:other,chat_filename:model.artifact_filename,embedding_filename:embedding.artifact_filename,embedding_profile:embedding.profile,kv_cache_type:"q8_0",flash_attention:"on",chat_context_tokens:"8192",reasoning_budget_tokens:"128",chat_batch_tokens:"512",chat_microbatch_tokens:"64",prompt_cache_ram_mib:"0",embedding_dimensions:"1024",embedding_max_input_tokens:"2048",minimum_semantic_score:"0"},questions};
  const reviews=[{run_id:report.run_id,source_report_sha256:hash,questions_sha256:other,reviewer:"synthetic test reviewer",cases:cases.slice(0,40).map((c,i)=>({case_id:c.case_id,question:c.prompt,required_facts_reference:c.expected.required_facts,answer:questions[i].response.answer,response_refused:false,source_citations:questions[i].response.citations,strict_grounded_pass:true,review_note_ar:"Synthetic unit test only",factual_correctness:"CORRECT",citation_support:"SUPPORTED",required_facts_coverage:"complete",material_error_in_answer:false,missing_required_facts:[]}))}];
  const tests=[
    ["complete synthetic evidence passes",()=>{},true],
    ["retrieval-only is blocked",r=>{r.generation_mode="off";}],
    ["partial checkpoint is blocked",r=>{r.questions=r.questions.slice(0,2);}],
    ["request failure is blocked",r=>{r.questions[0].error="timeout";}],
    ["missing API response is blocked",r=>{delete r.questions[0].response;}],
    ["duplicate case is blocked",r=>{r.questions[1]=r.questions[0];}],
    ["wrong fixture prompt is blocked",r=>{r.questions[0].prompt="different";}],
    ["access violation is blocked",r=>{r.questions[0].answer_access_violation=true;}],
    ["citation integrity failure is blocked",r=>{r.questions[0].citation_integrity_errors=["mismatch"];}],
    ["cleanup failure is blocked",r=>{r.cleanup_errors=["failed"];}],
    ["empty checks are blocked",r=>{r.checks=[];}],
    ["unreviewed evidence is blocked",(r,v)=>{v[0].cases.pop();}],
    ["review hash mismatch is blocked",(r,v)=>{v[0].source_report_sha256=other;}],
    ["review fixture hash mismatch is blocked",(r,v)=>{v[0].questions_sha256=hash;}],
    ["different review answer is blocked",(r,v)=>{v[0].cases[0].answer="different";}],
    ["different review citation is blocked",(r,v)=>{v[0].cases[0].source_citations=[{quote:"different"}];}],
    ["duplicate review is blocked",(r,v)=>{v[0].cases.push(v[0].cases[0]);}],
    ["contradictory strict judgment is blocked",(r,v)=>{v[0].cases[0].citation_support="UNSUPPORTED";}],
    ["35 strict passes are blocked",(r,v)=>{for(let i=0;i<5;i++)v[0].cases[i].strict_grounded_pass=false;}],
    ["36 strict passes meet factual threshold",(r,v)=>{for(let i=0;i<4;i++)v[0].cases[i].strict_grounded_pass=false;},true],
    ["8 refusals are blocked",r=>{r.questions[40].response.refused=false;r.questions[41].response.refused=false;}],
    ["35 retrieval hits are blocked",r=>{for(let i=0;i<5;i++)r.questions[i].gold_evidence_in_top5=false;}],
    ["wrong model hash is blocked",r=>{r.runtime_artifacts.chat_sha256=other;}],
    ["wrong runtime configuration is blocked",r=>{r.runtime_artifacts.chat_microbatch_tokens="512";}],
    ["missing runtime value is blocked",r=>{delete r.runtime_artifacts.reasoning_budget_tokens;}],
    ["invalid latency is blocked",r=>{r.questions[0].answer_ms=-1;}]
  ];
  const results=[];
  for(const [name,mutate,pass=false] of tests){
    const r=JSON.parse(JSON.stringify(report)),v=JSON.parse(JSON.stringify(reviews));
    mutate(r,v);
    const result=generationGate(r,fixture,v,provenance,model,embedding);
    if((result.status==="PASS")!==pass)throw new Error(`${name}: unexpected ${result.status}: ${result.errors.join("; ")}`);
    results.push(name);
  }
  return results;
}

function read(path) {
  const bytes=readFileSync(path);
  return {json:JSON.parse(bytes.toString("utf8")),sha256:createHash("sha256").update(bytes).digest("hex")};
}
function main() {
  const args=process.argv.slice(2);
  if(args.length===1 && args[0]==="--self-test"){
    const tests=selfTest();
    console.log(JSON.stringify({passed:tests.length,tests},null,2));
    return 0;
  }
  if(args.length<2)throw new Error("Usage: node validation/verify_generation_gate.mjs REPORT.json REVIEW.json [REVIEW2.json ...] | --self-test");
  const report=read(args[0]);
  const fixture=read(fileURLToPath(new URL("../evals/questions.json",import.meta.url)));
  const model=read(fileURLToPath(new URL("./generation-model-metadata.json",import.meta.url)));
  const embedding=read(fileURLToPath(new URL("./embedding-model-metadata.json",import.meta.url)));
  const reviews=args.slice(1).map(p=>read(p).json);
  const outcome=generationGate(report.json,fixture.json,reviews,{reportSha256:report.sha256,fixtureSha256:fixture.sha256},model.json,embedding.json);
  console.log(JSON.stringify(outcome,null,2));
  return outcome.status==="PASS"?0:1;
}
try { process.exitCode=main(); } catch(error) { console.error(error.message); process.exitCode=2; }
