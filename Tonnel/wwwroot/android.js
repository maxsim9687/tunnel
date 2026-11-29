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

  /* ---------- Пульт Android TV ---------- */
  const FOCUSABLE = 'button:not(:disabled), a[href], input, textarea, [tabindex]:not([tabindex="-1"])';
  const DEFAULT = '#modal .md button, .orb, .pw, .ring, .tile.t2, .btn.f, #main button';
  const isTv = () => document.body.classList.contains('tv');

  // Видимость без учёта экрана: кнопки ниже края списка тоже доступны — к ним прокручиваем.
  function shown(el) {
    if (!el.isConnected || el.getClientRects().length === 0) return false;
    if (el.checkVisibility) return el.checkVisibility({ visibilityProperty: true, opacityProperty: false });
    const st = getComputedStyle(el);
    return st.visibility !== 'hidden' && st.display !== 'none';
  }

  const scope = () => document.querySelector('#modal .md') || document;
  const candidates = () => [...scope().querySelectorAll(FOCUSABLE)].filter(shown);

  function focusEl(el) {
    if (!el) return;
    el.focus({ preventScroll: true });
    el.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }

  function focusDefault() {
    const list = candidates();
    let el = null; // по порядку важности: главная кнопка темы, потом остальные
    for (const sel of DEFAULT.split(',')) { el = [...scope().querySelectorAll(sel.trim())].find(e => list.includes(e)); if (el) break; }
    el = el || list[0];
    focusEl(el);
  }

  /**
   * Ближайшая кнопка в направлении стрелки. Сначала — те, что стоят в той же строке/колонке
   * (перекрываются по другой оси), среди них — самая близкая; иначе — ближайшая по диагонали.
   */
  function move(dir) {
    const all = candidates();
    if (!all.length) return;
    const cur = document.activeElement;
    if (!cur || !all.includes(cur)) { focusDefault(); return; }
    const a = cur.getBoundingClientRect();
    const horiz = dir === 'left' || dir === 'right';
    let best = null, bestScore = Infinity;
    for (const el of all) {
      if (el === cur || el.contains(cur) || cur.contains(el)) continue;
      const b = el.getBoundingClientRect();
      // Насколько кандидат впереди: от края текущей кнопки до ближнего края кандидата.
      const gap = dir === 'right' ? b.left - a.right : dir === 'left' ? a.left - b.right : dir === 'down' ? b.top - a.bottom : a.top - b.bottom;
      const center = dir === 'right' ? b.left + b.width / 2 - (a.left + a.width / 2) : dir === 'left' ? a.left + a.width / 2 - (b.left + b.width / 2)
        : dir === 'down' ? b.top + b.height / 2 - (a.top + a.height / 2) : a.top + a.height / 2 - (b.top + b.height / 2);
      if (gap < -Math.min(a.width, a.height, b.width, b.height) / 2 || center <= 2) continue;
      const overlap = horiz ? Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) : Math.min(a.right, b.right) - Math.max(a.left, b.left);
      const off = horiz ? Math.abs((b.top + b.height / 2) - (a.top + a.height / 2)) : Math.abs((b.left + b.width / 2) - (a.left + a.width / 2));
      const score = (overlap > 0 ? 0 : 100000) + Math.max(0, gap) + (overlap > 0 ? off * 0.3 : off * 2);
      if (score < bestScore) { bestScore = score; best = el; }
    }
    if (best) focusEl(best);
    else if (!horiz) { // дальше кнопок нет — докручиваем список, чтобы был виден край
      const box = cur.closest('.md-b, .list, .body, .g') ;
      if (box) box.scrollBy({ top: dir === 'down' ? 160 : -160 });
    }
  }

  document.addEventListener('keydown', e => {
    if (!isTv()) return;
    const t = e.target;
    const inField = t && (t.tagName === 'TEXTAREA' || t.tagName === 'INPUT');
    // OK на пульте: у кнопок срабатывает само, у остальных элементов с действием — нажимаем.
    if ((e.key === 'Enter' || e.key === ' ') && t && !inField && t.tagName !== 'BUTTON' && t.tagName !== 'A' && t.matches('[data-act]')) {
      e.preventDefault(); t.click(); return;
    }
    const dir = { ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down' }[e.key];
    if (!dir) return;
    // В поле стрелки влево/вправо двигают курсор, а у края текста — уводят к соседней кнопке.
    if (inField && (dir === 'left' || dir === 'right')) {
      const atEdge = dir === 'left' ? t.selectionStart === 0 && t.selectionEnd === 0 : t.selectionStart === t.value.length;
      if (!atEdge) return;
    }
    if (t && t.tagName === 'TEXTAREA' && dir === 'up' && t.selectionStart > 0) return;
    e.preventDefault();
    e.stopPropagation();
    move(dir);
  }, true);

  /*
   * Перерисовка может заменить кнопку, на которой стоял фокус. Запоминаем, что это была за кнопка
   * (действие и его параметры), и после перерисовки ставим фокус на такую же. Раньше фокус
   * от каждого обновления улетал на главную кнопку — пульт «не переключал» кнопки.
   */
  function signature(el) {
    if (!el || el === document.body) return null;
    const attrs = [...el.attributes].filter(a => a.name.startsWith('data-') && a.name !== 'data-bind').map(a => a.name + '=' + a.value).sort().join('&');
    return { tag: el.tagName, id: el.id, cls: el.className && el.className.baseVal === undefined ? String(el.className).split(' ')[0] : '', attrs, text: attrs ? '' : (el.textContent || '').trim().slice(0, 40) };
  }
  function findBySig(sig) {
    if (!sig) return null;
    if (sig.id) { const el = document.getElementById(sig.id); if (el) return el; }
    return [...scope().querySelectorAll(sig.tag)].find(el => {
      const s = signature(el);
      return s.attrs === sig.attrs && s.cls === sig.cls && s.text === sig.text;
    }) || null;
  }

  let shownUpdate = null;
  function hookRender() {
    if (typeof window.render !== 'function' || window.render.__tv) return;
    const orig = window.render;
    const wrapped = function () {
      if (!isTv()) return orig.apply(this, arguments);
      const before = document.activeElement;
      const sig = signature(before);
      const hadModal = !!document.querySelector('#modal .md');
      const r = orig.apply(this, arguments);
      const a = document.activeElement;
      const modal = !!document.querySelector('#modal .md');
      const upd = document.querySelector('#upd .pri');
      const ver = upd && typeof S !== 'undefined' && S.app && S.app.update && S.app.update.version;
      if (modal !== hadModal) focusDefault(); // открылось или закрылось окно
      else if (ver && !modal && ver !== shownUpdate) { shownUpdate = ver; upd.focus({ preventScroll: true }); } // вышло обновление — OK на пульте ставит его
      else if (!a || a === document.body || !a.isConnected || !shown(a)) {
        const same = findBySig(sig);
        if (same && shown(same)) same.focus({ preventScroll: true }); else focusDefault();
      }
      return r;
    };
    wrapped.__tv = true;
    window.render = wrapped;
  }
  // app.js подключается после этого файла — подменяем render, когда он появится.
  document.addEventListener('DOMContentLoaded', () => {
    hookRender();
    // Первый фокус, когда пришло состояние и окно нарисовано.
    const t = setInterval(() => {
      if (!isTv()) return;
      if (document.activeElement === document.body) focusDefault();
      if (document.activeElement !== document.body) clearInterval(t);
    }, 300);
    setTimeout(() => clearInterval(t), 15000);
  });
})();
