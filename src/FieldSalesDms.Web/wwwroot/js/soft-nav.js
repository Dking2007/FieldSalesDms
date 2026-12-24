// Chuyển trang êm ở văn phòng (design-system.md 6f): bấm tab, kỳ, bộ lọc, dòng bảng hay nút lưu thì chỉ thay phần nội dung bị đổi.
// Menu, nền động và thanh trên đứng yên; cùng một màn thì giữ nguyên chỗ đang xem; quay lại thì về đúng chỗ cũ.
// Trang vẫn do máy chủ vẽ: không có JS, lỗi mạng hoặc trang khác khung thì trình duyệt mở như thường.
(() => {
  const content = document.getElementById('content');
  if (!content || !document.body.classList.contains('office')) return;
  const calm = () => matchMedia('(prefers-reduced-motion: reduce)').matches;
  const anim = (el, k, o) => { if (!calm()) el.animate?.(k, { duration: 220, easing: 'cubic-bezier(.2,.8,.2,1)', ...o }); };
  const topbar = content.querySelector(':scope > .topbar'), head = document.head;

  // ----- Chỗ đang xem của từng trang trong lịch sử -----
  const tops = (() => { try { return JSON.parse(sessionStorage.getItem('bs-scroll') || '{}'); } catch { return {}; } })();
  const newKey = () => Date.now().toString(36) + Math.random().toString(36).slice(2, 6);
  let cur = new URL(location.href), key = history.state?.bsKey;
  const tag = () => { key = newKey(); history.replaceState({ ...history.state, bsKey: key }, ''); };
  const keep = () => {
    tops[key] = Math.round(content.scrollTop);
    const ks = Object.keys(tops); if (ks.length > 60) delete tops[ks[0]];
    try { sessionStorage.setItem('bs-scroll', JSON.stringify(tops)); } catch { /* trình duyệt chặn lưu */ }
  };
  if (!key) tag(); else if (tops[key]) addEventListener('load', () => { content.scrollTop = tops[key]; });
  history.scrollRestoration = 'manual';
  addEventListener('pagehide', keep);
  ['htmx:pushedIntoHistory', 'htmx:replacedInHistory'].forEach((n) => document.addEventListener(n, () => { cur = new URL(location.href); tag(); }));

  // Cùng một màn: đường dẫn giống nhau, chỉ khác số (năm, tháng, tuần, mã) hoặc phần sau dấu hỏi
  const view = (u) => u.pathname.replace(/\/+$/, '').toLowerCase().replace(/\/\d+(?=\/|$)/g, '/#');

  // ----- Vạch chạy trên đỉnh trang khi máy chủ trả lời chậm hơn 0,12 giây -----
  const bar = document.createElement('div'); bar.className = 'bs-load'; bar.hidden = true; document.body.append(bar);
  let barT = 0;
  const busy = (on) => { clearTimeout(barT); if (on) barT = setTimeout(() => { bar.hidden = false; content.setAttribute('aria-busy', 'true'); }, 120); else { bar.hidden = true; content.removeAttribute('aria-busy'); } };

  // ----- So trang cũ với trang mới, chỉ thay phần khác nhau -----
  const WHOLE = 'tbody,select,ul,ol,dl,canvas,svg,form,p,h1,h2,h3,[data-collapse-ready],[data-dirty-ready]';
  const kind = (e) => e.tagName + '#' + e.id + '.' + (e.classList[0] || '');
  const text = (e) => [...e.childNodes].filter((n) => n.nodeType === 3).map((n) => n.textContent.trim()).join('|');
  const attrs = (a, b) => {
    [...a.attributes].forEach((x) => { if (!b.hasAttribute(x.name)) a.removeAttribute(x.name); });
    [...b.attributes].forEach((x) => { if (a.getAttribute(x.name) !== x.value) a.setAttribute(x.name, x.value); });
  };
  const kids = (a, b, out) => {
    const x = [...a.children].filter((n) => n !== topbar), y = [...b.children].filter((n) => !n.matches('.topbar'));
    let i = 0, j = 0;
    while (i < x.length && i < y.length && kind(x[i]) === kind(y[i])) i++;
    while (j < x.length - i && j < y.length - i && kind(x[x.length - 1 - j]) === kind(y[y.length - 1 - j])) j++;
    const after = j ? x[x.length - j] : null, pairs = [];
    for (let k = 0; k < i; k++) pairs.push([x[k], y[k]]);
    for (let k = 0; k < j; k++) pairs.push([x[x.length - 1 - k], y[y.length - 1 - k]]);
    x.slice(i, x.length - j).forEach((n) => n.remove());
    y.slice(i, y.length - j).forEach((n) => { a.insertBefore(n, after); out.push(n); });
    pairs.forEach(([p, q]) => patch(p, q, out));
  };
  const patch = (a, b, out) => {
    if (a.isEqualNode(b)) return;
    if (!a.children.length || !b.children.length || a.matches(WHOLE) || text(a) !== text(b)) { a.replaceWith(b); out.push(b); return; }
    attrs(a, b); kids(a, b, out);
  };
  // Ô người dùng đã sửa thì đánh dấu để được thay bằng ô của trang mới
  const touched = () => content.querySelectorAll('input:not([type=hidden]),select,textarea').forEach((x) => {
    const c = x.type === 'checkbox' || x.type === 'radio' ? x.checked !== x.defaultChecked : x.tagName === 'SELECT' ? [...x.options].some((o) => o.selected !== o.defaultSelected) : x.value !== x.defaultValue;
    if (c) x.setAttribute('data-was', '');
  });

  // ----- Tệp JS, CSS của trang mới -----
  const isLib = (s) => s.includes('/lib/');
  const pageJs = (doc) => [...doc.querySelectorAll('script[src]')].map((s) => s.getAttribute('src')).filter((s) => !/\/(htmx\.min|site|soft-nav|view-tools)\.js/.test(s));
  const assets = async (doc) => {
    const have = new Set([...document.querySelectorAll('link[rel=stylesheet]')].map((l) => l.getAttribute('href')));
    await Promise.all([...doc.querySelectorAll('link[rel=stylesheet]')].filter((l) => !have.has(l.getAttribute('href'))).map((l) => new Promise((ok) => {
      const n = document.createElement('link'); n.rel = 'stylesheet'; n.href = l.getAttribute('href'); n.onload = n.onerror = ok; head.append(n);
    })));
    await Promise.all(pageJs(doc).filter(isLib).map(once));
  };
  const load = (src) => new Promise((ok) => { const s = document.createElement('script'); s.src = src; s.async = false; s.onload = s.onerror = ok; head.append(s); });
  const libs = new Map(pageJs(document).filter(isLib).map((s) => [s, Promise.resolve()]));
  const once = (s) => { if (!libs.has(s)) libs.set(s, load(s)); return libs.get(s); };
  let scripted = pageJs(document).some((s) => !isLib(s));

  // Dọn biểu đồ, bản đồ của trang cũ để không chạy ngầm
  // _animatingZoom: Leaflet không hủy hẹn giờ kết thúc phóng to khi gỡ bản đồ, để nguyên sẽ báo lỗi
  const sweep = () => {
    if (window.Chart) Object.values(Chart.instances).forEach((c) => { if (!c.canvas?.isConnected) c.destroy(); });
    (window.bsMaps || []).splice(0).forEach((m) => { if (m.getContainer().isConnected) window.bsMaps.push(m); else { m._animatingZoom = false; try { m.remove(); } catch { /* khung đã gỡ */ } } });
  };

  // Chỗ cuộn của khung con (danh sách dài bên trong thẻ), nhớ theo vị trí trong trang
  const path = (e) => { const p = []; for (; e && e !== content; e = e.parentElement) p.unshift([...e.parentElement.children].indexOf(e)); return p; };
  const inner = () => [...content.querySelectorAll('*')].filter((e) => e.scrollTop || e.scrollLeft).map((e) => [path(e), e.className, e.scrollTop, e.scrollLeft]);
  const reScroll = (list) => list.forEach(([p, c, t, l]) => { const e = p.reduce((n, i) => n?.children[i], content); if (e && e.className === c) { e.scrollTop = t; e.scrollLeft = l; } });

  const sameFocus = (f) => {
    if (!f || document.activeElement !== document.body) return;
    const q = f.id ? '#' + CSS.escape(f.id) : f.name ? `[name="${CSS.escape(f.name)}"]` : f.href ? `a[href="${CSS.escape(f.href)}"]` : null;
    const el = q && content.querySelector(q); if (!el) return;
    el.focus({ preventScroll: true });
    if (f.at != null && el.setSelectionRange) try { el.setSelectionRange(f.at, f.at); } catch { /* ô không có con trỏ chữ */ }
  };

  async function show(doc, url, o) {
    const same = o.same, next = doc.getElementById('content'), js = pageJs(doc).filter((s) => !isLib(s)), whole = !same || scripted || js.length > 0;
    const a = document.activeElement, focus = content.contains(a) ? { id: a.id, name: a.getAttribute('name'), href: a.getAttribute('href'), at: a.selectionStart } : null;
    await assets(doc);
    const at = o.pop ? o.top || 0 : same ? content.scrollTop : 0, nested = same ? inner() : [], changed = [];
    const swap = async () => {
      window.bsSwap.before(same);
      window.bsPage.abort(); window.bsPage = new AbortController();
      document.querySelectorAll('dialog[open]').forEach((d) => d.close());
      document.title = doc.title;
      const x = head.querySelector('meta[name=xsrf]'), y = doc.querySelector('meta[name=xsrf]'); if (x && y) x.content = y.content;
      chrome(doc, next);
      touched();
      if (whole) {
        // Hàng tab giữ nguyên thẻ để vạch chọn trượt; phần còn lại thay hết vì tệp JS của trang gắn vào đó
        const s = content.querySelector(':scope > .subnav'), t = next.querySelector(':scope > .subnav');
        const keepTabs = s && t && s.children.length === t.children.length;
        if (keepTabs) { attrs(s, t); [...s.children].forEach((e, i) => { if (!e.isEqualNode(t.children[i])) e.replaceWith(t.children[i].cloneNode(true)); }); t.remove(); }
        [...content.children].forEach((e) => { if (e !== topbar && !(keepTabs && e === s)) e.remove(); });
        next.querySelector(':scope > .topbar')?.remove();
        content.append(...next.childNodes);
      } else kids(content, next, changed);
      content.querySelectorAll('[data-was]').forEach((e) => e.removeAttribute('data-was'));
      sweep();
      window.htmx?.process(content);
      window.bsSwap.after();
      content.scrollTop = at;
      for (const s of js) await load(s);
      content.scrollTop = at; reScroll(nested);
      scripted = js.length > 0;
    };
    if (whole && !calm() && !document.hidden && document.startViewTransition) {
      const r = document.documentElement; r.classList.add('bs-vt'); r.classList.toggle('bs-vt-same', same);
      const vt = document.startViewTransition(swap);
      vt.finished.finally(() => r.classList.remove('bs-vt', 'bs-vt-same')); vt.ready.catch(() => { /* trình duyệt bỏ qua hiệu ứng, trang vẫn đổi */ });
      await vt.updateCallbackDone;
    } else await swap();
    changed.slice(0, 60).forEach((e) => anim(e, [{ opacity: 0.25 }, { opacity: 1 }]));

    if (url.hash) document.getElementById(decodeURIComponent(url.hash.slice(1)))?.scrollIntoView({ block: 'start' });
    else if (o.pager) {
      // Sang trang danh sách khác: đưa đầu danh sách vào tầm nhìn
      const box = content.querySelector('.pager')?.closest('#list,section,.card-t,.card-b');
      if (box && box.getBoundingClientRect().top < content.getBoundingClientRect().top) box.scrollIntoView({ block: 'start' });
    } else if (same && changed.length && o.from) {
      // Bấm một dòng mà chỗ thay đổi nằm khuất hẳn phía trên: cuộn êm tới đó để thấy kết quả
      const c = content.getBoundingClientRect(), r = changed.map((e) => e.getBoundingClientRect()).filter((q) => q.height);
      if (r.length && r.every((q) => q.bottom < c.top + 60)) content.scrollTo({ top: content.scrollTop + r[0].top - c.top - 80, behavior: calm() ? 'auto' : 'smooth' });
    }
    if (same) sameFocus(focus);
    else { const h = content.querySelector('h1'); if (h) { h.tabIndex = -1; h.focus({ preventScroll: true }); } }
    document.dispatchEvent(new CustomEvent('bs:page', { detail: { same } }));
  }

  // Menu trái, thẻ phiên tháng và chuông: chỉ cập nhật mục đang chọn và con số
  function chrome(doc, next) {
    document.querySelectorAll('#side nav a').forEach((l) => {
      const n = doc.querySelector(`#side nav a[href="${CSS.escape(l.getAttribute('href'))}"]`); if (!n) return;
      attrs(l, n);
      const p = l.querySelector('.nav-n'), q = n.querySelector('.nav-n');
      if (p && q) p.replaceWith(q); else if (p) p.remove(); else if (q) l.append(q);
    });
    const s = topbar?.querySelector('.sess'), t = next.querySelector('.topbar .sess'); if (s && t && !s.isEqualNode(t)) s.replaceWith(t);
    const b = topbar?.querySelector('[data-bell]'), c = next.querySelector('.topbar [data-bell]');
    if (b && c) { b.setAttribute('aria-label', c.getAttribute('aria-label')); b.querySelector('.dot-n')?.remove(); const d = c.querySelector('.dot-n'); if (d) b.append(d); }
  }

  // ----- Tải trang -----
  let run = null;
  // Rê chuột dừng 90 ms trên menu, tab, chip hay thẻ mặt hàng thì tải trước; bấm trong 8 giây thì dùng luôn. Chỉ các liên kết chuyển màn, trang đó mở ra không ghi gì
  const AHEAD = '#side nav a, .subnav a, nav.chips a, nav.packs a, .ph-tools a:not([download])', ready = new Map();
  let hov = 0;
  const ahead = (a) => {
    const u = new URL(a.href, location.href); if (u.origin !== location.origin || u.href === cur.href || ready.has(u.href) || navigator.connection?.saveData) return;
    const p = fetch(u, { headers: { Accept: 'text/html' }, credentials: 'same-origin', priority: 'low' }).then((r) => (r.ok && (r.headers.get('content-type') || '').includes('text/html') ? r : null), () => null);
    ready.set(u.href, p); setTimeout(() => ready.delete(u.href), 8000);
  };
  addEventListener('pointerover', (e) => { if (e.pointerType === 'touch') return; clearTimeout(hov); const a = e.target.closest?.(AHEAD); if (a && a.href && !/\/(xuat|export|tai)|handler=/i.test(a.href)) hov = setTimeout(() => ahead(a), 90); }, { passive: true });
  const save = async (res) => {
    const cd = res.headers.get('content-disposition') || '', m = cd.match(/filename\*=UTF-8''([^;]+)/i), n = cd.match(/filename="?([^";]+)"?/i);
    const a = document.createElement('a'); a.href = URL.createObjectURL(await res.blob()); a.download = m ? decodeURIComponent(m[1]) : n ? n[1] : 'tai-ve';
    a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 30000);
    document.querySelectorAll('.is-busy').forEach((b) => b.classList.remove('is-busy'));
  };
  async function go(to, o = {}) {
    const url = new URL(to, location.href), post = o.method === 'post';
    run?.abort(); const me = run = new AbortController();
    busy(true);
    try {
      const got = !post && ready.get(url.href); ready.delete(url.href);
      if (post) ready.clear();
      const res = (got && await got) || await fetch(url, { method: post ? 'POST' : 'GET', body: o.body, headers: { Accept: 'text/html' }, signal: me.signal, credentials: 'same-origin' });
      if (me !== run) return;
      if (!(res.headers.get('content-type') || '').includes('text/html')) {
        if (res.ok && res.headers.get('content-disposition')) return await save(res);
        if (post) throw new Error('post');
        location.href = url; return;
      }
      const doc = new DOMParser().parseFromString(await res.text(), 'text/html');
      if (me !== run) return;
      const end = new URL(res.redirected ? res.url : url); if (url.hash && !end.hash) end.hash = url.hash;
      if (!doc.getElementById('content') || !doc.body.classList.contains('office')) {
        if (post && !res.redirected) throw new Error('post');
        location.href = end; return;
      }
      keep();
      const same = !o.pop && view(end) === view(cur);
      if (o.pop) key = history.state?.bsKey || newKey();
      else if (end.href === cur.href || (post && end.pathname === cur.pathname && !res.redirected)) { /* tải lại tại chỗ */ }
      else { key = newKey(); history[post && same ? 'replaceState' : 'pushState']({ bsKey: key }, '', end); }
      cur = new URL(location.href);
      await show(doc, end, { ...o, same: same || (o.pop && view(end) === o.was), top: o.pop ? tops[key] : 0 });
    } catch (e) {
      if (e.name === 'AbortError') return;
      if (!post) { location.href = url; return; }
      document.querySelectorAll('.is-busy').forEach((b) => b.classList.remove('is-busy'));
      window.bsToast('Chưa lưu được. Kiểm tra mạng, tải lại trang rồi thử lại.', { kind: 'info' });
    } finally { if (me === run) { busy(false); run = null; } }
  }
  window.bsGo = (u) => go(u, { from: true });

  // Nghe ở window: chạy sau mọi hàm của trang, hàm nào đã tự xử lý (htmx, hộp hỏi lại) thì bỏ qua
  const OUT = /^\/(account|field|photos|uploads|lib|img)(\/|$)/i;
  addEventListener('click', (e) => {
    if (e.defaultPrevented || e.button || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    const a = e.target.closest?.('a[href]'); if (!a || (a.target && a.target !== '_self') || a.hasAttribute('download') || a.closest('.leaflet-container')) return;
    const u = new URL(a.href, location.href);
    if (u.origin !== location.origin || OUT.test(u.pathname)) return;
    if (u.hash && u.pathname === location.pathname && u.search === location.search) return;
    e.preventDefault();
    if (document.documentElement.classList.contains('side-on')) document.querySelector('[data-side-close]')?.click();
    go(u, { pager: !!a.closest('.pager'), from: !a.closest('.ph,.subnav,.seg') });
  });
  addEventListener('submit', (e) => {
    const f = e.target, b = e.submitter; if (e.defaultPrevented || !(f instanceof HTMLFormElement)) return;
    if ((f.target && f.target !== '_self') || (!content.contains(f) && !('soft' in f.dataset))) return;
    const method = (b?.getAttribute('formmethod') || f.getAttribute('method') || 'get').toLowerCase(); if (method === 'dialog') return;
    const u = new URL(b?.getAttribute('formaction') || f.getAttribute('action') || location.href, location.href);
    if (u.origin !== location.origin || OUT.test(u.pathname)) return;
    const d = new FormData(f, b?.name ? b : undefined);
    e.preventDefault();
    if (method === 'get') { u.search = new URLSearchParams([...d].filter(([, v]) => typeof v === 'string')).toString(); go(u, {}); return; }
    go(u, { method: 'post', body: f.enctype === 'multipart/form-data' ? d : new URLSearchParams([...d].map(([k, v]) => [k, typeof v === 'string' ? v : v.name])) });
  });
  addEventListener('popstate', (e) => {
    e.stopImmediatePropagation();
    const was = view(cur), u = new URL(location.href);
    if (u.pathname === cur.pathname && u.search === cur.search) { cur = u; return; }
    keep(); go(u, { pop: true, was });
  }, true);
})();
