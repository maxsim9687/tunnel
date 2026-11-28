'use strict';
/*
 * Android: тот же интерфейс, что в Windows. Здесь — мост к Kotlin вместо WebView2
 * (window.chrome.webview) и навигация пультом для Android TV.
 */
(function () {
  const listeners = [];
  window.chrome = window.chrome || {};
  window.chrome.webview = {
    postMessage: m => window.TunnelHost && window.TunnelHost.post(JSON.stringify(m)),
    addEventListener: (type, f) => { if (type === 'message') listeners.push(f); },
  };
  window.__hostMessage = d => listeners.forEach(f => f({ data: d }));

  // Кнопка «Назад»: сначала закрывает окно (подписки, настройки), потом сворачивает приложение.
  window.__androidBack = () => {
    if (typeof S !== 'undefined' && S.ui && S.ui.modal) { S.ui.modal = null; render(); return true; }
    return false;
  };

  /* ---------- Пульт Android TV: стрелки переводят фокус к ближайшей кнопке в этом направлении ---------- */
  const FOCUSABLE = 'button:not(:disabled), a[href], input, textarea, [tabindex]:not([tabindex="-1"])';

  function visible(el) {
    const r = el.getBoundingClientRect();
    if (r.width < 2 || r.height < 2) return false;
    const st = getComputedStyle(el);
    return st.visibility !== 'hidden' && st.display !== 'none' && r.bottom > 0 && r.right > 0 && r.top < innerHeight && r.left < innerWidth;
  }

  function scope() {
    const modal = document.querySelector('#modal .md');
    return modal || document;
  }

  function move(dir) {
    const all = [...scope().querySelectorAll(FOCUSABLE)].filter(visible);
    if (!all.length) return;
    const cur = document.activeElement && all.includes(document.activeElement) ? document.activeElement : null;
    if (!cur) { (document.querySelector('.orb, .pw, .ring, .tile.t2, .btn.f') || all[0]).focus(); return; }
    const a = cur.getBoundingClientRect();
    const ax = a.left + a.width / 2, ay = a.top + a.height / 2;
    let best = null, bestScore = Infinity;
    for (const el of all) {
      if (el === cur) continue;
      const b = el.getBoundingClientRect();
      const bx = b.left + b.width / 2, by = b.top + b.height / 2;
      const dx = bx - ax, dy = by - ay;
      const along = dir === 'left' ? -dx : dir === 'right' ? dx : dir === 'up' ? -dy : dy;
      if (along <= 4) continue;
      const across = dir === 'left' || dir === 'right' ? Math.abs(dy) : Math.abs(dx);
      const score = along + across * 2.2;
      if (score < bestScore) { bestScore = score; best = el; }
    }
    if (best) { best.focus({ preventScroll: false }); best.scrollIntoView({ block: 'nearest', inline: 'nearest' }); }
  }

  document.addEventListener('keydown', e => {
    if (!document.body.classList.contains('tv')) return;
    const dir = { ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down' }[e.key];
    if (!dir) return;
    const t = e.target;
    if (t && (t.tagName === 'TEXTAREA' || t.tagName === 'INPUT') && (dir === 'left' || dir === 'right')) return;
    e.preventDefault();
    move(dir);
  }, true);

  // После каждой перерисовки на ТВ держим фокус на кнопке, а не «в пустоте».
  new MutationObserver(() => {
    if (!document.body.classList.contains('tv')) return;
    const a = document.activeElement;
    if (!a || a === document.body || !visible(a)) {
      const first = document.querySelector('#modal .md button, .orb, .pw, .ring, .tile.t2, .btn.f');
      if (first) first.focus({ preventScroll: true });
    }
  }).observe(document.documentElement, { childList: true, subtree: true });
})();
