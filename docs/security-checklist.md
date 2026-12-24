# Danh sách kiểm tra bảo mật

Mỗi gạch đầu dòng của `security.md` một dòng. **Đạt** chỉ khi có bằng chứng chạy được: tên test (chạy bằng `dotnet test --filter "FullyQualifiedName~<tên>"`), tệp cấu hình hoặc lệnh kiểm. Phần hạ tầng đã có tệp và hướng dẫn nhưng chưa làm trên máy chủ thật thì ghi **Chưa** kèm chỗ đã chuẩn bị. Cập nhật lần cuối: 2026-12-17 (M8).

## Ứng dụng

| Mục security.md | Trạng thái | Bằng chứng | Milestone |
|---|---|---|---|
| Không tự đăng ký; bắt đổi mật khẩu lần đầu | Đạt | `Security_no_self_registration_or_password_reset_routes`, `BR210_new_account_must_change_password_before_anything_else` | M0, M1, M8 |
| Mật khẩu ≥ 8 ký tự, chặn mật khẩu phổ biến | Đạt | `BR210_accepts_passphrase_with_spaces_and_no_special_chars`, `BR210_rejects_common_passwords`, `BR210_rejects_password_containing_phone` | M1 |
| Khóa 15 phút sau 5 lần sai | Đạt | `Security_lockout_after_5_failures_for_15_minutes` | M8 |
| Cookie `HttpOnly`, `Secure`, `SameSite=Lax` (cả khi ứng dụng chỉ thấy HTTP) | Đạt | `Security_auth_cookie_is_secure_httponly_lax_over_http` | M8 |
| Chuyên viên nhớ 30 ngày, văn phòng 12 giờ | Đạt | `Security_rep_remembered_cookie_30_days`, `Security_office_cookie_expires_in_12_hours`, `BR203_idle_more_than_reauth_days_requires_login` | M8 |
| Khóa tài khoản → cookie đang có mất hiệu lực | Đạt | `Security_locked_account_rejected_on_next_request`, `BR203_remote_logout_revokes_existing_session_and_last_seen_is_kept`, `BR203_two_devices_listed_and_one_revoked` | M1, M8 |
| Phân quyền theo thư mục `/Field`, `/Admin` | Đạt | `Every_admin_page_denies_rep_and_every_field_page_denies_office`, `Rep_cannot_open_office_pages`, `BR118_BR126_BR213_route_access_matrix` | M0, M8 |
| Lọc dữ liệu theo phạm vi ở `ScopeService` | Đạt | Các test `BR53_*` (M1–M7), ví dụ `BR53_supervisor_of_branch_A_does_not_see_branch_B_outlet`, `BR53_outlet_of_other_branch_returns_404_by_url` | M1–M7 |
| Chống CSRF, kể cả htmx | Đạt | `Security_post_without_antiforgery_token_rejected`, `Field_api_saves_visit_as_json_and_requires_antiforgery_token` | M0, M4, M8 |
| Ảnh: chỉ JPEG/PNG, ≤ 2 MB, tên GUID, ngoài `wwwroot` | Đạt | `Upload_rejects_non_image_oversize_and_traversal`, `Photos_are_stored_outside_wwwroot`, `BR206_rejects_non_image_bytes` | M2, M4 |
| Ảnh phục vụ qua endpoint kiểm quyền, kiểm phạm vi từng ảnh | Đạt | `Upload_requires_login_and_serves_saved_image`, `BR22_photo_is_404_outside_scope`, `BR53_visit_photo_thumb_of_other_rep_returns_404` | M2, M4 |
| Ảnh: byte đầu, cạnh dài ≤ 2560 px, giới hạn theo người | Đạt | `BR206_rejects_non_image_bytes`, `BR206_rejects_image_longer_than_2560_px`, `BR206_daily_photo_limit_blocks_and_logs_once` | M4 |
| Mã hóa lại ảnh phía máy chủ | Chưa | Cần thư viện xử lý ảnh, chờ duyệt (operations-security §3.9) | ngoài M8 |
| Giới hạn tần suất theo người dùng thật, không theo IP | Đạt | `Security_login_rate_limit_partitions_by_phone_not_ip`, `Security_spoofed_tailscale_header_from_non_loopback_ignored` | M8 |
| Header chuyển tiếp chỉ tin từ chính máy chủ | Đạt | `Security_forwarded_headers_trusted_only_from_loopback`; `deploy/env.example` không bật `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | M8 |
| Secret không commit | Đạt | `.gitignore` (`.env`, `*.pem`, `*.pfx`, `secrets.json`, `keys/`); bước "Không có tệp bí mật trong repo" của `.github/workflows/ci.yml`; chỉ có `deploy/env.example` | M0, M8 |
| Nhật ký thao tác, không xóa cứng chứng từ | Đạt | `BR61_setting_change_writes_audit_log_with_old_new_and_reason`, `BR61_audit_log_cannot_be_changed_or_deleted`, `Security_audit_update_blocked_at_database` | M0–M8 |
| Mã hóa HTML chuỗi người dùng nhập (bản đồ, bảng tin) | Đạt | `Security_outlet_name_with_html_is_encoded`, `Security_outlet_name_with_html_is_encoded_in_card_and_feed` | M5, M8 |
| CSP có nonce, `frame-ancestors 'none'`, `nosniff`, `Referrer-Policy: same-origin` | Đạt | `Security_headers_present_on_every_response`, `Security_nonce_differs_per_request_and_matches_script_tags`, `Security_no_inline_event_handlers_in_pages`. CSP còn cho thuộc tính `style=` (`decisions.md` 2026-12-17) | M8 |
| Xuất Excel an toàn | Đạt | `Security_excel_cells_starting_with_formula_chars_are_escaped`, `Security_excel_cells_starting_with_formula_chars_are_prefixed`, `A14_export_excel_escapes_formula_text` | M7, M8 |
| Nhập Excel ≤ 10 MB, ≤ 50.000 dòng, chỉ đọc giá trị | Đạt (mã, chưa có test riêng cho giới hạn) | ≤ 10 MB ở `Pages/Admin/Import/Upload.cshtml.cs`; ≤ 5.000 dòng ở `ExcelSheetReader.MaxRows` (chặt hơn 50.000); chỉ đọc giá trị ô (`ExcelSheetReader`); test nhập `DataLoadTests`, `LegacyImportTests` | M1 |
| Khóa Data Protection thư mục cố định, có trong sao lưu | Đạt | `Security_data_protection_keys_persist_across_restarts`; `appsettings.Production.json` (`/var/lib/fieldsalesdms/keys`); `deploy/backup/backup.sh` bước 3 | M8 |
| Khóa Data Protection được mã hóa | Chưa | Thư mục khóa quyền 0700 trên ổ mã hóa LUKS và trong bản sao lưu mã hóa; chưa mã hóa riêng bằng chứng chỉ (Câu hỏi mở 5 của kế hoạch M8) | sau M8 |
| Trang lỗi chung ở môi trường thật | Đạt | `Security_production_error_page_hides_details` | M8 |
| Log lọc mật khẩu, số điện thoại | Đạt | `Security_logs_mask_phone_and_never_contain_password`, `Security_log_enricher_masks_nested_values_and_drops_secrets` | M8 |
| Đăng nhập sai không nói sai phần nào | Đạt | `Security_login_error_does_not_reveal_which_part_is_wrong` | M8 |
| Chuỗi băm nhật ký SHA-256, kiểm hằng đêm | Đạt | `Security_audit_chain_*` (5 test), `AuditChainJob`, `/health` mục `audit_chain` (`Health_reports_unhealthy_when_audit_chain_broken`) | M8 |
| Thư viện JS ghim phiên bản, commit kèm, có SRI | Đạt | `libman.json`, `wwwroot/lib` trong repo, mã SHA-384 ghim ở `src/FieldSalesDms.Web/lib-integrity.txt` (`scripts/sri.sh`), `Sri_lib_files_match_pinned_hashes`. Mọi thư viện tải từ chính máy chủ (`Security_pages_load_scripts_and_styles_only_from_own_server`), nên thẻ `<script>` không cần thuộc tính `integrity`; khi nào dùng CDN thì gắn giá trị trong tệp ghim | M8 |
| CI quét gói có lỗ hổng hằng tuần | Đạt (tệp) | `.github/workflows/ci.yml` job `vulnerable-packages` (mỗi PR, mỗi lần đẩy `main`, thứ Hai hằng tuần); `.github/dependabot.yml`. Chạy lần đầu khi đẩy lên GitHub | M8 |
| Hai lớp TOTP cho Trưởng phòng, Tổng hợp | Đạt | `BR205_admin_without_2fa_is_forced_to_setup`, `BR205_enable_with_valid_code_then_login_requires_code`, `BR205_recovery_code_works_once`, `BR205_rep_and_supervisor_not_forced`, `BR205_setup_page_shows_qr_svg_and_keeps_manual_key` (mã QR SVG bằng QRCoder, vẫn có khóa gõ tay) | M8 |
| Thiết bị đang đăng nhập, đăng xuất từ xa | Đạt | `BR203_two_devices_listed_and_one_revoked`, `BR203_revocation_is_audited`, `BR203_rep_cannot_revoke_other_users_session`, `BR203_nightly_job_purges_old_closed_and_expired_sessions` | M8 |
| `/health` cho theo dõi từ ngoài, không lộ chi tiết | Đạt (phần mềm) | `Healthz_stays_healthy_when_a_nightly_job_is_late`, `Health_reports_degraded_when_backup_older_than_26_hours`, `Health_hides_internal_details` | M8 |
| Thử tải | Chưa | Bộ thử trong tiến trình `VisitBurstLoadTests` (bỏ qua mặc định, `FIELDSALES_PERF=1`). Chạy 2026-12-17 trên máy phát triển: 30 chuyên viên cùng gửi liền 10 phiếu không nghỉ, 300 yêu cầu trong 4,8 s, **không lỗi**, trung vị 432 ms, 95% **650 ms** (mục tiêu 500 ms chưa đạt), chậm nhất 937 ms. Chỗ nghẽn: mỗi lần lưu giữ khóa nối chuỗi băm nhật ký (`pg_advisory_xact_lock`) tới hết giao dịch nên các lần lưu đi lần lượt. Tải thật (vài phiếu mỗi phút) thấp hơn nhiều; thử trên máy chủ thật theo `runbook.md` mục 16 | M8 |
| Tài khoản TV (Kiosk) | Chưa | BR-204 chưa milestone nào nhận | ngoài M8 |

## Hạ tầng
Chưa làm trên máy chủ thật (nơi đặt máy và đường kết nối chưa chốt, `decisions.md` 2026-12-16). Cột "Chuẩn bị" là tệp và mục hướng dẫn đã có; kiểm khi cài theo `deploy.md` mục 13.

| Mục security.md | Trạng thái | Chuẩn bị |
|---|---|---|
| Không mở cổng modem; ứng dụng chỉ nghe `localhost`, HTTPS qua lớp đứng trước | Chưa | `deploy/systemd/fieldsalesdms.service` (`ASPNETCORE_URLS=http://127.0.0.1:5000`), `deploy.md` mục C, `deploy/ufw.sh` |
| Không dùng Funnel; ACL thiết bị (nếu chọn Tailscale/Headscale) | Chưa | `deploy/tailscale/acl.hujson`, `deploy.md` mục C cách 1, 2 |
| HTTPS bắt buộc (camera, vị trí) | Chưa | `deploy.md` mục C, mục 13 |
| Mất máy, nghỉ việc: gỡ khỏi mạng + đăng xuất từ xa | Đạt (phần mềm) / Chưa (mạng) | `runbook.md` mục 11 |
| Tên thiết bị trung tính | Chưa | `runbook.md` mục 12 |
| PostgreSQL chỉ nghe `localhost` | Chưa | `deploy/postgresql/90-fieldsales.conf`, kiểm `ss -ltnp` (`deploy.md` mục 4) |
| Sao lưu mỗi đêm: CSDL + ảnh + gói lưu trữ, đặt tại Việt Nam | Chưa (máy thật) | `deploy/backup/backup.sh` + timer 03:30; tự khôi phục thử trước khi mã hóa: `Backup_dump_restores_into_clean_database_with_same_counts_and_audit_chain`; đã chạy thử trong container (`runbook.md` biên bản) |
| WAL liên tục + `pg_basebackup` hằng tuần; 3-2-1, mã hóa, một bản không cắm thường trực | Chưa | `90-fieldsales.conf`, `basebackup.sh`, `usb-copy.sh`, `offsite-sync.sh` (nơi lưu ngoài văn phòng chưa chọn) |
| Thử khôi phục định kỳ | Chưa | `runbook.md` mục 16 (mỗi quý, có mẫu biên bản) |
| Mã hóa toàn ổ, máy trong tủ khóa | Chưa | `deploy.md` mục B bước 2 (LUKS + TPM) |
| Vào được qua LAN khi mất Internet | Chưa | `deploy.md` mục 9; cần chốt tên miền |
| Theo dõi `/health` từ ngoài mỗi phút | Chưa | `Health__AllowedNetworks__0` trong `deploy/env.example`; máy giám sát chưa chọn |
| Email tóm tắt mỗi sáng | Chưa | Chưa milestone nào nhận |
| UPS, BIOS tự bật lại khi có điện | Chưa | `deploy.md` mục B bước 1, 11 |

## Dữ liệu cá nhân

| Mục security.md | Trạng thái | Bằng chứng |
|---|---|---|
| Thông báo, xin đồng ý về vị trí | Đạt | Màn giải thích vị trí bắt buộc đọc (BR-208, `LocationNoticeFilter`) |
| Chỉ lấy vị trí khi đang dùng app, trong giờ làm | Đạt | `BR120_ping_recorded_inside_work_hours_only`, `BR120_today_page_requests_location_once`, `BR120_no_ping_on_sunday` |
| Hành trình, KPI chỉ người được phép xem | Đạt | `BR126_supervisor_sees_travel_only_for_assigned_branch`, `BR126_analyst_never_sees_travel`, `BR118_only_admin_sees_scores_by_default`, `A14_supervisor_never_sees_kpi_or_review_entries` |
| Vị trí tự xóa sau `LocationRetentionMonths` | Đạt | `BR126_job_rolls_up_and_deletes_pings_older_than_retention` |
