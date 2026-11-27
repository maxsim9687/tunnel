'use strict';
/* Пять тем Tunnel. Каждая получает состояние S и помощники H и возвращает разметку окна. */

const TERM = { stick: true };
document.addEventListener('scroll', e => {
  if (e.target && e.target.id === 'log') {
    const l = e.target;
    TERM.stick = l.scrollHeight - l.scrollTop - l.clientHeight < 30;
  }
}, true);

function termLogClass(l) {
  if (/FATAL|ERROR|ошибка/i.test(l)) return 'e';
  if (/WARN/i.test(l)) return 'w';
  if (/запуск|выбран|подписка|started|connected/i.test(l)) return 'ok';
  return '';
}

const THEMES = {
  /* ---------- 3. Терминал ---------- */
  terminal: {
    name: 'Терминал', bg: '#0c0c0a',
    swatch: 'linear-gradient(135deg,#0c0c0a 55%,#ffb000 55%)',
    render(S, H) {
      const st = S.settings, cur = H.current(), si = H.subInfo(H.sub());
      const word = { on: '[ ПОДКЛЮЧЕНО ]', connecting: '[ ПОДКЛЮЧЕНИЕ… ]', error: '[ ОШИБКА ]', off: '[ ОТКЛЮЧЕНО ]' }[S.status] || '[ ОТКЛЮЧЕНО ]';
      const bars = p => {
        if (p == null || p < 0) return '░░░░░░░░';
        const n = Math.max(1, Math.min(8, 8 - Math.floor(p / 40)));
        return '█'.repeat(n) + '░'.repeat(8 - n);
      };
      const rows = [{ tag: 'auto', name: 'auto · самый быстрый', ping: null }].concat(S.servers).map(s => {
        const on = st.selected === s.tag;
        return `<button class="tr${on ? ' on' : ''}" data-act="select" data-tag="${s.tag}" ${s.unsupported ? 'disabled' : ''} title="${H.hint(s)}">
          <span class="ell">${on ? '&gt;' : '&nbsp;'} ${s.cc ? '[' + H.esc(s.cc) + '] ' : ''}${H.title(s)}</span><span class="bars">${s.tag === 'auto' ? '' : bars(s.ping)}</span><span class="tp">${s.tag === 'auto' ? '' : H.ping(s.ping)}</span></button>`;
      }).join('');
      const logs = S.logs.slice(-300).map(l => `<div class="${termLogClass(l)}">${H.esc(l)}</div>`).join('');
      const active = S.status === 'on' || S.status === 'connecting';
      return `<div class="win">
        <div class="tb" data-drag><span class="brand">tunnel@windows ~ /core</span>
          <span class="tb-r"><button class="tl" data-act="modal" data-m="settings">[F9] настройки</button>${H.wc()}</span></div>
        ${H.banner()}
        <div class="grid">
          <div class="l">
            <div><div class="dim">// состояние</div><div class="st st-${S.status}">${word}</div><div class="dim">аптайм <span data-bind="uptime"></span></div></div>
            <div class="k">
              <span class="dim">ядро</span><span>${S.cores.singFound ? 'sing-box ' + H.esc(S.cores.singBox || '') : 'не найдено'}${S.cores.xrayFound ? ' + xray' : ''}</span>
              <span class="dim">режим</span><span>${st.mode === 'tun' ? 'tun · весь трафик' : 'прокси 127.0.0.1:' + (S.mixedPort || st.mixedPort)}</span>
              <span class="dim">выход</span><span class="ell">${H.esc(cur.name)}</span>
              <span class="dim">протокол</span><span class="ell">${H.esc(cur.proto || '—')}</span>
              <span class="dim">правила</span><span>${st.bypassRu ? 'рф напрямую' : 'всё через vpn'}</span>
              <span class="dim">↓ / ↑</span><span><span data-bind="down"></span> / <span data-bind="up"></span></span>
              <span class="dim">трафик</span><span>${si.has ? `${si.used} / ${si.total} ГБ` : '—'}</span>
              <span class="dim">подписка</span><span class="ell">${si.has ? H.esc(si.name) + ' · ' + (si.days != null ? `ещё ${si.days} дн.` : 'бессрочно') : 'нет'}</span>
            </div>
            ${S.subs.length > 1 ? `<div><div class="dim">// подписки · sub <номер></div>${S.subs.map((s, i) => `<button class="tr ts${s.id === (H.sub() || {}).id ? ' on' : ''}" data-act="useSub" data-id="${s.id}"><span class="ell">${s.id === (H.sub() || {}).id ? '[*]' : '[ ]'} ${i + 1}) ${H.esc(s.name)}</span><span></span><span class="tp">${s.count}</span></button>`).join('')}</div>` : ''}
            <div class="dim">// серверы ${S.pinging ? '· пинг…' : '· [F4] пинг'}</div>
            <div class="list" data-keep="tlist">${rows}</div>
            <div class="btns">
              <button class="btn f" data-act="toggle">[F5] ${active ? 'отключиться' : 'подключиться'}</button>
              <div class="two"><button class="btn" data-act="modal" data-m="subs">[F2] подписки</button><button class="btn" data-act="updateAll">[F6] обновить</button></div>
              <div class="two"><button class="btn${st.mode === 'tun' ? ' sel' : ''}" data-act="mode" data-mode="tun">tun</button><button class="btn${st.mode === 'proxy' ? ' sel' : ''}" data-act="mode" data-mode="proxy">proxy</button></div>
            </div>
          </div>
          <div class="r">
            <div class="log" id="log" data-keep="log">${logs || '<div class="dim">журнал пуст. введите help</div>'}</div>
            <div class="cmd"><label for="cmd">&gt;</label><input id="cmd" autocomplete="off" spellcheck="false" placeholder="введите help" value="${H.esc(S.ui.cmd)}"></div>
          </div>
        </div></div>`;
    },
    after() {
      const l = document.getElementById('log');
      if (l && TERM.stick) l.scrollTop = l.scrollHeight;
    },
    onLog(S, H, lines) {
      const l = document.getElementById('log');
      if (!l) return;
      const frag = document.createDocumentFragment();
      for (const line of lines) {
        const d = document.createElement('div');
        d.className = termLogClass(line);
        d.textContent = line;
        frag.appendChild(d);
      }
      l.appendChild(frag);
      while (l.childElementCount > 300) l.removeChild(l.firstElementChild);
      if (TERM.stick) l.scrollTop = l.scrollHeight;
    },
  },

  /* ---------- 4. Маршрут ---------- */
  route: {
    name: 'Маршрут', bg: '#0b1020',
    swatch: 'radial-gradient(circle at 60% 40%,#8ab4ff 0 14%,#0b1020 15%)',
    render(S, H) {
      const st = S.settings, cur = H.current(), si = H.subInfo(H.sub());
      const X = lon => ((lon + 180) / 360 * 100).toFixed(2);
      const Y = lat => ((78 - lat) / 126 * 100).toFixed(2);
      const groups = {};
      for (const s of H.usable()) {
        if (s.lon == null) continue;
        (groups[s.cc] = groups[s.cc] || { cc: s.cc, country: s.country, lon: s.lon, lat: s.lat, list: [] }).list.push(s);
      }
      const pins = Object.values(groups).map(g => {
        const best = g.list.slice().sort((a, b) => (a.ping > 0 ? a.ping : 1e9) - (b.ping > 0 ? b.ping : 1e9))[0];
        return `<button class="pin${cur.cc === g.cc ? ' on' : ''}" style="left:${X(g.lon)}%;top:${Y(g.lat)}%" data-act="select" data-tag="${best.tag}" aria-label="${H.esc(g.country || g.cc)}">
          <i></i><span>${H.esc(g.country || g.cc)}${g.list.length > 1 ? ' · ' + g.list.length : ''}</span></button>`;
      }).join('');
      const home = S.home ? `<div class="pin home" style="left:${X(S.home.lon)}%;top:${Y(S.home.lat)}%"><i></i><span>Вы · ${H.esc(S.home.name)}</span></div>` : '';
      let arc = '';
      if (H.on() && S.home && cur.lon != null) {
        const x1 = +X(S.home.lon), y1 = +Y(S.home.lat), x2 = +X(cur.lon), y2 = +Y(cur.lat);
        arc = `<svg class="arc" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true"><path d="M${x1} ${y1} Q${(x1 + x2) / 2} ${Math.min(y1, y2) - 14} ${x2} ${y2}" vector-effect="non-scaling-stroke"/></svg>`;
      }
      const chips = [{ tag: 'auto', name: 'Авто', cc: '', ping: null }].concat(S.servers).map(s =>
        `<button class="chip${st.selected === s.tag ? ' on' : ''}" data-act="select" data-tag="${s.tag}" ${s.unsupported ? 'disabled' : ''} title="${H.esc(s.unsupported || s.proto || '')}">
          ${s.tag === 'auto' ? '' : H.flag(s)}${H.title(s)}${s.ping != null ? ` · ${H.ping(s.ping)}` : ''}</button>`).join('');
      const active = S.status === 'on' || S.status === 'connecting';
      return `<div class="win">
        <div class="map" aria-hidden="false">${arc}${home}${pins}</div>
        <div class="tb" data-drag><span class="brand">${H.icon('logo', 18)}Tunnel</span>${H.wc()}</div>
        ${H.banner()}
        <div class="chips" data-keep="chips">${chips}</div>
        ${H.empty() ? `<div class="pane empty"><b>Добавьте подписку</b><p>Ссылку на подписку выдаёт Telegram-бот после оплаты. Скопируйте её и нажмите Ctrl+V прямо здесь.</p><button class="cta" data-act="modal" data-m="subs">${H.icon('plus', 16)}Добавить подписку</button></div>` : ''}
        <div class="pane left">
          <div class="pl-top">
            <button class="pw${active ? ' on' : ''}${S.status === 'connecting' ? ' wait' : ''}" data-act="toggle" aria-label="${active ? 'Отключить' : 'Подключить'}">${H.icon('pwr', 28)}</button>
            <div class="ell"><div class="big">${H.statusWord()}</div><div class="mut ell">${H.esc(cur.name)} · ${H.esc(H.modeWord())} · <span data-bind="uptime"></span></div></div>
          </div>
          <div class="nums">
            <div><div class="mut">Загрузка</div><b data-bind="downN"></b> <span class="mut" data-bind="downU"></span></div>
            <div><div class="mut">Отдача</div><b data-bind="upN"></b> <span class="mut" data-bind="upU"></span></div>
            <div><div class="mut">Пинг</div><b>${H.ping(cur.ping)}</b> <span class="mut">мс</span></div>
          </div>
        </div>
        <div class="pane right">
          ${H.subTabs()}
          <div class="rowb"><b class="ell">${si.has ? H.esc(si.name) : 'Нет подписки'}</b><span class="mut">${si.has ? 'до ' + H.esc(si.until) : ''}</span></div>
          ${si.has && si.total !== '∞' ? `<div class="bar"><i style="width:${si.pct}%"></i></div>` : ''}
          <div class="mut">${si.has ? `${si.used} из ${si.total} ГБ · серверов ${S.servers.length}` : 'Добавьте ссылку из бота'}</div>
          <div class="two"><button class="chip${st.mode === 'tun' ? ' on' : ''}" data-act="mode" data-mode="tun">TUN</button><button class="chip${st.mode === 'proxy' ? ' on' : ''}" data-act="mode" data-mode="proxy">Прокси</button></div>
          <div class="three">
            <button class="chip" data-act="modal" data-m="subs">${H.icon('link', 15)}Подписки</button>
            <button class="chip" data-act="modal" data-m="servers">${H.icon('list', 15)}Серверы</button>
            <button class="chip" data-act="modal" data-m="settings" aria-label="Настройки">${H.icon('gear', 15)}</button>
          </div>
        </div>
      </div>`;
    },
  },

  /* ---------- 10. Жидкое стекло ---------- */
  glass: {
    name: 'Жидкое стекло', bg: '#f4f1f6',
    swatch: 'radial-gradient(circle at 30% 30%,#ffb199,transparent 60%),radial-gradient(circle at 70% 70%,#9fd3ff,transparent 60%),#f4f1f6',
    render(S, H) {
      const st = S.settings, cur = H.current(), si = H.subInfo(H.sub());
      const active = S.status === 'on' || S.status === 'connecting';
      const list = [{ tag: 'auto', name: 'Авто', cc: '★', ping: null, proto: 'самый быстрый' }].concat(S.servers).map(s =>
        `<button class="li${st.selected === s.tag ? ' on' : ''}" data-act="select" data-tag="${s.tag}" ${s.unsupported ? 'disabled' : ''} title="${H.esc(s.unsupported || s.proto || '')}">
          ${H.flag(s)}<span class="nm"><span class="ell">${H.title(s)}</span>${H.parts(s).label ? `<small class="ell">${H.esc(H.parts(s).label)}</small>` : ''}</span><span class="mut">${s.tag === 'auto' ? '' : H.ping(s.ping)}</span></button>`).join('');
      return `<div class="win">
        <div class="tb" data-drag><span class="brand">${H.icon('logo', 18)}Tunnel</span>${H.wc()}</div>
        ${H.banner()}
        <div class="g">
          <div class="gl col">
            ${H.subTabs()}
            <div class="col-h"><span class="mut">${S.subs.length > 1 ? 'Серверы' : (si.has ? H.esc(si.name) : 'Серверы')} · ${S.servers.length}</span>
              <button class="ib" data-act="ping" aria-label="Проверить пинг" ${S.pinging ? 'disabled' : ''}>${H.icon('ref', 16)}</button></div>
            <div class="list" data-keep="glist">${list}</div>
          </div>
          <div class="center">
            <div class="ttl"><div class="big">${H.statusWord()}</div><div class="mut ell">${active ? `${H.esc(cur.name)} · <span data-bind="uptime"></span>` : (H.empty() ? 'Добавьте подписку, чтобы начать' : 'Выберите сервер и нажмите')}</div></div>
            <button class="orb gl${active ? ' on' : ''}${S.status === 'connecting' ? ' wait' : ''}" data-act="${H.empty() ? 'modal' : 'toggle'}" data-m="subs" aria-label="${active ? 'Отключить' : 'Подключить'}">${H.icon(H.empty() ? 'plus' : 'pwr', 72)}</button>
            <div class="gl seg"><button class="${st.mode === 'tun' ? 'on' : ''}" data-act="mode" data-mode="tun">TUN</button><button class="${st.mode === 'proxy' ? 'on' : ''}" data-act="mode" data-mode="proxy">Системный прокси</button></div>
          </div>
          <div class="side">
            <div class="gl card">
              <div class="kv">${H.icon('down', 18)}<span class="mut">Загрузка</span><b><span data-bind="downN"></span> <small data-bind="downU"></small></b></div>
              <div class="kv">${H.icon('up', 18)}<span class="mut">Отдача</span><b><span data-bind="upN"></span> <small data-bind="upU"></small></b></div>
              <div class="kv">${H.icon('shield', 18)}<span class="mut">Протокол</span><b class="ell">${H.esc(cur.proto || '—')}</b></div>
            </div>
            <div class="gl card">
              <b>Трафик</b>
              ${si.has && si.total !== '∞' ? `<div class="bar"><i style="width:${si.pct}%"></i></div>` : ''}
              <div class="mut">${si.has ? `${si.used} из ${si.total} ГБ · ${si.days != null ? 'до ' + H.esc(si.until) : 'бессрочно'}` : 'Подписки нет'}</div>
            </div>
            <button class="gl wide only-narrow" data-act="modal" data-m="servers">${H.icon('list', 18)}Серверы · ${H.esc(cur.name)}</button>
            <button class="gl wide" data-act="modal" data-m="subs">${H.icon('link', 18)}Подписки</button>
            <button class="gl wide" data-act="modal" data-m="settings">${H.icon('gear', 18)}Настройки</button>
          </div>
        </div></div>`;
    },
  },

  /* ---------- 12. OLED ---------- */
  oled: {
    name: 'OLED', bg: '#000000',
    swatch: 'radial-gradient(circle,#000 38%,#fff 40%,#fff 44%,#000 46%)',
    render(S, H) {
      const st = S.settings, cur = H.current(), si = H.subInfo(H.sub());
      const active = S.status === 'on' || S.status === 'connecting';
      const C = 2 * Math.PI * 150;
      const pct = si.has && si.total !== '∞' ? si.pct : 100;
      const off = active ? C * (1 - pct / 100) : C;
      return `<div class="win">
        <div class="tb" data-drag><span class="brand">TUNNEL</span>${H.wc()}</div>
        ${H.banner()}
        <div class="g">
          <div class="side">
            <button class="blk" data-act="modal" data-m="servers"><div class="lab">СЕРВЕР</div><div class="v ell">${cur.cc ? H.flag(cur, 'flag fl-v') : ''}${H.esc(cur.name)}</div><div class="mut ell">${H.esc(cur.label || cur.proto || '')}${cur.ping > 0 ? ' · ' + cur.ping + ' мс' : ''}</div></button>
            <div class="blk"><div class="lab">СКОРОСТЬ</div><div class="v"><span data-bind="downN"></span> / <span data-bind="upN"></span></div><div class="mut" data-bind="downU"></div></div>
          </div>
          <button class="ring${active ? ' on' : ''}${S.status === 'connecting' ? ' wait' : ''}" data-act="${H.empty() ? 'modal' : 'toggle'}" data-m="subs" aria-label="${active ? 'Отключить' : 'Подключить'}">
            <svg width="320" height="320" viewBox="0 0 320 320" aria-hidden="true"><circle cx="160" cy="160" r="150" class="track"/><circle cx="160" cy="160" r="150" class="arc" stroke-dasharray="${C.toFixed(1)}" stroke-dashoffset="${off.toFixed(1)}" transform="rotate(-90 160 160)"/></svg>
            <span class="in"><span class="lab">${H.statusWord().toUpperCase()}</span>
              <span class="t" data-bind="uptimeShort"></span>
              <span class="mut">${H.empty() ? 'добавьте подписку' : si.has && si.total !== '∞' ? `${si.used} из ${si.total} ГБ` : active ? 'нажмите, чтобы отключить' : 'нажмите, чтобы подключить'}</span></span>
          </button>
          <div class="side r">
            <div class="blk"><div class="lab">РЕЖИМ</div><div class="lnks"><button class="lnk${st.mode === 'tun' ? ' on' : ''}" data-act="mode" data-mode="tun">TUN</button><button class="lnk${st.mode === 'proxy' ? ' on' : ''}" data-act="mode" data-mode="proxy">Прокси</button></div></div>
            <button class="blk" data-act="modal" data-m="subs"><div class="lab">ПОДПИСКА${S.subs.length > 1 ? ' · ' + (S.subs.findIndex(s => s.id === (H.sub() || {}).id) + 1) + '/' + S.subs.length : ''}</div><div class="v ell">${si.has ? H.esc(si.name) : 'нет'}</div><div class="mut">${si.has ? (si.days != null ? si.days + ' дн. · до ' + H.esc(si.until) : 'бессрочно') + (si.total !== '∞' ? ' · ' + si.left : '') : 'добавить подписку'}</div></button>
          </div>
        </div>
        <nav class="foot" aria-label="Разделы"><button data-act="modal" data-m="servers">серверы</button><button data-act="modal" data-m="subs">подписки</button><button data-act="modal" data-m="settings">настройки</button></nav>
      </div>`;
    },
  },

  /* ---------- 18. Плитки ---------- */
  tiles: {
    name: 'Плитки', bg: '#ffffff',
    swatch: 'linear-gradient(90deg,#0050ef 0 33%,#d80073 33% 66%,#fa6800 66%)',
    render(S, H) {
      const st = S.settings, cur = H.current(), si = H.subInfo(H.sub()), tab = S.ui.tilesTab;
      const active = S.status === 'on' || S.status === 'connecting';
      const pivot = (k, l) => `<button class="pv${tab === k ? ' on' : ''}" data-act="tab" data-tab="${k}">${l}</button>`;
      const colors = ['#0050ef', '#d80073', '#a20025', '#fa6800', '#6a00ff', '#1ba1e2', '#e51400', '#825a2c', '#647687'];
      let body = '';
      if (tab === 'now') {
        body = `<div class="tiles">
          <button class="tile t2 c-blue${S.status === 'connecting' ? ' wait' : ''}" data-act="${H.empty() ? 'tab' : 'toggle'}" data-tab="subs">${H.icon(H.empty() ? 'plus' : 'pwr', 52)}
            <span><b class="tb2">${H.empty() ? 'подписка' : { on: 'включено', connecting: 'подключение', error: 'ошибка', off: 'выключено' }[S.status]}</b>${H.esc(H.empty() ? 'добавьте ссылку из бота' : cur.name)}${active ? ' · <span data-bind="uptime"></span>' : ''}</span></button>
          <div class="tile c-magenta"><span>загрузка</span><b data-bind="downN"></b></div>
          <div class="tile c-crimson"><span>отдача</span><b data-bind="upN"></b></div>
          <div class="tile w2 c-orange"><span class="ell">трафик${S.subs.length > 1 && si.has ? ' · ' + H.esc(si.name) : ''}</span><b>${si.has ? `${si.used} / ${si.total} ГБ` : '—'}</b></div>
          <div class="tile c-violet"><span>пинг</span><b>${H.ping(cur.ping)}</b></div>
          <div class="tile c-amber"><span>осталось</span><b>${si.has ? (si.days != null ? si.days + ' дн' : '∞') : '—'}</b></div>
          <button class="tile c-cyan${st.mode === 'tun' ? ' sel' : ''}" data-act="mode" data-mode="tun"><span>режим${st.mode === 'tun' ? ' · вкл' : ''}</span><b>TUN</b></button>
          <button class="tile c-steel${st.mode === 'proxy' ? ' sel' : ''}" data-act="mode" data-mode="proxy"><span>режим${st.mode === 'proxy' ? ' · вкл' : ''}</span><b>прокси</b></button>
          <button class="tile w2 c-dark" data-act="tab" data-tab="servers"><span>сервер</span><b>сменить</b></button>
          <button class="tile w2 c-blue" data-act="modal" data-m="settings"><span>программа</span><b>настройки</b></button>
        </div>`;
      } else if (tab === 'servers') {
        const items = [{ tag: 'auto', name: 'Авто', cc: 'авто', ping: null, proto: 'самый быстрый' }].concat(S.servers);
        body = `<div class="tiles" data-keep="tiles-s">${items.map((s, i) =>
          `<button class="tile${st.selected === s.tag ? ' sel' : ''}" style="background:${colors[i % colors.length]}" data-act="select" data-tag="${s.tag}" ${s.unsupported ? 'disabled' : ''} title="${H.esc(s.unsupported || s.proto || '')}">
            <span class="ell">${H.title(s)}</span>${s.tag === 'auto' ? '<b>авто</b>' : H.flag(s, 'flag big')}<span class="sm ell">${s.tag === 'auto' ? H.esc(s.proto) : (H.parts(s).label ? H.esc(H.parts(s).label) + ' · ' : '') + H.pingMs(s.ping)}</span></button>`).join('')}
          <button class="tile c-dark" data-act="ping" ${S.pinging ? 'disabled' : ''}><span>серверы</span><b>${S.pinging ? '…' : 'пинг'}</b></button></div>`;
      } else {
        body = `<div class="tiles">${S.subs.map((s, i) => {
          const x = H.subInfo(s);
          const on = s.id === (H.sub() || {}).id;
          return `<button class="tile w2${on ? ' sel' : ''}" style="background:${colors[(i + 3) % colors.length]}" data-act="useSub" data-id="${s.id}" title="${on ? 'Используется' : 'Использовать эту подписку'}">
            <span class="ell">${on ? 'используется · ' : ''}${H.esc(s.name)}</span><b>${s.total > 0 ? `${x.used} / ${x.total}` : s.count}</b><span class="sm">${s.total > 0 ? 'ГБ · ' : 'серверов · '}${x.days != null ? 'ещё ' + x.days + ' дн.' : 'бессрочно'}</span></button>`;
        }).join('')}
          <button class="tile w2 c-blue" data-act="modal" data-m="subs"><span>подписка</span><b>+ ссылка</b></button>
          <button class="tile w2 c-dark" data-act="updateAll" ${S.busy ? 'disabled' : ''}><span>все</span><b>${S.busy ? '…' : 'обновить'}</b></button></div>`;
      }
      return `<div class="win">
        <div class="tb" data-drag><span></span>${H.wc()}</div>
        ${H.banner()}
        <div class="head" data-drag><h1>tunnel</h1>${pivot('now', 'сейчас')}${pivot('servers', 'серверы')}${pivot('subs', 'подписки')}</div>
        <div class="body" data-keep="tiles">${body}</div>
      </div>`;
    },
  },
};
