// Công cụ xem ở văn phòng (design-system.md 6g): bảng thoáng hoặc gọn, phóng to một thẻ, ẩn bớt cột, dóng hàng và cột khi rê chuột.
// Gắn một lần ở khung trang; trang đổi êm hay htmx thay bảng thì áp lại lựa chọn đã nhớ.
(() => {
  const content = document.getElementById('content'), root = document.documentElement; if (!content) return;
  const ls = { get: (k) => { try { return localStorage.getItem(k); } catch { return null; } }, set: (k, v) => { try { localStorage.setItem(k, v); } catch { /* trình duyệt chặn lưu */ } } };
  const icon = (n) => `<svg class="i" aria-hidden="true"><use href="/img/icons.svg#${n}"/></svg>`;
  const typing = (e) => e.target.closest?.('input,select,textarea,[contenteditable]') || document.querySelector('dialog[open]');

  // ----- Thoáng / Gọn -----
  const dn = document.querySelector('[data-density]');
  const paint = () => { const on = root.classList.contains('dense'); dn?.setAttribute('aria-pressed', String(on)); if (dn) dn.dataset.tt = (on ? 'Đang xem bảng gọn|Bấm để về bảng thoáng' : 'Đang xem bảng thoáng|Bấm để thấy nhiều dòng hơn'); };
  dn?.addEventListener('click', () => { const on = root.classList.toggle('dense'); ls.set('bs-dense', on ? '1' : '0'); paint(); });
  paint();

  // ----- Cột của một bảng: chỉ bảng có một hàng tiêu đề, không gộp ô -----
  const cols = (t) => {
    const h = t.tHead; if (!h || h.rows.length !== 1) return null;
    const ths = [...h.rows[0].cells]; if (ths.length < 6 || ths.some((c) => c.colSpan > 1)) return null;
    return [...t.rows].every((r) => r.cells.length === 1 || (r.cells.length === ths.length && [...r.cells].every((c) => c.colSpan === 1 && c.rowSpan === 1))) ? ths : null;
  };
  const name = (th) => (th.textContent.trim().replace(/\s+/g, ' ') || th.getAttribute('aria-label') || '');
  const colKey = (ths) => 'bs-cols:' + location.pathname.replace(/\/[\w-]*\d[\w-]*(?=\/|$)/g, '/#') + '|' + ths.map(name).join('~').slice(0, 160);
  const hide = (t, off) => [...t.rows].forEach((r) => { if (r.cells.length > 1) [...r.cells].forEach((c, i) => c.classList.toggle('c-off', off.includes(i))); });
  const offOf = (ths) => { try { return JSON.parse(ls.get(colKey(ths)) || '[]'); } catch { return []; } };
  const apply = () => content.querySelectorAll('table.table').forEach((t) => {
    const ths = cols(t); if (ths) { const off = offOf(ths); if (off.length || t.querySelector('.c-off')) hide(t, off); }
    t.querySelectorAll('th[data-sortable]:not([tabindex])').forEach((h) => { h.tabIndex = 0; });
  });

  // ----- Nút nổi ở góc thẻ: Cột, Phóng to -----
  const bar = document.createElement('div'); bar.className = 'vt'; bar.hidden = true;
  bar.innerHTML = `<button type="button" data-vt="cols" aria-expanded="false">${icon('sliders')}Cột<b></b></button><button type="button" data-vt="max">${icon('max')}<span>Phóng to</span></button>`;
  const pop = document.createElement('div'); pop.className = 'vt-pop'; pop.hidden = true;
  const scrim = document.createElement('div'); scrim.className = 'vt-scrim'; scrim.hidden = true;
  document.body.append(scrim, bar, pop);
  const [bCols, bMax] = bar.children;
  let card = null, big = null, sized = [], t0 = 0, back = null;
  const table = (c) => [...c.querySelectorAll('table.table')].find((t) => t.offsetParent && cols(t));
  const worth = (c) => { const r = c.getBoundingClientRect(); return r.width > 300 && r.height > 170 && (c.querySelector('canvas,.leaflet-container') || [...c.querySelectorAll('table')].some((t) => t.rows.length > 7 || t.rows[0]?.cells.length > 6)); };
  const cardOf = (n) => { let c = n?.closest?.('.card-b,.card-t'); for (let p = c; p; p = p.parentElement?.closest('.card-b,.card-t')) c = p; return c && content.contains(c) ? c : null; };
  const place = () => {
    if (!card || !card.isConnected) return drop();
    const r = card.getBoundingClientRect(), top = (content.querySelector('.topbar')?.getBoundingClientRect().bottom || 0) + 6;
    if (!big && (r.bottom < top + 60 || r.top > innerHeight)) return drop();
    bar.style.top = Math.max(r.top - (big ? 40 : 15), big ? 6 : top) + 'px'; bar.style.right = Math.max(8, innerWidth - r.right + 14) + 'px';
  };
  const show = (c) => {
    if (c === card && !bar.hidden) return place();
    card = c; const t = table(c), n = t ? offOf(cols(t)).length : 0;
    bCols.hidden = !t; bCols.querySelector('b').textContent = n ? `−${n}` : ''; bar.hidden = false; place();
  };
  const drop = () => { if (big || !pop.hidden) return; bar.hidden = true; card = null; };
  content.addEventListener('pointerover', (e) => {
    if (e.pointerType === 'touch' || big || !pop.hidden) return;
    const c = cardOf(e.target); if (c === card) return;
    clearTimeout(t0); t0 = setTimeout(() => { if (c && worth(c)) show(c); else drop(); }, 140);
  });
  content.addEventListener('pointerleave', () => { clearTimeout(t0); t0 = setTimeout(() => { if (!bar.matches(':hover,:focus-within')) drop(); }, 300); });
  bar.addEventListener('pointerenter', () => clearTimeout(t0));
  content.addEventListener('focusin', (e) => { const c = cardOf(e.target); if (!big && pop.hidden && c && worth(c)) show(c); });
  content.addEventListener('scroll', () => { if (!bar.hidden) place(); }, { passive: true }); addEventListener('resize', () => { closePop(); if (!bar.hidden) place(); });

  // ----- Phóng to: thẻ phủ gần kín màn hình, biểu đồ và bản đồ giãn theo -----
  const fit = () => dispatchEvent(new Event('resize'));
  const open = (c) => {
    closePop(); show(c); big = c; back = document.activeElement; c.classList.add('is-max'); root.classList.add('has-max'); scrim.hidden = false;
    const one = [...c.querySelectorAll('canvas,.leaflet-container')]; sized = [];
    if (one.length === 1) { const box = one[0].tagName === 'CANVAS' ? one[0].parentElement : one[0]; sized.push([box, box.style.height, box.style.maxHeight]); const rest = Math.max(...[...c.children].map((x) => x.getBoundingClientRect().bottom)) - c.getBoundingClientRect().top + 30 - box.offsetHeight; box.style.height = `max(320px,calc(100vh - ${Math.round(Math.min(rest, 340)) + 66}px))`; box.style.maxHeight = 'none'; }
    bMax.querySelector('span').textContent = 'Thu lại'; bMax.querySelector('use').setAttribute('href', '/img/icons.svg#x'); fit(); place(); bMax.focus({ preventScroll: true });
  };
  const close = () => {
    if (!big) return; const c = big; big = null; closePop(); c.classList.remove('is-max'); root.classList.remove('has-max'); scrim.hidden = true;
    sized.forEach(([b, h, m]) => { b.style.height = h; b.style.maxHeight = m; });
    bMax.querySelector('span').textContent = 'Phóng to'; bMax.querySelector('use').setAttribute('href', '/img/icons.svg#max'); fit(); card = null; bar.hidden = true;
    if (back?.isConnected) back.focus({ preventScroll: true });
  };
  bMax.addEventListener('click', () => (big ? close() : card && open(card))); scrim.addEventListener('click', close);

  // ----- Chọn cột -----
  const closePop = () => { pop.hidden = true; bCols.setAttribute('aria-expanded', 'false'); };
  bCols.addEventListener('click', () => {
    if (!pop.hidden) return closePop();
    const t = table(card), ths = cols(t), key = colKey(ths); let off = offOf(ths);
    pop.textContent = ''; const h = document.createElement('b'); h.textContent = 'Cột đang hiện'; pop.append(h);
    ths.forEach((th, i) => { if (!i || !name(th)) return; const l = document.createElement('label'), x = document.createElement('input'); x.type = 'checkbox'; x.checked = !off.includes(i); x.value = i; l.append(x, name(th)); pop.append(l); });
    pop.onchange = () => { off = [...pop.querySelectorAll('input:not(:checked)')].map((x) => +x.value); ls.set(key, JSON.stringify(off)); hide(t, off); bCols.querySelector('b').textContent = off.length ? `−${off.length}` : ''; };
    pop.hidden = false; bCols.setAttribute('aria-expanded', 'true');
    const r = bar.getBoundingClientRect(); pop.style.top = r.bottom + 6 + 'px'; pop.style.right = innerWidth - r.right + 'px'; pop.style.maxHeight = Math.max(160, innerHeight - r.bottom - 20) + 'px';
    pop.querySelector('input')?.focus();
  });
  document.addEventListener('pointerdown', (e) => { if (!pop.hidden && !pop.contains(e.target) && !bar.contains(e.target)) closePop(); });

  // ----- Phím: F phóng to thẻ đang rê, Esc thu lại, Enter xếp cột -----
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') { if (!pop.hidden) { closePop(); bCols.focus(); } else close(); return; }
    if (e.key === 'Enter' && e.target.matches?.('th[data-sortable]')) return e.target.click();
    if (e.key.toLowerCase() !== 'f' || e.ctrlKey || e.metaKey || e.altKey || typing(e)) return;
    if (big) close(); else if (card) open(card);
  });

  // ----- Dóng cột khi rê bảng nhiều số (hàng đã có nền sẵn) -----
  let lit = [], at = null;
  const unlit = () => { lit.forEach((c) => c.classList.remove('cx')); lit = []; at = null; };
  content.addEventListener('pointerover', (e) => {
    const td = e.pointerType !== 'touch' && e.target.closest?.('tbody td'); if (!td) { if (at) unlit(); return; }
    if (td === at) return; unlit(); at = td;
    const t = td.closest('table'), n = td.parentElement.cells.length, i = td.cellIndex; if (n < 6 || !i || t.rows.length > 120) return;
    lit = [...t.rows].filter((r) => r.cells.length === n).map((r) => r.cells[i]); lit.forEach((c) => c.classList.add('cx'));
  });
  content.addEventListener('pointerleave', unlit);

  document.addEventListener('bs:page', () => { if (big && !(big.isConnected && big.classList.contains('is-max'))) close(); closePop(); if (!big) { bar.hidden = true; card = null; } unlit(); apply(); });
  document.addEventListener('htmx:afterSettle', apply);
  apply();
})();
