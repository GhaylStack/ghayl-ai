// Native links and disclosures remain usable without this enhancement.
(() => {
  'use strict';
  const nav = [...document.querySelectorAll('.walk-nav a')];
  const panels = [...document.querySelectorAll('.walk-panel')];
  const finish = document.querySelector('[data-finish]');
  const play = document.querySelector('.walk-play');
  const ar = document.documentElement.lang === 'ar';
  const caption = finish.querySelector('span');
  const label = caption.textContent;
  const target = finish.getAttribute('href');
  let timer;
  let current;

  function select(index) {
    current = index;
    panels.forEach((panel, i) => {
      panel.hidden = index !== i;
      if (index === i) nav[i].setAttribute('aria-current', 'step');
      else nav[i].removeAttribute('aria-current');
    });
    const next = nav[index + 1];
    finish.href = next ? next.hash : target;
    caption.textContent = next ? (ar ? 'التالي' : 'Next') : label;
  }

  function stop() {
    if (!timer) return;
    clearInterval(timer);
    timer = null;
    play.removeAttribute('data-active');
    play.querySelector('span').textContent = play.dataset.play;
  }

  function follow() {
    stop();
    const index = nav.findIndex(link => link.hash === location.hash);
    select(Math.max(0, index));
    if (index >= 0) {
      panels[index].focus({preventScroll: true});
      panels[index].scrollIntoView({block: 'start'});
    }
  }
  follow();
  window.addEventListener('hashchange', follow);
  // A selected step is still a usable jump link while the overview plays.
  nav.forEach(link => link.addEventListener('click', () => {
    stop();
    if (location.hash === link.hash) follow();
  }));

  for (const options of document.querySelectorAll('.walk-options')) {
    const check = options.parentElement;
    const status = check.querySelector('[role=status]');
    options.hidden = false;
    for (const choice of options.children) {
      choice.addEventListener('click', () => {
        for (const option of options.children)
          option.setAttribute('aria-pressed', String(option === choice));
        const right = choice.dataset.right === '1';
        status.textContent = right ? status.dataset.yes : status.dataset.no;
        check.querySelector('.walk-reason').hidden = !right;
        if (!right) check.closest('article').querySelector('details').open = true;
      });
    }
  }

  if (!play) return;
  const progress = play.querySelector('progress');
  function showStep(index) {
    select(index);
    history.replaceState(null, '', nav[index].hash);
    const language = document.querySelector('[data-language-link]');
    if (language) language.hash = location.hash;
  }
  play.hidden = false;
  play.addEventListener('click', () => {
    if (timer) { stop(); return; }
    progress.value = 0;
    play.dataset.active = '';
    play.querySelector('span').textContent = play.dataset.stop;
    showStep(0);
    timer = setInterval(() => {
      progress.value++;
      if (progress.value >= progress.max) { stop(); return; }
      const index = Math.floor(progress.value * panels.length / progress.max);
      if (index !== current) showStep(index);
    }, 1000);
  });
  // Reading, copying or switching away should never advance the guide.
  document.querySelector('.walk-pages').addEventListener('pointerdown', stop);
  document.querySelector('.walk-pages').addEventListener('focusin', stop);
  document.addEventListener('visibilitychange', () => { if (document.hidden) stop(); });
  window.addEventListener('pagehide', stop);
})();
