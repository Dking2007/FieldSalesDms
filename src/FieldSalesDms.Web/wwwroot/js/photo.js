// Ảnh: BsPhoto dùng chung cho phiếu đơn (camera.js) và phiếu nhận.
// resize(canvas, cạnh dài, chất lượng) → Blob JPEG (bỏ EXIF); thumb(canvas, 320); dhash(canvas) → 16 chữ số hex (BR-161); stamp(ctx, dòng chữ).
// Phiếu nhận: <input type="file" capture data-photo="ReceiptDocument" data-target="#PhotoId" data-preview="#PhotoPreview"> thu nhỏ 1600 px rồi gửi ngay.
(() => {
  const draw = (src, max) => {
    const w = src.videoWidth || src.width, h = src.videoHeight || src.height, k = Math.min(1, max / Math.max(w, h));
    const c = document.createElement('canvas'); c.width = Math.round(w * k); c.height = Math.round(h * k);
    c.getContext('2d').drawImage(src, 0, 0, c.width, c.height); return c;
  };
  const resize = (src, max, q = 0.7) => new Promise((ok) => draw(src, max).toBlob(ok, 'image/jpeg', q));
  const thumb = (src, max = 320) => resize(src, max, 0.6);
  const dhash = (src) => {
    const c = document.createElement('canvas'); c.width = 9; c.height = 8;
    const x = c.getContext('2d', { willReadFrequently: true }); x.drawImage(src, 0, 0, 9, 8);
    const d = x.getImageData(0, 0, 9, 8).data, g = (i) => d[i * 4] * 0.299 + d[i * 4 + 1] * 0.587 + d[i * 4 + 2] * 0.114;
    let hex = '';
    for (let r = 0; r < 8; r++) {
      let b = 0;
      for (let k = 0; k < 8; k++) b = (b << 1) | (g(r * 9 + k) > g(r * 9 + k + 1) + 1 ? 1 : 0);
      hex += (b & 255).toString(16).padStart(2, '0');
    }
    return hex;
  };
  const stamp = (ctx, lines) => {
    const w = ctx.canvas.width, s = Math.max(14, Math.round(w / 40)), h = s * 1.4 * lines.length + s;
    ctx.fillStyle = 'rgba(0,0,0,.55)'; ctx.fillRect(0, ctx.canvas.height - h, w, h);
    ctx.fillStyle = '#fff'; ctx.font = `600 ${s}px sans-serif`;
    lines.forEach((t, i) => ctx.fillText(t, s / 2, ctx.canvas.height - h + s * 1.4 * (i + 1)));
  };
  window.BsPhoto = { draw, resize, thumb, dhash, stamp };

  const say = (box, text) => {
    let p = box.parentElement.querySelector('.f-photo-err');
    if (!p) { p = document.createElement('p'); p.className = 'f-err f-photo-err'; box.after(p); }
    p.textContent = text || ''; p.hidden = !text;
  };
  document.addEventListener('change', async (e) => {
    const input = e.target.closest('input[data-photo]'); if (!input || !input.files[0]) return;
    const box = input.closest('label') || input, cta = box.querySelector('b');
    const label = cta ? cta.textContent : '';
    box.classList.add('busy'); if (cta) cta.textContent = 'Đang gửi ảnh…'; say(box, '');
    try {
      const body = new FormData(); body.append('file', await resize(await createImageBitmap(input.files[0]), 1600), 'anh.jpg');
      const token = document.querySelector('meta[name="xsrf"]')?.content || '';
      const res = await fetch('/field/photos?kind=' + encodeURIComponent(input.dataset.photo), { method: 'POST', body, headers: { RequestVerificationToken: token } });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.error || 'Không gửi được ảnh, thử lại.');
      const target = document.querySelector(input.dataset.target);
      target.value = data.id; target.dispatchEvent(new Event('change', { bubbles: true }));
      const prev = input.dataset.preview && document.querySelector(input.dataset.preview);
      if (prev) { prev.src = data.url; prev.hidden = false; }
      if (cta) cta.textContent = 'Chụp lại';
    } catch (err) {
      say(box, err.message || 'Không gửi được ảnh, thử lại.'); if (cta) cta.textContent = label;
    } finally { box.classList.remove('busy'); input.value = ''; }
  });
})();
