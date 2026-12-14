// The full fictional transcript is in the HTML. Enhance it in memory only.
(() => {
  const arabic = document.documentElement.lang === "ar";
  const compare = document.querySelector(".proof-compare");
  if (compare) {
    const years = compare.querySelector("input");
    const result = compare.querySelector("output");
    const update = () => {
      const elapsed = years.valueAsNumber;
      compare.style.setProperty("--elapsed", String(elapsed));
      compare.querySelector("#year-value").textContent = elapsed;
      if (elapsed < 7) {
        result.textContent = arabic ? "لم تكتمل مدة الحفظ في أيّ من الإصدارين." : "Both versions still require retention.";
      } else if (elapsed === 7) {
        result.textContent = arabic ? "انتهت المدة في الإصدار الأول. بقيت سنة في الإصدار الثاني." : "The first period has ended. The second has one year left.";
      } else {
        result.textContent = arabic ? "اكتملت المدّتان. لا يحدّد النص من يملك صلاحية الإتلاف." : "Both periods have ended. Disposal authority is still unspecified.";
      }
    };
    years.addEventListener("input", update);
    update();
    compare.querySelector(".period-control").hidden = false;
    compare.querySelector(".period-static").hidden = true;
  }

  const lab = document.querySelector(".transcript-lab");
  if (!lab) return;
  const field = lab.querySelector("#sample-find");
  const cues = Array.from(lab.querySelectorAll(".lab-wave button"));
  const quotes = Array.from(lab.querySelectorAll("blockquote"));
  const reset = lab.querySelector("[data-reset]");
  const back = lab.querySelector("[data-back]");
  const forward = lab.querySelector("[data-forward]");
  const status = lab.querySelector("output");
  const empty = lab.querySelector(".lab-quotes p");
  const fold = text => text.normalize("NFKC").toLowerCase()
    .replace(/[\u0640\u064b-\u065f\u0670]/g, "")
    .replace(/[أإآٱ]/g, "ا")
    .replace(/[٠-٩۰-۹]/g, digit => String(digit.charCodeAt(0) & 15));
  const entries = quotes.map(quote => fold(quote.textContent));
  const all = entries.map((_, index) => index);
  let matches = all;
  let selected = cues.findIndex(button => button.getAttribute("aria-pressed") === "true");

  function show(index) {
    selected = index;
    cues.forEach((button, i) => {
      button.setAttribute("aria-pressed", String(i === selected));
      button.disabled = !matches.includes(i);
      quotes[i].hidden = i !== selected;
    });
    empty.hidden = matches.length !== 0;
    reset.disabled = !field.value;
    back.disabled = forward.disabled = matches.length < 2;
    const current = matches.indexOf(index) + 1;
    status.textContent = arabic
      ? "المقطع " + current + " من " + matches.length
      : "Passage " + current + " of " + matches.length;
    status.hidden = !matches.length;
  }

  function filter() {
    const terms = fold(field.value).split(/\s+/).filter(Boolean);
    matches = all.filter(i => terms.every(term => entries[i].includes(term)));
    show(matches[0]);
  }

  function move(step) {
    if (matches.length) show(matches[(matches.indexOf(selected) + step + matches.length) % matches.length]);
  }

  function clear() {
    field.value = "";
    filter();
    field.focus();
  }

  cues.forEach((button, i) => {
    button.addEventListener("click", () => show(i));
    button.addEventListener("keydown", event => {
      // This timeline always reads chronologically from left to right.
      const step = event.key === "ArrowRight" ? 1 : event.key === "ArrowLeft" ? -1 : 0;
      if (!step) return;
      event.preventDefault();
      selected = i;
      move(step);
      cues[selected].focus();
    });
  });
  const wave = lab.querySelector(".lab-wave");
  if (window.PointerEvent) {
    let pointer = null;
    wave.addEventListener("pointerdown", event => {
      if (!event.isPrimary || event.button !== 0) return;
      const cue = event.target.closest("button:enabled");
      if (!cue) return;
      pointer = event.pointerId;
      wave.setPointerCapture(pointer);
      show(cues.indexOf(cue));
    });
    wave.addEventListener("pointermove", event => {
      if (event.pointerId !== pointer) return;
      const {left, width} = wave.getBoundingClientRect();
      const index = Math.max(0, Math.min(cues.length - 1, Math.floor((event.clientX - left) * cues.length / width)));
      if (selected !== index && matches.includes(index)) show(index);
    });
    wave.addEventListener("lostpointercapture", () => { pointer = null; });
  }
  lab.querySelectorAll(".lab-keywords button").forEach(button => {
    button.addEventListener("click", () => {
      field.value = button.textContent;
      filter();
    });
  });
  field.addEventListener("input", filter);
  field.addEventListener("keydown", event => {
    if (event.isComposing) return;
    if (event.key === "Enter") { event.preventDefault(); move(event.shiftKey ? -1 : 1); }
    if (event.key === "Escape" && field.value) { event.preventDefault(); clear(); }
  });
  back.addEventListener("click", () => move(-1));
  forward.addEventListener("click", () => move(1));
  reset.addEventListener("click", clear);

  if (field.value) filter();
  else show(selected);
  lab.querySelectorAll(".lab-find, .lab-wave, .lab-step").forEach(panel => { panel.hidden = false; });
  if ("IntersectionObserver" in window) {
    const entered = new IntersectionObserver(entries => {
      for (const {target, isIntersecting} of entries) {
        if (!isIntersecting) continue;
        target.classList.add("reading-visible");
        entered.unobserve(target);
      }
    }, {threshold: .14});
    document.querySelectorAll(".lab-tape, .try-preview, .ask-capture, .handoff").forEach(item => entered.observe(item));
  }
})();
