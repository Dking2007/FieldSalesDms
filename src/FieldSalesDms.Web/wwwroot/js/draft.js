// Nháp phiếu trong máy (F3): localStorage khóa bs.draft.<key>, ghi sau 400 ms không gõ, hết hạn sau 24 giờ.
(() => {
  const P = 'bs.draft.', TTL = 864e5, timers = {};
  const clear = (k) => { clearTimeout(timers[k]); localStorage.removeItem(P + k); };
  const save = (k, v) => {
    clearTimeout(timers[k]);
    timers[k] = setTimeout(() => { try { localStorage.setItem(P + k, JSON.stringify({ at: Date.now(), v })); } catch { /* máy đầy bộ nhớ: bỏ qua nháp */ } }, 400);
  };
  const load = (k) => {
    try {
      const r = JSON.parse(localStorage.getItem(P + k) || 'null');
      if (!r || Date.now() - r.at > TTL) { clear(k); return null; }
      return r.v;
    } catch { return null; }
  };
  const clearAll = () => Object.keys(localStorage).filter((k) => k.startsWith(P)).forEach((k) => localStorage.removeItem(k));
  window.BsDraft = { save, load, clear, clearAll };
})();
