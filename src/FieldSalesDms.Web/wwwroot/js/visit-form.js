// Phiếu đơn F3/F4: kiểm phía máy (tồn, lý do, ảnh) để khóa nút Lưu sớm; máy chủ vẫn kiểm lại hết.
// Lưu phiếu mới qua BsOutbox (IndexedDB) nên mất mạng vẫn lập được (BR-185); sửa phiếu cần có mạng (gửi thẳng).
// Hàm thuần (VisitCalc) không đụng DOM để thử ở /js/tests/visit-form.test.html.
(() => {
  const fmt = (n) => Number(n).toLocaleString('vi-VN');
  const VisitCalc = {
    total: (rows) => rows.reduce((s, r) => s + r.qty * r.price, 0),
    overStock: (rows) => rows.find((r) => r.qty > r.held) || null,
    stockError: (r) => r.held > 0 ? `Chỉ còn ${fmt(r.held)} ${r.unit} ${r.name}` : `Hết ${r.name} trên tay`,
    photoNeeded: (o) => o.require && o.mode === 'OnSite' && (o.result === 'Sold' || !o.familiar),
    uuid: () => (crypto.randomUUID ? crypto.randomUUID() : ([1e7] + -1e3 + -4e3 + -8e3 + -1e11).replace(/[018]/g, (c) => (c ^ crypto.getRandomValues(new Uint8Array(1))[0] & 15 >> c / 4).toString(16))),
  };
  window.VisitCalc = VisitCalc;
  const f = document.querySelector('form[data-visit-form]');
  if (!f) return;

  const d = f.dataset, $ = (s) => f.querySelector(s), $$ = (s) => [...f.querySelectorAll(s)];
  const key = `visit.${d.outletId}${d.visitId ? '.' + d.visitId : ''}${d.backfillAt ? '.bu' : ''}`;
  const startedAt = new Date();
  let deviceId = localStorage.getItem('bs.device');
  if (!deviceId) { deviceId = VisitCalc.uuid(); localStorage.setItem('bs.device', deviceId); }
  let gps = null, photo = null, photoId = d.photoId || null, photoQty = null, current = null, busy = false;

  const result = () => (f.querySelector('input[name=Result]:checked') || {}).value || 'Sold';
  const rows = () => $$('[data-prod]').map((el) => ({
    el, id: +el.dataset.id, price: +el.dataset.price, held: +el.dataset.held, name: el.dataset.name, unit: el.dataset.unit,
    qty: Math.max(0, parseInt(el.querySelector('input').value, 10) || 0),
  }));
  const reason = () => f.querySelector('input[name=NoSaleReasonId]:checked');
  const distance = () => (gps && d.outletLat ? haversine(gps.lat, gps.lng, +d.outletLat, +d.outletLng) : null);
  const familiar = () => d.familiarCandidate === '1' && distance() != null && distance() <= +d.familiarRadius;
  const qtyKey = () => rows().filter((r) => r.qty).map((r) => r.id + ':' + r.qty).join(',');
  function haversine(a, b, c, e) {
    const R = 6371000, r = Math.PI / 180, x = Math.sin((c - a) * r / 2) ** 2 + Math.cos(a * r) * Math.cos(c * r) * Math.sin((e - b) * r / 2) ** 2;
    return 2 * R * Math.asin(Math.sqrt(x));
  }

  const say = (t) => { const p = $('[data-err]'); p.textContent = t || ''; p.hidden = !t; };
  function draw() {
    const res = result();
    $$('[data-when]').forEach((x) => { x.hidden = !!x.dataset.when && x.dataset.when !== res; });
    const list = rows();
    list.forEach((r) => {
      const over = r.qty > r.held, o = r.el.querySelector('[data-over]'), fix = r.el.querySelector('[data-fixq]');
      r.el.classList.toggle('bad', over); r.el.classList.toggle('on', r.el === current);
      o.hidden = !over; o.textContent = over ? VisitCalc.stockError(r) : '';
      fix.hidden = !over || r.held <= 0; fix.textContent = `Sửa thành ${fmt(r.held)}`;
      const left = r.el.querySelector('[data-left]'), price = left.dataset.price || (left.dataset.price = left.textContent.split('·')[1] || '');
      left.textContent = (r.held <= 0 ? 'Hết trên tay' : r.qty === r.held ? 'Hết sau phiếu này' : `Còn ${fmt(over ? r.held : r.held - r.qty)}`) + (price ? ` ·${price}` : '');
    });
    if (res === 'Sold' && photo && photoQty !== null && photoQty !== qtyKey() && familiar()) {
      photo = null; photoQty = null; $('[data-cam-pic]').hidden = true;
      say('Đã đổi số bao sau khi chụp, hãy chụp lại ảnh hàng.');
    }
    $('[data-total]').textContent = fmt(res === 'Sold' ? VisitCalc.total(list) : 0) + ' đ';
    const need = VisitCalc.photoNeeded({ require: d.requirePhoto === '1', mode: d.mode, result: res, familiar: familiar() });
    $('[data-photo-box]').hidden = d.mode !== 'OnSite' && !photoId;
    $('[data-photo-hint]').textContent = need ? (res === 'Sold' && familiar() ? '(bắt buộc, chụp hàng giao)' : '(bắt buộc, chụp mặt tiền)') : '(không bắt buộc)';
    $('[data-save]').disabled = busy || (res === 'Sold' && !!VisitCalc.overStock(list));
    const fb = $('[data-feedback]');
    if (fb) fb.querySelectorAll('[data-fb]').forEach((x) => { const r = list.find((y) => y.id === +x.dataset.fb); x.hidden = res === 'Sold' && r && r.qty > 0; });
  }
  function keep() {
    if (d.visitId) return;
    const q = {}; rows().forEach((r) => { if (r.qty) q[r.id] = r.qty; });
    BsDraft.save(key, { result: result(), q, reason: reason()?.value, note: $('textarea[name=Note]').value, fb: feedback() });
  }
  function restore() {
    const v = d.visitId ? null : BsDraft.load(key);
    if (!v) return;
    const r = f.querySelector(`input[name=Result][value=${v.result}]`); if (r) r.checked = true;
    rows().forEach((x) => { x.el.querySelector('input').value = v.q[x.id] || ''; });
    if (v.reason) { const x = f.querySelector(`input[name=NoSaleReasonId][value="${v.reason}"]`); if (x) x.checked = true; }
    $('textarea[name=Note]').value = v.note || '';
    (v.fb || []).forEach((x) => { const i = f.querySelector(`input[name="fb-${x.productId}"][value=${x.feedback}]`); if (i) i.checked = true; });
  }
  const feedback = () => $$('[data-fb]').map((x) => ({ productId: +x.dataset.fb, feedback: (x.querySelector('input:checked') || {}).value }))
    .filter((x) => x.feedback && !x.hidden);
  const setQty = (row, v) => { row.querySelector('input').value = v > 0 ? v : ''; current = row; draw(); keep(); };

  f.addEventListener('click', (e) => {
    const t = e.target.closest('button'); if (!t) return;
    const row = t.closest('[data-prod]');
    if (t.dataset.add && row) setQty(row, (parseInt(row.querySelector('input').value, 10) || 0) + +t.dataset.add);
    else if (t.dataset.chip) { current = current || rows().find((r) => r.held > 0)?.el || rows()[0]?.el; if (current) setQty(current, (parseInt(current.querySelector('input').value, 10) || 0) + +t.dataset.chip); }
    else if (t.hasAttribute('data-fixq') && row) setQty(row, +row.dataset.held);
    else if (t.dataset.usual) { rows().forEach((r) => { r.el.querySelector('input').value = ''; }); t.dataset.usual.split(',').forEach((p) => { const [id, q] = p.split(':'); const r = f.querySelector(`[data-prod][data-id="${id}"]`); if (r) r.querySelector('input').value = q; }); draw(); keep(); }
    else if (t.hasAttribute('data-note-chip')) { const a = $('textarea[name=Note]'); a.value = a.value ? `${a.value.replace(/[.,\s]+$/, '')}, ${t.textContent}` : t.textContent; keep(); }
    else if (t.hasAttribute('data-gps-retry')) locate();
    else if (t.hasAttribute('data-propose-send')) propose();
  });
  f.addEventListener('focusin', (e) => { const r = e.target.closest('[data-prod]'); if (r) { current = r; draw(); } });
  f.addEventListener('input', () => { draw(); keep(); });
  f.addEventListener('change', () => { draw(); keep(); });

  // Vị trí một lần khi mở phiếu tại chỗ (BR-32, 33, 120)
  async function locate() {
    const box = $('[data-gps]'); if (!box || !window.BsGeo) return;
    box.className = 'f-gps'; box.textContent = 'Đang lấy vị trí…';
    gps = await BsGeo.once();
    const m = distance();
    if (!gps) { box.className = 'f-gps far'; box.innerHTML = 'Không lấy được vị trí. <button type="button" class="f-link" data-gps-retry>Thử lại</button>'; }
    else if (gps.accuracy > 100) { box.className = 'f-gps far'; box.innerHTML = 'Vị trí chưa chính xác, ra chỗ thoáng. <button type="button" class="f-link" data-gps-retry>Thử lại</button>'; }
    else if (m == null) box.textContent = 'Đã lấy vị trí. Điểm bán chưa có vị trí trên bản đồ.';
    else if (m <= +d.radius) { box.className = 'f-gps ok'; box.textContent = `Đúng vị trí, ${BsGeo.label(m)}`; }
    else { box.className = 'f-gps far'; box.textContent = `Cách điểm ${BsGeo.label(m).replace('cách ', '')}. Vẫn lưu được, phiếu ghi xa điểm bán`; }
    draw();
  }

  // Ảnh trong trang (F3c)
  const view = $('[data-cam-view]'), video = $('[data-cam-video]'), file = $('[data-cam-fallback]');
  const stamp = () => ({ outlet: d.outletName, rep: d.rep, lat: gps?.lat, lng: gps?.lng });
  const took = (p) => {
    photo = p; photoId = null; photoQty = qtyKey();
    const img = $('[data-cam-pic]'); img.src = URL.createObjectURL(p.thumb); img.hidden = false;
    $('[data-cam-label]').textContent = 'Chụp lại'; say(''); draw();
  };
  // Màn camera: viên vị trí lấy từ lần định vị lúc mở phiếu (không theo dõi liên tục, BR-120), dấu xem trước đúng chữ sẽ in lên ảnh
  let tick = null;
  const preview = () => {
    const box = $('[data-cam-stamp]'); box.replaceChildren();
    BsCamera.lines(stamp()).forEach((t, i) => { const e = document.createElement(i ? 'span' : 'b'); e.textContent = t; box.append(e); });
  };
  const pill = () => {
    const p = $('[data-cam-gps]'), m = distance(); p.hidden = d.mode !== 'OnSite';
    p.className = 'f-camx-gps' + (!gps || (m != null && m > +d.radius) ? ' far' : '');
    p.textContent = !gps ? 'Chưa có vị trí' : `GPS ±${Math.round(gps.accuracy)} m` + (m != null ? ` · ${BsGeo.label(m).replace('cách ', 'cách điểm ')}` : '');
  };
  const shut = () => { BsCamera.close(); view.hidden = true; clearInterval(tick); document.body.classList.remove('f-cam-on'); };
  $('[data-cam-open]').addEventListener('click', async () => {
    if (!window.BsCamera || !BsCamera.can()) { file.click(); return; }
    try {
      view.hidden = false; document.body.classList.add('f-cam-on'); pill(); preview(); tick = setInterval(preview, 1000);
      await BsCamera.open(video); view.querySelector('[data-cam-shot]').focus();
    } catch { shut(); file.click(); }
  });
  $('[data-cam-shot]').addEventListener('click', async () => { took(await BsCamera.capture(video, { stamp: stamp() })); shut(); });
  $('[data-cam-close]').addEventListener('click', shut);
  view.addEventListener('keydown', (e) => { if (e.key === 'Escape') shut(); });
  file.addEventListener('change', async () => { if (file.files[0]) took(await BsCamera.fromFile(file.files[0], { stamp: stamp() })); file.value = ''; });

  // Đề xuất sửa thông tin điểm bán (BR-57)
  async function propose() {
    const body = {}; f.querySelectorAll('[data-propose]').forEach((i) => { body[i.dataset.propose] = i.value; });
    const msg = $('[data-propose-msg]');
    try {
      const r = await fetch(`/field/api/outlets/${d.outletId}/change-request`, { method: 'POST', headers: { 'Content-Type': 'application/json', RequestVerificationToken: token() }, body: JSON.stringify(body) });
      const j = await r.json().catch(() => ({}));
      msg.className = r.ok ? 'f-ok' : 'f-err'; msg.textContent = r.ok ? j.message : j.error || 'Không gửi được, thử lại.';
    } catch { msg.className = 'f-err'; msg.textContent = 'Cần có mạng để gửi đề xuất sửa.'; }
    msg.hidden = false;
  }
  const token = () => document.querySelector('meta[name="xsrf"]')?.content || '';

  function check() {
    const res = result(), list = rows();
    if (res === 'Sold') {
      if (!list.some((r) => r.qty)) return 'Chọn ít nhất một sản phẩm.';
      const o = VisitCalc.overStock(list); if (o) return VisitCalc.stockError(o) + '.';
    } else {
      if (!reason()) return 'Chọn lý do không bán.';
      if (reason().dataset.needsNote === '1' && !$('textarea[name=Note]').value.trim()) return 'Ghi rõ lý do không bán.';
    }
    // BR-136: điểm Ngủ đông thì phiếu bán cũng phải có lý do
    if (d.requiresReason === '1' && !reason()) return 'Điểm này lâu không lấy hàng, chọn lý do trước khi lưu.';
    if (!photo && !photoId && VisitCalc.photoNeeded({ require: d.requirePhoto === '1', mode: d.mode, result: res, familiar: familiar() })) return 'Cần chụp ảnh xác nhận.';
    return null;
  }
  function input() {
    const res = result(), now = new Date(), list = rows().filter((r) => r.qty);
    const onSite = d.mode === 'OnSite';
    return {
      clientId: VisitCalc.uuid(), deviceId, outletId: +d.outletId, outletClientId: null, result: res,
      lines: res === 'Sold' ? list.map((r) => ({ productId: r.id, quantity: r.qty })) : [],
      noSaleReasonId: res === 'NotSold' || (d.requiresReason === '1' && reason()) ? +reason().value : null, note: $('textarea[name=Note]').value.trim() || null,
      entryMode: d.mode, startedAt: (d.backfillAt || startedAt.toISOString()), visitedAt: d.backfillAt || now.toISOString(),
      latitude: onSite && gps ? gps.lat : null, longitude: onSite && gps ? gps.lng : null, accuracyMeters: onSite && gps ? gps.accuracy : null,
      photoId: photo ? null : photoId, feedback: feedback(), ownerConsent: !!f.querySelector('input[name=OwnerConsent]:checked'), queued: false,
      label: `${d.outletName}, ${res === 'Sold' ? list.map((r) => `${r.name} ${r.qty}`).join(', ') : 'không bán'}`,
    };
  }
  const done = (title, text) => {
    BsDraft.clear(key); f.hidden = true;
    const s = document.querySelector('[data-done]'); s.hidden = false;
    s.querySelector('[data-done-title]').textContent = title; s.querySelector('[data-done-text]').textContent = [`${d.outletName}, ${result() === 'Sold' ? $('[data-total]').textContent.replace(/\s+/g, '') : 'không bán'}.`, text].filter(Boolean).join(' ');
    scrollTo(0, 0);
    more(s);
  };
  // Màn Đã lưu: số trong ngày, sơ đồ đường đi, điểm tiếp theo (máy chủ vẽ). Mất mạng thì giữ hai nút sẵn có.
  async function more(s) {
    try {
      const r = await fetch(`/field/phieu-don/${d.outletId}?handler=Saved`, { headers: { Accept: 'text/html' } });
      if (!r.ok) return;
      s.querySelector('[data-done-more]').innerHTML = await r.text();
      s.querySelector('[data-done-acts]').remove();
    } catch { /* mất mạng: giữ nút Về Hôm nay */ }
  }
  const outcome = (j) => [j.message, j.flags && j.flags.length ? 'Phiếu ghi: ' + j.flags.join(', ').toLowerCase() + '.' : ''].filter(Boolean).join(' ');

  f.addEventListener('submit', async (e) => {
    e.preventDefault();
    const err = check(); say(err); if (err) return;
    busy = true; draw();
    const body = input();
    const meta = photo && { blob: photo.blob, thumb: photo.thumb, meta: { takenAt: photo.takenAt.toISOString(), lat: gps?.lat ?? null, lng: gps?.lng ?? null, dHash: photo.dhash, fallback: photo.fallback } };
    try {
      if (d.visitId || !window.indexedDB || !window.BsOutbox) {
        // Sửa phiếu (cần có mạng), hoặc trình duyệt không có IndexedDB: gửi thẳng
        if (meta) {
          const fd = new FormData(); fd.append('file', meta.blob, 'anh.jpg'); fd.append('thumb', meta.thumb, 'nho.jpg'); fd.append('meta', JSON.stringify(meta.meta));
          const pr = await fetch('/field/photos?kind=VisitCheckIn', { method: 'POST', body: fd, headers: { RequestVerificationToken: token() } });
          const pj = await pr.json().catch(() => ({})); if (!pr.ok) throw new Error(pj.error || 'Không gửi được ảnh, thử lại.');
          body.photoId = pj.id;
        }
        const r = await fetch(d.visitId ? `/field/api/visits/${d.visitId}` : '/field/api/visits', { method: 'POST', headers: { 'Content-Type': 'application/json', RequestVerificationToken: token() }, body: JSON.stringify(body) });
        const j = await r.json().catch(() => ({}));
        if (!r.ok) throw new Error(j.error || 'Không lưu được phiếu, thử lại.');
        done(d.visitId ? 'Đã sửa phiếu' : 'Đã lưu và gửi', outcome(j));
        return;
      }
      let got = null;
      const on = (ev) => { if (ev.detail.clientId === body.clientId) got = ev.detail.result; };
      document.addEventListener('outbox:sent', on);
      await BsOutbox.enqueue('visit', body, meta);
      document.removeEventListener('outbox:sent', on);
      if (got) { done('Đã lưu và gửi', outcome(got)); return; }
      const left = (await BsOutbox.items()).find((x) => x.clientId === body.clientId);
      if (left && left.state === 'error') { await BsOutbox.remove(body.clientId); throw new Error(left.lastError); }
      done('Đã lưu trong máy', 'Đang mất mạng. Phiếu tự gửi khi có mạng, giữ đúng giờ và vị trí lúc lập.');
    } catch (ex) {
      say(ex.message || 'Không lưu được phiếu, thử lại.');
    } finally { busy = false; draw(); }
  });

  restore();
  draw();
  if (d.mode === 'OnSite' && !d.visitId) locate();
})();
