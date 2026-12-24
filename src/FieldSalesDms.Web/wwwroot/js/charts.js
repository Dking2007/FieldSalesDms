// Vẽ biểu đồ Chart.js từ thuộc tính data-chart (JSON: type, labels, datasets). Không có Chart.js thì để trống, bảng số vẫn xem được.
// Số trên trục và chú thích theo kiểu Việt Nam: 6.000 chứ không 6,000 (locale vi-VN).
(function () {
    'use strict';
    const palette = ['#2A55BD', '#15803D', '#B45309', '#B91C1C', '#7C3AED', '#0E7490', '#BE185D', '#4D7C0F'];
    // Khung gợi ý cùng kiểu với data-tt (site.css .vtip)
    const tip = { titleFont: { weight: '600' } };
    const cross = { id: 'bsCross', afterDatasetsDraw(c) { const a = c.tooltip?.getActiveElements?.(); if (!a?.length || c.config.options.interaction?.mode !== 'index') return; const x = a[0].element.x, { top, bottom } = c.chartArea, g = c.ctx; g.save(); g.strokeStyle = 'rgba(14,33,72,.35)'; g.lineWidth = 1; g.setLineDash([4, 3]); g.beginPath(); g.moveTo(x, top); g.lineTo(x, bottom); g.stroke(); g.restore(); } };
    function draw(el) {
        if (!window.Chart || el.dataset.drawn) return;
        let cfg;
        try { cfg = JSON.parse(el.dataset.chart); } catch { return; }
        el.dataset.drawn = '1';
        const datasets = (cfg.datasets || []).map((d, i) => Object.assign({
            borderColor: d.color || palette[i % palette.length], backgroundColor: (d.color || palette[i % palette.length]) + (cfg.type === 'radar' ? '33' : 'CC'),
            borderWidth: 2, pointRadius: 3, spanGaps: true, tension: 0.25, fill: cfg.type === 'radar'
        }, d));
        const options = { responsive: true, maintainAspectRatio: false, animation: false, locale: 'vi-VN', plugins: { legend: { display: datasets.length > 1, position: 'bottom' }, tooltip: tip } };
        // Đường và cột: rê chuột cả cột dọc thì hiện mọi đường tại điểm đó, có vạch dọc (như bản mẫu)
        if (cfg.type !== 'radar' && cfg.type !== 'doughnut' && cfg.type !== 'pie') options.interaction = { mode: 'index', intersect: false };
        // Cột / điểm có cfg.hrefs (theo nhãn): bấm thì đi sâu vào đúng kỳ hay đúng người
        if (Array.isArray(cfg.hrefs)) {
            options.onClick = (_, els) => { const h = els.length && cfg.hrefs[els[0].index]; if (h) bsGo(h); };
            options.onHover = (e, els) => { e.native.target.style.cursor = els.length && cfg.hrefs[els[0].index] ? 'pointer' : 'default'; };
        }
        // Đường có href (ví dụ xu hướng sản phẩm ở Tổng quan): bấm vào đường hay chú thích thì mở màn Diễn biến của đường đó
        if (datasets.some(d => d.href)) {
            const go = (i) => { const h = datasets[i] && datasets[i].href; if (h) bsGo(h); };
            options.onClick = (_, els) => { if (els.length) go(els[0].datasetIndex); };
            options.onHover = (e, els) => { e.native.target.style.cursor = els.length && datasets[els[0].datasetIndex].href ? 'pointer' : 'default'; };
            options.plugins.legend.onClick = (_, item) => go(item.datasetIndex);
        }
        if (cfg.type === 'radar') options.scales = { r: { suggestedMin: 0, suggestedMax: 120, ticks: { stepSize: 30 } } };
        if (cfg.stacked) options.scales = { x: { stacked: true }, y: { stacked: true } };
        new window.Chart(el, { type: cfg.type || 'line', data: { labels: cfg.labels || [], datasets }, options, plugins: [cross] });
    }
    function all(root) { (root || document).querySelectorAll('canvas[data-chart]').forEach(draw); }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', () => all()); else all();
    document.addEventListener('htmx:afterSwap', e => all(e.target), { signal: window.bsPage?.signal });
})();
