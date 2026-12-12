// Exercise the shipped search script with a small DOM substitute; this is not a browser/layout test.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '..');
const script = fs.readFileSync(path.join(root, 'assets/site.js'), 'utf8');
class Element {
  constructor() { this.children = []; this.events = {}; this.dataset = {}; this.value = ''; this.textContent = ''; }
  append(...items) { this.children.push(...items); }
  replaceChildren(...items) { this.children = items; }
  addEventListener(name, handler) { this.events[name] = handler; }
  querySelector() { return null; }
  querySelectorAll() { return []; }
}
async function run(language, query, failure = false, modal = false) {
  const link = new Element();
  link.href = `https://example.invalid/ghayl-ai/docs/${language}/#search`;
  const dialog = new Element();
  dialog.showModal = () => { dialog.open = true; };
  dialog.querySelector = () => new Element();
  const input = new Element(); const status = new Element(); const results = new Element(); const form = new Element();
  form.dataset.searchIndex = `../search-${language}.json`;
  form.querySelector = selector => selector === 'input' ? input : null;
  const html = { lang: language, dataset: {}, classList: { add() {} } };
  const href = `https://example.invalid/ghayl-ai/docs/${language}/?q=${encodeURIComponent(query)}`;
  const context = {
    URL, URLSearchParams, Node: Element, setTimeout, clearTimeout,
    document: { documentElement: html, querySelector(selector) {
      if (modal && selector === '[data-search-link]') return link;
      if (modal && selector === '#search-dialog') return dialog;
      return selector === '[data-search-index]' ? form : selector === '.search-status' ? status :
        selector === '.search-results' ? results : selector === '#search-query' ? input : null;
    }, querySelectorAll: () => [], addEventListener() {}, createElement: () => new Element() },
    location: { href, search: new URL(href).search, hash: '', origin: new URL(href).origin },
    navigator: { language }, window: { matchMedia: () => ({ matches: false }) },
    localStorage: { getItem: () => null, setItem() {} }, history: { replaceState() {} },
    fetch: async address => {
      assert.equal(address, `../search-${language}.json`);
      return { ok: !failure, json: async () => JSON.parse(fs.readFileSync(path.join(root, `docs/search-${language}.json`), 'utf8')) };
    },
  };
  vm.runInNewContext(script, context, { filename: 'site.js', timeout: 1000 });
  await new Promise(resolve => setTimeout(resolve, 0));
  return { status: status.textContent, urls: results.children.map(item => item.children[0].href), form };
}
(async () => {
  let count = 0;
  for (const language of ['ar', 'en']) {
    const none = await run(language, 'nosuchtopic98624'); assert.deepEqual(none.urls, []); assert.match(none.status, language === 'ar' ? /لا توجد نتائج/ : /No results/); count++;
    const empty = await run(language, ''); assert.deepEqual(empty.urls, []); assert.match(empty.status, language === 'ar' ? /الموضوعات السبعة/ : /seven topics/); count++;
    const failed = await run(language, 'model', true); assert.match(failed.status, language === 'ar' ? /تعذر تحميل البحث/ : /Search could not load/); count++;
  }
  assert.ok((await run('ar', 'تَفْرِيغ')).urls.includes('processing/')); count++;
  const cancellation = await run('en', 'cancellation');
  assert.ok(cancellation.urls.includes('processing/')); count++;
  assert.ok(cancellation.urls.includes('automation/')); count++;
  assert.equal((await run('en', 'meeting cancellation')).urls[0], 'processing/'); count++;
  assert.equal((await run('en', 'workflow cancellation')).urls[0], 'automation/'); count++;
  assert.equal((await run('ar', 'إلغاء التشغيل')).urls[0], 'automation/'); count++;
  assert.equal((await run('en', 'compiled API')).urls[0], 'quickstart/'); count++;
  assert.ok((await run('ar', 'OCR')).urls.includes('processing/')); count++;
  for (const [lang, query] of [['ar', 'إغلاق الملف'], ['en', 'records policy']]) {
    const result = await run(lang, query, false, true);
    assert.equal(result.urls[0], `https://example.invalid/ghayl-ai/docs/${lang}/knowledge/`); count++;
  }
  console.log(`PASS: ${count} shipped-search behavior checks with a DOM substitute. Browser/layout behavior was not exercised.`);
})().catch(error => { console.error(error); process.exitCode = 1; });
