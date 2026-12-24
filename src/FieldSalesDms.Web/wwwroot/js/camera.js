// Camera sau chạy ngay trong trang (F3c, BR-161): không có nút chọn ảnh từ thư viện. Máy không có getUserMedia thì dùng
// <input type="file" capture="environment"> (kết quả fallback: true, phiếu ghi "Chụp dự phòng").
// Ảnh in giờ (giờ máy + độ lệch so với máy chủ lúc mở trang), tên điểm, chuyên viên, tọa độ; cạnh dài 1280 px, ảnh nhỏ 320 px, dHash.
(() => {
  const meta = document.querySelector('meta[name="server-time"]');
  const skew = meta ? Date.parse(meta.content) - Date.now() : 0;
  const now = () => new Date(Date.now() + skew);
  let stream = null;
  const can = () => !!(navigator.mediaDevices && navigator.mediaDevices.getUserMedia);
  const open = async (video) => {
    stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' }, width: { ideal: 1920 } }, audio: false });
    video.srcObject = stream; await video.play();
  };
  const close = () => { if (stream) stream.getTracks().forEach((t) => t.stop()); stream = null; };
  const pad = (n) => String(n).padStart(2, '0');
  const lines = (s = {}) => {
    const t = now(), when = `${pad(t.getHours())}:${pad(t.getMinutes())} ${pad(t.getDate())}/${pad(t.getMonth() + 1)}/${t.getFullYear()}`;
    return [`${when} · ${s.outlet || ''}`, `${s.rep || ''} · ${s.lat != null ? `${(+s.lat).toFixed(5)}, ${(+s.lng).toFixed(5)}` : 'chưa có vị trí'}`];
  };
  const process = async (src, stamp, fallback) => {
    const dhash = BsPhoto.dhash(src), c = BsPhoto.draw(src, 1280);
    BsPhoto.stamp(c.getContext('2d'), lines(stamp));
    return { blob: await BsPhoto.resize(c, 1280), thumb: await BsPhoto.thumb(c, 320), takenAt: new Date(), dhash, fallback };
  };
  const capture = (video, o = {}) => process(video, o.stamp, false);
  const fromFile = async (file, o = {}) => process(await createImageBitmap(file), o.stamp, true);
  window.BsCamera = { can, open, close, capture, fromFile, now, lines };
})();
