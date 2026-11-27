'use strict';
/*
 * Флаги стран рисуются сами (SVG), потому что Windows не показывает флаги-эмодзи — вместо них выходят буквы.
 * Рисунки упрощены под маленький размер (20×14), как в списках серверов у VPN-клиентов.
 */
const FLAGS = (() => {
  const W = 30, H = 20;
  const rect = (x, y, w, h, c) => `<rect x="${x}" y="${y}" width="${w}" height="${h}" fill="${c}"/>`;
  const hs = cs => cs.map((c, i) => rect(0, i * H / cs.length, W, H / cs.length + .1, c)).join('');
  const vs = cs => cs.map((c, i) => rect(i * W / cs.length, 0, W / cs.length + .1, H, c)).join('');
  const circle = (x, y, r, c) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${c}"/>`;
  const star = (x, y, r, c) => {
    const p = [];
    for (let i = 0; i < 10; i++) {
      const a = -Math.PI / 2 + i * Math.PI / 5, rr = i % 2 ? r * .45 : r;
      p.push((x + rr * Math.cos(a)).toFixed(2) + ',' + (y + rr * Math.sin(a)).toFixed(2));
    }
    return `<polygon points="${p.join(' ')}" fill="${c}"/>`;
  };
  const nordic = (bg, cross, inner) =>
    rect(0, 0, W, H, bg) + rect(8, 0, 5, H, cross) + rect(0, 7.5, W, 5, cross) +
    (inner ? rect(9.25, 0, 2.5, H, inner) + rect(0, 8.75, W, 2.5, inner) : '');
  const crescent = (x, y, r, fg, bg) => circle(x, y, r, fg) + circle(x + r * .3, y, r * .82, bg);
  const ukCanton = (w, h) => `<svg x="0" y="0" width="${w}" height="${h}" viewBox="0 0 60 30" preserveAspectRatio="none">
    <rect width="60" height="30" fill="#012169"/><path d="M0 0L60 30M60 0L0 30" stroke="#fff" stroke-width="6"/>
    <path d="M0 0L60 30M60 0L0 30" stroke="#C8102E" stroke-width="2.5"/><path d="M30 0V30M0 15H60" stroke="#fff" stroke-width="10"/>
    <path d="M30 0V30M0 15H60" stroke="#C8102E" stroke-width="6"/></svg>`;

  const D = {
    RU: () => hs(['#fff', '#1c57a7', '#d52b1e']),
    NL: () => hs(['#ae1c28', '#fff', '#21468b']),
    DE: () => hs(['#000', '#dd0000', '#ffce00']),
    AT: () => hs(['#ed2939', '#fff', '#ed2939']),
    PL: () => hs(['#fff', '#dc143c']),
    UA: () => hs(['#0057b7', '#ffd700']),
    EE: () => hs(['#0072ce', '#000', '#fff']),
    LV: () => rect(0, 0, W, H, '#9e3039') + rect(0, 8, W, 4, '#fff'),
    LT: () => hs(['#fdb913', '#006a44', '#c1272d']),
    HU: () => hs(['#ce2939', '#fff', '#477050']),
    BG: () => hs(['#fff', '#00966e', '#d62612']),
    LU: () => hs(['#ed2939', '#fff', '#00a1de']),
    AM: () => hs(['#d90012', '#0033a0', '#f2a800']),
    BY: () => rect(0, 0, W, H, '#c8313e') + rect(0, 13.3, W, 6.7, '#4aa657') + rect(0, 0, 3.5, H, '#fff'),
    RS: () => hs(['#c6363c', '#0c4076', '#fff']) + circle(10, 9, 3, '#c6363c'),
    SK: () => hs(['#fff', '#0b4ea2', '#ee1c25']) + circle(10, 10, 3.6, '#ee1c25'),
    SI: () => hs(['#fff', '#005da4', '#ed1c24']) + circle(8, 7.5, 2.6, '#005da4'),
    HR: () => hs(['#ff0000', '#fff', '#171796']) + rect(12, 5, 6, 8, '#ff0000') + rect(13.5, 6.5, 3, 3, '#fff'),
    FR: () => vs(['#002395', '#fff', '#ed2939']),
    IT: () => vs(['#009246', '#fff', '#ce2b37']),
    IE: () => vs(['#169b62', '#fff', '#ff883e']),
    BE: () => vs(['#000', '#fdda24', '#ef3340']),
    RO: () => vs(['#002b7f', '#fcd116', '#ce1126']),
    MD: () => vs(['#0046ae', '#ffd200', '#cc092f']) + circle(15, 10, 2.6, '#a0522d'),
    MX: () => vs(['#006847', '#fff', '#ce1126']) + circle(15, 10, 2.4, '#8c6d3f'),
    NG: () => vs(['#008751', '#fff', '#008751']),
    ES: () => rect(0, 0, W, H, '#aa151b') + rect(0, 5, W, 10, '#f1bf00'),
    PT: () => rect(0, 0, 12, H, '#046a38') + rect(12, 0, 18, H, '#da291c') + circle(12, 10, 3.6, '#ffe900'),
    FI: () => nordic('#fff', '#003580'),
    SE: () => nordic('#006aa7', '#fecc00'),
    DK: () => nordic('#c8102e', '#fff'),
    NO: () => nordic('#ba0c2f', '#fff', '#00205b'),
    IS: () => nordic('#02529c', '#fff', '#dc1e35'),
    CH: () => rect(0, 0, W, H, '#da291c') + rect(13, 4, 4, 12, '#fff') + rect(9, 8, 12, 4, '#fff'),
    GE: () => rect(0, 0, W, H, '#fff') + rect(13, 0, 4, H, '#ff0000') + rect(0, 8, W, 4, '#ff0000'),
    GB: () => ukCanton(W, H),
    US: () => Array.from({ length: 7 }, (_, i) => rect(0, i * 20 / 6.5, W, 20 / 13, '#b22234')).join('') + rect(0, 0, 13, 10.8, '#3c3b6e'),
    MY: () => Array.from({ length: 7 }, (_, i) => rect(0, i * 20 / 7, W, 20 / 14, '#cc0001')).join('') + rect(0, 0, 15, 11.5, '#010066') + crescent(6, 5.8, 3.4, '#fc0', '#010066'),
    GR: () => Array.from({ length: 5 }, (_, i) => rect(0, i * 4.44, W, 2.22, '#0d5eaf')).join('') + rect(0, 0, 11, 11, '#0d5eaf') + rect(4.4, 0, 2.2, 11, '#fff') + rect(0, 4.4, 11, 2.2, '#fff'),
    JP: () => circle(15, 10, 6, '#bc002d'),
    KR: () => `<path d="M10 10a5 5 0 0 1 10 0z" fill="#cd2e3a"/><path d="M10 10a5 5 0 0 0 10 0z" fill="#0047a0"/>` + rect(3, 3, 3, 1, '#000') + rect(24, 16, 3, 1, '#000') + rect(24, 3, 3, 1, '#000') + rect(3, 16, 3, 1, '#000'),
    CN: () => rect(0, 0, W, H, '#de2910') + star(6, 6, 3.6, '#ffde00') + star(11.5, 2.8, 1, '#ffde00') + star(13, 5, 1, '#ffde00') + star(13, 8, 1, '#ffde00') + star(11.5, 10, 1, '#ffde00'),
    VN: () => rect(0, 0, W, H, '#da251d') + star(15, 10, 6, '#ffcd00'),
    HK: () => rect(0, 0, W, H, '#de2910') + star(15, 10, 5.5, '#fff'),
    TW: () => rect(0, 0, W, H, '#fe0000') + rect(0, 0, 15, 10, '#000095') + circle(7.5, 5, 2.8, '#fff'),
    SG: () => hs(['#ef3340', '#fff']) + crescent(6, 5, 3, '#fff', '#ef3340') + circle(10.5, 3.5, .7, '#fff') + circle(10.5, 6.5, .7, '#fff'),
    TR: () => rect(0, 0, W, H, '#e30a17') + crescent(11, 10, 5, '#fff', '#e30a17') + star(18.5, 10, 2.6, '#fff'),
    AZ: () => hs(['#00b5e2', '#ef3340', '#509e2f']) + crescent(14, 10, 2.6, '#fff', '#ef3340') + star(17.5, 10, 1.3, '#fff'),
    TM: () => rect(0, 0, W, H, '#00843d') + rect(5, 0, 5, H, '#d22630') + crescent(16, 6, 3, '#fff', '#00843d'),
    PK: () => rect(0, 0, W, H, '#01411c') + rect(0, 0, 7.5, H, '#fff') + crescent(19, 10, 5, '#fff', '#01411c') + star(22, 7.5, 1.8, '#fff'),
    UZ: () => hs(['#0099b5', '#fff', '#1eb53a']) + rect(0, 6.4, W, .6, '#ce1126') + rect(0, 13, W, .6, '#ce1126') + crescent(5, 3.3, 2.4, '#fff', '#0099b5'),
    KZ: () => rect(0, 0, W, H, '#00afca') + circle(15, 9, 4.5, '#fec50c'),
    KG: () => rect(0, 0, W, H, '#e8112d') + circle(15, 10, 5, '#ffef00') + circle(15, 10, 2.6, '#e8112d'),
    TJ: () => hs(['#cc0000', '#fff', '#006600']) + circle(15, 10, 1.8, '#f8c300'),
    MN: () => vs(['#c4272f', '#015197', '#c4272f']) + circle(5, 10, 2.2, '#f9cf02'),
    AL: () => rect(0, 0, W, H, '#e41e20') + `<path d="M15 4l3 3 4-1-2 4 2 4-4-1-3 3-3-3-4 1 2-4-2-4 4 1z" fill="#000"/>`,
    MK: () => rect(0, 0, W, H, '#d20000') + `<path d="M15 10L0 0h5zM15 10L30 0h-5zM15 10L0 20h5zM15 10L30 20h-5zM15 10L0 8v4zM15 10L30 8v4zM15 10L13 0h4zM15 10L13 20h4z" fill="#ffe600"/>` + circle(15, 10, 3.4, '#ffe600'),
    BA: () => rect(0, 0, W, H, '#002395') + `<path d="M8 0h14v20z" fill="#fecb00"/>`,
    ME: () => rect(0, 0, W, H, '#c40308') + rect(1.5, 1.5, 27, 17, '#d3ae3b') + rect(2.5, 2.5, 25, 15, '#c40308') + circle(15, 10, 3.4, '#d3ae3b'),
    CY: () => rect(0, 0, W, H, '#fff') + `<path d="M8 9c3-3 9-4 14-3l-2 3c-3 0-6 2-10 2z" fill="#d57800"/>`,
    MT: () => vs(['#fff', '#cf142b']) + rect(2.5, 2.5, 3, 3, '#999'),
    IL: () => rect(0, 0, W, H, '#fff') + rect(0, 2.5, W, 2.5, '#0038b8') + rect(0, 15, W, 2.5, '#0038b8') +
      `<path d="M15 6.2l3.3 5.7h-6.6zM15 13.8l-3.3-5.7h6.6z" fill="none" stroke="#0038b8" stroke-width=".9"/>`,
    AE: () => rect(0, 0, W, H, '#fff') + rect(0, 0, W, 6.7, '#00732f') + rect(0, 13.3, W, 6.7, '#000') + rect(0, 0, 7.5, H, '#ff0000'),
    SA: () => rect(0, 0, W, H, '#006c35') + rect(7, 7, 16, 2, '#fff') + rect(8, 13, 14, 1, '#fff'),
    QA: () => rect(0, 0, W, H, '#8a1538') + `<path d="M0 0h9l3 1.1-3 1.1 3 1.1-3 1.1 3 1.1-3 1.1 3 1.1-3 1.1 3 1.1-3 1.1 3 1.1-3 1.1 3 1.1-3 1.1 3 1.1-3 1.1 3 1.1-3 1.1H0z" fill="#fff"/>`,
    EG: () => hs(['#ce1126', '#fff', '#000']) + circle(15, 10, 1.8, '#c09300'),
    IN: () => hs(['#ff9933', '#fff', '#138808']) + `<circle cx="15" cy="10" r="2.6" fill="none" stroke="#000080" stroke-width=".8"/>`,
    TH: () => rect(0, 0, W, H, '#a51931') + rect(0, 3.3, W, 13.4, '#f4f5f8') + rect(0, 6.7, W, 6.6, '#2d2a4a'),
    ID: () => hs(['#ff0000', '#fff']),
    PH: () => hs(['#0038a8', '#ce1126']) + `<path d="M0 0L13 10L0 20z" fill="#fff"/>` + circle(4.5, 10, 2, '#fcd116'),
    BD: () => rect(0, 0, W, H, '#006a4e') + circle(13.5, 10, 6, '#f42a41'),
    BR: () => rect(0, 0, W, H, '#009c3b') + `<path d="M15 2.5L27 10 15 17.5 3 10z" fill="#ffdf00"/>` + circle(15, 10, 4.2, '#002776'),
    AR: () => hs(['#74acdf', '#fff', '#74acdf']) + circle(15, 10, 2, '#f6b40e'),
    CL: () => rect(0, 0, W, H, '#d52b1e') + rect(0, 0, W, 10, '#fff') + rect(0, 0, 10, 10, '#0039a6') + star(5, 5, 2.4, '#fff'),
    CO: () => rect(0, 0, W, H, '#ce1126') + rect(0, 0, W, 15, '#003893') + rect(0, 0, W, 10, '#fcd116'),
    CA: () => vs(['#d80621', '#fff', '#fff', '#d80621']) + `<path d="M15 4.5l1.2 2.3 1.8-.6-.6 3.3 2-1.6.5 1.4 1.7-.3-1.2 2.4.9.5L17 13.5v2h-4v-2l-4.3-1.6.9-.5-1.2-2.4 1.7.3.5-1.4 2 1.6-.6-3.3 1.8.6z" fill="#d80621"/>`,
    AU: () => rect(0, 0, W, H, '#012169') + ukCanton(15, 10) + star(7.5, 15, 2.4, '#fff') + star(23, 5, 1.2, '#fff') + star(26, 9.5, 1.2, '#fff') + star(23, 16, 1.2, '#fff') + star(20, 9, 1.2, '#fff'),
    NZ: () => rect(0, 0, W, H, '#012169') + ukCanton(15, 10) + star(23, 5, 1.5, '#c8102e') + star(26, 9.5, 1.5, '#c8102e') + star(23, 16, 1.5, '#c8102e') + star(20, 9, 1.3, '#c8102e'),
    ZA: () => rect(0, 0, W, H, '#fff') + rect(0, 0, W, 8, '#e03c31') + rect(0, 12, W, 8, '#001489') +
      `<path d="M0 0L13 10L0 20z" fill="#007749"/><path d="M0 2.5L9.5 10L0 17.5z" fill="#000"/>`,
    KE: () => hs(['#000', '#bb0000', '#006600']) + rect(0, 6.2, W, .8, '#fff') + rect(0, 13, W, .8, '#fff') + `<ellipse cx="15" cy="10" rx="2.6" ry="5" fill="#bb0000"/>`,
  };

  /** Флаг по коду страны или null, если рисунка нет. */
  function svg(code, cls = 'flag') {
    const f = code && D[code.toUpperCase()];
    if (!f) return null;
    return `<span class="${cls}" aria-hidden="true"><svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none">${f()}</svg></span>`;
  }
  return { svg, has: code => !!(code && D[code.toUpperCase()]) };
})();
