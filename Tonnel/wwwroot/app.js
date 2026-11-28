'use strict';
/* Tunnel: общий слой интерфейса. Состояние приходит от программы (C#), темы только рисуют. */

const host = window.chrome && window.chrome.webview;
const $ = (s, r = document) => r.querySelector(s);

const S = {
  status: 'off', error: null, since: 0, isAdmin: false, runMode: 'tun', mixedPort: 0,
  busy: false, pinging: false, autoNow: null, cores: {}, coreDir: '', home: null,
  settings: { theme: 'glass', mode: 'tun', selected: 'auto', bypassRu: true, autoUpdateSubs: true, updateIntervalHours: 0, updateOnStart: true, sendHwid: true },
  servers: [], subs: [], activeSub: '', app: { version: '', update: null, progress: null },
  stats: { up: 0, down: 0, totalUp: 0, totalDown: 0 },
  logs: [], maximized: false,
  ui: { modal: null, addText: '', confirmDel: null, tilesTab: 'now', cmd: '' },
};

function post(type, data) {
  const msg = Object.assign({ type }, data || {});
  if (host) host.postMessage(msg);
  else Demo.handle(msg);
}

/* ---------- помощники для тем ---------- */

const ICONS = {
  pwr: '<path d="M12 3v8"/><path d="M6.3 7.3a8 8 0 1 0 11.4 0"/>',
  logo: '<path d="M4 20V11a8 8 0 0 1 16 0v9"/><path d="M8.5 20v-8a3.5 3.5 0 0 1 7 0v8"/>',
  chev: '<path d="M9 6l6 6-6 6"/>',
  ref: '<path d="M20 12a8 8 0 1 1-2.3-5.7L20 8"/><path d="M20 3v5h-5"/>',
  down: '<path d="M12 4v16M6 14l6 6 6-6"/>',
  up: '<path d="M12 20V4M6 10l6-6 6 6"/>',
  link: '<path d="M10 14a5 5 0 0 0 7 0l3-3a5 5 0 0 0-7-7l-1 1"/><path d="M14 10a5 5 0 0 0-7 0l-3 3a5 5 0 0 0 7 7l1-1"/>',
  gear: '<circle cx="12" cy="12" r="3"/><path d="M12 2v3M12 19v3M4.2 4.2l2.1 2.1M17.7 17.7l2.1 2.1M2 12h3M19 12h3M4.2 19.8l2.1-2.1M17.7 6.3l2.1-2.1"/>',
  clip: '<rect x="8" y="3" width="8" height="4" rx="1"/><path d="M16 5h2a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2h2"/>',
  plus: '<path d="M12 5v14M5 12h14"/>',
  list: '<path d="M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01"/>',
  shield: '<path d="M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z"/>',
  folder: '<path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/>',
  x: '<path d="M6 6l12 12M18 6L6 18"/>',
};

const PARTS = new Map();

const H = {
  esc(s) {
    return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  },
  icon(name, size = 18, extra = '') {
    return `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" ${extra}>${ICONS[name] || ''}</svg>`;
  },
  num(v, digits = 1) {
    return v.toLocaleString('ru-RU', { maximumFractionDigits: digits, minimumFractionDigits: v > 0 && v < 10 ? digits : 0 });
  },
  /** Скорость в битах: «48,2» и «Мбит/с». */
  speed(bytesPerSec) {
    const bits = (bytesPerSec || 0) * 8;
    if (bits >= 1e6) return { n: H.num(bits / 1e6), u: 'Мбит/с' };
    return { n: H.num(bits / 1e3, 0), u: 'Кбит/с' };
  },
  bytes(n) {
    n = n || 0;
    if (n >= 1024 ** 3) return H.num(n / 1024 ** 3) + ' ГБ';
    if (n >= 1024 ** 2) return H.num(n / 1024 ** 2, 0) + ' МБ';
    return H.num(n / 1024, 0) + ' КБ';
  },
  gb(n) { return H.num((n || 0) / 1024 ** 3); },
  dur(ms) {
    if (!ms || ms < 0) return '00:00:00';
    const s = Math.floor(ms / 1000), h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60), x = s % 60;
    return [h, m, x].map(v => String(v).padStart(2, '0')).join(':');
  },
  ago(ts) {
    if (!ts) return 'не обновлялась';
    const m = Math.round((Date.now() - ts) / 60000);
    if (m < 1) return 'обновлена только что';
    if (m < 60) return `обновлена ${m} мин назад`;
    const h = Math.round(m / 60);
    if (h < 48) return `обновлена ${h} ч назад`;
    return `обновлена ${Math.round(h / 24)} дн. назад`;
  },
  until(ts) {
    if (!ts) return '';
    const m = Math.round((ts - Date.now()) / 60000);
    if (m <= 1) return 'следующее обновление скоро';
    if (m < 60) return `следующее через ${m} мин`;
    return `следующее через ${Math.round(m / 60)} ч`;
  },
  date(unix) {
    return unix ? new Date(unix * 1000).toLocaleDateString('ru-RU', { day: 'numeric', month: 'long' }) : '';
  },
  ping(p) { return p == null ? '—' : p < 0 ? 'нет' : String(p); },
  pingMs(p) { return p == null ? '—' : p < 0 ? 'нет ответа' : `${p} мс`; },
  on() { return S.status === 'on'; },
  busyStatus() { return S.status === 'connecting'; },
  statusWord() {
    return { on: 'Подключено', connecting: 'Подключение…', error: 'Ошибка', off: 'Отключено' }[S.status] || 'Отключено';
  },
  modeWord(m = S.settings.mode) { return m === 'tun' ? 'TUN' : 'Системный прокси'; },
  usable() { return S.servers.filter(s => !s.unsupported); },
  byTag(tag) { return S.servers.find(s => s.tag === tag); },
  /**
   * Название сервера как у провайдера, но без флагов-эмодзи (Windows их не рисует):
   * «Albania 🇦🇱 → [🍿 YouTube без рекламы]» → имя «Albania», пометка «🍿 YouTube без рекламы».
   */
  parts(s) {
    const key = s.tag + '|' + s.name;
    if (PARTS.has(key)) return PARTS.get(key);
    let name = String(s.name || '').replace(/[\u{1F1E6}-\u{1F1FF}]{2}/gu, '').replace(/\s{2,}/g, ' ').trim();
    let label = '';
    const arrow = name.search(/→|->|»/);
    if (arrow >= 0) {
      label = name.slice(arrow).replace(/^(→|->|»)\s*/, '').replace(/^\[\s*/, '').replace(/\s*\]/, '').trim();
      name = name.slice(0, arrow).trim();
    }
    let icon = '';
    const lead = /^\s*(\p{Extended_Pictographic}️?)\s*/u;
    const m = name.match(lead);
    if (m) { icon = m[1]; name = name.slice(m[0].length).trim(); }
    if (!icon && !s.cc) { const m2 = label.match(lead); if (m2) icon = m2[1]; }
    const r = { name: name || s.host || '—', label, icon };
    PARTS.set(key, r);
    return r;
  },
  /** Флаг страны рисунком; без страны — значок из названия («🚀», «🤖») или код. */
  flag(s, cls = 'flag') {
    if (!s) return '';
    if (s.tag === 'auto') return `<span class="${cls} emo" aria-hidden="true">★</span>`;
    const f = FLAGS.svg(s.cc, cls);
    if (f) return f;
    const p = H.parts(s);
    return p.icon ? `<span class="${cls} emo" aria-hidden="true">${H.esc(p.icon)}</span>` : `<span class="${cls} none" aria-hidden="true">${H.esc(s.cc || '··')}</span>`;
  },
  title(s) { return H.esc(H.parts(s).name); },
  /** Вторая строка: пометка провайдера или протокол. */
  hint(s) { const p = H.parts(s); return H.esc(s.unsupported || (p.label ? `${p.label} · ${s.proto}` : s.proto) || ''); },

  /** Текущий сервер; для «Авто» — тот, что ядро выбрало сейчас. */
  current() {
    const sel = S.settings.selected;
    if (sel && sel !== 'auto') {
      const s = H.byTag(sel);
      if (s) return Object.assign({ isAuto: false }, s, { name: H.parts(s).name, label: H.parts(s).label });
    }
    const now = S.autoNow && H.byTag(S.autoNow);
    const best = now || H.usable().filter(s => s.ping > 0).sort((a, b) => a.ping - b.ping)[0];
    return {
      isAuto: true, tag: best ? best.tag : 'auto', name: best ? `Авто · ${H.parts(best).name}` : 'Авто', cc: best ? best.cc : '', label: '',
      country: best ? best.country : '', lon: best ? best.lon : null, lat: best ? best.lat : null,
      proto: best ? best.proto : 'самый быстрый', ping: best ? best.ping : null,
    };
  },
  /** Главная подписка для карточек: первая с лимитом трафика или сроком. */
  sub() {
    // Активная подписка: её серверы, трафик и срок показываются во всех темах.
    return S.subs.find(s => s.id === S.activeSub) || S.subs[0] || null;
  },
  /** Переключатель подписок (если их больше одной). */
  subTabs(cls = '') {
    if (S.subs.length < 2) return '';
    return `<div class="subtabs ${cls}" role="tablist" aria-label="Подписки" data-keep="subtabs">${S.subs.map(s => {
      const on = s.id === (H.sub() || {}).id;
      return `<button role="tab" aria-selected="${on}" class="${on ? 'on' : ''}" data-act="useSub" data-id="${s.id}" title="${H.esc(s.name)}">${H.esc(s.name)}</button>`;
    }).join('')}</div>`;
  },
  subInfo(sub) {
    if (!sub) return { has: false, used: '0', total: '∞', pct: 0, days: null, left: '', until: '' };
    const pct = sub.total > 0 ? Math.min(100, Math.round(sub.used / sub.total * 100)) : 0;
    const days = sub.expire > 0 ? Math.max(0, Math.ceil((sub.expire * 1000 - Date.now()) / 86400000)) : null;
    return {
      has: true, name: sub.name, pct, days,
      used: H.gb(sub.used), total: sub.total > 0 ? H.gb(sub.total) : '∞',
      left: sub.total > 0 ? H.gb(Math.max(0, sub.total - sub.used)) + ' ГБ' : 'без лимита',
      until: sub.expire > 0 ? H.date(sub.expire) : 'бессрочно',
    };
  },
  /** Кнопки окна: у каждой темы свой рисунок. */
  wc() {
    const t = S.settings.theme, max = S.maximized;
    const lbl = { min: 'Свернуть', max: max ? 'Восстановить' : 'Развернуть', close: 'Закрыть' };
    const svg = (w, body, sw = 1) => `<svg width="${w}" height="${w}" viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="${sw}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${body}</svg>`;
    const shapes = {
      min: '<path d="M2 6h8"/>',
      max: max ? '<rect x="2" y="4" width="6" height="6" rx="1"/><path d="M4 4V2.5A.5.5 0 0 1 4.5 2H9.5a.5.5 0 0 1 .5.5v5a.5.5 0 0 1-.5.5H8"/>' : '<rect x="2" y="2" width="8" height="8" rx="1"/>',
      close: '<path d="M2.5 2.5l7 7M9.5 2.5l-7 7"/>',
    };
    let icons;
    if (t === 'terminal') icons = { min: '[_]', max: max ? '[=]' : '[□]', close: '[×]' };
    else if (t === 'glass') icons = { min: svg(12, shapes.min, 1.6), max: svg(12, shapes.max, 1.6), close: svg(12, shapes.close, 1.6) };
    else if (t === 'oled') icons = { min: svg(11, shapes.min, .9), max: svg(11, shapes.max, .9), close: svg(11, shapes.close, .9) };
    else if (t === 'tiles') icons = { min: svg(12, '<path d="M1.5 6h9"/>', 1.4), max: svg(12, max ? '<rect x="2.5" y="2.5" width="7" height="7"/>' : '<rect x="1.5" y="1.5" width="9" height="9"/>', 1.4), close: svg(12, '<path d="M2 2l8 8M10 2l-8 8"/>', 1.4) };
    else icons = { min: svg(12, shapes.min, 1.4), max: svg(12, shapes.max, 1.4), close: svg(12, shapes.close, 1.4) };
    const b = k => `<button class="wcb wc-${k}" data-act="win" data-a="${k}" aria-label="${lbl[k]}" title="${lbl[k]}">${icons[k]}</button>`;
    return `<span class="wc">${b('min')}${b('max')}${b('close')}</span>`;
  },
  banner() {
    const e = S.error;
    if (!e) return '';
    let acts = '';
    if (e.code === 'needVpn') acts = `<button data-act="toggle">Подключить</button>`;
    else if (e.code === 'needService' || e.code === 'serviceDown') acts = `<button data-act="installService" ${(S.service || {}).busy ? 'disabled' : ''}>${e.code === 'needService' ? 'Установить службу TUN' : 'Переустановить службу'}</button><button data-act="mode" data-mode="proxy">Системный прокси</button>`;
    else if (e.code === 'needAdmin') acts = `<button data-act="elevate">Перезапустить от администратора</button><button data-act="mode" data-mode="proxy">Системный прокси</button>`;
    else if (e.code === 'noCore') acts = `<button data-act="openCoreDir">Открыть папку ядер</button>`;
    else if (e.code === 'noServers') acts = `<button data-act="modal" data-m="subs">Добавить подписку</button>`;
    else acts = `<button data-act="toggle">Повторить</button>`;
    return `<div class="bn" role="alert"><span>${H.esc(e.text)}</span>${acts}<button class="bn-x" data-act="clearError" aria-label="Скрыть">${H.icon('x', 14)}</button></div>`;
  },
  empty() { return S.servers.length === 0; },
};

/* ---------- отрисовка ---------- */

let lastBg = null, lastTheme = null;

/**
 * Перерисовка. Новую разметку не вставляем поверх старой, а аккуратно сверяем с ней (morph):
 * меняются только отличающиеся узлы. Поэтому не сбрасываются прокрутка, фокус, наведение
 * и не перезапускаются анимации — окно не «моргает» от каждого обновления пинга.
 */
function render() {
  const key = THEMES[S.settings.theme] ? S.settings.theme : 'glass';
  const theme = THEMES[key];
  document.body.classList.toggle('maxed', !!S.maximized);
  document.body.classList.toggle('proxy-only', !!S.proxyOnly);
  document.body.classList.toggle('tv', !!S.tv);
  if (S.platform) document.body.classList.add('p-' + S.platform);
  if (lastBg !== theme.bg) { lastBg = theme.bg; post('themeBg', { bg: theme.bg }); }

  const main = $('#main');
  if (lastTheme !== key) {
    // Смена темы: новое окно целиком и анимация появления.
    document.body.className = 't-' + key + (S.maximized ? ' maxed' : '') + (S.proxyOnly ? ' proxy-only' : '') + (S.platform ? ' p-' + S.platform : '') + (S.tv ? ' tv' : '');
    main.innerHTML = theme.render(S, H);
    main.classList.remove('enter');
    void main.offsetWidth;
    main.classList.add('enter');
    lastTheme = key;
  } else {
    morphInto(main, theme.render(S, H));
  }
  morphInto($('#upd'), updChip());
  morphInto($('#modal'), S.ui.modal ? Modals[S.ui.modal]() : '');
  updateBinds();
  if (theme.after) theme.after(S, H);
}

function morphInto(container, html) {
  const next = document.createElement('div');
  next.innerHTML = html;
  morphChildren(container, next);
}

function morphChildren(from, to) {
  const a = Array.from(from.childNodes), b = Array.from(to.childNodes);
  for (let i = 0; i < b.length; i++) {
    if (i < a.length) morphNode(a[i], b[i]);
    else from.appendChild(b[i]);
  }
  for (let i = b.length; i < a.length; i++) a[i].remove();
}

function morphNode(from, to) {
  if (from.nodeType !== to.nodeType || from.nodeName !== to.nodeName) { from.replaceWith(to); return; }
  if (from.nodeType === 3 || from.nodeType === 8) {
    if (from.nodeValue !== to.nodeValue) from.nodeValue = to.nodeValue;
    return;
  }
  if (from.nodeType !== 1) return;
  for (const at of Array.from(from.attributes)) if (!to.hasAttribute(at.name)) from.removeAttribute(at.name);
  for (const at of Array.from(to.attributes)) if (from.getAttribute(at.name) !== at.value) from.setAttribute(at.name, at.value);
  if (from.dataset.bind) return; // живые цифры обновляет updateBinds
  if (from.tagName === 'TEXTAREA' || from.tagName === 'INPUT') {
    const v = from.tagName === 'TEXTAREA' ? to.textContent : to.getAttribute('value') || '';
    if (document.activeElement !== from && from.value !== v) from.value = v;
    return;
  }
  if (from.id === 'log' && from.childElementCount && THEMES.terminal.onLog) return; // журнал дописывается сам
  morphChildren(from, to);
}

// Волна от нажатия: рисуется поверх кнопки, поэтому не мешает разметке.
document.addEventListener('pointerdown', e => {
  const el = e.target.closest('button:not(:disabled), [data-act]');
  if (!el || el.closest('.wc') || el.classList.contains('pin') || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  const r = el.getBoundingClientRect();
  if (r.width < 24 || r.height < 20) return;
  const cs = getComputedStyle(el);
  const box = document.createElement('div');
  box.className = 'rp-box';
  Object.assign(box.style, { left: r.left + 'px', top: r.top + 'px', width: r.width + 'px', height: r.height + 'px', borderRadius: cs.borderRadius });
  const dot = document.createElement('i');
  const size = Math.max(r.width, r.height) * 2.2;
  Object.assign(dot.style, { width: size + 'px', height: size + 'px', left: (e.clientX - r.left - size / 2) + 'px', top: (e.clientY - r.top - size / 2) + 'px' });
  box.appendChild(dot);
  document.body.appendChild(box);
  setTimeout(() => box.remove(), 650);
});

/** Живые цифры (скорость, время) обновляем без перерисовки всего окна. */
const BINDS = {
  uptime: () => H.dur(S.status === 'on' ? Date.now() - S.since : 0),
  // Короткий таймер (OLED): до часа «мм:сс», дальше «ч:мм:сс» — чтобы было видно, что время идёт.
  uptimeShort: () => {
    const ms = S.status === 'on' ? Date.now() - S.since : 0;
    const s = Math.max(0, Math.floor(ms / 1000)), h = Math.floor(s / 3600);
    const mm = String(Math.floor(s % 3600 / 60)).padStart(2, '0'), ss = String(s % 60).padStart(2, '0');
    return h > 0 ? `${h}:${mm}:${ss}` : `${mm}:${ss}`;
  },
  downN: () => H.speed(S.stats.down).n,
  downU: () => H.speed(S.stats.down).u,
  upN: () => H.speed(S.stats.up).n,
  upU: () => H.speed(S.stats.up).u,
  down: () => { const s = H.speed(S.stats.down); return `${s.n} ${s.u}`; },
  up: () => { const s = H.speed(S.stats.up); return `${s.n} ${s.u}`; },
  totalDown: () => H.bytes(S.stats.totalDown),
  totalUp: () => H.bytes(S.stats.totalUp),
};

function updateBinds() {
  document.querySelectorAll('[data-bind]').forEach(el => {
    const f = BINDS[el.dataset.bind];
    if (f) { const v = f(); if (el.textContent !== v) el.textContent = v; }
  });
}
setInterval(updateBinds, 1000);

/* ---------- окна: подписки, серверы, настройки ---------- */

function modalFrame(title, body, wide) {
  return `<div class="ov" data-act="overlay">
    <div class="md${wide ? ' md-wide' : ''}" role="dialog" aria-modal="true" aria-label="${H.esc(title)}">
      <div class="md-h"><b>${H.esc(title)}</b><button class="md-x" data-act="closeModal" aria-label="Закрыть">${H.icon('x', 16)}</button></div>
      <div class="md-b" data-keep="modal">${body}</div>
    </div></div>`;
}

function toggle(key, label, hint) {
  const on = !!S.settings[key];
  return `<div class="row-set"><div><div>${H.esc(label)}</div>${hint ? `<div class="hint">${H.esc(hint)}</div>` : ''}</div>
    <button class="sw${on ? ' on' : ''}" role="switch" aria-checked="${on}" aria-label="${H.esc(label)}" data-act="set" data-key="${key}" data-val="${!on}"></button></div>`;
}

const Modals = {
  subs() {
    const list = S.subs.map(s => {
      const i = H.subInfo(s);
      const meta = [
        s.manual ? `ключей: ${s.count}` : `серверов: ${s.count}`,
        s.total > 0 ? `${i.used} из ${i.total} ГБ` : (s.manual ? '' : 'трафик без лимита'),
        s.expire > 0 ? `до ${i.until}` : '',
        s.manual ? '' : H.ago(s.updatedAt),
        s.nextAt ? H.until(s.nextAt) : '',
      ].filter(Boolean).join(' · ');
      const del = S.ui.confirmDel === s.id
        ? `<button class="danger" data-act="removeSub" data-id="${s.id}">Точно удалить?</button>`
        : `<button data-act="askDel" data-id="${s.id}">Удалить</button>`;
      const active = s.id === (H.sub() || {}).id;
      return `<div class="sub${active ? ' on' : ''}">
        <div class="sub-t"><div class="sub-h"><b>${H.esc(s.name)}</b>${active ? '<span class="badge">Используется</span>' : ''}</div>${s.total > 0 ? `<div class="bar"><i style="width:${i.pct}%"></i></div>` : ''}<div class="hint">${H.esc(meta)}</div>
        ${s.error ? `<div class="err">${H.esc(s.error)}</div>` : ''}
        ${s.announce ? `<div class="announce">${H.esc(s.announce)}</div>` : ''}</div>
        <div class="sub-a">${active ? '' : `<button class="use" data-act="useSub" data-id="${s.id}">Использовать</button>`}${s.manual ? '' : `<button data-act="updateSub" data-id="${s.id}" ${S.busy ? 'disabled' : ''}>Обновить</button>`}
        ${s.support ? `<button data-act="openUrl" data-url="${H.esc(s.support)}">Поддержка</button>` : ''}
        ${s.web ? `<button data-act="openUrl" data-url="${H.esc(s.web)}">Сайт</button>` : ''}${del}</div>
      </div>`;
    }).join('');
    return modalFrame('Подписки', `
      ${list || '<p class="hint">Подписок пока нет. Ссылку на подписку выдаёт Telegram-бот после оплаты.</p>'}
      <label for="addText" class="lab">Ссылка на подписку или ключи</label>
      <textarea id="addText" rows="3" spellcheck="false" placeholder="https://…/sub/…  ·  vless://…  ·  hysteria2://…  ·  [Interface]…">${H.esc(S.ui.addText)}</textarea>
      <div class="btns">
        <button data-act="paste">${H.icon('clip', 16)}Вставить из буфера</button>
        <button class="pri" data-act="add" ${S.busy ? 'disabled' : ''}>${S.busy ? 'Загружаю…' : 'Добавить'}</button>
      </div>
      <p class="hint">Подходят https-подписки (список ключей, JSON sing-box или Xray), ключи vless, vmess, trojan, ss, hysteria, hysteria2, tuic, wireguard, socks, anytls и файл WireGuard .conf целиком. Серверы с XHTTP работают через ядро Xray.</p>`);
  },

  servers() {
    const sel = S.settings.selected;
    const row = (s) => {
      const on = sel === s.tag;
      const dis = s.unsupported ? 'disabled' : '';
      return `<button class="srv${on ? ' on' : ''}" data-act="select" data-tag="${s.tag}" ${dis} title="${H.esc(s.unsupported || s.host)}">
        ${H.flag(s)}
        <span class="srv-n"><b>${H.title(s)}</b><span class="hint">${H.hint(s)}</span></span>
        <span class="srv-p">${H.pingMs(s.ping)}</span></button>`;
    };
    const auto = { tag: 'auto', cc: 'A', name: 'Авто', proto: 'самый быстрый сервер, проверка раз в 5 минут', ping: null };
    return modalFrame('Серверы', `
      <div class="btns"><button data-act="ping" ${S.pinging ? 'disabled' : ''}>${H.icon('ref', 16)}${S.pinging ? 'Проверяю…' : 'Проверить пинг'}</button>
      <button data-act="modal" data-m="subs">${H.icon('link', 16)}Подписки</button></div>
      <div class="srvs">${row(auto)}${S.servers.map(row).join('') || '<p class="hint">Серверов нет: добавьте подписку.</p>'}</div>`);
  },

  settings() {
    const st = S.settings;
    const themes = Object.entries(THEMES).map(([k, t]) =>
      `<button class="th${st.theme === k ? ' on' : ''}" data-act="set" data-key="theme" data-val='"${k}"'>
        <span class="th-sw" style="background:${t.swatch}"></span><span>${H.esc(t.name)}</span></button>`).join('');
    const ivs = [[0, 'Как задаёт подписка'], [1, '1 ч'], [3, '3 ч'], [6, '6 ч'], [12, '12 ч'], [24, '24 ч']]
      .map(([v, l]) => `<button class="chip${(st.updateIntervalHours || 0) === v ? ' on' : ''}" data-act="set" data-key="updateIntervalHours" data-val="${v}">${l}</button>`).join('');
    const c = S.cores || {};
    return modalFrame('Настройки', `
      <section><h3>Оформление</h3><div class="ths">${themes}</div></section>

      <section><h3>Подключение</h3>
        <div class="seg2">
          <button class="${st.mode === 'tun' ? 'on' : ''}" data-act="mode" data-mode="tun"><b>TUN</b><span class="hint">${S.platform === 'android' ? 'VPN для всего устройства: все приложения и игры.' : 'Весь трафик компьютера. Без прав администратора — через службу TUN.'}</span></button>
          <button class="${st.mode === 'proxy' ? 'on' : ''}" data-act="mode" data-mode="proxy"><b>Системный прокси</b><span class="hint">Браузеры и большинство программ. Права не нужны.</span></button>
        </div>
        ${toggle('bypassRu', 'Российские сайты напрямую', 'Сайты в зоне .ru и российские сервисы открываются без VPN.')}
        ${toggle('autoConnect', 'Подключаться при запуске программы')}
      </section>

      <section><h3>Подписки</h3>
        ${toggle('autoUpdateSubs', 'Автообновление подписок', 'Список серверов, трафик и срок обновляются в фоне.')}
        <div class="row-set col"><div>Как часто обновлять</div><div class="chips">${ivs}</div>
          <div class="hint">«Как задаёт подписка» — интервал, который прислала панель бота, обычно 12 часов.</div></div>
        ${toggle('updateOnStart', 'Обновлять при запуске программы')}
        ${toggle('sendHwid', 'Отправлять ID устройства', 'Нужно, если у подписки лимит устройств. Уходит анонимный хэш, без имени компьютера.')}
        <div class="btns"><button data-act="updateAll" ${S.busy ? 'disabled' : ''}>${H.icon('ref', 16)}${S.busy ? 'Обновляю…' : 'Обновить все сейчас'}</button></div>
      </section>

      ${S.platform === 'android' ? '' : S.proxyOnly ? `<section><h3>Версия</h3><p class="hint">Это Tunnel Proxy: только системный прокси, права администратора не нужны. Режим TUN (весь трафик, игры) есть в обычной версии Tunnel на vpn.maxsim.space.</p></section>` : serviceSection()}

      ${updateSection()}

      ${S.platform === 'android' ? '' : `<section><h3>Программа</h3>
        ${toggle('autoStart', 'Запускать вместе с Windows')}
        ${toggle('closeToTray', 'Сворачивать в трей при закрытии окна')}
        <div class="btns"><button data-act="win" data-a="quit">Выйти из программы</button></div>
      </section>`}

      ${S.platform === 'android' ? `<section><h3>Ядро</h3>
        <div class="row-set"><div>sing-box</div><div class="hint">${H.esc(c.singBox || '')}</div></div>
        <div class="row-set"><div>Xray (для XHTTP)</div><div class="hint">${c.xrayFound ? 'есть' : 'нет для этого устройства'}</div></div>
      </section>` : `<section><h3>Ядра</h3>
        <div class="row-set"><div>sing-box</div><div class="hint">${c.singFound ? H.esc(c.singBox || 'найдено') : 'не найдено'}</div></div>
        <div class="row-set"><div>Xray (для XHTTP)</div><div class="hint">${c.xrayFound ? H.esc(c.xray || 'найдено') : 'не найдено'}</div></div>
        <div class="row-set"><div>Права администратора</div><div class="hint">${S.isAdmin ? 'есть' : 'нет'}</div></div>
        <div class="btns"><button data-act="openCoreDir">${H.icon('folder', 16)}Открыть папку ядер</button>
        ${S.isAdmin ? '' : '<button data-act="elevate">Перезапустить от администратора</button>'}</div>
        <p class="hint">Папка ядер: ${H.esc(S.coreDir)}. Туда нужно положить sing-box.exe и xray.exe (скрипт scripts\\get-cores.ps1 скачает их сам).</p>
      </section>`}`, true);
  },
};

/** Служба TUN: ставится один раз с разрешением Windows, дальше TUN работает без прав администратора. */
function serviceSection() {
  const s = S.service || {};
  const status = s.busy ? 'ждём разрешения Windows…' : s.installed ? `установлена${s.version ? ', версия ' + s.version : ''}` : 'не установлена';
  return `<section><h3>Служба TUN</h3>
    <div class="row-set"><div>Состояние</div><div class="hint">${H.esc(status)}</div></div>
    <p class="hint">Служба нужна, чтобы режим TUN работал без прав администратора — как у Amnezia. Windows спросит разрешение один раз, при установке.${S.isAdmin ? ' Сейчас программа запущена от администратора, поэтому TUN работает и без службы.' : ''}</p>
    <div class="btns">
      <button class="${s.installed ? '' : 'pri'}" data-act="installService" ${s.busy ? 'disabled' : ''}>${s.installed ? 'Переустановить службу' : 'Установить службу TUN'}</button>
      ${s.installed ? `<button data-act="removeService" ${s.busy ? 'disabled' : ''}>Удалить службу</button>` : ''}
    </div>
  </section>`;
}

/** Обновление программы: раздел в настройках и плашка в углу окна. */
function updateSection() {
  const a = S.app || {}, u = a.update;
  const status = a.checking ? 'проверяю…' : a.progress != null ? `скачиваю ${Math.round(a.progress * 100)}%`
    : u ? `доступна версия ${u.version}` : a.error ? 'не удалось проверить' : a.checkedAt ? `последняя, проверено в ${a.checkedAt}` : '';
  return `<section><h3>Обновления</h3>
    <div class="row-set"><div>Tunnel ${H.esc(a.version || '')}</div><div class="hint">${H.esc(status)}</div></div>
    ${a.progress != null ? `<div class="bar"><i style="width:${Math.round(a.progress * 100)}%"></i></div>` : ''}
    ${u && u.notes ? `<div class="announce">Что нового в ${H.esc(u.version)}:\n${H.esc(u.notes)}</div>` : ''}
    ${toggle('autoCheckUpdates', 'Проверять обновления автоматически', 'Раз в 6 часов на сайте vpn.maxsim.space. Установщик сверяется по контрольной сумме.')}
    <div class="btns">${u
      ? `<button class="pri" data-act="installUpdate" ${a.progress != null ? 'disabled' : ''}>Обновить до ${H.esc(u.version)}${u.size ? ` · ${Math.round(u.size / 1048576)} МБ` : ''}</button>`
      : `<button data-act="checkUpdate" ${a.checking ? 'disabled' : ''}>${H.icon('ref', 16)}Проверить обновления</button>`}</div>
  </section>`;
}

function updChip() {
  const a = S.app || {}, u = a.update;
  if (!u || (S.ui.updLater && a.progress == null)) return '';
  if (a.progress != null) {
    const p = Math.round(a.progress * 100);
    return `<div class="upd" role="status"><span>Скачиваю обновление ${H.esc(u.version)} · ${p}%</span><div class="bar"><i style="width:${p}%"></i></div></div>`;
  }
  return `<div class="upd" role="status"><span>Доступна версия ${H.esc(u.version)}</span>
    <button class="pri" data-act="installUpdate">Обновить</button>
    <button class="x" data-act="updLater" aria-label="Напомнить позже">${H.icon('x', 14)}</button></div>`;
}

/* ---------- действия ---------- */

const ACTS = {
  toggle: () => post('toggle'),
  connect: () => post('connect'),
  disconnect: () => post('disconnect'),
  select: d => { S.settings.selected = d.tag; post('select', { tag: d.tag }); if (S.ui.modal === 'servers') S.ui.modal = null; render(); },
  mode: d => { S.settings.mode = d.mode; post('mode', { mode: d.mode }); render(); },
  modal: d => { S.ui.modal = d.m; S.ui.confirmDel = null; render(); const f = $('#addText'); if (f && d.m === 'subs') f.focus(); },
  closeModal: () => { S.ui.modal = null; render(); },
  overlay: (d, el, e) => { if (e.target === el) { S.ui.modal = null; render(); } },
  add: () => post('addSub', { text: S.ui.addText }),
  paste: () => post('paste'),
  updateSub: d => post('updateSub', { id: d.id }),
  updateAll: () => post('updateAll'),
  askDel: d => { S.ui.confirmDel = d.id; render(); },
  useSub: d => { if (S.activeSub === d.id) return; S.activeSub = d.id; post('useSub', { id: d.id }); render(); },
  removeSub: d => { S.ui.confirmDel = null; post('removeSub', { id: d.id }); },
  ping: () => post('ping'),
  set: d => {
    const val = JSON.parse(d.val);
    S.settings[d.key] = val;
    post('setting', { key: d.key, value: val });
    render();
  },
  win: d => post('win', { a: d.a }),
  elevate: () => post('elevate'),
  clearError: () => { S.error = null; post('clearError'); render(); },
  openCoreDir: () => post('openCoreDir'),
  openUrl: d => post('openUrl', { url: d.url }),
  checkUpdate: () => post('checkUpdate'),
  installService: () => post('installService'),
  removeService: () => post('removeService'),
  installUpdate: () => { S.ui.updLater = false; post('installUpdate'); },
  updLater: () => { S.ui.updLater = true; render(); },
  tab: d => {
    if (S.ui.tilesTab === d.tab) return;
    S.ui.tilesTab = d.tab;
    const body = document.querySelector('.t-tiles .body');
    if (body) body.innerHTML = ''; // новые плитки «переворачиваются» при смене раздела
    render();
  },
};

document.addEventListener('click', e => {
  const el = e.target.closest('[data-act]');
  if (!el || el.disabled) return;
  const f = ACTS[el.dataset.act];
  if (!f) return;
  if (el.dataset.act !== 'overlay') e.preventDefault();
  f(el.dataset, el, e);
});

// Перетаскивание окна за заголовок и разворот двойным щелчком.
document.addEventListener('mousedown', e => {
  if (e.button !== 0) return;
  if (!e.target.closest('[data-drag]') || e.target.closest('button,a,input,textarea,[data-act]')) return;
  post('win', { a: 'drag' });
});
document.addEventListener('dblclick', e => {
  if (e.target.closest('[data-drag]') && !e.target.closest('button,a,input,textarea,[data-act]')) post('win', { a: 'max' });
});

document.addEventListener('input', e => {
  if (e.target.id === 'addText') S.ui.addText = e.target.value;
  if (e.target.id === 'cmd') S.ui.cmd = e.target.value;
});

document.addEventListener('keydown', e => {
  const inField = /^(INPUT|TEXTAREA)$/.test(document.activeElement && document.activeElement.tagName);
  if (e.key === 'Escape' && S.ui.modal) { S.ui.modal = null; render(); return; }
  if (e.key === 'F5') { e.preventDefault(); post('toggle'); return; }
  if (e.key === 'F2') { e.preventDefault(); ACTS.modal({ m: 'subs' }); return; }
  if (e.key === 'F3') { e.preventDefault(); ACTS.modal({ m: 'servers' }); return; }
  if (e.key === 'F4') { e.preventDefault(); post('ping'); return; }
  if (e.key === 'F6') { e.preventDefault(); post('updateAll'); return; }
  if (e.key === 'F9') { e.preventDefault(); ACTS.modal({ m: 'settings' }); return; }
  if (e.key === 'Enter' && e.target.id === 'cmd') { e.preventDefault(); Terminal.run(e.target.value); return; }
  if (e.key === 'Enter' && e.target.id === 'addText' && !e.shiftKey) { e.preventDefault(); ACTS.add(); return; }
  // Ctrl+V вне полей — сразу открыть добавление подписки из буфера.
  if (!inField && e.ctrlKey && (e.key === 'v' || e.key === 'м')) { e.preventDefault(); ACTS.modal({ m: 'subs' }); post('paste'); }
});

/* ---------- сообщения от программы ---------- */

function onHost(m) {
  switch (m.type) {
    case 'state': {
      const ui = S.ui, logs = S.logs, stats = S.stats, maximized = S.maximized, prev = S.status, prevSince = S.since;
      if (prev !== m.status) flash(m.status);
      // Время подключения всегда должно быть: если программа его не прислала или прислала странное,
      // считаем от прошлого значения или от текущего момента, а не показываем застывшие нули.
      if (m.status === 'on' && (!m.since || m.since > Date.now() + 5000)) m.since = prev === 'on' && prevSince ? prevSince : Date.now();
      Object.assign(S, m);
      delete S.type;
      S.ui = ui; S.logs = logs; S.stats = stats; S.maximized = maximized;
      if (S.status !== 'on') S.stats = { up: 0, down: 0, totalUp: 0, totalDown: 0 };
      render();
      break;
    }
    case 'stats':
      S.stats = m;
      updateBinds();
      if (THEMES[S.settings.theme] && THEMES[S.settings.theme].onStats) THEMES[S.settings.theme].onStats(S, H);
      break;
    case 'log':
      if (m.reset) { S.logs = []; const l = document.getElementById('log'); if (l) l.innerHTML = ''; }
      S.logs.push(...m.lines);
      if (S.logs.length > 500) S.logs.splice(0, S.logs.length - 500);
      if (THEMES[S.settings.theme] && THEMES[S.settings.theme].onLog) THEMES[S.settings.theme].onLog(S, H, m.lines);
      break;
    case 'toast':
      toast(m.text, m.kind);
      if (m.kind === 'ok' && S.ui.modal === 'subs') { S.ui.addText = ''; render(); }
      break;
    case 'clipboard':
      S.ui.addText = (m.text || '').trim();
      if (!S.ui.modal) S.ui.modal = 'subs';
      render();
      break;
    case 'importAsk':
      S.ui.addText = m.text || '';
      S.ui.modal = 'subs';
      render();
      toast('Проверьте ссылку и нажмите «Добавить».');
      break;
    case 'updProgress':
      S.app.progress = m.p;
      render();
      break;
    case 'win':
      S.maximized = !!m.maximized;
      render();
      break;
  }
}

/** Короткая анимация при смене статуса: вспышка при подключении, затухание при отключении. */
let flashTimer = 0;
function flash(status) {
  document.body.dataset.flash = status;
  clearTimeout(flashTimer);
  flashTimer = setTimeout(() => { delete document.body.dataset.flash; }, 1400);
}

let toastTimer = 0;
function toast(text, kind) {
  const t = $('#toast');
  t.textContent = text;
  t.className = 'show ' + (kind || '');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { t.className = ''; }, kind === 'error' ? 6000 : 3500);
}

/* ---------- командная строка темы «Терминал» ---------- */

const Terminal = {
  say(...lines) {
    const t = new Date().toTimeString().slice(0, 8);
    const out = lines.map(l => `${t} ${l}`);
    S.logs.push(...out);
    if (S.settings.theme === 'terminal') THEMES.terminal.onLog(S, H, out);
  },
  run(raw) {
    const line = (raw || '').trim();
    S.ui.cmd = '';
    if (!line) { render(); return; }
    const [cmd, ...rest] = line.split(/\s+/);
    const arg = rest.join(' ');
    Terminal.say('> ' + line);
    switch (cmd.toLowerCase()) {
      case 'help': case '?':
        Terminal.say('connect [сервер]  подключиться', 'disconnect  отключиться', 'use <сервер|auto>  выбрать сервер',
          'mode tun|proxy  режим', 'ping  проверить пинг', 'update  обновить подписки', 'add <ссылка>  добавить подписку',
          'theme terminal|route|glass|oled|tiles  оформление', 'sub <номер|название>  выбрать подписку', 'subs | servers | settings  открыть окно', 'clear  очистить журнал');
        break;
      case 'connect': case 'c': case 'up':
        if (arg && !Terminal.use(arg)) break;
        post('connect');
        break;
      case 'disconnect': case 'd': case 'down': post('disconnect'); break;
      case 'use': case 'server': Terminal.use(arg); break;
      case 'mode':
        if (arg === 'tun' || arg === 'proxy') ACTS.mode({ mode: arg });
        else Terminal.say('режим: tun или proxy');
        break;
      case 'ping': post('ping'); break;
      case 'update': post('updateAll'); break;
      case 'add':
        if (arg) post('addSub', { text: arg }); else ACTS.modal({ m: 'subs' });
        break;
      case 'theme':
        if (THEMES[arg]) ACTS.set({ key: 'theme', val: JSON.stringify(arg) });
        else Terminal.say('темы: ' + Object.keys(THEMES).join(', '));
        break;
      case 'subs': ACTS.modal({ m: 'subs' }); break;
      case 'sub': {
        const q = arg.toLowerCase(), n = parseInt(q, 10);
        const s = n > 0 ? S.subs[n - 1] : S.subs.find(x => x.name.toLowerCase().includes(q));
        if (s) { ACTS.useSub({ id: s.id }); Terminal.say('подписка: ' + s.name); }
        else Terminal.say('подписки: ' + S.subs.map((x, i) => (i + 1) + ') ' + x.name).join(', '));
        break;
      }
      case 'servers': ACTS.modal({ m: 'servers' }); break;
      case 'settings': ACTS.modal({ m: 'settings' }); break;
      case 'clear': { S.logs = []; const l = document.getElementById('log'); if (l) l.innerHTML = ''; break; }
      default: Terminal.say(`неизвестная команда «${cmd}», введите help`);
    }
  },
  use(q) {
    q = (q || '').toLowerCase();
    if (q === 'auto' || q === 'авто') { ACTS.select({ tag: 'auto' }); return true; }
    const s = H.usable().find(x => x.cc.toLowerCase() === q) || H.usable().find(x => x.name.toLowerCase().includes(q));
    if (!s) { Terminal.say(`сервер «${q}» не найден`); return false; }
    ACTS.select({ tag: s.tag });
    Terminal.say(`выбран: ${s.name}`);
    return true;
  },
};

/* ---------- пример данных, когда страница открыта без программы (для просмотра дизайна) ---------- */

const Demo = {
  handle(m) {
    switch (m.type) {
      case 'init': Demo.fill(); break;
      case 'toggle':
        if (S.status === 'on') { S.status = 'off'; S.since = 0; }
        else { S.status = 'on'; S.since = Date.now() - 5057000; }
        render();
        break;
      case 'setting': case 'select': case 'mode': render(); break;
      case 'addSub': toast('В просмотре без программы подписки не загружаются.', 'error'); break;
      case 'paste': onHost({ type: 'clipboard', text: '' }); break;
      case 'useSub': S.activeSub = m.id; S.servers = m.id === 'demo' ? Demo.all : Demo.all.slice(0, m.id === 'work' ? 3 : 1); S.settings.selected = 'auto'; render(); break;
    }
  },
  fill() {
    const sv = (tag, name, cc, country, lon, lat, proto, ping, extra) => Object.assign({ tag, name, cc, country, lon, lat, proto, ping, host: 'example.org', port: 443, subId: 'demo', unsupported: null }, extra || {});
    Object.assign(S, {
      status: 'on', since: Date.now() - 5057000, isAdmin: true, runMode: 'tun',
      cores: { singBox: '1.14.5', xray: '26.11.9', singFound: true, xrayFound: true }, coreDir: '%AppData%\\Tonnel\\core',
      home: { cc: 'RU', name: 'Россия', lon: 37.62, lat: 55.75 },
      servers: [
        sv('a', 'Netherlands 🇳🇱', 'NL', 'Нидерланды', 4.9, 52.37, 'VLESS · Reality', 38),
        sv('b', 'Finland 🇫🇮 → [📃 Белые списки]', 'FI', 'Финляндия', 24.94, 60.17, 'Hysteria2', 29),
        sv('c', 'Germany 🇩🇪', 'DE', 'Германия', 8.68, 50.11, 'VLESS · Reality', 44),
        sv('d', 'Albania 🇦🇱 → [🍿 YouTube без рекламы]', 'AL', 'Польша', 21.01, 52.23, 'Trojan', 51),
        sv('e', 'Turkey 🇹🇷', 'TR', 'Турция', 28.98, 41.0, 'Hysteria2', 67),
        sv('f', 'USA 🇺🇸', 'US', 'США', -74, 40.71, 'VLESS · XHTTP · Reality', 112, { xray: true }),
        sv('g', '🤖 AI', '', 'Япония', 139.69, 35.69, 'Shadowsocks', 186),
      ],
      subs: [{ id: 'demo', name: 'Durev VPN', url: 'https://sub.example.org/s/demo', manual: false, used: 40.2e9, total: 107.4e9, expire: Math.floor(Date.now() / 1000) + 28 * 86400, updatedAt: Date.now() - 12 * 60000, nextAt: Date.now() + 11.8 * 3600000, count: 7, error: null },
        { id: 'work', name: 'Рабочий VPN', url: 'https://sub.example.net/s/w', manual: false, used: 3.1e9, total: 53.6e9, expire: Math.floor(Date.now() / 1000) + 9 * 86400, updatedAt: Date.now() - 50 * 60000, nextAt: Date.now() + 3600000, count: 3, error: null },
        { id: 'manual', name: 'Мои ключи', url: '', manual: true, used: 0, total: 0, expire: 0, updatedAt: Date.now(), count: 1, error: null }],
      stats: { up: 1.575e6, down: 6.025e6, totalUp: 214e6, totalDown: 1.82e9 },
    });
    S.settings.selected = 'a';
    S.activeSub = 'demo';
    Demo.all = S.servers.slice();
    S.logs = ['14:02:11 подписка: загружено 7 серверов', '14:02:12 запуск: режим TUN, серверов 7, через Xray 1', '14:02:13 inbound/tun[tun-in]: started at Tunnel', '14:02:13 outbound/vless[a]: connected', '14:09:40 WARN outbound/socks[f]: timeout'];
    render();
  },
};

if (host) host.addEventListener('message', e => onHost(e.data));
render();
post('init');
