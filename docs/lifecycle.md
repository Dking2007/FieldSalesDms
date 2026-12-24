# Vòng đời (lifecycle) các đối tượng

Mục đích: mỗi đối tượng có **trạng thái rõ ràng, điều kiện chuyển tự động, và việc cần làm ở mỗi trạng thái**. Phần mềm tự đẩy việc đến đúng người, không ai phải nhớ.
Quy tắc tương ứng: `BR-130..149` trong [business-rules.md](business-rules.md). Ngày tính theo `Asia/Ho_Chi_Minh`.

**Cơ sở tham khảo:**
- Thực tiễn quản lý điểm bán trong ngành hàng tiêu dùng nhanh (FMCG): phân hạng điểm bán, tần suất ghé theo hạng, 90 ngày nuôi dưỡng điểm bán mới.
- Ý tưởng chấm điểm theo mua gần đây – mua đều – giá trị (RFM trong marketing), được gộp thành một con số dễ hiểu: **sức khỏe điểm bán** (§1.4).
- Mức lưu trữ chứng từ tối thiểu 5 năm theo Luật Kế toán. Mức này dùng làm mốc tham chiếu cho ảnh chứng từ.

Mọi ngưỡng đều là **tham số cấu hình**. Sau 2–3 tháng chạy thật, cần chỉnh lại theo số liệu thực tế.

---

## 1. Điểm bán (Outlet) — quan trọng nhất

### 1.1 Các giai đoạn
`D` = số ngày kể từ lần **mua** gần nhất. `C` = chu kỳ mua riêng của điểm bán, xem 1.3.

```mermaid
stateDiagram-v2
  [*] --> Prospect: Chuyên viên thêm điểm bán
  Prospect --> New: Có đơn đầu tiên
  Prospect --> Archived: 90 ngày hoặc 3 lần ghé không mua
  New --> Active: ≥ 3 đơn trong 90 ngày
  New --> AtRisk: quá ngưỡng chưa mua lại
  Active --> AtRisk: D > ngưỡng nguy cơ
  AtRisk --> Active: mua lại
  AtRisk --> Dormant: D > 60
  Dormant --> Lost: D > 180
  Dormant --> Active: mua lại (nhãn Quay lại)
  Lost --> Active: mua lại (nhãn Quay lại)
  Active --> Closed: Giám sát xác nhận đóng cửa
  Dormant --> Closed
  Lost --> Closed
```

| Giai đoạn | Mã | Điều kiện (job hằng đêm tính lại) | Việc phần mềm tự làm |
|---|---|---|---|
| Tiềm năng | `Prospect` | Đã tạo, chưa có đơn nào | Gợi ý ghé 1 lần/tháng; tối đa `ProspectMaxVisits` (3) lần không mua → đề xuất **Lưu trữ** |
| Mới kích hoạt | `New` | Có đơn đầu tiên trong `OnboardingDays` (90) ngày qua, chưa đủ 3 đơn | Nhãn 🆕; ưu tiên trong gợi ý ghé; theo dõi tỷ lệ giữ chân |
| Đang mua | `Active` | `D ≤ ngưỡng nguy cơ` | Bình thường; gợi ý ghé theo tần suất của hạng |
| Có nguy cơ | `AtRisk` | `ngưỡng nguy cơ < D ≤ DormantOutletDays (60)` | Lên đầu danh sách gợi ý của chuyên viên; vào danh sách theo dõi của Giám sát |
| Ngủ đông | `Dormant` | `60 < D ≤ LostOutletDays (180)` | Lần ghé tới bắt buộc chọn **lý do** (chuyển nguồn khác, còn hàng, chê giá, tạm nghỉ…) |
| Mất | `Lost` | `D > 180` | Bỏ khỏi gợi ý hằng ngày; trên bản đồ hiện màu xám; Giám sát quyết định giao lại hay làm chiến dịch |
| Đóng cửa | `Closed` | Chuyên viên báo kèm ảnh → Giám sát xác nhận | Loại khỏi mẫu số độ phủ, khỏi kế hoạch và gợi ý; giữ lịch sử |
| Lưu trữ | `Archived` | Điểm tiềm năng không chuyển đổi, Giám sát xác nhận | Ẩn khỏi bản đồ mặc định; khôi phục được |

- **Ngưỡng nguy cơ:** `min(max(1,5 × C, AtRiskMinDays = 21), AtRiskMaxDays = 45)`. Điểm mua đều mỗi tuần thì quá 21 ngày đã là nguy cơ; điểm mua 1 tháng/lần thì quá 45 ngày.
- **Quay lại:** khi điểm `Dormant`/`Lost` mua lại, gắn nhãn **↺ Quay lại** trong 30 ngày và tính là thành tích của chuyên viên (K07 mở rộng).
- Nhãn BR-102 vẫn giữ: Mới 🆕, Lâu chưa ghé ⏰, Giấy phép 📄, Chưa xác minh ❓, Chưa có sản phẩm mới ⭐.
- Nhãn 💤 nay chính là giai đoạn `Dormant`.

### 1.2 Tần suất ghé theo hạng (`VisitFrequencyByTier`)
| Hạng | Tần suất | Ghi chú |
|---|---|---|
| Kim cương | 1 lần/tuần | Khoảng 20% số điểm bán thường chiếm 60–70% doanh số. Đây là nhóm phải giữ |
| Vàng | 1 lần/tuần | Thực tế hiện nay mọi khách được ghé ~mỗi tuần (`paper-reports.md`) |
| Bạc | 1 lần/2 tuần | |
| Đồng | 1 lần/2 tuần | Có thể gộp với điểm gần đó trong cùng xã |
| Tiềm năng | 1 lần/tháng, tối đa 3 lần | |
| Có nguy cơ | trong 7 ngày | Ưu tiên cao hơn hạng |
| Đến hạn mua | khi hôm nay ≥ ngày dự kiến mua − 2 ngày | |


### 1.3 Thói quen mua hàng (job hằng đêm tính, lưu ở `OutletHabit`)
| Chỉ số | Cách tính | Dùng ở đâu |
|---|---|---|
| Chu kỳ mua `C` | Trung vị khoảng cách giữa 6 lần mua gần nhất (cần ≥ 3 lần mua); chưa đủ dữ liệu thì dùng `DefaultOrderCycleDays` (14). Khoảng cách đếm bằng **ngày lịch trừ ngày Nghỉ trong kế hoạch tuần của chuyên viên phụ trách**, Chủ nhật vẫn tính (mua đều mỗi 7 ngày → `C` = 7; quyết định 2026-12-16) | Ngưỡng nguy cơ, ngày dự kiến mua |
| Ngày dự kiến mua tiếp | Ngày mua cuối + `C` | Gợi ý ghé "Đến hạn"; F7 |
| Cơ cấu sản phẩm 90 ngày | % số lượng theo sản phẩm | Hồ sơ 360°, gợi ý bán chéo |
| Số lượng quen | Trung bình trượt EWMA (BR-158) của từng sản phẩm có trong 6 đơn gần nhất, làm tròn bội 10 bao (cây: 1), còn mua thì tối thiểu 1 bước; xem §1.4 bước 3 | Nút "Như lần trước", gợi ý số lượng |
| Giá trị đơn trung bình | Trung bình doanh thu/đơn 90 ngày | Hạng, phát hiện bất thường |
| Ngày, giờ hay mua | Thứ trong tuần và khung giờ có nhiều đơn nhất | Gợi ý lên kế hoạch đúng ngày |
| Tỷ lệ thành công | Số lượt có đơn / tổng lượt ghé, 90 ngày | Đánh giá điểm bán, chuyên viên |
| Xu hướng | Doanh thu 90 ngày gần nhất so với 90 ngày trước đó (%) | Mũi tên ▲▼ trên hồ sơ, bản đồ |
| ~~Điểm RFM~~ | Đã bỏ — thay bằng Sức khỏe điểm bán (§1.4 bước 6) | |
| Phản hồi sản phẩm mới | Lịch sử phản hồi BR-86 | Chiến dịch sản phẩm mới |

### 1.4 Thuật toán kiểm soát vòng đời & thói quen (`OutletLifecycleService`, BR-157..160)
Chạy trong `OutletStatsJob` lúc 01:00 cho từng điểm bán chưa `Closed`/`Archived`. Mọi bước là **hàm thuần** (input: danh sách đơn + lượt ghé, ngày hôm nay, cấu hình → output: bản ghi mới) để test dễ.

**Bước 1 — Chuỗi mua.** Lấy các **ngày mua** (gộp nhiều đơn cùng ngày thành 1), mới nhất trước: `d1 > d2 > …`. `D = hôm nay − d1`. Khoảng cách `g_i = d_i − d_{i+1}` (ngày lịch trừ các ngày loại Nghỉ trong kế hoạch tuần của chuyên viên phụ trách, Chủ nhật vẫn tính, để chuyên viên nghỉ phép không làm điểm bán "trễ").

**Bước 2 — Chu kỳ `C` và độ ổn định.**
```
gaps = 6 khoảng gần nhất
C    = n(gaps) ≥ 2 ? median(gaps) : DefaultOrderCycleDays
CV   = stdev(gaps) / mean(gaps)          # hệ số biến thiên
Regularity = CV ≤ 0,35 ? "Đều" : CV ≤ 0,7 ? "Thất thường" : "Ngẫu nhiên"
NextExpectedSaleAt = d1 + C
```
Điểm "Ngẫu nhiên" không dùng ngày dự kiến để nhắc; chỉ dùng ngưỡng nguy cơ.

**Bước 3 — Số lượng quen (làm mượt).** Mỗi sản phẩm: `EWMA_new = 0,4 × q_lần_này + 0,6 × EWMA_cũ`, làm tròn tới bội số đóng gói (bao → 10, cây → 1). Nút "Như lần trước" điền `EWMA`, không phải số lần trước, để tránh lần mua đột biến.

**Bước 4 — Thói quen thời gian.** Đếm đơn 90 ngày theo thứ (T2..T7) và khung giờ (sáng < 11h, trưa 11–14h, chiều > 14h). `PreferredWeekday` = thứ nhiều nhất **nếu chiếm ≥ 40% số đơn và ≥ 4 đơn**, nếu không để trống (không đoán bừa).

**Bước 5 — Phát hiện đổi thói quen** (mỗi tín hiệu tạo 1 `HabitSignal`, hiện trên A27 và gợi ý ghé):
| Tín hiệu | Điều kiện | Ý nghĩa |
|---|---|---|
| `CycleStretch` | `D > 1,3 × C` và chưa tới ngưỡng nguy cơ | Sắp trễ — nhắc sớm |
| `QtyDrop` | Tổng số lượng 3 đơn gần nhất < 70% trung bình 3 đơn trước đó | Có thể chia nguồn với nơi khác |
| `ProductDropped` | Sản phẩm chiếm ≥ 20% cơ cấu 90 ngày trước, 2 đơn gần nhất không có | Bỏ một dòng sản phẩm |
| `ProductAdded` | Sản phẩm mới xuất hiện ở 2 đơn liên tiếp | Mở rộng — cơ hội bán thêm |
| `NoSaleStreak` | ≥ 3 lượt ghé liên tiếp không bán | Hỏi lý do, Giám sát xem |
| `CompetitorNote` | Ghi chú nhanh "đối thủ" ≥ 2 lần/30 ngày | Áp lực cạnh tranh |

**Bước 6 — Điểm sức khỏe 0–100** (`HealthScore`, một con số để xếp ưu tiên và tô màu bản đồ):
```
Recency   = 40 × clamp(1 − D / ngưỡng_nguy_cơ, 0, 1)
Frequency = 25 × min(số ngày mua 90 ngày / (90 / C), 1)
Trend     = 20 × clamp((Trend90dPct + 50) / 100, 0, 1)       # −50% → 0, +50% → 20
Success   = 15 × SuccessRate90d
HealthScore = round(tổng) − 10 × (số HabitSignal tiêu cực đang mở, tối đa 3)
```
Xanh ≥ 70, vàng 40–69, đỏ < 40.

**Bước 7 — Giai đoạn.** Theo bảng 1.1. Chỉ ghi `OutletStageHistory` khi giai đoạn **đổi**. Để tránh nhảy qua lại, chuyển xuống (`Active → AtRisk`) cần điều kiện đúng **2 đêm liên tiếp**; chuyển lên (mua lại) áp dụng ngay.

**Bước 8 — Việc nên làm tiếp (Next best action)** cho chuyên viên, chọn 1 theo thứ tự:
1. `AtRisk`/`Dormant` → "Ghé hỏi lý do" (bắt buộc chọn lý do ở Dormant);
2. đến hạn mua (hôm nay ≥ `NextExpectedSaleAt − 2`) → "Đến hạn lấy hàng · gợi ý: {EWMA từng sản phẩm}";
3. `ProductDropped` → "Hỏi vì sao ngừng lấy {sản phẩm}";
4. sản phẩm mới chưa có ở điểm (BR-85) → "Giới thiệu {sản phẩm mới}";
5. còn lại → theo tần suất của hạng.

**Kiểm thử bắt buộc** (tên test có mã BR): chuỗi mua đều 7 ngày → `C = 7`, nguy cơ sau 21 ngày; chuỗi thưa < 3 lần mua → dùng mặc định; ngày nghỉ của chuyên viên không làm tăng `D`; 1 đêm đủ điều kiện nguy cơ chưa đổi giai đoạn, 2 đêm thì đổi; mua lại từ `Lost` → `Active` + nhãn Quay lại.

---

## 2. Sản phẩm (Product)
| Trạng thái | Mã | Ý nghĩa | Hệ quả |
|---|---|---|---|
| Sắp ra mắt | `Draft` | Giám sát đã tạo, chưa đến `LaunchDate` | Chỉ văn phòng thấy; tự tạo bản nháp thông báo |
| Mới | `New` | Từ `LaunchDate` đến `LaunchDate + NewProductDays` (90) | Nhãn MỚI, tính độ phủ (BR-85), hỏi phản hồi |
| Đang bán | `Regular` | Sau thời gian mới | Bình thường |
| Ngừng nhận | `StopReceiving` | Giám sát đặt | Không cho lập phiếu nhận; vẫn bán phần tồn |
| Ngừng bán | `Discontinued` | Tự chuyển khi tồn của mọi chuyên viên = 0 (hoặc Admin ép) | Ẩn khỏi phiếu đơn; giữ trong báo cáo cũ |

## 3. Chứng từ
| Chứng từ | Vòng đời | Khóa |
|---|---|---|
| **Phiếu đơn** `Visit` | `Pending` (chờ gửi, khi mất mạng) → `Saved` → `DayClosed` → `MonthClosed` | Chuyên viên chỉ hủy hoặc sửa được **trước khi chốt ngày**. Sau đó chỉ Bộ phận tổng hợp sửa, bắt buộc lý do và ghi nhật ký. Sau chốt sổ thì không ai sửa được |
| **Phiếu nhận hàng** | `Pending` → `Checked` \| `NeedsSupplement` → (chuyên viên bổ sung) → `Pending` … → `MonthClosed` | Như trên |
| **Chốt ngày** | `Open` → `Signed` | Sau 23:59 chưa chốt thì tính trễ (K09); vẫn chốt được trong `BackfillMaxDays` |
| **Yêu cầu bổ sung** | `Open` → `Responded` → `Closed` \| `Returned` (→ `Open`) | Quá `SupplementDueDays` (3) ngày thì gắn `Overdue`. Quá hạn thêm 3 ngày thì báo Giám sát phân hiệu |
| **Kế hoạch tuần** | `Draft` → `Submitted` (chụp bản gốc) → `InProgress` (trong tuần, sửa được, có ghi lại) → `Done` (tính K10) | Trình sau hạn thì gắn `IsLate` |
| **Kiểm kê & đối chiếu tháng** | `Draft` → `WaitingRep` → `Signed` → `Approved` | Hạn kiểm kê: ngày `StockCountDeadlineDay` (2) tháng sau |
| **Tháng** `MonthClose` | `Open` → `Closed` → `Reopened` (Admin, bắt buộc lý do) → `Closed` | Chốt sổ thì đồng thời chốt KPI |
| **Đề xuất sửa điểm bán** | `Pending` → `Approved` \| `Rejected` | Chưa xử lý sau 3 ngày thì nhắc Giám sát |
| **Thông báo** | `Draft` → `Published` → `Expired` (qua `ExpiresAt`) → `Archived` (sau 90 ngày) | |

## 4. Người dùng (chuyên viên)
| Giai đoạn | Việc phần mềm làm |
|---|---|
| **Tạo** | Giám sát tạo tài khoản, gán phân hiệu và danh sách điểm bán; trạng thái **Chờ bàn giao** cho tới khi xong buổi bàn giao (BR-209): cài máy, đưa máy vào mạng, chuyên viên tự đặt mật khẩu mới |
| **Mới vào** (`NewRepDays` = 60 ngày) | Nhãn "Mới" trên KPI, không đưa vào xếp hạng. Mốc so sánh nhân `NewRepRampPercent` = 50% → 75% → 100% theo từng tháng (BR-146) |
| **Đang làm** | Bình thường |
| **Tạm khóa** | Không đăng nhập được; các phiên đang mở bị thu hồi ngay (dùng khi mất điện thoại) |
| **Nghỉ việc** | Danh sách việc bắt buộc theo thứ tự: chốt ngày cuối → kiểm kê và đối chiếu tháng đột xuất → chuyển hết tồn về 0 (phiếu điều chỉnh có lý do) → **bàn giao điểm bán** (chọn chuyên viên nhận, có thể chia theo xã) → khóa tài khoản. Dữ liệu cũ giữ nguyên và vẫn đứng tên người cũ |

## 5. Lưu trữ dữ liệu (`RetentionJob`, chạy hằng tuần)
| Dữ liệu | Giữ bản đầy đủ | Sau đó |
|---|---|---|
| Chứng từ, danh mục, sổ (CSDL) | Vĩnh viễn | Dữ liệu nhỏ, không cần xóa |
| Ảnh chứng từ nhận hàng | `ReceiptPhotoRetentionYears` (5 năm) | Xóa ảnh, giữ dòng ghi nhận |
| Ảnh phiếu đơn, ảnh mặt tiền | 12 tháng | Nén thành ảnh nhỏ (~40 KB), giữ 5 năm |
| Điểm vị trí `LocationPing` | `LocationRetentionMonths` (24 tháng) | Chỉ giữ tổng hợp theo ngày: km, giờ hoạt động, số điểm |
| `AuditLog` | 5 năm | Xuất ra file nén rồi xóa khỏi CSDL |
| Sao lưu | Hằng ngày giữ 7 bản, hằng tuần 4 bản, hằng tháng 12 bản | Ít nhất một bản để ngoài mini PC |

## 6. Lịch chạy job hằng đêm
| Giờ | Job | Việc |
|---|---|---|
| 00:15 | `DayCloseJob` | Đánh dấu ngày chưa chốt là trễ; gửi nhắc trên app |
| 01:00 | `OutletStatsJob` | Hạng, giai đoạn, chu kỳ mua, thói quen, sức khỏe, tín hiệu, nhãn |
| 01:30 | `ComplianceJob` | Quét hồ sơ thiếu C1–C8, cập nhật quá hạn yêu cầu bổ sung |
| 02:00 | `KpiJob` | KPI tạm tính |
| 02:30 | `ProductLifecycleJob` | Chuyển Mới → Đang bán, Ngừng nhận → Ngừng bán |
| 03:00 CN | `RetentionJob` | Mục 5 |
| 03:30 | Sao lưu | `pg_dump` cùng thư mục ảnh |

## 7. Tham số mới
| Khóa | Mặc định |
|---|---|
| `OnboardingDays` | 90 |
| `ProspectMaxVisits` | 3 |
| `AtRiskMinDays` / `AtRiskMaxDays` | 21 / 45 |
| `LostOutletDays` | 180 |
| `DefaultOrderCycleDays` | 14 |
| `VisitFrequencyByTier` | Kim cương 7, Vàng 7, Bạc 14, Đồng 14, Tiềm năng 30 (ngày) |
| `WorkingWeekdays` | 1–6 (Thứ Hai – Thứ Bảy) |
| `SupplementDueDays` | 3 |
| `NewRepDays` / `NewRepRampPercent` | 60 / 50,75,100 |
| `ReceiptPhotoRetentionYears` | 5 |
| `LiveRefreshSeconds` | 15 |
