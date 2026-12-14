(() => {
  'use strict';
  const html = document.documentElement;
  html.classList.add('js');
  const language = html.lang === 'en' ? 'en' : 'ar';
  const words = language === 'ar' ? {
    initial: 'ابحث في العناوين ونصوص الموضوعات السبعة.', loading: 'جارٍ تحميل فهرس البحث…',
    unavailable: 'تعذر تحميل البحث. استخدم قائمة الموضوعات.', empty: 'لا توجد نتائج. جرّب كلمات أخرى.',
    count: number => `${number} من الموضوعات تطابق البحث.`, copy: 'نسخ الأمر', copied: 'تم النسخ',
    copyFailed: 'تعذر النسخ؛ حدّد الأمر يدويًا',
  } : {
    initial: 'Search titles and the full text of all seven topics.', loading: 'Loading the search index…',
    unavailable: 'Search could not load. Browse the handbook.', empty: 'No results. Try different words.',
    count: number => `${number} matching topics.`, copy: 'Copy code', copied: 'Copied',
    copyFailed: 'Copy unavailable; select the code manually',
  };
  const storage = {
    get(key, fallback) { try { return localStorage.getItem(key) || fallback; } catch { return fallback; } },
    set(key, value) { try { localStorage.setItem(key, value); } catch { /* Optional preference. */ } },
  };
  // Generic and old addresses keep a static bilingual fallback. Only fixed local targets are used.
  if (html.dataset.redirectAr && html.dataset.redirectEn) {
    const query = new URLSearchParams(location.search);
    const requested = query.get('lang');
    const remembered = storage.get('ghayl.site.language', '');
    const selected = ['ar', 'en'].includes(requested) ? requested :
      ['ar', 'en'].includes(remembered) ? remembered : navigator.language?.startsWith('ar') ? 'ar' : 'en';
    const destination = new URL(selected === 'ar' ? html.dataset.redirectAr : html.dataset.redirectEn, location.href);
    if (destination.origin === location.origin) {
      if (query.has('q')) destination.searchParams.set('q', query.get('q').slice(0, 160));
      if (location.hash) destination.hash = location.hash;
      location.replace(destination.href);
      return;
    }
  }
  storage.set('ghayl.site.language', language);
  // The website and handbook share a preference with the rest of GhaylStack.
  // Keep a previously chosen product preference until the first shared change.
  const themeButton = document.querySelector('[data-theme-toggle]');
  const systemTheme = window.matchMedia('(prefers-color-scheme: dark)');
  const legacyThemeKey = 'ghayl.site.theme';
  function savedTheme() {
    try {
      for (const key of ['theme', legacyThemeKey]) {
        const value = localStorage.getItem(key);
        if (value === 'dark' || value === 'light') return value;
      }
    } catch { /* Storage is optional, including on local file previews. */ }
    return null;
  }
  let selectedTheme = savedTheme();
  function syncTheme() {
    const root = document.documentElement;
    const dark = selectedTheme ? selectedTheme === 'dark' : systemTheme.matches;
    const name = dark ? 'dark' : 'light';
    const ar = root.lang === 'ar';
    root.dataset.theme = name;
    document.querySelector('meta[name="theme-color"]')?.setAttribute('content', dark ? '#071827' : '#f5f9fb');
    if (themeButton) {
      const action = dark
        ? (ar ? 'التبديل إلى السمة الفاتحة' : 'Switch to light theme')
        : (ar ? 'التبديل إلى السمة الداكنة' : 'Switch to dark theme');
      themeButton.setAttribute('aria-label', action);
      themeButton.title = action;
      themeButton.hidden = false;
    }
    // Keep open dialogs and non-script image links in sync with the chosen view.
    for (const image of document.querySelectorAll('img[src*="assets/tour/"]')) {
      const path = image.getAttribute('src');
      const next = path.replace(/-(dark|light)\.png$/, '-' + name + '.png');
      if (path !== next) image.setAttribute('src', next);
      const link = image.closest('a');
      if (link?.getAttribute('href')?.endsWith('.png')) link.setAttribute('href', next);
    }
  }
  themeButton?.addEventListener('click', () => {
    selectedTheme = document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark';
    try { localStorage.setItem('theme', selectedTheme); } catch { /* Remains usable in memory. */ }
    syncTheme();
  });
  systemTheme.addEventListener?.('change', () => { if (!selectedTheme) syncTheme(); });
  window.addEventListener?.('storage', event => {
    if (event.key === 'theme' || event.key === legacyThemeKey || event.key === null) {
      selectedTheme = savedTheme();
      syncTheme();
    }
  });
  window.addEventListener?.('pageshow', event => {
    if (event.persisted) { selectedTheme = savedTheme() || selectedTheme; syncTheme(); }
  });
  syncTheme();
  // Keep release links available when scripts are disabled.
  const downloadToggle = document.querySelector('.shortcuts button');
  if (downloadToggle) {
    const resources = document.getElementById('downloads');
    const expand = open => {
      resources.hidden = !open;
      downloadToggle.setAttribute('aria-expanded', String(open));
    };
    downloadToggle.hidden = false;
    expand(location.hash === '#downloads');
    downloadToggle.addEventListener('click', () => expand(resources.hidden));
    downloadToggle.closest('.support').addEventListener('keydown', event => {
      if (event.key === 'Escape' && !resources.hidden) {
        expand(false);
        downloadToggle.focus();
      }
    });
    window.addEventListener('hashchange', () => {
      if (location.hash === '#downloads') expand(true);
    });
  }
  const sections = Array.from(document.querySelectorAll('.site-nav a[href*="#"]'))
    .map(link => [link, document.getElementById(link.hash.slice(1))])
    .filter(([, section]) => section);
  if (sections.length) {
    const header = document.querySelector('.site-header');
    let queued = false;
    const updateNav = () => {
      queued = false;
      const marker = header.getBoundingClientRect().bottom + Math.min(130, innerHeight / 4);
      for (const [link, section] of sections) {
        const rect = section.getBoundingClientRect();
        if (rect.top <= marker && rect.bottom > marker) link.setAttribute('aria-current', 'location');
        else link.removeAttribute('aria-current');
      }
    };
    const schedule = () => {
      if (!queued) requestAnimationFrame(updateNav);
      queued = true;
    };
    window.addEventListener('scroll', schedule, {passive: true});
    window.addEventListener('resize', schedule);
    schedule();
  }
  const languageLink = document.querySelector('[data-language-link]');
  const syncLanguage = () => {
    if (!languageLink) return;
    const target = new URL(languageLink.href);
    const query = new URLSearchParams(location.search).get('q');
    if (query) target.searchParams.set('q', query.slice(0, 160));
    else target.searchParams.delete('q');
    target.hash = location.hash;
    languageLink.href = target.href;
  };

  // With scripts disabled the examples, gallery and complete feature list stay visible.
  const switcher = document.querySelector('[data-switcher]');
  const scenes = Array.from(document.querySelectorAll('.scene'));
  function selectScene(id) {
    if (!switcher) return;
    scenes.forEach(scene => { scene.hidden = scene.id !== id; });
    switcher.querySelectorAll('button').forEach(button =>
      button.setAttribute('aria-pressed', String(button.getAttribute('aria-controls') === id)));
  }
  if (switcher) {
    switcher.hidden = false;
    switcher.querySelectorAll('button').forEach(button => button.addEventListener('click', () => {
      const id = button.getAttribute('aria-controls');
      selectScene(id);
      history.replaceState(null, '', '#' + id);
      syncLanguage();
    }));
    selectScene('scene-ask');
  }
  const imageDialog = document.querySelector('#enlarge');
  if (imageDialog?.showModal) {
    document.querySelectorAll('a.frame').forEach(link => link.addEventListener('click', event => {
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      const image = link.querySelector('img').cloneNode();
      image.loading = 'eager';
      imageDialog.querySelector('div').replaceChildren(image);
      imageDialog.showModal();
    }));
  }
  const filter = document.querySelector('[data-filter]');
  if (filter) {
    filter.hidden = false;
    const buttons = filter.querySelectorAll('button');
    buttons.forEach(button => button.addEventListener('click', () => {
      const group = button.dataset.group;
      buttons.forEach(b => b.setAttribute('aria-pressed', String(b === button)));
      document.querySelectorAll('[data-category]').forEach(card => {
        card.hidden = group !== 'all' && card.dataset.category !== group;
      });
    }));
  }
  const revealTarget = () => {
    syncLanguage();
    if (!location.hash) return;
    const target = document.getElementById(location.hash.slice(1));
    if (!target) return;
    const scene = target.closest('.scene');
    if (scene?.hidden) {
      selectScene(scene.id);
      target.scrollIntoView();
    }
    if (target.matches('details.tool')) target.open = true;
  };
  window.addEventListener?.('hashchange', revealTarget);
  revealTarget();
  document.querySelectorAll('.technologies a').forEach(link => {
    link.addEventListener('click', () => {
      const detail = document.getElementById(link.hash.slice(1));
      if (detail) detail.open = true;
    });
  });

  const taskPicker = document.querySelector('#chooseTask');
  if (taskPicker) {
    const fieldset = taskPicker.querySelector('fieldset');
    const plans = taskPicker.querySelectorAll('.plans article');
    const selectTask = () => {
      const choice = fieldset.querySelector('input:checked');
      if (!choice) return;
      plans.forEach(plan => { plan.hidden = plan.id !== choice.getAttribute('aria-controls'); });
    };
    fieldset.addEventListener('change', selectTask);
    fieldset.hidden = false;
    selectTask();
  }

  // Keep the four explanations and native disclosures readable without JavaScript.
  const flow = document.querySelector('#architecture .flow');
  if (flow) {
    const layers = flow.querySelectorAll('button');
    const selectLayer = selected => layers.forEach(button => {
      const active = button === selected;
      button.setAttribute('aria-pressed', String(active));
      document.getElementById(button.getAttribute('aria-controls')).hidden = !active;
    });
    layers.forEach(button => button.addEventListener('click', () => selectLayer(button)));
    selectLayer(layers[0]);
    flow.hidden = false;
  }
  document.querySelectorAll('#technology .tile').forEach(tile => {
    const items = tile.querySelectorAll('details');
    const role = tile.querySelector('.role');
    const showTool = selected => {
      items.forEach(item => { if (item !== selected) item.open = false; });
      role.replaceChildren(selected.querySelector('.info').cloneNode(true));
    };
    items.forEach(item => {
      const summary = item.querySelector('summary');
      summary.addEventListener('click', event => {
        if (item.open) event.preventDefault();
        if (html.classList.contains('motion-paused')) return;
        // Restart the touch ring, including repeated clicks on the selected logo.
        summary.classList.remove('flash');
        void summary.offsetWidth;
        summary.classList.add('flash');
      });
      summary.addEventListener('animationend', event => {
        if (event.animationName === 'gs-touch') summary.classList.remove('flash');
      });
      item.addEventListener('toggle', () => {
        if (item.open) showTool(item);
        else if (!tile.querySelector('details[open]')) role.replaceChildren();
      });
    });
    showTool(tile.querySelector('details:target') || tile.querySelector('details[open]') || items[0]);
    tile.classList.add('interactive');
    tile.addEventListener('pointermove', event => {
      if (event.pointerType === 'touch' || html.classList.contains('motion-paused')) return;
      const rect = tile.getBoundingClientRect();
      tile.style.setProperty('--x', (event.clientX - rect.left) + 'px');
      tile.style.setProperty('--y', (event.clientY - rect.top) + 'px');
    });
  });

  const techMotion = document.querySelector('[data-tech-motion]');
  if (techMotion) {
    const reduced = window.matchMedia('(prefers-reduced-motion: reduce)');
    const preference = 'ghayl.ai.motion';
    let paused = storage.get(preference, 'running') === 'paused';
    const applyMotion = () => {
      html.classList.toggle('motion-paused', paused || reduced.matches);
      techMotion.disabled = reduced.matches;
      const labels = techMotion.dataset;
      techMotion.textContent = reduced.matches ? labels.reduced : paused ? labels.play : labels.pause;
      document.querySelectorAll('#technology .flash').forEach(item => item.classList.remove('flash'));
    };
    applyMotion();
    techMotion.hidden = false;
    reduced.addEventListener?.('change', applyMotion);
    techMotion.addEventListener('click', () => {
      paused = !paused;
      storage.set(preference, paused ? 'paused' : 'running');
      applyMotion();
    });

    // Only run timelines while the corresponding icon is actually on screen.
    const visible = new Set();
    const sync = item => item.classList.toggle('flowing', visible.has(item) && !document.hidden);
    const observer = 'IntersectionObserver' in window ? new IntersectionObserver(entries => {
      for (const { target, isIntersecting, intersectionRatio } of entries) {
        if (isIntersecting && intersectionRatio > 0) visible.add(target);
        else visible.delete(target);
        sync(target);
      }
    }, { threshold: [0, 0.001] }) : null;
    document.querySelectorAll('[data-flow]').forEach(item => {
      if (observer) observer.observe(item);
      else { visible.add(item); sync(item); }
    });
    document.addEventListener('visibilitychange', () => visible.forEach(sync));
  }

// Native disclosures stay usable without JavaScript. Collapse them on narrow layouts.
(() => {
  for (const [selector, threshold] of [['[data-handbook-menu]', 900], ['[data-handbook-outline]', 1199]]) {
    const disclosure = document.querySelector(selector);
    if (!disclosure) continue;
    const compact = window.matchMedia(`(max-width:${threshold}px)`);
    const adapt = () => { disclosure.open = !compact.matches; };
    adapt();
    compact.addEventListener?.('change', adapt);
  }
})();

  const searchLink = document.querySelector('[data-search-link]');
  const searchDialog = document.querySelector('#search-dialog');
  const searchField = document.querySelector('#search-query');
  if (searchDialog?.showModal) {
    searchLink.addEventListener('click', event => {
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      searchDialog.showModal();
      searchField.focus();
    });
    searchDialog.querySelector('button[data-close]').addEventListener('click', () => searchDialog.close());
  }
  document.addEventListener('keydown', event => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k' && searchLink) {
      event.preventDefault();
      if (searchDialog && !searchDialog.open) searchLink.click();
      else if (searchField) searchField.focus();
      else searchLink.click();
    }
  });
  document.querySelectorAll('.code-block').forEach(block => {
    const button = block.querySelector('.copy-code');
    const code = block.querySelector('code');
    if (!button || !code) return;
    button.hidden = false;
    button.addEventListener('click', async () => {
      try {
        await navigator.clipboard.writeText(code.textContent);
        button.textContent = words.copied;
      } catch {
        button.textContent = words.copyFailed;
      }
      setTimeout(() => { button.textContent = words.copy; }, 2500);
    });
  });
  const form = document.querySelector('[data-search-index]');
  if (!form) return;
  const input = form.querySelector('input');
  const status = document.querySelector('.search-status');
  const results = document.querySelector('.search-results');
  if (!input || !status || !results) return;
  const normalize = value => value.normalize('NFKD').replace(/\p{M}/gu, '').replace(/ـ/g, '')
    .replace(/[أإآٱ]/g, 'ا').replace(/ى/g, 'ي').replace(/ة/g, 'ه').toLocaleLowerCase();
  let entries = null;
  let indexPromise;
  const load = () => {
    if (!indexPromise) indexPromise = fetch(form.dataset.searchIndex, { credentials: 'omit' })
      .then(response => { if (!response.ok) throw new Error('Index unavailable'); return response.json(); })
      .then(data => {
        if (!Array.isArray(data) || data.length !== 7) throw new Error('Unexpected topic index');
        entries = data.map(item => {
          if (typeof item.id !== 'string' || !/^[a-z][a-z0-9-]*$/.test(item.id) || item.url !== `${item.id}/` ||
              !['title', 'description', 'text'].every(key => typeof item[key] === 'string')) throw new Error('Invalid topic');
          return { ...item, normalized: normalize(item.text), normalizedTitle: normalize(item.title), normalizedDescription: normalize(item.description) };
        });
      });
    return indexPromise;
  };
  let requestNumber = 0;
  const search = async () => {
    const request = ++requestNumber;
    const query = input.value.trim().slice(0, 160);
    results.replaceChildren();
    if (!searchDialog) {
      try {
        const url = new URL(location.href);
        if (query) url.searchParams.set('q', query); else url.searchParams.delete('q');
        history.replaceState(null, '', url);
        syncLanguage();
      } catch { /* Search works even when history is restricted. */ }
    }
    if (!query) { status.textContent = words.initial; return; }
    status.textContent = words.loading;
    try { await load(); } catch { indexPromise = null; if (request === requestNumber) status.textContent = words.unavailable; return; }
    if (request !== requestNumber) return;
    const terms = normalize(query).split(/[^\p{L}\p{N}]+/u).filter(Boolean);
    const matches = terms.length ? entries.filter(item => terms.every(term => item.normalized.includes(term)))
      .map(item => ({ ...item, score: terms.reduce((total, term) => total + (item.normalizedTitle.includes(term) ? 9 : 0) + (item.normalizedDescription.includes(term) ? 4 : 0) + 1, 0) }))
      .sort((a, b) => b.score - a.score || a.id.localeCompare(b.id)) : [];
    status.textContent = matches.length ? words.count(matches.length) : words.empty;
    matches.forEach(item => {
      const listItem = document.createElement('li');
      const link = document.createElement('a'); link.href = searchDialog ? new URL(item.url, searchLink.href).href : item.url; link.textContent = item.title;
      const description = document.createElement('p'); description.textContent = item.description;
      listItem.append(link, description); results.append(listItem);
    });
  };
  let timer;
  form.addEventListener('submit', event => { event.preventDefault(); clearTimeout(timer); search(); });
  input.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(search, 150); });
  input.value = (new URLSearchParams(location.search).get('q') || '').slice(0, 160);
  search();
})();
