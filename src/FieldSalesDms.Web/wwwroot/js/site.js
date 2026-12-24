// Mở một địa chỉ: văn phòng thay bằng bản chuyển trang êm (soft-nav.js). bsPage: tệp JS của trang gắn hàm vào document kèm bsPage.signal để được gỡ khi rời trang
window.bsGo = (u) => { location.href = u; };
window.bsPage = new AbortController();
// Nút "Hiện" mật khẩu (BR-210) và gửi mã chống giả mạo kèm mọi yêu cầu htmx
document.addEventListener('click', (e) => {
  const b = e.target.closest('[data-pw-toggle]'); if (!b) return;
  const i = b.parentElement.querySelector('input'); const show = i.type === 'password';
  i.type = show ? 'text' : 'password'; b.textContent = show ? 'Ẩn' : 'Hiện'; b.setAttribute('aria-label', show ? 'Ẩn mật khẩu' : 'Hiện mật khẩu');
});
document.addEventListener('htmx:configRequest', (e) => {
  const t = document.querySelector('meta[name="xsrf"]'); if (t) e.detail.headers['RequestVerificationToken'] = t.content;
});
// Ô tìm trong danh sách có sẵn trên trang; data-text đã bỏ dấu từ máy chủ
document.addEventListener('input', (e) => {
  const sel = e.target.dataset?.filter; if (!sel) return;
  const words = e.target.value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/gi, 'd').toLowerCase().split(/\s+/);
  document.querySelectorAll(`${sel} [data-text]`).forEach((x) => { x.hidden = !words.every((w) => x.dataset.text.includes(w)); });
});
// Chọn nhà phân phối khác thì mở lại trang để thấy sổ của nơi đó
document.addEventListener('change', (e) => {
  if (!e.target.matches('select[data-go]')) return;
  const u = new URL(location.href); u.searchParams.set('npp', e.target.value); bsGo(u);
});
// Ô số có nút − và +; dòng có data-held thì hiện "còn N" sau khi thêm hoặc bớt. Trang tự xử lý (gọi preventDefault) thì bỏ qua, tránh cộng hai lần
document.addEventListener('click', (e) => {
  const b = e.target.closest('[data-step]'); if (!b || e.defaultPrevented) return;
  const i = b.parentElement.querySelector('input'), lo = i.min === '' ? -Infinity : Number(i.min), hi = i.max === '' ? Infinity : Number(i.max);
  i.value = Math.max(lo, Math.min(hi, (parseInt(i.value, 10) || 0) + Number(b.dataset.step)));
  i.dispatchEvent(new Event('input', { bubbles: true }));
});
document.addEventListener('input', (e) => {
  const row = e.target.closest('[data-held]'); if (!row || row.closest('form[data-visit-form]')) return; // phiếu đơn tự vẽ "Còn N" (trừ đi)
  const v = parseInt(e.target.value, 10) || 0, out = row.querySelector('[data-left]');
  if (out) out.textContent = v ? `còn ${(Number(row.dataset.held) + v).toLocaleString('vi-VN')}` : '';
});
// Nhập bù: bấm điểm bán thì lấy giờ đang chọn trong ô giờ, không phải giờ lúc mở trang
document.addEventListener('click', (e) => {
  const a = e.target.closest('a[data-time-from]'); if (!a) return;
  const t = document.querySelector(a.dataset.timeFrom)?.value;
  if (/^\d\d:\d\d$/.test(t || '')) a.href = a.href.replace(/T\d\d(:|%3A)\d\d/, 'T' + t);
});
// Content-Security-Policy không cho thuộc tính onclick/onchange/onsubmit: các hành vi nhỏ gắn bằng data-* ở đây
// esc(): mã hóa HTML mọi chữ người dùng nhập trước khi ghép vào chuỗi HTML (chú thích bản đồ, TV)
window.esc = (t) => String(t ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
document.addEventListener('change', (e) => { if (e.target.matches('[data-autosubmit]')) e.target.form?.requestSubmit(); });
document.addEventListener('submit', (e) => {
  const msg = e.target.dataset?.confirm || e.submitter?.dataset?.confirm;
  if (msg && !confirm(msg)) e.preventDefault();
}, true);
document.addEventListener('click', (e) => {
  if (e.target.closest('[data-print]')) { window.print(); return; }
  const row = e.target.closest('[data-href]');
  if (row && !e.target.closest('a,button,input,select,textarea,label')) bsGo(row.dataset.href);
});
document.addEventListener('keydown', (e) => {
  if (e.key !== 'Enter') return;
  const t = e.target.closest('[data-enter-click],[data-href]'); if (!t || t !== e.target) return;
  if (t.dataset.href !== undefined) bsGo(t.dataset.href); else t.click();
});
// Bảng tin tự làm mới: không gọi khi tab đang ẩn
document.addEventListener('htmx:confirm', (e) => {
  if (e.target.matches?.('[data-visible-only]') && document.visibilityState !== 'visible') e.preventDefault();
});
// Gửi giá trị ô đang chọn dưới tên khác (thay cho hx-vals='js:...', cần eval)
document.addEventListener('htmx:configRequest', (e) => {
  const name = e.detail.elt?.dataset?.param; if (name) e.detail.parameters[name] = e.detail.elt.value;
});
// Chọn vai trò trên trang sửa tài khoản: chỉ hiện các ô của vai trò đó
(() => {
  const show = () => { const role = document.querySelector('[data-role]'); if (role) document.querySelectorAll('[data-for]').forEach((x) => { x.hidden = x.dataset.for !== role.value; }); };
  document.addEventListener('change', (e) => { if (e.target.matches('[data-role]')) show(); });
  document.addEventListener('bs:page', show); show();
})();

/* ===== Khung văn phòng và chuyển động (design-system.md 5, 6b, 6c, 6d). Không thư viện; chỉ động khi có thứ đổi; tắt khi máy bật giảm chuyển động ===== */
(() => {
  const calm = () => matchMedia('(prefers-reduced-motion: reduce)').matches, EZ = 'cubic-bezier(.2,.8,.2,1)';
  const anim = (el, k, o) => (calm() || !el?.animate ? null : el.animate(k, Object.assign({ duration: 200, easing: EZ }, o)));
  const store = (s) => ({ get: (k) => { try { return s().getItem(k); } catch { return null; } }, set: (k, v) => { try { if (v == null) s().removeItem(k); else s().setItem(k, v); } catch { /* trình duyệt chặn lưu */ } } });
  const ls = store(() => localStorage), ss = store(() => sessionStorage);
  const icon = (id) => `<svg class="i" aria-hidden="true"><use href="/img/icons.svg#${id}"/></svg>`;
  const office = document.body.classList.contains('office'), root = document.documentElement, content = document.getElementById('content');

  // Thông báo nhỏ góc dưới phải 3 giây; có Hoàn tác thì 6 giây. Rê chuột hoặc đưa bàn phím vào thì dừng đếm
  const toast = (text, o = {}) => {
    let w = document.querySelector('.toasts');
    if (!w) { w = document.createElement('div'); w.className = 'toasts'; w.setAttribute('role', 'status'); w.setAttribute('aria-live', 'polite'); document.body.append(w); }
    const ttl = o.undo ? 6000 : 3000, d = document.createElement('div');
    d.className = 'toast-m' + (o.kind === 'info' ? ' info' : ''); d.style.setProperty('--ttl', ttl + 'ms');
    d.innerHTML = icon(o.kind === 'info' ? 'alert' : 'check') + `<span>${window.esc(text)}</span>` + (o.undo ? '<button type="button" class="tu">Hoàn tác</button>' : '');
    w.append(d);
    let left = ttl, t0 = Date.now(), tm = 0, held = false;
    const bye = () => { clearTimeout(tm); d.classList.add('out'); setTimeout(() => d.remove(), calm() ? 0 : 140); };
    const hold = () => { if (held) return; held = true; clearTimeout(tm); left -= Date.now() - t0; d.classList.add('hold'); };
    const go = () => { if (d.matches(':hover,:focus-within')) return; held = false; d.classList.remove('hold'); t0 = Date.now(); tm = setTimeout(bye, Math.max(left, 600)); };
    d.addEventListener('mouseenter', hold); d.addEventListener('focusin', hold);
    d.addEventListener('mouseleave', () => setTimeout(go)); d.addEventListener('focusout', () => setTimeout(go));
    if (o.undo) d.querySelector('.tu').addEventListener('click', () => { bye(); o.undo(); });
    go(); return bye;
  };
  window.bsToast = toast;
  // Máy chủ báo qua header HX-Trigger: {"bs-toast":"Đã lưu"}
  document.addEventListener('bs-toast', (e) => toast(typeof e.detail?.value === 'string' ? e.detail.value : 'Đã lưu'));

  // Gửi lại một form ẩn (Hoàn tác gọi đúng thao tác ngược đã có sẵn trên máy chủ)
  const post = (url, fields) => {
    const f = document.createElement('form'); f.method = 'post'; f.action = url; f.hidden = true; f.dataset.soft = '';
    const add = (n, v) => { const i = document.createElement('input'); i.type = 'hidden'; i.name = n; i.value = v ?? ''; f.append(i); };
    Object.entries(fields || {}).forEach(([n, v]) => add(n, v));
    const t = document.querySelector('meta[name="xsrf"]'); if (t) add('__RequestVerificationToken', t.content);
    document.body.append(f); f.requestSubmit(); setTimeout(() => f.remove());
  };
  // Câu báo "đã lưu" của máy chủ (TempData) hiện thành thông báo nhỏ; thao tác vừa làm đảo ngược được thì kèm Hoàn tác
  const adopt = () => {
    if (!office) return;
    document.querySelectorAll('#flash .flash').forEach((f) => {
      let u = null; try { u = JSON.parse(ss.get('bs-undo') || 'null'); } catch { /* hỏng thì bỏ */ }
      ss.set('bs-undo', null);
      toast(f.textContent.trim(), u && Date.now() - u.at < 20000 ? { undo: () => post(u.url, u.fields) } : {});
      f.remove();
    });
  };
  adopt(); ss.set('bs-undo', null);

  document.addEventListener('submit', (e) => {
    const f = e.target; if (e.defaultPrevented) return;
    if (f.dataset.undoUrl) { let fields = {}; try { fields = JSON.parse(f.dataset.undoFields || '{}'); } catch { /* không có thì gửi rỗng */ } ss.set('bs-undo', JSON.stringify({ url: f.dataset.undoUrl, fields, at: Date.now() })); }
    // Form gửi thường (không qua htmx): nút hiện vòng quay, giữ bề rộng, không bấm lại được
    if (f.method !== 'post' || f.target || f.matches('[data-no-busy]')) return;
    const b = e.submitter || f.querySelector('button:not([type=button])');
    if (!b?.classList.contains('btn') || b.matches('[data-no-busy]')) return;
    b.style.minWidth = b.offsetWidth + 'px'; b.classList.add('is-busy');
    setTimeout(() => { b.classList.remove('is-busy'); b.style.minWidth = ''; }, 8000);
  });
  addEventListener('pageshow', (e) => { if (e.persisted) document.querySelectorAll('.is-busy').forEach((b) => b.classList.remove('is-busy')); });

  // Nút lưu qua htmx: vòng quay khi đang gửi (site.css, class htmx-request), xong thì xanh "Đã lưu" 1,1 giây
  const submitter = (d) => d.elt?.matches?.('.btn') ? d.elt : d.requestConfig?.triggeringEvent?.submitter || (d.elt?.tagName === 'FORM' ? d.elt.querySelector('.btn-primary:not([type=button])') : null);
  let quiet = false, viaLink = false, numsBefore = null;
  document.addEventListener('htmx:beforeRequest', (e) => {
    const d = e.detail, b = submitter(d);
    quiet = /every /.test(d.elt?.getAttribute?.('hx-trigger') || ''); // tự làm mới định kỳ: không hiện dần cả khối
    viaLink = d.elt?.tagName === 'A';
    if (b && d.requestConfig?.verb !== 'get') { b.style.minWidth = b.offsetWidth + 'px'; b._bsSave = true; }
  });
  document.addEventListener('htmx:afterRequest', (e) => {
    const b = submitter(e.detail); if (!b?._bsSave) return; b._bsSave = false;
    if (!e.detail.successful || !b.isConnected || !b.classList.contains('btn-primary')) { b.style.minWidth = ''; return; }
    b.classList.add('is-done'); setTimeout(() => { b.classList.remove('is-done'); b.style.minWidth = ''; }, document.body.classList.contains('field') ? 2000 : 1100); // điện thoại: 2 giây (design-system §6)
  });

  // Số chạy từ giá trị đang có tới giá trị mới trong 0,65 giây, tô xanh thoáng qua
  const RX = /\d[\d.]*(?:,\d+)?/, val = (s) => parseFloat(s.replace(/\./g, '').replace(',', '.'));
  const NUM = '.stat>b,.tile>b,.td-n,.f-stats b,.f-total b,[data-roll]';
  const lead = (el) => [...el.childNodes].find((n) => n.nodeType === 3 && RX.test(n.textContent));
  const num = (el) => { const n = lead(el), m = n && n.textContent.match(RX); return m ? val(m[0]) : null; };
  const roll = (node, from) => {
    if (calm() || !node) return; const raw = node.textContent, m = raw.match(RX); if (!m) return;
    const to = val(m[0]), dec = (m[0].split(',')[1] || '').length; if (!isFinite(to) || to === from) return;
    const grp = /\./.test(m[0]) || to >= 1000, t0 = performance.now(); let last = raw;
    const f = (v) => { const [i, d] = v.toFixed(dec).split('.'); return (grp ? i.replace(/\B(?=(\d{3})+(?!\d))/g, '.') : i) + (d ? ',' + d : ''); };
    const step = (now) => {
      if (node.textContent !== last) return; // máy chủ vừa vẽ lại lần nữa
      const k = Math.min(1, (now - t0) / 650), ez = 1 - (1 - k) ** 3;
      if (k < 1) { node.textContent = last = raw.slice(0, m.index) + f(from + (to - from) * ez) + raw.slice(m.index + m[0].length); requestAnimationFrame(step); } else node.textContent = raw;
    };
    requestAnimationFrame(step);
  };
  const rememberNums = () => { numsBefore = [...document.querySelectorAll(NUM)].map(num); };
  document.addEventListener('htmx:beforeSwap', rememberNums);

  // Phần mới tải hiện dần 0,2 giây (không áp cho khối tự làm mới định kỳ)
  let ready = false;
  document.addEventListener('htmx:load', (e) => { const el = e.detail.elt; if (ready && !quiet && el !== document.body) anim(el, [{ opacity: 0 }, { opacity: 1 }]); });

  // Đầu bảng dính: bảng không cuộn ngang thì thẻ không làm khung cuộn riêng (overflow: clip) để tiêu đề cột dính theo trang
  const fit = () => {
    if (!office) return;
    document.querySelectorAll('.card-t').forEach((c) => { c.classList.remove('fits'); if (getComputedStyle(c).maxHeight === 'none' && c.scrollWidth <= c.clientWidth + 1) c.classList.add('fits'); });
    const n = content?.querySelector(':scope > .subnav'), cs = n && getComputedStyle(n);
    content?.style.setProperty('--stick', cs?.position === 'sticky' ? n.offsetHeight + parseFloat(cs.top) + 'px' : '0px');
  };
  let fitT = 0; addEventListener('resize', () => { clearTimeout(fitT); fitT = setTimeout(fit, 150); });

  const settled = () => {
    adopt(); fit(); cards(); dirty();
    const now = [...document.querySelectorAll(NUM)];
    if (numsBefore && now.length === numsBefore.length) now.forEach((el, i) => { const v = num(el); if (numsBefore[i] != null && v != null && v !== numsBefore[i]) { roll(lead(el), numsBefore[i]); el.classList.remove('bs-up'); void el.offsetWidth; el.classList.add('bs-up'); } });
    numsBefore = null;
  };
  document.addEventListener('htmx:afterSettle', (e) => {
    settled();
    // Đổi trang bằng liên kết htmx (phân trang): đưa phần mới lên đầu vùng nội dung nếu nó đang nằm khuất phía trên
    const t = e.detail.target, el = t?.isConnected ? t : t?.id && document.getElementById(t.id);
    if (viaLink && content && el && el.getBoundingClientRect().top < content.getBoundingClientRect().top) el.scrollIntoView({ block: 'start', behavior: calm() ? 'auto' : 'smooth' });
    viaLink = quiet = false;
  });

  // Menu trái: nút ‹ thu gọn còn cột biểu tượng (nhớ lựa chọn); dưới 900 px mở bằng nút menu
  const side = document.getElementById('side');
  if (side && office) {
    const tg = side.querySelector('[data-side-toggle]'), open = document.querySelector('[data-side-open]'), scrim = document.querySelector('.side-scrim');
    const paint = () => { const m = root.classList.contains('side-mini'); tg?.setAttribute('aria-expanded', String(!m)); tg?.setAttribute('aria-label', m ? 'Mở rộng menu' : 'Thu gọn menu'); if (tg) tg.dataset.tt = m ? 'Mở rộng menu' : 'Thu gọn menu'; };
    tg?.addEventListener('click', () => { root.classList.toggle('side-mini'); ls.set('bs-side-mini', root.classList.contains('side-mini') ? '1' : '0'); paint(); fit(); });
    paint();
    const drawer = (on) => { root.classList.toggle('side-on', on); if (scrim) scrim.hidden = !on; open?.setAttribute('aria-expanded', String(on)); (on ? side.querySelector('nav a.on, nav a') : open)?.focus(); };
    open?.addEventListener('click', () => drawer(true));
    document.querySelectorAll('[data-side-close]').forEach((x) => x.addEventListener('click', () => drawer(false)));
    document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && root.classList.contains('side-on')) drawer(false); });
  }
  // Vạch chọn trượt từ mục cũ sang mục mới (menu trái, hàng tab). soft-nav.js gọi before trước khi thay nội dung, after ngay sau đó
  const INK = [['#side nav', 'a.on', '::before', true], ['#content > .subnav', 'a[aria-current]', '::after', false]];
  const inkAt = ([box, on]) => document.querySelector(box + ' ' + on);
  let inkWas = [];
  window.bsSwap = {
    before: (same) => { if (same) rememberNums(); inkWas = INK.map((k) => inkAt(k)?.getBoundingClientRect()); },
    after: () => {
      settled();
      INK.forEach((k, i) => {
        const was = inkWas[i], cur = inkAt(k), r = cur?.getBoundingClientRect(); if (!was || !r || (was.top === r.top && was.left === r.left)) return;
        anim(cur, [{ transform: k[3] ? `translateY(${was.top - r.top}px)` : `translateX(${was.left - r.left}px) scaleX(${was.width / r.width})` }, { transform: 'none' }], { duration: 300, pseudoElement: k[2] });
      });
    },
  };

  // Thẻ thu/mở: data-collapse trên thẻ có tiêu đề h2; nhớ theo trang
  const cards = () => {
    const CK = 'bs-cards:' + location.pathname;
    let shut = {}; try { shut = JSON.parse(ls.get(CK) || '{}'); } catch { /* hỏng thì mở hết */ }
    document.querySelectorAll('[data-collapse]:not([data-collapse-ready])').forEach((card, i) => {
      const h = card.querySelector(':scope > h2, :scope > header'); if (!h) return;
      card.dataset.collapseReady = '';
      const key = card.dataset.collapse || card.id || String(i), b = document.createElement('button');
      b.type = 'button'; b.className = 'card-tg'; b.innerHTML = icon('chev');
      const head = document.createElement('div'); head.className = 'card-hd'; h.replaceWith(head); head.append(h, b);
      const set = (c) => { card.classList.toggle('is-closed', c); b.setAttribute('aria-expanded', String(!c)); b.setAttribute('aria-label', (c ? 'Mở ' : 'Thu gọn ') + h.textContent.trim().toLowerCase()); };
      set(!!shut[key]);
      b.addEventListener('click', () => { const c = !card.classList.contains('is-closed'); set(c); try { shut = JSON.parse(ls.get(CK) || '{}'); } catch { shut = {}; } if (c) shut[key] = 1; else delete shut[key]; ls.set(CK, JSON.stringify(shut)); });
    });
  };

  // Thanh "N thay đổi chưa lưu" trượt lên ở chân trang: form có data-dirty-bar, thanh là .dbar bên trong
  const dirty = () => document.querySelectorAll('form[data-dirty-bar]:not([data-dirty-ready])').forEach((f) => {
    const bar = f.querySelector('.dbar'); if (!bar) return;
    f.dataset.dirtyReady = '';
    const out = bar.querySelector('.dbar-n b'); let err = !!bar.querySelector('[role=alert]');
    const fields = () => [...f.elements].filter((x) => x.matches('input:not([type=hidden]):not([type=submit]):not([type=button]),select,textarea') && !bar.contains(x));
    const changed = (x) => (x.type === 'checkbox' || x.type === 'radio' ? x.checked !== x.defaultChecked : x.tagName === 'SELECT' ? [...x.options].some((o) => o.selected !== o.defaultSelected) : x.value !== x.defaultValue);
    const draw = () => { let n = 0; fields().forEach((x) => { const c = changed(x); x.classList.toggle('changed', c); if (c) n++; }); if (out) out.textContent = n; const on = n > 0 || err; bar.classList.toggle('on', on); bar.inert = !on; };
    f.addEventListener('input', draw); f.addEventListener('change', draw);
    bar.querySelector('[data-dirty-cancel]')?.addEventListener('click', () => { f.reset(); err = false; bar.querySelector('[role=alert]')?.remove(); fields()[0]?.dispatchEvent(new Event('input', { bubbles: true })); draw(); });
    f.querySelector('[data-dirty-default]')?.addEventListener('click', () => { fields().forEach((x) => { if (x.dataset.default) x.checked = x.dataset.default === '1'; }); draw(); });
    draw();
  });

  // Ảnh không mở được (file mất, chưa có ảnh): thay bằng ô biểu tượng trung tính
  document.addEventListener('error', (e) => {
    const i = e.target; if (i.tagName !== 'IMG' || !i.matches('[data-fallback]')) return;
    const d = document.createElement('span'); d.className = 'noimg ' + i.className; d.setAttribute('role', 'img'); d.setAttribute('aria-label', 'Chưa có ' + (i.alt || 'ảnh').toLowerCase()); d.innerHTML = icon(i.dataset.fallback || 'camera');
    (i.closest('[data-photo-link]') || i).replaceWith(d);
  }, true);

  // Danh sách chọn một (cột trái của màn hai cột): dòng đang chọn nền xanh nhạt
  document.addEventListener('click', (e) => {
    const it = e.target.closest('[data-pick]'); if (!it) return; const box = it.closest('[data-picks]'); if (!box) return;
    box.querySelectorAll('[data-pick]').forEach((x) => { x.classList.toggle('is-sel', x === it); x.setAttribute('aria-current', x === it ? 'true' : 'false'); });
  });

  const start = () => { fit(); cards(); dirty(); requestAnimationFrame(() => { ready = true; }); };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start); else start();
})();

// Thanh trên: ô tìm nhanh (Ctrl/⌘ K, htmx tải kết quả) và chuông việc đang chờ
(() => {
  const dlg = document.getElementById('qs'); if (!dlg) return;
  const input = dlg.querySelector('input'), list = dlg.querySelector('#qs-l');
  const hits = () => [...list.querySelectorAll('a')];
  let at = 0;
  const mark = () => hits().forEach((a, i) => { a.classList.toggle('on', i === at); a.setAttribute('aria-selected', String(i === at)); if (i === at) a.scrollIntoView({ block: 'nearest' }); });
  const open = () => { if (dlg.open) return; dlg.showModal(); input.select(); if (!list.childElementCount) htmx.trigger(input, 'qs-load'); };
  document.querySelectorAll('[data-qs-open]').forEach((b) => b.addEventListener('click', open));
  document.addEventListener('keydown', (e) => { if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); open(); } });
  dlg.addEventListener('click', (e) => { if (e.target === dlg) dlg.close(); });
  list.addEventListener('htmx:afterSwap', () => { at = 0; mark(); });
  input.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') { e.preventDefault(); dlg.close(); return; }
    const n = hits().length; if (!n) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); at = (at + (e.key === 'ArrowDown' ? 1 : n - 1)) % n; mark(); }
    else if (e.key === 'Enter') { e.preventDefault(); hits()[at]?.click(); }
  });

  document.addEventListener('bs:page', () => { if (dlg.open) dlg.close(); });

  const bell = document.querySelector('[data-bell]'), pop = document.getElementById('bell-pop'); if (!bell || !pop) return;
  const show = (on) => { pop.hidden = !on; bell.setAttribute('aria-expanded', String(on)); if (on) { htmx.trigger(pop, 'bell-load'); pop.querySelector('a')?.focus(); } };
  pop.addEventListener('htmx:afterSwap', () => { if (!pop.hidden) pop.querySelector('a')?.focus(); });
  bell.addEventListener('click', (e) => { e.stopPropagation(); show(pop.hidden); });
  document.addEventListener('click', (e) => { if (!pop.hidden && !pop.contains(e.target)) show(false); });
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && !pop.hidden) { show(false); bell.focus(); } });
  document.addEventListener('bs:page', () => { if (!pop.hidden) show(false); });
})();

// Gợi ý khi rê chuột (design-system.md 6e, như bản mẫu): mọi phần tử có data-tt, "|" xuống dòng, dòng đầu đậm.
// Văn phòng: thuộc tính title và <title> trong hình SVG cũng hiện bằng khung này (chuyển sang data-tt lúc rê lần đầu để trình duyệt không hiện thêm khung vàng).
(() => {
  if (!document.body.classList.contains('office')) return;
  const tip = document.createElement('div'); tip.className = 'vtip'; tip.hidden = true; tip.setAttribute('role', 'tooltip'); document.body.append(tip);
  let cur = null;
  const adopt = (el) => {
    if (el.dataset.tt != null) return el;
    let t = el.getAttribute('title'); const s = el instanceof SVGElement ? el.querySelector(':scope > title') : null;
    if (t != null) { el.removeAttribute('title'); if (!el.getAttribute('aria-label') && !el.textContent.trim()) el.setAttribute('aria-label', t); }
    else if (s) { t = s.textContent; s.remove(); if (!el.getAttribute('aria-label')) el.setAttribute('aria-label', t); }
    // Hình nhỏ đã có nhãn đọc màn hình (role=img) thì dùng luôn nhãn đó làm gợi ý
    else if (el.matches('[role=img][aria-label]')) t = el.getAttribute('aria-label').replace(/\.\s+/g, '|');
    t = (t || '').trim(); if (!t) return null;
    // "Nhãn: giá trị" thành hai dòng như bản mẫu
    if (!/[|\n]/.test(t)) { const i = t.indexOf(': '); if (i > 0 && i < 60) t = t.slice(0, i) + '|' + t.slice(i + 2); }
    el.dataset.tt = t.replace(/\n+/g, '|'); return el;
  };
  const find = (n) => {
    for (let e = n; e && e !== document.body; e = e.parentElement || e.parentNode) {
      if (!(e instanceof Element)) continue;
      if (e.matches('.leaflet-container, .leaflet-container *, input, select, textarea, option, .vtip')) return null;
      if (e.dataset?.tt != null || e.hasAttribute('title') || (e instanceof SVGElement && e.querySelector(':scope > title')) || e.matches('svg[role=img][aria-label], span[role=img][aria-label]:not(.noimg)')) return adopt(e);
    }
    return null;
  };
  const place = (x, y) => { const r = tip.getBoundingClientRect(); tip.style.left = Math.max(8, Math.min(x + 14, innerWidth - r.width - 8)) + 'px'; tip.style.top = (y + r.height + 24 > innerHeight ? y - r.height - 10 : y + 16) + 'px'; };
  const fill = (el) => { tip.textContent = ''; el.dataset.tt.split('|').forEach((s, i) => { const d = document.createElement(i ? 'span' : 'b'); d.textContent = s; tip.append(d); }); };
  const hide = () => { tip.hidden = true; cur = null; };
  document.addEventListener('pointermove', (e) => {
    if (e.pointerType === 'touch') return;
    const el = find(e.target); if (!el) return hide();
    if (el !== cur) { cur = el; fill(el); tip.hidden = false; }
    place(e.clientX, e.clientY);
  }, { passive: true });
  // Bàn phím: đưa vào phần tử có gợi ý thì hiện ngay dưới nó
  document.addEventListener('focusin', (e) => { const el = e.target instanceof Element && find(e.target); if (!el || el !== e.target || !el.matches(':focus-visible')) return; cur = el; fill(el); tip.hidden = false; const r = el.getBoundingClientRect(); place(r.left, r.bottom - 8); });
  document.addEventListener('focusout', hide);
  addEventListener('scroll', hide, true); document.addEventListener('pointerdown', hide); document.addEventListener('keydown', (e) => { if (e.key === 'Escape') hide(); });
})();

// Bấm tiêu đề cột có data-sortable để xếp lại bảng theo cột đó (số kiểu Việt Nam; ô trống xuống cuối). Bấm lần nữa thì đảo chiều.
document.addEventListener('click', (e) => {
  const th = e.target.closest('th[data-sortable]'); if (!th) return;
  const table = th.closest('table'), body = table?.tBodies[0]; if (!body) return;
  const row = th.parentElement; let col = 0;
  for (const c of row.cells) { if (c === th) break; col += c.colSpan || 1; }
  const first = th.dataset.sortable === 'asc' ? 'ascending' : 'descending';
  const dir = th.getAttribute('aria-sort') === first ? (first === 'ascending' ? 'descending' : 'ascending') : first;
  row.querySelectorAll('th[aria-sort]').forEach((x) => x.removeAttribute('aria-sort')); th.setAttribute('aria-sort', dir);
  const val = (tr) => { let i = 0; for (const c of tr.cells) { if (i === col) { if (c.dataset.sort != null) return parseFloat(c.dataset.sort); const m = c.textContent.replace(/\./g, '').replace(',', '.').match(/-?\d+(\.\d+)?/); return m ? parseFloat(m[0]) : null; } i += c.colSpan || 1; } return null; };
  const rows = [...body.rows].filter((r) => r.cells.length > 1);
  rows.sort((a, b) => { const x = val(a), y = val(b); if (x == null) return y == null ? 0 : 1; if (y == null) return -1; return dir === 'ascending' ? x - y : y - x; });
  rows.forEach((r) => body.append(r));
});

// Bản đồ Leaflet ở văn phòng: khung đổi cỡ (thu menu trái, đổi cửa sổ, mở thẻ) thì vẽ lại nền, tránh dải xám bên phải
window.bsMapFit = () => {
  if (!window.L?.Map || !window.ResizeObserver || L.Map._bsFit) return; L.Map._bsFit = true;
  window.bsMaps = [];
  L.Map.addInitHook(function () { window.bsMaps.push(this); let t = 0; const ro = new ResizeObserver(() => { clearTimeout(t); t = setTimeout(() => this.invalidateSize({ pan: false }), 60); }); ro.observe(this.getContainer()); this.on('unload', () => { clearTimeout(t); ro.disconnect(); }); });
};
window.bsMapFit();

// Ô ngày và ô tháng: hiện 19/12/2026 hay Tháng 12/2026 dù trình duyệt đặt tiếng Anh (phần hiện chữ ở site.css, input[data-vi]); bấm đâu trong ô cũng mở lịch
(() => {
  const vi = (x) => {
    const [y, m, d] = x.value.split('-');
    x.dataset.vi = !x.value ? (x.type === 'month' ? 'Chọn tháng' : 'Chọn ngày') : x.type === 'month' ? `Tháng ${+m}/${y}` : `${d}/${m}/${y}`;
    x.toggleAttribute('data-empty', !x.value);
  };
  const all = () => document.querySelectorAll('input[type=date],input[type=month]').forEach(vi);
  ['input', 'change', 'focusout'].forEach((n) => document.addEventListener(n, (e) => { if (e.target.matches?.('input[type=date],input[type=month]')) vi(e.target); }));
  document.addEventListener('reset', () => setTimeout(all));
  document.addEventListener('click', (e) => { const x = e.target; if (x.matches?.('input[type=date],input[type=month]') && !x.readOnly && !x.disabled) try { x.showPicker?.(); } catch { /* trình duyệt không cho mở */ } });
  ['htmx:afterSettle', 'bs:page'].forEach((n) => document.addEventListener(n, all)); all();
})();
