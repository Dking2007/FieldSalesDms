// Màn Diễn biến (A42): biểu đồ Chart.js ba kiểu xem (sản lượng, từng sản phẩm, tỷ trọng), số từng tuần chỉ hiện khi rê chuột hoặc dùng phím mũi tên,
// mốc sự kiện, đường dự kiến 4 tuần kèm vùng lệch, thử phương án trên biểu đồ; chuyển danh sách theo dõi và bảng "kéo lên, kéo xuống". Không thư viện mới.
(function () {
    'use strict';
    const fmt = (v) => Math.round(v).toLocaleString('vi-VN');
    const el = document.getElementById('trend-chart');
    const page = document.querySelector('main') || document.body;

    function toggleGroup(attr, listAttr) {
        page.querySelectorAll('[' + attr + ']').forEach((b) => b.addEventListener('click', () => {
            const v = b.getAttribute(attr);
            page.querySelectorAll('[' + attr + ']').forEach((x) => { const on = x === b; x.classList.toggle('on', on); x.setAttribute('aria-pressed', on); });
            page.querySelectorAll('[' + listAttr + ']').forEach((x) => { x.hidden = x.getAttribute(listAttr) !== v; });
        }));
    }
    toggleGroup('data-wl', 'data-list');
    toggleGroup('data-by', 'data-table');

    if (!el || !window.Chart) return;
    let D;
    try { D = JSON.parse(el.dataset.trend); } catch { return; }
    const n = D.n, F = D.forecast, tried = new Set();
    let mode = 'qty', chart = null;

    const alpha = (hex, a) => hex + Math.round(a * 255).toString(16).padStart(2, '0');
    const gain = () => D.options.filter((o) => tried.has(o.id)).reduce((s, o) => s + o.gain, 0);

    // Mốc sự kiện: đường đứt dọc kèm nhãn ở trên
    const marks = {
        id: 'marks',
        afterDatasetsDraw(c) {
            if (mode !== 'qty' && mode !== 'sp') return;
            const x = c.scales.x, top = c.chartArea.top, bottom = c.chartArea.bottom, ctx = c.ctx;
            ctx.save();
            ctx.strokeStyle = '#94A3B8'; ctx.fillStyle = '#475569'; ctx.setLineDash([3, 4]); ctx.font = '12px system-ui, sans-serif'; ctx.textAlign = 'center';
            (D.events || []).forEach((e) => {
                const px = x.getPixelForValue(e.i);
                ctx.beginPath(); ctx.moveTo(px, top); ctx.lineTo(px, bottom); ctx.stroke();
                ctx.fillText(e.label, Math.min(Math.max(px, c.chartArea.left + 40), c.chartArea.right - 40), top + 12);
            });
            ctx.restore();
        }
    };

    function qtyConfig() {
        const len = n + (F ? 4 : 0), pad = (arr, at) => Array.from({ length: len }, (_, i) => (i >= at && i - at < arr.length ? arr[i - at] : null));
        const last = D.total[n - 1], ds = [];
        if (F) {
            ds.push({ label: 'Vùng lệch cao', data: pad([last, ...F.high], n - 1), borderWidth: 0, pointRadius: 0, fill: '+1', backgroundColor: alpha('#64748B', 0.12), _band: true });
            ds.push({ label: 'Vùng lệch thấp', data: pad([last, ...F.low], n - 1), borderWidth: 0, pointRadius: 0, fill: false, _band: true });
        }
        ds.push({ label: 'Đã bán', data: pad(D.total, 0), borderColor: D.colors.main, backgroundColor: alpha(D.colors.main, 0.08), fill: 'origin', borderWidth: 2.4, pointRadius: 2, _main: true });
        if (D.lastYear) ds.push({ label: 'Cùng kỳ năm trước', data: pad(D.lastYear, 0), borderColor: D.colors.lastYear, borderDash: [3, 5], borderWidth: 1.8, pointRadius: 0, fill: false });
        if (F) {
            ds.push({ label: F.unreliable ? 'Dự kiến (kém tin cậy)' : 'Dự kiến', data: pad([last, ...F.values], n - 1), borderColor: D.colors.forecast, borderDash: [7, 5], borderWidth: 2, pointRadius: 0, fill: false });
            const g = gain();
            ds.push({ label: 'Nếu làm phương án', data: pad([last, ...F.values.map((v, i) => v + g * (i + 1) / 4)], n - 1), borderColor: D.colors.option, borderDash: [7, 5], borderWidth: 2, pointRadius: 0, fill: false, hidden: !g, _option: true });
        }
        return { labels: D.labels.slice(0, len), datasets: ds, stacked: false };
    }

    function productConfig() {
        return {
            labels: D.labels.slice(0, n), stacked: false,
            datasets: D.products.map((p) => ({ label: p.name, data: p.data, borderColor: p.on ? p.color : alpha(p.color, 0.3), backgroundColor: p.color, borderWidth: p.on ? 2.2 : 1.4, pointRadius: 0, fill: false }))
        };
    }

    function mixConfig() {
        return {
            labels: D.labels.slice(0, n), stacked: true,
            datasets: D.products.map((p) => ({
                label: p.name, data: p.data.map((v, i) => (D.total[i] ? Math.round(v / D.total[i] * 1000) / 10 : null)),
                borderColor: '#fff', borderWidth: 1, backgroundColor: alpha(p.color, p.on ? 0.85 : 0.3), fill: true, pointRadius: 0
            }))
        };
    }

    function title(items) {
        const i = items[0]?.dataIndex;
        return i == null ? '' : i < n ? D.spans[i] : 'Dự kiến tuần từ ' + D.labels[i];
    }

    function draw() {
        const cfg = mode === 'qty' ? qtyConfig() : mode === 'sp' ? productConfig() : mixConfig();
        const options = {
            responsive: true, maintainAspectRatio: false, animation: false, locale: 'vi-VN',
            interaction: { mode: 'index', intersect: false },
            plugins: {
                legend: { display: mode !== 'qty', position: 'bottom' },
                tooltip: {
                    filter: (it) => !it.dataset._band && it.raw != null,
                    callbacks: {
                        title,
                        label: (it) => it.dataset.label + ': ' + (mode === 'mix' ? it.raw.toLocaleString('vi-VN') + '%' : fmt(it.raw) + ' bao'),
                        afterBody: (items) => {
                            const i = items[0]?.dataIndex;
                            if (mode !== 'qty' || i == null || i >= n) return [];
                            return D.products.map((p) => p.name + ': ' + fmt(p.data[i]) + ' bao');
                        }
                    }
                }
            },
            scales: mode === 'mix'
                ? { x: { stacked: true }, y: { stacked: true, min: 0, max: 100, ticks: { callback: (v) => v + '%' } } }
                : { y: { beginAtZero: mode === 'sp', ticks: { callback: (v) => fmt(v) } } }
        };
        if (chart) chart.destroy();
        chart = new window.Chart(el, { type: 'line', data: { labels: cfg.labels, datasets: cfg.datasets }, options, plugins: [marks] });
    }

    // Phím mũi tên trái, phải: xem số từng tuần như khi rê chuột
    let at = null;
    el.addEventListener('keydown', (e) => {
        const d = { ArrowLeft: -1, ArrowRight: 1 }[e.key];
        if (!d || !chart) return;
        e.preventDefault();
        at = Math.max(0, Math.min(n - 1, (at ?? n - 1) + d));
        const main = chart.data.datasets.findIndex((x) => !x._band);
        const active = [{ datasetIndex: main, index: at }];
        const meta = chart.getDatasetMeta(main).data[at];
        chart.setActiveElements(active);
        chart.tooltip.setActiveElements(active, { x: meta?.x ?? 0, y: meta?.y ?? 0 });
        chart.update();
    });
    el.addEventListener('blur', () => { at = null; if (chart) { chart.setActiveElements([]); chart.tooltip.setActiveElements([], { x: 0, y: 0 }); chart.update(); } });

    page.querySelectorAll('[data-mode]').forEach((b) => b.addEventListener('click', () => {
        mode = b.dataset.mode;
        page.querySelectorAll('[data-mode]').forEach((x) => { const on = x === b; x.classList.toggle('on', on); x.setAttribute('aria-pressed', on); });
        const lg = page.querySelector('[data-legend]');
        if (lg) lg.hidden = mode !== 'qty';
        draw();
    }));

    const say = page.querySelector('[data-try-say]'), sayIdle = say ? say.textContent : '';
    page.querySelectorAll('[data-try]').forEach((b) => b.addEventListener('click', () => {
        const id = b.dataset.try;
        if (tried.has(id)) tried.delete(id); else tried.add(id);
        b.setAttribute('aria-pressed', tried.has(id));
        b.textContent = tried.has(id) ? 'Bỏ khỏi biểu đồ' : 'Thử trên biểu đồ';
        b.closest('.tv-o')?.classList.toggle('on', tried.has(id));
        if (mode !== 'qty') page.querySelector('[data-mode="qty"]')?.click(); else draw();
        const g = gain(), lg = page.querySelector('[data-try-legend]');
        if (lg) lg.hidden = !g;
        if (say) say.textContent = g ? 'Đang thử: thêm khoảng ' + fmt(g) + ' bao mỗi tuần sau 4 tuần' + (D.delta < 0 ? ', bù được ' + Math.round(Math.min(1, g / -D.delta) * 100) + '% phần đã giảm.' : '.') : sayIdle;
    }));

    draw();
})();
