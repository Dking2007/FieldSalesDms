// Tab vai trò: bấm hoặc dùng phím mũi tên trái/phải (mẫu tablist của WAI-ARIA)
const tabs = [...document.querySelectorAll('[role="tab"]')];
function show(tab, focus) {
  for (const t of tabs) {
    const on = t === tab;
    t.setAttribute('aria-selected', on);
    t.tabIndex = on ? 0 : -1;
    document.getElementById(t.getAttribute('aria-controls')).hidden = !on;
  }
  if (focus) tab.focus();
}
for (const t of tabs) {
  t.addEventListener('click', () => show(t));
  t.addEventListener('keydown', e => {
    const i = tabs.indexOf(t);
    if (e.key === 'ArrowRight') show(tabs[(i + 1) % tabs.length], true);
    else if (e.key === 'ArrowLeft') show(tabs[(i - 1 + tabs.length) % tabs.length], true);
  });
}
