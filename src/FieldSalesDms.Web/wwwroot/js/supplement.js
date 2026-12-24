// Bổ sung ảnh theo yêu cầu (F13, BR-71): chụp trong trang, gửi ảnh lấy mã, rồi gửi form. Máy chủ kiểm lại ảnh có đúng của chuyên viên.
(() => {
  const f = document.querySelector('form[data-sup-form]');
  if (!f || !f.querySelector('[data-photo-box]')) return;
  const $ = (s) => f.querySelector(s);
  let photo = null;
  const say = (t) => { const p = $('[data-err]'); p.textContent = t || ''; p.hidden = !t; };
  const token = () => f.querySelector('input[name=__RequestVerificationToken]')?.value || '';
  const view = $('[data-cam-view]'), video = $('[data-cam-video]'), file = $('[data-cam-fallback]');
  const stamp = () => ({ outlet: f.dataset.outletName, rep: f.dataset.rep });
  const took = (p) => { photo = p; const img = $('[data-cam-pic]'); img.src = URL.createObjectURL(p.thumb); img.hidden = false; $('[data-cam-label]').textContent = 'Chụp lại'; say(''); };
  $('[data-cam-open]').addEventListener('click', async () => {
    if (!BsCamera.can()) { file.click(); return; }
    try { view.hidden = false; document.body.classList.add('f-cam-on'); await BsCamera.open(video); } catch { view.hidden = true; document.body.classList.remove('f-cam-on'); file.click(); }
  });
  $('[data-cam-shot]').addEventListener('click', async () => { took(await BsCamera.capture(video, { stamp: stamp() })); BsCamera.close(); view.hidden = true; document.body.classList.remove('f-cam-on'); });
  $('[data-cam-close]').addEventListener('click', () => { BsCamera.close(); view.hidden = true; document.body.classList.remove('f-cam-on'); });
  file.addEventListener('change', async () => { if (file.files[0]) took(await BsCamera.fromFile(file.files[0], { stamp: stamp() })); file.value = ''; });

  f.addEventListener('submit', async (e) => {
    if ($('[data-photo-id]').value) return;
    e.preventDefault();
    if (!photo) { say('Cần chụp ảnh bổ sung.'); return; }
    $('[data-save]').disabled = true;
    try {
      const fd = new FormData(); fd.append('file', photo.blob, 'anh.jpg'); fd.append('thumb', photo.thumb, 'nho.jpg');
      fd.append('meta', JSON.stringify({ takenAt: photo.takenAt.toISOString(), lat: null, lng: null, dHash: photo.dhash, fallback: photo.fallback }));
      const r = await fetch(`/field/photos?kind=${f.dataset.photoKind}`, { method: 'POST', body: fd, headers: { RequestVerificationToken: token() } });
      const j = await r.json().catch(() => ({}));
      if (!r.ok) throw new Error(j.error || 'Không gửi được ảnh, thử lại.');
      $('[data-photo-id]').value = j.id;
      f.submit();
    } catch (ex) { say(ex.message || 'Cần có mạng để gửi, thử lại.'); $('[data-save]').disabled = false; }
  });
})();
