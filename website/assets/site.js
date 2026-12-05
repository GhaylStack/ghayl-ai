(() => {
  const html = document.documentElement;
  const storage = { get(key, fallback) { try { return localStorage.getItem(key) || fallback; } catch { return fallback; } }, set(key, value) { try { localStorage.setItem(key, value); } catch { /* Storage is optional. */ } } };
  let language = storage.get('ghayl.site.language', 'ar');
  if (!['ar', 'en'].includes(language)) language = 'ar';
  let theme = storage.get('ghayl.site.theme', window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
  if (!['light', 'dark'].includes(theme)) theme = 'light';
  const applyLanguage = () => {
    html.lang = language;
    html.dir = language === 'ar' ? 'rtl' : 'ltr';
    document.querySelectorAll('[data-ar][data-en]').forEach(element => { element.textContent = element.dataset[language]; });
    document.querySelectorAll('[data-label-ar][data-label-en]').forEach(element => { element.setAttribute('aria-label', element.dataset[language === 'ar' ? 'labelAr' : 'labelEn']); });
    const toggle = document.querySelector('[data-language-toggle]');
    if (toggle) toggle.textContent = language === 'ar' ? 'EN' : 'العربية';
    const title = document.querySelector('h1');
    if (title) document.title = `${title.textContent.trim()} · ${language === 'ar' ? 'غيل AI' : 'Ghayl AI'}`;
  };
  const applyTheme = () => {
    html.dataset.theme = theme;
    document.querySelector('[data-theme-toggle]')?.setAttribute('aria-pressed', String(theme === 'dark'));
  };
  document.querySelector('[data-language-toggle]')?.addEventListener('click', () => { language = language === 'ar' ? 'en' : 'ar'; storage.set('ghayl.site.language', language); applyLanguage(); });
  document.querySelector('[data-theme-toggle]')?.addEventListener('click', () => { theme = theme === 'dark' ? 'light' : 'dark'; storage.set('ghayl.site.theme', theme); applyTheme(); });
  const menu = document.querySelector('[data-menu-toggle]');
  const nav = document.querySelector('.site-nav');
  menu?.addEventListener('click', () => { const open = menu.getAttribute('aria-expanded') !== 'true'; menu.setAttribute('aria-expanded', String(open)); if (nav) nav.dataset.open = String(open); });
  nav?.querySelectorAll('a').forEach(link => link.addEventListener('click', () => { menu?.setAttribute('aria-expanded', 'false'); nav.dataset.open = 'false'; }));
  document.addEventListener('keydown', event => { if (event.key === 'Escape') { menu?.setAttribute('aria-expanded', 'false'); if (nav) nav.dataset.open = 'false'; } });
  applyTheme(); applyLanguage();
})();
