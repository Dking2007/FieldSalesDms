// Xem trước thông báo như trên điện thoại (A17). Chỉ dùng textContent, không ghép chuỗi người nhập vào HTML.
(() => {
  const form = document.querySelector('[data-nt-form]');
  if (!form) return;
  const $ = s => document.querySelector(s);
  const labels = { NewProduct: 'Sản phẩm mới', PriceChange: 'Đổi giá', CompanyNews: 'Tin công ty', Urgent: 'Khẩn' };
  const update = () => {
    const must = $('[data-nt-must]').checked;
    const type = form.querySelector('input[name="Input.Type"]:checked')?.value;
    $('[data-nt-pv-kind]').textContent = must ? 'Bắt buộc đọc' : (labels[type] || '');
    $('[data-nt-pv-title]').textContent = $('[data-nt-title]').value.trim() || 'Chưa có tiêu đề';
    $('[data-nt-pv-body]').textContent = $('[data-nt-body]').value;
    $('[data-nt-pv-btn]').textContent = must ? 'Đã hiểu' : 'Đóng';
  };
  form.addEventListener('input', update);
  form.addEventListener('change', update);
})();
