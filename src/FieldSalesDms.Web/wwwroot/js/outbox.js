// Hàng đợi phiếu trong máy (BR-185, BR-199): ghi IndexedDB trước rồi mới gửi; mã phiếu sinh trên máy nên gửi lại không trùng.
// Gửi theo thứ tự điểm bán mới → phiếu nhận → phiếu đơn, trong mỗi loại theo giờ lập; ảnh gửi trước, nhận mã ảnh rồi mới gửi phiếu.
// 200 → xóa khỏi hàng đợi; 422 → giữ lại, báo lỗi cho chuyên viên; 401 → dừng, mời đăng nhập lại; mất mạng hoặc lỗi máy chủ → chờ rồi thử lại.
// Gửi khi tải trang, khi có mạng lại, khi mở lại ứng dụng và mỗi 60 giây. Không theo dõi nền, không Background Sync.
(() => {
  const ST = 'outbox', RANK = { outlet: 0, receipt: 1, visit: 2 };
  const URL = { outlet: '/field/api/outlets', receipt: '/field/api/receipts', visit: '/field/api/visits' };
  const KIND = { outlet: 'OutletFront', receipt: 'ReceiptDocument', visit: 'VisitCheckIn' };
  const api = { _fetch: (u, o) => fetch(u, { credentials: 'same-origin', ...o }), dbName: window.BsOutboxDb || 'fieldsales' };
  let dbp = null, busy = null, loginNeeded = false;
  const open = () => dbp || (dbp = new Promise((ok, no) => {
    const r = indexedDB.open(api.dbName, 1);
    r.onupgradeneeded = () => r.result.createObjectStore(ST, { keyPath: 'clientId' });
    r.onsuccess = () => ok(r.result); r.onerror = () => no(r.error);
  }));
  const run = async (mode, fn) => {
    const db = await open();
    return new Promise((ok, no) => {
      const t = db.transaction(ST, mode), req = fn(t.objectStore(ST));
      t.oncomplete = () => ok(req ? req.result : undefined); t.onerror = () => no(t.error);
    });
  };
  const all = () => run('readonly', (s) => s.getAll());
  const put = (rec) => run('readwrite', (s) => s.put(rec));
  const del = (id) => run('readwrite', (s) => s.delete(id));
  const token = () => document.querySelector('meta[name="xsrf"]')?.content || '';
  const nextDelay = (n, rnd = Math.random) => Math.min(300, 2 ** n) * (0.5 + rnd()) * 1000;

  const sendPhoto = (rec) => {
    const f = new FormData();
    f.append('file', rec.photo, 'anh.jpg');
    if (rec.thumb) f.append('thumb', rec.thumb, 'nho.jpg');
    if (rec.photoMeta) f.append('meta', JSON.stringify(rec.photoMeta));
    return api._fetch('/field/photos?kind=' + KIND[rec.kind], { method: 'POST', body: f, headers: { RequestVerificationToken: token() } });
  };
  const sendOne = async (rec) => {
    if (rec.photo && !rec.photoId) {
      const r = await sendPhoto(rec);
      if (!r.ok) return r;
      rec.photoId = (await r.json()).id; await put(rec);
    }
    const body = { ...rec.payload, sentAt: new Date().toISOString(), queued: rec.attempts > 0 || !!rec.offline };
    if (rec.photoId) body[rec.kind === 'outlet' ? 'frontPhotoId' : 'photoId'] = rec.photoId;
    return api._fetch(URL[rec.kind], { method: 'POST', headers: { 'Content-Type': 'application/json', RequestVerificationToken: token() }, body: JSON.stringify(body) });
  };

  const flush = () => busy || (busy = (async () => {
    let sent = 0, failed = 0;
    try {
      const now = Date.now();
      const list = (await all()).filter((r) => r.state !== 'error' && (r.nextAt || 0) <= now)
        .sort((a, b) => RANK[a.kind] - RANK[b.kind] || a.createdAt - b.createdAt);
      for (const rec of list) {
        let r = null;
        try { r = await sendOne(rec); } catch { r = null; }
        if (r && r.ok) {
          const result = await r.json().catch(() => ({}));
          await del(rec.clientId); sent++; loginNeeded = false;
          document.dispatchEvent(new CustomEvent('outbox:sent', { detail: { clientId: rec.clientId, kind: rec.kind, result } }));
          continue;
        }
        failed++;
        if (r && r.status === 401) { loginNeeded = true; break; }
        if (r && [403, 404, 413, 422].includes(r.status)) {
          rec.state = 'error'; rec.lastError = (await r.json().catch(() => ({}))).error || 'Không lưu được phiếu này.';
          await put(rec); continue;
        }
        // mất mạng, lỗi máy chủ, phiên cũ hoặc quá giới hạn ảnh: chờ rồi gửi lại, giữ đúng thứ tự
        rec.attempts = (rec.attempts || 0) + 1; rec.nextAt = Date.now() + nextDelay(rec.attempts); rec.state = 'pending';
        await put(rec); break;
      }
    } finally { busy = null; draw(); }
    return { sent, failed };
  })());

  const enqueue = async (kind, payload, photo) => {
    await put({
      clientId: payload.clientId, kind, createdAt: Date.now(), payload, photo: photo?.blob || null, thumb: photo?.thumb || null,
      photoMeta: photo?.meta || null, photoId: null, attempts: 0, nextAt: 0, state: 'pending', offline: !navigator.onLine,
    });
    draw();
    return flush();
  };
  const items = async () => (await all()).sort((a, b) => a.createdAt - b.createdAt);
  const pendingCount = async () => (await all()).length;
  const oldestPendingAt = async () => { const l = await items(); return l.length ? new Date(l[0].createdAt) : null; };
  const retry = async (id) => { const l = await all(), r = l.find((x) => x.clientId === id); if (r) { r.state = 'pending'; r.nextAt = 0; await put(r); } return flush(); };
  const remove = async (id) => { await del(id); draw(); };
  const clearAll = async () => { await run('readwrite', (s) => s.clear()); if (window.BsDraft) BsDraft.clearAll(); };

  // Dải "N phiếu chờ gửi" đầu trang; danh sách chờ gửi trong Lịch sử ([data-outbox-list])
  const esc = (t) => String(t ?? '').replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  async function draw() {
    let l = [];
    try { l = await items(); } catch { return; }
    const strip = document.querySelector('[data-outbox-strip]');
    if (strip) {
      const err = l.filter((r) => r.state === 'error').length;
      strip.hidden = !l.length && !loginNeeded;
      strip.classList.toggle('bad', !!err || loginNeeded);
      strip.textContent = loginNeeded ? 'Phiên đăng nhập đã hết. Đăng nhập lại để gửi phiếu.'
        : err ? `${err} phiếu không gửi được, mở Lịch sử để xem` : `${l.length} phiếu chờ gửi. Tự gửi khi có mạng`;
      if (loginNeeded) strip.href = '/account/login?ReturnUrl=' + encodeURIComponent(location.pathname);
    }
    const box = document.querySelector('[data-outbox-list]');
    if (box) {
      box.innerHTML = l.map((r) => `<li data-outbox-id="${esc(r.clientId)}"><span class="f-list-t"><b>${esc(r.payload.label || 'Phiếu chưa gửi')}</b>`
        + `<small>${new Date(r.createdAt).toLocaleString('vi-VN', { hour: '2-digit', minute: '2-digit', day: '2-digit', month: '2-digit' })}`
        + `${r.lastError ? ' · ' + esc(r.lastError) : ''}</small></span><span class="tag ${r.state === 'error' ? 'bad' : 'warn'}">${r.state === 'error' ? 'Lỗi' : 'Chờ gửi'}</span>`
        + `${r.state === 'error' ? `<button type="button" class="f-link" data-outbox-retry>Gửi lại</button>` : ''}</li>`).join('');
      box.hidden = !l.length;
    }
  }
  document.addEventListener('click', (e) => {
    const b = e.target.closest('[data-outbox-retry]');
    if (b) retry(b.closest('[data-outbox-id]').dataset.outboxId);
  });

  // Mở Hôm nay: ghi điểm vị trí (nếu có) và giờ phiếu cũ nhất còn chờ gửi (BR-120, BR-199)
  document.addEventListener('geo:once', async (e) => {
    if (!document.querySelector('[data-geo-ping]')) return;
    const p = e.detail, n = await pendingCount().catch(() => 0), oldest = await oldestPendingAt().catch(() => null);
    api._fetch('/field/api/pings', {
      method: 'POST', headers: { 'Content-Type': 'application/json', RequestVerificationToken: token() },
      body: JSON.stringify({ lat: p?.lat ?? null, lng: p?.lng ?? null, accuracy: p?.accuracy ?? null, outboxPending: n, outboxOldestAt: oldest }),
    }).catch(() => {});
  });

  // Đăng xuất: hỏi lại nếu còn phiếu chờ gửi, rồi xóa hàng đợi và nháp trong máy (BR-203)
  document.addEventListener('submit', async (e) => {
    const f = e.target.closest('form[data-logout]');
    if (!f || f.dataset.ok) return;
    e.preventDefault();
    const n = await pendingCount().catch(() => 0);
    if (n && !confirm(`Còn ${n} phiếu chưa gửi. Đăng xuất bây giờ thì các phiếu này mất. Vẫn đăng xuất?`)) return;
    await clearAll().catch(() => {});
    f.dataset.ok = '1'; f.submit();
  });

  window.BsOutbox = { enqueue, flush, pendingCount, oldestPendingAt, items, retry, remove, clearAll, nextDelay, draw, _api: api };
  if (!window.indexedDB) return;
  if (navigator.storage && navigator.storage.persist) navigator.storage.persist().catch(() => {});
  addEventListener('online', flush);
  document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') flush(); });
  setInterval(flush, 60000);
  flush();
})();
